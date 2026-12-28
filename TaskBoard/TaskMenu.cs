using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TaskBoard;

// One line of a menu. With `More` it has a triangle at its end, which opens those beside it, and so does the line itself
// if there is nothing else for it to do.
internal sealed class Choice
{
    internal readonly string Text;
    internal readonly UnityAction Choose;
    internal readonly List<Choice> More;

    internal Choice(string text, UnityAction choose = null, List<Choice> more = null)
    {
        Text = text;
        Choose = choose;
        More = more;
    }
}

// A small list of choices at the cursor, made of the game's own buttons.
internal static class TaskMenu
{
    private const float Width = 130f, RowHeight = 28f, MoreWidth = 26f;

    internal static GameObject Show(RectTransform sheet, Vector2 cursor, Camera camera, Button template, List<Choice> choices, float width = Width)
    {
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(sheet, cursor, camera, out Vector2 at)
            ? Show(sheet, at, width, template, choices) : null;
    }

    internal static GameObject Show(RectTransform sheet, Vector2 at, float width, Button template, List<Choice> choices)
    {
        RectTransform menu = NewMenu("Choices", sheet, width, choices.Count);
        // Open towards the middle, so the menu never runs off the edge.
        menu.pivot = new Vector2(at.x > sheet.rect.center.x ? 1f : 0f, at.y > sheet.rect.center.y ? 1f : 0f);
        // Nor off the top or bottom, should it be longer than half the map.
        float height = menu.sizeDelta.y;
        at.y = menu.pivot.y > 0f ? Mathf.Max(at.y, Mathf.Min(sheet.rect.yMax, sheet.rect.yMin + height))
            : Mathf.Min(at.y, Mathf.Max(sheet.rect.yMin, sheet.rect.yMax - height));
        menu.localPosition = at;
        Fill(sheet, menu, width, template, choices);
        return menu.gameObject;
    }

