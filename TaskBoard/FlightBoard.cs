using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace TaskBoard;

internal sealed class FlightEntry
{
    internal Aircraft Aircraft;
    internal string Pilot, Airframe;
    internal string Destination;        // a place, or whom it escorts
    internal FlightIntent Intent;
    internal Delivery Delivery;         // what a transport is for, if its pilot has said or it is plainly a capture
    internal string TaskName => Covers ? FlightRules.Name(FlightTask.Escort) : Deliveries.Name(Delivery) ?? FlightRules.Name(Intent.Task);
    // Joined a transport in an aircraft that carries nothing. You become a real escort at once; an older version does not.
    internal bool Covers;
    internal FlightTask ShownTask => Covers ? FlightTask.Escort : Intent.Task;
    // Where an escort is taken by whom it follows, unless that is only a guess or the way home.
    internal FlightEntry Escorted => Escort && Leader is { Position: not null, Area: false, Guessed: false, Escort: false } && Leader.Intent.Phase != FlightPhase.Rtb ? Leader : null;
    internal GlobalPosition? Position;
    internal Unit Target;       // the enemy selected at that position, or at EscortTarget; none for a waypoint
    internal bool Mine, Human, Shared;
    internal bool Chosen;       // its pilot set or joined this task, rather than it being worked out
    internal bool Guessed;      // where to is a guess, though the task is not
    internal bool Area;         // nothing says where to: only an area that would suit it
    internal int? EtaMinutes;
    internal Player Player;
    internal bool AtBase;
    // What others follow: a player from one aircraft to the next, the AI only in this one.
    internal UnityEngine.Object Followed => Human ? Player : Aircraft;
    internal bool Landed;       // on the ground after a flight, rather than before one
    // Groups: who this one joined or escorts, and how deep that puts it in the list.
    internal FlightEntry Leader;
    internal bool Escort;
    internal int Depth;
    // What it has selected on the side: an escort, whose destination is its leader, or anyone going for something that is
    // not what their task is about.
    internal Unit Lock;
    internal GlobalPosition? LockAt;
    internal FlightTask LockTask;
}

// A task somebody chose: yours, or one a teammate shared. Teammates state their own phase.
internal sealed class SetTask
{
    internal FlightTask Task;
    internal GlobalPosition Position;
    internal StationTracker Station = new();
    internal Aircraft Aircraft;
    internal FlightPhase? Declared;
    // Enemies picked for this task so far, to know when they are all gone.
    internal readonly HashSet<Unit> Targets = new();
    internal bool TargetsDestroyed;
    internal float DestroyedAt = -1f;
    internal readonly JobWatch Watch = new();
    // Whose request this answers, by Steam ID, and which.
    internal (ulong Owner, int Number)? Request;
    // And which you take on after that one.
    internal List<(ulong Owner, int Number)> Next;
    internal bool Completed;
    // What it is about, if that is a unit rather than a place. The place is then wherever that is.
    internal UnitTarget Target;
    internal Delivery Delivery;
    // A strike at a place that has turned out to be on ships. Everybody works this out for themselves.
    internal bool OnShips;

    internal SetTask(FlightTask task, GlobalPosition position)
    {
        Task = task;
        Position = position;
    }

    // Joined to somebody's mission, or escorting them: the task and the place are theirs, and follow them.
    // A player, or an aircraft that the AI flies.
    internal UnityEngine.Object Leader;
    internal readonly bool Escort;
    internal bool LeaderFlew, HasPosition;
    // The leader's own task and who comes after them, as last heard, for when they are gone.
    internal SetTask Mission;
    internal float MissionSeen;
    internal ulong[] Heirs;
    // When you took on a request that nobody was on.
    internal float Joined;

    internal SetTask(UnityEngine.Object leader, bool escort)
    {
        Leader = leader;
        Escort = escort;
        Task = escort ? FlightTask.Escort : FlightTask.None;
    }
}

// Works out what each friendly aircraft is doing from what the game already sends every client:
// selected targets, ammunition, gear and position. Only your own side is ever read, and a target is
// placed where your side last knew it to be, so nothing is shown that the game would hide.
internal static class FlightBoard
{
    private sealed class Memory
    {
        internal float AirborneSince = -1f, LastTarget;
        internal float Air, Surface, Radar;     // ordnance at take-off
        internal bool HadAir, HadSurface;
        internal bool Flown;
        internal (int X, int Z)? Area;
        internal float HomewardSince = -1f;
        internal TargetKind Attacked;           // the last target on the ground or at sea, where it was then known to be
        internal GlobalPosition AttackedAt;
        internal float AttackedTime;
    }

    internal static readonly List<FlightEntry> Entries = new();
    // How many of them, from the first, are you and the group you are in. None while you have no aircraft.
    internal static int OwnGroup { get; private set; }
    internal static event Action Changed;

    private static readonly Dictionary<Aircraft, Memory> Seen = new();
    private static readonly List<Aircraft> Gone = new();
    private static MissionManager _mission;
    private static bool _emptied;       // messages left over from the last mission have been dropped
    private static FactionHQ _side;
    private static float _next;
    private static bool _warned;

    private static SetTask _own;
    private static readonly Dictionary<Player, SetTask> Shared = new();
    private static readonly List<Player> Left = new();
    internal static bool HasOwnTask => _own != null;

    internal static (ulong Owner, int Number)? OwnRequest => _own?.Request;
    // Read everything again at the next frame.
    internal static void Hurry() => _next = 0f;

    // A task of your own takes an aircraft to fly it in, though it may still be parked.
    internal static bool CanSetOwn => GameManager.GetLocalPlayer<Player>(out var me) && me.Aircraft != null && !me.Aircraft.disabled;

    internal static bool CanCarry => GameManager.GetLocalPlayer<Player>(out var me) && me.Aircraft != null && IsCarrier(me.Aircraft);

    internal static void SetOwnTask(FlightTask task, GlobalPosition position, (ulong Owner, int Number)? request = null, Unit unit = null,
        Delivery delivery = Delivery.None)
    {
        if (!CanSetOwn) return;
        if (task == FlightTask.Transport && !CanCarry)
        {
            HelpKey.Say("Your aircraft carries no cargo");
            return;
        }
        _own = new SetTask(task, DownedPilots.Snap(task, position)) { Request = request, Delivery = delivery, Joined = request.HasValue ? Time.unscaledTime : 0f, Target = unit != null ? UnitTarget.For(unit, task, SceneSingleton<DynamicMap>.i.HQ) : null };
        TaskSharing.Announce(_own);
        _next = 0f;
    }

