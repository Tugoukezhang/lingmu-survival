// Ghibli-style crowns for the trees (owner 11-28: the Tripo trees' leaves "一看就穿帮"). The trunk and branches stay the
// Tripo model's (Antigravity cuts the leaves off in Blender: tools/blender/split_tree.py → <key>_trunk); the crown grows here
// from the clumps where the old leaves were (Resources/Trees/<key>_canopy.json: centres and radii in the model's own space).
// Every clump gets painted leaf-clump cards (Shaders/LingmuLeaves: billboards, alpha cut, a 2×2 atlas) scattered over its
// surface, more on top and on the outside, a few inside to close the gaps. The normal of each card is the crown's, so the
// whole crown takes the light like one soft mass. Broadleaf trees share meshes by silhouette and nearest path direction.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public static class TreeCanopy
    {
        [System.Serializable] public class Clump { public float[] c; public float r; }
        [System.Serializable] public class Spec { public string key; public float height; public Clump[] clusters; public string texture; }

        enum Form { Round, Leaning, Forked }

        static readonly Dictionary<string, Spec> specs = new Dictionary<string, Spec>();
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        static readonly Dictionary<(string, Form, int), Mesh> meshes = new Dictionary<(string, Form, int), Mesh>();

        // Ends of the seven main branches and the three short exposed twigs on T01_tree_trunk, in upright crown space.
        static readonly Vector3[] branchTips = {
            new Vector3(-.2733f, .4111f, -.0755f), new Vector3(.3496f, .4273f, -.2997f),
            new Vector3(-.1521f, .4448f, -.427f), new Vector3(.060f, .6828f, .2849f),
            // 12-12 (QR, review round 9): Centre the sixth cover between both ends of the cut T01 fork so it stays buried in wind. 建议
            new Vector3(-.2655f, .6767f, .1364f), new Vector3(.2413f, .5898f, -.2328f),
            new Vector3(-.0202f, .7398f, -.0079f)
        };
        static readonly Vector3[] twigTips = {
            new Vector3(-.0848f, .456f, -.1483f), new Vector3(.1973f, .4164f, -.2218f),
            new Vector3(.3089f, .4208f, -.3762f)
        };

        public static Spec Load(string key)
        {
            if (specs.TryGetValue(key, out var spec)) return spec;
            var ta = Resources.Load<TextAsset>("Trees/" + key + "_canopy");
            if (!ta) return null;
            return specs[key] = JsonUtility.FromJson<Spec>(ta.text);
        }

        // The round tree (and the bush) in a scene or placed at runtime: every mesh of the original Tripo model becomes the trunk
        // without leaves (ModelLibrary "tree_trunk", the same mesh space) or, for the bush, is hidden; the crown grows in that
        // mesh's space. A later scene pass can reuse the crown if a tree was placed before the terrain was ready.
        public static void Upgrade(GameObject root, string kind, IslandTerrain terrain = null)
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
                if (!mf.sharedMesh || (!originals.Contains(mf.sharedMesh) && (!trunk || mf.sharedMesh != trunk.sharedMesh))) continue;
                if (!trunk && kind != "bush") continue;
                if (!Grow(mf.gameObject, kind, importTurn, terrain)) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (trunk && mf.sharedMesh != trunk.sharedMesh)
                {
                    mf.sharedMesh = trunk.sharedMesh;
                    if (mr) mr.sharedMaterials = trunk.GetComponent<MeshRenderer>().sharedMaterials;
                }
                else if (!trunk && mr) mr.enabled = false;
            }
        }

        // the crown as a child of the placed trunk model (so it takes the model's fit scale and turn)
        public static GameObject Grow(GameObject model, string key, Quaternion importTurn = default, IslandTerrain terrain = null)
        {
            var spec = Load(key); if (spec == null || spec.clusters == null || spec.clusters.Length == 0) return null;
            if (!materials.TryGetValue(key, out var mat) || !mat)
            {
                var tex = Resources.Load<Texture2D>("Trees/" + (!string.IsNullOrEmpty(spec.texture) ? spec.texture : key == "bush" ? "leaves_bush" : key == "pine" ? "leaves_pine" : "leaves_broad"));
                var tpl = Resources.Load<Material>("Materials/Leaves");   // keeps Shaders/LingmuLeaves in the build
                if (!tpl) return null;
                mat = new Material(tpl) { name = key + " crown", enableInstancing = true };
                if (tex) mat.SetTexture("_BaseMap", tex);
                if (key == "pine")   // a deeper, bluer green than the round trees, still warm on the sunlit side
                {
                    mat.SetColor("_LitColor", new Color(.58f, .78f, .42f)); mat.SetColor("_MidColor", new Color(.32f, .56f, .36f));
                    mat.SetColor("_ShadeColor", new Color(.18f, .37f, .31f)); mat.SetColor("_DeepColor", new Color(.11f, .23f, .21f));
                }
                if (key == "bush")   // 12-07 建议: the default sunlit yellow washed the bed bushes out; the trees' calmer palette, greener
                {
                    // 12-12 (QR, review round 9): Only the bush material gets mound lighting and contact at its foot. 建议
                    mat.SetFloat("_Bush", 1);
                    // 12-07 night (Antigravity review 3: "the bush right in front of the lens is whitish and see-through"): seen
                    // from above a bush shows only its lit tops, and the painted sheet's light leaves lift them over 1, paler than
                    // the lawn. A bush is now a deeper mass than the turf it stands on, with a lighter top. 建议 (first try
                    // .60 .75 .36 / .38 .58 .28 still came out 163 181 127 against the lawn's 159 180 117: the sky light and the
                    // sheet's highlights lift it, so a clearly deeper, more saturated green)
                    mat.SetColor("_LitColor", new Color(.48f, .66f, .27f)); mat.SetColor("_MidColor", new Color(.30f, .50f, .22f));
                    mat.SetColor("_ShadeColor", new Color(.17f, .33f, .22f)); mat.SetColor("_DeepColor", new Color(.10f, .22f, .17f));
                }
                if (key == "tree")
                {
                    mat.SetColor("_LitColor", new Color(.80f, .86f, .49f));
                    // 12-05 (GPT prop review #2: "mint flecks against deep teal; at dusk the crowns become one dark wall"):
                    // the shade and the deep inside lean toward sage, so a crown keeps its volume without the speckle.
                    mat.SetColor("_ShadeColor", new Color(.30f, .46f, .34f));   // 建议
                    mat.SetColor("_DeepColor", new Color(.19f, .33f, .27f));    // 建议 (default .12 .26 .23)
                }
                materials[key] = mat;
            }

            // Undo the FBX mesh's X turn only. Path pruning uses the remaining placed yaw, just like the clump centres.
            var upright = importTurn == default ? Quaternion.identity : Quaternion.Inverse(importTurn);
            var form = Form.Round;
            int sector = -1;
            if (key == "tree")
            {
                var position = model.transform.position;
                var tile = IslandWalkMap.TileAt(position);
                int seed = terrain ? (terrain.shape?.seed ?? terrain.seed) : 0;
                unchecked
                {
                    uint hash = (uint)seed ^ (uint)tile.x * 0x8da6b343u ^ (uint)tile.y * 0xd8163841u;
                    hash ^= hash >> 16; hash *= 0x7feb352du; hash ^= hash >> 15;
                    form = (Form)(hash % 3);
                }
                var path = terrain ? terrain.DirectionToNearestPath(position) : Vector3.zero;
                var local = Quaternion.Inverse(model.transform.rotation * upright) * path;
                if (local.sqrMagnitude > .001f)
                    sector = Mathf.RoundToInt(Mathf.Atan2(local.z, local.x) / (Mathf.PI * .25f)) & 7;
            }
            var meshKey = (key, form, sector);
            if (!meshes.TryGetValue(meshKey, out var mesh) || !mesh)
            {
                float angle = sector * (Mathf.PI * .25f);
                var path = sector < 0 ? Vector3.zero : new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                mesh = Build(spec, key == "tree" ? 6181 + (int)form * 701 : key.GetHashCode(), form, path);
                meshes[meshKey] = mesh;
            }
            var existing = model.transform.Find("crown");
            if (existing)
            {
                var filter = existing.GetComponent<MeshFilter>();
                if (!filter) return null;
                if (filter.sharedMesh != mesh) filter.sharedMesh = mesh;
                return existing.gameObject;
            }
            var go = new GameObject("crown");
            go.transform.SetParent(model.transform, false);
            go.transform.localRotation = upright;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true;
            return go;
        }

        // cards over every clump: positions on (and a little inside) the sphere, more on the upper and outer side
        public static Mesh Build(Spec spec, int seed) => Build(spec, seed, Form.Round, Vector3.zero);

