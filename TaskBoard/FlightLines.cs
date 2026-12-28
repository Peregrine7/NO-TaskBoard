using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace TaskBoard;

// Lines on the map, full-screen and small, from each friendly aircraft to where it is going, with the
// task's icon at the far end, or a box if that is a selected enemy. Drawn beneath the unit icons and never clickable, so the map works as before.
internal sealed class FlightLines : MonoBehaviour
{
    private static FlightLines _instance;

    private sealed class Mark
    {
        internal RectTransform Line, End;
        internal Image LineImage, Icon;
        internal TMP_Text Label;
        internal readonly Image[] Box = new Image[4];       // left, right, bottom, top
        // What can be joined there: a request, or a teammate's task.
        internal TaskRequest Request;
        internal FlightEntry Entry;
        internal FlightTask Task;
        internal GlobalPosition Position;
        internal Unit Target;
    }

    private readonly List<Mark> _marks = new();
    private TMP_Text _sample;

    // The map is rebuilt with each mission, and the lines with it.
    internal static void Ensure(TMP_Text sample)
    {
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        if (_instance != null || map == null || map.iconLayer == null) return;
        RectTransform root = Ui.Rect("Task Board Aircraft Lines", map.iconLayer.transform);
        root.SetAsFirstSibling();
        _instance = root.gameObject.AddComponent<FlightLines>();
        _instance._sample = sample;
    }

    // Kept for the whole session: they are the same in every mission.
    private static readonly Dictionary<FlightTask, Sprite> Icons = new();

    internal static Sprite Icon(FlightTask task)
    {
        if (task == FlightTask.Escort) return null;     // the leader's own icon is already there
        if (Icons.TryGetValue(task, out Sprite icon) && icon != null) return icon;
        return Icons[task] = NewSprite(TaskIcons.Draw(task));
    }

    private static Sprite _triangle;
    internal static Sprite Triangle => _triangle != null ? _triangle : _triangle = NewSprite(TaskIcons.Triangle());

