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

    internal static string InList(GlobalPosition position, FlightTask task, bool area = false) =>
        FlightRules.Destination(Describe(position, task), task, area);
}