#if UNITY_ANDROID || UNITY_IOS
        const int PineCards = 36;   // 12-05 P13b (建议): pines were 2.2k triangles each, ~18 in a busy expedition view
#else
        const int PineCards = 54;
#endif
        const float CrownLean = .80f;   // 建议 (was .55)
        static Mesh Build(Spec spec, int seed, Form form, Vector3 path)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            bool pine = spec.key == "pine", broad = spec.key == "tree";
            // 12-07: Trees/leaves_bush is one whole painted bush, not a 2×2 sheet of clumps; read as four cells, every card
            // showed a quarter of it, a nearly solid square (the town's flower-bed bushes were pale square stacks)
            bool whole = spec.key == "bush" && string.IsNullOrEmpty(spec.texture);
            var clumps = new List<(Vector3 centre, float radius)>(spec.clusters.Length + twigTips.Length);
            float lowY = float.MaxValue, highY = float.MinValue;
            var top = Vector3.zero;
            foreach (var k in spec.clusters)
            {
                var c = new Vector3(k.c[0], k.c[1], k.c[2]);
                clumps.Add((c, k.r));
                lowY = Mathf.Min(lowY, c.y);
                if (c.y > highY) { highY = c.y; top = c; }
            }
            if (broad && form != Form.Round)
            {
                // Grow along the opposing upper limbs. Lower branches stay attached; the split has two raised shoulders.
                var limb = new Vector3(.8f, 0, -.6f);
                for (int i = 0; i < clumps.Count; ++i)
                {
                    var (c, radius) = clumps[i];
                    float up = Mathf.InverseLerp(lowY, highY, c.y);
                    if (form == Form.Leaning)
                    {
                        c += limb * (.23f * spec.height * up * up);
                        c.y += .045f * spec.height * up;
                    }
                    else if (form == Form.Forked)
                    {
                        float side = Mathf.Sign(Vector3.Dot(c, limb));
                        c += limb * (side * .205f * spec.height * up);
                        c.y += (side > 0 ? -.06f : .105f) * spec.height * up;
                        radius *= Mathf.Lerp(1, .81f, up);
                    }
                    clumps[i] = (c, radius);
                }
            }
            var crownCentre = Vector3.zero; float total = 0, crownR = 0;
            foreach (var (c, radius) in clumps) { crownCentre += c * radius; total += radius; }
            crownCentre /= Mathf.Max(.0001f, total);
            foreach (var (c, radius) in clumps) crownR = Mathf.Max(crownR, (c - crownCentre).magnitude + radius);
            if (pine)
            {
                highY = Mathf.Max(highY + .08f, spec.height * .86f);
                clumps.Add((new Vector3(top.x * .3f, highY, top.z * .3f), .12f));
            }
            if (broad)
                foreach (var tip in twigTips) clumps.Add((tip * spec.height, .062f * spec.height));
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var corner = new List<Vector2>();
            var col = new List<Color>(); var tri = new List<int>();
            for (int j = 0; j < clumps.Count; ++j)
            {
                var (c, radius) = clumps[j];
                bool twig = broad && j >= spec.clusters.Length;
                if (pine)
                {
                    float up = Mathf.InverseLerp(lowY, highY, c.y), spread = Mathf.Lerp(1.55f, .55f, up);
                    c = new Vector3(c.x * spread, c.y, c.z * spread);
                    radius *= Mathf.Lerp(1.15f, .75f, up);
                }
                // ~30 big cards on a clump of 0.17 (the round tree's), more on bigger clumps; each card about as wide as the clump
                // itself, so the painted clumps overlap into one soft mass (first try with radius-sized cards read as loose blobs)
                int n = twig ? 5 : Mathf.Clamp(Mathf.RoundToInt((pine ? PineCards : 30) * (radius / .17f) * (radius / .17f)), 14, 72);
                float pathSide = Vector3.Dot(new Vector3(c.x, 0, c.z).normalized, path);
                var stem = c; int stemCards = 0;
                if (broad && !twig)
                {
                    float opening = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.1f, .85f, pathSide));
                    n = Mathf.RoundToInt(n * (1 - .47f * opening));
                    radius *= 1 - .15f * opening;
                    // Keep this lobe on its original limb when the growing tip leans or forks.
                    var src = spec.clusters[j].c; var original = new Vector3(src[0], src[1], src[2]);
                    float nearest = float.MaxValue;
                    foreach (var tip in branchTips)
                    {
                        var end = tip * spec.height; float gap = (end - original).sqrMagnitude;
                        if (gap < nearest) { nearest = gap; stem = end; }
                    }
                    stemCards = Mathf.Min(n, Mathf.Clamp(Mathf.CeilToInt((c - stem).magnitude / Mathf.Max(.001f, .04f * spec.height)), 3, 9));
                }
                // 12-07 (GPT review "sky shows through the centres of crowns above bare angular forks: sprays of cut paper"):
                // a solid lobe inside each clump, behind the cards. It goes through the same card shader with no corner offset
                // (each vertex stays where it is) and a uv in the opaque middle of an atlas cell, so it takes the crown's light,
                // shade and wind; colour b marks it for the sightline cut (Shaders/LingmuLeaves CardCut).
                if ((broad || spec.key == "bush") && !twig) Lobe(c, radius * (broad ? .56f : .60f));   // 建议: first try .64 peeked out as smooth patches; bush .52 → .60 (12-07 night: the lawn showed through)
                for (int i = 0; i < n; i++)
                {
                    // a direction biased up and away from the crown's centre (where the light and the eye are); a pine instead
                    // hangs its sprays round the outer, lower edge of each tier, so the crown reads as stacked skirts with
                    // a little air between them, not one round mass (first render: an oval bush)
                    var d = Random(rnd);
                    if (pine)
                    {
                        float a = R() * Mathf.PI * 2;
                        d = new Vector3(Mathf.Cos(a), -.45f + .65f * R(), Mathf.Sin(a)).normalized;
                    }
                    var outward = (c - crownCentre).sqrMagnitude > 1e-4f ? (c - crownCentre).normalized : Vector3.up;
                    if (!pine && Vector3.Dot(d, Vector3.up) < -.35f && R() < .6f) d = Vector3.Reflect(d, Vector3.up);
                    if (!pine && Vector3.Dot(d, outward) < 0 && R() < .5f) d = Vector3.Reflect(d, outward);
                    bool inner = R() < (pine ? .3f : .18f);
                    // 12-05 (WP-2D): tuck wide cards into the crown so they don't look detached up close.
                    var p = c + d * radius * (inner ? .3f + .3f * R() : pine ? .78f + .25f * R() : .55f + .25f * R());
                    float alongStem = i < stemCards ? i / (float)stemCards : 0;
                    if (i < stemCards) p = Vector3.Lerp(stem, c, alongStem) + d * (.14f * radius * alongStem);
                    else if (twig) p = c + d * (i == 0 ? 0 : .42f * radius);
                    else if (!pine)
                    {
                        var offset = p - crownCentre;
                        float distance = offset.magnitude, limit = .92f * crownR;
                        if (distance > limit) p = crownCentre + offset * (limit / distance);
                    }
                    // the crown's normal: the clump's own, leaned towards the whole crown's (one soft mass). 12-07 night (GPT
                    // round 4 "pale scalloped clumps stack like paper; give each crown one broad top-to-underside shade ramp",
                    // Antigravity "spherical normals"): round crowns and bushes lean .80 to the crown, pines keep their tiers 建议
                    var n0 = Vector3.Lerp(d, (p - crownCentre).normalized, pine ? .55f : CrownLean).normalized;
                    // 12-12 (QR, review round 9): Use the final card centre to restrict the extra fill to the inner crown. 建议
                    float radial = Mathf.Clamp01((p - crownCentre).magnitude / Mathf.Max(.01f, crownR));
                    bool interior = broad && radial < .60f;
                    float open = radial * (inner ? .4f : 1);
                    if (broad) open *= (inner ? .66f : 1) * (1 - .19f * Mathf.Max(0, -pathSide));
                    float size = radius * (spec.key == "bush" ? 1.5f : pine ? 1.7f : 2.1f) * (.8f + .45f * R());
                    if (i < stemCards) size *= Mathf.Lerp(.52f, .98f, alongStem);
                    else if (twig) size *= 1.16f;
                    // 12-12 (QR, review round 9): Overlap the inner discs without changing the painted outline or random sequence. 建议
                    if (interior) size *= 1.15f;
                    int cell = rnd.Next(4);
                    if (broad && i == 0 && cell == 1) cell = 2;  // atlas cell 1 has a hole exactly over the twig end
                    var o = new Vector2(cell % 2, cell / 2) * .5f;
                    // pine needle sprays hang from a stem at the top: keep them upright; leaf clumps can turn any way
                    float roll = spec.key == "pine" ? (R() - .5f) * .5f : R() * Mathf.PI * 2; float cs = Mathf.Cos(roll), sn = Mathf.Sin(roll);
                    int b0 = pos.Count;
                    for (int q = 0; q < 4; q++)
                    {
                        var u = new Vector2(q == 1 || q == 2 ? 1 : 0, q >= 2 ? 1 : 0);
                        var off = (u - new Vector2(.5f, .5f)) * size;
                        pos.Add(p); nrm.Add(n0); uv.Add(whole ? u : o + u * .5f);
                        corner.Add(new Vector2(off.x * cs - off.y * sn, off.x * sn + off.y * cs));
                        // 12-12 (QR, review round 9): Alpha zero marks only inner cards for rim softening in both leaf shaders.
                        col.Add(new Color(open, R(), 0, interior ? 0 : 1));
                    }
                    tri.Add(b0); tri.Add(b0 + 2); tri.Add(b0 + 1); tri.Add(b0); tri.Add(b0 + 3); tri.Add(b0 + 2);
                }
            }
            // 12-12 (QR, review round 9): A flat card through a tip can expose the wood from either side. Bury the measured ends inside small solid leaf cores. 建议
            if (broad)
            {
                foreach (var tip in branchTips) Lobe(tip * spec.height, .045f * spec.height, 3, 5);
                foreach (var tip in twigTips) Lobe(tip * spec.height, .036f * spec.height, 3, 5);
            }
            void Lobe(Vector3 centre, float r, int rings = 5, int segs = 9)
            {
                int b0 = pos.Count;
                for (int y = 0; y <= rings; y++)
                    for (int x = 0; x <= segs; x++)
                    {
                        float lat = Mathf.PI * y / rings, lon = 2 * Mathf.PI * x / segs;
                        var d = new Vector3(Mathf.Sin(lat) * Mathf.Cos(lon), Mathf.Cos(lat), Mathf.Sin(lat) * Mathf.Sin(lon));
                        var p = centre + Vector3.Scale(d, new Vector3(r, r * .86f, r)) - Vector3.up * (.12f * r);
                        pos.Add(p);
                        nrm.Add(Vector3.Lerp(d, (p - crownCentre).normalized, CrownLean).normalized);
                        uv.Add(new Vector2(.25f, .25f)); corner.Add(Vector2.zero);
                        float open = .45f * Mathf.Clamp01((p - crownCentre).magnitude / Mathf.Max(.01f, crownR));
                        col.Add(new Color(open, (x * 7 + y * 3) % 10 / 10f, 1, 1));   // no draw from rnd: the cards keep their places
                    }
                for (int y = 0; y < rings; y++)
                    for (int x = 0; x < segs; x++)
                    {
                        int a = b0 + y * (segs + 1) + x, b = a + segs + 1;
                        // 12-12 (QR, review round 9): Skip the collapsed triangles at both poles to offset the new cores and bush shadow.
                        if (y > 0) { tri.Add(a); tri.Add(a + 1); tri.Add(b); }
                        if (y < rings - 1) { tri.Add(a + 1); tri.Add(b + 1); tri.Add(b); }
                    }
            }
            var m = new Mesh { name = spec.key + " crown", indexFormat = pos.Count > 60000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(pos); m.SetNormals(nrm); m.SetUVs(0, uv); m.SetUVs(1, corner); m.SetColors(col); m.SetTriangles(tri, 0);
            // 12-12 (QQ, GPT round 8 #2): Fill after both emitters so cards and solid lobes share one local lighting sphere. A negative radius marks pine tiers.
            var sphere = new Vector4(crownCentre.x, crownCentre.y, crownCentre.z, pine ? -crownR : crownR);
            // 12-12 (QR, review round 9): Fit bush lighting vertically from its planted pivot to its top, independent of the wider outer clusters. 建议
            if (spec.key == "bush") sphere.y = sphere.w = spec.height * .5f;
            var crownUV = new Vector4[pos.Count];
            for (int i = 0; i < crownUV.Length; ++i) crownUV[i] = sphere;
            m.SetUVs(2, crownUV);   // first free UV channel 2 建议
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
