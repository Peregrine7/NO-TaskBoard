using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TaskBoard;

// SET TASK: a clear sheet over the full-screen map that takes the next click, then a menu of tasks at that spot, or for the
// unit there. Its own key opens a menu at the cursor straight away, to ping, set a task or request one. Dragging still pans
// the map, because the game reads that from the mouse directly.
internal sealed class TaskPicker : MonoBehaviour, IPointerClickHandler
{
    private static TaskPicker _open;
    private Button _template;
    private bool _request, _atCursor;
    private GameObject _menu;

    internal static bool IsOpen => _open != null;
    // For a request to the team, rather than a task of your own.
    internal static bool ForTask => _open != null && !_open._request && !_open._atCursor;
    internal static bool ForRequest => _open != null && _open._request;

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

    private void ShowMenuAt(Vector2 cursor, Camera camera) =>
        ShowMenu(cursor, camera, SceneSingleton<DynamicMap>.i.GetCursorCoordinates(), UnitAt(cursor));

    private void ShowMenu(Vector2 cursor, Camera camera, GlobalPosition position, Unit unit)
    {
        if (_menu != null) Destroy(_menu);
        var choices = new List<Choice>();
        if (unit != null) choices.Add(new Choice("<alpha=#99>" + NameOf(unit)));
        if (_atCursor)
        {
            foreach (var (text, choose) in FlightLines.JoinAt(cursor, camera))
                choices.Add(new Choice(text, () =>
                {
                    choose();
                    Finish();
                }));
            if (Pings.Possible) choices.Add(PingChoice(position, unit));
            if (FlightBoard.CanSetOwn) choices.Add(new Choice("SET MY TASK", more: Tasks(false, position, unit)));
            choices.Add(TaskRequests.Full ? new Choice($"<alpha=#66>{RequestRules.Most} REQUESTS")
                : new Choice("REQUEST TASK", more: Tasks(true, position, unit)));
        }
        else
        {
            choices.AddRange(Tasks(_request, position, unit));
            if (!_request && Pings.Possible) choices.Add(PingChoice(position, unit));
        }
        if (unit != null) choices.Add(new Choice("THIS PLACE", () => ShowMenu(cursor, camera, position, null)));
        if (_atCursor) AddOver(choices);
        else choices.Add(new Choice("CANCEL", Finish));
        _menu = TaskMenu.Show((RectTransform)transform, cursor, camera, _template, choices, unit != null ? 190f : _atCursor ? 160f : 130f);
    }

    private static string NameOf(Unit unit)
    {
        string name = unit is Aircraft { Player: { } player } && player != null && unit.NetworkHQ == SceneSingleton<DynamicMap>.i.HQ
            ? player.GetDisplayName(PlayerNameContext.Other) : UnitTarget.Name(unit);
        name = name.Replace("<", "").Replace(">", "");
        return name.Length > 18 ? name.Substring(0, 17).TrimEnd() + ".." : name;
    }

