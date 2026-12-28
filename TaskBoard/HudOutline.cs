using UnityEngine;

namespace TaskBoard;

// On the HUD, a second triangle just outside the marker of the aircraft you have joined or are escorting, or a box while
// you have it selected and the marker is one. Others who joined or escort the same leader get only the top of it. After the 3D HUD has placed its own.
[DefaultExecutionOrder(100)]
internal sealed class HudOutline : HudRing
{
    // The first is for the leader, and the rest for as many others.
    private const int Most = 9;
    private static HudOutline _instance;
    private int _index;

    // The HUD is rebuilt with each mission, and this with it.
    internal static void Ensure()
    {
        if (_instance != null || SceneSingleton<CombatHUD>.i is not { } hud || hud == null || hud.iconLayer == null) return;
        for (int i = 0; i < Most; i++)
        {
            var outline = Ui.Rect("Task Board Outline", hud.iconLayer).gameObject.AddComponent<HudOutline>();
            outline.raycastTarget = false;
            outline._index = i;
            if (i == 0) _instance = outline;
        }
    }

    protected override bool Draw()
    {
        bool leads = _index == 0;
        Aircraft with = leads ? FlightBoard.Entries.Find(e => e.Mine)?.Leader?.Aircraft
            : _index <= FlightBoard.Companions.Count ? FlightBoard.Companions[_index - 1] : null;
        if (with == null || with.disabled || !TryGetMarker(with, out Vector2 middle, out float size, out bool selected) || size <= 0f) return false;
        Color colour = TaskColours.Of(FlightTask.Escort);
        colour.a = 0.85f;
        float gap = OutlineShape.Gap(Screen.height);
        (float inner, float outer) = OutlineShape.Of(size, selected, gap);
        return Place(middle, inner, outer, selected ? 4 : 3, selected ? 0.25f : 0.5f, colour, leads ? float.MinValue : OutlineShape.Cut(outer, selected, gap));
    }
}
