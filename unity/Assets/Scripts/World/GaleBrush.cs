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
        // 12-12 (QT, precision round): Reuse the retired burst, triangle and flash cells for soft shield, feather and pool washes.
        Solid, Haze, Puff, Curl, Heart, Star, FogBank, Petal,
        Leaf, Drop, Flame, Wisp, Pebble, Biscuit, Ribbon, Streak,
        Ring, Feather, Dot, SunPool, Sprig, Clover, Daisies, Caps,
        Bush, Grass, Sheen, Flag, Mist, Poppies, Cedar, Halo,
        // 12-12 (QT, precision round): The separate impact sheet keeps the old garden and veil UVs intact.
        Pearl, DryRing, MilkCloud, Blossom, StarChip, Gust, GoldSilk, Sweep, Violet,
        // 12-13 (QW, owner feedback): GaleSkills keeps fire, water, light, dark, forest and neutral in the same order in each bank. 建议
        Ember, Dew, Glint, WispTip, LeafTip, Breeze, Note, Mend,
        Acorn, Frost, Guard, Down, Lantern, Vortex, Moon, CloudCurl,
        // 12-13 (QX, battle 2.0): Skip the retired contact film. Wake and seal UVs use their own offsets. 建议
        Wake, Seal = Wake + 6, FogSeal = Seal + 6, HealSeal, JoySeal,
        // 12-13 (QX, battle 2.0): Keep the legacy sheet addresses intact. Everything from Shock uses the new meshes.
        Shock, Scuff, Closing, Flare, Tongue, Splash, Wish, Crescent, Blade, Ice, Porcelain, Gravel,
        Glow, Glimmer, Twinkle, Rose, Nut, Swirl, Love, Sliver,
        // 12-13 (QX, battle 2.0): Match the new four-row sheet. Mesh-only commands have no atlas cells. 建议
        CloudBall, CloudWave, CloudTuft, CloudTail, FrostFlower, Scorch, Seedling, Crown,
        FireTongue, Crystal, WindLeaf, Wavelet, HalfMoon, Sunburst, PinkPetal, GoldTip,
        Slash, Ray, Boing, WispBud,
        // Same six slots as School and the two 3 by 2 elemental paintings.
        FlameArc, WaveArc, SunArc, MoonArc, LeafArc, IceArc
    }

    // 12-12 (QS, review round 10): Keep the arena batch, with a separate height mask for airborne ink.
    internal sealed class GaleBrush
    {
        [StructLayout(LayoutKind.Sequential)]
        // 12-12 (QS, review round 10): Pack air, heart, dust and guide masks into one extra word per vertex. 建议
        struct Vertex { public Vector3 point; public Color32 color; public Vector2 uv; public Color32 masks; }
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
            // 12-12 (QS, review round 10): Keep the height fade local to this island and retain the shader in mobile builds.
            var mat = new Material(Resources.Load<Shader>("Shaders/GaleInk")) { name = "Gale gouache" };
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
                // 12-12 (QS, review round 10): Match the packed mask layout without a second vertex stream. 建议
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4));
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

        // 12-13 (QW, owner feedback): Count the contact sheet, fragments and travel together, including padding and overlap.
        // 12-13 (QW, owner feedback): The general sheet opts in only for transient paint after the persistent floor and weather.
        internal GaleBrush budget;
        Matrix4x4 clip;
        float area, wakeArea;
        // 12-13 (QX, battle 2.0): Retain the area guard for old marks after retiring the contact movie.
        internal void BeginSkills(Camera camera, GaleBrush impact)
        {
            budget = impact.budget = this;
            clip = camera.projectionMatrix * camera.worldToCameraMatrix;
            area = wakeArea = 0;
        }

        // 12-13 (QW, owner feedback): Twice the projected triangle area divided by eight gives its fraction of the viewport. 建议
        float ScreenArea(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector2 p = clip.MultiplyPoint(a);
            Vector2 ab = (Vector2)clip.MultiplyPoint(b) - p, ac = (Vector2)clip.MultiplyPoint(c) - p;
            Vector2 ad = (Vector2)clip.MultiplyPoint(d) - p;
            return (Mathf.Abs(ab.x * ac.y - ab.y * ac.x) + Mathf.Abs(ac.x * ad.y - ac.y * ad.x)) * .125f;
        }

        // 12-13 (QW, owner feedback): Reserve both lamp triangles before optional flecks. Shrink their common width in close-ups. 建议
        const float ScreenLimit = .096f;
        internal float LampScale(Vector3 start, Vector3 end, Vector3 edge)
        {
            float cost = ScreenArea(start, start, end + edge, end - edge) * 2;
            float scale = Mathf.Clamp01(Mathf.Min(.024f, ScreenLimit - area) / Mathf.Max(cost, .00001f));
            area += cost * scale;
            return scale;
        }

        // 12-13 (QW, owner feedback): Fit oversized stamps in close-ups without splitting a continuous silk or trail. 建议
        bool FitsSkill(ref Vector3 a, ref Vector3 b, ref Vector3 c, ref Vector3 d, Brush shape, bool air)
        {
            float cost = ScreenArea(a, b, c, d);
            float room = ScreenLimit - area;
            if (room <= 0) return false;
            bool wake = (int)shape >= (int)Brush.Wake && (int)shape < (int)Brush.Seal;
            if (wake) room = Mathf.Min(room, .018f - wakeArea);
            else if (shape != Brush.GoldSilk)
            {
                // 12-13 (QX, battle 2.0): Eliminate the former large movie exception. 建议
                float limit = air ? .014f : .027f;
                float cap = Mathf.Min(room, limit);
                if (cost > cap)
                {
                    if (room < limit && cap < .2f * cost) return false;
                    float scale = .97f * Mathf.Sqrt(cap / cost);
                    var mid = (a + c) * .5f;
                    a = Vector3.LerpUnclamped(mid, a, scale); b = Vector3.LerpUnclamped(mid, b, scale);
                    c = Vector3.LerpUnclamped(mid, c, scale); d = Vector3.LerpUnclamped(mid, d, scale);
                    cost = ScreenArea(a, b, c, d);
                }
            }
            if (!(cost > 0 && cost <= room)) return false;
            area += cost;
            if (wake) wakeArea += cost;
            return true;
        }

        // 12-13 (QW, owner feedback): Sample inside the clear gutters of the packed 1024 by 512 sheet. Y counts down from the source top. 建议
        static Rect SkillUV(Brush shape)
        {
            // 12-13 (QW, owner feedback): The close-cropped contact atlas has four exposure stages per element with clear mip gutters. 建议
            // 12-13 (QX, battle 2.0): Only launch strokes, seals and glyphs use the old skill sheet.
            int i = (int)shape - (int)Brush.Ember;
            if ((int)shape < (int)Brush.Wake)
                return new Rect(96 * (i % 8) + 6, 96 * (i / 8) + 6, 84, 84);
            if ((int)shape < (int)Brush.Seal)
                return new Rect(774, 42 * ((int)shape - (int)Brush.Wake) + 5, 244, 32);
            i = (int)shape - (int)Brush.Seal;
            return new Rect(774 + 84 * (i % 3), 262 + 84 * (i / 3), 72, 72);
        }

        // 12-12 (QS, review round 10): Keep 14 clear texels per 128 px effect cell, leaving 8.27% after the UV inset. Flat decals skip the air fade. 建议
        internal void Strip(Brush shape, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color left, Color right, float u0 = 0, float u1 = 1, bool air = false)
        {
            if (count >= verts.Length) return;
            // 12-13 (QW, owner feedback): Only arena FX opt into the meter. Guide, foliage and shared garden stamps stay untouched. 建议
            if (budget != null && (Mathf.Max(left.a, right.a) < .01f ||
                !budget.FitsSkill(ref a, ref b, ref c, ref d, shape, air))) return;
            if ((int)shape >= (int)Brush.Ember)
            {
                // 12-13 (QW, owner feedback): The contact batch uses the plain ink variant. Its own gutters replace the turf and cell masks. 建议
                var rect = SkillUV(shape);
                Write(a, b, c, d, left, right, (rect.x + u0 * rect.width) / 1024, (rect.x + u1 * rect.width) / 1024,
                    // 12-13 (QX, battle 2.0): All remaining airborne glyphs use the same edge treatment. 建议
                    1 - rect.yMax / 512, 1 - rect.y / 512, new Color32((byte)(air ? 255 : 0), 0, 0, 0));
                return;
            }
            // 12-12 (QT, precision round): Address the nine padded gouache stamps in the same fixed vertex format. 建议
            int tile = (int)shape - (int)Brush.Pearl;
            int cols = tile >= 0 ? 3 : 8, rows = tile >= 0 ? 3 : 4;
            if (tile < 0) tile = (int)shape;
            float x = tile % cols, y = rows - 1 - tile / cols;
            float pad = shape is Brush.Solid or Brush.Ribbon ? .42f : .032f;
            float l = (x + pad + u0 * (1 - 2 * pad)) / cols, r = (x + pad + u1 * (1 - 2 * pad)) / cols;
            float bottom = (y + .032f) / rows, top = (y + .968f) / rows;
            // 12-12 (QR, review round 9): Keep thin solid strips on a single white texel even under extreme foreshortening. 建议
            if (shape == Brush.Solid) { l = r = (x + .5f) / 8; bottom = top = (y + .5f) / 4; }
            // 12-13 (QU, review round 10): Reuse the dust bit in the impact atlas only for flying gusts. Pull and rail UVs stay fixed. 建议
            var masks = new Color32((byte)(air ? 255 : 0), (byte)(shape is Brush.Petal or Brush.DryRing ? 255 : 0),
                (byte)(shape == Brush.Puff || (air && shape == Brush.Gust) ? 255 : 0),
                (byte)(shape == Brush.SunPool ? 255 : shape == Brush.FogBank ? 128 : 0));
            // 12-13 (QW, owner feedback): All sheets share the same colour conversion and quad winding.
            Write(a, b, c, d, left, right, l, r, bottom, top, masks);
        }

        // 12-13 (QX, battle 2.0): Skip an entire optional band if its final segment would overflow. 建议
        internal bool CanFit(int quads) => count + quads * 4 <= verts.Length;

        // 12-13 (QX, battle 2.0): Share the preallocated indexed buffer for thin annuli, continuous silk and pre-cropped particles. 建议
        internal void Layer(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color left, Color right,
            float u0, float u1, Color32 masks, float bottom = 0, float top = 1)
        {
            if (count < verts.Length) Write(a, b, c, d, left, right, u0, u1, bottom, top, masks);
        }

        void Write(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color left, Color right, float l, float r, float bottom, float top, Color32 masks)
        {
            Color32 from = linear ? left.linear : left;
            Color32 to = left == right ? from : (Color32)(linear ? right.linear : right);
            verts[count++] = new Vertex { point = a - origin, color = from, uv = new Vector2(l, bottom), masks = masks };
            verts[count++] = new Vertex { point = b - origin, color = from, uv = new Vector2(l, top), masks = masks };
            verts[count++] = new Vertex { point = c - origin, color = to, uv = new Vector2(r, top), masks = masks };
            verts[count++] = new Vertex { point = d - origin, color = to, uv = new Vector2(r, bottom), masks = masks };
        }

        // 12-12 (QT, precision round): Feather and light cells are padded at packing time. 建议
        internal static float HalfSpan(Brush shape) => shape is Brush.Haze or Brush.Ring or Brush.Halo ? .58f : .5f;

        // 12-12 (QS, review round 10): Keep the rolled extent used for the lift identical to the rendered size.
        internal void Stamp(Brush shape, Vector3 centre, Vector3 across, Vector3 up, Color ink, bool air = false)
        {
            float half = HalfSpan(shape);
            across *= half; up *= half;
            Strip(shape, centre - across - up, centre - across + up, centre + across + up, centre + across - up, ink, ink, air: air);
        }
    }
}
