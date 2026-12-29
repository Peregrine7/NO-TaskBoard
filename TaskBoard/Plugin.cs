using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace TaskBoard;

// Task Board: a TASK screen for the full-screen map. Works on its own, with or without UI Plus.
[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    internal static new ManualLogSource Logger;
    internal static ConfigEntry<bool> TaskScreen;
    internal static ConfigEntry<bool> ShowLines;
    // The line of team chat, and what teammates' Task Boards are told of your task.
    internal static ConfigEntry<bool> ShareTask, ShareWithTaskBoard;
    internal static ConfigEntry<bool> GuessTasks;
    internal static ConfigEntry<bool> PlaceNames;
    internal static ConfigEntry<bool> TaskMarker;
    internal static ConfigEntry<bool> CompassMarker, TargetedLines;
    internal static ConfigEntry<bool> ShowMarkers;
    internal static ConfigEntry<int> HudMarkers;

    private void Awake()
    {
        Logger = base.Logger;
        TaskScreen = Config.Bind("Tasks", "TaskScreen", true,
            "Add a TASK button to the full-screen map: what each friendly aircraft is doing, lines to where it is going, and a task you can set for yourself. Applies from the next mission. Off also turns off the lines, sharing, requests and pings.");
        ShowLines = Config.Bind("Tasks", "ShowLines", true,
            "Draw a line from each friendly aircraft to where it is going, on the full-screen map and the minimap. The SHOW LINES button on the TASK screen changes this too.");
        ShareTask = Config.Bind("Tasks", "ShareTask", true,
            "Post one line to team chat under your name when you set a task, make a request, call for help or ping. On servers that write to the team themselves, it is for what the server is told. The TEAM CHAT button on the TASK screen changes this too.");
        ShareWithTaskBoard = Config.Bind("Tasks", "ShareWithTaskBoard", true,
            "Show the task you set to teammates with Task Board, on their TASK screen and map. It goes to them through Steam. Requests, calls for help and your answers to them reach them either way.");
        GuessTasks = Config.Bind("Tasks", "GuessTasks", true,
            "Work out a task for players who have not set one, you included, from their aircraft, weapons and targets. AI aircraft always show what they are worked out to be doing.");
        PlaceNames = Config.Bind("Tasks", "PlaceNames", true,
            "Name the airbase beside the grid reference for places within 10 km of one, in the TASK screen and in the line of team chat. Only airbases your side holds or has found the enemy at.");
        TaskMarker = Config.Bind("Tasks", "TaskMarker", true,
            "Mark the task you have set or joined on the HUD: the task's icon from the map, in green, over the place or just above the target. The SHOW OBJECTIVE ON HUD button on the TASK screen changes this too. Applies at once.");
        CompassMarker = Config.Bind("Tasks", "CompassMarker", false,
            "Mark the way to your task on the compass at the top of the HUD: a small triangle in the task's colour. It points to one side when that is beyond the end of the compass. Applies at once.");
        TargetedLines = Config.Bind("Tasks", "TargetedLines", true,
            "On the HUD, put a short orange line above each enemy that another friendly aircraft has targeted. A pink line beside it is for somebody in your group: whoever you joined or escort, and the others with them. The white and pink rung is their closest missile or bomb, and the green dot is yours: each reaches the bottom when it hits. The top is how long your own weapon would take from where you are, or 20 seconds if you have none that can reach. Lines are faint while only the rung is left. Applies at once.");
        TaskColours.Bind(Config);
        ShowMarkers = Config.Bind("Pings", "ShowMarkers", true,
            "Show pings as the game's own objective markers, with the pilot's name, on the maps and the HUD.");
        HudMarkers = Config.Bind("Pings", "HudMarkers", 3,
            new ConfigDescription("How many of them the HUD points at, the nearest first, besides the mission's own. 0 keeps them to the maps.",
                new AcceptableValueRange<int>(0, 10)));
        // One by one: what a game update breaks should not take the rest with it.
        var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
        foreach (System.Type type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
        {
            try { harmony.CreateClassProcessor(type).Patch(); }
            catch (System.Exception e) { Logger.LogError($"{type.Name} does not fit this version of the game: {e.Message}"); }
        }
        Logger.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} is loaded.");
    }

    private void Update()
    {
        FlightBoard.Tick();
        Markers.Refresh();
        Pings.ReadKeys();
        HudOutline.Ensure();
        HudTaskMarker.Ensure();
        HudTargeted.Ensure();
        HudCompass.Ensure();
        HelpKey.Tick();
        LookAtTask.Tick();
    }
}