    // What to do at a place, or only what makes sense for the unit there. Yours is limited to what your aircraft and its load
    // are fit for; somebody else will fly a request, in whatever suits it.
    private List<Choice> Tasks(bool request, GlobalPosition position, Unit unit)
    {
        FactionHQ hq = SceneSingleton<DynamicMap>.i.HQ;
        var choices = new List<Choice>();
        if (!request && unit != null && CanFollow(unit, hq))
        {
            Object leader = Followed((Aircraft)unit);
            choices.Add(new Choice("JOIN MISSION", () => Follow(false)));
            choices.Add(new Choice("ESCORT", () => Follow(true)));
            return choices;

            void Follow(bool escort)
            {
                FlightBoard.Follow(leader, escort);
                Finish();
            }
        }
        // There is nothing to ask for about a teammate's aircraft, only at that place.
        UnitSort sort = unit != null ? UnitTarget.SortOf(unit, hq) : UnitSort.None;
        bool place = sort == UnitSort.None;
        Load? load = request ? null : FlightBoard.OwnLoad();
        foreach (FlightTask task in place ? FlightRules.Settable : UnitRules.Tasks(sort))
        {
            // At a place this is beside STRIKE. On a ship every strike is one, so there it goes by that name.
            if (!Can(task) || place && task == FlightTask.AntiShip) continue;
            choices.Add(new Choice(Coloured(task == FlightTask.AntiShip ? FlightTask.Strike : task), () => Choose(task), task switch
            {
                // A unit to bring something to is a ship.
                FlightTask.Transport => Loads(request, !place || TaskAim.IsWater(position), delivery => Choose(FlightTask.Transport, delivery)),
                FlightTask.Strike when place && Can(FlightTask.AntiShip) => new List<Choice> { new(Coloured(FlightTask.AntiShip), () => Choose(FlightTask.AntiShip)) },
                _ => null
            }));
        }
        if (choices.Count == 0) choices.Add(new Choice("<alpha=#66>NOT WITH THIS LOAD"));
        return choices;

        bool Can(FlightTask task) => !load.HasValue || load.Value.Suits(task);

        void Choose(FlightTask task, Delivery delivery = Delivery.None)
        {
            // It may have been destroyed while you were choosing.
            Unit still = !place && unit != null && !unit.disabled ? unit : null;
            if (still != null && hq.TryGetKnownPosition(still, out GlobalPosition known)) position = known;
            if (request) TaskRequests.Create(task, position, still, delivery);
            else FlightBoard.SetOwnTask(task, position, unit: still, delivery: delivery);
            Finish();
        }
    }

    // What a transport could bring there, beside TRANSPORT itself. For your own task, only what you have aboard.
    private static List<Choice> Loads(bool request, bool water, System.Action<Delivery> choose)
    {
        var loads = new List<Choice>();
        GameManager.GetLocalPlayer<Player>(out var me);
        foreach (Delivery delivery in Deliveries.For(water))
        {
            if (!request && me != null && me.Aircraft != null && !TransportGuess.Suits(me.Aircraft, delivery)) continue;
            loads.Add(new Choice($"<color=#{ColorUtility.ToHtmlStringRGB(TaskColours.Of(FlightTask.Transport))}>{Deliveries.Name(delivery)}</color>", () => choose(delivery)));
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

    private static string Coloured(FlightTask task) =>
        $"<color=#{ColorUtility.ToHtmlStringRGB(TaskColours.Of(task))}>{FlightRules.Name(task)}</color>";

    // A plain ping, with the other kinds beside it. On a unit it goes where that goes.
    private static Choice PingChoice(GlobalPosition position, Unit unit)
    {
        var others = new List<Choice>();
        foreach (PingType type in PingRules.Types)
            if (type != PingType.Ping) others.Add(new Choice(Name(type), () => Make(type)));
        return new Choice(Name(PingType.Ping), () => Make(PingType.Ping), others);

        static string Name(PingType type) => $"<color=#{ColorUtility.ToHtmlStringRGB(Markers.Colour(type))}>{PingRules.Name(type)}</color>";

        void Make(PingType type)
        {
            Unit still = unit != null && !unit.disabled ? unit : null;
            if (still != null && SceneSingleton<DynamicMap>.i.HQ.TryGetKnownPosition(still, out GlobalPosition known)) position = known;
            Pings.Make(type, position, still);
            Finish();
        }
    }

    // Opened at the cursor the menu has not been asked for a task, so it says what there is to cancel.
    private static void AddOver(List<Choice> choices)
    {
        if (Pings.HasOwn) choices.Add(new Choice("CANCEL PING", () => Then(Pings.Cancel)));
        if (FlightBoard.HasOwnTask) choices.Add(new Choice("CANCEL TASK", () => Then(FlightBoard.ClearOwnTask)));
        if (TaskRequests.Calling) choices.Add(new Choice("CANCEL HELP", () => Then(TaskRequests.ToggleHelp)));
        choices.Add(new Choice("CLOSE", Finish));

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
