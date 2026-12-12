// 12-12 (QR, review round 9): One shared sheet and fixed vertex buffers keep brush strokes independent of particle and material counts. 建议
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    // 12-12 (QR, review round 9): Top to bottom in Resources/Gale/Brushes, eight 128 px cells per row, default sRGB import. 建议
    internal enum Brush
    {
        Solid, Haze, Puff, Curl, Heart, Star, Burst, Petal,
        Leaf, Drop, Flame, Wisp, Pebble, Biscuit, Ribbon, Streak,
        Ring, Aim, Dot, Flash, Sprig, Clover, Daisies, Caps,
        Bush, Grass, Sheen, Flag, Mist, Poppies, Cedar, Halo
    }

    // 12-12 (QR, review round 9): Use the existing build-retained URP particle pass (vertex tint, depth test, alpha blend, no depth write). 建议
    internal sealed class GaleBrush
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Vertex { public Vector3 point; public Color32 color; public Vector2 uv; }
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        readonly Vertex[] verts;
        readonly Vector3 origin;
        readonly bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        const MeshUpdateFlags Skip = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
        int count;

        // 12-12 (QR, review round 9): Use one arena-owned copy. The atlas lives in Resources so shader and texture both survive player stripping. 建议
        internal static Material Ink(List<Object> owned)
        {
            var mat = new Material(PropFx.Ink("white")) { name = "Gale gouache" };
            mat.SetTexture("_BaseMap", Resources.Load<Texture2D>("Gale/Brushes"));
            owned.Add(mat);
            return mat;
        }

        // 12-12 (QR, review round 9): Keep vertices relative to the island in world axes, including on the rotated lighthouse stage. 建议
        internal GaleBrush(Transform root, string name, Material ink, List<Object> owned, int capacity, int order)
        {
            origin = root.position;
            var t = PropFx.Child(root, name, Vector3.zero);
            t.rotation = Quaternion.identity;
            mesh = new Mesh { name = name };
            owned.Add(mesh);
            mesh.MarkDynamic();
            verts = new Vertex[capacity * 4];
            mesh.SetVertexBufferParams(verts.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            var indices = new ushort[capacity * 6];
            for (int i = 0, v = 0; i < indices.Length; i += 6, v += 4)
            {
                indices[i] = (ushort)v; indices[i + 1] = (ushort)(v + 1); indices[i + 2] = (ushort)(v + 2);
                indices[i + 3] = (ushort)v; indices[i + 4] = (ushort)(v + 2); indices[i + 5] = (ushort)(v + 3);
            }
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length, Skip);
            mesh.subMeshCount = 1;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 32);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = t.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = ink; renderer.sortingOrder = order;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
            renderer.gameObject.SetActive(false);
        }

        // 12-12 (QR, review round 9): Each of the six aim phases pulses in sequence on the shared material. 建议
        internal void Pulse(float k)
        {
            if (renderer.enabled) PropFx.Tint(renderer, new Color(1, 1, 1, .78f + .22f * k));
        }

        // 12-12 (QR, review round 9): Upload only the live prefix. No mesh clears, changing buffer sizes or per-stamp renderers. 建议
        internal void Flush()
        {
            // 12-12 (QR, review round 9): Only active brush groups participate in hierarchy queries and rendering. 建议
            if (renderer.gameObject.activeSelf != (count > 0)) renderer.gameObject.SetActive(count > 0);
            renderer.enabled = count > 0;
            if (count == 0) return;
            mesh.SetVertexBufferData(verts, 0, 0, count, 0, Skip);
            var sub = new SubMeshDescriptor(0, count / 4 * 6) { vertexCount = count, bounds = mesh.bounds };
            mesh.SetSubMesh(0, sub, Skip);
            count = 0;
        }

        // 12-12 (QR, review round 9): UV inset protects adjacent stamps on default mipmaps. The ribbon samples a narrow central column along its length. 建议
        internal void Strip(Brush shape, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color left, Color right, float u0 = 0, float u1 = 1)
        {
            if (count >= verts.Length) return;
            float x = (int)shape % 8, y = 3 - (int)shape / 8;
            float pad = shape is Brush.Solid or Brush.Ribbon ? .42f : .032f;
            float l = (x + pad + u0 * (1 - 2 * pad)) / 8, r = (x + pad + u1 * (1 - 2 * pad)) / 8;
            float bottom = (y + .032f) / 4, top = (y + .968f) / 4;
            // 12-12 (QR, review round 9): Keep thin solid strips on a single white texel even under extreme foreshortening. 建议
            if (shape == Brush.Solid) { l = r = (x + .5f) / 8; bottom = top = (y + .5f) / 4; }
            Color32 from = linear ? left.linear : left;
            Color32 to = left == right ? from : (Color32)(linear ? right.linear : right);
            verts[count++] = new Vertex { point = a - origin, color = from, uv = new Vector2(l, bottom) };
            verts[count++] = new Vertex { point = b - origin, color = from, uv = new Vector2(l, top) };
            verts[count++] = new Vertex { point = c - origin, color = to, uv = new Vector2(r, top) };
            verts[count++] = new Vertex { point = d - origin, color = to, uv = new Vector2(r, bottom) };
        }

        // 12-12 (QR, review round 9): Full width and height vectors let the same quads lie on turf or face the camera. 建议
        internal void Stamp(Brush shape, Vector3 centre, Vector3 across, Vector3 up, Color ink)
        {
            across *= .5f; up *= .5f;
            Strip(shape, centre - across - up, centre - across + up, centre + across + up, centre + across - up, ink, ink);
        }
    }
}