    private static Sprite NewSprite(byte[] alpha)
    {
        const int size = TaskIcons.Size;
        var pixels = new Color32[alpha.Length];
        for (int i = 0; i < alpha.Length; i++) pixels[i] = new Color32(255, 255, 255, alpha[i]);
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        texture.SetPixels32(pixels);
        texture.Apply();
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    // Clear of the target's own icon, which the game draws 15 wide times the airframe's and the player's setting.
    private static float BoxSize(Unit target) =>
        Mathf.Max(22f, 15f * target.definition.mapIconSize * SceneSingleton<MapOptions>.i.iconSize * 1.5f);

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
                    Place(Next(ref used), entry, leader.GlobalPosition(), FlightTask.Escort, entry.Escort && !home, false, null, factor, inverse);
                if (entry.LockAt.HasValue)
                    Place(Next(ref used), entry, entry.LockAt.Value, entry.LockTask, true, false, entry.Lock, factor, inverse);
                if (entry.Escort && !home) continue;
                // Your own RTB is drawn as RTB even though the list keeps naming the task you set.
                // A mere guess at where you are going yourself is not drawn.
                if (entry.Position.HasValue && !(entry.Mine && entry.Area))
                    Place(Next(ref used), entry, entry.Position.Value, home ? FlightTask.Rtb : entry.Intent.Task, true, entry.Area, entry.Target, factor, inverse);
            }
        }
        if (map != null) PlaceRequests(map, ref used);
        for (int i = used; i < _marks.Count; i++) SetActive(_marks[i], false);
    }

    // What joining the task drawn under the cursor takes. The last drawn is on top, and requests are drawn after players' tasks.
    internal static List<(string text, UnityAction choose)> JoinAt(Vector2 cursor, Camera camera)
    {
        for (int i = _instance != null ? _instance._marks.Count - 1 : -1; i >= 0; i--)
        {
            Mark mark = _instance._marks[i];
            if (mark.Request == null && mark.Entry == null || !mark.End.gameObject.activeSelf
                || !RectTransformUtility.RectangleContainsScreenPoint(mark.End, cursor, camera)) continue;
            return mark.Request != null ? FollowMenu.For(mark.Request)
                : FollowMenu.For(mark.Task, mark.Position, mark.Target, mark.Entry.Delivery);
        }
        return new();
    }

    private const float PointSeconds = 5f;
    private static GlobalPosition _pointed;
    private static Color _pointColour;
    private static float _pointedAt = -PointSeconds;
    private static FlightEntry _bound;

    // A blinking box around this place for a moment.
    internal static void Point(GlobalPosition position, Color colour)
    {
        _pointed = position;
        _pointColour = colour;
        _pointedAt = Time.unscaledTime;
        _bound = null;
    }

    // Somebody and where they are bound for, both in view, as far as the map shows that: also if it is only a guess.
    // False if it shows nothing, or they do not both fit.
    internal static bool PointBoth(FlightEntry entry, Color colour)
    {
        if (entry?.Position is not { } end || entry.Mine && entry.Area || entry.Aircraft == null)
        {
            Plugin.Logger.LogInfo($"Only the aircraft is shown: {(entry == null ? "it is not in the list" : $"no destination ({entry.Intent.Task}, {entry.Intent.Phase})")}.");
            return false;
        }
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        GlobalPosition start = entry.Aircraft.GlobalPosition();
        Vector3 between = OnMap(end, map.mapDisplayFactor) - OnMap(start, map.mapDisplayFactor);
        float apart = Mathf.Max(Mathf.Abs(between.x), Mathf.Abs(between.y)) * map.mapImage.transform.localScale.x;
        if (FlightRules.ZoomToFit(map.GetZoomLevel(), apart, map.mapBackground.rectTransform.rect.height) is not { } zoom)
        {
            Plugin.Logger.LogInfo($"Only the aircraft is shown: {apart:0} apart at zoom {map.GetZoomLevel():0.0} is too far for a map {map.mapBackground.rectTransform.rect.height:0} high.");
            return false;
        }
        if (zoom < map.GetZoomLevel()) map.SetZoomLevel(zoom);
        map.SetMapTarget(new GlobalPosition((start.x + end.x) / 2f, 0f, (start.z + end.z) / 2f));
        Point(start, colour);
        _bound = entry;
        return true;
    }

    // What teammates ask for shows whether or not the lines do.
    private void PlaceRequests(DynamicMap map, ref int used)
    {
        bool lit = Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f;
        foreach (TaskRequest request in TaskRequests.All)
        {
            // One icon for all parts, but each unit has its box.
            if (!request.Leads && request.Target is not { Gone: false }) continue;
            GlobalPosition position = request.Position;
            // The list is only read now and then, and a caller moves on.
            if (request.Kind != RequestKind.Task && request.From != null && request.From.Aircraft is { } caller && caller != null) position = caller.GlobalPosition();
            Mark mark = Next(ref used);
            mark.Request = request;
            if (request.Help) PlaceSpot(mark, map, position, TaskColours.Help, null, "HELP!", lit ? 34f : 0f);
            else if (request.Kind != RequestKind.Task)
                PlaceSpot(mark, map, position, TaskColours.Of(FlightTask.Escort), null,
                    request.Kind == RequestKind.Join ? "JOIN REQUEST" : "ESCORT REQUEST", 30f);
            else
            {
                Unit unit = request.Target is { Gone: false } target && target.Unit != null && !target.Unit.disabled ? target.Unit : null;
                if (unit != null && map.HQ != null && map.HQ.TryGetKnownPosition(unit, out GlobalPosition known)) position = known;
                PlaceSpot(mark, map, position, TaskColours.Of(request.Task), unit != null ? null : Icon(request.Task),
                    !request.Leads ? "" : request.Title + (request.Server && request.Parts == null ? "" : " REQUEST"), unit != null ? BoxSize(unit) : 0f);
            }
        }
        if (Time.unscaledTime - _pointedAt >= PointSeconds) return;
        if (_bound is { Position: { } end } && _bound.Aircraft != null)
        {
            _pointed = _bound.Aircraft.GlobalPosition();
            // Its icon is there already if the lines are.
            bool drawn = Plugin.ShowLines.Value;
            PlaceSpot(Next(ref used), map, end, TaskColours.Of(_bound.Intent.Task), drawn ? null : Icon(_bound.Intent.Task), drawn ? "" : _bound.TaskName, lit ? 44f : 0f);
        }
        PlaceSpot(Next(ref used), map, _pointed, _pointColour, null, "", lit ? 44f : 0f);
    }

    // A place with no line to it, named above, clear of the name under the end of a line there.
    private void PlaceSpot(Mark mark, DynamicMap map, GlobalPosition position, Color colour, Sprite icon, string text, float box)
    {
        SetActive(mark, true);
        mark.LineImage.enabled = false;
        bool full = DynamicMap.mapMaximized;
        float inverse = 1f / Mathf.Max(0.0001f, map.mapImage.transform.localScale.x);
        mark.End.localPosition = OnMap(position, map.mapDisplayFactor);
        mark.End.localScale = Vector3.one * (full ? inverse : 0.6f * inverse);
        mark.End.rotation = map.transform.rotation;
        float size = box > 0f ? box : 22f;
        mark.End.sizeDelta = new Vector2(size, size);
        if (mark.Icon.sprite != icon) mark.Icon.sprite = icon;
        mark.Icon.enabled = icon != null;
        mark.Icon.color = colour;
        float thick = 2f / Mathf.Max(0.0001f, mark.End.lossyScale.x);
        for (int i = 0; i < mark.Box.Length; i++)
        {
            mark.Box[i].enabled = box > 0f;
            mark.Box[i].color = colour;
            mark.Box[i].rectTransform.sizeDelta = i < 2 ? new Vector2(thick, 0f) : new Vector2(0f, thick);
        }
        mark.Label.rectTransform.anchoredPosition = new Vector2(0f, icon == null ? 25f : 19f);
        mark.Label.text = full ? text : "";
        mark.Label.color = colour;
    }

    private Mark Next(ref int used)
    {
        if (used == _marks.Count) _marks.Add(NewMark());
        Mark mark = _marks[used++];
        mark.Request = null;
        mark.Entry = null;
        return mark;
    }

    private void Place(Mark mark, FlightEntry entry, GlobalPosition destination, FlightTask task, bool named,
        bool area, Unit target, float factor, float inverse)
    {
        SetActive(mark, true);
        mark.LineImage.enabled = true;
        // The list is only read now and then, and the box has to stay on a moving target.
        bool locked = target != null && !target.disabled && target.definition != null;
        if (locked && SceneSingleton<DynamicMap>.i.HQ is { } hq && hq != null && hq.TryGetKnownPosition(target, out GlobalPosition known))
            destination = known;
        if (!entry.Mine && System.Array.IndexOf(FlightRules.Settable, task) >= 0) (mark.Entry, mark.Task, mark.Position, mark.Target) = (entry, task, destination, target);
        Vector3 from = OnMap(entry.Aircraft.GlobalPosition(), factor), to = OnMap(destination, factor);
        Vector3 along = to - from;
        Color colour = TaskColours.Of(task);
        bool full = DynamicMap.mapMaximized;
        float strength = area ? 0.2f : entry.Mine ? 1f : task != FlightTask.Escort && (entry.Lock == null || target != entry.Lock) && (entry.Intent.Likely || entry.Guessed) ? 0.35f : 0.65f;

        mark.Line.localPosition = from;
        mark.Line.localEulerAngles = new Vector3(0f, 0f, -Mathf.Atan2(along.x, along.y) * Mathf.Rad2Deg);
        // One screen pixel at any zoom. The game's radar warning lines are eight wide, so the two never look alike.
        mark.Line.localScale = new Vector3(1f / Mathf.Max(0.0001f, transform.lossyScale.x), along.magnitude, 1f);
        mark.LineImage.color = new Color(colour.r, colour.g, colour.b, strength);

        mark.End.localPosition = to;
        // Unit icons are as big on the small map as on the full one, so the boxes around them are too.
        mark.End.localScale = Vector3.one * (full || locked ? inverse : 0.6f * inverse);
        float size = locked ? BoxSize(target) : 22f;
        mark.End.sizeDelta = new Vector2(size, size);
        mark.Label.rectTransform.anchoredPosition = new Vector2(0f, -size / 2f - 8f);
        // The small map turns with the aircraft; what is written on it stays level.
        mark.End.rotation = SceneSingleton<DynamicMap>.i.transform.rotation;
        Sprite icon = locked || area && task == FlightTask.None ? null : Icon(task);
        if (mark.Icon.sprite != icon) mark.Icon.sprite = icon;
        mark.Icon.enabled = icon != null;
        // As strong as the label, since the line to a guessed area is too faint to make out an icon by.
        mark.Icon.color = new Color(colour.r, colour.g, colour.b, area ? 0.4f : strength);
        // Two screen pixels at any zoom.
        float thick = 2f / Mathf.Max(0.0001f, mark.End.lossyScale.x);
        for (int i = 0; i < mark.Box.Length; i++)
        {
            mark.Box[i].enabled = locked;
            if (!locked) continue;
            mark.Box[i].color = mark.LineImage.color;
            mark.Box[i].rectTransform.sizeDelta = i < 2 ? new Vector2(thick, 0f) : new Vector2(0f, thick);
        }
        mark.Label.text = !named || !full || area && task == FlightTask.None ? "" : task == entry.Intent.Task ? entry.TaskName : FlightRules.Name(task);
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
        mark.Icon = mark.End.gameObject.AddComponent<Image>();
        mark.Icon.raycastTarget = false;
        mark.Icon.preserveAspect = true;
        for (int i = 0; i < mark.Box.Length; i++)
        {
            RectTransform side = Ui.Rect("Box", mark.End);
            // Along one side of the square, its whole length.
            side.anchorMin = i switch { 1 => new Vector2(1f, 0f), 3 => new Vector2(0f, 1f), _ => Vector2.zero };
            side.anchorMax = i switch { 0 => new Vector2(0f, 1f), 2 => new Vector2(1f, 0f), _ => Vector2.one };
            mark.Box[i] = side.gameObject.AddComponent<Image>();
            mark.Box[i].raycastTarget = false;
        }
        mark.Label = Ui.Label("", mark.End, _sample, 11f, Color.white);
        mark.Label.alignment = TextAlignmentOptions.Center;
        mark.Label.overflowMode = TextOverflowModes.Overflow;
        mark.Label.rectTransform.sizeDelta = new Vector2(90f, 14f);
        return mark;
    }
}
