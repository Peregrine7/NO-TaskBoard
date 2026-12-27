using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.UI;

namespace TaskBoard;

// An even-sided outline on the HUD. Drawn on the flat HUD's layer for both HUDs: the game knows where on the screen each
// of its markers is either way.
// Drawn from corners, not with the game's pictures: enlarging those would thicken their lines, and their background is black.
internal abstract class HudRing : MaskableGraphic
{
    // In the units of this object.
    private float _inner, _outer, _pixel;
    // Nothing below this is drawn.
    private float _cut = float.MinValue;
    private float _turn;
    private int _sides = 3;
    private bool _shown;

    private void LateUpdate()
    {
        bool shown = Draw();
        if (_shown == shown) return;
        _shown = shown;
        SetVerticesDirty();
    }

    // Calls Place, or gives false for nothing to show.
    protected abstract bool Draw();

    // The game's own marker for a unit, in screen pixels, and only while it can be seen: other mods may hide it.
    internal static bool TryGetMarker(Unit unit, out Vector2 middle, out float size, out bool selected)
    {
        middle = default;
        size = 0f;
        selected = false;
        CombatHUD hud = SceneSingleton<CombatHUD>.i;
        if (hud == null || hud.aircraft == null) return false;
        if (hud.drawUnitMarkers)
        {
            if (!hud.TryGetMarker(unit, out HUDUnitMarker marker) || marker.image == null || !marker.image.enabled
                || marker.image.canvasRenderer.GetAlpha() < 0.05f) return false;
            RectTransform icon = marker.image.rectTransform;
            middle = icon.position;
            size = icon.rect.height * icon.lossyScale.y;
            selected = marker.selected;
            return true;
        }
        PhysicalHUDMarkerManager markers = PhysicalHUDMarkerManager.i;
        if (markers == null || !markers.TryGetMarker(unit, out PhysicalHUDMarkerManager.MarkerData data) || data.color.w < 0.05f) return false;
        middle = data.screenPos;
        size = data.pixelSize.y;
        GameAssets assets = GameAssets.i;
        selected = Is(assets.targetUnitSpriteFriendly) || Is(assets.targetUnitSpriteJammed) || Is(assets.targetUnitSpriteOld);
        return true;

        // Slice 0 is for pictures the game does not know.
        bool Is(Sprite sprite) => data.iconIndex != 0 && data.iconIndex == PhysicalHUDMarkerAtlas.GetSliceIndex(sprite);
    }

    // `inner` and `outer` are from the middle to the sides, in screen pixels; `turn` is where the first corner is, in half turns.
    protected bool Place(Vector2 middle, float inner, float outer, int sides, float turn, Color colour, float cut = float.MinValue)
    {
        float scale = rectTransform.lossyScale.x;
        if (scale <= 0f) return false;
        rectTransform.position = middle;
        color = colour;
        float pixel = 1f / scale;
        inner *= pixel;
        outer *= pixel;
        if (cut > float.MinValue) cut *= pixel;
        if (sides == _sides && turn == _turn && Mathf.Approximately(inner, _inner) && Mathf.Approximately(outer, _outer) && Mathf.Approximately(pixel, _pixel)
            && (cut == _cut || Mathf.Approximately(cut, _cut))) return true;
        (_sides, _turn, _inner, _outer, _pixel, _cut) = (sides, turn, inner, outer, pixel, cut);
        SetVerticesDirty();
        return true;
    }

    private static readonly UIVertex[] Corners = new UIVertex[3];

    // Rings of corners from the inside out. The first and last are clear, which smooths the edges over a pixel.
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (!_shown) return;
        float half = _pixel / 2f;
        Ring(_inner - half, false);
        Ring(_inner + half, true);
        Ring(_outer - half, true);
        Ring(_outer + half, false);
        for (int ring = 0; ring < 3; ring++)
            for (int i = 0; i < _sides; i++)
            {
                int a = ring * _sides + i, b = ring * _sides + (i + 1) % _sides;
                Triangle(a, a + _sides, b + _sides);
                Triangle(a, b + _sides, b);
            }

        void Triangle(int a, int b, int c)
        {
            if (_cut == float.MinValue)
            {
                mesh.AddTriangle(a, b, c);
                return;
            }
            // What of it is above the cut: nothing, a triangle or a four-sided shape.
            Corners[0] = Read(a);
            Corners[1] = Read(b);
            Corners[2] = Read(c);
            int first = mesh.currentVertCount, count = 0;
            for (int i = 0; i < 3; i++)
            {
                UIVertex from = Corners[i], to = Corners[(i + 1) % 3];
                bool above = from.position.y >= _cut;
                if (above) Add(from.position, from.color);
                if (above == to.position.y >= _cut) continue;
                float along = (_cut - from.position.y) / (to.position.y - from.position.y);
                Add(Vector3.Lerp(from.position, to.position, along), Color32.Lerp(from.color, to.color, along));
            }
            for (int i = 2; i < count; i++) mesh.AddTriangle(first, first + i - 1, first + i);

            void Add(Vector3 position, Color32 colour)
            {
                mesh.AddVert(position, colour, Vector4.zero);
                count++;
            }
        }

        UIVertex Read(int index)
        {
            var vertex = new UIVertex();
            mesh.PopulateUIVertex(ref vertex, index);
            return vertex;
        }

        void Ring(float side, bool solid)
        {
            // Corners are further out than sides.
            float corner = side / Mathf.Cos(Mathf.PI / _sides);
            Color32 colour = solid ? color : new Color(color.r, color.g, color.b, 0f);
            for (int i = 0; i < _sides; i++)
            {
                float angle = Mathf.PI * _turn + 2f * Mathf.PI * i / _sides;
                mesh.AddVert(new Vector3(Mathf.Cos(angle) * corner, Mathf.Sin(angle) * corner), colour, Vector4.zero);
            }
        }
    }
}
