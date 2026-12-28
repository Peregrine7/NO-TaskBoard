using System.Collections.Generic;
using UnityEngine;

namespace TaskBoard;

// A unit that a task is about, rather than a place, and then the next one like it. Only ever where your side knows it to be.
internal sealed class UnitTarget
{
    internal Unit Unit { get; private set; }
    internal readonly UnitSort Sort;
    internal GlobalPosition Position { get; private set; }
    // Destroyed, with none to take its place.
    internal bool Gone { get; private set; }
    // What teammates were last told of where it is.
    internal GlobalPosition Said { get; private set; }
    private UnitDefinition _type;
    // Where the last one was that somebody picked, rather than this moving on to it by itself.
    private GlobalPosition _picked;
    private float _lostAt;
    private bool _moved;

    private UnitTarget(Unit unit, UnitSort sort, GlobalPosition known)
    {
        Sort = sort;
        Said = _picked = known;
        Set(unit, known);
    }

    private void Set(Unit unit, GlobalPosition known)
    {
        Unit = unit;
        _type = unit.definition;
        Position = known;
        Gone = false;
    }

    // None if your side does not know where it is, or this task is nothing to do with it.
    internal static UnitTarget For(Unit unit, FlightTask task, FactionHQ hq)
    {
        UnitSort sort = SortOf(unit, hq);
        // A pilot who is down stays put, and CSAR has its own way of telling when they are picked up.
        return sort != UnitSort.Pilot && UnitRules.Fits(task, sort) && hq.TryGetKnownPosition(unit, out GlobalPosition known) ? new UnitTarget(unit, sort, known) : null;
    }

    internal static UnitSort SortOf(Unit unit, FactionHQ hq)
    {
        if (hq == null || unit == null || unit.disabled || unit.definition == null || unit.NetworkHQ == null) return UnitSort.None;
        if (unit is PilotDismounted) return UnitSort.Pilot;
        if (unit.NetworkHQ == hq) return unit is Ship ? UnitSort.OwnShip : UnitSort.None;
        return unit switch
        {
            Aircraft => UnitSort.Aircraft,
            Missile missile => missile.GetWeaponInfo() is { } info && info != null && info.nuclear ? UnitSort.Nuke : UnitSort.Missile,
            Ship => UnitSort.Ship,
            Scenery => UnitSort.None,
            _ => FlightBoard.Kind(unit) == TargetKind.Radar ? UnitSort.Radar : unit is Building ? UnitSort.Building : UnitSort.Vehicle
        };
    }

    // True when it has just moved on to another unit, which only happens with `next`: a teammate's is up to them.
    internal bool Update(FactionHQ hq, bool next)
    {
        bool moved = false;
        if (SortOf(Unit, hq) == Sort)
        {
            // Forgotten by your side: the last place it was known at will have to do.
            if (hq.TryGetKnownPosition(Unit, out GlobalPosition known))
            {
                // Missiles and ships are followed wherever they go. Of aircraft only the one somebody picked is.
                if (!_moved || Sort != UnitSort.Aircraft && !UnitRules.IsOnGround(Sort)) _picked = known;
                Position = known;
            }
        }
        else
        {
            if (!Gone) _lostAt = Time.timeSinceLevelLoad;
            Gone = true;
            moved = next && Time.timeSinceLevelLoad - _lostAt <= UnitRules.LookSeconds && MoveOn(hq);
        }
        if (moved || TaskRequests.Flat(Position - Said) > UnitRules.TellAgain) Said = Position;
        return moved;
    }

    // Its own pilot has selected others and not this one: on to the best of those, if it could have moved on to it by itself.
    // True when it did.
    internal bool Follow(List<Unit> selected, FactionHQ hq)
    {
        if (SortOf(Unit, hq) == Sort && selected.Contains(Unit)) return false;
        if (!Best(selected, hq, true, out Unit best, out GlobalPosition at)) return false;
        Set(best, at);
        Said = _picked = at;
        _moved = false;
        return true;
    }

    private bool MoveOn(FactionHQ hq)
    {
        if (!Best(UnitRegistry.allUnits, hq, false, out Unit best, out GlobalPosition at)) return false;
        Set(best, at);
        _moved = true;
        return true;
    }

    // Every air defence your side knows of at this place: with all of them destroyed, SEAD there is done.
    internal static void AddAirDefences(GlobalPosition place, HashSet<Unit> to, FactionHQ hq)
    {
        foreach (Unit unit in UnitRegistry.allUnits)
            if (SortOf(unit, hq) == UnitSort.Radar && hq.TryGetKnownPosition(unit, out GlobalPosition known)
                && TaskRequests.Flat(known - place) <= UnitRules.Nearby(UnitSort.Radar)) to.Add(unit);
    }

    // What a strike on a place is for: every ship, or else everything on the ground but buildings, that your side knows of there.
    // An airbase has more buildings than anybody would destroy. True while any is left.
    internal static bool AnyLeft(FlightTask task, GlobalPosition place, HashSet<Unit> met, FactionHQ hq)
    {
        bool any = false;
        foreach (Unit unit in UnitRegistry.allUnits)
        {
            UnitSort sort = SortOf(unit, hq);
            if (!(task == FlightTask.AntiShip ? sort == UnitSort.Ship : sort is UnitSort.Radar or UnitSort.Vehicle)
                || !hq.TryGetKnownPosition(unit, out GlobalPosition known) || TaskRequests.Flat(known - place) > RequestRules.SameSpot) continue;
            met.Add(unit);
            any = true;
        }
        return any;
    }

    private bool Best(List<Unit> among, FactionHQ hq, bool selected, out Unit best, out GlobalPosition at)
    {
        best = null;
        at = default;
        float lowest = float.MaxValue;
        foreach (Unit unit in among)
        {
            // Not one that was last seen somewhere else long ago.
            if (SortOf(unit, hq) != Sort || !hq.TryGetKnownPosition(unit, out GlobalPosition known) || !selected && !hq.IsTargetPositionAccurate(unit, 1000f)
                || UnitRules.Score(Sort, Sort, unit.definition == _type, TaskRequests.Flat(known - (selected ? Position : _picked)), selected) is not { } score || score >= lowest) continue;
            lowest = score;
            best = unit;
            at = known;
        }
        return best != null;
    }

    // As the list names it. An aircraft by what the other side calls it.
    internal static string Name(Unit unit) =>
        unit == null || unit.definition == null ? ""
        : unit is Aircraft && !string.IsNullOrEmpty(unit.definition.bogeyName) ? unit.definition.bogeyName : unit.definition.unitName;
}
