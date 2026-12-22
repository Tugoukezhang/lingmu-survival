// The models a scene can create while playing (expedition islands are made from a seed, so their trees, chests and
// wild pets are placed at runtime). Filled by the editor (LingmuScenes.UpdateLibrary) from Assets/Art; lives in
// Resources so it is in every build. Place() puts a model on the ground at a given size, like the scene builders do.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    [CreateAssetMenu(menuName = "Lingmu/Model Library")]
    public class ModelLibrary : ScriptableObject
    {
        [System.Serializable] public class Entry { public string key; public GameObject model; public RuntimeAnimatorController animator; public float yaw; public Texture2D eyesClosed; public Mesh lod1; public Material lod1Material; }   // yaw: turn so the model faces +Z; eyesClosed: texture for blinking
        public List<Entry> entries = new List<Entry>();

        static ModelLibrary lib;
        public static ModelLibrary Get => lib ? lib : lib = Resources.Load<ModelLibrary>("ModelLibrary");

        public Entry Find(string key) => entries.Find(e => e.key == key);
        public static bool HasModel(string key) => Get && Get.Find(key)?.model;

        // a model standing on the ground at `at`, its height (or width) `size` metres, turned by `yaw` on top of its import turn
        public static GameObject Place(string key, Transform parent, Vector3 at, float size, bool fitHeight, float yaw) =>
            Place(key, parent, at, size, fitHeight, yaw, blink: true);

        // 12-22 (Claude): a pet is sized by its body, `body` metres for one unit of its model (PetClips.Body). Fitted by their
        // bounds the grown forms, with their manes and crests, came out no bigger than the young, and no paw kept its pace.
        public static GameObject PlacePet(string key, Transform parent, Vector3 at, float body, float yaw) =>
            Place(key, parent, at, body, true, yaw, blink: true, fit: false);

        internal static GameObject Place(string key, Transform parent, Vector3 at, float size, bool fitHeight, float yaw, bool blink, bool fit = true)
        {
            var e = Get ? Get.Find(key) : null;
            if (e == null || !e.model) { var miss = new GameObject("missing " + key); miss.transform.SetParent(parent, false); miss.transform.position = at; return miss; }
            var g = Instantiate(e.model, parent);
            g.name = key;
            // 12-12 (QR, review round 9): Swap only the thorn's wire-like mesh and paint before fitting or attaching its shadow.
            // 12-12 (QT, precision round): Keep the fitted tile plane when assigning the shared thorn paint.
            if (key == "thorn") DressThorn(g, at.y);
            g.transform.rotation = Quaternion.Euler(0, yaw + e.yaw, 0) * e.model.transform.rotation;
            var b = Bounds(g);
            float now = !fit ? 1 : fitHeight ? b.size.y : Mathf.Max(b.size.x, b.size.z);
            g.transform.localScale = e.model.transform.localScale * (size / Mathf.Max(now, 1e-4f));
            b = Bounds(g);
            float sink = key == "tree" ? -0.052f * size : 0f;   // sink the round tree's Tripo root disc just below the turf
            bool character = key.StartsWith("pet_") || key.StartsWith("npc_") || key is "boss_guardian" or "hero" or "player";
            float bottom = e.animator && character ? Lowest(g, b.min.y) : b.min.y;
            g.transform.position += new Vector3(at.x - b.center.x, at.y - bottom + sink, at.z - b.center.z);
            if (e.animator) { var an = g.GetComponentInChildren<Animator>(); if (an) { an.runtimeAnimatorController = e.animator; an.applyRootMotion = false; } }
            if (e.lod1) AddFarMesh(g, e.lod1, e.lod1Material);   // before the toon materials, so the far mesh gets the same copies
            Foliage.Apply(g, Foliage.KindOf(key));   // trees and bushes sway in the wind
            if (key.StartsWith("pet_") && e.animator) SpringBones.Add(g);   // ears, tails and fur swing after the body (Tripo rigs)
            if (character) Toon.Apply(g, key);
            if (character) Fur.Apply(g, key);   // 12-06: fur shells on the furry pets and the boss, before blinking copies the materials
            if (blink && e.eyesClosed) Blink.Add(g, e.eyesClosed);   // after the toon materials: blinking swaps copies of them
            // 12-12 (QT, precision round): Houses placed from the library need the same fitted foot as the baked street houses.
            if (key.StartsWith("bld_")) OutdoorFixture.Attach(g, OutdoorFixture.Surface.Windows);
            if (e.animator && character) { ContactShadow.Add(g); GroundContact.Add(g); }   // soft darkening where it stands, feet on the real ground
            else if (!e.animator && key != "airship" && !key.StartsWith("tool_") && at.y > -0.2f) ContactShadow.AddStatic(g, key == "tree" || key == "pine" ? 0.36f : 0.85f);
            return g;
        }

        // 12-12 (QR, review round 9): Warm the thorn tips and widen the stem shading to describe the curves. 建议
        static Mesh thornMesh;
        static Material thornPaint;
        static readonly Color32[] ThornColors = {
            new Color32(107, 61, 63, 255), new Color32(188, 120, 96, 255),
            new Color32(85, 46, 67, 255), new Color32(201, 123, 102, 255),
            new Color32(78, 109, 73, 255), new Color32(174, 184, 107, 255),
            new Color32(98, 56, 65, 255), new Color32(162, 93, 84, 255)
        };

        // 12-12 (QR, review round 9): Keep C42's hierarchy and renderer. The stone role needs no per-instance foot or size.
        // 12-12 (QT, precision round): Expedition thorns share a level tile plane and a single material.
        static void DressThorn(GameObject root, float groundY)
        {
            var part = root.GetComponentInChildren<MeshFilter>();
            if (!part || !part.sharedMesh || !part.TryGetComponent<MeshRenderer>(out var body)) return;
            if (!thornPaint)
            {
                var shader = Resources.Load<Shader>("Shaders/OutdoorSurface");
                if (!shader) return;
                // 12-12 (QR, review round 9): Bilinear shade-to-sun pairs keep the outdoor light without a new shader or mip bleed. 建议
                var ramp = new Texture2D(2, 4, TextureFormat.RGBA32, false) { name = "thorn paint", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                ramp.SetPixels32(ThornColors); ramp.Apply(false, true);
                thornPaint = new Material(shader) { name = "thorn" };
                thornPaint.SetTexture("_BaseMap", ramp);
                thornPaint.SetFloat("_Role", (float)OutdoorFixture.Surface.Stone);
                // 12-12 (QT, precision round): Use the prop contact band without changing the hand-painted ramp. 建议
                thornPaint.SetVector("_Foot", new Vector4(0, groundY, 0, 1));
            }
            if (!thornMesh)
            {
                var parent = root.transform.parent;
                var toMesh = Quaternion.Inverse(part.transform.rotation) * (parent ? parent.rotation : Quaternion.identity);
                thornMesh = MakeThorn(part.sharedMesh.bounds, toMesh);
            }
            part.sharedMesh = thornMesh;
            body.sharedMaterial = thornPaint;
        }

        // 12-12 (QR, review round 9): Spend eight sides on the long curves and six on small details to stay under the phone budget. 建议
        static Mesh MakeThorn(Bounds source, Quaternion toMesh)
        {
            var v = new List<Vector3>(); var normals = new List<Vector3>(); var uv = new List<Vector2>();
            var colors = new List<Color32>(); var tri = new List<int>();
            int Sides(int row) => row == 0 || row == 3 ? 8 : 6;

            // 12-12 (QR, review round 9): Paint the round volume into UV0 for Outdoor Surface, including the end domes. 建议
            void Vertex(Vector3 p, Vector3 normal, int row, float light)
            {
                float t = Mathf.Clamp01(light + (row == 0 || row == 3 ? .44f * normal.y : 0));
                v.Add(toMesh * p); normals.Add(toMesh * normal);
                colors.Add(Color32.Lerp(ThornColors[2 * row], ThornColors[2 * row + 1], t));
                uv.Add(new Vector2(.25f + .5f * t, (row + .5f) / 4));
            }
            void Tri(int a, int b, int c) { tri.Add(a); tri.Add(b); tri.Add(c); }

            // 12-12 (QR, review round 9): Use radial normals shared around and along the tube. Triangle area used to bias the light at bends. 建议
            void Ring(Vector3 p, Vector3 u, Vector3 w, float radius, int row, float light, bool first = false, float slope = 0)
            {
                int start = v.Count, sides = Sides(row);
                var axis = Vector3.Cross(u, w).normalized;
                var normalW = w / w.sqrMagnitude;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * (2 * Mathf.PI / sides), x = Mathf.Cos(a), y = Mathf.Sin(a);
                    var normal = (u * x + normalW * y + axis * slope).normalized;
                    Vertex(p + (u * x + w * y) * radius, normal, row, light + (row == 1 || row == 2 ? .12f * normal.y : 0));
                    if (first) continue;
                    int j = start + i, k = start + (i + 1) % sides;
                    Tri(j - sides, k - sides, j); Tri(j, k - sides, k);
                }
            }

            // 12-12 (QR, review round 9): Carry the shoulder normals towards the two poles without splitting the rim.
            void Ends(int first, int row, Vector3 from, Vector3 n0, float low, Vector3 to, Vector3 n1, float high)
            {
                int sides = Sides(row), tip = v.Count, last = tip - sides;
                Vertex(to, n1, row, high); Vertex(from, n0, row, low);
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    Tri(tip, last + i, last + j); Tri(tip + 1, first + j, first + i);
                }
            }

            // 12-12 (QR, review round 9): Follow the same tangent at each joint for the vine and its leaning thorns. 建议
            Vector3 Tangent(Vector3[] path, int i) =>
                (path[Mathf.Min(path.Length - 1, i + 1)] - path[Mathf.Max(0, i - 1)]).normalized;

            // 12-12 (QR, review round 9): Round each end with a sloped shoulder and carry the shading through the bend. 建议
            void Vine(Vector3[] path, float radius, int row)
            {
                int first = v.Count, last = path.Length - 1;
                var side = Vector3.right;
                var head = -Tangent(path, 0); var tail = Tangent(path, last);
                float shoulder = .7f * radius;
                float Light(Vector3 p) => .21f + .0043f * p.y;
                for (int i = 0; i <= last; i++)
                {
                    var p = path[i]; var axis = Tangent(path, i);
                    var across = Vector3.Cross(axis, side).normalized;
                    side = Vector3.Cross(across, axis);
                    if (i == 0) Ring(p + head * shoulder, side, across, shoulder, row, Light(p), true, -1);
                    Ring(p, side, across, radius, row, Light(p));
                    if (i == last) Ring(p + tail * shoulder, side, across, shoulder, row, Light(p), slope: 1);
                }
                Ends(first, row, path[0] + head * radius, head, Light(path[0]), path[last] + tail * radius, tail, Light(path[last]));
            }

            // 12-12 (QR, review round 9): Tilt each thorn along its stem, keeping the root buried and the warm tip blunt. 建议
            void Bud(Vector3[] path, int i, Vector3 direction, bool leaf = false)
            {
                int first = v.Count, row = leaf ? 2 : 1;
                var p = path[i]; var d = direction.normalized;
                if (!leaf)
                {
                    var tangent = Tangent(path, i);
                    float lean = Mathf.Sign(Vector3.Dot(d, tangent)) * .39f;
                    d = (Vector3.ProjectOnPlane(d, tangent).normalized + tangent * lean).normalized;
                }
                var u = Vector3.Cross(d, Vector3.up).normalized;
                var w = Vector3.Cross(d, u) * (leaf ? .39f : 1f);
                if (leaf)
                {
                    Ring(p + d * 7, u, w, 4.3f, row, .11f, true, -.4f);
                    Ring(p + d * 23.5f, u, w, 9.8f, row, .35f);
                    Ring(p + d * 34, u, w, 6.4f, row, .8f, slope: .6f);
                }
                else
                {
                    // 12-12 (QR, review round 9): Straight taper to a quarter-radius rim replaces the berry-like middle bulge. 建议
                    Ring(p + d * 6.5f, u, w, 9.6f, row, 0, true, .25f);
                    Ring(p + d * 29, u, w, 2.4f, row, .8f, slope: .67f);
                }
                Ends(first, row, p + d * 3.5f, -d, 0, p + d * (leaf ? 40 : 30), d, 1);
            }

            // 12-12 (QR, review round 9): Along, up, across in cm. Place extra rings on the two exposed crests. 建议
            Vector3 P(float along, float up, float across) => new Vector3(across, up, along);
            var left = new[] { P(-96,13,1.5f), P(-93,30.5f,11), P(-89,45,14.5f), P(-79,55,17), P(-66.5f,59,18),
                P(-54,56.5f,19), P(-42,47.5f,18.5f), P(-23.5f,26.5f,13), P(0,14,0), P(21,20,-14), P(39,39,-16), P(55,51,-13), P(73,49,-8) };
            Vine(left, 12, 0);
            Bud(left, 1, P(-1,34,90)); Bud(left, 4, P(-24,100,12)); Bud(left, 7, P(15,40,100));

            // 12-12 (QR, review round 9): Ease the forward arch over the lower braid so the large silhouette stays round. 建议
            var arch = new[] { P(-79,24,-7), P(-58,18,-12), P(-37,31,-14), P(-26,50,-9), P(-16.5f,64,-2),
                P(-5.5f,70.5f,5.5f), P(6.5f,71,12), P(18.5f,65.7f,17), P(29,54,19), P(40.5f,33,19.8f), P(59,16,13), P(79,13,4), P(99.5f,24,-10.5f) };
            Vine(arch, 13.4f, 0);
            Bud(arch, 3, P(-80,45,-55)); Bud(arch, 6, P(38,100,12)); Bud(arch, 9, P(57,45,100));

            // 12-12 (QR, review round 9): Keep the buried strand short and put its bend where it emerges from the turf. 建议
            var foot = new[] { P(-102.5f,33,-7), P(-96,22,-14), P(-88,14,-14), P(-78,10.5f,-5.5f), P(-63,10.5f,6),
                P(-45,18,9), P(-25,35,14), P(-5,42.5f,19), P(12,39,19), P(25,24,11), P(43,11.4f,-1) };
            Vine(foot, 10.8f, 3);
            Bud(foot, 2, P(57,36,-74)); Bud(foot, 5, P(-24,27,100)); Bud(foot, 7, P(-10,63,100));

            // 12-12 (QR, review round 9): Round the return loop and keep the leaf roots on their original stems. 建议
            var right = new[] { P(-29,30.5f,-10.5f), P(0,33,-16), P(28,49,-18), P(40,59,-9.5f), P(61,62,3),
                P(79,57,13), P(91,47.5f,17.5f), P(96.5f,35,18), P(94,23.5f,15.5f), P(87,15.5f,12.5f), P(73,12,4) };
            Vine(right, 11.4f, 3);
            Bud(right, 2, P(78,46,-83)); Bud(right, 4, P(46,100,-10)); Bud(right, 6, P(98,43,37));
            Bud(left, 3, P(-75,63,-56), true); Bud(arch, 5, P(-66,80,23), true); Bud(right, 5, P(42,80,-50), true);

            // 12-12 (QR, review round 9): Inverse-scale the radial normals when fitting C42's bounds so the light follows the fitted surface.
            var box = new Bounds(v[0], Vector3.zero);
            foreach (var p in v) box.Encapsulate(p);
            var scale = new Vector3(source.size.x / box.size.x, source.size.y / box.size.y, source.size.z / box.size.z);
            var inverse = new Vector3(1 / scale.x, 1 / scale.y, 1 / scale.z);
            for (int i = 0; i < v.Count; i++)
            {
                v[i] = source.center + Vector3.Scale(v[i] - box.center, scale);
                normals[i] = Vector3.Scale(normals[i], inverse).normalized;
            }
            var mesh = new Mesh { name = "thorn" };
            mesh.SetVertices(v); mesh.SetNormals(normals); mesh.SetColors(colors); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            return mesh;
        }

        // P13c 建议：宠物在屏幕上不到 7% 高时换 2,400 面的远景网格（42° 视角下约 18 米外，手机上约 50–60 像素高）。
        public const float FarSwitch = .07f;

        // The LOD1 mesh (SceneKit.Lod1) carries LOD0's bind poses and bone indices, so it rides the same bones and clips.
        static void AddFarMesh(GameObject g, Mesh far, Material paint)
        {
            var near = g.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (!near || !near.sharedMesh || near.sharedMesh.bindposes.Length != far.bindposes.Length) return;
            var go = new GameObject("far");
            go.transform.SetParent(near.transform.parent, false);
            go.transform.SetLocalPositionAndRotation(near.transform.localPosition, near.transform.localRotation);
            go.transform.localScale = near.transform.localScale;
            var r = go.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = far; r.bones = near.bones; r.rootBone = near.rootBone; r.sharedMaterials = paint ? new[] { paint } : near.sharedMaterials;
            r.localBounds = near.localBounds; r.updateWhenOffscreen = false; r.quality = SkinQuality.Bone2;
            r.shadowCastingMode = near.shadowCastingMode; r.receiveShadows = near.receiveShadows;
            var lod = g.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(FarSwitch, new Renderer[] { near }), new LOD(0, new Renderer[] { r }) });
            lod.RecalculateBounds();
        }

        // 12-07 (GPT review "the hero floats ~10 cm above his shadow"; the feet test measured 0.107 m): a skinned model's
        // renderer bounds reach below its soles, so a character stood on them hung in the air. Characters stand on their
        // lowest skinned vertex in the pose they are made in instead (a bake with scale is in the renderer's own space).
        static float Lowest(GameObject g, float fallback)
        {
            float low = float.MaxValue; var baked = new Mesh();
            foreach (var s in g.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!s.sharedMesh || s.name == "far") continue;
                s.BakeMesh(baked, true);
                var m = s.transform.localToWorldMatrix;
                foreach (var v in baked.vertices) low = Mathf.Min(low, m.MultiplyPoint3x4(v).y);
            }
            if (Application.isPlaying) Destroy(baked); else DestroyImmediate(baked);
            return low < float.MaxValue ? low : fallback;
        }

        // renderer bounds (cheap; good enough for fitting at runtime)
        public static Bounds Bounds(GameObject g)
        {
            bool any = false; var bb = new Bounds(g.transform.position, Vector3.zero);
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
                if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds);
            }
            return bb;
        }
    }
}
