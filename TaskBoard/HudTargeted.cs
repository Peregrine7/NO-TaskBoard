using UnityEngine;
using UnityEngine.UI;

namespace TaskBoard;

// On the HUD, a short orange line above the marker of each enemy that another aircraft of your side has targeted, player
// or AI. A pink one beside it is for somebody you are with, and a dot sinking between the two for how soon their closest
// missile or bomb hits. A line is faint once nobody it stands for has the enemy targeted any more, and only there for the
// dot. One object draws them all. After the 3D HUD has placed its own.
[DefaultExecutionOrder(100)]
internal sealed class HudTargeted : MaskableGraphic
{
    private const float Faint = 0.35f;
    private static HudTargeted _instance;
    private bool _drawn;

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
        if (!Plugin.TargetedLines.Value) return 0f;
        float gap = OutlineShape.Gap(Screen.height);
        return SecondsToHit(unit).HasValue ? gap + OutlineShape.ShotHeight(gap)
            : FlightBoard.Targeted.Contains(unit) ? gap + OutlineShape.Tick(Screen.height).height : 0f;
    }

    // Of the closest in time that your group has in the air, going by where your side knows the target to be.
    private static float? SecondsToHit(Unit unit)
    {
        float? soonest = null;
        foreach (Missile missile in FlightBoard.GroupShots)
        {
            if (missile == null || missile.disabled || missile.rb == null || missile.targetID != unit.persistentID
                || missile.NetworkHQ == null || !missile.NetworkHQ.TryGetKnownPosition(unit, out GlobalPosition known)) continue;
            Vector3 to = known - missile.GlobalPosition(), speed = missile.rb.linearVelocity - (unit.rb != null ? unit.rb.linearVelocity : Vector3.zero);
            if (OutlineShape.SecondsToHit(to.magnitude, Vector3.Dot(speed, to.normalized)) is { } seconds && !(seconds >= soonest)) soonest = seconds;
        }
        return soonest;
    }

    // The markers move all the time.
    private void LateUpdate()
    {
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
            float bottom = Mathf.Round(middle.y + OutlineShape.Above(size, gap));
            bool targeted = FlightBoard.Targeted.Contains(unit), withGroup = FlightBoard.GroupTargeted.Contains(unit);
            float? seconds = SecondsToHit(unit);
            if (!withGroup && !seconds.HasValue)
            {
                if (targeted) Box(Mathf.Round(middle.x - width / 2f), bottom, width, height, color);
                return;
            }
            float apart = seconds.HasValue ? OutlineShape.ShotApart(gap) : gap, tall = seconds.HasValue ? OutlineShape.ShotHeight(gap) : height;
            float left = Mathf.Round(middle.x - width - apart / 2f);
            Box(left, bottom, width, tall, Line(color, targeted));
            Box(left + width + apart, bottom, width, tall, Line(pink, withGroup));
            if (!seconds.HasValue) return;
            // White over pink, to stand out from the lines.
            float dot = left + width + (apart - gap) / 2f, low = bottom + Mathf.Round(OutlineShape.ShotDot(seconds.Value, gap)), half = Mathf.Floor(gap / 2f);
            Box(dot, low, gap, half, pink);
            Box(dot, low + half, gap, gap - half, new Color(1f, 1f, 1f, color.a));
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
