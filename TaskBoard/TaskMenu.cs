using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TaskBoard;

// A small list of choices at the cursor, made of the game's own buttons.
internal static class TaskMenu
{
    private const float Width = 130f, RowHeight = 28f;

    internal static GameObject Show(RectTransform sheet, PointerEventData click, Button template,
        List<(string text, UnityAction choose)> choices)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(sheet, click.position, click.pressEventCamera, out Vector2 at))
            return null;
        RectTransform menu = Ui.Rect("Choices", sheet);
        menu.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.05f, 0.04f, 0.95f);
        // Open towards the middle, so the menu never runs off the edge.
        menu.pivot = new Vector2(at.x > sheet.rect.center.x ? 1f : 0f, at.y > sheet.rect.center.y ? 1f : 0f);
        menu.sizeDelta = new Vector2(Width + 8f, choices.Count * RowHeight + 8f);
        // Nor off the top or bottom, should it be longer than half the map.
        float height = menu.sizeDelta.y;
        at.y = menu.pivot.y > 0f ? Mathf.Max(at.y, Mathf.Min(sheet.rect.yMax, sheet.rect.yMin + height))
            : Mathf.Min(at.y, Mathf.Max(sheet.rect.yMin, sheet.rect.yMax - height));
        menu.localPosition = at;
        for (int i = 0; i < choices.Count; i++)
        {
            var rect = (RectTransform)TaskScreen.Copy(template, menu, choices[i].text, choices[i].choose, out _).transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(Width, RowHeight - 2f);
            rect.anchoredPosition = new Vector2(0f, -4f - i * RowHeight);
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

// JOIN MISSION or ESCORT for one aircraft, over the list. A click anywhere else closes it.
internal sealed class FollowMenu : MonoBehaviour, IPointerClickHandler
{
    private static FollowMenu _open;

    internal static void Open(GameObject panel, PointerEventData click, Button template, FlightEntry entry)
    {
        Close();
        if (entry == null || entry.Mine || entry.Followed == null || !FlightBoard.CanFollow(entry.Followed)) return;
        Object leader = entry.Followed;
        RectTransform sheet = Ui.Rect("Task Board Follow Menu", panel.transform);
        Ui.Stretch(sheet);
        sheet.gameObject.AddComponent<Image>().color = Color.clear;
        _open = sheet.gameObject.AddComponent<FollowMenu>();
        var choices = new List<(string, UnityAction)>
        {
            ("JOIN MISSION", () => Choose(() => FlightBoard.Follow(leader, false))),
            ("ESCORT", () => Choose(() => FlightBoard.Follow(leader, true)))
        };
        if (FlightBoard.IsFollowing(leader)) choices.Add(("LEAVE", () => Choose(FlightBoard.ClearOwnTask)));
        choices.Add(("CANCEL", Close));
        if (TaskMenu.Show(sheet, click, template, choices) == null) Close();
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