    // What you joined has moved on. No news for the team's chat. A task about a unit follows that by itself.
    internal static void MoveOwn((ulong Owner, int Number) request, GlobalPosition position, float beyond)
    {
        if (OwnRequest == request && _own.Target == null && TaskRequests.Flat(_own.Position - position) > beyond) _own.Position = position;
    }

    // Joining somebody who has joined a mission themself is joining its leader. `quiet` for no line of team chat.
    internal static void Follow(UnityEngine.Object leader, bool escort, (ulong Owner, int Number)? request = null, bool quiet = false)
    {
        if (!CanSetOwn) return;
        if (!escort && leader is Player player) leader = Leadership.Root(player);
        if (!CanFollow(leader)) return;
        _own = new SetTask(leader, escort) { Request = request };
        if (!quiet) TaskSharing.Announce(_own);
        _next = 0f;
    }

    internal static void TakeOver(SetTask own) => _own = own;

    // Whose mission a teammate has joined, if it is a player's.
    internal static Player LeaderOf(Player player) =>
        Shared.TryGetValue(player, out SetTask task) && !task.Escort && task.Leader is Player leader && leader != null ? leader : null;

    // The task a teammate has set for themself, rather than joined.
    internal static SetTask MissionOf(Player player) => Shared.TryGetValue(player, out SetTask task) && task.Leader is null && !task.Escort ? task : null;

    // Somebody else's delivery there is not yours, unless you are on a request, which anybody can do.
    private static bool IsWithMe(Player player) => GameManager.GetLocalPlayer<Player>(out var me) && (player == me || LeaderOf(player) == me);

    internal static void CollectJoined(Player leader, List<ulong> joined)
    {
        foreach (var shared in Shared)
            if (shared.Key != null && shared.Key.Aircraft != null && !shared.Key.Aircraft.disabled && LeaderOf(shared.Key) == leader
                && !Entries.Exists(e => e.Covers && e.Player == shared.Key)) joined.Add(shared.Key.SteamID);
    }

    // Everybody else who has joined or escorts the leader you are with, or you if you lead.
    internal static readonly List<Aircraft> Companions = new();

    private static void CollectCompanions()
    {
        Companions.Clear();
        FlightEntry mine = Entries.Find(e => e.Mine);
        if (mine == null) return;
        FlightEntry leader = mine.Leader ?? mine;
        foreach (FlightEntry entry in Entries)
            if (!entry.Mine && entry.Leader == leader) Companions.Add(entry.Aircraft);
    }

    // Every enemy that somebody else in the air has selected, unless they are on their way home.
    internal static readonly HashSet<Unit> Targeted = new();
    // Those of them that somebody you are with has selected, what they have in the air, and the enemies that is going for.
    // Shots also has your own.
    internal static readonly HashSet<Unit> GroupTargeted = new(), GroupShotAt = new();
    internal static Dictionary<Missile, (Unit Target, bool Mine)> Shots = new();
    private static Dictionary<Missile, (Unit Target, bool Mine)> _shotsBefore = new();
    private static readonly HashSet<Aircraft> WithYou = new();

    private static void CollectTargeted(FactionHQ hq)
    {
        ClearTargeted();
        if (Entries.Find(e => e.Mine)?.Leader is { } leader) WithYou.Add(leader.Aircraft);
        WithYou.UnionWith(Companions);
        foreach (FlightEntry entry in Entries)
        {
            if (entry.Mine || entry.Intent.Phase is FlightPhase.Ground or FlightPhase.Rtb) continue;
            bool with = WithYou.Contains(entry.Aircraft);
            foreach (Unit unit in entry.Aircraft.weaponManager.GetTargetList())
            {
                if (!IsEnemy(unit, hq)) continue;
                Targeted.Add(unit);
                if (with) GroupTargeted.Add(unit);
            }
        }
    }

    private static bool IsEnemy(Unit unit, FactionHQ hq) =>
        unit != null && !unit.disabled && unit is not PilotDismounted && unit.NetworkHQ != null && unit.NetworkHQ != hq;

    // Every frame: a missile may let go of its target as soon as it is off the rail. Whoever fired may have moved on to the
    // next target, or be on their way home.
    internal static void CollectShots()
    {
        (Shots, _shotsBefore) = (_shotsBefore, Shots);
        Shots.Clear();
        GroupShotAt.Clear();
        if (WithYou.Count == 0 && Targeted.Count == 0) return;
        Aircraft own = GameManager.GetLocalPlayer<Player>(out var me) ? me.Aircraft : null;
        foreach (Unit unit in UnitRegistry.allUnits)
        {
            if (unit is not Missile missile || missile == null || missile.disabled || !UnitRegistry.TryGetUnit(missile.ownerID, out Unit owner)
                || owner is not Aircraft from || from != own && !WithYou.Contains(from)) continue;
            // Those for ground targets let go of theirs whenever they cannot see it. One that an aircraft shook off is gone.
            if (!UnitRegistry.TryGetUnit(missile.targetID, out Unit target))
            {
                if (!_shotsBefore.TryGetValue(missile, out var before) || before.Target is Aircraft or Missile) continue;
                target = before.Target;
            }
            if (!IsEnemy(target, from.NetworkHQ)) continue;
            Shots[missile] = (target, from == own);
            if (from != own) GroupShotAt.Add(target);
        }
    }

    private static void ClearTargeted()
    {
        Targeted.Clear();
        GroupTargeted.Clear();
        WithYou.Clear();
    }

    internal static bool IsFollowing(UnityEngine.Object leader) => _own != null && _own.Leader == leader;
    internal static bool IsEscorting(UnityEngine.Object leader) => leader != null && IsFollowing(leader) && _own.Escort;

    // Not somebody who is following you, directly or through others.
    internal static bool CanFollow(UnityEngine.Object leader)
    {
        if (!GameManager.GetLocalPlayer<Player>(out var me)) return false;
        for (int i = 0; i < 16 && leader != null; i++)
        {
            if (leader == me) return false;
            leader = leader is Player player && Shared.TryGetValue(player, out SetTask task) ? task.Leader : null;
        }
        return true;
    }

