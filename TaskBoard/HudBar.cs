using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.UI;

namespace TaskBoard;

// A small bar on the HUD under the marker of the aircraft you have joined or are escorting. Drawn on the flat HUD's
// layer for both HUDs: the game knows where on the screen each marker is either way. After the 3D HUD has placed its own.
[DefaultExecutionOrder(100)]
internal sealed class HudBar : MonoBehaviour
{
    private static HudBar _instance;
    private Image _image;

    // The HUD is rebuilt with each mission, and the bar with it.
    internal static void Ensure()
    {
        if (_instance != null || SceneSingleton<CombatHUD>.i is not { } hud || hud == null || hud.iconLayer == null) return;
        RectTransform bar = Ui.Rect("Task Board Leader Bar", hud.iconLayer);
        bar.pivot = new Vector2(0.5f, 1f);
        _instance = bar.gameObject.AddComponent<HudBar>();
        _instance._image = bar.gameObject.AddComponent<Image>();
        _instance._image.raycastTarget = false;
        _instance._image.enabled = false;
    }

    private void LateUpdate()
    {
        Aircraft leader = FlightBoard.Entries.Find(e => e.Mine)?.Leader?.Aircraft;
        bool shown = leader != null && !leader.disabled && TryGetMarker(leader, out Vector2 middle, out float size) && Place(middle, size);
        if (_image.enabled != shown) _image.enabled = shown;
    }

    // In screen pixels, and only while the marker itself can be seen: other mods may hide it.
    private static bool TryGetMarker(Aircraft aircraft, out Vector2 middle, out float size)
    {
        middle = default;
        size = 0f;
        CombatHUD hud = SceneSingleton<CombatHUD>.i;
        if (hud == null || hud.aircraft == null) return false;
        if (hud.drawUnitMarkers)
        {
            if (!hud.TryGetMarker(aircraft, out HUDUnitMarker marker) || marker.image == null || !marker.image.enabled
                || marker.image.canvasRenderer.GetAlpha() < 0.05f) return false;
            RectTransform icon = marker.image.rectTransform;
            middle = icon.position;
            size = icon.rect.height * icon.lossyScale.y;
            return true;
        }
        PhysicalHUDMarkerManager markers = PhysicalHUDMarkerManager.i;
        if (markers == null || !markers.TryGetMarker(aircraft, out PhysicalHUDMarkerManager.MarkerData data) || data.color.w < 0.05f) return false;
        middle = data.screenPos;
        size = data.pixelSize.y;
        return true;
    }

    private bool Place(Vector2 middle, float size)
    {
        var bar = (RectTransform)transform;
        float scale = bar.lossyScale.x, unit = Screen.height / 1080f;
        if (scale <= 0f) return false;
        bar.position = new Vector3(middle.x, middle.y - size / 2f - 2f * unit, 0f);
        // Distant markers shrink; the bar only so far that it can still be made out.
        bar.sizeDelta = new Vector2(Mathf.Max(12f * unit, size * 0.7f), Mathf.Max(2f, 2.5f * unit)) / scale;
        Color colour = TaskColours.Of(FlightTask.Escort);
        colour.a = 0.85f;
        _image.color = colour;
        return true;
    }
}
