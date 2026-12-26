using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TaskBoard;

// Small lists of choices, side by side, made of the game's own buttons.
internal static class TaskMenu
{
    private const float Width = 130f, RowHeight = 28f;

    internal static GameObject Show(RectTransform sheet, Vector2 cursor, Camera camera, Button template,
        params List<(string text, UnityAction choose)>[] columns)
    {
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(sheet, cursor, camera, out Vector2 at)
            ? Show(sheet, at, Width, template, columns) : null;
    }

    internal static GameObject Show(RectTransform sheet, Vector2 at, float width, Button template,
        params List<(string text, UnityAction choose)>[] columns)
    {
        RectTransform menu = Ui.Rect("Choices", sheet);
        menu.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.05f, 0.04f, 0.95f);
        int rows = 0;
        foreach (var column in columns) rows = Mathf.Max(rows, column.Count);
        menu.sizeDelta = new Vector2(columns.Length * (width + 8f), rows * RowHeight + 8f);
        // Open towards the middle, so the menu never runs off the edge.
        menu.pivot = new Vector2(at.x > sheet.rect.center.x ? 1f : 0f, at.y > sheet.rect.center.y ? 1f : 0f);
        // Nor off the top or bottom, should it be longer than half the map.
        float height = menu.sizeDelta.y;
        at.y = menu.pivot.y > 0f ? Mathf.Max(at.y, Mathf.Min(sheet.rect.yMax, sheet.rect.yMin + height))
            : Mathf.Min(at.y, Mathf.Max(sheet.rect.yMin, sheet.rect.yMax - height));
        menu.localPosition = at;
        for (int c = 0; c < columns.Length; c++)
            for (int i = 0; i < columns[c].Count; i++)
            {
                var rect = (RectTransform)TaskScreen.Copy(template, menu, columns[c][i].text, columns[c][i].choose, out _).transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
                rect.sizeDelta = new Vector2(width, RowHeight - 2f);
                rect.anchoredPosition = new Vector2(4f + c * (width + 8f), -4f - i * RowHeight);
            }
        return menu.gameObject;
    }
}

// Right click on an aircraft in the list. The row's own button takes left clicks only.
internal sealed class RightClick : MonoBehaviour, IPointerClickHandler
{
    internal UnityAction<PointerEventData> Clicked;

    public void OnPointerClick(PointerEventData click)
    {
        if (click.button == PointerEventData.InputButton.Right) Clicked?.Invoke(click);
    }
}

// What can be done with one row of the list, over it. A click anywhere else closes it.
internal sealed class FollowMenu : MonoBehaviour, IPointerClickHandler
{
    private static FollowMenu _open;

    internal static void Open(GameObject panel, PointerEventData click, Button template, FlightEntry entry)
    {
        Close();
        if (entry == null || entry.Mine || entry.Followed == null || !FlightBoard.CanFollow(entry.Followed)) return;
        if (!FlightBoard.CanSetOwn)
        {
            Show(panel, click, template, new List<(string, UnityAction)> { NoAircraft });
            return;
        }
        Object leader = entry.Followed;
        var choices = new List<(string, UnityAction)>
        {
            ("JOIN MISSION", () => Choose(() => FlightBoard.Follow(leader, false))),
            ("ESCORT", () => Choose(() => FlightBoard.Follow(leader, true)))
        };
        if (FlightBoard.IsFollowing(leader)) choices.Add(("LEAVE", () => Choose(FlightBoard.ClearOwnTask)));
        Show(panel, click, template, choices);
    }

    internal static void Open(GameObject panel, PointerEventData click, Button template, TaskRequest request)
    {
        Close();
        var choices = new List<(string, UnityAction)>();
        if (TaskRequests.CanAnswer(request)) choices.Add(("ANSWER", () => Choose(() => TaskRequests.Join(request))));
        if (TaskRequests.IsOn(request)) choices.Add(("LEAVE", () => Choose(FlightBoard.ClearOwnTask)));
        else if (!FlightBoard.CanSetOwn) choices.Add(NoAircraft);
        else if (request.Kind == RequestKind.Task) choices.Add((Join(request.Task), () => Choose(() => TaskRequests.Join(request))));
        else if (TaskRequests.CanJoin(request))
            choices.Add((request.Kind == RequestKind.Join ? "JOIN MISSION" : "ESCORT", () => Choose(() => TaskRequests.Join(request))));
        if (request.Mine) choices.Add(("REMOVE", () => Choose(() => TaskRequests.Remove(request))));
        if (choices.Count > 0) Show(panel, click, template, choices);
    }

    internal static void Open(GameObject panel, PointerEventData click, Button template, TaskGroup group)
    {
        Close();
        if (!group.Position.HasValue || System.Array.IndexOf(FlightRules.Settable, group.Task) < 0) return;
        GlobalPosition position = group.Position.Value;
        Show(panel, click, template, new List<(string, UnityAction)>
            { FlightBoard.CanSetOwn ? (Join(group.Task), () => Choose(() => FlightBoard.SetOwnTask(group.Task, position))) : NoAircraft });
    }

    // In place of whatever would become your own task.
    private static (string, UnityAction) NoAircraft => ("<alpha=#66>NO AIRCRAFT", Close);

    // Dim when your aircraft and its load are not fit for it, but still there: you may be about to rearm.
    private static string Join(FlightTask task) =>
        FlightBoard.OwnLoad() is { } load && !load.Suits(task) ? "<alpha=#66>JOIN TASK" : "JOIN TASK";

    // What to ask for, dropping down from the CREATE REQUEST button.
    internal static void OpenRequests(GameObject panel, RectTransform button, Button template, UnityAction pickOnMap)
    {
        Close();
        var choices = new List<(string, UnityAction)>();
        if (TaskRequests.CanLead)
        {
            choices.Add(("JOIN ME", () => Choose(() => TaskRequests.CreateWithMe(false))));
            choices.Add(("REQUEST ESCORT", () => Choose(() => TaskRequests.CreateWithMe(true))));
        }
        choices.Add(("CLICK MAP", () => Choose(pickOnMap)));
        choices.Add(("CANCEL", Close));
        RectTransform sheet = NewSheet(panel);
        Vector2 corner = sheet.InverseTransformPoint(button.TransformPoint(new Vector3(button.rect.xMax, button.rect.yMin)));
        TaskMenu.Show(sheet, corner, button.rect.width - 8f, template, choices);
    }

    private static void Show(GameObject panel, PointerEventData click, Button template, List<(string, UnityAction)> choices)
    {
        RectTransform sheet = NewSheet(panel);
        choices.Add(("CANCEL", Close));
        if (TaskMenu.Show(sheet, click.position, click.pressEventCamera, template, choices) == null) Close();
    }

    private static RectTransform NewSheet(GameObject panel)
    {
        RectTransform sheet = Ui.Rect("Task Board Follow Menu", panel.transform);
        Ui.Stretch(sheet);
        sheet.gameObject.AddComponent<Image>().color = Color.clear;
        _open = sheet.gameObject.AddComponent<FollowMenu>();
        return sheet;
    }

    private static void Choose(UnityAction action)
    {
        Close();
        action();
        if (TaskScreen.Instance != null) TaskScreen.Instance.Refresh();
    }

    internal static void Close()
    {
        if (_open != null) Destroy(_open.gameObject);
        _open = null;
    }

    public void OnPointerClick(PointerEventData click) => Close();
}
