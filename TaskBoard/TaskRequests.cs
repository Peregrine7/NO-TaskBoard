using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;

namespace TaskBoard;

// Something a player wants done, for anybody to take on: a task at a place, or help or company where they are.
internal sealed class TaskRequest
{
    internal Player From;
    internal RequestKind Kind;
    internal bool Help => Kind == RequestKind.Help;
    internal bool Mine;
    internal bool Server;           // suggested by the server: nobody's own, with a few words on what is there
    internal string Text;
    // Whose it is, as others are told of it.
    internal ulong Owner => Server ? ServerTask.Owner : From != null ? From.SteamID : 0;
    internal FlightEntry Maker;     // their aircraft in the list, if they have one
    internal int Number;
    internal FlightTask Task;
    internal GlobalPosition Position;
    internal Delivery Delivery;     // what a transport should bring
    // What came with the request itself of these two, and not in a message apart.
    internal uint ToldUnit;
    internal Delivery ToldDelivery;
    internal string Name => Kind switch
    {
        RequestKind.Join => "JOIN",
        RequestKind.Escort => "ESCORT",
        _ => Deliveries.Name(Delivery) ?? FlightRules.Name(Task)
    };
    internal UnitTarget Target;     // what it is about, if that is a unit rather than a place
    internal float Since;       // when it was made, or somebody was last on it
    // What its maker had selected there, or the pilots down there. With all of it destroyed or picked up there is nothing left to ask for.
    internal readonly HashSet<Unit> Targets = new();
    internal float DestroyedAt = -1f;
    internal bool Area;     // a strike on a place, with nothing selected there
    internal readonly JobWatch Watch = new();
    internal bool Held;      // done, but not told yet
    internal (ulong Owner, int Number) Id => (Owner, Number);
    // Those at the same spot, at least one of them a player's, in the order they are done: one request in parts, under the
    // first of them. None if it is by itself.
    internal List<TaskRequest> Parts;
    internal bool Leads => Parts == null || Parts[0] == this;
    internal string Title => Parts == null ? Name : string.Join(" + ", Parts.ConvertAll(p => p.Name));
    // Each part in the colour of its task.
    internal string ColouredTitle => Parts == null ? Coloured : string.Join(" + ", Parts.ConvertAll(p => p.Coloured));
    private string Coloured => $"<color=#{ColorUtility.ToHtmlStringRGB(TaskColours.Of(Task))}>{Name}</color>";
    // Nobody is on it, or on one of its parts.
    internal bool Waiting => Parts?.Exists(p => p.Players == 0) ?? Players == 0;
    // Everybody on it: those who chose to be, and those flying the same task there anyway.
    internal readonly List<FlightEntry> Joined = new();
    // Of those, who only happens to be there: flying the same, or the caller's escort from before the call.
    internal readonly List<FlightEntry> Around = new();
    internal HashSet<Player> Escorts;       // from before a call for help
    // How many have taken it on, and how many others than whoever asks fly the same near there.
    internal int Players => Joined.Count - Around.Count;
    internal int Nearby => Kind != RequestKind.Task ? 0 : Around.FindAll(e => e.Player != From).Count;
}

// The requests of your side: yours, and the ones teammates with Task Board share. Each stays with whoever
// made it, so it goes when they do; everybody else only says which one they have joined.
internal static class TaskRequests
{
    // In the order of the list.
    internal static readonly List<TaskRequest> All = new();
    internal static bool CanCall { get; private set; }
    // Joining or escorting you takes an aircraft, though it may still be parked.
    internal static bool CanLead { get; private set; }

    private const float TargetRadius = 5000f;
    // The oldest first.
    private static readonly List<TaskRequest> Own = new();
    private static TaskRequest _help;
    private static int _number;
    private static readonly Dictionary<Player, TaskRequest> Asks = new(), Helps = new(), Withs = new(), Seconds = new(), Thirds = new();
    private static readonly Dictionary<Player, (ulong Owner, int Number, int Order)> On = new();
    // Counts up as teammates join requests, to tell who was first.
    private static int _order;
    // Which unit a teammate's request is about. Comes on its own, before or after the request.
    private static readonly Dictionary<Player, (int Number, uint Unit)> Marks = new();
    // The same for what it is to bring.
    private static readonly Dictionary<Player, (int Number, Delivery Delivery)> Loads = new();
    private static readonly List<Player> Left = new();

