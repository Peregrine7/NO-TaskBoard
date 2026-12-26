using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace TaskBoard;

// The TASK screen of the full-screen map. The game has spare buttons down each side of the map; this
// takes the first free one on the right, under MIS, and the game opens and closes it like its own.
// The backgrounds, buttons and scrolling list are copies of the game's, so they follow its look.
internal sealed class TaskScreen : MonoBehaviour
{
    // The height is only until the map opens; from then on it is the map's. The game's own screens are 650 tall.
    private const float Width = 450f, Height = 900f, Margin = 10f, Header = 84f;
    private const float RowHeight = 44f, TallRowHeight = 62f;
    private static char _arrow;
    private static readonly Vector3[] Corners = new Vector3[4];
    private static readonly Color Dim = new(0.62f, 0.68f, 0.64f);

    internal static TaskScreen Instance;

    private GameObject _panel;
    private RectTransform _content;
    private ScrollRect _scroll;
    private Aircraft _selected;     // last picked on the map or in the list
    private TextMeshProUGUI _sample, _linesLabel, _setLabel, _clearLabel, _shareLabel;
    private Button _lines, _share;
    private readonly List<Row> _rows = new();
    private bool _shown;

    private sealed class Row
    {
        internal GameObject Root;
        internal LayoutElement Size;
        internal TMP_Text Left, Right;
        internal Image Bar, Back;
        internal FlightEntry Entry;
    }

    internal static void Create(VirtualMFD mfd, List<Button> buttons, List<MFDScreen> screens)
    {
        int slot = 0;
        while (slot < screens.Count && screens[slot] != null) slot++;
        MFDScreen mission = screens.FirstOrDefault(s => s != null && s.GetComponent<ObjectiveInfoList>() != null);
        if (slot >= buttons.Count || mission == null)
        {
            Plugin.Logger.LogWarning("Task screen: no free map button.");
            return;
        }
        Traverse source = Traverse.Create(mission.GetComponent<ObjectiveInfoList>());

        RectTransform root = Ui.Rect("Task Board Tasks", mission.transform.parent);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0f, 0.5f);
        root.sizeDelta = new Vector2(Width, Height);
        CopyImage(mission.gameObject, root.gameObject);
        RectTransform panel = Ui.Rect("DisplayPanel", root);
        Ui.Stretch(panel);
        CopyImage(mission.displayPanel, panel.gameObject);

        var view = root.gameObject.AddComponent<TaskScreen>();
        view._panel = panel.gameObject;
        view.Build(source.Field("objectiveButton").GetValue<Button>(), source.Field("objectiveInfo").GetValue<GameObject>());

        // Only now that everything is built does the game get to know about it.
        Button button = buttons[slot];
        var screen = root.gameObject.AddComponent<MFDScreen>();
        screen.shortName = "TASK";
        screen.displayPanel = view._panel;
        screen.label = button.GetComponentInChildren<TextMeshProUGUI>(true);
        screen.highlight = button.transform.Find("Highlight").GetComponent<Image>();
        while (screens.Count <= slot) screens.Add(null);
        screens[slot] = screen;
        button.enabled = true;
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(() => mfd.PressRightButton(button));

