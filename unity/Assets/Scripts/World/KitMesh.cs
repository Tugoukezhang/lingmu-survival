// 2026-12-23 (Claude, owner: "贴图质量和各个模型的精细度……"): the prop kit. tools/kit models each piece in Python and writes
// Resources/Kit/<name>.bytes: faces with real bevels, painted corners and baked occlusion. This reads them and hangs them on the two
// shared materials (Shaders/KitPaint): solid parts, and cut-out cards for leaves, flowers and blades.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public static class KitMesh
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Corner { public Vector3 pos; public sbyte nx, ny, nz, sway; public Color32 paint; public Vector2 uv; }   // Unity lays colours before coordinates
        internal static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position), new(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4), new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2)
        };
        static readonly Dictionary<string, Mesh> made = new();
        static Material solid, cards, soil, crops, leaves;

        public static Material Solid => solid ? solid : solid = Paint("kit solid", "Kit/sheet", false);
        public static Material Cards => cards ? cards : cards = Paint("kit cards", "Kit/cuts", true);
        public static Material Soil => soil ? soil : soil = Paint("kit soil", "Kit/soil", false);      // soil_*: tilled earth
        public static Material Crops => crops ? crops : crops = Paint("kit crops", "Kit/crops", true);  // crop_*: leaves, flowers and fruit of the field
        // crown_*: the leaf umbrellas of the trees (tools/kit/trees.py). A crown leans as one in the gusts, its own leaves throw no hard shade on
        // it, and no two trees have quite the same green.
        public static Material Leaves
        {
            get
            {
                if (leaves) return leaves;
                leaves = Paint("kit leaves", "Kit/leaves", true);
                leaves.SetFloat("_Crown", 1); leaves.SetFloat("_Opens", 1); leaves.SetFloat("_Sway", .05f); leaves.SetFloat("_Form", .30f); return leaves;
            }
        }
        // tree_*: trunks. They open in front of the hero together with their crowns.
        static Material trunks;
        static Material Trunks { get { if (!trunks) { trunks = Paint("kit trunks", "Kit/sheet", false); trunks.SetFloat("_Opens", 1); } return trunks; } }
        static Material Faces(string piece) => piece.StartsWith("soil_") ? Soil : piece.StartsWith("tree_") ? Trunks : Solid;
        static Material Cuts(string piece) => piece.StartsWith("crop_") ? Crops : piece.StartsWith("crown_") ? Leaves : Cards;

        static Material Paint(string name, string sheet, bool cut)
        {
            var m = new Material(Resources.Load<Shader>("Shaders/KitPaint")) { name = name };
            m.SetTexture("_BaseMap", Resources.Load<Texture2D>(sheet));
            if (!cut) return m;
            m.EnableKeyword("_CUT"); m.SetFloat("_Cut", 1); m.SetFloat("_Cull", 0); m.SetFloat("_Mask", 1); m.SetFloat("_Form", .55f);
            m.renderQueue = (int)RenderQueue.AlphaTest;
            return m;
        }

        // The lamp of the town (lamp_0): where its glass hangs, and the material that glows (the same for all lanterns made of kit pieces).
        public static readonly Vector3 LampGlass = new Vector3(.315f, 1.335f, 0);
        static Material lit;
        public static Material Lit
        {
            get
            {
                if (lit) return lit;
                lit = new Material(Resources.Load<Material>("Materials/LitEmissive")) { name = "kit lantern glass", hideFlags = HideFlags.DontSave };
                lit.SetColor("_BaseColor", new Color(1, .86f, .57f)); lit.SetColor("_EmissionColor", new Color(.72f, .42f, .16f)); return lit;
            }
        }
        // Window panes (the ship's portholes, the houses): painted glass by day, lamplight behind it at night.
        static Material glass;
        public static Material Glass
        {
            get
            {
                if (glass) return glass;
                glass = Paint("kit glass", "Kit/sheet", false); glass.SetColor("_Pane", new Color(1.12f, .74f, .30f, .94f)); return glass;
            }
        }
        public static bool Has(string piece) => made.ContainsKey(piece) || Resources.Load<TextAsset>("Kit/" + piece);

        // One piece as it lies in its file: corners, then the triangles of the solid parts (the first `solid` indices) and of the cards.
        internal static bool Read(string piece, out Corner[] corners, out ushort[] index, out int faces, out Bounds box)
        {
            corners = null; index = null; faces = 0; box = default;
            var file = Resources.Load<TextAsset>("Kit/" + piece);
            if (!file) { Debug.LogError("[Kit] no piece " + piece); return false; }
            var data = file.bytes; int n = BitConverter.ToInt32(data, 4), a = BitConverter.ToInt32(data, 8), b = BitConverter.ToInt32(data, 12);
            Vector3 V(int at) => new(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8));
            Vector3 mid = V(16), half = V(28);
            corners = new Corner[n]; int p = 40;
            for (int i = 0; i < n; i++, p += 18)
            {
                float S(int k) => BitConverter.ToInt16(data, p + 2 * k) / 32767f;
                corners[i] = new Corner
                {
                    pos = mid + new Vector3(S(0) * half.x, S(1) * half.y, S(2) * half.z),
                    nx = (sbyte)data[p + 6], ny = (sbyte)data[p + 7], nz = (sbyte)data[p + 8], sway = (sbyte)data[p + 9],
                    uv = new Vector2(BitConverter.ToUInt16(data, p + 10), BitConverter.ToUInt16(data, p + 12)) * (4f / 65535),
                    paint = new Color32(data[p + 14], data[p + 15], data[p + 16], data[p + 17])
                };
            }
            index = new ushort[a + b]; Buffer.BlockCopy(data, p, index, 0, 2 * (a + b));
            faces = a; box = new Bounds(mid, half * 2); Resources.UnloadAsset(file);
            return true;
        }

        // First the solid faces, then the cards, one submesh each; a piece made of leaves alone has a single one.
        internal static Mesh Make(string name, Corner[] corners, int count, ushort[] index, int faces, Bounds box, bool readable = false)
        {
            var mesh = new Mesh { name = name }; int all = index.Length;
            mesh.SetVertexBufferParams(count, Layout); mesh.SetVertexBufferData(corners, 0, 0, count, 0, MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetIndexBufferParams(all, IndexFormat.UInt16); mesh.SetIndexBufferData(index, 0, 0, all);
            bool both = faces > 0 && faces < all; mesh.subMeshCount = both ? 2 : 1; mesh.bounds = box;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, both ? faces : all) { bounds = box, vertexCount = count });
            if (both) mesh.SetSubMesh(1, new SubMeshDescriptor(faces, all - faces) { bounds = box, vertexCount = count });
            if (!readable) mesh.UploadMeshData(true);
            return mesh;
        }

        // readable: someone will look at the vertices later (the arena fits its shadows to them)
        public static Mesh Get(string piece, bool readable = false)
        {
            if (made.TryGetValue(piece, out var mesh) && mesh && (mesh.isReadable || !readable)) return mesh;
            if (!Read(piece, out var corners, out var index, out int faces, out var box)) return null;
            leafy[piece] = faces == 0;
            return made[piece] = Make("kit " + piece, corners, corners.Length, index, faces, box, readable);
        }

        // Several pieces as one mesh and one or two draws (a frame of logs, a bed of flowers). Every matrix is a turn, a place and an even size.
        public static MeshRenderer Weld(GameObject g, params (string piece, Matrix4x4 at)[] parts)
        {
            var corners = new List<Corner>(); var solids = new List<ushort>(); var leaves = new List<ushort>(); var box = new Bounds(); bool any = false;
            foreach (var (piece, at) in parts)
            {
                if (!Read(piece, out var c, out var t, out int faces, out _)) continue;
                int first = corners.Count; if (first + c.Length > 65000) { Debug.LogError("[Kit] too much in one weld: " + g.name); break; }
                for (int i = 0; i < c.Length; i++)
                {
                    var v = c[i]; v.pos = at.MultiplyPoint3x4(v.pos);
                    var n = at.MultiplyVector(new Vector3(v.nx, v.ny, v.nz)).normalized * 127; v.nx = (sbyte)n.x; v.ny = (sbyte)n.y; v.nz = (sbyte)n.z;
                    corners.Add(v); if (any) box.Encapsulate(v.pos); else { box = new Bounds(v.pos, Vector3.zero); any = true; }
                }
                for (int i = 0; i < t.Length; i++) (i < faces ? solids : leaves).Add((ushort)(first + t[i]));
            }
            int solidCount = solids.Count; solids.AddRange(leaves);
            var mesh = Make("kit weld " + g.name, corners.ToArray(), corners.Count, solids.ToArray(), solidCount, box); g.AddComponent<OwnMesh>().mesh = mesh;
            return Hang(g, mesh, Solid, Cards, solidCount == 0);
        }
        static MeshRenderer Hang(GameObject g, Mesh mesh, Material faces, Material cuts, bool leavesOnly)
        {
            (g.TryGetComponent<MeshFilter>(out var f) ? f : g.AddComponent<MeshFilter>()).sharedMesh = mesh;
            var r = g.TryGetComponent<MeshRenderer>(out var old) ? old : g.AddComponent<MeshRenderer>();
            r.sharedMaterials = mesh && mesh.subMeshCount > 1 ? new[] { faces, cuts } : new[] { leavesOnly ? cuts : faces };
            return r;
        }
        static readonly Dictionary<string, bool> leafy = new();
        // Only a twin with the same parts will do: the materials stay where they are.
        static Mesh Twin(string piece, Mesh mesh)
        {
            if (!Has(piece + "_far")) return null;
            var light = Get(piece + "_far"); return light && light.subMeshCount == mesh.subMeshCount ? light : null;
        }
        // A welded mesh belongs to its object and leaves with it.
        internal sealed class OwnMesh : MonoBehaviour { public Mesh mesh; void OnDestroy() { if (mesh) Destroy(mesh); } }

        // Dress an object in a piece: its mesh and the shared materials.
        public static MeshRenderer Dress(GameObject g, string piece, bool readable = false)
        {
            var mesh = Get(piece, readable); var view = Hang(g, mesh, Faces(piece), Cuts(piece), leafy.TryGetValue(piece, out bool only) && only);
            // 12-25 (Claude): heavy pieces have a light twin for the distance (KitDetail)
            var light = !readable && mesh && Application.isPlaying ? Twin(piece, mesh) : null; g.TryGetComponent<KitDetail.KitTwin>(out var twin);
            if (light || twin) (twin ? twin : g.AddComponent<KitDetail.KitTwin>()).Set(g.GetComponent<MeshFilter>(), view, mesh, light);
            return view;
        }

        public static GameObject Place(string piece, Transform parent, Vector3 at, float yaw = 0, float size = 1, string name = null)
        {
            var g = new GameObject(name ?? piece); g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0)); g.transform.localScale = Vector3.one * size;
            Dress(g, piece); return g;
        }
    }
}
