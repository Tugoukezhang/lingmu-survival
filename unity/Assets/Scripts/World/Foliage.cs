// Trees and bushes sway in the wind (Shaders/LingmuFoliage.shader): their imported materials are swapped at runtime for
// the foliage material with the same texture. One material per source material and kind, shared by every copy, so the
// batching stays the same. Scene trees (built by the editor) are found by name when a scene starts; trees made while
// playing (expedition islands) are swapped by ModelLibrary.Place.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public static class Foliage
    {
        struct Kind { public float wind, flutter, speed, canopy, sphere; }   // canopy: centre of the crown as a share of the height (round shading)
        static readonly Dictionary<string, Kind> Kinds = new Dictionary<string, Kind>
        {
            // 11-23 (owner: "in daylight the leaves wobble, it looks strange"): the Tripo trees are one solid mesh, so the
            // per-vertex flutter made the whole crown wobble like jelly. Now a slow, gentle sway of the crown, almost no flutter
            { "tree", new Kind { wind = 0.055f, flutter = 0.004f, speed = 0.75f, canopy = 0.64f, sphere = 0.65f } },
            { "pine", new Kind { wind = 0.04f, flutter = 0.002f, speed = 0.7f, canopy = 0.5f, sphere = 0.45f } },
            { "bush", new Kind { wind = 0.025f, flutter = 0.004f, speed = 0.9f, canopy = 0.45f, sphere = 0.6f } },
            { "shrub", new Kind { wind = 0.03f, flutter = 0.005f, speed = 1.0f, canopy = 0.45f, sphere = 0.6f } },
        };
        // model names in the scenes (prefab instances) and the ModelLibrary keys
        static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            { "C38-C40_tree_round", "tree" }, { "tree", "tree" }, { "C39_tree_b", "pine" }, { "pine", "pine" },
            { "C41_bush", "bush" }, { "bush", "bush" }, { "C40_shrub_leafy", "shrub" }, { "shrub", "shrub" },
        };

        static Material template;
        static IslandTerrain terrain;
        // 12-12 (QT, precision round): Each species shares a single bark material across its wood and planted details.
        static readonly Dictionary<string, Material> barkMaterials = new Dictionary<string, Material>();
        static readonly Dictionary<(Material, string), Material> made = new Dictionary<(Material, string), Material>();
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap"), MainTex = Shader.PropertyToID("_MainTex"), BaseColor = Shader.PropertyToID("_BaseColor"), Color = Shader.PropertyToID("_Color");

        // 12-05 P14: every tree and pine, for the rustle of leaves near them (Area.Nearby). Felled trees are inactive.
        public static readonly List<Transform> Crowns = new List<Transform>();

        public static string KindOf(string name) => name != null && Names.TryGetValue(name, out var k) ? k : null;

        public static void ApplyScene()
        {
            // Felled home trees can already be inactive when Start runs. They use the same crown when they regrow.
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var kind = KindOf(t.name);
                if (kind != null) Apply(t.gameObject, kind);
            }
        }

        public static void Apply(GameObject root, string kind)
        {
            if (!root || kind == null || !Kinds.TryGetValue(kind, out var k)) return;
            if ((kind == "tree" || kind == "pine") && !Crowns.Contains(root.transform))
            {
                Crowns.RemoveAll(c => !c);
                Crowns.Add(root.transform);
            }
            if (kind == "tree" && (!terrain || terrain.gameObject.scene != root.scene))
            {
                terrain = null;
                foreach (var island in Object.FindObjectsByType<IslandTerrain>(FindObjectsSortMode.None))
                    if (island.gameObject.scene == root.scene) { terrain = island; break; }
            }
            if (kind is "bush" or "shrub" ? FromKit(root, kind) : TreeFromKit(root, kind == "pine")) return;
            // 12-12 (QR, review round 9): Town beds bypass ModelLibrary. Use its footprint before hiding the original bush. 建议
            if (kind == "bush" && !root.GetComponent<ContactShadow>()) ContactShadow.AddStatic(root, .85f);
            TreeCanopy.Upgrade(root, kind, kind == "tree" ? terrain : null);
            if (!template) template = Resources.Load<Material>("Materials/Foliage");
            if (!template) return;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == "contact shadow" || r.name == "crown") continue;
                // 12-12 (QT, precision round): Replace all imported slots with one planted mesh material, including on repeat visits. 建议
                if ((kind == "tree" || kind == "pine") && r.transform.Find("crown"))
                {
                    if (!barkMaterials.TryGetValue(kind, out var wood) || !wood)
                    {
                        wood = new Material(template) { name = kind + " bark", enableInstancing = true };
                        var bark = Resources.Load<Texture2D>("Trees/bark");
                        wood.SetTexture(BaseMap, bark ? bark : Texture2D.grayTexture);
                        wood.SetColor("_BarkColor", kind == "tree" ? new Color32(146, 98, 53, 255) : new Color32(124, 70, 54, 255));
                        wood.SetFloat("_BarkFlat", 1);
                        barkMaterials[kind] = wood;
                    }
                    if (r.sharedMaterial != wood) r.sharedMaterials = new[] { wood };
                    continue;
                }
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (!src || src.shader == template.shader) continue;
                    // 12-12 (QT, precision round): Only intact fallback meshes and shrubs reach this cache.
                    if (!made.TryGetValue((src, kind), out var m) || !m)
                    {
                        m = new Material(template) { name = src.name + " (wind)" };
                        var tex = src.HasProperty(BaseMap) ? src.GetTexture(BaseMap) : src.HasProperty(MainTex) ? src.GetTexture(MainTex) : null;
                        if (tex) { m.SetTexture(BaseMap, tex); if (src.HasProperty(BaseMap)) { m.SetTextureScale(BaseMap, src.GetTextureScale(BaseMap)); m.SetTextureOffset(BaseMap, src.GetTextureOffset(BaseMap)); } }
                        m.SetColor(BaseColor, src.HasProperty(BaseColor) ? src.GetColor(BaseColor) : src.HasProperty(Color) ? src.GetColor(Color) : UnityEngine.Color.white);
                        // 12-12 (QT, precision round): Intact foliage retains its world-space wind and canopy measurements.
                        m.SetFloat("_Wind", k.wind); m.SetFloat("_Flutter", k.flutter); m.SetFloat("_WindSpeed", k.speed);
                        m.SetFloat("_CanopyAt", k.canopy); m.SetFloat("_Sphere", k.sphere);
                        m.enableInstancing = true;
                        var b = r.bounds;
                        m.SetFloat("_Height", Mathf.Max(0.3f, b.size.y));
                        m.SetFloat("_Base", Mathf.Max(0, r.transform.position.y - b.min.y));
                        made[(src, kind)] = m;
                    }
                    mats[i] = m; changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        // 12-23 (Claude, owner: "各个模型的精细度……场景"): bushes come from the prop kit (tools/kit/plants.py). To gather from: berry bushes
        // (library "bush") and patches of tall flowering grass (library "shrub", the grass to mow). Planted in the scenes: hydrangeas, cream roses and
        // daisies. The imported model keeps its place, its size and its name, only its picture is replaced.
        static bool FromKit(GameObject root, string kind)
        {
            if (root.transform.Find("kit")) return true;
            string family = root.name.StartsWith("C4") ? "bush" : kind == "bush" ? "berry" : "glade";
            var box = new Bounds(); bool any = false;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == "contact shadow") continue;
                if (any) box.Encapsulate(r.bounds); else { box = r.bounds; any = true; }
            }
            var at = root.transform.position; int pick = Mathf.Abs(Mathf.FloorToInt(at.x * 7.3f) * 31 + Mathf.FloorToInt(at.z * 5.1f) * 17) % 3;
            if (!any || !KitMesh.Has(family + "_" + pick)) return false;
            if (kind == "bush" && !root.GetComponent<ContactShadow>()) ContactShadow.AddStatic(root, .85f);
            // berry and grass are placed by height, the garden's by width
            float size = family == "bush" ? Mathf.Max(box.size.x, box.size.z) / 1.06f : family == "berry" ? box.size.y / .97f : Mathf.Clamp(box.size.y / .62f, .74f, 1f);   // a patch of grass fills its tile, not the neighbour's
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) if (r.name != "contact shadow") r.enabled = false;
            var g = new GameObject("kit"); g.transform.SetParent(root.transform, false);
            g.transform.SetPositionAndRotation(new Vector3(box.center.x, box.min.y, box.center.z), Quaternion.Euler(0, (at.x * 97 + at.z * 61) % 360, 0));
            g.transform.localScale = Vector3.one * (size / Mathf.Max(1e-4f, Mathf.Abs(root.transform.lossyScale.x)));
            KitMesh.Dress(g, family + "_" + pick);
            return true;
        }

        // 12-23 (Claude, owner: "模型的精细度……场景"): the trees too (tools/kit/trees.py): a trunk on five toes with real boughs, and a crown of leaf
        // umbrellas in tiers. The crown is a child of its own, so that it can sway and so that it steps aside with its trunk (PropOcclusion).
        static bool TreeFromKit(GameObject root, bool pine)
        {
            if (root.transform.Find("kit")) return true;
            var at = root.transform.position; float tall = Mathf.Abs(root.transform.lossyScale.x);      // the imported trees are one unit high
            int pick = Mathf.Abs(Mathf.FloorToInt(at.x * 7.3f) * 31 + Mathf.FloorToInt(at.z * 5.1f) * 17) % (pine ? 2 : 3);
            string wood = (pine ? "pine_" : "tree_") + pick, leaves = (pine ? "crown_pine_" : "crown_") + pick;
            if (!KitMesh.Has(wood) || !KitMesh.Has(leaves)) return false;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) if (r.name != "contact shadow") { r.enabled = false; r.forceRenderingOff = true; }
            var g = new GameObject("kit"); g.transform.SetParent(root.transform, false);
            g.transform.SetPositionAndRotation(at + Vector3.up * (pine ? 0 : .052f * tall), Quaternion.Euler(0, (at.x * 97 + at.z * 61) % 360, 0));
            g.transform.localScale = Vector3.one / (pine ? 3.4f : 3);
            KitMesh.Dress(g, wood);
            var crown = new GameObject("crown"); crown.transform.SetParent(g.transform, false); KitMesh.Dress(crown, leaves);
            return true;
        }

        // 12-13 (QV, review round 11): Share the actual lower branch sockets with the broadleaf skirt. 建议
        internal const int LowBoughs = 3;
        internal static readonly Vector3 LowFork = new Vector3(.016f, .285f, -.065f);

        // 12-12 (QT, precision round): One shared renderer carries 310 wood triangles, the root tufts and a pair of mushrooms. 建议
        internal static Mesh BuildWood(bool pine, Quaternion upright, System.Func<int, Vector3> dome)
        {
            var points = new List<Vector3>(); var normals = new List<Vector3>();
            var colors = new List<Color>(); var uv = new List<Vector2>(); var indices = new List<int>();
            float ground = pine ? 0 : .052f;   // ModelLibrary and SceneKit sink the round tree by this fraction.
            var up = Vector3.up;
            void Vertex(Vector3 p, Vector3 n, Color paint)
            {
                points.Add(upright * p); normals.Add(upright * n);
                colors.Add(paint); uv.Add(new Vector2(0, p.y - ground));
            }
            void Tri(int a, int b, int c) { indices.Add(a); indices.Add(b); indices.Add(c); }

            // 12-12 (QT, precision round): Smooth rings follow the bend, tapering to a closed, rounded end even when the leaves disappear. 建议
            void Shoot(Vector3[] path, float[] widths, int sides, Color pigment, bool trunk = false)
            {
                var axis = (path[1] - path[0]).normalized;
                var u = Vector3.Cross(axis, Mathf.Abs(axis.z) < .9f ? Vector3.forward : Vector3.right).normalized;
                int last = path.Length - 1;
                for (int j = 0; j <= last; ++j)
                {
                    var span = path[Mathf.Min(j + 1, last)] - path[Mathf.Max(0, j - 1)];
                    axis = span.normalized;
                    var w = Vector3.Cross(axis, u).normalized;
                    u = Vector3.Cross(w, axis);
                    float slope = (widths[Mathf.Max(0, j - 1)] - widths[Mathf.Min(j + 1, last)]) / span.magnitude;
                    // 12-12 (QT, precision round): Shade the upper trunk by actual height and each lateral limb by distance along the bend. 建议
                    float along = trunk ? Mathf.InverseLerp(path[0].y, path[last].y, path[j].y) : (float)j / last;
                    if (pigment.r == 0) pigment.a = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(trunk ? .72f : .36f, 1, along));
                    int start = points.Count;
                    for (int k = 0; k < sides; ++k)
                    {
                        float a = k * (2 * Mathf.PI / sides);
                        var d = u * Mathf.Cos(a) + w * Mathf.Sin(a);
                        float flare = trunk && j < 2 && k % 2 == 0 ? 1.23f : 1;
                        Vertex(path[j] + d * (widths[j] * flare), (d + axis * slope).normalized, pigment);
                        if (j == 0) continue;
                        int v = start + k, next = start + (k + 1) % sides;
                        Tri(v - sides, next - sides, v); Tri(v, next - sides, next);
                    }
                }
                int tip = points.Count;
                Vertex(path[last] + axis * widths[last] * .72f, axis, pigment);
                for (int k = 0; k < sides; ++k) Tri(tip - sides + k, tip - sides + (k + 1) % sides, tip);
            }

            // 12-12 (QT, precision round): Flare below the turf and follow the six lower shoulders into their painted domes. 建议
            float girth = pine ? .76f : 1;
            var foot = up * ground;
            // 12-13 (QV, review round 11): Use the same joint as the notch without moving the pine. 建议
            var fork = pine ? new Vector3(.016f, .185f, 0) : LowFork;
            var neck = new Vector3(-.009f, pine ? .345f : .47f, -.014f);
            var leader = pine ? up * .84f : dome(7) - up * .072f;
            Shoot(new[] { foot - up * .035f, foot + up * .008f, foot + new Vector3(-.012f, .074f, -.014f),
                          fork, neck, Vector3.Lerp(neck, leader, .53f), leader },
                  // 12-12 (QT, precision round): Keep the visible trunk near a fifth of the broad crown's width. 建议
                  new[] { .148f * girth, .132f * girth, .108f * girth, .100f * girth, .070f * girth, .043f, .016f },
                  10, default, true);
            for (int j = 0; j < 6; ++j)
            {
                // 12-13 (QV, review round 11): Keep the low dome indices in sync with the branch paths. 建议
                bool low = j < (pine ? 4 : LowBoughs);
                var start = low ? fork : neck;
                // 12-12 (QT, precision round): Match the spread used by the pine's lower and middle tiers. 建议
                var end = dome(pine && !low ? 8 + (j - 4) * 2 : j);
                if (pine)
                {
                    float spread = low ? 1.55f : 1.18f;
                    end.x *= spread; end.z *= spread;
                }
                // Lift the low elbows and tuck the tips into the upper half of the same leaf clusters.
                else if (low) end.y += .066f;
                var bend = Vector3.Lerp(start, end, .62f);
                bend.y += pine ? -.047f : low ? .061f : -.068f;
                Shoot(new[] { start, bend, end }, new[] { .046f * girth, .031f * girth, .012f }, 6, default);
            }

            // 12-12 (QT, precision round): The placed tree's yaw varies the three little fans. Bury both sides of each blade. 建议
            for (int j = 0; j < 3; ++j)
            {
                float a = .62f + j * 2.1f;
                var outDir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var side = Vector3.Cross(up, outDir);
                var centre = foot + outDir * (.153f * girth) - up * .012f;
                for (int k = -2; k <= 2; ++k)
                {
                    var basePoint = centre + side * (.008f * k) + outDir * (.011f * (k & 1));
                    var edge = (side + outDir * (.5f * k)) * .012f;
                    var tip = basePoint + side * (.014f * k) + outDir * .021f + up * (.078f - .008f * Mathf.Abs(k));
                    var n = (up + outDir).normalized;
                    int v = points.Count;
                    var baseGreen = new Color32(79, 112, 59, 255);
                    Vertex(basePoint - edge, n, ((Color)baseGreen).linear);
                    Vertex(basePoint + edge, n, ((Color)baseGreen).linear);
                    Vertex(tip, n, ((Color)new Color32(165, 187, 88, 255)).linear);
                    Tri(v, v + 1, v + 2); Tri(v, v + 2, v + 1);
                }
            }

            // 12-12 (QT, precision round): Two different cap heights read as a single small group without prefabs or colliders. 建议
            void Mushroom(Vector3 p, float size)
            {
                var stem = up * size;
                Shoot(new[] { p - up * .012f, p + stem }, new[] { .30f * size, .21f * size }, 5, ((Color)new Color32(217, 184, 133, 255)).linear);
                Shoot(new[] { p + stem * .85f, p + stem * 1.13f, p + stem * 1.41f },
                      new[] { size * .62f, size * .74f, size * .42f }, 6, ((Color)new Color32(191, 113, 64, 255)).linear);
            }
            var patch = foot + new Vector3(.094f, 0, -.132f) * girth;
            Mushroom(patch, .045f);
            Mushroom(patch + new Vector3(.046f, 0, -.025f), .031f);
            var mesh = new Mesh { name = pine ? "pine trunk" : "tree trunk" };
            mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetColors(colors); mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            return mesh;
        }
    }
}
