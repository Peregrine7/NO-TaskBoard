using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TaskBoard;

// SET TASK: a clear sheet over the full-screen map that takes the next click, then a menu of tasks and pings at
// that spot, or for the unit there. Its own key opens the menu at the cursor straight away. Dragging still pans the map,
// because the game reads that from the mouse directly.
internal sealed class TaskPicker : MonoBehaviour, IPointerClickHandler
{
    private static TaskPicker _open;
    private Button _template;
    private bool _request, _atCursor;
    private GameObject _menu;

    internal static bool IsOpen => _open != null;
    // For a request to the team, rather than a task of your own.
    internal static bool ForTask => _open != null && !_open._request && !_open._atCursor;
    internal static bool ForRequest => _open != null && _open._request && !_open._atCursor;

    internal static void Open(Button template, bool request = false)
    {
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        if (IsOpen || map == null || !DynamicMap.mapMaximized) return;
        RectTransform sheet = Ui.Rect("Task Board Task Picker", map.mapBackground.transform);
        Ui.Stretch(sheet);
        // Its own canvas, above the map's icon layers, which have theirs.
        var canvas = sheet.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 30;
        sheet.gameObject.AddComponent<GraphicRaycaster>();
        sheet.gameObject.AddComponent<Image>().color = Color.clear;
        _open = sheet.gameObject.AddComponent<TaskPicker>();
        _open._template = template;
        _open._request = request;
    }

    internal static void OpenAtCursor()
    {
        // Pressed again, it closes the menu.
        if (_open != null && _open._menu != null)
        {
            Finish();
            return;
        }
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        if (TaskScreen.Instance == null || map == null || map.HQ == null || !DynamicMap.mapMaximized || !map.IsCursorInMapRectangle()) return;
        // Until you have an aircraft the game itself uses the middle button, to move the camera there.
        if (Input.GetMouseButtonDown(2) && !FlightBoard.CanSetOwn) return;
        if (IsOpen || !FlightBoard.CanSetOwn && !Pings.Possible) return;
        Open(TaskScreen.Instance.Template);
        _open._atCursor = true;
        _open.ShowMenuAt(Input.mousePosition, null);
    }

    // The map can close without the TASK screen having been open.
    private void Update()
    {
        if (!DynamicMap.mapMaximized) Close();
    }

    // Outside the cockpit the game switches the whole map off instead, and Update with it.
    private void OnDisable()
    {
        if (_open == this) Close();
    }

    internal static void Close()
    {
        if (_open != null) Destroy(_open.gameObject);
        _open = null;
    }

    public void OnPointerClick(PointerEventData click)
    {
        // The end of a pan, by the map's own 10 pixel rule, is not a click.
        if ((click.position - click.pressPosition).sqrMagnitude >= 100f) return;
        if (click.button == PointerEventData.InputButton.Middle) return;
        if (click.button != PointerEventData.InputButton.Left || _atCursor)
        {
            Finish();
            return;
        }
        ShowMenuAt(click.position, click.pressEventCamera);
    }

    private void ShowMenuAt(Vector2 cursor, Camera camera)
    {
        GlobalPosition position = SceneSingleton<DynamicMap>.i.GetCursorCoordinates();
        if ((_request || FlightBoard.CanSetOwn) && UnitAt(cursor) is { } unit) ShowUnitMenu(cursor, camera, position, unit);
        else ShowMenu(cursor, camera, position);
    }

    private void ShowMenu(Vector2 cursor, Camera camera, GlobalPosition position)
    {
        if (_menu != null) Destroy(_menu);
        var choices = new List<(string, UnityAction)>();
        if (_request && _atCursor) choices.Add(RequestHeading);
        // Somebody else will fly a request, in whatever suits it.
        Load? load = _request ? null : FlightBoard.OwnLoad();
        int transport = -1;
        if (_request || FlightBoard.CanSetOwn) foreach (FlightTask task in FlightRules.Settable)
        {
            // Only what your aircraft and its load are fit for.
            if (load.HasValue && !load.Value.Suits(task)) continue;
            if (task == FlightTask.Transport) transport = choices.Count;
            choices.Add((Coloured(task), () => Choose(task)));
        }
        AddRequest(choices, () => ShowMenu(cursor, camera, position));
        AddEnd(choices);
        _menu = TaskMenu.Show((RectTransform)transform, cursor, camera, _template, choices, more: i => i == transport
            ? Loads(TaskAim.IsWater(position), delivery => Choose(FlightTask.Transport, delivery)) : null, second: PingChoices(position));

        void Choose(FlightTask task, Delivery delivery = Delivery.None)
        {
            if (_request) TaskRequests.Create(task, position, delivery: delivery);
            else FlightBoard.SetOwnTask(task, position, delivery: delivery);
            Finish();
        }
    }