    internal static bool Calling => _help != null;

    // No room for another one of yours.
    internal static bool Full => Own.Count >= RequestRules.Most;

    internal static bool IsCurrent(TaskRequest request) => request == _help || Own.Contains(request);

    internal static void Create(FlightTask task, GlobalPosition position, Unit unit = null, Delivery delivery = Delivery.None)
    {
        if (Full) return;
        GameManager.GetLocalPlayer<Player>(out var me);
        position = DownedPilots.Snap(task, position);
        var ask = new TaskRequest { From = me, Mine = true, Number = ++_number, Task = task, Delivery = delivery,
            Position = position, Since = Time.unscaledTime };
        FactionHQ hq = SceneSingleton<DynamicMap>.i.HQ;
        ask.Target = unit != null ? UnitTarget.For(unit, task, hq) : null;
        if (ask.Target == null && FlightRules.IsAttack(task) && task != FlightTask.Intercept && hq != null
            && me != null && me.Aircraft is { } aircraft && aircraft != null && aircraft.weaponManager != null)
            foreach (Unit target in aircraft.weaponManager.GetTargetList())
                if (target != null && !target.disabled && target is not (Aircraft or Missile) && target.NetworkHQ != null && target.NetworkHQ != hq
                    && hq.TryGetKnownPosition(target, out GlobalPosition known) && Flat(known - position) <= TargetRadius) ask.Targets.Add(target);
        if (task == FlightTask.Csar) DownedPilots.AddNear(position, ask.Targets);
        ask.Area = task is FlightTask.Strike or FlightTask.AntiShip && ask.Target == null && ask.Targets.Count == 0;
        Own.Add(ask);
        TaskSharing.Announce(ask);
        FlightBoard.Hurry();
    }

    internal static void CreateWithMe(bool escort)
    {
        if (!CanLead || !GameManager.GetLocalPlayer<Player>(out var me) || me.Aircraft == null) return;
        // Once is enough for each of these. The new one is posted again.
        Own.RemoveAll(r => r.Kind == (escort ? RequestKind.Escort : RequestKind.Join));
        if (Full) return;
        var ask = new TaskRequest
        {
            From = me, Kind = escort ? RequestKind.Escort : RequestKind.Join, Mine = true, Number = ++_number,
            Position = me.Aircraft.GlobalPosition(), Since = Time.unscaledTime
        };
        Own.Add(ask);
        TaskSharing.Announce(ask);
        FlightBoard.Hurry();
    }

    // A second call takes back the first.
    internal static void ToggleHelp()
    {
        if (_help != null) _help = null;
        else if (CanCall && GameManager.GetLocalPlayer<Player>(out var me) && me.Aircraft != null)
        {
            _help = new TaskRequest { From = me, Kind = RequestKind.Help, Mine = true, Number = ++_number, Position = me.Aircraft.GlobalPosition(), Since = Time.unscaledTime };
            TaskSharing.Announce(_help);
        }
        FlightBoard.Hurry();
    }

    // Told for this long, for games that are slow to hear of it.
    private const float TellSeconds = 60f;
    private static (int Number, float At) _done, _over;
    // The last a teammate has said of their own task. Told again after a break in the connection, it is not another one.
    private static readonly Dictionary<Player, int> Overs = new();

    private static void Say(FlightTask task, Delivery delivery, GlobalPosition at) =>
        HelpKey.Say(RequestRules.Complete(Deliveries.Name(delivery) ?? FlightRules.Name(task), PlaceNames.Describe(at, task)));

    // What you had asked for has been done. Whoever is on it hears of it.
    private static void Complete(TaskRequest request, SetTask own = null)
    {
        Own.Remove(request);
        All.Remove(request);
        _done = (request.Number, Time.unscaledTime);
        Say(request.Task, request.Delivery, request.Position);
        // Not a matter of leaving it, so nobody is given the lead.
        if (IsOn(request))
        {
            own = FlightBoard.OwnTask;
            FlightBoard.TakeOver(null);
        }
        GoOn(own);
        FlightBoard.Hurry();
    }

