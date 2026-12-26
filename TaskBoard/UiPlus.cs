using System;
using System.Reflection;
using UnityEngine;

namespace TaskBoard;

// The heading tape of UI Plus's Tactical HUD, which can stand in for the game's compass in its other styles too.
// There is nothing here to build against: without UI Plus, or should it change, the game's own compass is used.
internal static class UiPlus
{
    // Its marks are 5 units a degree.
    private const float UnitsPerDegree = 5f;
    private static bool _looked;
    private static FieldInfo _compass;

    // The part with the marks on it, while it is on the screen, and how many degrees it shows.
    internal static RectTransform HeadingTape(out float span)
    {
        span = 0f;
        if (!_looked)
        {
            _looked = true;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                if (assembly.GetName().Name == "UIPlus")
                    _compass = assembly.GetType("UIPlus.Helpers.ArcadeHud")?.GetField("_tacticalCompass", BindingFlags.Static | BindingFlags.NonPublic);
        }
        if (_compass?.GetValue(null) is not RectTransform compass || compass == null || !compass.gameObject.activeInHierarchy
            || compass.Find("Ticks") is not RectTransform tape) return null;
        span = tape.rect.width / UnitsPerDegree;
        return tape;
    }
}
