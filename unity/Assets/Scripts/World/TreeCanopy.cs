// Ghibli-style crowns for the trees (owner 11-28: the Tripo trees' leaves "一看就穿帮"). The trunk and branches stay the
// Tripo model's (Antigravity cuts the leaves off in Blender: tools/blender/split_tree.py → <key>_trunk); the crown grows here
// from the clumps where the old leaves were (Resources/Trees/<key>_canopy.json: centres and radii in the model's own space).
// Every clump gets painted leaf-clump cards (Shaders/LingmuLeaves: billboards, alpha cut, a 2×2 atlas) scattered over its
// surface, more on top and on the outside, a few inside to close the gaps. The normal of each card is the crown's, so the
// whole crown takes the light like one soft mass. One mesh per tree kind, shared by every tree of that kind.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public static class TreeCanopy
    {
        [System.Serializable] public class Clump { public float[] c; public float r; }
        [System.Serializable] public class Spec { public string key; public float height; public Clump[] clusters; public string texture; }

        static readonly Dictionary<string, (Mesh mesh, Material mat)> built = new Dictionary<string, (Mesh, Material)>();

        public static Spec Load(string key)
        {
            var ta = Resources.Load<TextAsset>("Trees/" + key + "_canopy");
            return ta ? JsonUtility.FromJson<Spec>(ta.text) : null;
        }

        // The round tree (and the bush) in a scene or placed at runtime: every mesh of the original Tripo model becomes the trunk
        // without leaves (ModelLibrary "tree_trunk", the same mesh space) or, for the bush, is hidden; the crown grows in that
        // mesh's space. Called by Foliage.Apply, which reaches every tree; a second call does nothing.
        public static void Upgrade(GameObject root, string kind)
        {
            if (!root || (kind != "tree" && kind != "bush" && kind != "pine")) return;
            var lib = ModelLibrary.Get; var orig = lib ? lib.Find(kind)?.model : null;
            if (!orig || Load(kind) == null) return;
            var originals = new HashSet<Mesh>();
            foreach (var f in orig.GetComponentsInChildren<MeshFilter>(true)) if (f.sharedMesh) originals.Add(f.sharedMesh);
            var trunkKey = kind == "tree" ? "tree_trunk" : kind == "pine" ? "pine_trunk" : null;
            var trunk = trunkKey != null && lib.Find(trunkKey)?.model is GameObject t ? t.GetComponentInChildren<MeshFilter>(true) : null;
            var srcNode = orig.GetComponentInChildren<MeshFilter>(true); var importTurn = srcNode ? srcNode.transform.localRotation : Quaternion.identity;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh || !originals.Contains(mf.sharedMesh) || mf.transform.Find("crown")) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (trunk)
                {
                    mf.sharedMesh = trunk.sharedMesh;
                    if (mr) mr.sharedMaterials = trunk.GetComponent<MeshRenderer>().sharedMaterials;
                }
                else if (kind != "bush") continue;   // no trunk model: keep the old tree whole rather than a crown without a trunk
                else if (mr) mr.enabled = false;
                Grow(mf.gameObject, kind, importTurn);
            }
        }

        // the crown as a child of the placed trunk model (so it takes the model's fit scale and turn)
        public static GameObject Grow(GameObject model, string key, Quaternion importTurn = default)
        {
            var spec = Load(key); if (spec == null || spec.clusters == null || spec.clusters.Length == 0) return null;
            if (!built.TryGetValue(key, out var b) || !b.mesh)
            {
                var tex = Resources.Load<Texture2D>("Trees/" + (!string.IsNullOrEmpty(spec.texture) ? spec.texture : key == "bush" ? "leaves_bush" : key == "pine" ? "leaves_pine" : "leaves_broad"));
                var tpl = Resources.Load<Material>("Materials/Leaves");   // keeps Shaders/LingmuLeaves in the build
                if (!tpl) return null;
                var mat = new Material(tpl) { name = key + " crown", enableInstancing = true };
                if (tex) mat.SetTexture("_BaseMap", tex);
                if (key == "pine")   // a deeper, bluer green than the round trees, still warm on the sunlit side
                {
                    mat.SetColor("_LitColor", new Color(.58f, .78f, .42f)); mat.SetColor("_MidColor", new Color(.32f, .56f, .36f));
                    mat.SetColor("_ShadeColor", new Color(.18f, .37f, .31f)); mat.SetColor("_DeepColor", new Color(.11f, .23f, .21f));
                }
                b = (Build(spec, key.GetHashCode()), mat); built[key] = b;
            }
            var go = new GameObject("crown");
            go.transform.SetParent(model.transform, false);
            // the clumps are upright (Y up) from the mesh node's origin; a Tripo mesh node carries its import turn (90° about X,
            // a Z-up mesh), so undo that turn only: the placed yaw and the fit scale stay
            go.transform.localRotation = importTurn == default ? Quaternion.identity : Quaternion.Inverse(importTurn);
            go.AddComponent<MeshFilter>().sharedMesh = b.mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = b.mat;
            r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true;
            return go;
        }

        // cards over every clump: positions on (and a little inside) the sphere, more on the upper and outer side
        public static Mesh Build(Spec spec, int seed)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            var crownCentre = Vector3.zero; float total = 0;
            foreach (var k in spec.clusters) { var c = new Vector3(k.c[0], k.c[1], k.c[2]); crownCentre += c * k.r; total += k.r; }
            crownCentre /= Mathf.Max(1e-4f, total);
            float crownR = 0; foreach (var k in spec.clusters) crownR = Mathf.Max(crownR, (new Vector3(k.c[0], k.c[1], k.c[2]) - crownCentre).magnitude + k.r);

            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var corner = new List<Vector2>();
            var col = new List<Color>(); var tri = new List<int>();
            // a pine's tiers widen towards the ground and narrow to a point: spread each tier out from the trunk by its height
            float lowY = float.MaxValue, highY = float.MinValue;
            foreach (var k in spec.clusters) { lowY = Mathf.Min(lowY, k.c[1]); highY = Mathf.Max(highY, k.c[1]); }
            if (spec.key == "pine")
            {
                // the trunk's tip (88 % of the height) stood out above the top tier: a small clump on it closes the point
                var top = System.Array.Find(spec.clusters, k => k.c[1] >= highY);
                var tip = new Clump { c = new[] { top.c[0] * .3f, Mathf.Max(highY + .08f, spec.height * .86f), top.c[2] * .3f }, r = .12f };
                spec.clusters = new List<Clump>(spec.clusters) { tip }.ToArray();
                highY = tip.c[1];
            }
            foreach (var k in spec.clusters)
            {
                var c = new Vector3(k.c[0], k.c[1], k.c[2]);
                if (spec.key == "pine")
                {
                    float up = Mathf.InverseLerp(lowY, highY, c.y), spread = Mathf.Lerp(1.55f, .55f, up);
                    c = new Vector3(c.x * spread, c.y, c.z * spread);
                    k.r *= Mathf.Lerp(1.15f, .75f, up);
                }
                // ~30 big cards on a clump of 0.17 (the round tree's), more on bigger clumps; each card about as wide as the clump
                // itself, so the painted clumps overlap into one soft mass (first try with radius-sized cards read as loose blobs)
                int n = Mathf.Clamp(Mathf.RoundToInt((spec.key == "pine" ? 54 : 30) * (k.r / .17f) * (k.r / .17f)), 14, 72);   // pines: denser, the trunk showed through (54 since the 11-29 review, M-10)
                for (int i = 0; i < n; i++)
                {
                    // a direction biased up and away from the crown's centre (where the light and the eye are); a pine instead
                    // hangs its sprays round the outer, lower edge of each tier, so the crown reads as stacked skirts with
                    // a little air between them, not one round mass (first render: an oval bush)
                    var d = Random(rnd);
                    if (spec.key == "pine")
                    {
                        float a = R() * Mathf.PI * 2;
                        d = new Vector3(Mathf.Cos(a), -.45f + .65f * R(), Mathf.Sin(a)).normalized;
                    }
                    var outward = (c - crownCentre).sqrMagnitude > 1e-4f ? (c - crownCentre).normalized : Vector3.up;
                    if (spec.key != "pine" && Vector3.Dot(d, Vector3.up) < -.35f && R() < .6f) d = Vector3.Reflect(d, Vector3.up);
                    if (spec.key != "pine" && Vector3.Dot(d, outward) < 0 && R() < .5f) d = Vector3.Reflect(d, outward);
                    bool pine = spec.key == "pine";
                    bool inner = R() < (pine ? .3f : .18f);
                    // 12-05 (WP-2D): tuck wide cards into the crown so they don't look detached up close.
                    var p = c + d * k.r * (inner ? .3f + .3f * R() : pine ? .78f + .25f * R() : .55f + .25f * R());
                    if (!pine)
                    {
                        var offset = p - crownCentre;
                        float radius = offset.magnitude, limit = .92f * crownR;
                        if (radius > limit) p = crownCentre + offset * (limit / radius);
                    }
                    // the crown's normal: the clump's own, leaned towards the whole crown's (one soft mass)
                    var n0 = Vector3.Lerp(d, (p - crownCentre).normalized, .55f).normalized;
                    float open = Mathf.Clamp01((p - crownCentre).magnitude / Mathf.Max(.01f, crownR)) * (inner ? .4f : 1);
                    float size = k.r * (spec.key == "bush" ? 1.5f : pine ? 1.7f : 2.1f) * (.8f + .45f * R());
                    int cell = rnd.Next(4); var o = new Vector2(cell % 2, cell / 2) * .5f;
                    // pine needle sprays hang from a stem at the top: keep them upright; leaf clumps can turn any way
                    float roll = spec.key == "pine" ? (R() - .5f) * .5f : R() * Mathf.PI * 2; float cs = Mathf.Cos(roll), sn = Mathf.Sin(roll);
                    int b0 = pos.Count;
                    for (int q = 0; q < 4; q++)
                    {
                        var u = new Vector2(q == 1 || q == 2 ? 1 : 0, q >= 2 ? 1 : 0);
                        var off = (u - new Vector2(.5f, .5f)) * size;
                        pos.Add(p); nrm.Add(n0); uv.Add(o + u * .5f);
                        corner.Add(new Vector2(off.x * cs - off.y * sn, off.x * sn + off.y * cs));
                        col.Add(new Color(open, R(), 0, 1));
                    }
                    tri.Add(b0); tri.Add(b0 + 2); tri.Add(b0 + 1); tri.Add(b0); tri.Add(b0 + 3); tri.Add(b0 + 2);
                }
            }
            var m = new Mesh { name = spec.key + " crown", indexFormat = pos.Count > 60000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(pos); m.SetNormals(nrm); m.SetUVs(0, uv); m.SetUVs(1, corner); m.SetColors(col); m.SetTriangles(tri, 0);
            // the cards open in the shader, so the mesh's own bounds would hold only their centres: grow them by the largest card
            var bounds = new Bounds(pos.Count > 0 ? pos[0] : crownCentre, Vector3.zero);
            foreach (var q in pos) bounds.Encapsulate(q);
            float pad = 0; foreach (var cr in corner) pad = Mathf.Max(pad, cr.magnitude);
            bounds.Expand(pad * 2 + .1f);
            m.bounds = bounds;
            return m;
        }

        static Vector3 Random(System.Random rnd)
        {
            float z = (float)rnd.NextDouble() * 2 - 1, a = (float)rnd.NextDouble() * Mathf.PI * 2, s = Mathf.Sqrt(1 - z * z);
            return new Vector3(s * Mathf.Cos(a), z, s * Mathf.Sin(a));
        }
    }
}
