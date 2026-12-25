using System.Collections.Generic;
using NuclearOption.SavedMission;
using UnityEngine;

namespace TaskBoard;

// Roughly where an aircraft is off to when nothing says so: an area of the map that suits its task, near
// and ahead of it. Areas are whole map squares, never a unit, and are built only from enemies your side
// has already found, objectives the mission shows you and your own airbases.
internal static class AreaGuess
{
    private const float ObjectiveWeight = 5f;
    private static readonly Dictionary<(int X, int Z), float> Air = new(), Surface = new(), Friendly = new();

    // Once for all aircraft, before any is read.
    internal static void Collect(FactionHQ hq)
    {
        Air.Clear();
        Surface.Clear();
        Friendly.Clear();
        foreach (PersistentID id in hq.trackingDatabase.Keys)
        {
            if (!UnitRegistry.TryGetUnit(id, out Unit unit) || unit == null || unit.disabled || unit.definition == null
                || unit is Missile || unit is PilotDismounted || unit.NetworkHQ == null || unit.NetworkHQ == hq
                || !hq.TryGetKnownPosition(unit, out GlobalPosition position)) continue;
            Add(unit is Aircraft ? Air : Surface, position, 1f);
        }
        foreach (Airbase airbase in hq.GetAirbases())
            if (airbase != null && airbase.center != null) Add(Friendly, airbase.center.GlobalPosition(), 1f);
        if (!MissionPosition.TryGetActiveObjectives(hq, out List<Objective> objectives) || objectives == null) return;
        foreach (Objective objective in objectives)
        {
            if (objective is not IObjectiveWithPosition placed || objective.SavedObjective.Hidden) continue;
            foreach (ObjectivePosition target in placed.Positions)
            {
                Add(Air, target.Position, ObjectiveWeight);
                Add(Surface, target.Position, ObjectiveWeight);
                Add(Friendly, target.Position, ObjectiveWeight);
            }
        }
    }

    private static void Add(Dictionary<(int X, int Z), float> areas, GlobalPosition position, float weight)
    {
        var square = (FlightRules.Square(position.x), FlightRules.Square(position.z));
        areas.TryGetValue(square, out float before);
        areas[square] = before + weight;
    }

    // `last` keeps an aircraft's guess from jumping between two areas that suit it equally well.
    internal static GlobalPosition Guess(Aircraft aircraft, FlightTask task, ref (int X, int Z)? last)
    {
        GlobalPosition here = aircraft.GlobalPosition();
        Vector3 forward = aircraft.transform.forward;
        forward.y = 0f;
        Dictionary<(int X, int Z), float> areas = task switch
        {
            FlightTask.Transport or FlightTask.Rtb => Friendly,
            FlightTask.Cap or FlightTask.DroneCap or FlightTask.Intercept or FlightTask.Escort when Air.Count > 0 => Air,
            _ => Surface.Count > 0 ? Surface : Air
        };
        (int X, int Z)? best = null;
        float bestScore = float.MaxValue;
        foreach (var area in areas)
        {
            Vector3 to = Centre(area.Key) - here;
            to.y = 0f;
            float score = FlightRules.AreaScore(to.magnitude, Vector3.Angle(forward, to), area.Value, last == area.Key);
            if (score >= bestScore) continue;
            bestScore = score;
            best = area.Key;
        }
        last = best;
        if (!best.HasValue)
        {
            // Nothing is known of the enemy yet: simply the way it is flying.
            GlobalPosition ahead = here + forward.normalized * 20000f;
            best = (FlightRules.Square(ahead.x), FlightRules.Square(ahead.z));
        }
        return Centre(best.Value);
    }

    private static GlobalPosition Centre((int X, int Z) square) =>
        new(FlightRules.SquareCentre(square.X), 0f, FlightRules.SquareCentre(square.Z));
}
