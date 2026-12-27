using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TaskBoard;

// SET TASK: a clear sheet over the full-screen map that takes the next click, then a menu of tasks and pings
// at that spot. The MapMenu key opens the menu at the cursor straight away. Dragging still pans the map, because the game reads that from the mouse directly.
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
        if (Plugin.MapMenu.Value.MainKey == KeyCode.Mouse2 && !FlightBoard.CanSetOwn) return;
        if (IsOpen || !FlightBoard.CanSetOwn && !Pings.Possible) return;
        Open(TaskScreen.Instance.Template);
        _open._atCursor = true;
        _open.ShowMenu(Input.mousePosition, null, map.GetCursorCoordinates());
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
        ShowMenu(click.position, click.pressEventCamera, SceneSingleton<DynamicMap>.i.GetCursorCoordinates());
    }

    private void ShowMenu(Vector2 cursor, Camera camera, GlobalPosition position)
    {
        if (_menu != null) Destroy(_menu);
        var choices = new List<(string, UnityAction)>();
        // Somebody else will fly a request, in whatever suits it.
        Load? load = _request ? null : FlightBoard.OwnLoad();
        if (_request || FlightBoard.CanSetOwn) foreach (FlightTask task in FlightRules.Settable)
        {
            // Only what your aircraft and its load are fit for.
            if (load.HasValue && !load.Value.Suits(task)) continue;
            choices.Add(($"<color=#{ColorUtility.ToHtmlStringRGB(TaskColours.Of(task))}>{FlightRules.Name(task)}</color>", () => Choose(task)));
        }
        if (_atCursor) AddOver(choices);
        else choices.Add(("CANCEL", Finish));
        if (_request || !Pings.Possible)
        {
            _menu = TaskMenu.Show((RectTransform)transform, cursor, camera, _template, choices);
            return;
        }
        var pings = new List<(string, UnityAction)>();
        foreach (PingType type in PingRules.Types)
            pings.Add(($"<color=#{ColorUtility.ToHtmlStringRGB(Markers.Colour(type))}>{PingRules.Name(type)}</color>", () =>
            {
                Pings.Make(type, position);
                Finish();
            }));
        _menu = TaskMenu.Show((RectTransform)transform, cursor, camera, _template, choices, pings);

        void Choose(FlightTask task)
        {
            if (_request) TaskRequests.Create(task, position);
            else FlightBoard.SetOwnTask(task, position);
            Finish();
        }
    }

    // Opened at the cursor the menu has not been asked for a task, so it says what there is to cancel.
    private static void AddOver(List<(string, UnityAction)> choices)
    {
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
