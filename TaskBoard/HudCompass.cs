using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.UI;

namespace TaskBoard;

// A small triangle on the HUD's compass, over the bearing of wherever your own line on the map goes, in the colour of
// that line. Beyond the end of the compass it points the way to turn. For both HUDs, like HudOutline, and for UI Plus's tape.
[DefaultExecutionOrder(100)]
internal sealed class HudCompass : MonoBehaviour
{
    private static readonly AccessTools.FieldRef<FlightHud, RawImage> FlatCompass = AccessTools.FieldRefAccess<FlightHud, RawImage>("compass");
    private static readonly AccessTools.FieldRef<PhysicalHUDCenter, MeshRenderer> Index = AccessTools.FieldRefAccess<PhysicalHUDCenter, MeshRenderer>("compassIndexRenderer");
    private static HudCompass _instance;
    private Image _image;

    // The HUD is rebuilt with each mission, and this with it.
    internal static void Ensure()
    {
        if (!Plugin.CompassMarker.Value || _instance != null || SceneSingleton<CombatHUD>.i is not { } hud || hud == null || hud.iconLayer == null) return;
        RectTransform mark = Ui.Rect("Task Board Compass Marker", hud.iconLayer);
        _instance = mark.gameObject.AddComponent<HudCompass>();
        _instance._image = mark.gameObject.AddComponent<Image>();
        _instance._image.sprite = FlightLines.Triangle;
        _instance._image.raycastTarget = false;
        _instance._image.enabled = false;
    }

    private void LateUpdate()
    {
        bool shown = Plugin.CompassMarker.Value && Place();
        if (_image.enabled != shown) _image.enabled = shown;
    }

    private bool Place()
    {
        CombatHUD hud = SceneSingleton<CombatHUD>.i;
        FlightEntry mine = FlightBoard.Entries.Find(e => e.Mine);
        // Not towards a mere guess.
        if (hud == null || hud.aircraft == null || mine == null || mine.Aircraft != hud.aircraft || mine.Aircraft.cockpit == null
            || !mine.Position.HasValue || mine.Area || mine.Guessed
            || !(TryUiPlus(mine.Aircraft, out Tape tape) || (hud.drawUnitMarkers ? TryFlat(out tape) : TryPhysical(mine.Aircraft, out tape)))) return false;

        Vector3 to = Destination(mine) - mine.Aircraft.GlobalPosition();
        float along = FlightRules.OnCompass(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, tape.Heading, tape.Span, out int beyond);
        var mark = (RectTransform)transform;
        float scale = mark.lossyScale.x, size = 14f * Screen.height / 1080f;
        if (scale <= 0f) return false;
        Vector2 right = (tape.Right - tape.Left).normalized;
        Vector2 place = Vector2.LerpUnclamped(tape.Left, tape.Right, along + 0.5f)
            + (beyond == 0 ? tape.Out * (size * 0.6f) : right * (beyond * size * 0.6f) - tape.Out * (tape.Height / 2f));
        mark.position = new Vector3(place.x, place.y, 0f);
        mark.sizeDelta = Vector2.one * (size / scale);
        // The triangle is drawn pointing right.
        Vector2 way = beyond == 0 ? -tape.Out : right * beyond;
        mark.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
        _image.color = TaskColours.Of(mine.Intent.Phase == FlightPhase.Rtb ? FlightTask.Rtb : mine.Intent.Task);
        return true;
    }

    // The list is only read now and then, while a target or a leader moves on.
    private static GlobalPosition Destination(FlightEntry mine)
    {
        if (mine.Intent.Phase == FlightPhase.Rtb) return mine.Position.Value;
        if (mine.Escort && mine.Leader?.Aircraft is { } leader && leader != null) return leader.GlobalPosition();
        return !mine.Escort && mine.Target != null && !mine.Target.disabled && mine.Aircraft.NetworkHQ is { } hq && hq != null
            && hq.TryGetKnownPosition(mine.Target, out GlobalPosition known) ? known : mine.Position.Value;
    }

    // One long side of the compass in screen pixels, and which way is away from it.
    private struct Tape
    {
        internal Vector2 Left, Right, Out;
        internal float Height;
        internal float Heading, Span;       // the bearing at its middle, and how many degrees it shows
    }

    private static bool TryUiPlus(Aircraft aircraft, out Tape tape)
    {
        tape = default;
        RectTransform ticks = UiPlus.HeadingTape(out float span);
        return ticks != null && TryRect(ticks, aircraft.transform.eulerAngles.y, span, out tape);
    }

    private static bool TryFlat(out Tape tape)
    {
        tape = default;
        FlightHud hud = SceneSingleton<FlightHud>.i;
        RawImage compass = hud != null ? FlatCompass(hud) : null;
        if (compass == null || !compass.isActiveAndEnabled) return false;
        // Read off the compass itself, as other mods may have it show where the camera looks. The game puts the heading at
        // its middle by starting its picture 135 degrees further on.
        return TryRect(compass.rectTransform, compass.uvRect.x * 360f - 135f, FlightRules.CompassSpan, out tape);
    }

    private static bool TryRect(RectTransform at, float heading, float span, out Tape tape)
    {
        Rect rect = at.rect;
        return Make(at.TransformPoint(rect.xMin, rect.yMax, 0f), at.TransformPoint(rect.xMax, rect.yMax, 0f), at.TransformPoint(rect.xMin, rect.yMin, 0f),
            heading, span, out tape);
    }

    private static bool TryPhysical(Aircraft aircraft, out Tape tape)
    {
        tape = default;
        PhysicalHUDCenter hud = SceneSingleton<PhysicalHUDCenter>.i;
        MeshRenderer compass = hud != null ? hud.CompassTapeRenderer : null;
        Camera camera = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : null;
        if (compass == null || camera == null || !compass.enabled || !compass.gameObject.activeInHierarchy) return false;
        Bounds bounds = compass.localBounds;
        Transform at = compass.transform;
        // On the side away from the game's own mark for where you are heading.
        MeshRenderer index = Index(hud);
        bool above = index == null || at.InverseTransformPoint(index.bounds.center).y <= bounds.center.y;
        float near = above ? bounds.max.y : bounds.min.y, far = above ? bounds.min.y : bounds.max.y;
        Vector3 left = Screen(bounds.min.x, near), right = Screen(bounds.max.x, near), other = Screen(bounds.min.x, far);
        return left.z > 0f && right.z > 0f && other.z > 0f && Make(left, right, other,
            aircraft.cockpit.transform.eulerAngles.y, FlightRules.CompassSpan, out tape);

        Vector3 Screen(float x, float y) => camera.WorldToScreenPoint(at.TransformPoint(x, y, bounds.center.z));
    }

    private static bool Make(Vector2 left, Vector2 right, Vector2 other, float heading, float span, out Tape tape)
    {
        Vector2 across = left - other;
        tape = new Tape { Left = left, Right = right, Height = across.magnitude, Out = across.normalized, Heading = heading, Span = span };
        return tape.Height > 0f && (right - left).sqrMagnitude > 1f;
    }
}
