using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using Rewired;
using UnityEngine;

namespace TaskBoard;

// "Task Board Request Help" among the game's own flight controls, for a key or a joystick button. Nothing is
// bound to it until the player does so.
internal static class HelpKey
{
    // Pressing it again takes the call back, but not in the heat of the moment.
    private const float CancelAfter = 3f;
    private static float _called = -CancelAfter;
    private static bool _warned;

    internal static int? Action;

    internal static void Tick()
    {
        try
        {
            if (Action is not { } action || GameManager.playerInput == null || !GameManager.flightControlsEnabled
                || InputFieldChecker.InsideInputField || !GameManager.playerInput.GetButtonDown(action)) return;
            float now = Time.unscaledTime;
            if (TaskRequests.Calling)
            {
                if (now - _called < CancelAfter) return;
                TaskRequests.ToggleHelp();
                Say("Call for help cancelled");
            }
            else if (!Plugin.TaskScreen.Value) Say("Task Board is turned off in its settings");
            else if (!TaskRequests.CanCall) Say("You can only call for help away from base");
            else
            {
                TaskRequests.ToggleHelp();
                _called = now;
                if (TaskRequests.Calling) Say(Plugin.ShareTask.Value ? "Calling your team for help" : "Calling teammates with Task Board for help");
            }
        }
        catch (Exception e)
        {
            if (!_warned) Plugin.Logger.LogWarning("Help key: " + e);
            _warned = true;
        }
    }

    internal static void Say(string text)
    {
        AircraftActionsReport report = SceneSingleton<AircraftActionsReport>.i;
        if (report != null) report.ReportText(text, 4f);
    }
}

// Adds the actions before the game's input manager reads its list, so that they are on the Controls page.
// Adapted from UI Plus (RewiredActions.cs and StableActionId.cs) by deworadityapanji-ai, MIT licence:
// https://github.com/deworadityapanji-ai/UIPlus. See THIRD-PARTY-NOTICES.md.
[HarmonyPatch(typeof(InputManager_Base), "Awake")]
internal static class KeyActions
{
    [HarmonyPrefix]
    private static void Prefix(InputManager_Base __instance)
    {
        HelpKey.Action = Add(__instance, "TaskBoardRequestHelp", "Task Board Request Help") ?? HelpKey.Action;
        LookAtTask.Action = Add(__instance, "TaskBoardLookAtTask", "Task Board Look At Task") ?? LookAtTask.Action;
        Pings.MenuAction = Add(__instance, "TaskBoardMapMenu", "Task Board Map Menu") ?? Pings.MenuAction;
        Pings.TargetAction = Add(__instance, "TaskBoardPingTarget", "Task Board Ping Target") ?? Pings.TargetAction;
        if (Pings.TargetAction is { } ping) AddKey(__instance, ping, KeyboardKeyCode.P);
    }

    // Among the game's own default keys, which it also gives to players who saved theirs before this action was there.
    private static void AddKey(InputManager_Base manager, int action, KeyboardKeyCode key)
    {
        try
        {
            var maps = manager.userData.GetKeyboardMap(0, 0)?.actionElementMaps;
            if (maps == null || maps.Exists(m => m.actionId == action)) return;
            if (maps.Exists(m => m.keyboardKeyCode == key)) Plugin.Logger.LogWarning($"{key} is taken by the game, so pinging has no key until you give it one.");
            else maps.Add(new ActionElementMap(action, ControllerElementType.Button, Pole.Positive, key, ModifierKey.None, ModifierKey.None, ModifierKey.None));
        }
        catch (Exception e) { Plugin.Logger.LogError("Default ping key: " + e); }
    }

    private static int? Add(InputManager_Base manager, string name, string label)
    {
        try
        {
            object data = manager.userData;
            if (data == null) return null;
            var categories = GetField<IList>(data, "actionCategories");
            var actions = GetField<IList>(data, "actions");
            if (categories == null || actions == null) return null;

            object flight = null;
            foreach (object category in categories)
                if (string.Equals(GetProperty<string>(category, "name"), "flight", StringComparison.OrdinalIgnoreCase)) flight = category;
            if (flight == null)
            {
                Plugin.Logger.LogWarning(label + ": no flight controls to add it to.");
                return null;
            }

            var used = new HashSet<int>();
            int id = StableId(name), highest = 0;
            foreach (object known in actions)
            {
                int other = GetProperty<int>(known, "id");
                used.Add(other);
                highest = Math.Max(highest, other);
                // The input manager can wake up twice.
                if (GetProperty<string>(known, "name") == name) return other;
            }
            if (used.Contains(id))
            {
                id = highest + 1;
                Plugin.Logger.LogWarning($"{label}: its number is taken, so it is {id} for now. Its binding may be lost when other mods change.");
            }

            int categoryId = GetProperty<int>(flight, "id");
            var action = (InputAction)Activator.CreateInstance(typeof(InputAction), true);
            SetProperty(action, "id", id);
            SetProperty(action, "name", name);
            SetProperty(action, "type", InputActionType.Button);
            SetProperty(action, "descriptiveName", label);
            SetProperty(action, "categoryId", categoryId);
            AccessTools.Field(typeof(InputAction), "_userAssignable")?.SetValue(action, true);
            actions.Add(action);
            object map = GetField<object>(data, "actionCategoryMap");
            if (map != null)
                AccessTools.Method(map.GetType(), "AddAction", new[] { typeof(int), typeof(int) })?.Invoke(map, new object[] { categoryId, id });
            Plugin.Logger.LogInfo($"\"{label}\" is in the flight controls.");
            return id;
        }
        catch (Exception e)
        {
            // The game's controls must work whatever happens here.
            Plugin.Logger.LogError(label + ": " + e);
            return null;
        }
    }

    // The game saves bindings by number, so it has to be the same every time, whichever other mods are there.
    private static int StableId(string name)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char c in name) hash = (hash ^ c) * 16777619;
            return 1000 + (int)(hash % 9000);
        }
    }

    private static T GetProperty<T>(object from, string name) =>
        AccessTools.Property(from.GetType(), name)?.GetValue(from) is T value ? value : default;

    private static T GetField<T>(object from, string name) =>
        AccessTools.Field(from.GetType(), name)?.GetValue(from) is T value ? value : default;

    private static void SetProperty(InputAction action, string name, object value) =>
        AccessTools.Property(typeof(InputAction), name)?.SetValue(action, value, null);
}
