using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TaskBoard;

// A panel for the task colours on the game's own Accessibility settings page, made of that page's parts.
// The colours apply at once and are kept with Task Board's settings, apart from the game's themes.
internal sealed class AccessibilityPage : MonoBehaviour
{
    private readonly List<ColorPicker> _pickers = new();
    private AccessibilityMenu _menu;

    // Before the page fills its panels, so that the copies are still empty.
    internal static void Add(AccessibilityMenu menu, ColorPicker picker, Transform panel, Button button)
    {
        Transform copy = Instantiate(panel, panel.parent);
        copy.name = "Task Board Panel";
        copy.SetSiblingIndex(panel.GetSiblingIndex() + 1);
        copy.gameObject.SetActive(true);
        copy.GetComponentInChildren<TMP_Text>(true).text = "Task Board";
        var page = copy.gameObject.AddComponent<AccessibilityPage>();
        page._menu = menu;
        foreach (TaskColours.Choice choice in TaskColours.Choices)
        {
            ColorPicker added = Instantiate(picker, copy);
            added.OnColorChanged += colour => TaskColours.Set(choice.Entry, colour);
            added.OnColorNameHoverIn += page.ShowTooltip;
            added.OnColorNameHoverOut += page.HideTooltip;
            page._pickers.Add(added);
        }
        page.Refresh();
        Transform box = Instantiate(button.transform.parent, copy);
        box.GetComponentInChildren<TMP_Text>(true).text = "Reset Task Colors";
        box.GetComponentInChildren<Button>(true).onClick.AddListener(page.ResetAll);
    }

    private void Refresh()
    {
        for (int i = 0; i < _pickers.Count; i++)
        {
            TaskColours.Choice choice = TaskColours.Choices[i];
            _pickers[i].SetValues(choice.Label, choice.Entry.Value, choice.Description);
        }
    }

    private void ResetAll()
    {
        foreach (TaskColours.Choice choice in TaskColours.Choices)
            TaskColours.Set(choice.Entry, (Color)choice.Entry.DefaultValue);
        Refresh();
    }

    private void ShowTooltip(string text) => Traverse.Create(_menu).Method("OnColorNameHoverIn", text).GetValue();
    private void HideTooltip(string text) => Traverse.Create(_menu).Method("OnColorNameHoveredOut", text).GetValue();

    // Leaving the page, or closing the settings.
    private void OnDestroy() => TaskColours.Save();
}

[HarmonyPatch(typeof(AccessibilityMenu), "Awake")]
internal static class AccessibilityMenuPatch
{
    private static void Prefix(AccessibilityMenu __instance, ColorPicker ___colorPickerPrefab, Transform ___menuThemeTransform,
        Button ___openFolderButton)
    {
        try { AccessibilityPage.Add(__instance, ___colorPickerPrefab, ___menuThemeTransform, ___openFolderButton); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The task colours could not be added to the Accessibility page: {e}"); }
    }
}
