using UnityEngine;
using UnityEngine.UI;

namespace TaskBoard;

// On the HUD, the icon the map has for your task: over the place it is at, or just above the marker of the unit it is
// about. Green like the rest of the HUD, whatever colour the task has on the map. The one over a place goes while you look
// straight at it. An escort has HudOutline for whom they are with, and this for where that one is going.
[DefaultExecutionOrder(100)]
internal sealed class HudTaskMarker : MonoBehaviour
{
    private static HudTaskMarker _instance;
    private Image _image;

    internal static void Ensure()
    {
        if (!Plugin.TaskMarker.Value || _instance != null || SceneSingleton<CombatHUD>.i is not { } hud || hud == null || hud.iconLayer == null) return;
        RectTransform mark = Ui.Rect("Task Board Task Marker", hud.iconLayer);
        _instance = mark.gameObject.AddComponent<HudTaskMarker>();
        _instance._image = mark.gameObject.AddComponent<Image>();
        _instance._image.raycastTarget = false;
        _instance._image.enabled = false;
    }

    private void LateUpdate()
    {
        bool shown = Place();
        if (_image.enabled != shown) _image.enabled = shown;
    }

    private bool Place()
    {
        CombatHUD hud = SceneSingleton<CombatHUD>.i;
        FlightEntry mine = FlightBoard.Entries.Find(e => e.Mine);
        bool home = mine != null && mine.Intent.Phase == FlightPhase.Rtb;
        if (!Plugin.TaskMarker.Value || hud == null || hud.aircraft == null || mine == null || mine.Aircraft != hud.aircraft
            || !home && FlightBoard.OwnOver) return false;
        FlightTask task = home ? FlightTask.Rtb : mine.Intent.Task;
        if (!(!home && mine.Escort ? TaskAim.TryGetEscorted(mine, out GlobalPosition position, out Unit unit, out task) : TaskAim.TryGet(out position, out unit))) return false;
        var mark = (RectTransform)transform;
        float scale = mark.lossyScale.x, size = 18f * Mathf.Max(1f, Screen.height / 1080f), strength = 1f;
        Sprite icon = task == FlightTask.None ? null : FlightLines.Icon(task);
        if (icon == null || scale <= 0f) return false;

        Vector2 middle;
        if (unit != null && HudRing.TryGetMarker(unit, out Vector2 marked, out float width, out _))
            middle = marked + Vector2.up * (OutlineShape.Above(width, OutlineShape.Gap(Screen.height)) + HudTargeted.Room(unit) + size / 2f);
        else
        {
            Camera camera = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : null;
            if (camera == null) return false;
            Vector3 at = camera.WorldToScreenPoint(position.ToLocalPosition());
            if (at.z <= 0f || at.x < 0f || at.y < 0f || at.x > Screen.width || at.y > Screen.height) return false;
            middle = at;
            if (unit != null) middle += Vector2.up * size;
            else strength = UnitRules.MarkerStrength(Vector2.Distance(middle, new Vector2(Screen.width, Screen.height) / 2f) / Screen.height);
            if (strength <= 0f) return false;
        }
        if (_image.sprite != icon) _image.sprite = icon;
        _image.color = new Color(0f, 1f, 0f, 0.85f * strength);
        mark.position = middle;
        mark.sizeDelta = Vector2.one * (size / scale);
        return true;
    }
}