    private static RectTransform NewMenu(string name, Transform parent, float width, int rows)
    {
        RectTransform menu = Ui.Rect(name, parent);
        menu.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.05f, 0.04f, 0.95f);
        menu.sizeDelta = new Vector2(width + 8f, rows * RowHeight + 8f);
        return menu;
    }

    private static void Fill(RectTransform sheet, RectTransform menu, float width, Button template, List<Choice> choices)
    {
        GameObject beside = null;
        int shown = -1;
        for (int i = 0; i < choices.Count; i++)
        {
            int row = i;
            List<Choice> more = choices[i].More;
            bool opens = more != null && more.Count > 0;
            var rect = (RectTransform)TaskScreen.Copy(template, menu, choices[i].Text, choices[i].Choose ?? (opens ? Toggle : () => { }), out _).transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(width, RowHeight - 2f);
            rect.anchoredPosition = new Vector2(0f, -4f - i * RowHeight);
            if (!opens) continue;
            // Over the end of the row, so that the names stay in line.
            var open = (RectTransform)TaskScreen.Copy(template, menu, "", Toggle, out _).transform;
            open.anchorMin = open.anchorMax = open.pivot = Vector2.one;
            open.sizeDelta = new Vector2(MoreWidth, RowHeight - 2f);
            open.anchoredPosition = new Vector2(-4f, -4f - i * RowHeight);
            RectTransform mark = Ui.Rect("Triangle", open);
            mark.sizeDelta = new Vector2(12f, 12f);
            var image = mark.gameObject.AddComponent<Image>();
            image.sprite = FlightLines.Triangle;
            image.raycastTarget = false;

            void Toggle()
            {
                if (beside != null) Object.Destroy(beside);
                beside = null;
                shown = shown == row ? -1 : row;
                if (shown == row) beside = Beside(sheet, menu, row, template, more);
            }
        }
    }

    // On the side with room for it, level with its row, and part of the menu so that it goes with it.
    private static GameObject Beside(RectTransform sheet, RectTransform menu, int row, Button template, List<Choice> choices)
    {
        RectTransform beside = NewMenu("More Choices", menu, Width, choices.Count);
        Rect all = menu.rect;
        // The menu may itself be beside another one.
        Vector2 at = sheet.InverseTransformPoint(menu.position);
        float left = at.x + all.xMin - sheet.rect.xMin, right = sheet.rect.xMax - at.x - all.xMax;
        bool toRight = right >= beside.sizeDelta.x || right >= left;
        beside.pivot = new Vector2(toRight ? 0f : 1f, 1f);
        float top = all.yMax - row * RowHeight, lowest = sheet.rect.yMin - at.y + beside.sizeDelta.y;
        beside.localPosition = new Vector3(toRight ? all.xMax : all.xMin, Mathf.Max(top, lowest), 0f);
        Fill(sheet, beside, Width, template, choices);
        return beside.gameObject;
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
        if (entry != null && Leadership.CanGive(entry))
        {
            NuclearOption.Networking.Player next = entry.Player;
            Show(panel, click, template, new List<(string, UnityAction)> { ("MAKE LEADER", () => Choose(() => Leadership.Give(next))) });
            return;
        }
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
        List<(string, UnityAction)> choices = For(request);
        if (choices.Count > 0) Show(panel, click, template, choices, request.Parts != null ? 190f : 130f);
    }

    // On it, or the escort of whoever delivers it.
    private static bool IsWith(TaskRequest request) => TaskRequests.IsOn(request) || request.Task == FlightTask.Transport && request.Owner != 0
        && !FlightBoard.CanCarry && TaskRequests.FirstOn((request.Owner, request.Number)) is { } first && FlightBoard.IsEscorting(Leadership.Root(first));

    // Any part by itself, or in turn all those that your aircraft can do.
    private static List<(string, UnityAction)> ForParts(List<TaskRequest> parts)
    {
        var choices = new List<(string, UnityAction)>();
        if (parts.Exists(IsWith)) choices.Add(("LEAVE", () => Choose(FlightBoard.ClearOwnTask)));
        else if (!FlightBoard.CanSetOwn) choices.Add(NoAircraft);
        else
        {
            List<TaskRequest> able = parts.FindAll(TaskRequests.Suits);
            if (able.Count > 1) choices.Add((parts.Count == 2 ? "JOIN BOTH" : "JOIN ALL", () => Choose(() => TaskRequests.Join(able))));
            foreach (TaskRequest part in parts)
                choices.Add(((able.Contains(part) ? "JOIN " : "<alpha=#66>JOIN ") + part.Name, () => Choose(() => TaskRequests.Join(part))));
        }
        foreach (TaskRequest part in parts)
            if (part.Mine) choices.Add(("REMOVE " + part.Name, () => Choose(() => TaskRequests.Remove(part))));
        return choices;
    }

    // Also for its icon on the map.
    internal static List<(string text, UnityAction choose)> For(TaskRequest request)
    {
        if (request.Parts != null && request.Kind == RequestKind.Task) return ForParts(request.Parts);
        var choices = new List<(string, UnityAction)>();
        foreach (TaskRequest part in request.Parts ?? new List<TaskRequest> { request }) AddFor(part, choices);
        return choices;
    }

    private static void AddFor(TaskRequest request, List<(string text, UnityAction choose)> choices)
    {
        if (TaskRequests.CanAnswer(request)) choices.Add(("ASSIST", () => Choose(() => TaskRequests.Join(request))));
        if (IsWith(request)) choices.Add(("LEAVE", () => Choose(FlightBoard.ClearOwnTask)));
        else if (!FlightBoard.CanSetOwn)
        {
            if (!choices.Exists(c => c.text == NoAircraft.Item1)) choices.Add(NoAircraft);
        }
        else if (request.Kind == RequestKind.Task) choices.Add((Join(request.Task), () => Choose(() => TaskRequests.Join(request))));
        else if (TaskRequests.CanJoin(request))
            choices.Add((request.Help ? "ASSIST" : request.Kind == RequestKind.Join ? "JOIN MISSION" : "ESCORT", () => Choose(() => TaskRequests.Join(request))));
        if (request.Mine) choices.Add((request.Parts != null ? "REMOVE " + request.Name : "REMOVE", () => Choose(() => TaskRequests.Remove(request))));
    }

    // A teammate's task, as your own.
    internal static List<(string text, UnityAction choose)> For(FlightTask task, GlobalPosition position, Unit unit = null, Delivery delivery = Delivery.None) => new()
    {
        FlightBoard.CanSetOwn ? (Join(task), () => Choose(() => FlightBoard.SetOwnTask(task, position,
            unit: unit != null && !unit.disabled ? unit : null, delivery: task == FlightTask.Transport ? delivery : Delivery.None))) : NoAircraft
    };

    internal static void Open(GameObject panel, PointerEventData click, Button template, TaskGroup group)
    {
        Close();
        if (!group.Position.HasValue || System.Array.IndexOf(FlightRules.Settable, group.Task) < 0) return;
        Show(panel, click, template, For(group.Task, group.Position.Value));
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
        TaskMenu.Show(sheet, corner, button.rect.width - 8f, template, choices.ConvertAll(ToChoice));
    }

    private static void Show(GameObject panel, PointerEventData click, Button template, List<(string, UnityAction)> choices, float width = 130f)
    {
        RectTransform sheet = NewSheet(panel);
        choices.Add(("CANCEL", Close));
        if (TaskMenu.Show(sheet, click.position, click.pressEventCamera, template, choices.ConvertAll(ToChoice), width) == null) Close();
    }

    private static Choice ToChoice((string text, UnityAction choose) choice) => new(choice.text, choice.choose);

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
