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
    internal uint Unit;             // what it is about, if that moves
    // Whose it is, as others are told of it.
    internal ulong Owner => Server ? ServerTask.Owner : From != null ? From.SteamID : 0;
    internal FlightEntry Maker;     // their aircraft in the list, if they have one
    internal int Number;
    internal FlightTask Task;
    internal GlobalPosition Position;
    internal float Since;       // when it was made, or somebody was last on it
    // What its maker had selected there, or the pilots down there. With all of it destroyed or picked up there is nothing left to ask for.
    internal readonly HashSet<Unit> Targets = new();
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
    private static TaskRequest _ask, _help;
    private static int _number;
    private static readonly Dictionary<Player, TaskRequest> Asks = new(), Helps = new(), Withs = new();
    private static readonly Dictionary<Player, (ulong Owner, int Number)> On = new();
    private static readonly List<Player> Left = new();

    internal static bool Calling => _help != null;

    internal static bool IsCurrent(TaskRequest request) => request == _ask || request == _help;

    internal static void Create(FlightTask task, GlobalPosition position)
    {
        GameManager.GetLocalPlayer<Player>(out var me);
        position = DownedPilots.Snap(task, position);
        _ask = new TaskRequest { From = me, Mine = true, Number = ++_number, Task = task,
            Position = position, Since = Time.unscaledTime };
        FactionHQ hq = SceneSingleton<DynamicMap>.i.HQ;
        if (FlightRules.IsAttack(task) && task != FlightTask.Intercept && hq != null
            && me != null && me.Aircraft is { } aircraft && aircraft != null && aircraft.weaponManager != null)
            foreach (Unit unit in aircraft.weaponManager.GetTargetList())
                if (unit != null && !unit.disabled && unit is not (Aircraft or Missile) && unit.NetworkHQ != null && unit.NetworkHQ != hq
                    && hq.TryGetKnownPosition(unit, out GlobalPosition known) && Flat(known - position) <= TargetRadius) _ask.Targets.Add(unit);
        if (task == FlightTask.Csar) DownedPilots.AddNear(position, _ask.Targets);
        TaskSharing.Announce(_ask);
        FlightBoard.Hurry();
    }

    internal static void CreateWithMe(bool escort)
    {
        if (!CanLead || !GameManager.GetLocalPlayer<Player>(out var me) || me.Aircraft == null) return;
        _ask = new TaskRequest
        {
            From = me, Kind = escort ? RequestKind.Escort : RequestKind.Join, Mine = true, Number = ++_number,
            Position = me.Aircraft.GlobalPosition(), Since = Time.unscaledTime
        };
        TaskSharing.Announce(_ask);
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

    internal static void Remove(TaskRequest request)
    {
        if (request == _ask) _ask = null;
        if (request == _help) _help = null;
        FlightBoard.Hurry();
    }

    // A call for help is answered by escorting whoever made it. A task at a place becomes your own.
    internal static void Join(TaskRequest request)
    {
        if (request.Owner == 0) return;
        if (request.Kind == RequestKind.Task) FlightBoard.SetOwnTask(request.Task, request.Position, (request.Owner, request.Number));
        else if (CanJoin(request))
        {
            // Your own wingman calls: they stop following you, and you go to them.
            if (!FlightBoard.CanFollow(request.From)) FlightBoard.SetShared(request.From, null);
            FlightBoard.Follow(request.From, request.Kind != RequestKind.Join, request.Help ? (request.From.SteamID, request.Number) : null);
        }
    }

    // You were their escort before they called, and have not said that you come to help.
    internal static bool CanAnswer(TaskRequest request) =>
        request.Help && GameManager.GetLocalPlayer<Player>(out var me) && request.Escorts != null && request.Escorts.Contains(me);

    // Said so, rather than only being their escort.
    private static bool Answers(Player player, TaskRequest request)
    {
        if (request.From == null) return false;
        (ulong Owner, int Number) call = (request.From.SteamID, request.Number);
        return GameManager.GetLocalPlayer<Player>(out var me) && me == player ? FlightBoard.OwnRequest == call
            : On.TryGetValue(player, out var on) && on == call;
    }

    // Anybody's call for help can be answered, also by whom the caller follows.
    internal static bool CanJoin(TaskRequest request) =>
        request.From != null && !request.Mine && (request.Help || FlightBoard.CanFollow(request.From));

    internal static bool IsOn(TaskRequest request) =>
        request.Kind == RequestKind.Join ? FlightBoard.IsFollowing(request.From) && !FlightBoard.IsEscorting(request.From)
        : request.Kind != RequestKind.Task ? FlightBoard.IsEscorting(request.From) : request.Owner != 0 && FlightBoard.OwnRequest == (request.Owner, request.Number);

    internal static string State(RequestTopic topic) => topic switch
    {
        RequestTopic.Ask when _ask is { Kind: RequestKind.Task } => RequestMessage.Ask(_ask.Number, _ask.Task, _ask.Position.x, _ask.Position.z),
        RequestTopic.With when _ask != null && _ask.Kind != RequestKind.Task => RequestMessage.With(_ask.Number, _ask.Kind == RequestKind.Escort),
        RequestTopic.Help when _help != null => RequestMessage.Help(_help.Number),
        RequestTopic.On when FlightBoard.OwnRequest is { } own => RequestMessage.On(own.Owner, own.Number),
        _ => RequestMessage.Nothing(topic)
    };

    internal static void Receive(Player from, in RequestMessage message)
    {
        if (message.Topic == RequestTopic.On)
        {
            if (message.Number == 0) On.Remove(from);
            else On[from] = (message.Owner, message.Number);
            return;
        }
        bool with = message.Topic == RequestTopic.With;
        RequestKind kind = message.Topic == RequestTopic.Help ? RequestKind.Help
            : !with ? RequestKind.Task : message.Escort ? RequestKind.Escort : RequestKind.Join;
        Dictionary<Player, TaskRequest> requests = kind == RequestKind.Help ? Helps : with ? Withs : Asks;
        if (message.Number == 0) requests.Remove(from);
        else
        {
            // Told again after a break in the connection.
            if (requests.TryGetValue(from, out TaskRequest known) && known.Kind == kind && known.Number == message.Number) return;
            requests[from] = new TaskRequest
            {
                From = from, Kind = kind, Number = message.Number, Task = message.Task,
                Position = new GlobalPosition(message.X, 0f, message.Z), Since = Time.unscaledTime
            };
        }
    }

    internal static bool IsCalling(Player player) => player != null && (Helps.ContainsKey(player) || _help != null && _help.From == player);

    // After the list of aircraft is made: who is on what, what is over, and in which order it goes.
    internal static void Tick(FactionHQ hq, FlightEntry mine)
    {
        Forget(Asks, hq);
        Forget(Helps, hq);
        Forget(Withs, hq);
        Forget(On, hq);
        // Its maker ends a call. Should that not get through, it is over a little later all the same.
        Left.Clear();
        foreach (var call in Helps)
            if (Time.unscaledTime - call.Value.Since > RequestRules.HelpSeconds + 30f) Left.Add(call.Key);
        foreach (Player player in Left) Helps.Remove(player);
        CanCall = mine != null && !mine.AtBase;
        if (!CanCall) _help = null;
        CanLead = mine != null && !(mine.AtBase && mine.Landed);
        if (!CanLead && _ask != null && _ask.Kind != RequestKind.Task) _ask = null;

        All.Clear();
        if (_help != null) All.Add(_help);
        if (_ask != null) All.Add(_ask);
        All.AddRange(Helps.Values);
        All.AddRange(Withs.Values);
        All.AddRange(Asks.Values);
        ServerTasks.Tick(hq);
        int asked = All.Count;
        foreach (TaskRequest request in ServerTasks.All)
        {
            // What a player asks for as well shows once, as theirs, unless somebody is on the server's already.
            bool twice = false;
            for (int i = 0; i < asked && !twice; i++) twice = All[i].Kind == RequestKind.Task && Same(All[i], request);
            if (!twice || IsOn(request) || On.ContainsValue((request.Owner, request.Number))) All.Add(request);
        }
        for (int i = All.Count - 1; i >= 0; i--)
        {
            TaskRequest request = All[i];
            request.Joined.Clear();
            request.Around.Clear();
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
            if (on || All.Find(r => Matches(entry, r)) is not { } same) continue;
            same.Joined.Add(entry);
            same.Around.Add(entry);
        }
        for (int i = All.Count - 1; i >= 0; i--)
        {
            TaskRequest request = All[i];
            if (!request.Mine) continue;
            // Only its maker decides when it is over, so that everybody sees the same.
            float now = Time.unscaledTime;
            if (!request.Help && request.Players > 0) request.Since = now;
            if (!RequestRules.Expired(request.Help, request.Players > 0, now - request.Since) && !AllDestroyed(request.Targets)) continue;
            if (request.Help) _help = null;
            else _ask = null;
            All.RemoveAt(i);
        }
        // Always the same way round among equals, so that the list holds still.
        All.Sort((a, b) =>
        {
            int rank = RequestRules.Rank(a.Help, a.Players > 0).CompareTo(RequestRules.Rank(b.Help, b.Players > 0));
            return rank != 0 ? rank : ByMaker(a, b);
        });
    }

    private static int ByMaker(TaskRequest a, TaskRequest b)
    {
        int name = string.CompareOrdinal(Name(a), Name(b));
        return name != 0 ? name : a.Number.CompareTo(b.Number);
    }

    private static bool Same(TaskRequest a, TaskRequest b) =>
        RequestRules.Similar(a.Task, PlaceNames.Describe(a.Position, a.Task).Name, b.Task, PlaceNames.Describe(b.Position, b.Task).Name, Flat(a.Position - b.Position));

    // Flying what is asked for, there, without having joined. Not on a mere guess at where they are going,
    // which would have a request look taken when nobody is coming.
    private static bool Matches(FlightEntry entry, TaskRequest request)
    {
        FlightTask task = entry.Intent.Task;
        if (request.Kind != RequestKind.Task || task != request.Task || !TaskList.IsShown(entry) || !entry.Position.HasValue
            || entry.Area || entry.Guessed && !FlightRules.IsAttack(task)) return false;
        return RequestRules.Similar(task, PlaceNames.Describe(entry.Position.Value, task).Name,
            request.Task, PlaceNames.Describe(request.Position, request.Task).Name, Flat(entry.Position.Value - request.Position));
    }

    // The server's come after what players ask for.
    private static string Name(TaskRequest request) => request.Server ? "S" : request.From != null ? request.From.SteamID.ToString() : "";

    private static bool IsOn(FlightEntry entry, TaskRequest request)
    {
        if (request.Kind != RequestKind.Task)
            return entry.Escort != (request.Kind == RequestKind.Join) && entry.Leader != null && entry.Leader.Player == request.From && request.From != null;
        if (entry.Mine) return IsOn(request);
        return entry.Player != null && request.Owner != 0 && On.TryGetValue(entry.Player, out var on)
            && on.Number == request.Number && on.Owner == request.Owner;
    }

    private static bool AllDestroyed(HashSet<Unit> targets)
    {
        foreach (Unit unit in targets)
            if (unit != null && !unit.disabled) return false;
        return targets.Count > 0;
    }

    private static void Forget<T>(Dictionary<Player, T> from, FactionHQ hq)
    {
        Left.Clear();
        foreach (Player player in from.Keys)
            if (!TaskSharing.IsTeammate(player, hq)) Left.Add(player);
        foreach (Player player in Left) from.Remove(player);
    }

    internal static float Flat(Vector3 between) => new Vector2(between.x, between.z).magnitude;

    internal static void Reset()
    {
        _ask = _help = null;
        CanCall = CanLead = false;
        All.Clear();
        Asks.Clear();
        Helps.Clear();
        Withs.Clear();
        On.Clear();
        ServerTasks.Reset();
    }
}
