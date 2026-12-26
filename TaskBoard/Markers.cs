using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Objectives;
using UnityEngine;

namespace TaskBoard;

// A place shown as one of the game's own objective markers. The objective in it only carries the name and the
// kind of icon. It is in no mission: aircraft, scores and the list of objectives never hear of it.
internal sealed class Marker
{
    internal Objective Objective;
    internal GlobalPosition Position;
    internal Unit On;       // what it sits on, if anything
}

// Pings on both maps and the HUD. They join the places the game is about to draw, after it has
// picked its own for the HUD, so none of the mission's are pushed out.
internal static class Markers
{
    // Ours, and how the objectives begin that a server adds to show pings to players without the mod.
    private const string Name = "Task Board", ServerPing = "TB_PING_";

    internal static readonly List<Marker> Shown = new();
    private static readonly List<(Marker marker, float distance)> Near = new();
    private static readonly Comparison<(Marker marker, float distance)> Order = (a, b) =>
        a.distance.CompareTo(b.distance);

    // Every frame, so that a marker on a unit moves with it.
    internal static void Refresh()
    {
        Shown.Clear();
        Pings.Tick();
        if (!Plugin.ShowMarkers.Value) return;
        foreach (Ping ping in Pings.Active.Values) Shown.Add(ping.Marker);
    }

    internal static Marker For(string name, string pilot, PingType type, GlobalPosition position) => new()
    {
        Objective = Make(name, pilot, Colour(type), type switch
        {
            PingType.Enemy => ObjectiveType.DestroyUnits,
            PingType.Defend => ObjectiveType.CaptureAirbase,
            _ => ObjectiveType.ReachWaypoints
        }),
        Position = position
    };

    internal static Color Colour(PingType type) => type switch
    {
        PingType.Enemy => new Color(1f, 0.25f, 0.2f),
        PingType.Defend => new Color(0.35f, 0.8f, 1f),
        _ => new Color(0.4f, 1f, 0.8f)
    };

    // The kind of objective picks the icon.
    private static Objective Make(string what, string pilot, Color colour, ObjectiveType kind)
    {
        SavedObjective saved = SavedObjective.CreateSavedObjective(kind, Name);
        saved.DisplayName = PingRules.Label(what, pilot, ColorUtility.ToHtmlStringRGB(colour));
        return SavedObjective.Create(saved);
    }

    // A place picked on the map has no height. The HUD should point at the ground there, or at the sea.
    internal static GlobalPosition OnGround(GlobalPosition place)
    {
        Vector3 above = new GlobalPosition(place.x, 10000f, place.z).ToLocalPosition();
        bool land = Physics.Raycast(above, Vector3.down, out RaycastHit hit, 10000f, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore);
        return new GlobalPosition(place.x, land ? hit.point.ToGlobalPosition().y : 0f, place.z);
    }

    // Nothing the mission asks for, so no guess at where somebody is going.
    internal static bool IsServerPing(Objective objective) =>
        objective.SavedObjective.UniqueName is { } name && name.StartsWith(ServerPing, StringComparison.Ordinal);

    private static void Add(List<MissionPosition.PositionResult> places, Marker marker, float distance, GlobalPosition from) =>
        places.Add(new MissionPosition.PositionResult(marker.Objective, new ObjectivePosition(marker.Position, null), distance, from));

    private static void AddToHud(List<MissionPosition.PositionResult> places, Aircraft aircraft)
    {
        if (Shown.Count == 0 || aircraft == null) return;
        GlobalPosition from = aircraft.GlobalPosition();
        Near.Clear();
        foreach (Marker marker in Shown)
            if (marker.On != aircraft) Near.Add((marker, FastMath.Distance(marker.Position, from)));
        Near.Sort(Order);
        for (int i = 0; i < Near.Count && i < Plugin.HudMarkers.Value; i++) Add(places, Near[i].marker, Near[i].distance, from);
    }

    [HarmonyPatch(typeof(ObjectiveMarkerManager), "GetAllPositions")]
    private static class MapPatch
    {
        private static void Postfix(List<MissionPosition.PositionResult> __result)
        {
            foreach (Marker marker in Shown) Add(__result, marker, 0f, marker.Position);
        }
    }

    // The map's own markers have room for a short name over two lines, and shrink when one that stands there is drawn
    // again. The game reuses them for the mission's objectives, which must look as always.
    [HarmonyPatch(typeof(ObjectiveMarker), "SetSprite")]
    private static class LabelPatch
    {
        private static void Postfix(ObjectiveMarker __instance, in MissionPosition.PositionResult positionResult, UnityEngine.UI.Text ___objName)
        {
            SavedObjective saved = positionResult.Objective.SavedObjective;
            bool ours = saved.UniqueName == Name;
            ___objName.horizontalOverflow = ours ? HorizontalWrapMode.Overflow : HorizontalWrapMode.Wrap;
            if (!ours) return;
            float size = saved.ObjectiveTypeEnum is ObjectiveType.CaptureAirbase ? 40f : 20f;
            __instance.markerImg.rectTransform.sizeDelta = new Vector2(size, size);
            ___objName.rectTransform.localPosition = new Vector3(0f, size, 0f);
        }
    }

    [HarmonyPatch(typeof(ObjectiveOverlayManager), "GetAllPositions")]
    private static class FlatHudPatch
    {
        private static void Postfix(List<MissionPosition.PositionResult> __result, Aircraft ___aircraft) => AddToHud(__result, ___aircraft);
    }

    [HarmonyPatch(typeof(PhysicalObjectiveOverlay), "GetAllPositions")]
    private static class HudPatch
    {
        private static readonly FieldInfo LastDistance = AccessTools.Field(typeof(PhysicalObjectiveOverlayItem), "lastDistanceBucket");
        private static readonly List<Objective> Named = new();

        private static void Postfix(List<MissionPosition.PositionResult> __result, Aircraft aircraft, List<PhysicalObjectiveOverlayItem> ___items)
        {
            AddToHud(__result, aircraft);
            // This HUD writes a name again only when its distance changes. Markers come and go, so ask for it when a place changes hands.
            for (int i = 0; i < __result.Count && i < ___items.Count; i++)
            {
                while (Named.Count <= i) Named.Add(null);
                if (Named[i] == __result[i].Objective) continue;
                Named[i] = __result[i].Objective;
                LastDistance?.SetValue(___items[i], -1f);
            }
        }
    }
}