    internal static void ClearOwnTask()
    {
        if (_own is { Leader: null }) Leadership.Leave();
        _own = null;
        _next = 0f;
    }

    // Which unit a teammate's task is about, by the number the game gives it. Comes apart from the task, before or after it.
    private static readonly Dictionary<Player, uint> SharedUnits = new();

    internal static void SetSharedUnit(Player player, uint unit)
    {
        if (unit == 0) SharedUnits.Remove(player);
        else SharedUnits[player] = unit;
    }

    // The same for what their transport is for.
    private static readonly Dictionary<Player, Delivery> SharedDeliveries = new();

    internal static void SetSharedDelivery(Player player, Delivery delivery) => SharedDeliveries[player] = delivery;

    internal static SetTask OwnTask => _own;
    internal static UnitTarget OwnTarget => _own is { Leader: null, Target: { Gone: false } target } ? target : null;
    // Every unit your task was about is destroyed.
    internal static bool OwnOver => _own is { TargetsDestroyed: true };

    // What the number stands for, if it is something your side knows of that fits the task. Keeps what it had already.
    internal static UnitTarget Resolve(UnitTarget known, uint number, FlightTask task, FactionHQ hq)
    {
        if (number == 0) return null;
        if (known != null && known.Unit is { } unit && unit != null && unit.persistentID.Id == number) return known;
        return UnitRegistry.TryGetUnit(new PersistentID { Id = number }, out Unit found) ? UnitTarget.For(found, task, hq) ?? known : known;
    }

    internal static void SetShared(Player player, SetTask task)
    {
        if (task == null) Shared.Remove(player);
        else Shared[player] = task;
    }

