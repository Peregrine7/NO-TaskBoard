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
    internal static ConfigEntry<bool> ShareTask;
    internal static ConfigEntry<bool> PlaceNames;

    private void Awake()
    {
        Logger = base.Logger;
        TaskScreen = Config.Bind("Tasks", "TaskScreen", true,
            "Add a TASK button to the full-screen map: what each friendly aircraft is doing, lines to where it is going, and a task you can set for yourself. Applies from the next mission.");
        ShowLines = Config.Bind("Tasks", "ShowLines", true,
            "Draw a line from each friendly aircraft to where it is going, on the full-screen map and the minimap. The SHOW LINES button on the TASK screen changes this too.");
        ShareTask = Config.Bind("Tasks", "ShareTask", true,
            "Share the task you set in the TASK screen, your requests and your calls for help with your team. Teammates with Task Board see it in their TASK screen; it goes to them through Steam. For everybody else, one line is posted to team chat under your name when you set a task or make a request. The SHARE TASK button changes this too.");
        PlaceNames = Config.Bind("Tasks", "PlaceNames", true,
            "Name the airbase beside the grid reference for places within 10 km of one, in the TASK screen and in the line of team chat. Only airbases your side holds or has found the enemy at.");
        TaskColours.Bind(Config);
        new Harmony(MyPluginInfo.PLUGIN_GUID).PatchAll();
        Logger.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} is loaded.");
    }

    private void Update()
    {
        FlightBoard.Tick();
        HelpKey.Tick();
    }
}