    // The first part is over: on to the next one you joined that is still wanted.
    internal static void GoOn(SetTask own)
    {
        if (own?.Next == null || !FlightBoard.CanSetOwn) return;
        for (int i = 0; i < own.Next.Count; i++)
            if (All.Find(r => r.Id == own.Next[i]) is { } request)
            {
                Join(request);
                Then(request, own.Next.GetRange(i + 1, own.Next.Count - i - 1));
                HelpKey.Say("Next: " + request.Name);
                return;
            }
    }

    private static void Then(TaskRequest first, List<(ulong Owner, int Number)> next)
    {
        if (FlightBoard.OwnTask is { } own && own.Request == first.Id) own.Next = next;
    }

    // Several parts of one request, one after the other.
    internal static void Join(List<TaskRequest> parts)
    {
        Join(parts[0]);
        Then(parts[0], parts.GetRange(1, parts.Count - 1).ConvertAll(p => p.Id));
    }

    // Whether your aircraft and what it has aboard can do it.
    internal static bool Suits(TaskRequest request) =>
        FlightBoard.OwnLoad() is { } load && load.Suits(request.Task) && (request.Delivery == Delivery.None
            || GameManager.GetLocalPlayer<Player>(out var me) && me.Aircraft != null && TransportGuess.Suits(me.Aircraft, request.Delivery));

    // The part that is for you: the last your aircraft can do, so what it carries before what its guns can do on the way. With
    // other cargo than was asked for, a transport is still one. The first if none is.
    internal static TaskRequest PartForYou(TaskRequest request) => request.Parts == null ? request
        : request.Parts.FindLast(Suits) ?? request.Parts.FindLast(p => FlightBoard.OwnLoad() is { } load && load.Suits(p.Task)) ?? request;

    // After what is over has gone, and in the same order for everybody.
    private static void Combine()
    {
        foreach (TaskRequest request in All) request.Parts = null;
        foreach (TaskRequest asked in All)
        {
            if (asked.Server || asked.Parts != null || !StaysPut(asked)) continue;
            var parts = new List<TaskRequest> { asked };
            foreach (TaskRequest other in All)
                if (other.Parts == null && StaysPut(other) && RequestRules.Together(asked.Task, PlaceNames.Describe(asked.Position, asked.Task),
                        other.Task, PlaceNames.Describe(other.Position, other.Task), Flat(other.Position - asked.Position))
                    // The same thing asked for twice is not two parts.
                    && !parts.Exists(p => p.Name == other.Name)) parts.Add(other);
            if (parts.Count == 1) continue;
            parts.Sort((a, b) =>
            {
                int step = RequestRules.Step(a.Task).CompareTo(RequestRules.Step(b.Task));
                return step != 0 ? step : ByMaker(a, b);
            });
            foreach (TaskRequest part in parts) part.Parts = parts;
        }
        // Somebody who wants both wingmen and an escort asks for them at once.
        foreach (TaskRequest join in All)
            if (join.Kind == RequestKind.Join && join.From != null && All.Find(r => r.Kind == RequestKind.Escort && r.From == join.From) is { } escort)
                join.Parts = escort.Parts = new List<TaskRequest> { join, escort };
    }

    // What is in the air only passes by.
    private static bool StaysPut(TaskRequest request) => request.Kind == RequestKind.Task
        && !(request.Target?.Sort is UnitSort.Aircraft or UnitSort.Missile or UnitSort.Nuke) && !(request.Server && request.ToldUnit != 0 && request.Task == FlightTask.Intercept);

    // The task you had set for yourself, or joined somebody's request with.
    internal static void CompleteOwn(SetTask own)
    {
        _over = (++_number, Time.unscaledTime);
        if (Own.Find(r => own.Request == (r.Owner, r.Number)) is { } asked) Complete(asked, own);
        else
        {
            Say(own.Task, own.Delivery, own.Position);
            GoOn(own);
        }
    }

