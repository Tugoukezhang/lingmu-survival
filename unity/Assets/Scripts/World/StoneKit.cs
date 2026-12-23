// Boulders, shore cobbles and glowing crystals. RockView builds one when a scene starts, so scenes saved in the editor only store the
// component.
// 12-23 (Claude, owner: "贴图质量和各个模型的精细度……逐个的去刻画"): the shapes come from the prop kit (tools/kit/stones.py, World/KitMesh.cs):
// broken blocks with worn edges, moss that hangs over them, tufts and pebbles at the foot, faceted crystals. The old carved lumps and
// their 1,900 lines of baked numbers are gone. Every roll for place, turn and size is the old one, so no island changes its plan, and
// each boulder keeps the footprint of the one it replaces (tools/kit/rock_feet.json).
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public static class StoneKit
    {
        static readonly int Damp = Shader.PropertyToID("_Damp"), Night = Shader.PropertyToID("_NightGlow");
        static MaterialPropertyBlock wetLine;
        static IslandTerrain bank;
        static Material crystal, crystalRare, crystalPool, crystalRarePool;
        static Texture2D poolGlowTex;
        static readonly Color PoolCyan = new Color(0.32f, 0.84f, 0.96f), PoolPurple = new Color(0.68f, 0.48f, 1.0f);

        // crystals brighten as night falls (11-27 review: at night they were the dullest thing on the island)
        public static void NightGlow(float dark)
        {
            if (crystal) crystal.SetFloat(Night, dark);
            if (crystalRare) crystalRare.SetFloat(Night, dark);
            float a = Mathf.Lerp(0.05f, 0.34f, Mathf.SmoothStep(0.05f, 0.85f, dark));
            if (crystalPool) crystalPool.SetColor("_BaseColor", new Color(PoolCyan.r, PoolCyan.g, PoolCyan.b, a));
            if (crystalRarePool) crystalRarePool.SetColor("_BaseColor", new Color(PoolPurple.r, PoolPurple.g, PoolPurple.b, a * 1.1f));
        }
        static Material Tpl(string n) => Resources.Load<Material>("Materials/" + n);
        static int Mod(int id, int n) => (id % n + n) % n;

        // One piece of the kit. Readable: the arena fits its rings to the stone, the pond its foam to the crystal. water: the height
        // below which the stone is wet and dark.
        static MeshRenderer Piece(Transform parent, string piece, Vector3 offset, float scale, float? water = null)
        {
            var go = new GameObject("piece"); go.transform.SetParent(parent, false);
            go.transform.localPosition = offset; go.transform.localScale = Vector3.one * scale;
            var r = KitMesh.Dress(go, piece, readable: true);
            if (water.HasValue) Wet(r, water.Value);
            return r;
        }
        static void Wet(Renderer r, float line)
        {
            wetLine ??= new MaterialPropertyBlock();
            wetLine.SetFloat(Damp, line);
            r.SetPropertyBlock(wetLine);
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

        public static GameObject Rock(Transform parent, Vector3 at, int seed, float size = 0.9f, bool harvest = false)
        {
            bool arena = parent && parent.TryGetComponent<GaleArena>(out _);
            var root = new GameObject("rock"); root.transform.SetParent(parent, false); root.transform.position = at;
            root.transform.rotation = Quaternion.Euler(0, (seed * 47) % 360, 0);
            var rnd = new System.Random(seed);
            // 12-13 (QV, review round 11): Test the fitted foot, never the parent tile or Gale's lowered field. Preserve every placement roll. 建议
            (MeshRenderer view, bool wet) Place(int id, bool pebble, Vector3 offset, float scale)
            {
                var centre = root.transform.TransformPoint(offset);
                offset.y = BankOffset(parent, centre);
                bool wet = !arena && centre.y + offset.y - .02f * scale <= IslandTerrain.PondY;
                return (Piece(root.transform, pebble ? "cobble_" + Mod(id, 4) : "rock_" + Mod(id, 12), offset,
                    pebble ? scale * 1.45f : scale, wet ? IslandTerrain.PondY : null), wet);   // a cobble is modelled .85 m wide, a boulder 1.3
            }
            float whole = size * (0.9f + (float)rnd.NextDouble() * 0.25f);
            var (boulder, soaked) = Place(seed, false, Vector3.zero, whole);
            int extra = seed % 3;                                  // a smaller stone or two at its foot
            for (int i = 0; i < extra; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2, d = size * (0.55f + (float)rnd.NextDouble() * 0.25f);
                // 12-12 (QT, precision round): Follow the bank at the satellite's own XZ, leaving all field offsets unchanged.
                Place(seed + 5 + i, true, new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d), size * (0.28f + (float)rnd.NextDouble() * 0.18f));
            }
            // 12-23: a stone worth a pickaxe has a few pieces split off already, pale inside, lying just clear of its foot. 建议
            if (harvest && !soaked)
            {
                float a = Mod(seed, 97) * .65f; var way = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); var half = boulder.localBounds.extents * whole;
                float edge = 1 / Mathf.Sqrt(way.x * way.x / (half.x * half.x) + way.z * way.z / (half.z * half.z));
                var chips = Piece(root.transform, "hewn_" + Mod(seed, 2), way * (edge + .04f), .92f * size);
                chips.transform.localRotation = Quaternion.LookRotation(way);
            }
            // 12-12 (QS, review round 10): Ground land clusters once. Gale already supplies field shadows and its floating islets have no ground.
            if (!arena) ContactShadow.AddStatic(root);
            return root;
        }

        // smooth river cobbles nestled along a pond shore (docs/22 #4: shore stones with the reeds, non-blocking)
        public static GameObject ShoreStones(Transform parent, Vector3 at, int seed)
        {
            // 12-13 (QV, review round 11): Keep the original four-centimetre shore inset. 建议
            const float inset = .04f;
            var root = new GameObject("shore stones"); root.transform.SetParent(parent, false); root.transform.position = at;
            root.transform.rotation = Quaternion.Euler(0, (seed * 37) % 360, 0);
            var rnd = new System.Random(seed);
            int count = 2 + seed % 3;
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.1f + (float)rnd.NextDouble() * 0.8f;
                float d = i == 0 ? 0f : 0.28f + (float)rnd.NextDouble() * 0.28f;
                float s = i == 0 ? 0.52f + (float)rnd.NextDouble() * 0.24f : 0.28f + (float)rnd.NextDouble() * 0.18f;
                // 12-12 (QT, precision round): A bank can drop sharply over a single cobble. Fit each centre to its own patch of sand.
                var offset = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
                offset.y = BankOffset(parent, root.transform.TransformPoint(offset)) - inset;
                var view = Piece(root.transform, "cobble_" + Mod(seed + i * 3, 4), offset, 1, IslandTerrain.PondY);
                view.name = "pebble";
                view.transform.localRotation = Quaternion.Euler((float)rnd.NextDouble() * 10f - 5f, (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 10f - 5f);
                view.transform.localScale = new Vector3(s * 1.36f, s * .82f, s * 1.24f);
            }
            return root;
        }

        static void EnsureCrystalMaterials()
        {
            if (!crystal)
            {
                // 12-23: the kit's gouache light with a little light from inside; the corner colours run from a deep foot to a milky tip.
                // 12-08 (QM, Antigravity round 7 #3): a soft sea-salt blue, still the coolest thing on the island 建议
                Material Tinted(string name, Color hue, Color glow)
                {
                    var m = new Material(KitMesh.Solid) { name = name };
                    m.SetColor("_BaseColor", hue); m.SetColor("_Glow", glow); return m;
                }
                crystal = Tinted("Crystal faceted", new Color(.60f, .85f, .93f), new Color(.30f, .66f, .80f));
                crystalRare = Tinted("CrystalRare faceted", new Color(.76f, .62f, .98f), new Color(.56f, .36f, .92f));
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
            // 12-12 (QT, precision round): Root the shard in the actual bed, but keep the stones round it above the water.
            float bedY = BankOffset(parent, at);
            float rimY = pondY.HasValue ? pondY.Value - at.y : bedY;
            var body = Piece(root.transform, "crystal_" + Mod(seed, 6), Vector3.up * bedY, 1);
            body.sharedMaterials = new[] { rare ? crystalRare : crystal };
            // Baked ground glow pool (0 realtime lights): glows softly around the base at dusk and night
            var pool = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(pool.GetComponent<Collider>());
            pool.name = "crystal glow pool"; pool.transform.SetParent(root.transform, false);
            // 12-12 (QT, precision round): Keep the original glow lift relative to land or the wet surface. 建议
            pool.transform.localPosition = Vector3.up * (rimY + .025f);
            pool.transform.localRotation = Quaternion.Euler(90, 0, 0);
            pool.transform.localScale = new Vector3(2.3f, 2.3f, 1f);
            var pr = pool.GetComponent<Renderer>(); pr.sharedMaterial = rare ? crystalRarePool : crystalPool;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; pr.receiveShadows = false;
            // Stones round the foot, so that the cluster grows out of the ground (11-27 review: it stood on the grass like a cut-out). In
            // the pond they reach from the bed to just above the water.
            float depth = rimY - bedY;
            var bed = Piece(root.transform, pondY.HasValue ? "shoal_" + Mod(seed, 2) : "bed_" + Mod(seed, 3), Vector3.up * (pondY.HasValue ? bedY : rimY - .015f), 1, pondY);
            bed.transform.localRotation = Quaternion.Euler(0, Mod(seed * 29, 360), 0);
            if (pondY.HasValue) bed.transform.localScale = new Vector3(1.12f, Mathf.Max(1, (depth + .09f) / .16f), 1.12f);
            // 12-12 (QQ, Antigravity round 8 #6): Give the entire wet cluster one static contact mark that disappears with the harvested prop.
            if (pondY.HasValue) AddCrystalFoam(root.transform, KitMesh.Get("crystal_" + Mod(seed, 6), true), pondY.Value, seed, bedY, .50f);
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

    }
}