    // What a transport could bring there, beside TRANSPORT itself. For your own task, only what you have aboard.
    private List<(string, UnityAction)> Loads(bool water, System.Action<Delivery> choose)
    {
        var loads = new List<(string, UnityAction)>();
        GameManager.GetLocalPlayer<Player>(out var me);
        foreach (Delivery delivery in Deliveries.For(water))
        {
            if (!_request && me != null && me.Aircraft != null && !TransportGuess.Suits(me.Aircraft, delivery)) continue;
            loads.Add(($"<color=#{ColorUtility.ToHtmlStringRGB(TaskColours.Of(FlightTask.Transport))}>{Deliveries.Name(delivery)}</color>", () => choose(delivery)));
        }
        return loads;
    }

    // The icon that was clicked: the closest one for its size, among units a task can be about. For yourself that
    // includes teammates in the air, to join.
    private Unit UnitAt(Vector2 click)
    {
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        Unit best = null;
        float closest = 1f, pixel = Screen.height / 1080f;
        foreach (MapIcon icon in map.mapIcons)
        {
            if (icon is not UnitMapIcon { unit: { } unit } shown || unit == null || shown.iconImage == null || !shown.iconImage.isActiveAndEnabled
                || !(CanFollow(unit, map.HQ) || UnitTarget.SortOf(unit, map.HQ) != UnitSort.None && map.HQ.TryGetKnownPosition(unit, out _))) continue;
            RectTransform rect = shown.iconImage.rectTransform;
            // Buildings are drawn as large as they are.
            float reach = Mathf.Clamp(rect.rect.height * rect.lossyScale.y / 2f, 11f * pixel, 25f * pixel);
            float away = Vector2.Distance(click, rect.position) / reach;
            if (away >= closest) continue;
            closest = away;
            best = unit;
        }
        return best;
    }

    private bool CanFollow(Unit unit, FactionHQ hq) =>
        !_request && unit is Aircraft { disabled: false } aircraft && hq != null && aircraft.NetworkHQ == hq && FlightBoard.CanFollow(Followed(aircraft))
        && !(GameManager.GetLocalPlayer<Player>(out var me) && me.Aircraft == aircraft);

    private static Object Followed(Aircraft aircraft) => aircraft.Player != null ? aircraft.Player : aircraft;

