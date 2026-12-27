using System.Collections.Generic;
using NuclearOption.SavedMission;
using UnityEngine;

namespace TaskBoard;

// Roughly where an aircraft is off to when nothing says so. An attacker is probably after the nearest enemy
// group on the ground, or an objective; anything else gets an area of the map that suits its task, near and
// ahead of it. Built only from enemies your side has already found, where it last knew them to be,
// objectives the mission shows you, and your own airbases.
internal static class AreaGuess
{
    private const float ObjectiveWeight = 5f;
    private static readonly Dictionary<(int X, int Z), float> Air = new(), Surface = new(), Friendly = new();
    // Enemies on the ground close together, and the middle of them.
    private static readonly Dictionary<(int X, int Z), (Vector3 Sum, int Count)> Groups = new();
    private static readonly List<GlobalPosition> Found = new();
    // Where cargo could go: your airbases and the objectives. Leaving is how close to one you are still taking off.
    private static readonly List<(GlobalPosition Position, float Weight, float Leaving)> Deliveries = new();
    private static readonly HashSet<Airbase> FoundAirbases = new();

    // The game's map leaves out airbases that are not yours, so one counts only once your side has found
    // something of the enemy's there.
    internal static bool IsFound(Airbase airbase) => FoundAirbases.Contains(airbase);

    // Once for all aircraft, before any is read.
    internal static void Collect(FactionHQ hq)
    {
        Air.Clear();
        Surface.Clear();
        Friendly.Clear();
        Groups.Clear();
        Found.Clear();
        Deliveries.Clear();
        FoundAirbases.Clear();
        foreach (PersistentID id in hq.trackingDatabase.Keys)
        {
            if (!UnitRegistry.TryGetUnit(id, out Unit unit) || unit == null || unit.disabled || unit.definition == null
                || unit is Missile || unit is PilotDismounted || unit.NetworkHQ == null || unit.NetworkHQ == hq
                || !hq.TryGetKnownPosition(unit, out GlobalPosition position)) continue;
            Add(unit is Aircraft ? Air : Surface, position, 1f);
            if (unit is not (GroundVehicle or Building)) continue;
            AddToGroup(position);
            Found.Add(position);
        }
        foreach (Airbase airbase in hq.GetAirbases())
        {
            if (airbase == null || airbase.center == null) continue;
            GlobalPosition centre = airbase.center.GlobalPosition();
            Add(Friendly, centre, 1f);
            // Nobody takes off from one without hangars, and it needs the cargo most.
            if (airbase.AnyHangarsAvailable()) Deliveries.Add((centre, 1f, airbase.GetRadius()));
            else Deliveries.Add((centre, ObjectiveWeight, 0f));
        }
        AddObjectives(hq);
        foreach (Airbase airbase in FactionRegistry.airbaseLookup.Values)
        {
            if (airbase == null || airbase.center == null) continue;
            GlobalPosition centre = airbase.center.GlobalPosition();
            float radius = airbase.GetRadius();
            foreach (GlobalPosition position in Found)
            {
                if (!FastMath.InRange(centre, position, radius)) continue;
                FoundAirbases.Add(airbase);
                break;
            }
        }
    }

    private static void AddObjectives(FactionHQ hq)
    {
        if (!MissionPosition.TryGetActiveObjectives(hq, out List<Objective> objectives) || objectives == null) return;
        foreach (Objective objective in objectives)
        {
            if (objective is not IObjectiveWithPosition placed || objective.SavedObjective.Hidden || Markers.IsServerPing(objective)) continue;
            foreach (ObjectivePosition target in placed.Positions)
            {
                Add(Air, target.Position, ObjectiveWeight);
                Add(Surface, target.Position, ObjectiveWeight);
                Add(Friendly, target.Position, ObjectiveWeight);
                Deliveries.Add((target.Position, ObjectiveWeight, 0f));
                AddToGroup(target.Position);
            }
        }
    }

    private static void Add(Dictionary<(int X, int Z), float> areas, GlobalPosition position, float weight)
    {
        var square = (FlightRules.Square(position.x), FlightRules.Square(position.z));
        areas.TryGetValue(square, out float before);
        areas[square] = before + weight;
    }

    private static void AddToGroup(GlobalPosition position)
    {
        var square = (FlightRules.GroupSquare(position.x), FlightRules.GroupSquare(position.z));
        Groups.TryGetValue(square, out var before);
        Groups[square] = (before.Sum + new Vector3(position.x, 0f, position.z), before.Count + 1);
    }

    // `last` keeps an aircraft's guess from jumping between two places that suit it equally well.
    internal static GlobalPosition Guess(Aircraft aircraft, FlightTask task, ref (int X, int Z)? last)
    {
        GlobalPosition here = aircraft.GlobalPosition();
        Vector3 forward = aircraft.transform.forward;
        forward.y = 0f;
        (int X, int Z)? best = null;
        float bestScore = float.MaxValue;
        bool strike = task is FlightTask.Strike or FlightTask.Sead or FlightTask.DroneStrike;
        if (strike && Groups.Count > 0)
        {
            GlobalPosition middle = default;
            foreach (var group in Groups)
            {
                Vector3 at = group.Value.Sum / group.Value.Count;
                var place = new GlobalPosition(at.x, 0f, at.z);
                Vector3 to = place - here;
                to.y = 0f;
                float score = FlightRules.GroupScore(to.magnitude, Vector3.Angle(forward, to), last == group.Key);
                if (score >= bestScore) continue;
                bestScore = score;
                best = group.Key;
                middle = place;
            }
            last = best;
            return middle;
        }
        // Cargo goes to a place, not to an area: the middle of a square can be open sea.
        if (task == FlightTask.Transport)
        {
            GlobalPosition delivery = default;
            foreach (var place in Deliveries)
            {
                Vector3 to = place.Position - here;
                to.y = 0f;
                if (to.magnitude < place.Leaving) continue;
                var square = (FlightRules.Square(place.Position.x), FlightRules.Square(place.Position.z));
                float score = FlightRules.AreaScore(to.magnitude, Vector3.Angle(forward, to), place.Weight, last == square);
                if (score >= bestScore) continue;
                bestScore = score;
                best = square;
                delivery = place.Position;
            }
            if (best.HasValue)
            {
                last = best;
                return delivery;
            }
        }
        Dictionary<(int X, int Z), float> areas = task switch
        {
            FlightTask.Transport or FlightTask.Rtb or FlightTask.MissileDefence or FlightTask.Awacs => Friendly,
            FlightTask.Cap or FlightTask.DroneCap or FlightTask.Intercept or FlightTask.Escort when Air.Count > 0 => Air,
            // Ships, for a strike with nothing on the ground to go for; never aircraft.
            _ => strike || Surface.Count > 0 ? Surface : Air
        };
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
        GlobalPosition centre = Centre(best.Value);
        // Off the middle of the square, so that it is not written over another guess there.
        return task is FlightTask.Cap or FlightTask.DroneCap
            ? new GlobalPosition(centre.x, 0f, centre.z + FlightRules.CapOffset) : centre;
    }

    private static GlobalPosition Centre((int X, int Z) square) =>
        new(FlightRules.SquareCentre(square.X), 0f, FlightRules.SquareCentre(square.Z));
}
