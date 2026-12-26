using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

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
    internal static ConfigEntry<bool> PlaceNames;
    internal static ConfigEntry<bool> CompassMarker;

    private void Awake()
    {
        Logger = base.Logger;
        TaskScreen = Config.Bind("Tasks", "TaskScreen", true,
            "Add a TASK button to the full-screen map: what each friendly aircraft is doing, lines to where it is going, and a task you can set for yourself. Applies from the next mission.");
        ShowLines = Config.Bind("Tasks", "ShowLines", true,
            "Draw a line from each friendly aircraft to where it is going, on the full-screen map and the minimap. The SHOW LINES button on the TASK screen changes this too.");
        ShareTask = Config.Bind("Tasks", "ShareTask", true,
            "Post one line to team chat under your name when you set a task, make a request or call for help. The TEAM CHAT button on the TASK screen changes this too.");
        ShareWithTaskBoard = Config.Bind("Tasks", "ShareWithTaskBoard", true,
            "Show the task you set to teammates with Task Board, on their TASK screen and map. It goes to them through Steam. Requests, calls for help and your answers to them reach them either way.");
        PlaceNames = Config.Bind("Tasks", "PlaceNames", true,
            "Name the airbase beside the grid reference for places within 10 km of one, in the TASK screen and in the line of team chat. Only airbases your side holds or has found the enemy at.");
        CompassMarker = Config.Bind("Tasks", "CompassMarker", false,
            "Mark the way to your task on the compass at the top of the HUD: a small triangle in the task's colour. It points to one side when that is beyond the end of the compass. Applies at once.");
        TaskColours.Bind(Config);
        new Harmony(MyPluginInfo.PLUGIN_GUID).PatchAll();
        Logger.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} is loaded.");
    }

    private void Update()
    {
        FlightBoard.Tick();
        HudBar.Ensure();
        HudCompass.Ensure();
        HelpKey.Tick();
    }
}