    // From whoever asked for it, or leads it. Nobody else can end what you are on.
    private static void HearComplete(Player from, in RequestMessage message)
    {
        if (message.Number == 0) return;
        bool over = message.Topic == RequestTopic.Over;
        if (over)
        {
            if (Overs.TryGetValue(from, out int last) && last == message.Number) return;
            Overs[from] = message.Number;
        }
        if (FlightBoard.OwnTask is not { } own || own.Escort || (over ? own.Leader != from : own.Request != (from.SteamID, message.Number))) return;
        FlightBoard.TakeOver(null);
        Say(own.Task, own.Delivery, own.Position);
        GoOn(own);
        FlightBoard.Hurry();
    }

    internal static void Remove(TaskRequest request)
    {
        Own.Remove(request);
        if (request == _help) _help = null;
        FlightBoard.Hurry();
    }

    // A call for help is answered by escorting whoever made it. A task at a place becomes your own.
    internal static void Join(TaskRequest request)
    {
        if (request.Owner == 0) return;
        // Whoever took it on first leads it.
        if (request.Kind == RequestKind.Task && FirstOn((request.Owner, request.Number)) is { } first && FlightBoard.CanFollow(Leadership.Root(first)))
            FlightBoard.Follow(first, false, (request.Owner, request.Number));
        else if (request.Kind == RequestKind.Task) FlightBoard.SetOwnTask(request.Task, request.Position, (request.Owner, request.Number),
            request.Target is { Gone: false } target ? target.Unit : null, request.Delivery);
        else if (CanJoin(request))
        {
            // Your own wingman calls: they stop following you, and you go to them.
            if (!FlightBoard.CanFollow(request.From)) FlightBoard.SetShared(request.From, null);
            FlightBoard.Follow(request.From, request.Kind != RequestKind.Join, request.Help ? (request.From.SteamID, request.Number) : null);
        }
    }

    internal static Player FirstOn((ulong Owner, int Number) request)
    {
        Player first = null;
        int order = int.MaxValue;
        foreach (var on in On)
        {
            if (on.Value.Owner != request.Owner || on.Value.Number != request.Number || on.Value.Order >= order
                || on.Key == null || on.Key.Aircraft == null || on.Key.Aircraft.disabled) continue;
            first = on.Key;
            order = on.Value.Order;
        }
        return first;
    }

    internal static (ulong Owner, int Number)? RequestOf(Player player) => On.TryGetValue(player, out var on) ? (on.Owner, on.Number) : null;

    // Has asked for wingmen of their own.
    internal static bool WantsCompany(Player player) => All.Exists(r => r.Kind == RequestKind.Join && r.From == player);

    internal static void StopAskingForCompany() => Own.RemoveAll(r => r.Kind == RequestKind.Join);

    // You were their escort before they called, and have not said that you come to help.
    internal static bool CanAnswer(TaskRequest request) =>
        request.Help && GameManager.GetLocalPlayer<Player>(out var me) && request.Escorts != null && request.Escorts.Contains(me);

    // Said so, rather than only being their escort.
    private static bool Answers(Player player, TaskRequest request)
    {
        if (request.From == null) return false;
        (ulong Owner, int Number) call = (request.From.SteamID, request.Number);
        return GameManager.GetLocalPlayer<Player>(out var me) && me == player ? FlightBoard.OwnRequest == call
            : RequestOf(player) == call;
    }

    // Anybody's call for help can be answered, also by whom the caller follows.
    internal static bool CanJoin(TaskRequest request) =>
        request.From != null && !request.Mine && (request.Help || FlightBoard.CanFollow(request.From));

    // The wingmen of a transport are its escorts, unless they bring something themselves.
    private static bool FliesCargo(FlightEntry leader) => leader != null && leader.Intent.Task == FlightTask.Transport;

    internal static bool IsOn(TaskRequest request) =>
        request.Kind == RequestKind.Join ? FlightBoard.IsFollowing(request.From) && (!FlightBoard.IsEscorting(request.From) || FliesCargo(request.Maker))
        : request.Kind != RequestKind.Task ? FlightBoard.IsEscorting(request.From) : request.Owner != 0 && FlightBoard.OwnRequest == (request.Owner, request.Number);

