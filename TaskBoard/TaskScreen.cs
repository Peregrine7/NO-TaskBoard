using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.UIStyleSystem;
using NuclearOption.Networking;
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
    private const float Width = 450f, Height = 900f, Margin = 10f, Tools = 82f, Header = 116f, TabHeight = 28f, Gap = 6f, Spacing = 3f;
    private const float RowHeight = 44f, LineHeight = 18f;
    private const string EvenLines = "<line-height=17>";
    private static string _arrow;
    private static readonly Vector3[] Corners = new Vector3[4];
    private static readonly Color Dim = new(0.62f, 0.68f, 0.64f);

    internal static TaskScreen Instance;
    internal Button Template => _setLabel.GetComponentInParent<Button>(true);

    private GameObject _panel;
    // You and your group, always in sight; then everybody else, or what there is to do.
    private Section _own, _others, _tasks;
    private readonly List<ListItem> _items = new();
    private Button _helpButton, _askButton;
    private TextMeshProUGUI _helpLabel, _askLabel;
    private Button _playersTab, _tasksTab;
    private TextMeshProUGUI _playersLabel, _tasksLabel;
    private bool _onTasks = true;
    // Until when the lists are held at the top.
    private float _topUntil;
    private Aircraft _selected;     // last picked on the map or in the list
    private TextMeshProUGUI _sample, _linesLabel, _setLabel, _clearLabel, _shareLabel, _markerLabel;
    private Button _lines, _share, _marker;
    private bool _shown;

    private sealed class Section
    {
        internal RectTransform Root, Content;
        internal ScrollRect Scroll;
        internal readonly List<Row> Rows = new();
        internal RectTransform View => Scroll.viewport != null ? Scroll.viewport : Root;
    }

    private sealed class Row
    {
        internal GameObject Root;
        internal LayoutElement Size;
        internal TMP_Text Left, Right;
        internal Image Bar, Mod, Back;
        internal ListItem Item;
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
        if (Input.mouseScrollDelta.y != 0f || Input.GetMouseButtonDown(0)) _topUntil = 0f;
        if (_panel.activeInHierarchy && Time.unscaledTime < _topUntil) ToTop();
        if (_panel.activeInHierarchy == _shown) return;
        _shown = !_shown;
        if (_shown)
        {
            Refresh();
            HoldAtTop();
        }
        else
        {
            TaskPicker.Close();
            FollowMenu.Close();
        }
    }

    // Past the next time the list is read, as rows that change height or are new would move it.
    private void HoldAtTop()
    {
        _topUntil = Time.unscaledTime + 1.5f;
        ToTop();
    }

    private void ToTop()
    {
        foreach (Section section in new[] { _own, _tasks, _others })
        {
            if (!section.Root.gameObject.activeInHierarchy) continue;
            section.Scroll.velocity = Vector2.zero;
            section.Scroll.verticalNormalizedPosition = 1f;
        }
    }

    // Level with the full-screen map at the top and the bottom, whatever size the game gives it. The game also
    // shrinks its side screens, this one with them, on displays less wide than 16:9.
    private void MatchMap()
    {
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        if (!DynamicMap.mapMaximized || map == null || map.mapBackground == null) return;
        map.mapBackground.rectTransform.GetWorldCorners(Corners);
        Transform parent = transform.parent;
        float bottom = parent.InverseTransformPoint(Corners[0]).y, top = parent.InverseTransformPoint(Corners[1]).y;
        var root = (RectTransform)transform;
        float height = (top - bottom) / Mathf.Max(0.1f, root.localScale.y), middle = (top + bottom) / 2f;
        Vector3 at = root.localPosition;
        if (height < 100f || Mathf.Abs(root.sizeDelta.y - height) < 0.5f && Mathf.Abs(at.y - middle) < 0.5f) return;
        root.sizeDelta = new Vector2(Width, height);
        root.localPosition = new Vector3(at.x, middle, at.z);
        Arrange();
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
        _share = Toggle(Tool(template, 3, "TEAM CHAT", ToggleShare, out _shareLabel));
        _marker = Toggle(Copy(template, _panel.transform, "SHOW OBJECTIVE ON HUD", ToggleMarker, out _markerLabel));
        Top((RectTransform)_marker.transform, 0f, Tools, Width - 2f * Margin, TabHeight);

        _own = NewSection(list, "Own Group");
        _others = NewSection(list, "Aircraft");
        _playersTab = Toggle(Copy(template, _panel.transform, "PLAYER LIST", () => ShowTab(false), out _playersLabel));
        _tasksTab = Toggle(Copy(template, _panel.transform, "TASK LIST", () => ShowTab(true), out _tasksLabel));
        _tasks = NewSection(list, "Tasks");
        _helpButton = Toggle(Copy(template, _panel.transform, "HELP!", CallHelp, out _helpLabel));
        _askButton = Toggle(Copy(template, _panel.transform, "CREATE REQUEST", ToggleAsk, out _askLabel));
        Arrange();
    }

    private Section NewSection(GameObject list, string name)
    {
        GameObject scroll = Instantiate(list, _panel.transform, false);
        scroll.name = name;
        var section = new Section { Root = (RectTransform)scroll.transform, Scroll = scroll.GetComponent<ScrollRect>() };
        section.Content = section.Scroll.content;
        // Grows downwards.
        section.Content.pivot = new Vector2(section.Content.pivot.x, 1f);
        for (int i = section.Content.childCount - 1; i >= 0; i--) Destroy(section.Content.GetChild(i).gameObject);
        var layout = section.Content.GetComponent<VerticalLayoutGroup>();
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        layout.childScaleWidth = layout.childScaleHeight = false;
        layout.spacing = Spacing;
        // The list's mask hides its outermost pixels, and with them the line at the left edge of a row.
        layout.padding = new RectOffset(4, 4, layout.padding.top, layout.padding.bottom);
        scroll.SetActive(true);
        return section;
    }

    private void ShowTab(bool tasks)
    {
        _onTasks = tasks;
        Refresh();
        HoldAtTop();
    }

    // From the top: your group, as tall as it is but never most of the panel; the two buttons; the list.
    private void Arrange()
    {
        float down = Header;
        bool grouped = Mathf.Min(FlightBoard.OwnGroup, FlightBoard.Entries.Count) > 0;
        _own.Root.gameObject.SetActive(grouped);
        if (grouped)
        {
            RectOffset padding = _own.Content.GetComponent<VerticalLayoutGroup>().padding;
            float height = padding.top + padding.bottom - Spacing;
            foreach (Row row in _own.Rows)
                if (row.Item != null) height += row.Size.minHeight + Spacing;
            // The frame around the rows, if the game's list has one, and a little so that it does not scroll for nothing.
            if (_own.Scroll.viewport != null) height += Mathf.Clamp(_own.Root.rect.height - _own.View.rect.height, 0f, 20f);
            height = Mathf.Min(height + 1f, ((RectTransform)_panel.transform).rect.height * 0.4f);
            Top(_own.Root, 0f, down, Width - 2f * Margin, height);
            down += height + Gap;
        }
        float half = (Width - 2f * Margin - Gap) / 2f;
        Top((RectTransform)_tasksTab.transform, -(half + Gap) / 2f, down, half, TabHeight);
        Top((RectTransform)_playersTab.transform, (half + Gap) / 2f, down, half, TabHeight);
        down += TabHeight + Gap;
        _others.Root.gameObject.SetActive(!_onTasks);
        Ui.Stretch(_others.Root, Margin, Margin, Margin, down);
        _tasks.Root.gameObject.SetActive(_onTasks);
        _helpButton.gameObject.SetActive(_onTasks);
        _askButton.gameObject.SetActive(_onTasks);
        Top((RectTransform)_helpButton.transform, -(half + Gap) / 2f, down, half, TabHeight);
        Top((RectTransform)_askButton.transform, (half + Gap) / 2f, down, half, TabHeight);
        Ui.Stretch(_tasks.Root, Margin, Margin, Margin, down + TabHeight + Gap);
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
        // SET TASK is copied too, and may be dim.
        label.alpha = 1f;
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

    private void ToggleMarker()
    {
        Plugin.TaskMarker.Value = !Plugin.TaskMarker.Value;
        Refresh();
    }

    private void ToggleSet()
    {
        bool open = TaskPicker.IsOpen && !TaskPicker.ForRequest;
        TaskPicker.Close();
        if (!open && FlightBoard.CanSetOwn) TaskPicker.Open(Template);
        Refresh();
    }

    private void ToggleAsk()
    {
        bool open = TaskPicker.ForRequest;
        TaskPicker.Close();
        if (!open && !TaskRequests.Full)
        {
            Button template = Template;
            FollowMenu.OpenRequests(_panel, (RectTransform)_askButton.transform, template, () => TaskPicker.Open(template, true));
        }
        Refresh();
    }

    private float _helpRefused = -4f;

    private void CallHelp()
    {
        if (!TaskRequests.Calling && !TaskRequests.CanCall) _helpRefused = Time.unscaledTime;
        TaskRequests.ToggleHelp();
        Refresh();
    }

    internal void Refresh()
    {
        FlightLines.Ensure(_sample);
        if (!_panel.activeInHierarchy) return;
        Light(_lines, _linesLabel, Plugin.ShowLines.Value);
        Light(_share, _shareLabel, Plugin.ShareTask.Value);
        Light(_marker, _markerLabel, Plugin.TaskMarker.Value);
        // You may have lost your aircraft while choosing.
        if (TaskPicker.ForTask && !FlightBoard.CanSetOwn) TaskPicker.Close();
        _setLabel.alpha = FlightBoard.CanSetOwn ? 1f : 0.35f;
        _setLabel.text = TaskPicker.ForTask ? "CLICK MAP" : "SET TASK";
        _clearLabel.alpha = FlightBoard.HasOwnTask ? 1f : 0.35f;

        Light(_playersTab, _playersLabel, !_onTasks);
        Light(_tasksTab, _tasksLabel, _onTasks);
        // How many are waiting for somebody, in red while one of them is a call for help.
        int waiting = 0;
        foreach (TaskRequest request in TaskRequests.All)
        {
            if (!request.Leads || !request.Waiting || request.Mine || request.Parts != null && request.Parts.Exists(p => p.Mine)) continue;
            waiting++;
            if (request.Help) _tasksTab.image.color = _tasksLabel.color = TaskColours.Help;
        }
        _tasksLabel.text = waiting > 0 ? $"TASK LIST ({waiting})" : "TASK LIST";
        _helpLabel.text = TaskRequests.Calling ? "CANCEL HELP" : Time.unscaledTime - _helpRefused < 4f ? "NOT AT BASE" : "HELP!";
        _helpButton.image.color = _helpLabel.color = TaskRequests.Calling || TaskRequests.CanCall ? TaskColours.Help : Color.grey;
        // Right-clicking one of yours removes it and makes room.
        _askLabel.text = TaskPicker.ForRequest ? "CLICK MAP" : TaskRequests.Full ? $"{RequestRules.Most} REQUESTS ACTIVE" : "CREATE REQUEST";
        Light(_askButton, _askLabel, !TaskRequests.Full);

        List<FlightEntry> entries = FlightBoard.Entries;
        int own = Mathf.Min(FlightBoard.OwnGroup, entries.Count);
        Show(_own, Listed(entries, 0, own));
        Show(_others, Listed(entries, own, entries.Count), own > 0 ? "No other friendly aircraft" : "No friendly aircraft");
        if (_onTasks)
        {
            TaskList.Build(_items);
            Show(_tasks, _items);
        }
        Arrange();
    }

    private List<ListItem> Listed(List<FlightEntry> entries, int first, int end)
    {
        _items.Clear();
        for (int i = first; i < end; i++) _items.Add(new ListItem { Entry = entries[i], Depth = entries[i].Depth });
        return _items;
    }

    private void Show(Section section, List<ListItem> items, string none = null)
    {
        if (items.Count == 0 && none != null) items.Add(new ListItem { Text = none });
        List<Row> rows = section.Rows;
        while (rows.Count < items.Count) rows.Add(NewRow(section.Content));
        for (int i = 0; i < rows.Count; i++)
        {
            Row row = rows[i];
            ListItem item = row.Item = i < items.Count ? items[i] : null;
            row.Root.SetActive(item != null);
            if (item == null) continue;
            bool selected = item.Entry != null && _selected != null && item.Entry.Aircraft == _selected;
            // Your own is dark, to find it at a glance. Tasks stand out a little from the players under them. Light greys
            // drown the coloured names, so these stay low.
            row.Back.color = selected ? new Color(1f, 1f, 1f, 0.12f) : item.Heading ? Color.clear
                : item.Entry != null && item.Entry.Mine ? new Color(0f, 0f, 0f, 0.6f)
                : new Color(1f, 1f, 1f, item.Request != null || item.Group != null ? 0.05f : 0.02f);
            row.Left.alpha = item.Group is { Chosen: false } ? 0.8f : 1f;
            if (item.Entry != null) Fill(row);
            else if (item.Request != null) FillRequest(row, item.Request);
            else if (item.Group != null) FillGroup(row, item.Group);
            else
            {
                row.Left.text = item.Heading ? $"{DimTag}{item.Text}</color>" : item.Text;
                row.Right.text = "";
                row.Mod.enabled = false;
                Indent(row, 0, Color.clear);
                row.Size.minHeight = row.Size.preferredHeight = RowHeight - LineHeight;
            }
        }
    }

    private static readonly string DimTag = $"<color=#{ColorUtility.ToHtmlStringRGB(Dim)}>";

    private static void FillRequest(Row row, TaskRequest request)
    {
        string where = PlaceNames.InList(request.Position, request.Task);
        string from = request.From != null ? Plain(request.From.GetDisplayName(PlayerNameContext.Other)) : "";
        int joined = request.Parts?.Sum(p => p.Players) ?? request.Players, nearby = request.Parts?.Sum(p => p.Nearby) ?? request.Nearby;
        string status = joined > 0 ? $"{joined} joined" : nearby > 0 ? $"{nearby} nearby" : "UNASSIGNED";
        Aircraft own = GameManager.GetLocalPlayer<Player>(out var me) ? me.Aircraft : null;
        string away = own == null || own.disabled || request.Mine && request.Kind != RequestKind.Task ? ""
            : UnitConverter.DistanceReading(TaskRequests.Flat(own.GlobalPosition() - request.Position));
        // With somebody on one part, which others still need somebody.
        string needs = request.Parts != null && joined > 0 && request.Waiting
            ? "needs " + string.Join(" + ", request.Parts.Where(p => p.Players == 0).Select(p => p.Name)) : "";
        if (request.Kind is RequestKind.Join or RequestKind.Escort)
            FillTask(row, request.Title, TaskColours.Of(FlightTask.Escort), from,
                status, needs.Length > 0 && where.Length > 0 ? $"{needs}, {where}" : needs + where, away);
        else if (request.Help) FillTask(row, "HELP!", TaskColours.Help, from, joined > 0 ? $"{joined} helping" : "UNASSIGNED", where, away);
        else if (request.Parts == null) FillTask(row, request.Name, TaskColours.Of(request.Task), where, status, About(request), away);
        else
        {
            FillTask(row, request.Title, TaskColours.Of(TaskRequests.PartForYou(request).Task), where, status,
                string.Join(", ", request.Parts.Select(About).Prepend(needs).Where(about => !string.IsNullOrEmpty(about)).Distinct()), away, request.ColouredTitle);
        }
    }

    private static string About(TaskRequest request) => request.Server ? request.Delivery == Delivery.None ? request.Text
            : Deliveries.Rest(request.Text, PlaceNames.Describe(request.Position, request.Task).Name)
        : (request.Target is { Gone: false } target ? Plain(UnitTarget.Name(target.Unit)) + ", " : "")
        + (request.Mine ? "your request" : "for " + (request.From != null ? Plain(request.From.GetDisplayName(PlayerNameContext.Other)) : ""));

    private static void FillGroup(Row row, TaskGroup group) => FillTask(row, FlightRules.Name(group.Task), TaskColours.Of(group.Task), Plain(group.Place),
        group.Players == 1 ? "1 player" : $"{group.Players} players", "", "");

    // A task by itself: what and where; how many are on it; then whose it is and how far off.
    private static void FillTask(Row row, string name, Color colour, string place, string status, string below, string away, string coloured = null)
    {
        Indent(row, 0, colour);
        row.Bar.enabled = true;
        row.Mod.enabled = false;
        string arrow = $" {Arrow(row.Left)} ";
        if (place.Length > 0) place = arrow + FlightRules.Wrap(place, (text, line) => Fits(row, line == 0 ? name + arrow + text : text, line == 0 ? status : away));
        string left = (coloured ?? $"<color=#{ColorUtility.ToHtmlStringRGB(colour)}>{name}</color>") + place;
        if (below.Length > 0) left += $"\n{DimTag}{Fit(row, "", below, place.Contains("\n") ? "" : away)}</color>";
        row.Left.text = EvenLines + left;
        // A set height only spaces the lines below the first, and the arrow makes that one taller. The same arrow unseen at
        // the other end keeps the two level.
        string level = place.Length > 0 ? $"<alpha=#00>{Arrow(row.Right)}<alpha=#FF>" : "";
        row.Right.text = EvenLines + level + status + (away.Length > 0 ? $"\n{DimTag}{away}</color>" : "");
        int lines = Mathf.Max(left.Split('\n').Length, away.Length > 0 ? 2 : 1);
        row.Size.minHeight = row.Size.preferredHeight = RowHeight + (lines - 2) * LineHeight;
    }

    // An icon was clicked on the map: a friendly aircraft is shown in the list, anything else ends that.
    internal void PickedOnMap(Unit unit)
    {
        if (!_panel.activeInHierarchy) return;
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        _selected = unit is Aircraft aircraft && map.HQ != null && aircraft.NetworkHQ == map.HQ ? aircraft : null;
        Refresh();
        if (_selected == null) return;
        _topUntil = 0f;
        // On the TASK LIST page too, if they are on any of them.
        if (_onTasks && Find(_tasks) == null && Find(_own) == null)
        {
            _onTasks = false;
            Refresh();
        }
        foreach (Section section in new[] { _own, _onTasks ? _tasks : _others })
        {
            Row row = Find(section);
            if (row == null) continue;
            RectTransform content = section.Content, rect = (RectTransform)row.Root.transform;
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            float middle = content.rect.yMax - content.InverseTransformPoint(rect.TransformPoint(rect.rect.center)).y;
            section.Scroll.velocity = Vector2.zero;
            section.Scroll.verticalNormalizedPosition = FlightRules.ScrollTo(middle, section.View.rect.height, content.rect.height);
        }
    }

    private Row Find(Section section) => section.Rows.Find(r => r.Item?.Entry != null && r.Item.Entry.Aircraft == _selected);

    private Row NewRow(RectTransform content)
    {
        RectTransform rect = Ui.Rect("Aircraft", content);
        var row = new Row { Root = rect.gameObject };
        var back = rect.gameObject.AddComponent<Image>();
        row.Back = back;
        row.Size = rect.gameObject.AddComponent<LayoutElement>();
        row.Left = Ui.Label("", rect, _sample, 15f, Color.white);
        Ui.Stretch(row.Left.rectTransform, 10f, 4f, 0f, 4f);
        row.Left.rectTransform.anchorMax = new Vector2(0.64f, 1f);
        row.Left.alignment = TextAlignmentOptions.TopLeft;
        // Each line is cut to fit by itself. An ellipsis on one would drop those below it.
        row.Left.overflowMode = TextOverflowModes.Overflow;
        row.Right = Ui.Label("", rect, _sample, 15f, Color.white);
        Ui.Stretch(row.Right.rectTransform, 4f, 4f, 10f, 4f);
        row.Right.rectTransform.anchorMin = new Vector2(0.64f, 0f);
        row.Right.alignment = TextAlignmentOptions.TopRight;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = back;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => Pick(row.Item));
        rect.gameObject.AddComponent<RightClick>().Clicked = click =>
        {
            Button template = Template;
            if (row.Item?.Request != null) FollowMenu.Open(_panel, click, template, row.Item.Request);
            else if (row.Item?.Group != null) FollowMenu.Open(_panel, click, template, row.Item.Group);
            else FollowMenu.Open(_panel, click, template, row.Item?.Entry);
        };
        RectTransform bar = Ui.Rect("Follows", rect);
        bar.anchorMin = Vector2.zero;
        bar.anchorMax = bar.pivot = new Vector2(0f, 1f);
        row.Bar = bar.gameObject.AddComponent<Image>();
        row.Bar.raycastTarget = false;
        RectTransform mod = Ui.Rect("Has Task Board", rect);
        mod.anchorMin = Vector2.zero;
        mod.anchorMax = mod.pivot = new Vector2(0f, 1f);
        row.Mod = mod.gameObject.AddComponent<Image>();
        row.Mod.raycastTarget = false;
        return row;
    }

    private static bool WantsCompany(TaskRequest request) => request.Kind is RequestKind.Escort or RequestKind.Join;

    // Click a task to see where on the map it is.
    private void Pick(ListItem item)
    {
        if (item == null) return;
        if (item.Entry != null)
        {
            Pick(item.Entry);
            if (TaskRequests.All.Exists(r => WantsCompany(r) && r.Maker == item.Entry)) FlightLines.PointBoth(item.Entry, TaskColours.Of(FlightTask.Escort));
        }
        // Whoever flies with them goes where they go.
        else if (item.Request != null && WantsCompany(item.Request) && FlightLines.PointBoth(item.Request.Maker, TaskColours.Of(FlightTask.Escort))) return;
        else if ((item.Request != null ? item.Request.Position : item.Group?.Position) is { } position)
        {
            SceneSingleton<DynamicMap>.i.SetMapTarget(position);
            FlightLines.Point(position, item.Request is { Help: true } ? TaskColours.Help
                : TaskColours.Of(item.Group?.Task ?? (item.Request.Kind == RequestKind.Task ? item.Request.Task : FlightTask.Escort)));
        }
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
        FlightEntry entry = row.Item.Entry;
        string dim = $"<color=#{ColorUtility.ToHtmlStringRGB(Dim)}>";
        FlightIntent intent = entry.Intent;
        Indent(row, row.Item.Depth, TaskColours.Of(entry.ShownTask));
        // Players only: green with Task Board, grey without, as far as is known.
        row.Mod.enabled = entry.Human;
        row.Mod.color = entry.Mine || TaskSharing.HasMod(entry.Player) ? new Color(0.3f, 0.9f, 0.4f, 0.8f) : new Color(0.75f, 0.75f, 0.75f, 0.5f);
        string how = entry.Leader != null && !entry.Escort ? "joined" : entry.Shared ? "shared"
            // Worked out rather than set, so there is nothing for CLEAR to clear.
            : entry.Mine && !FlightBoard.HasOwnTask && intent.Task is not (FlightTask.None or FlightTask.Rtb) ? "auto" : "";
        string note = how.Length == 0 ? "" : $" ({how})";
        string stage = entry.Landed ? "LANDED" : FlightRules.Name(intent.Phase);
        string arrow = $" {Arrow(row.Left)} ";
        string away = "", where = "";
        if (entry.Position.HasValue)
        {
            float distance = FastMath.Distance(entry.Aircraft.GlobalPosition(), entry.Position.Value);
            away = UnitConverter.DistanceReading(distance) + (entry.EtaMinutes.HasValue ? $"  ~{entry.EtaMinutes} min" : "");
            // Beside the stage and, if it needs a second line, the distance.
            string before = entry.TaskName + note + arrow;
            where = arrow + FlightRules.Wrap(Plain(entry.Destination), (text, line) =>
                Fits(row, line == 0 ? before + text : text, line == 0 ? stage : away));
        }
        string pilot = Fit(row, entry.Mine ? " (you)" : "", Plain(entry.Pilot), entry.Airframe);
        string left = $"{pilot}{(entry.Mine ? " (you)" : "")}\n"
            + $"<color=#{ColorUtility.ToHtmlStringRGB(TaskColours.Of(entry.ShownTask))}>{entry.TaskName}</color>"
            + $"{dim}{note}</color>{where}";
        string right = $"{dim}{Plain(entry.Airframe)}</color>\n{stage}";
        if (entry.Position.HasValue)
        {
            string target = Plain(UnitTarget.Name(entry.Target));
            if (target.Length == 0 && entry.Escorted is { } to) target = "to " + Plain(to.Destination);
            bool below = where.Contains("\n");
            if (target.Length > 0)
                left += $"\n{dim}{Fit(row, "", target, below ? "" : away)}</color>";
            right += $"\n{dim}{away}</color>";
        }
        // The arrow's font has taller lines. A set height keeps the two ends of each line level.
        row.Left.text = EvenLines + left;
        row.Right.text = EvenLines + right;
        int lines = Mathf.Max(left.Split('\n').Length, entry.Position.HasValue ? 3 : 2);
        row.Size.minHeight = row.Size.preferredHeight = RowHeight + (lines - 2) * LineHeight;
    }

    // The game's own font has no arrow; the one TextMeshPro falls back to does, but low: raised to the middle
    // of the capitals beside it.
    private static string Arrow(TMP_Text label) => _arrow ??=
        label.font != null && label.font.HasCharacter('\u2192', true, true) ? "<voffset=0.25em>\u2192</voffset>" : ">";

    // `text` cut down until its line, with `beside` on it too, stops short of what is at the other end.
    private static string Fit(Row row, string beside, string text, string end)
    {
        for (int cut = 0; cut < 40 && !Fits(row, text + beside, end); cut++) text = FlightRules.Shorten(text);
        return text;
    }

    private static bool Fits(Row row, string text, string end)
    {
        float width = ((RectTransform)row.Root.transform).rect.width;
        // Not laid out yet: as narrow as the scroll bar can make it.
        if (width <= 100f) width = Width - 2f * Margin - 26f;
        float room = width - row.Left.rectTransform.offsetMin.x - 10f;
        if (end.Length > 0) room -= 10f + row.Right.GetPreferredValues(end).x;
        return row.Left.GetPreferredValues(text).x <= room;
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
        float edge = depth > 0 ? inset + 4f : 0f;
        row.Mod.rectTransform.offsetMin = new Vector2(edge, 0f);
        row.Mod.rectTransform.offsetMax = new Vector2(edge + 3f, 0f);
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
