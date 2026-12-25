using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TaskBoard;

// Lines on the map, full-screen and small, from each friendly aircraft to where it is going, with the
// task's icon at the far end, or none where only the area is guessed. Drawn beneath the unit icons and never clickable, so the map works as before.
internal sealed class FlightLines : MonoBehaviour
{
    private static FlightLines _instance;

    private sealed class Mark
    {
        internal RectTransform Line, End;
        internal Image LineImage, Icon;
        internal TMP_Text Label;
    }

    private readonly List<Mark> _marks = new();
    private TMP_Text _sample;
    private Sprite _strike, _waypoint, _recon;

    // The map is rebuilt with each mission, and the lines with it.
    internal static void Ensure(TMP_Text sample)
    {
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        if (_instance != null || map == null || map.iconLayer == null) return;
        RectTransform root = Ui.Rect("Task Board Aircraft Lines", map.iconLayer.transform);
        root.SetAsFirstSibling();
        _instance = root.gameObject.AddComponent<FlightLines>();
        _instance._sample = sample;
        _instance.FindSprites(map);
    }

    // The game's own objective icons.
    private void FindSprites(DynamicMap map)
    {
        var marker = Traverse.Create(map).Field("objectiveMarkerManager").Field("markerPrefab").GetValue<ObjectiveMarker>();
        if (marker == null) return;
        Traverse sprites = Traverse.Create(marker);
        _strike = sprites.Field("destroyObjective").GetValue<Sprite>();
        _waypoint = sprites.Field("waypointObjective").GetValue<Sprite>();
        _recon = sprites.Field("reconObjective").GetValue<Sprite>();
    }

    // Red attacks the ground or ships, orange fights aircraft, yellow supports those who do.
    internal static Color Colour(FlightTask task) => task switch
    {
        FlightTask.Strike or FlightTask.Sead or FlightTask.AntiShip or FlightTask.DroneStrike => new Color(1f, 0.4f, 0.33f),
        FlightTask.Intercept or FlightTask.Cap or FlightTask.DroneCap => new Color(1f, 0.62f, 0.15f),
        FlightTask.MissileDefence or FlightTask.Awacs => new Color(1f, 0.92f, 0.25f),
        FlightTask.Escort => new Color(1f, 0.5f, 0.75f),
        FlightTask.Recon => new Color(0.8f, 0.7f, 1f),
        FlightTask.Transport => new Color(0.4f, 0.6f, 1f),
        FlightTask.Rtb => new Color(0.5f, 1f, 0.55f),
        _ => new Color(0.75f, 0.78f, 0.76f)
    };

    private Sprite Icon(FlightTask task) => task switch
    {
        FlightTask.Strike or FlightTask.Sead or FlightTask.AntiShip or FlightTask.DroneStrike => _strike,
        FlightTask.Intercept => GameAssets.i.targetUnitSprite,
        FlightTask.Cap or FlightTask.DroneCap => GameAssets.i.aircraftSprite,
        FlightTask.Recon => _recon,
        FlightTask.Escort => null,      // the leader's own icon is already there
        FlightTask.Rtb => GameAssets.i.airbaseSprite,
        _ => _waypoint
    };

    private void LateUpdate()
    {
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        int used = 0;
        if (Plugin.ShowLines.Value && map != null)
        {
            float factor = map.mapDisplayFactor;
            float inverse = 1f / Mathf.Max(0.0001f, map.mapImage.transform.localScale.x);
            foreach (FlightEntry entry in FlightBoard.Entries)
            {
                if (entry.Aircraft == null || entry.Aircraft.disabled) continue;
                bool home = entry.Intent.Phase == FlightPhase.Rtb;
                // Everyone in a group has a pink line to whoever they follow, besides their own.
                Aircraft leader = entry.Leader?.Aircraft;
                if (leader != null && !leader.disabled)
                    Place(Next(ref used), entry, leader.GlobalPosition(), FlightTask.Escort, entry.Escort && !home, false, factor, inverse);
                if (entry.Escort && !home)
                {
                    if (entry.EscortTarget.HasValue)
                        Place(Next(ref used), entry, entry.EscortTarget.Value, entry.EscortTargetTask, true, false, factor, inverse);
                }
                // Your own RTB is drawn as RTB even though the list keeps naming the task you set.
                else if (entry.Position.HasValue)
                    Place(Next(ref used), entry, entry.Position.Value, home ? FlightTask.Rtb : entry.Intent.Task, true, entry.Area, factor, inverse);
            }
        }
        for (int i = used; i < _marks.Count; i++) SetActive(_marks[i], false);
    }