    // One task and one request for company go in the messages every version knows, and what is left in the newer ones.
    private static TaskRequest In(RequestTopic topic)
    {
        TaskRequest ask = Own.Find(r => r.Kind == RequestKind.Task), with = Own.Find(r => r.Kind != RequestKind.Task);
        if (topic is RequestTopic.Ask or RequestTopic.Mark or RequestTopic.Load) return ask;
        if (topic == RequestTopic.With) return with;
        int skip = topic == RequestTopic.Second ? 0 : 1;
        return Own.Find(r => r != ask && r != with && skip-- == 0);
    }

    internal static string State(RequestTopic topic)
    {
        if (topic == RequestTopic.Help) return _help != null ? RequestMessage.Help(_help.Number) : RequestMessage.Nothing(topic);
        if (topic == RequestTopic.On) return FlightBoard.OwnRequest is { } own ? RequestMessage.On(own.Owner, own.Number) : RequestMessage.Nothing(topic);
        if (topic == RequestTopic.Unit) return FlightBoard.OwnTarget is { } mine ? RequestMessage.Unit(mine.Unit.persistentID.Id) : RequestMessage.Nothing(topic);
        if (topic is RequestTopic.Heirs or RequestTopic.Lead) return Leadership.State(topic);
        if (topic is RequestTopic.Done or RequestTopic.Over)
        {
            (int number, float since) = topic == RequestTopic.Done ? _done : _over;
            return number != 0 && Time.unscaledTime - since < TellSeconds ? RequestMessage.Complete(topic, number) : RequestMessage.Nothing(topic);
        }
        if (topic == RequestTopic.Bring)
            return FlightBoard.OwnTask is { Leader: null, Task: FlightTask.Transport, Delivery: not Delivery.None } bring ? RequestMessage.Bring(bring.Delivery) : RequestMessage.Nothing(topic);
        if (In(topic) is not { } request) return RequestMessage.Nothing(topic);
        GlobalPosition at = request.Target?.Said ?? request.Position;
        uint unit = request.Target is { Gone: false } target ? target.Unit.persistentID.Id : 0;
        bool escort = request.Kind == RequestKind.Escort;
        return topic switch
        {
            RequestTopic.Ask => RequestMessage.Ask(request.Number, request.Task, at.x, at.z),
            RequestTopic.With => RequestMessage.With(request.Number, escort),
            RequestTopic.Mark when unit != 0 => RequestMessage.Mark(request.Number, unit),
            RequestTopic.Load when request.Delivery != Delivery.None => RequestMessage.Load(request.Number, request.Delivery),
            RequestTopic.Second or RequestTopic.Third => request.Kind == RequestKind.Task
                ? RequestMessage.More(topic, request.Number, request.Task, at.x, at.z, unit, request.Delivery) : RequestMessage.More(topic, request.Number, escort),
            _ => RequestMessage.Nothing(topic)
        };
    }

    internal static void Receive(Player from, in RequestMessage message)
    {
        if (message.Topic == RequestTopic.On)
        {
            if (message.Number == 0) On.Remove(from);
            else if (!On.TryGetValue(from, out var on) || on.Owner != message.Owner || on.Number != message.Number)
                On[from] = (message.Owner, message.Number, ++_order);
            return;
        }
        if (message.Topic is RequestTopic.Done or RequestTopic.Over)
        {
            HearComplete(from, message);
            return;
        }
        if (message.Topic is RequestTopic.Heirs or RequestTopic.Lead)
        {
            Leadership.Receive(from, message);
            return;
        }
        if (message.Topic == RequestTopic.Bring)
        {
            FlightBoard.SetSharedDelivery(from, message.Delivery);
            return;
        }
        if (message.Topic == RequestTopic.Unit)
        {
            FlightBoard.SetSharedUnit(from, message.UnitId);
            return;
        }
        if (message.Topic == RequestTopic.Mark)
        {
            if (message.Number == 0) Marks.Remove(from);
            else Marks[from] = (message.Number, message.UnitId);
            return;
        }
        if (message.Topic == RequestTopic.Load)
        {
            if (message.Number == 0) Loads.Remove(from);
            else Loads[from] = (message.Number, message.Delivery);
            return;
        }
        Dictionary<Player, TaskRequest> requests = message.Topic switch
        {
            RequestTopic.Help => Helps,
            RequestTopic.With => Withs,
            RequestTopic.Second => Seconds,
            RequestTopic.Third => Thirds,
            _ => Asks
        };
        if (message.Number == 0)
        {
            requests.Remove(from);
            return;
        }
        RequestKind kind = message.Topic == RequestTopic.Help ? RequestKind.Help : message.Task != FlightTask.None ? RequestKind.Task
            : message.Escort ? RequestKind.Escort : RequestKind.Join;
        // Told again after a break in the connection, or because its unit is gone: still the same one.
        if (!requests.TryGetValue(from, out TaskRequest request) || request.Kind != kind || request.Number != message.Number)
            requests[from] = request = new TaskRequest { From = from, Number = message.Number, Kind = kind, Since = Time.unscaledTime };
        request.Task = message.Task;
        request.ToldUnit = message.UnitId;
        request.ToldDelivery = message.Delivery;
        request.Position = new GlobalPosition(message.X, 0f, message.Z);
    }

