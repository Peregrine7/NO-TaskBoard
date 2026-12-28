using UnityEngine;
using UnityEngine.UI;

namespace TaskBoard;

// On the HUD, a short orange line above the marker of each enemy that another aircraft of your side has targeted, player
// or AI. A pink one beside it is for somebody you are with, and a dot sinking between the two for how soon their closest
// missile hits. One object draws them all. After the 3D HUD has placed its own.
[DefaultExecutionOrder(100)]
internal sealed class HudTargeted : MaskableGraphic
{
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
        if (!Plugin.TargetedLines.Value || !FlightBoard.Targeted.Contains(unit)) return 0f;
        float gap = OutlineShape.Gap(Screen.height);
        return gap + (SecondsToHit(unit).HasValue ? OutlineShape.ShotHeight(gap) : OutlineShape.Tick(Screen.height).height);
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
        if (Plugin.TargetedLines.Value && FlightBoard.Targeted.Count > 0 || _drawn) SetVerticesDirty();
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
        foreach (Unit unit in FlightBoard.Targeted)
        {
            if (unit == null || !HudRing.TryGetMarker(unit, out Vector2 middle, out float size, out _) || size <= 0f) continue;
            float bottom = Mathf.Round(middle.y + OutlineShape.Above(size, gap));
            if (!FlightBoard.GroupTargeted.Contains(unit))
            {
                Box(Mathf.Round(middle.x - width / 2f), bottom, width, height, color);
                continue;
            }
            float? seconds = SecondsToHit(unit);
            float apart = seconds.HasValue ? OutlineShape.ShotApart(gap) : gap, tall = seconds.HasValue ? OutlineShape.ShotHeight(gap) : height;
            float left = Mathf.Round(middle.x - width - apart / 2f);
            Box(left, bottom, width, tall, color);
            Box(left + width + apart, bottom, width, tall, pink);
            if (seconds.HasValue) Box(left + width + (apart - gap) / 2f, bottom + OutlineShape.ShotDot(seconds.Value, gap), gap, gap, pink);
        }
        _drawn = mesh.currentVertCount > 0;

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
