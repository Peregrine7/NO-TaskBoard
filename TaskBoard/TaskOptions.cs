using System;
using System.Collections.Generic;

namespace TaskBoard;

// What a player can add to a task from the menu beside it. The names are also what is sent, so they stay as they are.
internal enum TaskOption { None, Vehicles, Buildings, AirDefences, Km10, Km20, Km40, Troops, Supplies }

internal static class TaskOptions
{
    internal const int MostWanted = 4;

    private static readonly TaskOption[] Nothing = { },
        Strike = { TaskOption.Vehicles, TaskOption.Buildings, TaskOption.AirDefences },
        Patrol = { TaskOption.Km10, TaskOption.Km20, TaskOption.Km40 },
        Transport = { TaskOption.Troops, TaskOption.Vehicles, TaskOption.Supplies };

    internal static TaskOption[] For(FlightTask task) => task switch
    {
        FlightTask.Strike => Strike,
        FlightTask.Cap or FlightTask.DroneCap => Patrol,
        FlightTask.Transport => Transport,
        _ => Nothing
    };

    internal static string Name(TaskOption option) => option switch
    {
        TaskOption.Vehicles => "vehicles",
        TaskOption.Buildings => "buildings",
        TaskOption.AirDefences => "air defences",
        TaskOption.Km10 => "10 km",
        TaskOption.Km20 => "20 km",
        TaskOption.Km40 => "40 km",
        TaskOption.Troops => "troops",
        TaskOption.Supplies => "supplies",
        _ => ""
    };

    // How far from its middle a patrol still counts as there, if the option says so.
    internal static float? Radius(TaskOption option) => option switch
    {
        TaskOption.Km10 => 10000f,
        TaskOption.Km20 => 20000f,
        TaskOption.Km40 => 40000f,
        _ => null
    };

    // "STRIKE (VEHICLES)"
    internal static string Label(FlightTask task, TaskOption option) =>
        FlightRules.Name(task) + (option == TaskOption.None ? "" : $" ({Name(option).ToUpperInvariant()})");

    // At the end of a line of chat: " (vehicles, 3 players wanted, 1 already on it)".
    internal static string Note(TaskOption option, int wanted = 0, int players = 0)
    {
        var parts = new List<string>();
        if (option != TaskOption.None) parts.Add(Name(option));
        if (wanted > 0) parts.Add(wanted == 1 ? "1 player wanted" : $"{wanted} players wanted");
        if (players > 0) parts.Add($"{players} already on it");
        return parts.Count == 0 ? "" : $" ({string.Join(", ", parts)})";
    }

    internal static bool TryParse(string text, out TaskOption option)
    {
        option = Array.Find((TaskOption[])Enum.GetValues(typeof(TaskOption)), o => o.ToString() == text);
        return option != TaskOption.None;
    }
}