    // One that has just moved from one message to another can be in both for a moment.
    private static void AddTheirs(Dictionary<Player, TaskRequest> requests)
    {
        foreach (TaskRequest request in requests.Values)
            if (!All.Exists(r => r.From == request.From && r.Number == request.Number)) All.Add(request);
    }

    // Somebody asked for this very one, so whoever goes for it is on that, whatever they came for.
    internal static bool IsToIntercept(Unit unit) =>
        All.Exists(r => r.Kind == RequestKind.Task && r.Task == FlightTask.Intercept && r.Target is { Gone: false } target && target.Unit == unit);

    internal static bool IsCalling(Player player) => player != null && (Helps.ContainsKey(player) || _help != null && _help.From == player);

    // After the list of aircraft is made: who is on what, what is over, and in which order it goes.
    internal static void Tick(FactionHQ hq, FlightEntry mine)
    {
        Forget(Asks, hq);
        Forget(Helps, hq);
        Forget(Withs, hq);
        Forget(Seconds, hq);
        Forget(Thirds, hq);
        Forget(On, hq);
        Forget(Marks, hq);
        Forget(Loads, hq);
        Forget(Overs, hq);
        // Its maker ends a call. Should that not get through, it is over a little later all the same.
        Left.Clear();
        foreach (var call in Helps)
            if (Time.unscaledTime - call.Value.Since > RequestRules.HelpSeconds + 30f) Left.Add(call.Key);
        foreach (Player player in Left) Helps.Remove(player);
        CanCall = mine != null && !mine.AtBase;
        if (!CanCall) _help = null;
        CanLead = mine != null && !(mine.AtBase && mine.Landed);
        if (!CanLead) Own.RemoveAll(r => r.Kind != RequestKind.Task);

        All.Clear();
        if (_help != null) All.Add(_help);
        All.AddRange(Own);
        AddTheirs(Helps);
        AddTheirs(Withs);
        AddTheirs(Asks);
        AddTheirs(Seconds);
        AddTheirs(Thirds);
        ServerTasks.Tick(hq);
        int asked = All.Count;
        foreach (TaskRequest request in ServerTasks.All)
        {
            // What a player asks for as well shows once, as theirs, unless somebody is on the server's already.
            bool twice = false;
            for (int i = 0; i < asked && !twice; i++) twice = All[i].Kind == RequestKind.Task && Same(All[i], request);
            if (!twice || IsOn(request) || FirstOn((request.Owner, request.Number)) != null) All.Add(request);
        }
        for (int i = All.Count - 1; i >= 0; i--)
        {
            TaskRequest request = All[i];
            request.Joined.Clear();
            request.Around.Clear();
            if (!request.Mine && request.Task == FlightTask.Transport)
                request.Delivery = request.From != null && Loads.TryGetValue(request.From, out var load) && load.Number == request.Number ? load.Delivery : request.ToldDelivery;
            if (!request.Mine)
                request.Target = FlightBoard.Resolve(request.Target,
                    request.From != null && Marks.TryGetValue(request.From, out var mark) && mark.Number == request.Number ? mark.Unit : request.ToldUnit, request.Task, hq);
            if (request.Target != null)
            {
                request.Target.Update(hq, request.Mine);
                request.Position = request.Target.Position;
            }
            request.Maker = FlightBoard.Entries.Find(e => e.Player != null && e.Player == request.From);
            if (request.Kind != RequestKind.Task)
            {
                Aircraft caller = request.From != null ? request.From.Aircraft : null;
                if (caller == null || caller.disabled)
                {
                    All.RemoveAt(i);
                    continue;
                }
                request.Position = caller.GlobalPosition();
            }
        }
        // Whoever escorted them already has not answered the call.
        foreach (TaskRequest request in All)
        {
            if (!request.Help) continue;
            bool first = request.Escorts == null;
            request.Escorts ??= new HashSet<Player>();
            if (first)
            {
                foreach (FlightEntry entry in FlightBoard.Entries)
                    if (entry.Player != null && IsOn(entry, request) && !Answers(entry.Player, request)) request.Escorts.Add(entry.Player);
            }
            else request.Escorts.RemoveWhere(p => Answers(p, request) || !FlightBoard.Entries.Exists(e => e.Player == p && IsOn(e, request)));
        }
        // The same order for everybody, so that a task matching two requests goes to the same one.
        All.Sort(ByMaker);
        foreach (FlightEntry entry in FlightBoard.Entries)
        {
            // Somebody's escort answers both their call for help and their request for one.
            bool on = false;
            foreach (TaskRequest request in All)
                if (IsOn(entry, request))
                {
                    request.Joined.Add(entry);
                    if (request.Escorts != null && entry.Player != null && request.Escorts.Contains(entry.Player)) request.Around.Add(entry);
                    on = true;
                }
            // The very task that was asked for comes before one that is as good.
            if (on || (All.Find(r => r.Task == entry.Intent.Task && Matches(entry, r)) ?? All.Find(r => Matches(entry, r))) is not { } same) continue;
            same.Joined.Add(entry);
            // Whoever asked and only happens to fly it still needs others.
            if (entry == same.Maker || !RequestRules.CountsAsJoined(entry.Intent.Task)) same.Around.Add(entry);
        }
        for (int i = All.Count - 1; i >= 0; i--)
        {
            TaskRequest request = All[i];
            if (!request.Mine) continue;
            if (request.Task == FlightTask.Sead && request.Target == null) UnitTarget.AddAirDefences(request.Position, request.Targets, hq);
            // Only its maker decides when it is over, so that everybody sees the same.
            float now = Time.unscaledTime;
            if (!request.Help && request.Players > 0) request.Since = now;
            bool destroyed = request.Area ? !UnitTarget.AnyLeft(request.Task, request.Position, request.Targets, hq) && AnyDestroyed(request.Targets) : AllDestroyed(request.Targets);
            if (!destroyed && !(request.Target is { Gone: true } && FlightRules.IsAttack(request.Task))) request.DestroyedAt = -1f;
            else if (request.DestroyedAt < 0f) request.DestroyedAt = now;
            // Time for another one to turn up, as for your own task.
            bool gone = request.DestroyedAt >= 0f && now - request.DestroyedAt > UnitRules.LookSeconds;
            bool done = request.Held || request.Kind == RequestKind.Task && request.Watch.Done(request.Task, request.Delivery, request.Position, hq)
                || gone && !(request.Task == FlightTask.Csar && DownedPilots.AnyDead(request.Targets));
            if (done)
            {
                // Two in the same moment go one after the other: only the last one is told.
                if (now - _done.At >= 0.9f || _done.Number == 0) Complete(request);
                else request.Held = true;
                continue;
            }
            if (!gone && !RequestRules.Expired(request.Help, request.Players > 0, now - request.Since)) continue;
            if (request.Help) _help = null;
            else Own.Remove(request);
            All.RemoveAt(i);
        }
        Combine();
        // Always the same way round among equals, so that the list holds still.
        All.Sort((a, b) =>
        {
            int rank = Rank(a).CompareTo(Rank(b));
            return rank != 0 ? rank : ByMaker(a, b);
        });
    }

