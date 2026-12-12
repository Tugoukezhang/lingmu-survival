// 12-12 (QS, review round 10): Share one preallocated quad stream across all island ambience, including both halves of a butterfly.
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    internal sealed class AmbientFxPool
    {
        // 12-12 (QS, review round 10): Atlas order is top left first. Count wings separately and cap even a crowded campsite. 建议
        internal enum Cell { Glow, Glint, Ring, Puff, Petal, Leaf, Butterfly, Cloud }
        const int Capacity = 96;
        readonly Vector3[] positions = new Vector3[Capacity * 4];
        readonly Vector4[] uv = new Vector4[Capacity * 4];
        readonly Color32[] colors = new Color32[Capacity * 4];
        readonly int[] indices = new int[Capacity * 6];
        readonly Mesh mesh;
        readonly Material paint;
        readonly MeshRenderer view;
        int count, uploaded;

        // 12-12 (QS, review round 10): Keep a scene renderer so camera.Render also sees the last Update. No probes, shadows or per-particle objects. 建议
        internal AmbientFxPool(IslandTerrain island, Shader shader, Texture2D atlas)
        {
            var go = new GameObject("island ambience");
            go.transform.SetParent(island.transform, true);
            float w = island.Cols, h = island.Rows;
            mesh = new Mesh { name = "ambient cards", bounds = new Bounds(new Vector3(w / 2, 2, -h / 2),
                new Vector3(w + 24, 20, h + 24)) };
            mesh.MarkDynamic();
            paint = new Material(shader) { name = "ambient gouache", mainTexture = atlas, enableInstancing = true };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = paint;
            view.shadowCastingMode = ShadowCastingMode.Off; view.receiveShadows = false;
            view.lightProbeUsage = LightProbeUsage.Off; view.reflectionProbeUsage = ReflectionProbeUsage.Off;
            view.enabled = false;
            for (int i = 0; i < Capacity; i++)
            {
                int v = 4 * i, j = 6 * i;
                indices[j] = indices[j + 3] = v; indices[j + 1] = v + 1;
                indices[j + 2] = indices[j + 4] = v + 2; indices[j + 5] = v + 3;
            }
        }

        // 12-12 (QS, review round 10): Store the corner offsets in view space for cards, or bake them in world space for pond rings and hinged wings. 建议
        internal void Card(Cell cell, Vector3 centre, float width, float height, Color tint, float roll = 0)
        {
            float c = Mathf.Cos(roll) * .5f, s = Mathf.Sin(roll) * .5f;
            Quad(cell, centre, default, default, new Vector2(c, s) * width, new Vector2(-s, c) * height, tint, 0);
        }

        // 12-12 (QS, review round 10): Both wings use the centre of the same painted butterfly as their hinge. 建议
        internal void Plane(Cell cell, Vector3 centre, Vector3 across, Vector3 along, Color tint, int wing = 0) =>
            Quad(cell, centre, across * .5f, along * .5f, default, default, tint, wing);

        // 12-12 (QS, review round 10): Sample the inner 112 pixels of each 128 px cell. Transparent padding keeps adjacent mip colours apart. 建议
        void Quad(Cell cell, Vector3 p, Vector3 x, Vector3 y, Vector2 u, Vector2 v, Color color, int wing)
        {
            if (count >= Capacity || color.a < .004f) return;
            int i = 4 * count++;
            positions[i] = p - x - y; positions[i + 1] = p + x - y;
            positions[i + 2] = p + x + y; positions[i + 3] = p - x + y;
            float cx = ((int)cell % 4 + .5f) / 4, cy = (int)cell < 4 ? .75f : .25f;
            float left = wing > 0 ? cx : cx - 56f / 512, right = wing < 0 ? cx : cx + 56f / 512;
            float bottom = cy - 56f / 256, top = cy + 56f / 256;
            uv[i] = new Vector4(left, bottom, -u.x - v.x, -u.y - v.y);
            uv[i + 1] = new Vector4(right, bottom, u.x - v.x, u.y - v.y);
            uv[i + 2] = new Vector4(right, top, u.x + v.x, u.y + v.y);
            uv[i + 3] = new Vector4(left, top, -u.x + v.x, -u.y + v.y);
            colors[i] = colors[i + 1] = colors[i + 2] = colors[i + 3] = color;
        }

        // 12-12 (QS, review round 10): Keep vertex capacity fixed and only submit the live index range. Reuse the same slots next Update. 建议
        internal void Flush()
        {
            view.enabled = count > 0;
            if (count == 0) return;
            mesh.SetVertices(positions, 0, positions.Length, MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetUVs(0, uv); mesh.SetColors(colors);
            if (uploaded != count)
            {
                mesh.SetTriangles(indices, 0, count * 6, 0, false, 0);
                uploaded = count;
            }
            count = 0;
        }

        // 12-12 (QS, review round 10): The atlas belongs to Resources. Release only this island's runtime objects.
        internal void Release()
        {
            if (view) { view.enabled = false; Object.Destroy(view.gameObject); }
            Object.Destroy(mesh); Object.Destroy(paint);
        }
    }
}
