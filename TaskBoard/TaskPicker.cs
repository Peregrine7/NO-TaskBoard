using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TaskBoard;

// SET TASK: a clear sheet over the full-screen map that takes the next click, then a menu of tasks at
// that spot, or for the unit there. Dragging still pans the map, because the game reads that from the mouse directly.
internal sealed class TaskPicker : MonoBehaviour, IPointerClickHandler
{
    private static TaskPicker _open;
    private Button _template;
    private bool _request;
    private GameObject _menu;

    internal static bool IsOpen => _open != null;
    // For a request to the team, rather than a task of your own.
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

    internal static void Close()
    {
        if (_open != null) Destroy(_open.gameObject);
        _open = null;
    }

    public void OnPointerClick(PointerEventData click)
    {
        // The end of a pan, by the map's own 10 pixel rule, is not a click.
        if ((click.position - click.pressPosition).sqrMagnitude >= 100f) return;
        if (click.button != PointerEventData.InputButton.Left)
        {
            Finish();
            return;
        }
        GlobalPosition position = SceneSingleton<DynamicMap>.i.GetCursorCoordinates();
        if (UnitAt(click.position) is { } unit) ShowUnitMenu(click, position, unit);
        else ShowMenu(click, position);
    }

    private void ShowMenu(PointerEventData click, GlobalPosition position)
    {
        if (_menu != null) Destroy(_menu);
        var choices = new List<(string, UnityAction)>();
        // Somebody else will fly a request, in whatever suits it.
        Load? load = _request ? null : FlightBoard.OwnLoad();
        int transport = -1;
        foreach (FlightTask task in FlightRules.Settable)
        {
            // Only what your aircraft and its load are fit for.
            if (load.HasValue && !load.Value.Suits(task)) continue;
            if (task == FlightTask.Transport) transport = choices.Count;
            choices.Add((Coloured(task), () => Choose(task)));
        }
        choices.Add(("CANCEL", Finish));
        _menu = TaskMenu.Show((RectTransform)transform, click, _template, choices, more: i => i == transport
            ? Loads(TaskAim.IsWater(position), delivery => Choose(FlightTask.Transport, delivery)) : null);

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
    private void ShowUnitMenu(PointerEventData click, GlobalPosition position, Unit unit)
    {
        FactionHQ hq = SceneSingleton<DynamicMap>.i.HQ;
        string name = unit is Aircraft { Player: { } player } && player != null && unit.NetworkHQ == hq
            ? player.GetDisplayName(PlayerNameContext.Other) : UnitTarget.Name(unit);
        name = name.Replace("<", "").Replace(">", "");
        int transport = -1;
        if (name.Length > 18) name = name.Substring(0, 17).TrimEnd() + "..";
        var choices = new List<(string, UnityAction)> { ("<alpha=#99>" + name, () => { }) };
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
        choices.Add(("THIS PLACE", () => ShowMenu(click, position)));
        choices.Add(("CANCEL", Finish));
        if (_menu != null) Destroy(_menu);
        _menu = TaskMenu.Show((RectTransform)transform, click, _template, choices, 190f, i => i == transport
            ? Loads(true, delivery => Choose(FlightTask.Transport, delivery)) : null);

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

    private static void Finish()
    {
        Close();
        if (TaskScreen.Instance != null) TaskScreen.Instance.Refresh();
    }
}