    private static int Rank(TaskRequest request) => RequestRules.Rank(request.Help, !request.Waiting, request.Server && request.Parts == null);

    private static int ByMaker(TaskRequest a, TaskRequest b)
    {
        int name = string.CompareOrdinal(Name(a), Name(b));
        return name != 0 ? name : a.Number.CompareTo(b.Number);
    }

    // The very same task: SEAD nearby is no reason to leave out a strike, nor supplies a capture.
    private static bool Same(TaskRequest a, TaskRequest b) =>
        a.Task == b.Task && a.Delivery == b.Delivery && RequestRules.Similar(a.Task, PlaceNames.Describe(a.Position, a.Task).Name, b.Task, PlaceNames.Describe(b.Position, b.Task).Name, Flat(a.Position - b.Position));

    // Flying what is asked for, there, without having joined. Not on a mere guess at where they are going,
    // which would have a request look taken when nobody is coming.
    private static bool Matches(FlightEntry entry, TaskRequest request)
    {
        FlightTask task = entry.Intent.Task;
        if (request.Kind != RequestKind.Task || !RequestRules.SameJob(task, request.Task)
            // Flying CAP nearby is not going after the one thing that was pointed out.
            || task != request.Task && request.Target != null
            // Nor is bringing supplies there a capture.
            || entry.Delivery != Delivery.None && request.Delivery != Delivery.None && entry.Delivery != request.Delivery || entry.Covers || !TaskList.IsShown(entry) || !entry.Position.HasValue
            || entry.Area || entry.Guessed && !FlightRules.IsAttack(task)
            // A transport that seems to be going there counts if it has what was asked for.
            && !(task == FlightTask.Transport && (request.Delivery == Delivery.None || TransportGuess.Suits(entry.Aircraft, request.Delivery)))) return false;
        return RequestRules.Similar(task, PlaceNames.Describe(entry.Position.Value, task).Name,
            request.Task, PlaceNames.Describe(request.Position, request.Task).Name, Flat(entry.Position.Value - request.Position));
    }