        Instance = view;
        FlightBoard.Changed += view.Refresh;
    }

    private static void CopyImage(GameObject from, GameObject to)
    {
        var source = from.GetComponent<Image>();
        if (source == null) return;
        var image = to.AddComponent<Image>();
        image.sprite = source.sprite;
        image.type = source.type;
        image.fillCenter = source.fillCenter;       // the outer frame has none
        image.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
        image.material = source.material;
        image.color = source.color;
        image.raycastTarget = source.raycastTarget;
        image.enabled = source.enabled;
    }

    private void OnDestroy()
    {
        FlightBoard.Changed -= Refresh;
        if (Instance == this) Instance = null;
    }

    // The game switches the panel on and off with its button, and when the map closes.
    private void Update()
    {
        if (_panel.activeInHierarchy) MatchMap();
        if (_panel.activeInHierarchy == _shown) return;
        _shown = !_shown;
        if (_shown) Refresh();
        else
        {
            TaskPicker.Close();
            FollowMenu.Close();
        }
    }

    // Level with the full-screen map at the top and the bottom, whatever size the game gives it.
    private void MatchMap()
    {
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        if (!DynamicMap.mapMaximized || map == null || map.mapBackground == null) return;
        map.mapBackground.rectTransform.GetWorldCorners(Corners);
        Transform parent = transform.parent;
        float bottom = parent.InverseTransformPoint(Corners[0]).y, top = parent.InverseTransformPoint(Corners[1]).y;
        var root = (RectTransform)transform;
        float height = top - bottom, middle = (top + bottom) / 2f;
        Vector3 at = root.localPosition;
        if (height < 100f || Mathf.Abs(root.sizeDelta.y - height) < 0.5f && Mathf.Abs(at.y - middle) < 0.5f) return;
        root.sizeDelta = new Vector2(Width, height);
        root.localPosition = new Vector3(at.x, middle, at.z);
    }

    private void Build(Button template, GameObject list)
    {
        _sample = template.GetComponentInChildren<TextMeshProUGUI>(true);
        TMP_Text title = Ui.Label("TASKS", _panel.transform, _sample, 20f, Color.white);
        title.alignment = TextAlignmentOptions.Center;
        Top(title.rectTransform, 0f, 8f, Width - 2f * Margin, 28f);

        _lines = Toggle(Tool(template, 0, "SHOW LINES", ToggleLines, out _linesLabel));
        Tool(template, 1, "SET TASK", ToggleSet, out _setLabel);
        Tool(template, 2, "CLEAR", FlightBoard.ClearOwnTask, out _clearLabel);
        _share = Toggle(Tool(template, 3, "SHARE TASK", ToggleShare, out _shareLabel));

        GameObject scroll = Instantiate(list, _panel.transform, false);
        scroll.name = "Aircraft";
        Ui.Stretch((RectTransform)scroll.transform, Margin, Margin, Margin, Header);
        _scroll = scroll.GetComponent<ScrollRect>();
        _content = _scroll.content;
        for (int i = _content.childCount - 1; i >= 0; i--) Destroy(_content.GetChild(i).gameObject);
        var layout = _content.GetComponent<VerticalLayoutGroup>();
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        layout.childScaleWidth = layout.childScaleHeight = false;
        layout.spacing = 3f;
        scroll.SetActive(true);
    }

    private Button Tool(Button template, int index, string text, UnityAction click, out TextMeshProUGUI label)
    {
        Button button = Copy(template, _panel.transform, text, click, out label);
        Top((RectTransform)button.transform, (index - 1.5f) * 108f, 44f, 102f, 32f);
        return button;
    }

    // Lit and unlit like the Map Options buttons, so without the green tint and theme colour of its original.
    private static Button Toggle(Button button)
    {
        button.transition = Selectable.Transition.None;
        foreach (ImageStyleApplier style in button.GetComponentsInChildren<ImageStyleApplier>(true)) Destroy(style);
        return button;
    }

    private static void Light(Button button, TMP_Text label, bool on)
    {
        Color colour = on ? ThemeManager.Active.ColorTheme.AllClear : Color.grey;
        button.image.color = colour;
        label.color = colour;
    }

    private static void Top(RectTransform rect, float x, float down, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x, -down);
    }

    // A copy of a game button without the game's own click action.
    internal static Button Copy(Button template, Transform parent, string text, UnityAction click,
        out TextMeshProUGUI label)
    {
        Button button = Instantiate(template, parent, false);
        button.name = "Task Board " + text;
        button.gameObject.SetActive(true);
        button.interactable = true;
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(click);
        label = button.GetComponentInChildren<TextMeshProUGUI>(true);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.text = text;
        return button;
    }

    private void ToggleLines()
    {
        Plugin.ShowLines.Value = !Plugin.ShowLines.Value;
        Refresh();
    }

    private void ToggleShare()
    {
        Plugin.ShareTask.Value = !Plugin.ShareTask.Value;
        Refresh();
    }

    private void ToggleSet()
    {
        if (TaskPicker.IsOpen) TaskPicker.Close();
        else TaskPicker.Open(_setLabel.GetComponentInParent<Button>(true));
        Refresh();
    }

    internal void Refresh()
    {
        FlightLines.Ensure(_sample);
        if (!_panel.activeInHierarchy) return;
        Light(_lines, _linesLabel, Plugin.ShowLines.Value);
        Light(_share, _shareLabel, Plugin.ShareTask.Value);
        _setLabel.text = TaskPicker.IsOpen ? "CLICK MAP" : "SET TASK";
        _clearLabel.alpha = FlightBoard.HasOwnTask ? 1f : 0.35f;

        List<FlightEntry> entries = FlightBoard.Entries;
        while (_rows.Count < Mathf.Max(1, entries.Count)) _rows.Add(NewRow());
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            row.Entry = i < entries.Count ? entries[i] : null;
            row.Root.SetActive(row.Entry != null || i == 0);
            bool selected = row.Entry != null && _selected != null && row.Entry.Aircraft == _selected;
            // Your own is dark, to find it at a glance.
            row.Back.color = selected ? new Color(1f, 1f, 1f, 0.3f)
                : row.Entry != null && row.Entry.Mine ? new Color(0f, 0f, 0f, 0.6f) : new Color(1f, 1f, 1f, 0.05f);
            if (row.Entry != null) Fill(row);
            else if (i == 0)
            {
                row.Left.text = "No friendly aircraft";
                row.Right.text = "";
                Indent(row, 0, Color.clear);
                row.Size.minHeight = row.Size.preferredHeight = RowHeight;
            }
        }
    }

    // An icon was clicked on the map: a friendly aircraft is shown in the list, anything else ends that.
    internal void PickedOnMap(Unit unit)
    {
        if (!_panel.activeInHierarchy) return;
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        _selected = unit is Aircraft aircraft && map.HQ != null && aircraft.NetworkHQ == map.HQ ? aircraft : null;
        Refresh();
        if (_selected == null) return;
        Row row = _rows.Find(r => r.Entry != null && r.Entry.Aircraft == _selected);
        if (row == null) return;
        LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
        var rect = (RectTransform)row.Root.transform;
        float middle = _content.rect.yMax - _content.InverseTransformPoint(rect.TransformPoint(rect.rect.center)).y;
        RectTransform view = _scroll.viewport != null ? _scroll.viewport : (RectTransform)_scroll.transform;
        _scroll.velocity = Vector2.zero;
        _scroll.verticalNormalizedPosition = FlightRules.ScrollTo(middle, view.rect.height, _content.rect.height);
    }

    private Row NewRow()
    {
        RectTransform rect = Ui.Rect("Aircraft", _content);
        var row = new Row { Root = rect.gameObject };
        var back = rect.gameObject.AddComponent<Image>();
        row.Back = back;
        row.Size = rect.gameObject.AddComponent<LayoutElement>();
        row.Left = Ui.Label("", rect, _sample, 15f, Color.white);
        Ui.Stretch(row.Left.rectTransform, 10f, 4f, 0f, 4f);
        row.Left.rectTransform.anchorMax = new Vector2(0.64f, 1f);
        row.Left.alignment = TextAlignmentOptions.TopLeft;
        row.Right = Ui.Label("", rect, _sample, 15f, Color.white);
        Ui.Stretch(row.Right.rectTransform, 4f, 4f, 10f, 4f);
        row.Right.rectTransform.anchorMin = new Vector2(0.64f, 0f);
        row.Right.alignment = TextAlignmentOptions.TopRight;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = back;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => Pick(row.Entry));
        rect.gameObject.AddComponent<RightClick>().Clicked =
            click => FollowMenu.Open(_panel, click, _setLabel.GetComponentInParent<Button>(true), row.Entry);
        RectTransform bar = Ui.Rect("Follows", rect);
        bar.anchorMin = Vector2.zero;
        bar.anchorMax = bar.pivot = new Vector2(0f, 1f);
        row.Bar = bar.gameObject.AddComponent<Image>();
        row.Bar.raycastTarget = false;
        return row;
    }

    // Click a row to centre the map on that aircraft and, while you have none of your own, to watch it.
    private void Pick(FlightEntry entry)
    {
        if (entry == null || entry.Aircraft == null) return;
        Aircraft aircraft = entry.Aircraft;
        _selected = aircraft;
        Refresh();
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        map.SetMapTarget(aircraft.GlobalPosition());
        Aircraft own = SceneSingleton<CombatHUD>.i.aircraft;
        if (own != null && !own.disabled || aircraft.disabled) return;

        // What clicking its map icon does. That click cannot be passed on from here: the game ignores it
        // unless the cursor is over the map.
        map.UnselectAll();
        map.SelectIcon(aircraft);
        CameraStateManager camera = SceneSingleton<CameraStateManager>.i;
        camera.transform.position = aircraft.transform.position + Vector3.up * aircraft.definition.height * 0.8f
            - camera.transform.forward * aircraft.definition.length * 2f;
        camera.transform.LookAt(aircraft.transform);
        camera.SetFollowingUnit(aircraft);
    }

    // Pilot and airframe; task, where to and stage; then, once that is known, the target, how far and how long.
    private static void Fill(Row row)
    {
        FlightEntry entry = row.Entry;
        string dim = $"<color=#{ColorUtility.ToHtmlStringRGB(Dim)}>";
        FlightIntent intent = entry.Intent;
        Indent(row, entry.Depth, TaskColours.Of(intent.Task));
        string note = entry.Leader != null && !entry.Escort ? " (joined)" : entry.Shared ? " (shared)" : "";
        string stage = entry.Landed ? "LANDED" : FlightRules.Name(intent.Phase);
        string arrow = $" {Arrow(row.Left)} ";
        string where = entry.Position.HasValue ? arrow + Fit(row, FlightRules.Name(intent.Task) + note + arrow, Plain(entry.Destination), stage) : "";
        string left = $"{Plain(entry.Pilot)}{(entry.Mine ? " (you)" : "")}\n"
            + $"<color=#{ColorUtility.ToHtmlStringRGB(TaskColours.Of(intent.Task))}>{FlightRules.Name(intent.Task)}</color>"
            + $"{dim}{note}</color>{where}";
        string right = $"{dim}{Plain(entry.Airframe)}</color>\n{stage}";
        if (entry.Position.HasValue)
        {
            float distance = FastMath.Distance(entry.Aircraft.GlobalPosition(), entry.Position.Value);
            left += $"\n{dim}{Plain(TargetName(entry.Target))}</color>";
            right += $"\n{dim}{UnitConverter.DistanceReading(distance)}"
                + (entry.EtaMinutes.HasValue ? $"  ~{entry.EtaMinutes} min" : "") + "</color>";
        }
        row.Left.text = left;
        row.Right.text = right;
        row.Size.minHeight = row.Size.preferredHeight = entry.Position.HasValue ? TallRowHeight : RowHeight;
    }

    // The game's own font has no arrow; the one TextMeshPro falls back to does.
    private static char Arrow(TMP_Text label)
    {
        if (_arrow == '\0') _arrow = label.font != null && label.font.HasCharacter('\u2192', true, true) ? '\u2192' : '>';
        return _arrow;
    }

    private static string TargetName(Unit target) =>
        target == null || target.definition == null ? ""
        : target is Aircraft && !string.IsNullOrEmpty(target.definition.bogeyName) ? target.definition.bogeyName : target.definition.unitName;

    // The destination, cut down until its line stops short of the stage at the other end of it.
    private static string Fit(Row row, string before, string where, string stage)
    {
        float room = Width - 2f * Margin - 10f - row.Left.rectTransform.offsetMin.x - 10f - row.Right.GetPreferredValues(stage).x;
        for (int cut = 0; cut < 40 && row.Left.GetPreferredValues(before + where).x > room; cut++) where = FlightRules.Shorten(where);
        return where;
    }

    // Followers sit in from their leader, with a bar in their task's colour.
    private static void Indent(Row row, int depth, Color colour)
    {
        float inset = Mathf.Min(depth, 3) * 22f;
        row.Left.rectTransform.offsetMin = new Vector2(10f + inset, 4f);
        row.Bar.enabled = depth > 0;
        row.Bar.color = colour;
        row.Bar.rectTransform.offsetMin = new Vector2(inset, 0f);
        row.Bar.rectTransform.offsetMax = new Vector2(inset + 3f, 0f);
    }

    // Player and server text must not be able to add its own formatting.
    private static string Plain(string text) => (text ?? "").Replace('<', '(').Replace('>', ')');
}