    // Only what makes sense for that unit, and to the place under it for everything else.
    private void ShowUnitMenu(Vector2 cursor, Camera camera, GlobalPosition position, Unit unit)
    {
        FactionHQ hq = SceneSingleton<DynamicMap>.i.HQ;
        string name = unit is Aircraft { Player: { } player } && player != null && unit.NetworkHQ == hq
            ? player.GetDisplayName(PlayerNameContext.Other) : UnitTarget.Name(unit);
        name = name.Replace("<", "").Replace(">", "");
        int transport = -1;
        if (name.Length > 18) name = name.Substring(0, 17).TrimEnd() + "..";
        var choices = new List<(string, UnityAction)>();
        if (_request && _atCursor) choices.Add(RequestHeading);
        choices.Add(("<alpha=#99>" + name, () => { }));
        if (CanFollow(unit, hq))
        {
            Object leader = Followed((Aircraft)unit);
            choices.Add(("JOIN MISSION", () => Follow(false)));
            choices.Add(("ESCORT", () => Follow(true)));

            void Follow(bool escort)
            {
                FlightBoard.Follow(leader, escort);
                Finish();
            }
        }
        else
        {
            Load? load = _request ? null : FlightBoard.OwnLoad();
            foreach (FlightTask task in UnitRules.Tasks(UnitTarget.SortOf(unit, hq)))
            {
                if (load.HasValue && !load.Value.Suits(task)) continue;
                if (task == FlightTask.Transport) transport = choices.Count;
                choices.Add((Coloured(task), () => Choose(task)));
            }
            if (choices.Count == 1) choices.Add(("<alpha=#66>NOT WITH THIS LOAD", () => { }));
        }
        choices.Add(("THIS PLACE", () => ShowMenu(cursor, camera, position)));
        AddRequest(choices, () =>
        {
            // There is nothing to ask for about a teammate's aircraft, nor about what has just been destroyed.
            if (UnitTarget.SortOf(unit, hq) != UnitSort.None) ShowUnitMenu(cursor, camera, position, unit);
            else ShowMenu(cursor, camera, position);
        });
        AddEnd(choices);
        if (_menu != null) Destroy(_menu);
        _menu = TaskMenu.Show((RectTransform)transform, cursor, camera, _template, choices, 190f, i => i == transport
            ? Loads(true, delivery => Choose(FlightTask.Transport, delivery)) : null, PingChoices(position, unit));

        void Choose(FlightTask task, Delivery delivery = Delivery.None)
        {
            // It may have been destroyed while you were choosing.
            Unit still = unit != null && !unit.disabled ? unit : null;
            if (still != null && hq.TryGetKnownPosition(still, out GlobalPosition known)) position = known;
            if (_request) TaskRequests.Create(task, position, still, delivery);
            else FlightBoard.SetOwnTask(task, position, unit: still, delivery: delivery);
            Finish();
        }
    }

    private static string Coloured(FlightTask task) =>
        $"<color=#{ColorUtility.ToHtmlStringRGB(TaskColours.Of(task))}>{FlightRules.Name(task)}</color>";

    // Null where there is nobody to ping for. A ping on a unit goes where that goes.
    private List<(string, UnityAction)> PingChoices(GlobalPosition position, Unit unit = null)
    {
        if (_request || !Pings.Possible) return null;
        var pings = new List<(string, UnityAction)>();
        foreach (PingType type in PingRules.Types)
            pings.Add(($"<color=#{ColorUtility.ToHtmlStringRGB(Markers.Colour(type))}>{PingRules.Name(type)}</color>", () =>
            {
                Unit still = unit != null && !unit.disabled ? unit : null;
                if (still != null && SceneSingleton<DynamicMap>.i.HQ.TryGetKnownPosition(still, out GlobalPosition known)) position = known;
                Pings.Make(type, position, still);
                Finish();
            }));
        return pings;
    }

    private static (string, UnityAction) RequestHeading => ("<alpha=#99>REQUEST", () => { });

    // Opened at the cursor, the menu can ask the team instead, for the same spot or unit.
    private void AddRequest(List<(string, UnityAction)> choices, UnityAction show)
    {
        if (!_atCursor || _request) return;
        if (TaskRequests.Full) choices.Add(($"<alpha=#66>{RequestRules.Most} REQUESTS", () => { }));
        else choices.Add(("REQUEST TASK", () =>
        {
            _request = true;
            show();
        }));
    }

    // Opened at the cursor the menu has not been asked for a task, so it says what there is to cancel.
    private void AddEnd(List<(string, UnityAction)> choices)
    {
        if (!_atCursor || _request)
        {
            choices.Add(("CANCEL", Finish));
            return;
        }
        if (Pings.HasOwn) choices.Add(("CANCEL PING", () => Then(Pings.Cancel)));
        if (FlightBoard.HasOwnTask) choices.Add(("CANCEL TASK", () => Then(FlightBoard.ClearOwnTask)));
        if (TaskRequests.Calling) choices.Add(("CANCEL HELP", () => Then(TaskRequests.ToggleHelp)));
        choices.Add(("CLOSE", Finish));

        static void Then(UnityAction cancel)
        {
            cancel();
            Finish();
        }
    }

    private static void Finish()
    {
        Close();
        if (TaskScreen.Instance != null) TaskScreen.Instance.Refresh();
    }
}
