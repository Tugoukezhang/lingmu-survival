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
        // 12-12 (QS, review round 10): Only stripped trunks use the bark projection. Keep intact model fallbacks separate.
        static readonly Dictionary<(Material, string, bool), Material> made = new Dictionary<(Material, string, bool), Material>();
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
            // 12-12 (QR, review round 9): Town beds bypass ModelLibrary. Use its footprint before hiding the original bush. 建议
            if (kind == "bush" && !root.GetComponent<ContactShadow>()) ContactShadow.AddStatic(root, .85f);
            TreeCanopy.Upgrade(root, kind, kind == "tree" ? terrain : null);
            if (!template) template = Resources.Load<Material>("Materials/Foliage");
            if (!template) return;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == "contact shadow" || r.name == "crown") continue;
                // 12-12 (QS, review round 10): Upgrade attaches its crown directly to the stripped mesh.
                bool trunk = (kind == "tree" || kind == "pine") && r.transform.Find("crown");
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (!src || src.shader == template.shader) continue;
                    // 12-12 (QS, review round 10): Share the painted material across all sizes of this trunk.
                    if (!made.TryGetValue((src, kind, trunk), out var m) || !m)
                    {
                        m = new Material(template) { name = src.name + " (wind)" };
                        var tex = src.HasProperty(BaseMap) ? src.GetTexture(BaseMap) : src.HasProperty(MainTex) ? src.GetTexture(MainTex) : null;
                        if (tex) { m.SetTexture(BaseMap, tex); if (src.HasProperty(BaseMap)) { m.SetTextureScale(BaseMap, src.GetTextureScale(BaseMap)); m.SetTextureOffset(BaseMap, src.GetTextureOffset(BaseMap)); } }
                        m.SetColor(BaseColor, src.HasProperty(BaseColor) ? src.GetColor(BaseColor) : src.HasProperty(Color) ? src.GetColor(Color) : UnityEngine.Color.white);
                        // 12-12 (QS, review round 10): Measure the stripped mesh along local up, independent of the first tree's fit or yaw. 建议
                        m.SetFloat("_Wind", k.wind); m.SetFloat("_Flutter", k.flutter); m.SetFloat("_WindSpeed", k.speed);
                        m.SetFloat("_CanopyAt", k.canopy); m.SetFloat("_Sphere", k.sphere);
                        m.enableInstancing = true;
                        if (trunk)
                        {
                            var up = r.transform.InverseTransformDirection(Vector3.up);
                            var bounds = r.localBounds;
                            float halfHeight = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z)));
                            m.SetFloat("_Height", Mathf.Max(.001f, 2 * halfHeight));
                            m.SetFloat("_Base", halfHeight - Vector3.Dot(bounds.center, up));
                            // 12-12 (QS, review round 10): Reuse the painted bark sheet and preserve the two original wood colours. 建议
                            var bark = Resources.Load<Texture2D>("Trees/bark");
                            m.SetTexture(BaseMap, bark ? bark : Texture2D.grayTexture);
                            m.SetColor("_BarkColor", kind == "tree" ? new Color32(146, 98, 53, 255) : new Color32(124, 70, 54, 255));
                            // 12-12 (QS, review round 10): Use the crown's phase, with no high-frequency motion on wood. 建议
                            m.SetFloat("_Wind", .036f); m.SetFloat("_WindSpeed", 1.25f); m.SetFloat("_Flutter", 0);
                            m.SetFloat("_BarkFlat", 1);
                        }
                        else
                        {
                            // 12-12 (QS, review round 10): Intact foliage retains world-space wind heights.
                            var b = r.bounds;
                            m.SetFloat("_Height", Mathf.Max(0.3f, b.size.y));
                            m.SetFloat("_Base", Mathf.Max(0, r.transform.position.y - b.min.y));
                        }
                        made[(src, kind, trunk)] = m;
                    }
                    mats[i] = m; changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }
    }
}