// The click rather than the selection: in flight the game does not select everything that can be clicked.
[HarmonyPatch(typeof(UnitMapIcon), nameof(UnitMapIcon.ClickIcon))]
internal static class TaskScreenMapClickPatch
{
    private static void Prefix(bool ___isSelected, out bool __state) => __state = ___isSelected;

    private static void Postfix(UnitMapIcon __instance, bool ___isSelected, bool __state)
    {
        if (TaskScreen.Instance == null || !SceneSingleton<DynamicMap>.i.IsCursorInMapRectangle()) return;
        bool deselected = __state && !___isSelected;
        try { TaskScreen.Instance.PickedOnMap(deselected ? null : __instance.unit); }
        catch (Exception e) { Plugin.Logger.LogWarning("Task screen could not follow the map: " + e); }
    }
}

// Before the game sets up its map buttons, so it sets this one up with them.
[HarmonyPatch(typeof(VirtualMFD), "Start")]
internal static class TaskScreenPatch
{
    private static void Prefix(VirtualMFD __instance, List<Button> ___rightButtons, List<MFDScreen> ___rightScreens)
    {
        if (!Plugin.TaskScreen.Value || GameManager.gameState == GameState.Editor) return;
        try { TaskScreen.Create(__instance, ___rightButtons, ___rightScreens); }
        catch (Exception e) { Plugin.Logger.LogWarning("Task screen unavailable: " + e); }
    }
}
