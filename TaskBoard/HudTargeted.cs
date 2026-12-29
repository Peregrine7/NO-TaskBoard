using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TaskBoard;

// On the HUD, a short orange line above the marker of each enemy that another aircraft of your side has targeted, player
// or AI. A pink one beside it is for somebody you are with, and a rung sinking down the two for how soon their closest
// missile or bomb hits. Yours is green. The top is how long your own weapon would take from here. A line is faint once nobody it stands for has the enemy targeted any more, and only there for the
// rung. One object draws them all. After the 3D HUD has placed its own.
[DefaultExecutionOrder(100)]
internal sealed class HudTargeted : MaskableGraphic
{
    private const float Faint = 0.35f;
    private static HudTargeted _instance;
    private static readonly System.Reflection.FieldInfo FlatName = AccessTools.Field(typeof(CombatHUD), "targetInfo");
    private static readonly System.Reflection.FieldInfo PhysicalName = AccessTools.Field(typeof(PhysicalHMDCenter), "targetInfo");
    private bool _drawn;
    private static readonly Dictionary<Unit, (float Seconds, float At)> Tops = new();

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
        if (!Plugin.TargetedLines.Value || !FlightBoard.Targeted.Contains(unit) && !SecondsToHit(unit, false).HasValue) return 0f;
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
        if (FlatName?.GetValue(hud) is TMP_Text flat && Shown(flat)) return Mathf.Max(above, Edge(flat).y + gap);
        PhysicalHMDCenter center = SceneSingleton<PhysicalHMDCenter>.i;
        Camera camera = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : null;
        return center != null && camera != null && PhysicalName?.GetValue(center) is TMP_Text name && Shown(name)
            ? Mathf.Max(above, camera.WorldToScreenPoint(Edge(name)).y + gap) : above;

        static bool Shown(TMP_Text text) => text != null && text.isActiveAndEnabled && text.text.Length > 0;
        static Vector3 Edge(TMP_Text text) => text.transform.TransformPoint(new Vector3(0f, text.textBounds.max.y));
    }

    // How long until a hit the top of the lines stands for. It holds still while a missile of yours is on its way, so that
    // one starts at the top whatever you do next.
    private static float Top(Unit unit, bool fired)
    {
        float now = Time.unscaledTime;
        if (!Tops.TryGetValue(unit, out var top) || now - top.At > (fired ? 1f : 0.5f)) top = (OwnFlightTime(unit) ?? OutlineShape.ShotSeconds, now);
        else if (fired) top.At = now;
        Tops[unit] = top;
        return top.Seconds;
    }

    // With the weapon you have selected if it can reach, or else the quickest that can.
    private static float? OwnFlightTime(Unit unit)
    {
        CombatHUD hud = SceneSingleton<CombatHUD>.i;
        if (hud == null || hud.aircraft is not { } own || own == null || own.rb == null || own.weaponManager == null || own.NetworkHQ == null
            || unit.definition == null || !own.NetworkHQ.TryGetKnownPosition(unit, out GlobalPosition known)) return null;
        Vector3 to = known - own.GlobalPosition();
        float distance = to.magnitude, closing = unit.rb != null ? -Vector3.Dot(unit.rb.linearVelocity, to.normalized) : 0f;
        if (own.weaponManager.currentWeaponStation is { } selected && With(selected) is { } first) return first;
        float? quickest = null;
        foreach (WeaponStation station in own.weaponStations)
            if (With(station) is { } seconds && !(seconds >= quickest)) quickest = seconds;
        return quickest;

        float? With(WeaponStation station)
        {
            WeaponInfo info = station.WeaponInfo;
            if (info == null || station.Ammo <= 0 || info.weaponPrefab == null || distance < info.targetRequirements.minRange
                || info.effectiveness.OpportunityAgainst(unit.definition.typeIdentity) <= 0f || !info.weaponPrefab.TryGetComponent(out Missile missile)) return null;
            float height = own.GlobalPosition().y, burn = missile.GetTotalBurnTime();
            float range = burn > 0f && missile.TryGetComponent(out MissileSeeker _)
                ? missile.CalcRange(own.speed, height, known.y, distance, unit.speed, out _) : info.targetRequirements.maxRange;
            // As the game does for its range: one with a long burn cruises nearly all the way.
            return distance > range ? null : OutlineShape.FlightTime(distance, closing, own.speed, Mathf.Max(own.speed, missile.GetTopSpeed(height, known.y)), burn < 30f ? burn : 0f);
        }
    }

    // Of the closest in time that you or your group have in the air, going by where your side knows the target to be.
    private static float? SecondsToHit(Unit unit, bool mine)
    {
        float? soonest = null;
        foreach (var shot in FlightBoard.Shots)
            if (shot.Value.Target == unit && shot.Value.Mine == mine && SecondsToHit(shot.Key, unit) is { } seconds && !(seconds >= soonest)) soonest = seconds;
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
        if (Plugin.TargetedLines.Value) FlightBoard.CollectShots();
        bool any = Plugin.TargetedLines.Value && FlightBoard.Targeted.Count + FlightBoard.GroupShotAt.Count > 0;
        if (!any) Tops.Clear();
        if (any || _drawn) SetVerticesDirty();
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
            float? theirs = SecondsToHit(unit, false), mine = SecondsToHit(unit, true);
            // Kept up before anybody fires too: once your last one is gone, there is nothing left to go by.
            float top = Top(unit, mine.HasValue), wide = OutlineShape.ShotApart(gap);
            if (!withGroup && !theirs.HasValue)
            {
                if (targeted) Box(Mathf.Round(middle.x - width / 2f), bottom, width, height, color);
            }
            else
            {
                float apart = theirs.HasValue || mine.HasValue ? wide : gap, left = Mathf.Round(middle.x - width - apart / 2f);
                Box(left, bottom, width, height, Line(color, targeted));
                Box(left + width + apart, bottom, width, height, Line(pink, withGroup));
                if (theirs.HasValue)
                {
                    // Right across, white over pink, to stand out from the lines.
                    float low = Low(theirs.Value), half = Mathf.Floor(gap / 2f);
                    Box(left, low, 2f * width + apart, half, pink);
                    Box(left, low + half, 2f * width + apart, gap - half, new Color(1f, 1f, 1f, color.a));
                }
            }
            // Only between the lines, so that both can be seen where they meet.
            if (mine.HasValue) Box(Mathf.Round(middle.x - wide / 2f), Low(mine.Value), wide, gap, new Color(0f, 1f, 0f, color.a));

            float Low(float seconds) => bottom + Mathf.Round(OutlineShape.ShotAt(seconds, top, height, gap));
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
