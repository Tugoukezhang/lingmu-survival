// 12-12 (QT, precision round): Grow both the wood and the painted crown from the same fitted clumps.
// ModelLibrary still owns placement. The crown keeps its upright child and its own sightline material.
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
        // 12-13 (QU, review round 10): Match imported crowns by name, independent of the atlas sub-asset order.
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static string CrownName(string key, Form form, int sector) => key == "tree" ? $"{key} crown {(int)form} {sector}" : key + " crown";

        // 12-12 (QT, precision round): Pruning only thins the leaves. All path sectors share the same tapered wood.
        static readonly Dictionary<(string, Form), Mesh> trunks = new Dictionary<(string, Form), Mesh>();

        public static Spec Load(string key)
        {
            if (specs.TryGetValue(key, out var spec)) return spec;
            var ta = Resources.Load<TextAsset>("Trees/" + key + "_canopy");
            if (!ta) return null;
            return specs[key] = JsonUtility.FromJson<Spec>(ta.text);
        }

        // 12-12 (QT, precision round): Keep the original renderer and reapply safely after the terrain becomes available.
        public static void Upgrade(GameObject root, string kind, IslandTerrain terrain = null)
        {
            if (!root || (kind != "tree" && kind != "bush" && kind != "pine")) return;
            var lib = ModelLibrary.Get; var orig = lib ? lib.Find(kind)?.model : null;
            if (!orig || Load(kind) == null) return;
            var originals = new HashSet<Mesh>();
            foreach (var f in orig.GetComponentsInChildren<MeshFilter>(true)) if (f.sharedMesh) originals.Add(f.sharedMesh);
            var srcNode = orig.GetComponentInChildren<MeshFilter>(true); var importTurn = srcNode ? srcNode.transform.localRotation : Quaternion.identity;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                // 12-12 (QT, precision round): The previous stripped FBXs alone exceeded the wood budget. Reuse our mesh on a second pass.
                if (!mf.sharedMesh || (!originals.Contains(mf.sharedMesh) && !mf.transform.Find("crown"))) continue;
                if (!Grow(mf.gameObject, kind, importTurn, terrain)) continue;
                if (kind == "bush" && mf.TryGetComponent<MeshRenderer>(out var mr)) mr.enabled = false;
            }
        }

        // the crown as a child of the placed trunk model (so it takes the model's fit scale and turn)
        public static GameObject Grow(GameObject model, string key, Quaternion importTurn = default, IslandTerrain terrain = null)
        {
            var spec = Load(key); if (spec == null || spec.clusters == null || spec.clusters.Length == 0) return null;
            if (!materials.TryGetValue(key, out var mat) || !mat)
            {
                // 12-13 (QU, review round 10): Load the baked variants with the existing atlas, shared by near and far materials.
                string atlas = "Trees/" + (!string.IsNullOrEmpty(spec.texture) ? spec.texture : key == "bush" ? "leaves_bush" : key == "pine" ? "leaves_pine" : "leaves_broad");
                // Crown meshes and pruning sectors still come from their original bake.
                var tex = Resources.Load<Texture2D>(atlas == "Trees/leaves_broad" ? "Trees/SunCrown" : atlas);
                if (key == "tree" || key == "pine")
                    foreach (var baked in Resources.LoadAll<Mesh>(atlas))
                    {
                        // 12-13 (QU, review round 10): Immutable player meshes need no second CPU copy. Keep them readable for editor inspection.
                        if (!Application.isEditor && baked.isReadable) baked.UploadMeshData(true);
                        meshes[baked.name] = baked;
                    }
                var tpl = Resources.Load<Material>("Materials/Leaves");   // keeps Shaders/LingmuLeaves in the build
                if (!tpl) return null;
                mat = new Material(tpl) { name = key + " crown", enableInstancing = true };
                // 12-12 (QS, review round 10): Blend adjacent coverage-preserving mips as the camera pulls back.
                if (tex)
                {
                    if (key == "tree" || key == "pine") tex.filterMode = FilterMode.Trilinear;
                    mat.SetTexture("_BaseMap", tex);
                }
                // 12-12 (QT, precision round): Match the leaf importer cutoff and set a 2.8 second breeze. Tree colours now follow the live light. 建议
                if (key != "bush")
                {
                    mat.SetFloat("_Cutoff", .45f);
                    mat.SetFloat("_Wind", .035f);
                    mat.SetFloat("_WindSpeed", 2 * Mathf.PI / 2.8f);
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
            // 12-12 (QT, precision round): Bake the import turn into the wood so the existing mesh node and crown stay aligned.
            if (key != "bush" && model.TryGetComponent<MeshFilter>(out var wood))
            {
                if (!trunks.TryGetValue((key, form), out var trunk) || !trunk)
                    trunks[(key, form)] = trunk = Foliage.BuildWood(key == "pine", upright, i => Dome(spec.clusters[i], form).centre);
                if (wood.sharedMesh != trunk) wood.sharedMesh = trunk;
            }
            // 12-13 (QU, review round 10): Bushes and older imports can still generate one cached mesh on demand.
            var meshKey = CrownName(key, form, sector);
            if (!meshes.TryGetValue(meshKey, out var mesh) || !mesh)
                meshes[meshKey] = mesh = Variant(spec, form, sector);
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

        // 12-13 (QU, review round 10): Share the placement seeds and the path sector convention with the importer. 建议
        static Mesh Variant(Spec spec, Form form, int sector)
        {
            float angle = sector * (Mathf.PI * .25f);
            var path = sector < 0 ? Vector3.zero : new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            int seed = spec.key == "tree" ? 6181 + (int)form * 701 : spec.key == "pine" ? 4217 : spec.key.GetHashCode();
            var mesh = Build(spec, seed, form, path);
            mesh.name = CrownName(spec.key, form, sector);
            return mesh;
        }

        // 12-13 (QU, review round 10): Bake the unpruned form and all eight path sectors at texture import, never per frame. 建议
#if UNITY_EDITOR
        internal static void Bake(Spec spec, UnityEditor.AssetImporters.AssetImportContext context)
        {
            bool broad = spec.key == "tree";
            for (int f = 0; f <= (broad ? (int)Form.Forked : 0); ++f)
                for (int sector = -1; sector < (broad ? 8 : 0); ++sector)
                {
                    var mesh = Variant(spec, (Form)f, sector);
                    context.AddObjectToAsset(mesh.name, mesh);
                }
        }
#endif

        public static Mesh Build(Spec spec, int seed) => Build(spec, seed, Form.Round, Vector3.zero);

        // 12-12 (QT, precision round): Keep the shoulders over the branch ends even on the leaning and forked trees. 建议
        static (Vector3 centre, float radius) Dome(Clump k, Form form)
        {
            var c = new Vector3(k.c[0], k.c[1], k.c[2]);
            float r = k.r;
            if (form == Form.Round) return (c, r);
            var limb = new Vector3(.8f, 0, -.6f);
            float up = Mathf.InverseLerp(.4753f, .8882f, c.y);
            if (form == Form.Leaning) c += limb * (.15f * up * up) + Vector3.up * (.035f * up);
            else
            {
                float side = Mathf.Sign(Vector3.Dot(c, limb));
                c += limb * (side * .13f * up) + Vector3.up * ((side > 0 ? -.045f : .08f) * up);
                r *= 1 - .12f * up;
            }
            return (c, r);
        }

        const float CrownLean = .80f;   // 建议 (was .55)
        static Mesh Build(Spec spec, int seed, Form form, Vector3 path)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            bool pine = spec.key == "pine", broad = spec.key == "tree";
            // 12-07: Trees/leaves_bush is one whole painted bush, not a 2×2 sheet of clumps; read as four cells, every card
            // showed a quarter of it, a nearly solid square (the town's flower-bed bushes were pale square stacks)
            bool whole = spec.key == "bush" && string.IsNullOrEmpty(spec.texture);
            // 12-12 (QT, precision round): Only one inner fill is needed behind the authored domes. 建议
            var clumps = new List<(Vector3 centre, float radius)>(spec.clusters.Length + 1);
            float lowY = float.MaxValue, highY = float.MinValue;
            var top = Vector3.zero;
            foreach (var k in spec.clusters)
            {
                // 12-12 (QT, precision round): Match each bough's endpoint before fitting the shared lighting sphere.
                var (c, radius) = Dome(k, form);
                clumps.Add((c, radius));
                lowY = Mathf.Min(lowY, c.y);
                if (c.y > highY) { highY = c.y; top = c; }
            }
            var crownCentre = Vector3.zero; float total = 0, crownR = 0;
            foreach (var (c, radius) in clumps) { crownCentre += c * radius; total += radius; }
            crownCentre /= Mathf.Max(.0001f, total);
            foreach (var (c, radius) in clumps) crownR = Mathf.Max(crownR, (c - crownCentre).magnitude + radius);
            if (pine)
            {
                // 12-12 (QS, review round 10): Overlap the two highest sprays so the leader stays attached. 建议
                highY = Mathf.Max(highY + .035f, spec.height * .86f);
                clumps.Add((new Vector3(top.x * .3f, highY, top.z * .3f), .12f));
            }
            // 12-12 (QT, precision round): Close the gaps behind the fork without extra twig caps. 建议
            if (broad) clumps.Add((crownCentre - Vector3.up * (.053f * spec.height), .265f * spec.height));
            // 12-13 (QU, review round 10): Fit every neighbour before sampling overlaps, including path pruning and the tapered pine tiers. 建议
            var openings = broad ? new float[clumps.Count] : null;
            for (int j = 0; j < clumps.Count && (broad || pine); ++j)
            {
                var (c, r) = clumps[j];
                if (pine)
                {
                    float tier = Mathf.InverseLerp(lowY, highY, c.y);
                    float spread = Mathf.Lerp(1.55f, .55f, tier);
                    if (tier > .55f && j < clumps.Count - 2) spread *= .82f;
                    c.x *= spread; c.z *= spread;
                    r *= Mathf.Lerp(1.15f, .75f, tier);
                }
                else if (j < spec.clusters.Length)
                {
                    float side = Vector3.Dot(new Vector3(c.x, 0, c.z).normalized, path);
                    openings[j] = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.1f, .85f, side));
                    r *= 1 - .13f * openings[j];
                }
                clumps[j] = (c, r);
            }
            // 12-13 (QU, review round 10): The normal of an ellipsoid is proportional to (x/a², y/b², z/a²). Keep the legacy broadleaf offset length for SightlineLeaves. 建议
            float aspect = pine ? .64f : .86f;
            Vector3 Rounded(Vector3 original, Vector3 delta, float heightRatio)
            {
                delta.y /= heightRatio * heightRatio;
                var n = Vector3.Lerp(original.normalized, delta.normalized, .65f).normalized;
                return broad ? n * original.magnitude : n;
            }
            // 12-13 (QU, review round 10): Only the closest neighbouring dome darkens a seam. Exclude the broadleaf filler and bound compounded shade. 建议
            float Occlusion(int owner, Vector3 sample, float lower)
            {
                float nearest = 1.5f;
                for (int k = 0; k < (broad ? spec.clusters.Length : clumps.Count); ++k)
                {
                    if (k == owner) continue;
                    var (c, r) = clumps[k];
                    var d = sample - c;
                    d.y /= aspect;
                    nearest = Mathf.Min(nearest, d.sqrMagnitude / (r * r));
                }
                float overlap = nearest <= 1 ? Mathf.Lerp(.78f, .85f, nearest)
                    : Mathf.SmoothStep(.85f, 1, (nearest - 1) * 2);
                return Mathf.Max(.55f, overlap * (1 - .40f * lower));
            }
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var corner = new List<Vector2>();
            var col = new List<Color>(); var tri = new List<int>();
            for (int j = 0; j < clumps.Count; ++j)
            {
                var (c, radius) = clumps[j];
                // 12-12 (QT, precision round): Stagger the lower lip, shoulders and top of each dome, with fewer sprays toward a path. 建议
                if (broad)
                {
                    bool hub = j == clumps.Count - 1;
                    // 12-13 (QU, review round 10): The solid centre and its skirt sample the same neighbouring lobes. 建议
                    float open = openings[j];
                    Lobe(c, radius * (hub ? .78f : .70f), 5, 7, j);
                    float phase = R() * 2 * Mathf.PI;
                    for (int layer = 0; layer < 3; ++layer)
                    {
                        // 12-12 (QT, precision round): Spend the most cards on the drooping edge and stagger the sparser upper rings. 建议
                        int count = (hub ? 6 : 8) - layer * 2 - Mathf.RoundToInt(open);
                        float reach = layer == 0 ? .72f : layer == 1 ? .68f : .42f;
                        // 12-13 (QV, review round 11): Centre the missing pair over the low limb. Each form trades a left, even or right opening between boughs. 建议
                        bool rim = layer == 0 && !hub && j < Foliage.LowBoughs;
                        float start = phase;
                        if (rim)
                        {
                            var fork = Foliage.LowFork - c;
                            int bias = (j + (int)form) % 3 - 1;
                            start = Mathf.Atan2(fork.z, fork.x) + (.32f * bias - .5f) * 2 * Mathf.PI / count;
                        }
                        for (int i = 0; i < count; ++i)
                        {
                            // 12-13 (QV, review round 11): Stagger the flanks and lift their tips clear of the bend. 建议
                            float jitter = rim ? .42f * (R() - .5f) : .21f * R();
                            float angle = start + (i + .43f * layer + jitter) * 2 * Mathf.PI / count;
                            var d = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (reach + .11f * R());
                            d.y = -.40f + layer * .46f + .16f * (R() - .5f);
                            if (rim && (i == 2 || i == count - 1)) d.y += .20f;
                            var p = c + d * radius;
                            // 12-12 (QT, precision round): A full lower fan spans about four 12–18 cm lobes. Smaller shoulders limit overdraw. 建议
                            float width = (.55f + .12f * R()) * (layer == 0 ? 1 : layer == 1 ? .84f : .81f);
                            float sway = hub ? 0 : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, .76f, (p - crownCentre).magnitude / crownR));
                            // 12-13 (QV, review round 11): Even the omitted pair draws its roll, cell and ink so every higher spray keeps its exact seed. 建议
                            Card(p, p - c, width, (R() - .5f) * .56f, 0, sway, j, hub, rim ? i : -1);
                        }
                    }
                    continue;
                }
                bool leader = pine && j >= clumps.Count - 2;
                float tier = pine ? Mathf.InverseLerp(lowY, highY, c.y) : 0;
                // 12-13 (QU, review round 10): The pine spread is already included in the fitted occluders.
                // 12-12 (QT, precision round): Budget the twenty pine sprays together, retaining the silhouette at the lowest tiers. 建议
                int n = pine ? Mathf.RoundToInt(Mathf.Lerp(25, 12, tier)) :
                    Mathf.Clamp(Mathf.RoundToInt(30 * (radius / .17f) * (radius / .17f)), 14, 72);
                if (spec.key == "bush") Lobe(c, radius * .60f);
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
                    // 12-12 (QT, precision round): Only bushes still use the random round scatter. 建议
                    if (!pine && Vector3.Dot(d, Vector3.up) < -.35f && R() < .6f) d = Vector3.Reflect(d, Vector3.up);
                    if (!pine && Vector3.Dot(d, outward) < 0 && R() < .5f) d = Vector3.Reflect(d, outward);
                    bool inner = R() < (pine ? .3f : .18f);
                    // 12-12 (QT, precision round): Keep the original pine and bush shell radii. 建议
                    float jitter = R();
                    float shell = pine ? .78f + .25f * jitter : .55f + .25f * jitter;
                    var p = c + d * radius * (inner ? .3f + .3f * jitter : shell);
                    // 12-12 (QS, review round 10): Taper the pine leader toward its tip and pull loose upper tiers into the spine. 建议
                    if (leader)
                    {
                        float t = (i + .5f) / n;
                        p = c + d * (radius * (.25f + .52f * (1 - t)));
                        p.y = c.y + radius * (1.54f * t - 1.265f);
                    }
                    // 12-13 (QU, review round 10): The upper tier centre was pulled in above, so only compress its offsets here. 建议
                    else if (tier > .55f) { p.x = c.x + (p.x - c.x) * .82f; p.z = c.z + (p.z - c.z) * .82f; }
                    // 12-12 (QT, precision round): The bush keeps its old radial limit. 建议
                    if (!pine)
                    {
                        var offset = p - crownCentre;
                        float distance = offset.magnitude, limit = .92f * crownR;
                        if (distance > limit) p = crownCentre + offset * (limit / distance);
                    }
                    // 12-12 (QT, precision round): Keep the pine tiers full with wider sprays. Anchor the inner ones to the spine. 建议
                    var n0 = Vector3.Lerp(d, (p - crownCentre).normalized, pine ? .55f : CrownLean).normalized;
                    float radial = Mathf.Clamp01((p - crownCentre).magnitude / Mathf.Max(.01f, crownR));
                    float size = radius * (pine ? 2.15f : 1.5f) * (.8f + .45f * R());
                    if (leader) size *= 1.65f;
                    else if (tier > .65f) size *= 1.32f;
                    float weight = pine ? (inner ? 0 : Mathf.SmoothStep(0, 1, radial * 1.5f)) : 1;
                    // 12-12 (QT, precision round): Let the bush choose its atlas cell before rolling as in the original scatter. 建议
                    // 12-13 (QU, review round 10): The pine leader tapers to the sky, even when its wind weight is zero. 建议
                    Card(p, n0, size, pine ? (R() - .5f) * .5f : 0, radial * (inner ? .4f : 1), weight, j, inner && !leader);
                }
            }
            // 12-12 (QS, review round 10): Back the pine's needle skirts with a narrow spine so the trunk does not pierce the tiers. 建议
            if (pine)
            {
                Lobe(Vector3.up * (.425f * spec.height), .195f * spec.height, 3, 6);
                Lobe(Vector3.up * (.59f * spec.height), .17f * spec.height, 3, 6);
                Lobe(Vector3.up * (.735f * spec.height), .110f * spec.height, 3, 6);
                Lobe(Vector3.up * (.842f * spec.height), .053f * spec.height, 3, 6);
            }
            // 12-13 (QV, review round 11): Only the lowest broadleaf ring passes a slot to prune. 建议
            void Card(Vector3 p, Vector3 normal, float size, float roll, float open, float weight, int owner, bool inner, int rimSlot = -1)
            {
                int cell = rnd.Next(4), b0 = pos.Count;
                var o = new Vector2(cell % 2, cell / 2) * .5f;
                // 12-12 (QT, precision round): Preserve the bush random sequence when sharing the card emitter. 建议
                if (!broad && !pine) roll = R() * Mathf.PI * 2;
                float cs = Mathf.Cos(roll), sn = Mathf.Sin(roll), ink = R();
                // 12-13 (QV, review round 11): Leave two slots open and vary the remaining fans by ±25% with the same area compensation. 建议
                if (rimSlot == 0 || rimSlot == 1) return;
                float stretch = broad || pine ? (ink - .5f) * .30f : 0;
                if (rimSlot >= 0) stretch = Mathf.Clamp((ink - .5f) * .82f, -.25f, .25f);
                var (centre, radius) = clumps[owner];
                var tangent = Vector3.Cross(p - centre, Vector3.up).normalized;
                for (int q = 0; q < 4; q++)
                {
                    var u = new Vector2(q == 1 || q == 2 ? 1 : 0, q >= 2 ? 1 : 0);
                    // 12-12 (QT, precision round): Crop empty atlas margins in both geometry and UV to skip invisible fragments. 建议
                    if (broad) u = new Vector2(.035f + .93f * u.x, .115f + .77f * u.y);
                    var off = (u - new Vector2(.5f, .5f)) * size;
                    // 12-13 (QU, review round 10): Resolve metres at the typical planting scale. G carries AO, R remains the camera offset, B/A retain core/wind. 建议
                    off.x *= 1 - stretch; off.y *= 1 + stretch;
                    var cr = new Vector2(off.x * cs - off.y * sn, off.x * sn + off.y * cs);
                    pos.Add(p); uv.Add(whole ? u : o + u * .5f); corner.Add(cr);
                    if (broad || pine)
                    {
                        var sample = p + (tangent * cr.x + Vector3.up * cr.y) * (pine ? 1 / 3.6f : .38f);
                        var delta = sample - centre;
                        float lower = inner ? 1 : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.08f, -.40f, delta.y / radius));
                        nrm.Add(Rounded(normal, delta, aspect));
                        col.Add(new Color(open, Occlusion(owner, sample, lower), 0, weight));
                    }
                    else { nrm.Add(normal); col.Add(new Color(open, q > 0 ? R() : ink, 0, weight)); }
                }
                tri.Add(b0); tri.Add(b0 + 2); tri.Add(b0 + 1); tri.Add(b0); tri.Add(b0 + 3); tri.Add(b0 + 2);
            }
            // 12-13 (QU, review round 10): The pine spine has no outer spray of its own. 建议
            void Lobe(Vector3 centre, float r, int rings = 5, int segs = 9, int owner = -1)
            {
                int b0 = pos.Count;
                for (int y = 0; y <= rings; y++)
                    for (int x = 0; x <= segs; x++)
                    {
                        float lat = Mathf.PI * y / rings, lon = 2 * Mathf.PI * x / segs;
                        var d = new Vector3(Mathf.Sin(lat) * Mathf.Cos(lon), Mathf.Cos(lat), Mathf.Sin(lat) * Mathf.Sin(lon));
                        var p = centre + Vector3.Scale(d, new Vector3(r, r * .86f, r)) - Vector3.up * (.12f * r);
                        pos.Add(p);
                        // 12-13 (QU, review round 10): Match the core's actual ellipsoid and shade recesses without changing the bush scatter. 建议
                        var local = p - centre;
                        var original = broad ? local : Vector3.Lerp(d, (p - crownCentre).normalized, CrownLean).normalized;
                        nrm.Add(broad || pine ? Rounded(original, local + Vector3.up * (.12f * r), .86f) : original);
                        uv.Add(new Vector2(.25f, .25f)); corner.Add(Vector2.zero);
                        float open = .45f * Mathf.Clamp01((p - crownCentre).magnitude / Mathf.Max(.01f, crownR));
                        // 12-13 (QU, review round 10): Match exposed core shoulders to the adjacent cards so the pine spine does not form a flat dark strip. 建议
                        float lower = owner == spec.clusters.Length ? 1 : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.48f, -.62f, d.y));
                        float value = broad || pine ? Occlusion(owner, p, lower)
                            : (x * 7 + y * 3) % 10 / 10f;
                        col.Add(new Color(open, value, 1, spec.key == "bush" ? 1 : 0));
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
            // 12-12 (QT, precision round): Convert world-space cards and maximum wind to the smallest planted scale, including GaleArena. 建议
            if (broad || pine) bounds.Expand(2 * (pad + .09f) / (broad ? 1.55f : 2.89f));
            else bounds.Expand(pad * 2 + .1f);
            m.bounds = bounds;
            return m;
        }

        static Vector3 Random(System.Random rnd)
        {
            float z = (float)rnd.NextDouble() * 2 - 1, a = (float)rnd.NextDouble() * Mathf.PI * 2, s = Mathf.Sqrt(1 - z * z);
            return new Vector3(s * Mathf.Cos(a), z, s * Mathf.Sin(a));
        }
    }

    // 12-13 (QU, review round 10): Keep the offline meshes inside the two existing imports, with no new files or material slots. 建议
#if UNITY_EDITOR
    sealed class TreeCrownImport : UnityEditor.AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        void OnPostprocessTexture(Texture2D texture)
        {
            if (context == null) return;
            const string root = "Assets/Resources/Trees/";
            string key = assetPath == root + "leaves_broad.png" ? "tree" : assetPath == root + "leaves_pine.png" ? "pine" : null;
            if (key == null) return;
            string source = root + key + "_canopy.json";
            context.DependsOnSourceAsset(source);
            context.DependsOnSourceAsset("Assets/Scripts/World/TreeCanopy.cs");
            TreeCanopy.Bake(JsonUtility.FromJson<TreeCanopy.Spec>(System.IO.File.ReadAllText(source)), context);
        }
    }
#endif
}