    // The server's come after what players ask for.
    private static string Name(TaskRequest request) => request.Server ? "S" : request.From != null ? request.From.SteamID.ToString() : "";

    private static bool IsOn(FlightEntry entry, TaskRequest request)
    {
        if (request.Kind != RequestKind.Task)
            return (request.Kind == RequestKind.Join ? !entry.Escort || FliesCargo(entry.Leader) : entry.Escort || request.Kind == RequestKind.Escort && entry.Covers) && entry.Leader != null && entry.Leader.Player == request.From && request.From != null;
        if (entry.Mine) return IsOn(request);
        return entry.Player != null && request.Owner != 0 && On.TryGetValue(entry.Player, out var on)
            && on.Number == request.Number && on.Owner == request.Owner;
    }

    private static bool AnyDestroyed(HashSet<Unit> targets)
    {
        foreach (Unit unit in targets)
            if (unit == null || unit.disabled) return true;
        return false;
    }

    private static bool AllDestroyed(HashSet<Unit> targets)
    {
        foreach (Unit unit in targets)
            if (unit != null && !unit.disabled) return false;
        return targets.Count > 0;
    }

    internal static void Forget<T>(Dictionary<Player, T> from, FactionHQ hq)
    {
        Left.Clear();
        foreach (Player player in from.Keys)
            if (!TaskSharing.IsTeammate(player, hq)) Left.Add(player);
        foreach (Player player in Left) from.Remove(player);
    }

    internal static float Flat(Vector3 between) => new Vector2(between.x, between.z).magnitude;

    internal static void Reset()
    {
        _help = null;
        _done = _over = default;
        Overs.Clear();
        Own.Clear();
        CanCall = CanLead = false;
        All.Clear();
        Asks.Clear();
        Helps.Clear();
        Withs.Clear();
        Seconds.Clear();
        Thirds.Clear();
        On.Clear();
        Leadership.Reset();
        Marks.Clear();
        Loads.Clear();
        ServerTasks.Reset();
    }
}
