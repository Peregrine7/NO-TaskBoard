using TMPro;
using UnityEngine;

namespace TaskBoard;

// Taken unchanged from UI Plus (HangarUi in HangarSearchField.cs) by deworadityapanji-ai, MIT licence:
// https://github.com/deworadityapanji-ai/UIPlus. See THIRD-PARTY-NOTICES.md.
internal static class Ui
{
    internal static RectTransform Rect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    internal static void Stretch(RectTransform rect, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    internal static TMP_Text Label(string text, Transform parent, TMP_Text font, float size, Color colour)
    {
        var label = Rect("Label", parent).gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font.font;
        label.fontSharedMaterial = font.fontSharedMaterial;
        label.fontSize = size;
        label.text = text;
        label.color = colour;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.raycastTarget = false;
        return label;
    }
}