    internal static void Tick()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 1f;
        MissionManager mission = NetworkSceneSingleton<MissionManager>.i;
        // As soon as a mission is over, so that what comes in while the next one loads is kept.
        if (mission == null || mission != _mission)
        {
            if (!_emptied) TaskSharing.DropUnread();
            _emptied = mission == null;
        }
        if (mission != _mission)
        {
            _mission = mission;
            Seen.Clear();
            Entries.Clear();
            Shared.Clear();
            SharedUnits.Clear();
            SharedDeliveries.Clear();
            _own = null;
            _side = null;
            TaskSharing.Reset();
            TaskRequests.Reset();
        }
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        if (!Plugin.TaskScreen.Value || mission == null || MissionManager.Runner == null
            || map == null || map.HQ == null)
        {
            if (Entries.Count == 0 && TaskRequests.All.Count == 0) return;
            Entries.Clear();
            Companions.Clear();
            ClearTargeted();
            TaskRequests.All.Clear();
            Changed?.Invoke();
            return;
        }
        try
        {
            if (_side != map.HQ)
            {
                // Changing sides: the old side's plans stay with it.
                _side = map.HQ;
                Shared.Clear();
                SharedUnits.Clear();
                SharedDeliveries.Clear();
                _own = null;
                TaskSharing.Reset();
                TaskRequests.Reset();
            }
            // Your task ends with the aircraft it was flown in.
            // Ejecting counts too, even while the empty aircraft flies on.
            if (!CanSetOwn || _own?.Aircraft is { } flown && (flown == null || flown.disabled
                || GameManager.GetLocalPlayer<Player>(out var me) && me.Aircraft != flown)) _own = null;
            // Whom you followed has answered your call for help: from now on they follow you.
            if (TaskRequests.Calling && _own?.Leader is Player lead && !CanFollow(lead)) _own = null;
            Leadership.Tick(map.HQ);
            Rebuild(map.HQ);
            // Whoever you joined flies a transport, now or from the start, and you have nothing to bring. The delivery is not
            // yours to take over, nor is the request for it.
            if (_own?.Leader is { } carrier && Entries.Exists(e => e.Mine && e.Covers)) Follow(carrier, true);
            if (_own is { Leader: null } set && set.Watch.Done(set.Task, set.Delivery, set.Position, map.HQ, set.Request == null ? IsWithMe : null))
            {
                _own = null;
                TaskRequests.CompleteOwn(set);
                Hurry();
            }
            TaskRequests.Tick(map.HQ, Entries.Find(e => e.Mine));
            Changed?.Invoke();
            TaskSharing.Tick(map.HQ, _own, Entries.Find(e => e.Mine));
        }
        catch (Exception e)
        {
            // Never let this take the rest of the HUD's frame with it.
            if (!_warned) Plugin.Logger.LogWarning("Task screen: " + e);
            _warned = true;
        }
    }

    private static void Rebuild(FactionHQ hq)
    {
        Entries.Clear();
        Followers.Clear();
        AreaGuess.Collect(hq);
        PlaceNames.Collect(hq);
        DownedPilots.Collect(hq);
        GameManager.GetLocalPlayer<Player>(out var me);
        foreach (PersistentID id in hq.factionUnits)
            if (UnitRegistry.TryGetUnit(id, out Unit unit) && unit is Aircraft aircraft
                && !aircraft.disabled && aircraft.definition != null && aircraft.weaponManager != null)
            {
                bool mine = me != null && me.Aircraft == aircraft;
                if (SetFor(aircraft, mine)?.Leader != null) Followers.Add(aircraft);
                else Entries.Add(Read(aircraft, hq, mine, null));
            }
        ReadFollowers(hq, me);
        Entries.Sort(Compare);
        Group();
        CollectCompanions();
        CollectTargeted(hq);

        Gone.Clear();
        foreach (Aircraft aircraft in Seen.Keys)
            if (aircraft == null || aircraft.disabled) Gone.Add(aircraft);
        foreach (Aircraft aircraft in Gone) Seen.Remove(aircraft);
        Left.Clear();
        foreach (Player player in Shared.Keys)
            if (player == null || player.HQ != hq) Left.Add(player);
        foreach (Player player in Left) Shared.Remove(player);
        Left.Clear();
        foreach (Player player in SharedUnits.Keys)
            if (player == null || player.HQ != hq) Left.Add(player);
        foreach (Player player in Left) SharedUnits.Remove(player);
    }

    private static readonly List<Aircraft> Followers = new();
    private static readonly List<FlightEntry> Ordered = new();

    private static SetTask SetFor(Aircraft aircraft, bool mine)
    {
        if (mine) return _own;
        return aircraft.Player != null && Shared.TryGetValue(aircraft.Player, out SetTask set) ? set : null;
    }

    private static void Drop(Aircraft aircraft, bool mine)
    {
        if (mine) _own = null;
        else Shared.Remove(aircraft.Player);
    }

    // A follower is read after the one it follows, who may be following somebody in turn.
    private static void ReadFollowers(FactionHQ hq, Player me)
    {
        while (Followers.Count > 0)
        {
            bool progress = false;
            for (int i = Followers.Count - 1; i >= 0; i--)
            {
                Aircraft aircraft = Followers[i];
                bool mine = me != null && me.Aircraft == aircraft;
                UnityEngine.Object leader = SetFor(aircraft, mine).Leader;
                if (Followers.Exists(a => a.Player == leader)) continue;
                Entries.Add(Read(aircraft, hq, mine, Entries.Find(e => e.Followed == leader)));
                Followers.RemoveAt(i);
                progress = true;
            }
            if (progress) continue;
            // Following each other in a circle: nobody leads, so let one of them go. First whoever calls for help, as
            // the one they followed is on the way to them.
            int loose = Followers.FindIndex(a => TaskRequests.IsCalling(a.Player) && Followers.Exists(b =>
                SetFor(b, me != null && me.Aircraft == b) is { Escort: true } set && set.Leader == a.Player));
            Aircraft last = Followers[loose < 0 ? Followers.Count - 1 : loose];
            bool own = me != null && me.Aircraft == last;
            Followers.Remove(last);
            Drop(last, own);
            Entries.Add(Read(last, hq, own, null));
        }
    }

    // Followers go under their leader. The group you are in goes first, then those with somebody who has Task Board.
    private static void Group()
    {
        Ordered.Clear();
        FlightEntry mine = Entries.Find(e => e.Mine);
        while (mine?.Leader != null) mine = mine.Leader;
        if (mine != null) AddGroup(mine, 0);
        OwnGroup = Ordered.Count;
        foreach (bool first in new[] { true, false })
            foreach (FlightEntry entry in Entries)
                if (entry.Leader == null && entry != mine && AnyMod(entry) == first) AddGroup(entry, 0);
        Entries.Clear();
        Entries.AddRange(Ordered);
    }

    private static bool AnyMod(FlightEntry leader)
    {
        if (TaskSharing.HasMod(leader.Player)) return true;
        foreach (FlightEntry entry in Entries)
            if (entry.Leader == leader && AnyMod(entry)) return true;
        return false;
    }

    private static void AddGroup(FlightEntry leader, int depth)
    {
        leader.Depth = depth;
        Ordered.Add(leader);
        foreach (FlightEntry entry in Entries)
            if (entry.Leader == leader) AddGroup(entry, depth + 1);
    }

    private static int Compare(FlightEntry a, FlightEntry b)
    {
        if (a.Mine != b.Mine) return a.Mine ? -1 : 1;
        if (a.Human != b.Human) return a.Human ? -1 : 1;
        bool mod = TaskSharing.HasMod(a.Player);
        if (mod != TaskSharing.HasMod(b.Player)) return mod ? -1 : 1;
        int byName = string.CompareOrdinal(a.Human ? a.Pilot : a.Airframe, b.Human ? b.Pilot : b.Airframe);
        return byName != 0 ? byName : a.Aircraft.persistentID.GetHashCode().CompareTo(b.Aircraft.persistentID.GetHashCode());
    }

    private static FlightEntry Read(Aircraft aircraft, FactionHQ hq, bool mine, FlightEntry leader)
    {
        GlobalPosition here = aircraft.GlobalPosition();
        Player player = aircraft.Player;
        var entry = new FlightEntry
        {
            Aircraft = aircraft, Player = player, Mine = mine, Human = player != null,
            Pilot = player != null ? player.GetDisplayName(PlayerNameContext.Other) : "AI",
            Airframe = aircraft.definition.unitName
        };
        var facts = new FlightFacts { Human = entry.Human, OnGround = aircraft.radarAlt < 1f };
        entry.AtBase = facts.OnGround && hq.AnyNearAirbase(aircraft.transform.position, out _);
        SetTask set = SetFor(aircraft, mine);
        entry.Shared = !mine && set != null;
        Memory memory = Remember(aircraft);
        Unit target = Target(aircraft, hq, PrefersAir(set, memory), out GlobalPosition targetPosition);
        if (LaserTarget(aircraft, hq) is { } missile && missile != null)
        {
            facts.Lasing = true;
            if (hq.TryGetKnownPosition(missile, out GlobalPosition missilePosition))
            {
                target = missile;
                targetPosition = missilePosition;
            }
        }
        if (target != null)
        {
            facts.Target = Kind(target);
            facts.TargetDistance = FastMath.Distance(here, targetPosition);
            facts.Asked = facts.Target == TargetKind.Air && TaskRequests.IsToIntercept(target);
        }
        PilotDismounted pilot = null;
        GlobalPosition pilotPosition = default;
        if (entry.Human && (pilot = DownedPilots.For(aircraft, hq, target != null, out pilotPosition)) != null)
        {
            facts.Rescue = true;
            facts.RescueDistance = Flat(here - pilotPosition).magnitude;
        }
        ReadWeapons(aircraft, target, memory, ref facts);
        ReadAttack(memory, here, targetPosition, entry.AtBase, ref facts);

        Airbase home = LandingQuery.TryGet(aircraft, out RunwayQuery query)
            ? hq.GetNearestAirbase(aircraft.transform.position, query) : null;
        bool objective = TransportGuess.TryNearestObjective(hq, here, out GlobalPosition closest);
        facts.HasObjective = objective;
        facts.ObjectiveDistance = objective ? FastMath.Distance(here, closest) : 0f;
        ReadReturn(aircraft, home, target != null || facts.Rescue, memory, ref facts);
        entry.Landed = facts.OnGround && memory.Flown;

        if (set != null)
        {
            // By reference: a leader who has left the game still has to be let go of.
            bool finished = set.Leader is not null && !Track(set, leader);
            if (set.Leader is null) TrackUnit(set, aircraft, player, hq, mine);
            if (!finished) entry.Intent = SetIntent(set, aircraft, hq, here, facts, memory, entry.AtBase, leader, out finished);
            if (finished)
            {
                Drop(aircraft, mine);
                if (set.Completed) TaskRequests.CompleteOwn(set);
                entry.Shared = false;
                set = null;
            }
        }
        entry.Chosen = set != null;
        entry.Intent = set == null ? FlightRules.Resolve(facts) : FlightRules.WhileSet(entry.Intent, facts);
        if (set?.Leader != null)
        {
            entry.Leader = leader;
            entry.Escort = set.Escort;
        }

        FlightTask task = entry.Intent.Task;
        if (set != null && task == FlightTask.Transport) entry.Delivery = set.Delivery;
        entry.Covers = entry.Leader != null && !entry.Escort && task == FlightTask.Transport && !IsCarrier(aircraft);
        if (task == FlightTask.Csar)
        {
            target = pilot;
            targetPosition = pilotPosition;
        }
        bool aside = entry.Human && FlightRules.IsAside(task, facts.Target);
        if (target != null && entry.Intent.Phase != FlightPhase.Rtb && (entry.Escort || aside && facts.WeaponRange > 0f))
        {
            entry.Lock = target;
            entry.LockAt = targetPosition;
            entry.LockTask = FlightRules.TaskAgainst(facts.Target);
        }
        if (entry.Intent.Phase == FlightPhase.Rtb)
        {
            if (home != null) Aim(entry, home.center.GlobalPosition(), FlightRules.PlaceName(home.SavedAirbase.DisplayName));
        }
        else if (entry.Escort)
        {
            Aim(entry, set.Position, leader.Human ? leader.Pilot : "AI " + FlightRules.Nickname(leader.Airframe));
            entry.Target = target;
        }
        // A unit they set their task on comes before whatever else they select on the way. Staying with a ship does not.
        else if (set is { Leader: null, Target: { Gone: false } on } && (on.Sort != UnitSort.OwnShip || target == null))
        {
            entry.Target = on.Unit;
            Aim(entry, on.Position, PlaceNames.OfTarget(on.Unit, on.Position, task));
        }
        // Whatever a player has selected is where their line goes, as long as their task could be about it.
        else if (target != null && !aside && task is not (FlightTask.Transport or FlightTask.Awacs) && (entry.Human || !entry.Intent.Likely && !FlightRules.IsDrones(task)))
        {
            entry.Target = target;
            Aim(entry, targetPosition, PlaceNames.OfTarget(target, targetPosition, task));
        }
        else if (set != null)
        {
            if (set.Leader == null) Aim(entry, set.Position, PlaceNames.InList(set.Position, task));
            else if (set.HasPosition)
            {
                bool shown = leader.Position.HasValue && !leader.Area;
                if (shown && !leader.Escort) entry.Target = leader.Target;
                Aim(entry, set.Position, shown ? leader.Destination : PlaceNames.InList(set.Position, task));
            }
        }
        else if ((task == FlightTask.Transport || FlightRules.IsDrones(task)) && !facts.OnGround
            && TransportGuess.TryGuess(aircraft, hq, entry.Human, out GlobalPosition delivery, out string place))
        {
            entry.Guessed = true;
            Aim(entry, delivery, place);
        }
        else if (objective && !entry.Human && !facts.OnGround && task != FlightTask.Transport)
            Aim(entry, closest, PlaceNames.InList(closest, task));
        else if (!facts.OnGround && FlightRules.IsAttack(task) && FlightRules.StillAttacking(facts))
        {
            entry.Guessed = true;
            Aim(entry, memory.AttackedAt, PlaceNames.InList(memory.AttackedAt, task));
        }
        // Every aircraft in the air gets a line, if only a guess, unless it has the one to its leader.
        if (!entry.Position.HasValue && !facts.OnGround && entry.Leader == null)
        {
            GlobalPosition area = AreaGuess.Guess(aircraft,
                entry.Intent.Phase == FlightPhase.Rtb ? FlightTask.Rtb : task, ref memory.Area);
            entry.Guessed = entry.Area = true;
            Aim(entry, area, PlaceNames.InList(area, task));
        }
        entry.EtaMinutes = Eta(entry, here);
        // On the ground it has no destination: it may be taking the base it landed at.
        if (set == null && task == FlightTask.Transport && !entry.Area
            && TransportGuess.IsCapture(aircraft, hq, entry.Position ?? here, out GlobalPosition taking, out string taken))
        {
            entry.Delivery = Delivery.Capture;
            entry.Guessed = true;
            Aim(entry, taking, taken);
        }
        if (set != null || !entry.Human || Plugin.GuessTasks.Value) return entry;
        // A player who has set nothing has nothing: no task, and nowhere to point at.
        entry.Intent = new FlightIntent(FlightTask.None, entry.Intent.Phase == FlightPhase.Ground ? FlightPhase.Ground : FlightPhase.EnRoute);
        entry.Delivery = Delivery.None;
        entry.Position = entry.LockAt = null;
        entry.Target = entry.Lock = null;
        entry.EtaMinutes = null;
        entry.Guessed = entry.Area = false;
        return entry;
    }

    // Live for every aircraft that is known to be going somewhere, at its airframe's cruise speed.
    private static int? Eta(FlightEntry entry, GlobalPosition here)
    {
        if (!entry.Position.HasValue || entry.Area || entry.Intent.Phase is not (FlightPhase.EnRoute or FlightPhase.Rtb)) return null;
        AircraftInfo info = entry.Aircraft.definition.aircraftInfo;
        return info == null ? null : FlightRules.Eta(Flat(entry.Position.Value - here).magnitude, FlightRules.CruiseSpeed(info.maxSpeed));
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

    private static void Aim(FlightEntry entry, GlobalPosition position, string name)
    {
        entry.Position = position;
        entry.Destination = name;
    }

    // Brings a follower's task up to date with its leader. False when there is nothing left to follow.
    private static bool Track(SetTask set, FlightEntry leader)
    {
        if (leader == null || set.Leader == null || set.LeaderFlew && leader.AtBase)
        {
            // The leader is down. An escort is over; a mission can still be flown without them.
            set.Leader = null;
            return !set.Escort && set.HasPosition && set.Task is not (FlightTask.None or FlightTask.Escort);
        }
        set.LeaderFlew |= leader.Intent.Phase != FlightPhase.Ground;
        if (set.Escort)
        {
            set.Position = leader.Aircraft.GlobalPosition();
            return true;
        }
        if (leader.Intent.Phase == FlightPhase.Rtb) return true;
        set.Delivery = leader.Delivery;
        if (leader.Intent.Task != FlightTask.None) set.Task = FlightRules.ForWingman(leader.Intent.Task);
        if (leader.Position.HasValue && !leader.Area)
        {
            if (set.HasPosition && Flat(leader.Position.Value - set.Position).magnitude > FlightRules.TargetArea)
                set.Station.Redirect();
            set.Position = leader.Position.Value;
            set.HasPosition = true;
        }
        return true;
    }

    // Brings a task about a unit up to date with that unit, or the next one like it.
    private static void TrackUnit(SetTask set, Aircraft aircraft, Player player, FactionHQ hq, bool mine)
    {
        if (!mine) set.Delivery = SharedDeliveries.TryGetValue(player, out Delivery delivery) ? delivery : Delivery.None;
        if (!mine) set.Target = Resolve(set.Target, SharedUnits.TryGetValue(player, out uint number) ? number : 0, set.Task, hq);
        if (set.Target == null) return;
        bool chosen = mine && set.Target.Follow(aircraft.weaponManager.GetTargetList(), hq);
        if (set.Target.Update(hq, mine) || chosen)
        {
            if (Flat(set.Target.Position - set.Position).magnitude > FlightRules.TargetArea) set.Station.Redirect();
            HelpKey.Say($"{FlightRules.Name(set.Task)} moved on to {(chosen ? "your target," : "the next")} {UnitTarget.Name(set.Target.Unit)}");
        }
        set.Position = set.Target.Position;
    }

    // Which of several selected targets says most about the task. Null when there is nothing to go by.
    private static bool? PrefersAir(SetTask set, Memory memory)
    {
        if (set != null && set.Task is not (FlightTask.None or FlightTask.Escort))
            return set.Task is FlightTask.Intercept or FlightTask.Cap or FlightTask.DroneCap || FlightRules.IsSupport(set.Task);
        return memory.HadAir || memory.HadSurface ? FlightRules.IsFighter(memory.Air, memory.Surface, memory.Radar) : null;
    }

    private static FlightIntent SetIntent(SetTask set, Aircraft aircraft, FactionHQ hq, GlobalPosition here,
        in FlightFacts facts, Memory memory, bool atBase, FlightEntry leader, out bool finished)
    {
        if (set.Aircraft != aircraft)
        {
            set.Aircraft = aircraft;
            set.Station = new StationTracker();
            set.Declared = null;
            if (set.TargetsDestroyed)
            {
                // Nothing left for the next aircraft to attack.
                finished = true;
                return default;
            }
        }
        bool attack = FlightRules.IsAttack(set.Task);
        bool rescue = set.Task == FlightTask.Csar;
        // Over once everybody there has been picked up.
        if (rescue && set.Leader == null) DownedPilots.AddNear(set.Position, set.Targets);
        bool own = set == _own && set.Leader == null, suppress = own && set.Task == FlightTask.Sead && set.Target == null;
        if (suppress) UnitTarget.AddAirDefences(set.Position, set.Targets, hq);
        bool chasing = set.Target is { Gone: false };
        bool engaged = attack && (set.Target != null ? chasing && aircraft.weaponManager.GetTargetList().Contains(set.Target.Unit) : Engaged(set, aircraft, hq));
        set.TargetsDestroyed = set.Target != null ? attack && !chasing : set.Targets.Count > 0 && !engaged && !AnyAlive(set.Targets);
        bool joined = set.Leader != null && !set.Escort;
        // Joined to somebody who has not said or shown where they are going: on the way until they do.
        float distance = joined && !set.HasPosition ? float.MaxValue : Flat(here - set.Position).magnitude;
        // Targets are spread around the point, and a wingman may have found some of their own.
        if (attack && !chasing && set.Task != FlightTask.Intercept && facts.LastTarget != TargetKind.None
            && (joined || Flat(memory.AttackedAt - set.Position).magnitude <= FlightRules.TargetArea))
            distance = Mathf.Min(distance, facts.LastTargetDistance);
        FlightPhase phase = set.Station.Update(new StationFacts
        {
            Distance = distance,
            Radius = FlightRules.StationRadius(set.Task, facts),
            Attack = attack,
            Engaged = engaged,
            // A leader going home does not send home a wingman who still has weapons.
            Over = set.TargetsDestroyed || joined && leader.Intent.Phase == FlightPhase.Rtb,
            Following = set.Task == FlightTask.Escort || chasing,
            Homeward = facts.HeadingHome,
            Working = FlightRules.IsSupport(set.Task) && facts.RadarOn && !facts.Landing,
            // Following somebody, it is your own main weapons that count, not the ones their task needs.
            Winchester = FlightRules.NeedsWeapons(set.Task) && (FlightRules.Winchester(facts) || !engaged
                && FlightRules.Spent(set.Leader != null ? FlightRules.LikelyTask(facts) : set.Task, facts)),
            OnGround = facts.OnGround,
            AtBase = atBase
        }, Time.timeSinceLevelLoad);
        // Down beside the pilot is the job itself.
        if (rescue && phase == FlightPhase.Ground && !atBase && distance <= FlightRules.StationRadius(set.Task, facts)) phase = FlightPhase.Active;
        finished = set.Station.Finished;
        // The unit it was about is gone, or every air defence there, and there has been time for another one to turn up.
        // Teammates hear of it from whoever's task it is.
        if (!set.TargetsDestroyed) set.DestroyedAt = -1f;
        else if (set.DestroyedAt < 0f) set.DestroyedAt = Time.timeSinceLevelLoad;
        else if (own && (suppress || rescue || set.Target != null) && Time.timeSinceLevelLoad - set.DestroyedAt > UnitRules.LookSeconds)
        {
            finished = true;
            set.Completed = !rescue || !DownedPilots.AnyDead(set.Targets);
        }
        bool strike = set is { Task: FlightTask.Strike, Leader: null, Target: null };
        set.OnShips = strike && FlightRules.IsOnShips(facts.Target, set.OnShips);
        return new FlightIntent(set.OnShips ? FlightTask.AntiShip : set.Task, set.Declared ?? phase);
    }

    // Whether a live enemy belonging to this task is selected; every one that is gets remembered.
    private static bool Engaged(SetTask set, Aircraft aircraft, FactionHQ hq)
    {
        bool engaged = false;
        foreach (Unit unit in aircraft.weaponManager.GetTargetList())
        {
            if (unit == null || unit.disabled || unit.definition == null || unit.NetworkHQ == null || unit.NetworkHQ == hq
                || !hq.TryGetKnownPosition(unit, out GlobalPosition position)) continue;
            if (unit is PilotDismounted) continue;
            TargetKind kind = Kind(unit);
            bool air = kind == TargetKind.Air;
            if (set.Task == FlightTask.Intercept ? !air
                : air || set.Task == FlightTask.Sead && kind == TargetKind.Surface || Flat(position - set.Position).magnitude > FlightRules.TargetArea) continue;
            set.Targets.Add(unit);
            engaged = true;
        }
        return engaged;
    }

    private static bool AnyAlive(HashSet<Unit> units)
    {
        foreach (Unit unit in units)
            if (unit != null && !unit.disabled) return true;
        return false;
    }

    // The first selected enemy of the preferred sort your side has a position for, or else the first of any.
    private static Unit Target(Aircraft aircraft, FactionHQ hq, bool? air, out GlobalPosition position)
    {
        Unit first = null;
        position = default;
        foreach (Unit unit in aircraft.weaponManager.GetTargetList())
        {
            if (unit == null || unit.disabled || unit.definition == null || unit.NetworkHQ == null || unit.NetworkHQ == hq
                || unit is PilotDismounted && aircraft.Player != null && DownedPilots.CanRecover(aircraft)
                || !hq.TryGetKnownPosition(unit, out GlobalPosition known)) continue;
            bool preferred = !air.HasValue || air.Value == (Kind(unit) == TargetKind.Air);
            if (first != null && !preferred) continue;
            first = unit;
            position = known;
            if (preferred) break;
        }
        return first;
    }

    internal static TargetKind Kind(Unit unit)
    {
        if (unit is Aircraft || unit is Missile) return TargetKind.Air;
        if (unit is Ship) return TargetKind.Ship;
        TypeIdentity type = unit.definition.typeIdentity;
        RoleIdentity role = unit.definition.roleIdentity;
        return type.radar > 0f && type.radar >= type.surface || UnitRules.IsAirDefence(role.antiAir, role.antiSurface) ? TargetKind.Radar : TargetKind.Surface;
    }

    private static Memory Remember(Aircraft aircraft)
    {
        if (!Seen.TryGetValue(aircraft, out Memory memory))
            Seen[aircraft] = memory = new Memory { LastTarget = Time.timeSinceLevelLoad };
        return memory;
    }

    // What you have aboard now. Parked, a spent weapon counts too, as it can be reloaded.
    // Null without an aircraft, when there is nothing to go by.
    internal static Load? OwnLoad()
    {
        if (!GameManager.GetLocalPlayer<Player>(out var me) || me.Aircraft is not { } aircraft || aircraft == null || aircraft.disabled)
            return null;
        var load = new Load();
        bool parked = aircraft.radarAlt < 1f;
        foreach (WeaponStation station in aircraft.weaponStations)
        {
            WeaponInfo info = station.WeaponInfo;
            if (info == null || info.jato) continue;
            RoleIdentity role = info.effectiveness;
            // Hooks, jammers and lasers have nothing to run out of, and the game counts no ammunition for a laser.
            bool endless = info.sling || info.jammer
                || FlightRules.IsDefence(info.gun, role.antiAir, role.antiSurface, role.antiRadar, role.antiMissile);
            if (!endless && station.Ammo <= 0 && !(parked && station.FullAmmo > 0)) continue;
            if (info.mountedUnit)
            {
                if (FlightRules.DroneTask(info.weaponName, FlightTask.None) == FlightTask.DroneCap) load.CapDrones = true;
                else load.StrikeDrones = true;
            }
            else if (station.Cargo || info.cargo || info.troops || info.sling) load.Cargo = true;
            else if (info.jammer) load.Jammer = true;
            else load.AddWeapon(info.gun, role.antiAir, role.antiSurface, role.antiRadar, role.antiMissile);
        }
        load.Radar = HasRadar(aircraft);
        load.Rescue = DownedPilots.CanRecover(aircraft);
        return load;
    }

    // Fitted to bring something, also once that is dropped.
    private static bool IsCarrier(Aircraft aircraft) => aircraft.weaponStations.Exists(s => s.WeaponInfo is { } info && info != null
        && !info.mountedUnit && (s.Cargo || info.cargo || info.troops || info.sling));

    private static bool HasRadar(Aircraft aircraft)
    {
        foreach (HardpointSet set in aircraft.weaponManager.hardpointSets)
            if (set?.mount.WeaponMount is { } fitted && fitted != null && fitted.radar) return true;
        return false;
    }

    // The missile an anti-missile laser is on, whether its turret or its crew picked it, or else one the crew
    // has selected. The game tells every player what each weapon station is aimed at.
    private static Missile LaserTarget(Aircraft aircraft, FactionHQ hq)
    {
        bool aboard = false;
        foreach (WeaponStation station in aircraft.weaponStations)
        {
            bool laser = false;
            foreach (Weapon weapon in station.Weapons)
            {
                if (weapon is not Laser || weapon == null) continue;
                laser = aboard = true;
                if (Live(weapon.GetTarget()) is { } aimed) return aimed;
            }
            if (!laser) continue;
            foreach (Turret turret in station.Turrets)
                if (turret != null && Live(turret.GetTarget()) is { } tracked) return tracked;
        }
        if (!aboard) return null;
        foreach (Unit unit in aircraft.weaponManager.GetTargetList())
            if (Live(unit) is { } selected && selected.NetworkHQ != hq) return selected;
        return null;

        static Missile Live(Unit unit) => unit is Missile missile && missile != null && !missile.disabled ? missile : null;
    }

    private static void ReadWeapons(Aircraft aircraft, Unit target, Memory memory, ref FlightFacts facts)
    {
        if (facts.OnGround)
        {
            memory.Air = memory.Surface = memory.Radar = 0f;
            memory.HadAir = memory.HadSurface = false;
        }
        float air = 0f, surface = 0f, radar = 0f;
        bool airLeft = false, surfaceLeft = false;
        bool ordnance = false, ordnanceLeft = false;
        float gunAir = 0f, gunSurface = 0f;
        foreach (WeaponStation station in aircraft.weaponStations)
        {
            WeaponInfo info = station.WeaponInfo;
            if (info == null) continue;
            bool loaded = station.Ammo > 0;
            if (station.Cargo || info.cargo || info.mountedUnit || info.troops)
            {
                facts.CargoLoaded |= loaded;
                if (loaded && info.mountedUnit) facts.Drones = FlightRules.DroneTask(info.weaponName, facts.Drones);
                continue;
            }
            RoleIdentity role = info.effectiveness;
            if (info.jammer || info.sling || info.jato
                || role.antiAir <= 0f && role.antiSurface <= 0f && role.antiRadar <= 0f) continue;
            if (FlightRules.IsDefence(info.gun, role.antiAir, role.antiSurface, role.antiRadar, role.antiMissile)) continue;
            facts.Armed = true;
            facts.AnyAmmo |= loaded;
            if (loaded)
            {
                float range = info.targetRequirements.maxRange;
                if (role.antiAir > 0f) facts.AirRange = Mathf.Max(facts.AirRange, range);
                if (role.antiSurface > 0f) facts.SurfaceRange = Mathf.Max(facts.SurfaceRange, range);
                if (role.antiRadar > 0f) facts.RadarRange = Mathf.Max(facts.RadarRange, range);
            }
            if (info.gun)
            {
                if (loaded) { gunAir += role.antiAir; gunSurface += role.antiSurface; }
            }
            else
            {
                ordnance = true;
                ordnanceLeft |= loaded;
                // Full capacity, not what is left: a spent station still says what the flight was for.
                float weight = Mathf.Max(station.FullAmmo, station.Ammo) * Mathf.Max(1f, info.massPerRound);
                var main = FlightRules.MainRole(role.antiAir, role.antiSurface, role.antiRadar);
                air += main.Air * weight;
                surface += main.Surface * weight;
                radar += main.Radar * weight;
                if (role.antiAir > Mathf.Max(role.antiSurface, role.antiRadar))
                {
                    memory.HadAir |= weight > 0f;
                    airLeft |= loaded;
                }
                else
                {
                    memory.HadSurface |= weight > 0f;
                    surfaceLeft |= loaded;
                }
            }
            if (loaded && target != null && role.OpportunityAgainst(target.definition.typeIdentity) > 0f)
                facts.WeaponRange = Mathf.Max(facts.WeaponRange, info.targetRequirements.maxRange);
        }
        facts.OrdnanceSpent = ordnance && !ordnanceLeft;
        facts.RadarFitted = HasRadar(aircraft);
        // The game tells every player when somebody switches theirs.
        facts.RadarOn = facts.RadarFitted && aircraft.radar != null && aircraft.radar.activated;
        // Remembered, because jettisoned weapons leave no trace.
        facts.AirRole = memory.Air = Mathf.Max(memory.Air, air);
        facts.SurfaceRole = memory.Surface = Mathf.Max(memory.Surface, surface);
        facts.RadarRole = memory.Radar = Mathf.Max(memory.Radar, radar);
        facts.AirSpent = memory.HadAir && !airLeft;
        facts.SurfaceSpent = memory.HadSurface && !surfaceLeft;
        if (!memory.HadAir && !memory.HadSurface)
        {
            // Guns alone suit both; they count for whichever they are better at.
            facts.AirRole = gunAir >= gunSurface ? gunAir : 0f;
            facts.SurfaceRole = gunAir >= gunSurface ? 0f : gunSurface;
        }
    }

    // Remembers what was attacked last, so that destroying or deselecting it does not move the task elsewhere.
    private static void ReadAttack(Memory memory, GlobalPosition here, GlobalPosition target, bool atBase, ref FlightFacts facts)
    {
        float now = Time.timeSinceLevelLoad;
        if (atBase) memory.Attacked = TargetKind.None;
        else if (facts.Target is not (TargetKind.None or TargetKind.Air) && FlightRules.Committed(facts))
        {
            memory.Attacked = facts.Target;
            memory.AttackedAt = target;
            memory.AttackedTime = now;
        }
        if (memory.Attacked == TargetKind.None) return;
        float distance = Flat(here - memory.AttackedAt).magnitude;
        if (distance > FlightRules.NearTarget && now - memory.AttackedTime > 180f)
        {
            memory.Attacked = TargetKind.None;
            return;
        }
        facts.LastTarget = memory.Attacked;
        facts.LastTargetDistance = distance;
    }

    private static void ReadReturn(Aircraft aircraft, Airbase home, bool hasTarget, Memory memory, ref FlightFacts facts)
    {
        float now = Time.timeSinceLevelLoad;
        if (facts.OnGround) memory.AirborneSince = memory.HomewardSince = -1f;
        else if (memory.AirborneSince < 0f) memory.AirborneSince = now;
        else if (now - memory.AirborneSince > 30f) memory.Flown = true;
        if (hasTarget || facts.OnGround) memory.LastTarget = now;

        // When this game is the host it runs the AI, so it knows this outright.
        PilotBaseState state = aircraft.pilots != null && aircraft.pilots.Length > 0 && aircraft.pilots[0] != null
            ? aircraft.pilots[0].currentState : null;
        facts.Landing = state is AIPilotLandingState || state is AIPilotShortLandingState || state is AIHeloLandingState;
        if (home == null || facts.OnGround || now - memory.AirborneSince < 60f) return;

        Vector3 toHome = home.center.position - aircraft.transform.position;
        toHome.y = 0f;
        Vector3 forward = aircraft.transform.forward;
        forward.y = 0f;
        // Vertical landers often hover with the gear down, so for them it says nothing.
        if (aircraft.gearDeployed && !hasTarget && toHome.magnitude < home.GetRadius() + 5000f
            && aircraft.gearState == LandingGear.GearState.LockedExtended
            && aircraft.GetAircraftParameters() is { verticalLanding: false })
            facts.Landing = true;
        // A turn that happens to sweep past the base is not going there.
        if (hasTarget || Vector3.Dot(forward.normalized, toHome.normalized) <= 0.9f) memory.HomewardSince = -1f;
        else if (memory.HomewardSince < 0f) memory.HomewardSince = now;
        facts.HeadingHome = now - memory.LastTarget > 20f && memory.HomewardSince >= 0f && now - memory.HomewardSince >= 15f;
    }
}
