using System.Collections.Generic;
using UnityEngine;

namespace TaskBoard;

// Pilots who have ejected and can still be picked up, of either side, where your side knows them to be.
// An aircraft with room for them does it by standing still within 500 m, or with a sling hook.
internal static class DownedPilots
{
    private static readonly List<(PilotDismounted Pilot, GlobalPosition Position)> All = new();

    internal static void Collect(FactionHQ hq)
    {
        All.Clear();
        foreach (Unit unit in UnitRegistry.allUnits)
            if (unit is PilotDismounted pilot && IsWaiting(pilot) && hq.TryGetKnownPosition(pilot, out GlobalPosition known)) All.Add((pilot, known));
    }

    private static bool IsWaiting(PilotDismounted pilot) =>
        pilot != null && !pilot.disabled && pilot.definition != null && pilot.NetworkHQ != null
        && pilot.animationState != PilotDismounted.PilotState.dead;

    internal static bool CanRecover(Aircraft aircraft)
    {
        if (aircraft.definition.captureCapacity != 0) return true;
        foreach (WeaponStation station in aircraft.weaponStations)
            if (station.WeaponInfo is { } info && info != null && info.sling) return true;
        return false;
    }

    // One this player has selected, or else one they are landing or have landed by. Selected among enemies to
    // attack, an enemy pilot says nothing; one of your own is never selected for anything else.
    internal static PilotDismounted For(Aircraft aircraft, FactionHQ hq, bool attacking, out GlobalPosition position)
    {
        position = default;
        if (All.Count == 0 || !CanRecover(aircraft)) return null;
        foreach (Unit unit in aircraft.weaponManager.GetTargetList())
            if (unit is PilotDismounted && (!attacking || unit.NetworkHQ == hq))
                foreach (var (pilot, known) in All)
                    if (pilot == unit)
                    {
                        position = known;
                        return pilot;
                    }
        // At a base the gear is down for the runway.
        if (attacking || !aircraft.gearDeployed || !FlightRules.IsLandingSpeed(aircraft.speed, aircraft.radarAlt)
            || hq.AnyNearAirbase(aircraft.transform.position, out _)) return null;
        return Nearest(aircraft.GlobalPosition(), FlightRules.LandingByPilot, out position);
    }

    private static PilotDismounted Nearest(GlobalPosition from, float within, out GlobalPosition position)
    {
        PilotDismounted nearest = null;
        position = default;
        foreach (var (pilot, known) in All)
        {
            float distance = TaskRequests.Flat(known - from);
            if (pilot == null || distance > within) continue;
            within = distance;
            nearest = pilot;
            position = known;
        }
        return nearest;
    }

    // Exactly where the pilot is, for a click near one.
    internal static GlobalPosition Snap(FlightTask task, GlobalPosition click) =>
        task == FlightTask.Csar && Nearest(click, FlightRules.PilotArea, out GlobalPosition known) != null ? known : click;

    // Lost rather than picked up, as far as can still be told.
    internal static bool AnyDead(HashSet<Unit> pilots)
    {
        foreach (Unit unit in pilots)
            if (unit is PilotDismounted pilot && pilot != null && pilot.animationState == PilotDismounted.PilotState.dead) return true;
        return false;
    }

    internal static void AddNear(GlobalPosition place, HashSet<Unit> to)
    {
        foreach (var (pilot, known) in All)
            if (pilot != null && TaskRequests.Flat(known - place) <= FlightRules.PilotArea) to.Add(pilot);
    }
}
