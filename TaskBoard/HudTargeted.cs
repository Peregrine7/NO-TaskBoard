using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TaskBoard;

// On the HUD, a short orange line above the marker of each enemy that another aircraft of your side has targeted, player
// or AI. A pink one beside it is for somebody you are with, and a rung sinking between the two for how soon their closest
// missile or bomb hits. A line is faint once nobody it stands for has the enemy targeted any more, and only there for the
// rung. One object draws them all. After the 3D HUD has placed its own.
[DefaultExecutionOrder(100)]
internal sealed class HudTargeted : MaskableGraphic
{
    private const float Faint = 0.35f;
    private static HudTargeted _instance;
    private static readonly System.Reflection.FieldInfo FlatName = AccessTools.Field(typeof(CombatHUD), "targetInfo");
    private static readonly System.Reflection.FieldInfo PhysicalName = AccessTools.Field(typeof(PhysicalHMDCenter), "targetInfo");
    private bool _drawn;
    private float _nextShots;

    internal static void Ensure()
    {
        if (_instance != null || SceneSingleton<CombatHUD>.i is not { } hud || hud == null || hud.iconLayer == null) return;
        _instance = Ui.Rect("Task Board Targeted", hud.iconLayer).gameObject.AddComponent<HudTargeted>();
        _instance.raycastTarget = false;
        _instance.color = new Color(1f, 0.55f, 0f, 0.9f);
    }

    // What the lines above this one take up, for whatever else goes above its marker.
    internal static float Room(Unit unit)
    {
        if (!Plugin.TargetedLines.Value || !FlightBoard.Targeted.Contains(unit) && !SecondsToHit(unit).HasValue) return 0f;
        return OutlineShape.Gap(Screen.height) + OutlineShape.Tick(Screen.height).height;
    }

    // Where something above a marker begins: clear of the marker, and of the name that the game writes over the one you have selected.
    internal static float Above(Unit unit, Vector2 middle, float size)
    {
        float gap = OutlineShape.Gap(Screen.height), above = middle.y + OutlineShape.Above(size, gap);
        CombatHUD hud = SceneSingleton<CombatHUD>.i;
        if (hud == null || hud.aircraft == null || hud.aircraft.weaponManager == null) return above;
        List<Unit> selected = hud.aircraft.weaponManager.GetTargetList();
        if (selected.Count == 0 || selected[0] != unit) return above;
        if (FlatName?.GetValue(hud) is TMP_Text flat && Shown(flat)) return Mathf.Max(above, Top(flat).y + gap);
        PhysicalHMDCenter center = SceneSingleton<PhysicalHMDCenter>.i;
        Camera camera = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : null;
        return center != null && camera != null && PhysicalName?.GetValue(center) is TMP_Text name && Shown(name)
            ? Mathf.Max(above, camera.WorldToScreenPoint(Top(name)).y + gap) : above;

        static bool Shown(TMP_Text text) => text != null && text.isActiveAndEnabled && text.text.Length > 0;
        static Vector3 Top(TMP_Text text) => text.transform.TransformPoint(new Vector3(0f, text.textBounds.max.y));
    }

    // Of the closest in time that your group has in the air, going by where your side knows the target to be.
    private static float? SecondsToHit(Unit unit)
    {
        float? soonest = null;
        foreach (var shot in FlightBoard.GroupShots)
            if (shot.Value == unit && SecondsToHit(shot.Key, unit) is { } seconds && !(seconds >= soonest)) soonest = seconds;
        return soonest;
    }

    private static float? SecondsToHit(Missile missile, Unit unit)
    {
        if (missile == null || missile.disabled || missile.rb == null || unit == null
            || missile.NetworkHQ == null || !missile.NetworkHQ.TryGetKnownPosition(unit, out GlobalPosition known)) return null;
        Vector3 to = known - missile.GlobalPosition(), speed = missile.rb.linearVelocity - (unit.rb != null ? unit.rb.linearVelocity : Vector3.zero);
        return OutlineShape.SecondsToHit(to.magnitude, Vector3.Dot(speed, to.normalized), missile.timeSinceSpawn);
    }

    // The markers move all the time.
    private void LateUpdate()
    {
        if (Plugin.TargetedLines.Value && Time.unscaledTime >= _nextShots)
        {
            _nextShots = Time.unscaledTime + 0.2f;
            FlightBoard.CollectShots();
        }
        if (Plugin.TargetedLines.Value && FlightBoard.Targeted.Count + FlightBoard.GroupShotAt.Count > 0 || _drawn) SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        _drawn = false;
        if (!Plugin.TargetedLines.Value) return;
        float gap = OutlineShape.Gap(Screen.height);
        (float width, float height) = OutlineShape.Tick(Screen.height);
        Color pink = TaskColours.Of(FlightTask.Escort);
        pink.a = color.a;
        foreach (Unit unit in FlightBoard.Targeted) Mark(unit);
        foreach (Unit unit in FlightBoard.GroupShotAt)
            if (!FlightBoard.Targeted.Contains(unit)) Mark(unit);
        _drawn = mesh.currentVertCount > 0;

        void Mark(Unit unit)
        {
            if (unit == null || !HudRing.TryGetMarker(unit, out Vector2 middle, out float size, out _) || size <= 0f) return;
            float bottom = Mathf.Round(Above(unit, middle, size));
            bool targeted = FlightBoard.Targeted.Contains(unit), withGroup = FlightBoard.GroupTargeted.Contains(unit);
            float? seconds = SecondsToHit(unit);
            if (!withGroup && !seconds.HasValue)
            {
                if (targeted) Box(Mathf.Round(middle.x - width / 2f), bottom, width, height, color);
                return;
            }
            float apart = seconds.HasValue ? OutlineShape.ShotApart(gap) : gap;
            float left = Mathf.Round(middle.x - width - apart / 2f);
            Box(left, bottom, width, height, Line(color, targeted));
            Box(left + width + apart, bottom, width, height, Line(pink, withGroup));
            if (!seconds.HasValue) return;
            // White over pink, to stand out from the lines.
            float low = bottom + Mathf.Round(OutlineShape.ShotRung(seconds.Value, height, gap)), half = Mathf.Floor(gap / 2f);
            Box(left + width, low, apart, half, pink);
            Box(left + width, low + half, apart, gap - half, new Color(1f, 1f, 1f, color.a));
        }

        static Color Line(Color colour, bool now) => now ? colour : new Color(colour.r, colour.g, colour.b, colour.a * Faint);

        void Box(float left, float bottom, float wide, float high, Color colour)
        {
            int first = mesh.currentVertCount;
            Add(left, bottom);
            Add(left, bottom + high);
            Add(left + wide, bottom + high);
            Add(left + wide, bottom);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);

            void Add(float x, float y) => mesh.AddVert(rectTransform.InverseTransformPoint(new Vector3(x, y, rectTransform.position.z)), colour, Vector4.zero);
        }
    }
}
