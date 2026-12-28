using UnityEngine;
using UnityEngine.UI;

namespace TaskBoard;

// On the HUD, a short orange line above the marker of each enemy that another aircraft of your side has targeted, player
// or AI. One object draws them all. After the 3D HUD has placed its own.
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

    // What the line above this one takes up, for whatever else goes above its marker.
    internal static float Room(Unit unit) =>
        FlightBoard.Targeted.Contains(unit) ? OutlineShape.Tick(Screen.height).height + OutlineShape.Gap(Screen.height) : 0f;

    // The markers move all the time.
    private void LateUpdate()
    {
        if (FlightBoard.Targeted.Count > 0 || _drawn) SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        (float width, float height) = OutlineShape.Tick(Screen.height);
        foreach (Unit unit in FlightBoard.Targeted)
        {
            if (!HudRing.TryGetMarker(unit, out Vector2 middle, out float size, out _) || size <= 0f) continue;
            float left = Mathf.Round(middle.x - width / 2f), bottom = Mathf.Round(middle.y + OutlineShape.Above(size, OutlineShape.Gap(Screen.height)));
            int first = mesh.currentVertCount;
            Add(left, bottom);
            Add(left, bottom + height);
            Add(left + width, bottom + height);
            Add(left + width, bottom);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }
        _drawn = mesh.currentVertCount > 0;

        void Add(float x, float y) => mesh.AddVert(rectTransform.InverseTransformPoint(new Vector3(x, y, rectTransform.position.z)), color, Vector4.zero);
    }
}
