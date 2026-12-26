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
    internal static ConfigEntry<bool> NestedMenus;
    internal static ConfigEntry<bool> CompassMarker;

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
        NestedMenus = Config.Bind("Tasks", "NestedMenus", false,
            "Experimental. Adds a triangle beside some tasks in the menu, which opens options such as what a strike is on or how large an area a CAP covers, and a choice of how many players a request is for. Applies the next time a menu opens. Options that teammates set are shown either way.");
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
