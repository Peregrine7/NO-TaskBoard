using UnityEngine;

namespace TaskBoard;

// Which runways an aircraft can land on.
internal static class LandingQuery
{
    // The query the game's own landing marker uses (AirbaseOverlay.UpdateNearestAirbase), except that
    // the game accepts Any runway there, which includes ones that are for takeoff only.
    internal static bool TryGet(Aircraft aircraft, out RunwayQuery query)
    {
        query = default;
        AircraftParameters parameters = aircraft.GetAircraftParameters();
        if (parameters == null || aircraft.definition == null) return false;
        float load = aircraft.GetMass() / Mathf.Max(1f, aircraft.definition.aircraftInfo.maxWeight);
        query = new RunwayQuery
        {
            RunwayType = RunwayQueryType.Landing | RunwayQueryType.Vertical,
            MinSize = parameters.takeoffDistance,
            TailHook = aircraft.weaponManager != null && aircraft.weaponManager.HasTailHook(),
            LandingSpeed = Mathf.Sqrt(load) * parameters.takeoffSpeed
        };
        return true;
    }
}
