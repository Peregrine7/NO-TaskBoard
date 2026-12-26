using System.Collections.Generic;
using NuclearOption.SavedMission;

namespace TaskBoard;

// Airbase names for places near one: "on Maris Fd42", "NW of Maris Fd42". The game names nothing else on its
// maps. Only airbases your side holds or has found the enemy at, since the map leaves the others out. Once
// known, one stays known for the rest of the mission.
internal static class PlaceNames
{
    private static readonly HashSet<Airbase> Known = new();
    private static FactionHQ _side;

    // After AreaGuess has worked out which airbases have been found.
    internal static void Collect(FactionHQ hq)
    {
        if (_side != hq) Known.Clear();
        _side = hq;
        foreach (Airbase airbase in FactionRegistry.airbaseLookup.Values)
            if (airbase != null && (airbase.CurrentHQ == hq || AreaGuess.IsFound(airbase))) Known.Add(airbase);
    }

    internal static Where Describe(GlobalPosition position, FlightTask task)
    {
        string grid = SceneSingleton<DynamicMap>.i.gridLabels.GetGridPosition(position);
        if (string.IsNullOrEmpty(grid) || !Plugin.PlaceNames.Value) return new Where(grid);
        var where = new Where(grid);
        float nearest = float.MaxValue;
        foreach (Airbase airbase in Known)
        {
            // Not ships: they move.
            if (airbase == null || airbase.AttachedAirbase || airbase.center == null || airbase.SavedAirbase == null) continue;
            string name = FlightRules.ShortName(airbase.SavedAirbase.DisplayName);
            GlobalPosition centre = airbase.center.GlobalPosition();
            float east = position.x - centre.x, north = position.z - centre.z;
            float distance = east * east + north * north;
            if (name.Length == 0 || distance >= nearest) continue;
            nearest = distance;
            where = Where.From(grid, name, east, north, task);
        }
        return where;
    }

    // Where a target is, rather than what it is.
    internal static string OfTarget(Unit target, GlobalPosition position, FlightTask task)
    {
        Where where = Describe(position, task);
        // A building of an airbase is on it, however far from the middle.
        if (Plugin.PlaceNames.Value && where.Grid.Length > 0 && target is Building
            && target.GetAirbase() is { } airbase && airbase != null && !airbase.AttachedAirbase && airbase.SavedAirbase != null)
        {
            string name = FlightRules.ShortName(airbase.SavedAirbase.DisplayName);
            if (name.Length > 0) where = new Where(where.Grid, name);
        }
        return FlightRules.Destination(where, task, false);
    }

    internal static string InList(GlobalPosition position, FlightTask task, bool area = false) =>
        FlightRules.Destination(Describe(position, task), task, area);
}
