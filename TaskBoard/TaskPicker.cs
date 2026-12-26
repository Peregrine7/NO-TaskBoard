using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TaskBoard;

// SET TASK: a clear sheet over the full-screen map that takes the next click, then a menu of tasks at
// that spot. Dragging still pans the map, because the game reads that from the mouse directly.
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
        ShowMenu(click, SceneSingleton<DynamicMap>.i.GetCursorCoordinates());
    }

    private void ShowMenu(PointerEventData click, GlobalPosition position)
    {
        if (_menu != null) Destroy(_menu);
        var choices = new List<(string, UnityAction)>();
        var tasks = new List<FlightTask>();
        // Somebody else will fly a request, in whatever suits it.
        Load? load = _request ? null : FlightBoard.OwnLoad();
        foreach (FlightTask task in FlightRules.Settable)
        {
            // Only what your aircraft and its load are fit for.
            if (load.HasValue && !load.Value.Suits(task)) continue;
            choices.Add(($"<color=#{ColorUtility.ToHtmlStringRGB(TaskColours.Of(task))}>{FlightRules.Name(task)}</color>", () => Choose(task, TaskOption.None)));
            tasks.Add(task);
        }
        choices.Add(("CANCEL", Finish));
        _menu = TaskMenu.Show((RectTransform)transform, click, _template, choices, i => Plugin.NestedMenus.Value && i < tasks.Count ? Options(tasks[i]) : null);

        List<(string, UnityAction)> Options(FlightTask task)
        {
            var options = new List<(string, UnityAction)>();
            foreach (TaskOption option in TaskOptions.For(task))
                options.Add((TaskOptions.Name(option).ToUpperInvariant(), () => Choose(task, option)));
            return options;
        }

        void Choose(FlightTask task, TaskOption option)
        {
            if (_request) TaskRequests.Create(task, position, option);
            else FlightBoard.SetOwnTask(task, position, option: option);
            Finish();
        }
    }

    private static void Finish()
    {
        Close();
        if (TaskScreen.Instance != null) TaskScreen.Instance.Refresh();
    }
}
