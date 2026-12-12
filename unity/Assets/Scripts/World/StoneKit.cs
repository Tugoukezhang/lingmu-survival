// 12-12 (QS, review round 10): Shared bevelled boulders and smaller bare stones use the repainted moss and rock washes in Art/Stone.
// 12-12 (QR, review round 9): Glowing crystals use broad bevelled caps to soften the silhouette without losing the facets.
// Twelve rock shapes and six crystal shapes are made once and shared. RockView builds one when a scene starts, so
// scenes saved in the editor only store the component.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public static class StoneKit
    {
        // 12-12 (QT, precision round): Share the same silhouettes, including the longer submerged foot on pond ore.
        static readonly Dictionary<(int, bool, int, bool), Mesh> rocks = new();
        static Material fieldStone, shoreStone, oreStone;
        static IslandTerrain bank;
        static readonly Dictionary<int, Mesh> shards = new Dictionary<int, Mesh>();
        static Material stone, crystal, crystalRare, crystalPool, crystalRarePool;
        static Texture2D poolGlowTex;
        static Color glowBase, glowRareBase;
        static readonly Color PoolCyan = new Color(0.32f, 0.84f, 0.96f), PoolPurple = new Color(0.68f, 0.48f, 1.0f);

        // crystals brighten as night falls (11-27 review: at night they were the dullest thing on the island);
        // the run works on copies of the two crystal materials, so the project assets never change
        public static void NightGlow(float dark)
        {
            if (crystal)
            {
                if (crystal.HasProperty("_NightGlow")) crystal.SetFloat("_NightGlow", dark);
                else crystal.SetColor("_EmissionColor", glowBase * (1 + 1.1f * dark));
            }
            if (crystalRare)
            {
                if (crystalRare.HasProperty("_NightGlow")) crystalRare.SetFloat("_NightGlow", dark);
                else crystalRare.SetColor("_EmissionColor", glowRareBase * (1 + 1.1f * dark));
            }
            float a = Mathf.Lerp(0.05f, 0.34f, Mathf.SmoothStep(0.05f, 0.85f, dark));
            if (crystalPool) crystalPool.SetColor("_BaseColor", new Color(PoolCyan.r, PoolCyan.g, PoolCyan.b, a));
            if (crystalRarePool) crystalRarePool.SetColor("_BaseColor", new Color(PoolPurple.r, PoolPurple.g, PoolPurple.b, a * 1.1f));
        }
        static Material Tpl(string n) => Resources.Load<Material>("Materials/" + n);
        // 12-12 (QT, precision round): A negative flag measures from each piece's pivot plus its planting depth in world metres. Keep Stone.mat intact. 建议
        static Material StoneTpl(float burial = 0)
        {
            var t = Tpl("Stone");
            var m = OutdoorFixture.Painted(t, OutdoorFixture.Surface.Stone, default);
            if (!m) return t;
            m.SetVector("_Foot", new Vector4(0, burial, 0, -1));
            return m;
        }

        // 12-12 (QT, precision round): The walk map levels dry resource tiles later. Sample only the permanent pond hollow, never the arena.
        static float BankOffset(Transform parent, Vector3 at)
        {
            if (!parent || parent.name != "Props") return 0;
            if (!bank || bank.gameObject.scene != parent.gameObject.scene)
                bank = Object.FindAnyObjectByType<IslandTerrain>();
            if (!bank || bank.gameObject.scene != parent.gameObject.scene || bank.WaterDepthAt(at.x, -at.z) <= 0) return 0;
            return bank.SurfaceHeightAt(at.x, -at.z) - at.y;
        }

        // An exposed shelf of bedrock, built into the cliff draw so it shares the strata, light and cloud fade.
        static readonly Vector2[] Shelf = { new Vector2(-.94f,-.48f), new Vector2(.36f,-.58f),
            new Vector2(.96f,-.18f), new Vector2(.72f,.57f), new Vector2(.18f,.96f),
            new Vector2(-.52f,.75f), new Vector2(-1f,.17f) };

        // 12-08 (QP, Antigravity round 8 #1: "hard flat facets on the cliff rock, a low-poly look"): the two shelves were 7-sided
        // prisms in three courses, so each side was one big flat plane. The outline's corners are cut once (Chaikin, 14 points)
        // and a shoulder course rounds the top edge into the sides; the shared vertices then shade as one rounded mass 建议
        static Vector2[] roundShelf;
        static Vector2[] RoundShelf()
        {
            if (roundShelf != null) return roundShelf;
            var pts = new Vector2[Shelf.Length * 2];
            for (int i = 0; i < Shelf.Length; i++)
            {
                Vector2 a = Shelf[i], b = Shelf[(i + 1) % Shelf.Length];
                pts[2 * i] = Vector2.Lerp(a, b, .25f); pts[2 * i + 1] = Vector2.Lerp(a, b, .75f);
            }
            return roundShelf = pts;
        }

        internal static void CliffOutcrop(List<Vector3> v, List<Vector2> uv, List<int> tri,
            Vector2 rim, Vector2 outward, float span, float reach, float depth, float skew)
        {
            var along = new Vector2(outward.y, -outward.x);
            var shelf = RoundShelf();
            int first = v.Count, n = shelf.Length;
            const int bands = 4;   // top, shoulder, belly, foot
            for (int band = 0; band < bands; ++band)
                for (int i = 0; i < n; ++i)
                {
                    var s = shelf[i];
                    float width = band == 0 ? .80f : band == 1 ? .95f : band == 2 ? 1 : .68f;
                    float course = band == 0 ? 0 : band == 1 ? .5f : band == 2 ? 1 : 2;   // the old course index, for the skew
                    float nose = s.y * reach * width - (band == 3 ? reach * .47f : 0);
                    var q = rim + along * (s.x * span * width + skew * (s.y + course * .14f)) + outward * nose;
                    // 12-07 (GPT + Antigravity review: "two flat ochre wedges cut up through the green lip"): the shelf's top
                    // stays at or just under the turf (it rose ~.2 m above it at the high corner), so the lip overlaps it. 建议
                    float top = -.11f + (.05f * s.x - .06f * s.y) * span;
                    float y = top - (band == 0 ? 0 : band == 1 ? .11f + s.y * .03f : band == 2 ? .32f + s.y * .10f : 1.08f - .19f * s.x) * depth;
                    v.Add(new Vector3(q.x, y, -q.y));
                    uv.Add(new Vector2(.41f + s.x * .34f + s.y * .17f, .75f - y + s.y * .16f));
                }
            // 12-12 (QS, review round 10): Split only the exposed shoulder. Bring it out before it drops, keeping the turf line, belly and buried half intact. 建议
            var shoulder = new int[n];
            for (int i = 0; i < n; ++i)
            {
                int a = first + i;
                shoulder[i] = a;
                if (shelf[i].y <= 0) continue;
                var p = Vector3.Lerp(v[a], v[a + n], .60f);
                p.y = Mathf.Lerp(v[a].y, v[a + n].y, .25f);
                shoulder[i] = v.Count;
                v.Add(p); uv.Add(Vector2.Lerp(uv[a], uv[a + n], .25f));
            }
            int foot = first + (bands - 1) * n;
            for (int i = 1; i < n - 1; ++i)
            {
                tri.AddRange(new[] { first, first + i, first + i + 1,
                    foot, foot + i + 1, foot + i });
            }
            for (int band = 0; band < bands - 1; ++band)
                for (int i = 0; i < n; ++i)
                {
                    // 12-12 (QS, review round 10): Close the ends of the extra strip with a single triangle wherever it meets the buried edge.
                    int j = (i + 1) % n, a = first + band * n + i, b = first + band * n + j;
                    int loA = a + n, loB = b + n;
                    if (band == 0)
                    {
                        if (a != shoulder[i]) tri.AddRange(new[] { a, shoulder[i], b });
                        if (b != shoulder[j]) tri.AddRange(new[] { b, shoulder[i], shoulder[j] });
                        a = shoulder[i]; b = shoulder[j];
                    }
                    tri.AddRange(new[] { a, loA, b, b, loA, loB });
                }
        }

        internal static void CliffRoot(List<Vector3> v, List<Vector2> uv, List<int> tri,
            Vector2 rim, Vector2 outward, float size, float curl)
        {
            var side = new Vector3(outward.y, 0, outward.x);
            var out3 = new Vector3(outward.x, 0, -outward.y);
            var at = new Vector3(rim.x, 0, -rim.y);
            Vector3 At(float across, float outboard, float y) =>
                at + size * (side * (across * curl) + out3 * outboard + Vector3.up * y);
            var spine = new[] { At(-.32f,-.46f,-.025f), At(-.17f,-.15f,.071f), At(.04f,.16f,.015f),
                At(.12f,.24f,-.28f), At(.025f,.21f,-.64f), At(.21f,.035f,-1.06f) };
            float[] radii = { .066f, .091f, .083f, .068f, .044f, .009f };
            const int sides = 5;
            int first = v.Count;
            for (int j = 0; j < spine.Length; ++j)
            {
                var d = (spine[Mathf.Min(j + 1, spine.Length - 1)] - spine[Mathf.Max(0, j - 1)]).normalized;
                var b = Vector3.Cross(d, side).normalized; var a = Vector3.Cross(b, d);
                for (int i = 0; i < sides; ++i)
                {
                    float angle = i * (2 * Mathf.PI / sides);
                    v.Add(spine[j] + (a * Mathf.Cos(angle) + b * Mathf.Sin(angle)) * (radii[j] * size));
                    uv.Add(new Vector2(.45f + .36f * Mathf.Cos(angle), -1f - j * .1f));
                    if (j == 0) continue;
                    int lo = first + (j - 1) * sides, k = (i + 1) % sides;
                    tri.AddRange(new[] { lo + i, lo + k, lo + k + sides, lo + i, lo + k + sides, lo + i + sides });
                }
            }
        }

        public static GameObject Rock(Transform parent, Vector3 at, int seed, float size = 0.9f)
        {
            if (!stone) stone = StoneTpl();
            // 12-12 (QT, precision round): Gale lowers the playable roots by five centimetres. Keep its shared moss copy and its own contact stamps. 建议
            bool arena = parent && parent.TryGetComponent<GaleArena>(out _);
            bool field = arena && Mathf.Approximately(parent.InverseTransformPoint(at).y, -.05f);
            if (field && !fieldStone) fieldStone = StoneTpl(.05f);
            var paint = field ? fieldStone : stone;
            var root = new GameObject("rock"); root.transform.SetParent(parent, false); root.transform.position = at;
            root.transform.rotation = Quaternion.Euler(0, (seed * 47) % 360, 0);
            var rnd = new System.Random(seed);
            // 12-12 (QT, precision round): Sink just the visible mesh on sloping banks. Keep the original seed stream, logical anchor and scales.
            Piece(root.transform, RockMesh(seed % 12), paint, Vector3.up * BankOffset(parent, at), size * (0.9f + (float)rnd.NextDouble() * 0.25f));
            int extra = seed % 3;                                  // a smaller stone or two at its foot
            for (int i = 0; i < extra; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2, d = size * (0.55f + (float)rnd.NextDouble() * 0.25f);
                // 12-12 (QT, precision round): Follow the bank at the satellite's own XZ, leaving all field offsets unchanged.
                var offset = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
                offset.y = BankOffset(parent, root.transform.TransformPoint(offset));
                Piece(root.transform, RockMesh((seed + 5 + i) % 12, true), paint, offset, size * (0.28f + (float)rnd.NextDouble() * 0.18f));
            }
            // 12-12 (QS, review round 10): Ground land clusters once. Gale already supplies field shadows and its floating islets have no ground.
            // 12-12 (QT, precision round): Never add a second field shadow.
            if (!arena) ContactShadow.AddStatic(root);
            return root;
        }

        // smooth river cobbles nestled along a pond shore (docs/22 #4: shore stones with the reeds, non-blocking)
        public static GameObject ShoreStones(Transform parent, Vector3 at, int seed)
        {
            // 12-12 (QT, precision round): Match the original four-centimetre inset in the AO calculation. 建议
            const float inset = .04f;
            if (!shoreStone) shoreStone = StoneTpl(inset);
            var root = new GameObject("shore stones"); root.transform.SetParent(parent, false); root.transform.position = at;
            root.transform.rotation = Quaternion.Euler(0, (seed * 37) % 360, 0);
            var rnd = new System.Random(seed);
            int count = 2 + seed % 3;
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.1f + (float)rnd.NextDouble() * 0.8f;
                float d = i == 0 ? 0f : 0.28f + (float)rnd.NextDouble() * 0.28f;
                float s = i == 0 ? 0.52f + (float)rnd.NextDouble() * 0.24f : 0.28f + (float)rnd.NextDouble() * 0.18f;
                var go = new GameObject("pebble"); go.transform.SetParent(root.transform, false);
                // 12-12 (QT, precision round): A bank can drop sharply over a single cobble. Fit each centre to its own patch of sand.
                var offset = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
                offset.y = BankOffset(parent, root.transform.TransformPoint(offset)) - inset;
                go.transform.localPosition = offset;
                go.transform.localRotation = Quaternion.Euler((float)rnd.NextDouble() * 10f - 5f, (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 10f - 5f);
                go.transform.localScale = new Vector3(s * 1.18f, s * 0.65f, s);
                // 12-12 (QS, review round 10): Keep the largest moss stone as an anchor among washed river pebbles.
                go.AddComponent<MeshFilter>().sharedMesh = RockMesh((seed + i * 3) % 12, i != 0);
                // 12-12 (QT, precision round): All shoreline clusters share this finish.
                go.AddComponent<MeshRenderer>().sharedMaterial = shoreStone;
            }
            return root;
        }

        static void EnsureCrystalMaterials()
        {
            if (!crystal)
            {
                var sh = Shader.Find("Lingmu/Crystal");
                if (sh)
                {
                    crystal = new Material(sh) { name = "Crystal faceted", enableInstancing = true };
                    // 12-08 (QM, Antigravity round 7 #3: "fluorescent cyan prisms jump out of the matte meadow like a sci-fi ore
                    // node"): about a quarter less saturated, a soft sea-salt blue; still the coolest thing on the island 建议
                    crystal.SetColor("_BaseColor", new Color(0.58f, 0.82f, 0.90f));
                    crystal.SetColor("_ShadowColor", new Color(0.24f, 0.44f, 0.58f));
                    crystal.SetColor("_EmissionColor", new Color(0.26f, 0.57f, 0.68f));

                    crystalRare = new Material(sh) { name = "CrystalRare faceted", enableInstancing = true };
                    crystalRare.SetColor("_BaseColor", new Color(0.70f, 0.52f, 0.98f));
                    crystalRare.SetColor("_ShadowColor", new Color(0.28f, 0.16f, 0.52f));
                    crystalRare.SetColor("_EmissionColor", new Color(0.46f, 0.26f, 0.88f));
                }
                else
                {
                    crystal = new Material(Tpl("Crystal")); crystalRare = new Material(Tpl("CrystalRare"));
                    crystal.EnableKeyword("_EMISSION"); crystalRare.EnableKeyword("_EMISSION");
                }
                glowBase = crystal.GetColor("_EmissionColor"); glowRareBase = crystalRare.GetColor("_EmissionColor");
            }
            if (!crystalPool)
            {
                if (!poolGlowTex)
                {
                    const int n = 32;
                    poolGlowTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "crystal glow pool", wrapMode = TextureWrapMode.Clamp };
                    var px = new Color32[n * n];
                    for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                    {
                        float dx = (x + .5f) * 2f / n - 1f, dy = (y + .5f) * 2f / n - 1f;
                        float a = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy)), 2.0f);
                        px[y * n + x] = new Color(1f, 1f, 1f, a);
                    }
                    poolGlowTex.SetPixels32(px); poolGlowTex.Apply(false, true);
                }
                var tpl = Tpl("TransparentUnlit");
                crystalPool = tpl ? new Material(tpl) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                crystalPool.name = "crystal pool"; crystalPool.SetTexture("_BaseMap", poolGlowTex);
                crystalPool.SetColor("_BaseColor", new Color(PoolCyan.r, PoolCyan.g, PoolCyan.b, 0.05f));
                crystalRarePool = new Material(crystalPool) { name = "crystal rare pool" };
                crystalRarePool.SetColor("_BaseColor", new Color(PoolPurple.r, PoolPurple.g, PoolPurple.b, 0.05f));
            }
        }

        // 12-12 (QQ, Antigravity round 8 #6): Only callers with a submerged footprint supply a pond level; ordinary land crystals need no water effect.
        public static GameObject Crystal(Transform parent, Vector3 at, int seed, bool rare, float? pondY = null)
        {
            EnsureCrystalMaterials();
            var root = new GameObject("crystal"); root.transform.SetParent(parent, false); root.transform.position = at;
            root.transform.rotation = Quaternion.Euler(0, (seed * 61) % 360, 0);
            // 12-12 (QQ, Antigravity round 8 #6): Measure contact from the same cached cluster geometry that is drawn, excluding its glow pool and bedding stones.
            var mesh = ShardMesh(seed % 6);
            // 12-12 (QT, precision round): Root the shard in the actual bed, but keep the grass on the rim of the islet above water.
            float bedY = BankOffset(parent, at);
            float rimY = pondY.HasValue ? pondY.Value - at.y : bedY;
            Piece(root.transform, mesh, rare ? crystalRare : crystal, Vector3.up * bedY, 1f);
            // Baked ground glow pool (0 realtime lights): glows softly around the base at dusk and night
            var pool = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(pool.GetComponent<Collider>());
            pool.name = "crystal glow pool"; pool.transform.SetParent(root.transform, false);
            // 12-12 (QT, precision round): Keep the original glow lift relative to land or the wet surface. 建议
            pool.transform.localPosition = Vector3.up * (rimY + .025f);
            pool.transform.localRotation = Quaternion.Euler(90, 0, 0);
            pool.transform.localScale = new Vector3(2.3f, 2.3f, 1f);
            var pr = pool.GetComponent<Renderer>(); pr.sharedMaterial = rare ? crystalRarePool : crystalPool;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; pr.receiveShadows = false;
            // a few bedding stones round the foot so the cluster grows out of the ground (11-27 review: it stood on the
            // grass like a cut-out)
            // 12-12 (QT, precision round): Reuse the small stone inset for the ore's local AO. 建议
            const float inset = .02f;
            if (!oreStone) oreStone = StoneTpl(inset);
            var rnd = new System.Random(seed * 7 + 3);
            // 12-12 (QT, precision round): Preserve the original bedding count and seed stream, even for negative seeds. 建议
            int n = 3 + seed % 2;
            float wetRadius = 0;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n + (float)rnd.NextDouble() * .9f, d = .2f + (float)rnd.NextDouble() * .12f;
                // 12-12 (QT, precision round): Face the clump away from the crystal, quantised to four shared directions. 建议
                int side = Mathf.RoundToInt(a * 2 / Mathf.PI) % 4;
                // 12-12 (QT, precision round): Only a two-stone cluster needs paired tufts per side. Never add a whole rock for grass. 建议
                if (n == 2) side += 4;
                var offset = new Vector3(Mathf.Cos(a) * d, rimY - inset, Mathf.Sin(a) * d);
                // 12-12 (QT, precision round): Leave the E2b crowns intact. Only the submerged part extends down through the sloping bed. 建议
                float size = .16f + (float)rnd.NextDouble() * .1f;
                var footing = RockMesh((seed + i * 5) % 12, true, side, pondY.HasValue);
                Piece(root.transform, footing, oreStone, offset, size);
                if (pondY.HasValue) wetRadius = Mathf.Max(wetRadius, d + size * .40f);
            }
            // 12-12 (QQ, Antigravity round 8 #6): Give the entire wet cluster one static contact mark that disappears with the harvested prop.
            // 12-12 (QT, precision round): The dry footprint excludes the glow. In water use only the foam around the new stone rim.
            if (pondY.HasValue) AddCrystalFoam(root.transform, mesh, pondY.Value, seed, bedY, wetRadius);
            else ContactShadow.AddStatic(root);
            return root;
        }

        // 12-12 (QQ, Antigravity round 8 #6): The leaning shards extend beyond the central prism. Find the outermost triangle-edge crossing of the water plane rather than measuring the tips or the glow quad.
        static float WaterlineRadius(Mesh cluster, float cutY)
        {
            var v = cluster.vertices; var indices = cluster.triangles;
            float maxSq = 0f;
            void Edge(Vector3 a, Vector3 b)
            {
                if ((a.y - cutY) * (b.y - cutY) > 0f) return;
                var p = Vector3.LerpUnclamped(a, b, Mathf.InverseLerp(a.y, b.y, cutY));
                maxSq = Mathf.Max(maxSq, p.x * p.x + p.z * p.z);
            }
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = v[indices[i]]; var b = v[indices[i + 1]]; var c = v[indices[i + 2]];
                Edge(a, b); Edge(b, c); Edge(c, a);
            }
            return Mathf.Sqrt(maxSq);
        }

        // 12-12 (QQ, Antigravity round 8 #6): Share a unit annulus and its material across all wet crystals; vary the phase by rotation instead of allocating a mesh per seed.
        static Mesh foamMesh;
        static Material foamMaterial;
        const float FoamLobes = 5f; // 建议

        // 12-12 (QQ, Antigravity round 8 #6): LingmuWater's foam follows painted bank depth, not geometry intersections. A single strip with interpolated vertex alpha gives the contact a feathered outer edge.
        static Mesh CrystalFoamMesh()
        {
            if (foamMesh) return foamMesh;
            const int segments = 32; // 建议
            var v = new Vector3[segments * 2]; var colors = new Color[v.Length];
            var tri = new int[segments * 6];
            for (int s = 0; s < segments; s++)
            {
                float theta = s * (2f * Mathf.PI / segments);
                var dir = new Vector3(Mathf.Cos(theta), 0f, Mathf.Sin(theta));
                int a = s * 2, b = (a + 2) % v.Length, t = s * 6;
                v[a] = dir * .92f; // 建议
                v[a + 1] = dir * 1.85f; // 建议
                float wobble = .75f + .25f * Mathf.Sin(FoamLobes * theta); // 建议
                colors[a] = new Color(1f, 1f, 1f, .55f * wobble); // 建议
                colors[a + 1] = new Color(1f, 1f, 1f, 0f);
                tri[t] = a; tri[t + 1] = b; tri[t + 2] = a + 1;
                tri[t + 3] = a + 1; tri[t + 4] = b; tri[t + 5] = b + 1;
            }
            return foamMesh = new Mesh { name = "crystal foam annulus", vertices = v, colors = colors, triangles = tri };
        }

        // 12-12 (QQ, Antigravity round 8 #6): Measure at the mean water plane before lifting the foam clear of the pond's small swell. Never move the resource to fit the effect.
        // 12-12 (QT, precision round): Convert water height to the shard's local frame after its visual offset.
        static void AddCrystalFoam(Transform root, Mesh cluster, float pondY, int seed, float bedY, float wetRadius)
        {
            var centre = root.position; centre.y = pondY;
            float cutY = root.InverseTransformPoint(centre).y - bedY;
            // 12-12 (QQ, Antigravity round 8 #6): On a confirmed submerged bed the fixed tile anchor can leave the short mesh skirt above the lowered pond. Project its authored foot section in that case only.
            if (cutY < cluster.bounds.min.y) cutY = 0f;
            // 12-12 (QT, precision round): Don't draw the contact ring through an exposed bedding stone.
            float radius = Mathf.Max(wetRadius, WaterlineRadius(cluster, cutY));
            if (radius <= 0f) return;

            // 12-12 (QQ, Antigravity round 8 #6): The glow quad's URP Unlit fallback ignores vertex alpha. Use the existing unlit sprite shader, or the Canvas default if stripped, both of which multiply COLOR.a.
            if (!foamMaterial)
            {
                var sh = Shader.Find("Sprites/Default");
                if (!sh || !sh.isSupported) sh = Canvas.GetDefaultCanvasMaterial().shader;
                foamMaterial = new Material(sh) { name = "crystal contact foam", renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent };
                foamMaterial.SetColor("_Color", new Color32(255, 250, 240, 255)); // #fffaf0 建议
            }

            // 12-12 (QQ, Antigravity round 8 #6): Positive yaw subtracts from atan2(z,x), so rotating by seed/lobes adds the seed to the baked sine. Reduce the large hash in double precision first.
            var go = new GameObject("crystal contact foam"); go.transform.SetParent(root, false);
            go.transform.position = centre + Vector3.up * .01f; // 建议
            go.transform.localScale = Vector3.one * radius;
            float phase = (float)(seed % (2.0 * System.Math.PI));
            go.transform.rotation = Quaternion.AngleAxis(phase * Mathf.Rad2Deg / FoamLobes, Vector3.up);

            // 12-12 (QQ, Antigravity round 8 #6): Render the translucent mark after the pond without adding a collider, casting a shadow or receiving one.
            go.AddComponent<MeshFilter>().sharedMesh = CrystalFoamMesh();
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = foamMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        }

        // 12-12 (QQ review): Sprites/Default is unlit, so a .55-alpha white ring would glow on the dark pond at night. The shared
        // foam colour follows the scene's light (sky ambient + a share of the sun), set once a frame by GameSession.OutdoorLight 建议
        internal static void LightFoam()
        {
            if (!foamMaterial) return;
            var sun = RenderSettings.sun;
            var l = RenderSettings.ambientSkyColor + (sun && sun.isActiveAndEnabled ? sun.color * (sun.intensity * .55f) : Color.black);
            Color c = new Color32(255, 250, 240, 255);
            foamMaterial.SetColor("_Color", new Color(Mathf.Min(1, c.r * l.r), Mathf.Min(1, c.g * l.g), Mathf.Min(1, c.b * l.b), 1));
        }

        static void Piece(Transform parent, Mesh mesh, Material mat, Vector3 offset, float scale)
        {
            var go = new GameObject("piece"); go.transform.SetParent(parent, false);
            go.transform.localPosition = offset; go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
        }

        // 12-12 (QT, precision round): Bare satellites retain the old profile. An ore side selects just one outward tuft. 建议
        static Mesh RockMesh(int variant, bool pebble = false, int oreSide = -1, bool submerged = false)
        {
            var key = (variant, pebble, oreSide, submerged);
            if (rocks.TryGetValue(key, out var hit)) return hit;
            var rnd = new System.Random(7919 * (variant + 1));
            float R() => (float)rnd.NextDouble();
            var bumps = new List<(Vector3 dir, float amp, float width)>();
            for (int i = 0; i < 9; i++) bumps.Add((Random3(rnd), (R() - 0.35f) * 0.32f, 0.5f + R() * 0.7f));
            var stretch = new Vector3(0.9f + R() * 0.3f, 0.55f + R() * 0.3f, 0.75f + R() * 0.3f);
            const int lon = 24, lat = 14;
            // 12-12 (QS, review round 10): Measure the old envelope once per cached mesh. Keep the widest point on every spoke and both height limits, discard the folded underside.
            var rim = new Vector3[lon];
            float peak = 0, bottom = 0;
            for (int j = 0; j <= lat; j++)
                for (int i = 0; i < lon; i++)
                {
                    float th = j / (float)lat * Mathf.PI, ph = i / (float)lon * Mathf.PI * 2;
                    var d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    float r = 1;
                    foreach (var (dir, amp, width) in bumps) r += amp * Mathf.Exp(-(1 - Vector3.Dot(d, dir)) / (width * 0.35f));
                    var p = Vector3.Scale(d * r, stretch) * 0.5f;
                    if (p.y < -0.12f) p.y = -0.12f - (p.y + 0.12f) * 0.15f;
                    peak = Mathf.Max(peak, p.y + .1f); bottom = Mathf.Min(bottom, p.y + .1f);
                    p.y = 0;
                    if (p.sqrMagnitude > rim[i].sqrMagnitude) rim[i] = p;
                }

            // 12-12 (QS, review round 10): Space three clipped faces around the seeded rim. Their flat shoulders leave the broad crown intact. 建议
            const int span = lon / 3;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            void Face(int a, int b, int c) { tri.Add(a); tri.Add(b); tri.Add(c); }
            float turn = R() * 2 * Mathf.PI, phase = R();
            // 12-12 (QS, review round 10): Align the planes to the painted strokes instead of the world axes. 建议
            int offset = Mathf.RoundToInt((phase + .05f) * lon);
            int prev = 0;
            for (int i = 0; i <= lon; i++)
            {
                var edge = rim[i % lon];
                float u = i / (float)lon + phase, angle = (i % lon) * (2 * Mathf.PI / lon) + turn;
                float cut = Mathf.Max(0, Mathf.Cos(angle)), back = Mathf.Max(0, Mathf.Cos(angle + 2.15f));
                float high = peak * (.96f - .19f * cut - .09f * back);
                // 12-12 (QS, review round 10): Keep the same rounded shoulder radius on both profiles. 建议
                float extent = edge.magnitude, bevel = .20f * extent;
                int start = v.Count;
                void Ring(float radius, float y, float paint)
                {
                    // 12-12 (QS, review round 10): Project the bare cap across the brush strokes. Wrapping a full strip into a grey pole made a pinwheel. 建议
                    var p = edge * radius + Vector3.up * y;
                    v.Add(p);
                    uv.Add(pebble ? new Vector2(phase + .11f * p.x, paint + .14f * p.z) : new Vector2(u, paint));
                }

                // 12-12 (QS, review round 10): Leave the bare pebble profile and its painted UVs intact. 建议
                if (pebble)
                {
                    float width = .96f - .11f * cut - .06f * back;
                    Ring(width - .20f, high, .49f);
                    Ring(width - .027f, high - .50f * bevel, .46f);
                    Ring(1, peak * .32f, .36f);
                    Ring(.83f, bottom, .19f);
                }
                else
                {
                    // 12-12 (QS, review round 10): Keep the old radius at the foot. Clip each shoulder against its nearest plane, limiting the overall lean to about 12–20 degrees. 建议
                    float foot = peak * .15f, rise = high - bevel - foot;
                    int centre = (i + offset + span / 2) / span * span - offset;
                    var axis = rim[(centre + lon) % lon];
                    float plane = (axis.magnitude - .36f * rise) / Vector3.Dot(edge, axis.normalized);
                    float width = Mathf.Clamp(plane, 1 - .36f * rise / extent, 1 - .21f * rise / extent);

                    // 12-12 (QS, review round 10): Pull the fringe down over the pale brush strokes, varying the drips with the slope. Keep them fixed as the sun moves. 建议
                    float lobe = Mathf.Max(0, Mathf.Cos((i % lon + offset) * (2 * Mathf.PI / span)));
                    float drip = lobe * (.70f + .10f * cut);
                    Ring(.34f, Mathf.Lerp(peak, high, .35f), .92f - .09f * cut);
                    Ring(width - .20f, high, .81f - .19f * cut + .08f * drip);
                    Ring(width - .10f, high - .134f * bevel, .74f - .16f * cut + .11f * drip);
                    Ring(width - .027f, high - .50f * bevel, .65f - .12f * cut + .15f * drip);
                    Ring(width, high - bevel, .54f - .06f * cut + .18f * drip);

                    // 12-12 (QS, review round 10): Carry the flat shoulders down the flanks and soften one step on the low face. Bury the stone foot without a green strip. 建议
                    float chip = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.36f, 1, cut));
                    Ring(1 - (1 - width) * (.59f + .18f * lobe + .16f * chip), foot + .66f * rise, .44f + .05f * drip);
                    Ring(1 - (1 - width) * (.34f + .26f * lobe + .25f * chip), foot + .47f * rise, .39f + .03f * chip);
                    Ring(1 - (1 - width) * (.20f + .20f * lobe - .17f * chip), foot + .33f * rise, .34f);
                    Ring(1, foot, .27f);
                    Ring(.98f, foot * .45f, .22f);
                    Ring(.89f, bottom, .19f);
                }

                // 12-12 (QS, review round 10): Both profiles now run straight through to the closed base without a separate skirt strip. 建议
                int last = v.Count - 1;
                if (i > 0)
                {
                    int stride = start - prev, cap = v.Count;
                    Ring(0, peak, pebble ? .50f : 1);
                    // 12-12 (QT, precision round): Lower only the hidden cap centre. A 16 cm stone reaches the 32 cm bed without changing any E2b rim. 建议
                    Ring(0, submerged ? -2f : bottom, .13f);
                    Face(cap, start, prev); Face(cap + 1, last - stride, last);
                    // 12-12 (QS, review round 10): Join each consecutive pair of rings once, stopping before the pole vertices.
                    for (int b = start; b < last; b++)
                    {
                        int a = b - stride;
                        Face(a, b, a + 1); Face(b, b + 1, a + 1);
                    }
                }
                prev = start;
            }
            // 12-12 (QS, review round 10): Build the normal-map tangent frame after closing the seam so it follows the final softened normals.
            var m = new Mesh { name = (pebble ? "pebble " : "rock ") + variant };
            // 12-12 (QT, precision round): Append after all E2/E2b rolls and faces. No new renderer, submesh or collider.
            var colors = !pebble || oreSide >= 0 ? Skirt(v, uv, tri, rim, bottom, peak, rnd, oreSide) : new Color32[v.Count];
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.SetColors(colors);
            m.RecalculateNormals(); Weld(m); m.RecalculateTangents(); m.RecalculateBounds();
            return rocks[key] = m;
        }

        // 12-12 (QT, precision round): Sage, fresh grass, sun, slate and cream stone from IslandTerrain. Vertex paints arrive in working colour space. 建议
        static Color32 Pigment(byte r, byte g, byte b)
        {
            Color c = new Color32(r, g, b, 255);
            return QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
        }

        // 12-12 (QT, precision round): Four tufts per boulder, three or four per ore cluster. Three closed leaves plus one chip cost 3 × 6 + 8 = 26 triangles per tuft. 建议
        static Color32[] Skirt(List<Vector3> v, List<Vector2> uv, List<int> tri, Vector3[] rim,
            float bottom, float peak, System.Random rnd, int oreSide)
        {
            bool ore = oreSide >= 0;
            int count = !ore ? 4 : oreSide >= 4 ? 2 : 1;
            var paint = new Color32[v.Count + count * (3 * 5 + 6)];
            var sage = Pigment(62,115,58); var fresh = Pigment(129,190,104); var sun = Pigment(142,196,73);
            var slate = Pigment(170,175,164); var cream = Pigment(234,215,184);
            var box = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var edge in rim) box.Encapsulate(edge);
            float R() => (float)rnd.NextDouble();

            // 12-12 (QT, precision round): Close both fans around a broad shoulder so the blades read from either side without an alpha pass. 建议
            void Point(Vector3 p, Color32 c)
            {
                paint[v.Count] = c; v.Add(p);
                uv.Add(new Vector2(p.x + .37f * p.z, p.y));
            }
            void Bud(Vector3 root, Vector3 tip, Vector3 wide, Vector3 narrow, int sides, Color32 low, Color32 high)
            {
                int start = v.Count;
                Point(root, low); Point(tip, high);
                var middle = Vector3.Lerp(root, tip, .46f);
                for (int j = 0; j < sides; j++)
                {
                    float a = j * (2 * Mathf.PI / sides);
                    Point(middle + narrow * Mathf.Cos(a) + wide * Mathf.Sin(a), Color32.Lerp(low, high, .58f));
                    int b = start + 2 + j, c = start + 2 + (j + 1) % sides;
                    tri.Add(start); tri.Add(b); tri.Add(c);
                    tri.Add(start + 1); tri.Add(c); tri.Add(b);
                }
            }

            // 12-12 (QT, precision round): Nest in the rounded corners, keeping the original bounds that Gale reads for its planted stamps. 建议
            int quarter = rim.Length / 4;
            for (int i = 0; i < count; i++)
            {
                int spoke = ore ? (oreSide % 4) * quarter : i * quarter + quarter / 2;
                if (count == 2) spoke = (spoke + rim.Length + (2 * i - 1) * quarter / 2) % rim.Length;
                var edge = Vector3.Lerp(rim[spoke], rim[(spoke + 1) % rim.Length], R() * .56f);
                var outward = edge.normalized; var along = Vector3.Cross(outward, Vector3.up);
                float room = Mathf.Min(box.extents.x - Mathf.Abs(edge.x - box.center.x),
                    box.extents.z - Mathf.Abs(edge.z - box.center.z));
                float width = ore ? 2.35f : Mathf.Clamp01(room / .18f);
                var foot = edge + Vector3.up * bottom;
                float h = (ore ? .54f : .20f) * (.86f + .24f * R());
                for (int blade = -1; blade <= 1; blade++)
                {
                    var root = foot + along * (blade * .022f * width);
                    var tip = root + (outward * (.052f + .044f * R()) + along * (blade * .067f)) * width;
                    tip.y = h * (blade == 0 ? 1 : .60f + .23f * R());
                    if (!ore) tip.y = Mathf.Min(tip.y, peak);
                    Bud(root, tip, along * (.036f * width), outward * (.019f * width), 3, sage, Color32.Lerp(fresh, sun, R()));
                }
                // 12-12 (QT, precision round): A flattened pebble breaks the seam beside the leaves. Bury its underside at the existing foot. 建议
                var chip = foot + (outward * .067f + along * (i % 2 == 0 ? .095f : -.095f)) * width;
                var cap = chip + Vector3.up * ((ore ? .23f : .097f) * (.84f + .24f * R()));
                Bud(chip, cap, along * (.060f * width), outward * (.042f * width), 4, slate, cream);
            }
            return paint;
        }

        // 12-12 (QS, review round 10): Average duplicate normals on the wrap and the fan centres to hide the UV seams.
        static void Weld(Mesh m)
        {
            var v = m.vertices; var n = m.normals;
            var map = new Dictionary<Vector3, Vector3>();
            for (int i = 0; i < v.Length; i++) { var k = new Vector3(Mathf.Round(v[i].x * 1e4f), Mathf.Round(v[i].y * 1e4f), Mathf.Round(v[i].z * 1e4f)); map[k] = map.TryGetValue(k, out var s) ? s + n[i] : n[i]; }
            for (int i = 0; i < v.Length; i++) { var k = new Vector3(Mathf.Round(v[i].x * 1e4f), Mathf.Round(v[i].y * 1e4f), Mathf.Round(v[i].z * 1e4f)); n[i] = map[k].normalized; }
            m.normals = n;
        }

        static Vector3 Random3(System.Random rnd)
        {
            var d = new Vector3((float)rnd.NextDouble() * 2 - 1, (float)rnd.NextDouble() * 1.4f - 0.4f, (float)rnd.NextDouble() * 2 - 1);
            return d.sqrMagnitude < 1e-4f ? Vector3.up : d.normalized;
        }

        // 12-12 (QR, review round 9): Keep the tall hexagon and use pentagonal leaners to pay for closed bevels within the cluster's triangle budget.
        static Mesh ShardMesh(int variant)
        {
            if (shards.TryGetValue(variant, out var hit)) return hit;
            var rnd = new System.Random(104729 * (variant + 1));
            float R() => (float)rnd.NextDouble();
            var v = new List<Vector3>(); var tri = new List<int>();
            // 12-12 (QQ, Antigravity round 8 #6): Keep each prism's own radial directions and height coordinates while its construction frame is available, without changing the shared geometry.
            var radial = new List<Vector3>(); var shardUV = new List<Vector2>();
            int count = 4 + variant % 2;
            for (int s = 0; s < count; s++)
            {
                int first = v.Count;
                // 12-06 (质感大修, GPT review: "purple pencils"): stouter shards, the tall one a fifth shorter   // 建议
                float h = s == 0 ? 0.60f + R() * 0.16f : 0.3f + R() * 0.3f, r = s == 0 ? 0.145f : 0.08f + R() * 0.05f;
                var tilt = s == 0 ? Quaternion.Euler(R() * 8, R() * 360, 0) : Quaternion.Euler(20 + R() * 25, s * (360f / (count - 1)) + R() * 30, 0);
                var basePos = s == 0 ? Vector3.zero : tilt * Vector3.forward * 0.02f + new Vector3(Mathf.Cos(s * 2.1f) * 0.12f, 0, Mathf.Sin(s * 2.1f) * 0.12f);
                // 12-12 (QR, review round 9): Measure the old peak before widening by 25%; start the short bevel at 85% of that unchanged height. 建议
                float peak = h + r * 1.8f;
                r *= 1.25f;
                var axis = tilt * Vector3.up;
                var bottom = basePos + Vector3.down * 0.05f;
                var shoulder = basePos + axis * (peak * .85f); var crest = basePos + axis * peak;
                // 12-12 (QR, review round 9): Put the cap's rear edge through the old peak (half-width .36r); its .62r forward corner leans down, never above the peak. 建议
                var right = tilt * Vector3.right * r; var forward = tilt * Vector3.forward * r;
                var cap = new[] { crest + forward * .62f, crest - right * .36f, crest + right * .36f };
                // 12-12 (QR, review round 9): Align the first shoulder with the forward cap corner and wrap exactly at the seam, with 6 sides on the lead and 5 on the leaners. 建议
                int sides = s == 0 ? 6 : 5;
                var o0 = forward;
                for (int k = 0; k < sides; k++)
                {
                    float a = (k + 1) % sides * (2f * Mathf.PI / sides);
                    var o1 = forward * Mathf.Cos(a) - right * Mathf.Sin(a);
                    // 12-12 (QR, review round 9): Give each shoulder edge a separate bevel face; fill the gap only when crossing a cap edge.
                    Quad(v, tri, bottom + o0, bottom + o1, shoulder + o1, shoulder + o0);
                    int c0 = k * cap.Length / sides, c1 = (k + 1) * cap.Length / sides;
                    var corner = cap[c1 % cap.Length];
                    Tri(v, tri, shoulder + o0, shoulder + o1, corner);
                    if (c0 != c1) Tri(v, tri, shoulder + o0, corner, cap[c0]);
                    o0 = o1;
                }
                // 12-12 (QR, review round 9): Close the crown with an outward facet; all its corners reach the same axial peak for the full milky wash.
                Tri(v, tri, cap[0], cap[1], cap[2]);
                float foot = Vector3.Dot(v[first] - basePos, axis);
                for (int j = first; j < v.Count; j++)
                {
                    var delta = v[j] - basePos;
                    float along = Vector3.Dot(delta, axis);
                    // 12-12 (QS, review round 10): Tip the shoulder normals toward each shard's own axis, reaching it at the cap without moving the waterline. 建议
                    float lift = .24f * Mathf.InverseLerp(foot, peak, along) + .76f * Mathf.InverseLerp(peak * .85f, peak, along);
                    radial.Add(Vector3.Lerp((delta - axis * along).normalized, axis, lift).normalized);
                    shardUV.Add(new Vector2(0f, Mathf.InverseLerp(foot, peak, along)));
                }
            }
            // 12-12 (QQ, Antigravity round 8 #6): Split face vertices originally produced flat normals. Partially round their shading after recalculation while retaining every silhouette edge.
            var m = new Mesh { name = "crystal " + variant }; m.SetVertices(v); m.SetUVs(0, shardUV); m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            var normals = m.normals;
            // 12-12 (QS, review round 10): Soften the transition onto the short bevel while keeping the broad facet colour. 建议
            for (int i = 0; i < normals.Length; i++)
                normals[i] = Vector3.Lerp(normals[i], radial[i], .52f).normalized;
            m.normals = normals; m.RecalculateBounds();
            return shards[variant] = m;
        }

        static void Quad(List<Vector3> v, List<int> tri, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { int i = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); tri.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 }); }
        static void Tri(List<Vector3> v, List<int> tri, Vector3 a, Vector3 b, Vector3 c) { int i = v.Count; v.Add(a); v.Add(b); v.Add(c); tri.AddRange(new[] { i, i + 2, i + 1 }); }
    }
}
