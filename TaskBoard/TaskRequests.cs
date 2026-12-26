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
    internal FlightEntry Maker;     // their aircraft in the list, if they have one
    internal int Number;
    internal FlightTask Task;
    internal bool MakerOn;      // whoever made it has joined it too
    internal GlobalPosition Position;
    internal float Since;       // when it was made, or somebody was last on it
    // What its maker had selected there, or the pilots down there. With all of it destroyed or picked up there is nothing left to ask for.
    internal readonly HashSet<Unit> Targets = new();
    // Everybody on it: those who chose to be, and those flying the same task there anyway.
    internal readonly List<FlightEntry> Joined = new();
    // How many that is, once somebody has taken it on. Whoever asked and only happens to fly it still needs others.
    internal int Players => Joined.Exists(e => MakerOn || e.Player != From) ? Joined.Count : 0;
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
        if (request.From == null) return;
        if (request.Kind == RequestKind.Task) FlightBoard.SetOwnTask(request.Task, request.Position, (request.From.SteamID, request.Number));
        else if (FlightBoard.CanFollow(request.From)) FlightBoard.Follow(request.From, request.Kind != RequestKind.Join);
    }

    internal static bool IsOn(TaskRequest request) =>
        request.Kind == RequestKind.Join ? FlightBoard.IsFollowing(request.From) && !FlightBoard.IsEscorting(request.From)
        : request.Kind != RequestKind.Task ? FlightBoard.IsEscorting(request.From) : request.From != null && FlightBoard.OwnRequest == (request.From.SteamID, request.Number);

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
            requests[from] = new TaskRequest
            {
                From = from, Kind = kind, Number = message.Number, Task = message.Task,
                Position = new GlobalPosition(message.X, 0f, message.Z), Since = Time.unscaledTime
            };
    }

    // After the list of aircraft is made: who is on what, what is over, and in which order it goes.
    internal static void Tick(FactionHQ hq, FlightEntry mine)
    {
        Forget(Asks, hq);
        Forget(Helps, hq);
        Forget(Withs, hq);
        Forget(On, hq);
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
        for (int i = All.Count - 1; i >= 0; i--)
        {
            TaskRequest request = All[i];
            request.Joined.Clear();
            request.MakerOn = false;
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
                    request.MakerOn |= entry == request.Maker;
                    on = true;
                }
            if (!on) All.Find(r => Matches(entry, r))?.Joined.Add(entry);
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

    private static string Name(TaskRequest request) => request.From != null ? request.From.SteamID.ToString() : "";

    private static bool IsOn(FlightEntry entry, TaskRequest request)
    {
        if (request.Kind != RequestKind.Task)
            return entry.Escort != (request.Kind == RequestKind.Join) && entry.Leader != null && entry.Leader.Player == request.From && request.From != null;
        if (entry.Mine) return IsOn(request);
        return entry.Player != null && request.From != null && On.TryGetValue(entry.Player, out var on)
            && on.Number == request.Number && on.Owner == request.From.SteamID;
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
    }
}
