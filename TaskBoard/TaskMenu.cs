using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TaskBoard;

// A small list of choices at the cursor, made of the game's own buttons. `more` gives a choice a triangle at its end,
// which opens further choices beside it.
internal static class TaskMenu
{
    private const float Width = 130f, RowHeight = 28f, MoreWidth = 26f;

    internal static GameObject Show(RectTransform sheet, PointerEventData click, Button template,
        List<(string text, UnityAction choose)> choices, Func<int, List<(string, UnityAction)>> more = null)
    {
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(sheet, click.position, click.pressEventCamera, out Vector2 at)
            ? Show(sheet, at, Width, template, choices, more) : null;
    }

    internal static GameObject Show(RectTransform sheet, Vector2 at, float width, Button template, List<(string text, UnityAction choose)> choices,
        Func<int, List<(string, UnityAction)>> more = null)
    {
        RectTransform menu = NewMenu("Choices", sheet, width, choices.Count);
        // Open towards the middle, so the menu never runs off the edge.
        menu.pivot = new Vector2(at.x > sheet.rect.center.x ? 1f : 0f, at.y > sheet.rect.center.y ? 1f : 0f);
        // Nor off the top or bottom, should it be longer than half the map.
        float height = menu.sizeDelta.y;
        at.y = menu.pivot.y > 0f ? Mathf.Max(at.y, Mathf.Min(sheet.rect.yMax, sheet.rect.yMin + height))
            : Mathf.Min(at.y, Mathf.Max(sheet.rect.yMin, sheet.rect.yMax - height));
        menu.localPosition = at;
        Fill(menu, width, template, choices);
        if (more == null) return menu.gameObject;
        GameObject beside = null;
        int shown = -1;
        for (int i = 0; i < choices.Count; i++)
        {
            List<(string, UnityAction)> further = more(i);
            if (further == null || further.Count == 0) continue;
            int row = i;
            // Over the end of the row, so that the names stay in line. A choice that does nothing itself opens these too.
            bool whole = choices[i].choose == null;
            var open = (RectTransform)TaskScreen.Copy(template, menu, "", () =>
            {
                if (beside != null) Object.Destroy(beside);
                beside = null;
                shown = shown == row ? -1 : row;
                if (shown == row) beside = Beside(sheet, menu, row, template, further);
            }, out _).transform;
            if (whole) open.GetComponent<Button>().image.color = Color.clear;
            open.anchorMin = open.anchorMax = open.pivot = Vector2.one;
            open.sizeDelta = new Vector2(whole ? width : MoreWidth, RowHeight - 2f);
            open.anchoredPosition = new Vector2(-4f, -4f - i * RowHeight);
            RectTransform mark = Ui.Rect("Triangle", open);
            mark.anchorMin = mark.anchorMax = new Vector2(1f, 0.5f);
            mark.sizeDelta = new Vector2(12f, 12f);
            mark.anchoredPosition = new Vector2(-MoreWidth / 2f, 0f);
            var image = mark.gameObject.AddComponent<Image>();
            image.sprite = FlightLines.Triangle;
            image.raycastTarget = false;
        }
        return menu.gameObject;
    }

    // On the side with room for it, level with its row, and part of the menu so that it goes with it.
    private static GameObject Beside(RectTransform sheet, RectTransform menu, int row, Button template, List<(string text, UnityAction choose)> choices)
    {
        const float width = 110f;
        RectTransform beside = NewMenu("More Choices", menu, width, choices.Count);
        Rect all = menu.rect;
        float left = menu.localPosition.x + all.xMin - sheet.rect.xMin, right = sheet.rect.xMax - menu.localPosition.x - all.xMax;
        bool toRight = right >= beside.sizeDelta.x || right >= left;
        beside.pivot = new Vector2(toRight ? 0f : 1f, 1f);
        float top = all.yMax - row * RowHeight, lowest = sheet.rect.yMin - menu.localPosition.y + beside.sizeDelta.y;
        beside.localPosition = new Vector3(toRight ? all.xMax : all.xMin, Mathf.Max(top, lowest), 0f);
        Fill(beside, width, template, choices);
        return beside.gameObject;
    }

    private static RectTransform NewMenu(string name, Transform parent, float width, int rows)
    {
        RectTransform menu = Ui.Rect(name, parent);
        menu.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.05f, 0.04f, 0.95f);
        menu.sizeDelta = new Vector2(width + 8f, rows * RowHeight + 8f);
        return menu;
    }

    private static void Fill(RectTransform menu, float width, Button template, List<(string text, UnityAction choose)> choices)
    {
        for (int i = 0; i < choices.Count; i++)
        {
            var rect = (RectTransform)TaskScreen.Copy(template, menu, choices[i].text, choices[i].choose ?? Nothing, out _).transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(width, RowHeight - 2f);
            rect.anchoredPosition = new Vector2(0f, -4f - i * RowHeight);
        }
    }

    private static void Nothing() { }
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
        if (TaskRequests.IsOn(request)) choices.Add(("LEAVE", () => Choose(FlightBoard.ClearOwnTask)));
        else if (!FlightBoard.CanSetOwn) choices.Add(NoAircraft);
        else if (request.Kind == RequestKind.Task) choices.Add((Join(request.Task), () => Choose(() => TaskRequests.Join(request))));
        else if (request.From != null && FlightBoard.CanFollow(request.From))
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
        int wantedRow = Plugin.NestedMenus.Value ? choices.Count : -1;
        var wanted = new List<(string, UnityAction)>();
        for (int i = 0; i <= TaskOptions.MostWanted; i++)
        {
            int players = i;
            wanted.Add((i == 0 ? "ANY" : i.ToString(), () =>
            {
                TaskRequests.Wanted = players;
                OpenRequests(panel, button, template, pickOnMap);
            }));
        }
        if (wantedRow >= 0) choices.Add((TaskRequests.Wanted == 0 ? "PLAYERS: ANY" : $"PLAYERS: {TaskRequests.Wanted}", null));
        choices.Add(("CANCEL", Close));
        RectTransform sheet = NewSheet(panel);
        Vector2 corner = sheet.InverseTransformPoint(button.TransformPoint(new Vector3(button.rect.xMax, button.rect.yMin)));
        TaskMenu.Show(sheet, corner, button.rect.width - 8f, template, choices, i => i == wantedRow ? wanted : null);
    }

    private static void Show(GameObject panel, PointerEventData click, Button template, List<(string, UnityAction)> choices)
    {
        RectTransform sheet = NewSheet(panel);
        choices.Add(("CANCEL", Close));
        if (TaskMenu.Show(sheet, click, template, choices) == null) Close();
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