    private Mark Next(ref int used)
    {
        if (used == _marks.Count) _marks.Add(NewMark());
        return _marks[used++];
    }

    private void Place(Mark mark, FlightEntry entry, GlobalPosition destination, FlightTask task, bool named,
        bool area, float factor, float inverse)
    {
        SetActive(mark, true);
        Vector3 from = OnMap(entry.Aircraft.GlobalPosition(), factor), to = OnMap(destination, factor);
        Vector3 along = to - from;
        Color colour = Colour(task);
        bool full = DynamicMap.mapMaximized;
        float strength = area ? 0.2f : entry.Mine ? 1f : task != FlightTask.Escort && (entry.Intent.Likely || entry.Guessed) ? 0.35f : 0.65f;

        mark.Line.localPosition = from;
        mark.Line.localEulerAngles = new Vector3(0f, 0f, -Mathf.Atan2(along.x, along.y) * Mathf.Rad2Deg);
        // One screen pixel at any zoom. The game's radar warning lines are eight wide, so the two never look alike.
        mark.Line.localScale = new Vector3(1f / Mathf.Max(0.0001f, transform.lossyScale.x), along.magnitude, 1f);
        mark.LineImage.color = new Color(colour.r, colour.g, colour.b, strength);

        mark.End.localPosition = to;
        mark.End.localScale = Vector3.one * (full ? inverse : 0.6f * inverse);
        // The small map turns with the aircraft; what is written on it stays level.
        mark.End.rotation = SceneSingleton<DynamicMap>.i.transform.rotation;
        Sprite icon = area ? null : Icon(task);
        if (mark.Icon.sprite != icon) mark.Icon.sprite = icon;
        mark.Icon.enabled = icon != null;
        mark.Icon.color = mark.LineImage.color;
        mark.Label.text = !named || !full || area && task == FlightTask.None ? "" : area ? FlightRules.Name(task) + "?" : FlightRules.Name(task);
        mark.Label.color = new Color(colour.r, colour.g, colour.b, area ? 0.4f : Mathf.Max(0.6f, strength));
    }

    private static Vector3 OnMap(GlobalPosition position, float factor) =>
        new(position.x * factor, position.z * factor, 0f);

    private static void SetActive(Mark mark, bool active)
    {
        if (mark.Line.gameObject.activeSelf == active) return;
        mark.Line.gameObject.SetActive(active);
        mark.End.gameObject.SetActive(active);
    }

    private Mark NewMark()
    {
        var mark = new Mark { Line = Ui.Rect("Line", transform), End = Ui.Rect("Destination", transform) };
        mark.Line.pivot = new Vector2(0.5f, 0f);
        mark.Line.sizeDelta = Vector2.one;
        mark.LineImage = mark.Line.gameObject.AddComponent<Image>();
        mark.LineImage.raycastTarget = false;
        mark.End.sizeDelta = new Vector2(22f, 22f);
        mark.Icon = mark.End.gameObject.AddComponent<Image>();
        mark.Icon.raycastTarget = false;
        mark.Icon.preserveAspect = true;
        mark.Label = Ui.Label("", mark.End, _sample, 11f, Color.white);
        mark.Label.alignment = TextAlignmentOptions.Center;
        mark.Label.overflowMode = TextOverflowModes.Overflow;
        mark.Label.rectTransform.sizeDelta = new Vector2(90f, 14f);
        mark.Label.rectTransform.anchoredPosition = new Vector2(0f, -19f);
        return mark;
    }
}
