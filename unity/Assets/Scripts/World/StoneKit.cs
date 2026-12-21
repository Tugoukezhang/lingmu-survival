// 12-13 (QV, review round 11): Four Blender families share the original stone wash and the planted skirt. 建议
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
        // 12-13 (QX-G, ground/stone): Keep the editor reference meshes separate, even with domain reload disabled.
        static readonly Dictionary<(int, bool, int, bool, bool), Mesh> rocks = new();
        // 12-13 (QV, review round 11): Only the bare ore bedding still needs a nonzero grass lift. Moss coverage must not displace rock.
        static Material oreStone;
        static MaterialPropertyBlock rockTint;
        static readonly int TintId = Shader.PropertyToID("_BaseColor"), MapId = Shader.PropertyToID("_BaseMap_ST");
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

        public static GameObject Rock(Transform parent, Vector3 at, int seed, float size = 0.9f, bool harvest = false)
        {
            if (!stone) stone = StoneTpl();
            // 12-13 (QV, review round 11): A zero _Foot.y keeps painted crests fixed in the colour, depth and shadow passes, including Gale.
            bool arena = parent && parent.TryGetComponent<GaleArena>(out _);
            var root = new GameObject("rock"); root.transform.SetParent(parent, false); root.transform.position = at;
            root.transform.rotation = Quaternion.Euler(0, (seed * 47) % 360, 0);
            var rnd = new System.Random(seed);
            // 12-13 (QV, review round 11): Test the fitted foot, never the parent tile or Gale's lowered field. Preserve every placement roll. 建议
            void Place(int id, bool pebble, Vector3 offset, float scale)
            {
                var centre = root.transform.TransformPoint(offset);
                offset.y = BankOffset(parent, centre);
                bool wet = !arena && centre.y + offset.y - .02f * scale <= IslandTerrain.PondY;
                var mesh = RockMesh(id % 12, pebble, submerged: wet);
                var view = Piece(root.transform, mesh, stone, offset, scale);
                Tint(view, mesh, id, wet, harvest && !pebble && !wet);
            }
            Place(seed, false, Vector3.zero, size * (0.9f + (float)rnd.NextDouble() * 0.25f));
            int extra = seed % 3;                                  // a smaller stone or two at its foot
            for (int i = 0; i < extra; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2, d = size * (0.55f + (float)rnd.NextDouble() * 0.25f);
                // 12-12 (QT, precision round): Follow the bank at the satellite's own XZ, leaving all field offsets unchanged.
                var offset = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
                // 12-13 (QV, review round 11): Each satellite samples its own bank height and colour. 建议
                Place(seed + 5 + i, true, offset, size * (0.28f + (float)rnd.NextDouble() * 0.18f));
            }
            // 12-12 (QS, review round 10): Ground land clusters once. Gale already supplies field shadows and its floating islets have no ground.
            // 12-12 (QT, precision round): Never add a second field shadow.
            if (!arena) ContactShadow.AddStatic(root);
            return root;
        }

        // smooth river cobbles nestled along a pond shore (docs/22 #4: shore stones with the reeds, non-blocking)
        public static GameObject ShoreStones(Transform parent, Vector3 at, int seed)
        {
            // 12-13 (QV, review round 11): Keep the original four-centimetre shore inset. 建议
            const float inset = .04f;
            // 12-13 (QV, review round 11): Keep the physical inset but share the no-lift finish with the mainland.
            if (!stone) stone = StoneTpl();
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
                // 12-13 (QV, review round 11): Include the low edge of tilted cobbles. Washed hulls carry no moss, even when partly immersed. 建议
                int id = seed + i * 3;
                bool wet = go.transform.position.y - .12f * s <= IslandTerrain.PondY;
                // 12-13 (QX-G, ground/stone): Only the bank set gets water-worn cuts. Preserve scatter, renderer bounds queries and the original reference pass. 建议
                bool fitted = !IslandTerrain.ReferencePaint && bank && bank.gameObject.scene == go.scene;
                var mesh = fitted ? RiverStone(bank.NewShoreMesh(), go.transform, id) : RockMesh(id % 12, i != 0, submerged: wet);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var view = go.AddComponent<MeshRenderer>(); view.sharedMaterial = stone;
                Tint(view, mesh, id, wet && !fitted);
            }
            return root;
        }

        // 12-13 (QX-G, ground/stone): Five short courses replace the land boulder, its planted skirt and the wet atlas stretch. Keep the top on a tilted plane. 建议
        static Mesh RiverStone(Mesh mesh, Transform part, int id)
        {
            const int sides = 14, rings = 5;
            // 12-13 (QX-G, ground/stone): Include both poles and up to three inset lichen marks in a single allocation per stream. 建议
            const int capacity = sides * rings + 2 + 3 * 7;
            var v = new List<Vector3>(capacity);
            var uv = new List<Vector2>(capacity);
            var paint = new List<Color32>(capacity);
            var tri = new List<int>((2 * capacity - 4) * 3);
            var world = part.localToWorldMatrix;
            float phase = IslandTerrain.Hash(id, 9, 31), turn = phase * 2 * Mathf.PI;
            float top = .36f + .07f * IslandTerrain.Hash(id, 5, 13);
            float Cap(float x, float z) => top + .087f * x - .064f * z;
            float Dry(Vector3 p) => world.MultiplyPoint3x4(p).y - IslandTerrain.PondY;
            Color wet = Pigment(87, 96, 99), slate = Pigment(150, 154, 153), lip = Pigment(178, 176, 161);
            Color lichen = Pigment(185, 190, 156);
            int Add(Vector3 p, Color tint, float cover)
            {
                v.Add(p);
                uv.Add(new Vector2(phase + .35f * p.x - .12f * p.z, .28f + .19f * p.z + .14f * p.y));
                float dry = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.008f, .058f, Dry(p)));
                Color colour = Color.Lerp(wet, tint, dry);
                colour.a = Mathf.Lerp(.91f, cover, dry);
                paint.Add(colour);
                return v.Count - 1;
            }
            int centre = Add(Vector3.up * top, slate, .69f);
            int foot = Add(Vector3.down * .09f, wet, .84f);
            // 12-13 (QX-G, ground/stone): Clip two arcs against planes. Shorten the bevel at the chip and solve the damp seam in world metres, including bank tilt. 建议
            float invUp = 1 / Mathf.Max(.001f, world.m11);
            for (int i = 0; i < sides; i++)
            {
                float a = i * (2 * Mathf.PI / sides);
                float cut = Mathf.Max(Mathf.Cos(a - turn), .92f * Mathf.Cos(a - turn - 2.21f));
                float r = Mathf.Min(.51f + .034f * Mathf.Sin(a * 3 + turn), .398f / Mathf.Max(.1f, cut));
                var p = new Vector3(r * Mathf.Cos(a), 0, r * Mathf.Sin(a));
                float shoulder = Cap(p.x, p.z) - .095f;
                float seam = Mathf.Clamp((.008f - Dry(p)) * invUp, .035f, shoulder - .095f);
                var rim = p * (.65f + .11f * cut);
                rim.y = Cap(rim.x, rim.z);
                Add(rim, Color.Lerp(slate, lip, .42f + .38f * Mathf.Sin(a + turn)), .74f);
                Add(p * .92f + Vector3.up * shoulder, cut > .88f ? lip : slate, .70f);
                Add(p + Vector3.up * Mathf.Min(shoulder - .028f, seam + .05f * invUp), slate, .68f);
                Add(p + Vector3.up * seam, slate, .72f);
                Add(p * .78f - Vector3.up * .055f, wet, .84f);
            }
            // 12-13 (QX-G, ground/stone): Inset tiny lichen flecks in dry crown triangles. No floating dots, extra draw or z-fighting. 建议
            void Face(int a, int b, int c) { tri.Add(a); tri.Add(b); tri.Add(c); }
            for (int i = 0; i < sides; i++)
            {
                int a = 2 + i * rings, b = 2 + ((i + 1) % sides) * rings;
                int spot = (i + Mathf.FloorToInt(phase * sides)) % sides;
                if ((spot == 0 || spot == 1 || (spot == 3 && phase > .42f)) &&
                    Mathf.Min(Dry(v[centre]), Mathf.Min(Dry(v[a]), Dry(v[b]))) > .06f)
                {
                    // 12-13 (QX-G, ground/stone): Round each speck and interpolate its six boundary colours from the stone, avoiding triangular streaks. 建议
                    float along = spot == 1 ? .54f : .75f, size = spot == 0 ? .098f : .072f;
                    int Edge(float offset, float side)
                    {
                        float u = along + offset * size, w = .5f + side * size * 2.45f;
                        Color c = Color32.Lerp(paint[centre], Color32.Lerp(paint[a], paint[b], w), u);
                        return Add(Vector3.Lerp(v[centre], Vector3.Lerp(v[a], v[b], w), u), c, c.a);
                    }
                    int dot = Add(Vector3.Lerp(v[centre], (v[a] + v[b]) * .5f, along), lichen, .96f);
                    int near = Edge(-1, 0), rb = Edge(-.5f, 1), rt = Edge(.5f, 1);
                    int far = Edge(1, 0), lt = Edge(.5f, -1), lb = Edge(-.5f, -1);
                    Face(centre, b, rb); Face(centre, rb, near); Face(rb, b, rt);
                    Face(rt, b, far); Face(far, b, a); Face(far, a, lt);
                    Face(lt, a, lb); Face(lb, a, centre); Face(centre, near, lb);
                    Face(near, rb, dot); Face(rb, rt, dot); Face(rt, far, dot);
                    Face(far, lt, dot); Face(lt, lb, dot); Face(lb, near, dot);
                }
                else Face(centre, b, a);
                // 12-13 (QX-G, ground/stone): Connect neighbouring spokes from crown to foot, reusing the same waterline vertices. 建议
                for (int ring = 1; ring < rings; ring++)
                {
                    Face(a, b, a + 1); Face(b, b + 1, a + 1);
                    a++; b++;
                }
                Face(foot, a, b);
            }
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(paint); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.UploadMeshData(true);
            return mesh;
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
                    crystal.SetColor("_ShadowColor", new Color(0.13f, 0.34f, 0.53f));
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
                // 12-13 (QV, review round 11): Tint the bedding alone. Do not alter shard, foam or glow placement. 建议
                var bed = Piece(root.transform, footing, oreStone, offset, size);
                Tint(bed, footing, seed + i * 5, pondY.HasValue);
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

        // 12-13 (QV, review round 11): Return the existing renderer to set the stone tint once, during construction.
        static MeshRenderer Piece(Transform parent, Mesh mesh, Material mat, Vector3 offset, float scale)
        {
            var go = new GameObject("piece"); go.transform.SetParent(parent, false);
            go.transform.localPosition = offset; go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            return r;
        }

        // 12-13 (QV, review round 11): Change the mid channel of the blue-grey wash, keeping its extrema. No material clone or placement RNG. 建议
        static void Tint(MeshRenderer view, Mesh mesh, int id, bool wet, bool harvest = false)
        {
            uint h = unchecked((uint)id * 2654435761u);
            h ^= h >> 16;
            float value = 1f + ((h & 255) / 127.5f - 1f) * .04f;
            float hue = (((h >> 8) & 255) / 127.5f - 1f) * .04f;
            float green = value * (1f + hue * (6f * (130 - 102) / 115f));
            rockTint ??= new MaterialPropertyBlock();
            rockTint.Clear();
            if (harvest) rockTint.SetFloat("_Quarry", 1);
            rockTint.SetColor(TintId, new Color(value, green, value, 1));
            // 12-13 (QV, review round 11): Wet V is local height. Clamp to the dark bottom wash through the waterline, then run to the pale slate below the atlas moss. 建议
            if (wet)
            {
                float up = view.transform.TransformVector(Vector3.up).y;
                float line = IslandTerrain.PondY - view.transform.position.y;
                float slope = .52f / Mathf.Max(.04f, mesh.bounds.max.y * up - line);
                rockTint.SetVector(MapId, new Vector4(1, slope * up, 0, -line * slope));
            }
            view.SetPropertyBlock(rockTint);
        }

        // 12-13 (QV, review round 11): Keep cache cardinality independent of seed, rotation and water depth, even for signed arena seeds. 建议
        static Mesh RockMesh(int variant, bool pebble = false, int oreSide = -1, bool submerged = false)
        {
            if (variant < 0) variant += 12;
            // 12-13 (QX-G, ground/stone): A reference capture must never prime the live mesh cache.
            var key = (variant, pebble, oreSide, submerged, IslandTerrain.ReferencePaint);
            if (rocks.TryGetValue(key, out var hit)) return hit;
            var rnd = new System.Random(7919 * (variant + 1));
            var profile = Profile(variant);
            const float unit = 1f / 20000f;
            float bottom = profile[0] * unit, peak = profile[1] * unit;
            var rim = new Vector3[24];
            for (int i = 0; i < rim.Length; i++)
                rim[i] = new Vector3(profile[2 + 2 * i] * unit, 0, profile[3 + 2 * i] * unit);
            // 12-13 (QV, review round 11): Advance past the old bump and stretch rolls so bare stones and the contact skirt keep their original placement. 建议
            for (int i = 0; i < 48; i++) rnd.NextDouble();
            float turn = (float)rnd.NextDouble() * 2 * Mathf.PI, phase = (float)rnd.NextDouble();
            byte[] data = pebble ? null : Sculpt(variant);
            int count = pebble ? rim.Length * 4 + 2 : data[0];
            int tufts = !pebble ? 4 : oreSide < 0 ? 0 : oreSide >= 4 ? 2 : 1;
            var v = new List<Vector3>(count + tufts * 21);
            var uv = new List<Vector2>(v.Capacity);
            var tri = new List<int>((2 * count - 4 + tufts * 26) * 3);
            var colors = new Color32[v.Capacity];
            if (pebble)
            {
                // 12-13 (QV, review round 11): One welded set of rings and two poles retain the little bare profile, including the longer underwater ore foot. 建议
                void Add(Vector3 p, float paint)
                {
                    v.Add(p);
                    uv.Add(new Vector2(phase + .11f * p.x, submerged ? p.y : paint + .14f * p.z));
                }
                void Face(int a, int b, int c) { tri.Add(a); tri.Add(b); tri.Add(c); }
                Add(Vector3.up * peak, .50f);
                Add(Vector3.up * (submerged && oreSide >= 0 ? -2f : bottom), .13f);
                for (int i = 0; i < rim.Length; i++)
                {
                    var edge = rim[i];
                    float angle = i * (2 * Mathf.PI / rim.Length) + turn;
                    float cut = Mathf.Max(0, Mathf.Cos(angle)), back = Mathf.Max(0, Mathf.Cos(angle + 2.15f));
                    float high = peak * (.96f - .19f * cut - .09f * back);
                    float width = .96f - .11f * cut - .06f * back;
                    int a = v.Count, b = i + 1 == rim.Length ? 2 : a + 4;
                    Add(edge * (width - .20f) + Vector3.up * high, .49f);
                    Add(edge * (width - .027f) + Vector3.up * (high - .10f * edge.magnitude), .46f);
                    Add(edge + Vector3.up * (peak * .32f), .36f);
                    Add(edge * .83f + Vector3.up * bottom, .19f);
                    Face(0, b, a); Face(1, a + 3, b + 3);
                    for (int j = 0; j < 3; j++, a++, b++)
                    {
                        Face(a, b, a + 1); Face(b, b + 1, a + 1);
                    }
                }
            }
            else
            {
                // 12-13 (QV, review round 11): Project only the hand-painted rock wash. The two sage tones feather across the sculpted top and recessed lips. 建议
                var fern = Pigment(91, 114, 79); var lichen = Pigment(164, 178, 115);
                for (int i = 0; i < count; i++)
                {
                    int k = 1 + i * 8;
                    float Read(int j) => (short)(data[j] | data[j + 1] << 8) * unit;
                    var p = new Vector3(Read(k), Read(k + 2), Read(k + 4));
                    v.Add(p);
                    // 12-13 (QV, review round 11): Let the brush travel diagonally over the broad crown instead of pinching to a stripe. 建议
                    float wash = Mathf.Clamp(.19f + .26f * p.y / peak + .135f * p.z + .08f * p.x, .12f, .54f);
                    uv.Add(new Vector2(phase + .42f * p.x - .31f * p.z + .10f * p.y, submerged ? p.y : wash));
                    // 12-13 (QX-G, ground/stone): Only the original reference pass needs the old clipped cap colours.
                    if (submerged || !IslandTerrain.ReferencePaint) continue;
                    var c = Color32.Lerp(fern, lichen, data[k + 6] / 255f);
                    c.a = data[k + 7];
                    colors[i] = c;
                }
                for (int k = 1 + count * 8; k < data.Length; k++) tri.Add(data[k]);
            }
            // 12-13 (QV, review round 11): Append to the same submesh. Gale reads these vertices again when fitting its field stamps.
            if (tufts > 0) Skirt(v, uv, tri, rim, bottom, peak, rnd, oreSide, colors, tufts);
            var m = new Mesh { name = (pebble ? "pebble " : "rock ") + variant };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.SetColors(colors);
            // 12-13 (QX-G, ground/stone): Weld lighting before separating projection charts. Keep tangents local to each chart. 建议
            m.RecalculateNormals();
            if (!IslandTerrain.ReferencePaint)
                DressRock(m, v, uv, tri, colors, count, phase, submerged, oreSide >= 0);
            m.RecalculateTangents();
            // 12-13 (QV, review round 11): Shore and ore meshes only need their bounds after upload. Keep every possible Gale mesh readable.
            if (submerged || oreSide >= 0) m.UploadMeshData(true);
            return rocks[key] = m;
        }

        // 12-13 (QX-G, ground/stone): Choose one projection per triangle in the mesh cache, not three shader reads. Keep the waterline transform, skirts and Gale's hull. 建议
        static void DressRock(Mesh mesh, List<Vector3> v, List<Vector2> uv, List<int> tri, Color32[] colours,
            int count, float phase, bool wet, bool ore)
        {
            int end = (2 * count - 4) * 3;
            var bounds = new Bounds(v[0], Vector3.zero);
            for (int i = 1; i < count; i++) bounds.Encapsulate(v[i]);
            var low = bounds.min; var size = bounds.size;
            var normals = new List<Vector3>(); mesh.GetNormals(normals);
            var paint = new List<Color32>(colours);
            // 12-13 (QX-G, ground/stone): Keep the skirt outside both the crown wash and the UV seam duplicates.
            int skirtEnd = v.Count;
            // 12-13 (QX-G, ground/stone): Shade concave lips and catch narrow worn shoulders. Ore uses paint alpha to lift grass, so leave its body untouched. 建议
            if (!wet && !ore)
            {
                var bend = new float[count];
                for (int t = 0; t < end; t += 3)
                    for (int j = 0; j < 3; j++)
                    {
                        int a = tri[t + j], b = tri[t + (j + 1) % 3];
                        bend[a] = Mathf.Max(bend[a], Vector3.Dot(normals[a], (v[b] - v[a]).normalized));
                    }
                Color shadow = Pigment(61, 71, 82), lip = Pigment(216, 195, 152), moss = Pigment(104, 119, 86);
                for (int i = 0; i < count; i++)
                {
                    float h = (v[i].y - low.y) / size.y;
                    float fold = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.05f, .40f, bend[i]));
                    float seat = 1 - Mathf.SmoothStep(0, 1, h * 3.7f);
                    float edge = Mathf.Clamp01(1 - Mathf.Abs(normals[i].y - .69f) * 4.8f) * (1 - seat);
                    // 12-13 (QX-G, ground/stone): The old clipped patch left light RGB even at zero coverage. Keep that highlight on stone shoulders only. 建议
                    float recess = Mathf.Max(fold, seat);
                    float stain = Mathf.Lerp(.36f * edge, .57f, recess);
                    Color wash = Color.Lerp(lip, shadow, recess);
                    wash = Color.Lerp(wash, moss, fold * .58f);
                    wash.a = stain; paint[i] = wash;
                }
            }

            // 12-13 (QX-G, ground/stone): One uninterrupted turn around all side faces. Split only the repeat seam and the broad XZ cap, under the soft lip. 建议
            var turns = new float[count];
            for (int i = 0; i < count; i++)
            {
                var radial = v[i] - bounds.center;
                turns[i] = .5f + Mathf.Atan2(radial.z, radial.x) / (2 * Mathf.PI);
            }
            var chart = new int[count * 3];
            var taken = new bool[count];
            int Project(int i, bool cap, bool wrap)
            {
                int plane = cap ? 2 : wrap && turns[i] < .5f ? 1 : 0;
                int slot = i * 3 + plane;
                if (chart[slot] != 0) return chart[slot] - 1;
                var p = v[i];
                float u = cap ? .30f * p.x : turns[i] + plane;
                float band = cap ? .35f + .36f * (p.z - bounds.center.z) / size.z : .12f + .42f * (p.y - low.y) / size.y;
                var coord = new Vector2(phase + u, wet ? p.y : band);
                int index = i;
                if (taken[i])
                {
                    index = v.Count;
                    v.Add(p); uv.Add(coord); paint.Add(paint[i]); normals.Add(normals[i]);
                }
                else { taken[i] = true; uv[i] = coord; }
                chart[slot] = index + 1;
                return index;
            }
            // 12-13 (QX-G, ground/stone): Use the geometric face rather than the softened shading normal. Cross U=1 by one whole repeat, never back across the atlas. 建议
            for (int t = 0; t < end; t += 3)
            {
                int a = tri[t], b = tri[t + 1], c = tri[t + 2];
                Vector3 face = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                bool cap = Mathf.Abs(face.y) >= .78f * face.magnitude;
                float lo = Mathf.Min(turns[a], Mathf.Min(turns[b], turns[c]));
                float hi = Mathf.Max(turns[a], Mathf.Max(turns[b], turns[c]));
                bool wrap = hi - lo > .5f;
                // 12-13 (QX-G, ground/stone): Two sloped shoulders span the pole. A half-turn after unwrap means a cylindrical chart still folds there. 建议
                if (wrap && !cap)
                {
                    float Wrapped(int i) => turns[i] < .5f ? turns[i] + 1 : turns[i];
                    float left = Mathf.Min(Wrapped(a), Mathf.Min(Wrapped(b), Wrapped(c)));
                    cap = Mathf.Max(Wrapped(a), Mathf.Max(Wrapped(b), Wrapped(c))) - left > .5f;
                }
                tri[t] = Project(a, cap, wrap); tri[t + 1] = Project(b, cap, wrap); tri[t + 2] = Project(c, cap, wrap);
            }
            // 12-13 (QX-G, ground/stone): Glaze both sides of the crown seam with the same slate wash. Keep the painted moss and lower faces. 建议
            if (!wet && !ore)
            {
                Color slate = Pigment(132, 142, 151);
                for (int i = 0; i < count; i++)
                {
                    int j = i * 3;
                    if (chart[j + 2] == 0 || (chart[j] == 0 && chart[j + 1] == 0)) continue;
                    Color c = paint[i];
                    float up = Mathf.Clamp01(normals[i].y);
                    float add = .64f * up * (1 - c.a);
                    if (add <= 0) continue;
                    float alpha = c.a + add;
                    c = Color.Lerp(c, slate * (.77f + .35f * up), add / alpha);
                    c.a = alpha;
                    for (int k = j; k < j + 3; k++) if (chart[k] > 0) paint[chart[k] - 1] = c;
                }
            }
            // 12-13 (QX-G, ground/stone): Lay the moss over the shared seam glaze, then cut the original tapered fault on a broad exposed facet. 建议
            if (!wet && !ore && count > 98)
            {
                end = Crown(v, uv, tri, normals, paint, count, skirtEnd, end, bounds, phase);
                Inlay(v, uv, tri, normals, paint, end, phase);
            }
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(paint);
            mesh.SetNormals(normals); mesh.SetTriangles(tri, 0);
        }

        // 12-13 (QX-G, ground/stone): Give long crown spans a shared paint sample. Midpoints stay in the original plane, including both sides of each chart. 建议
        static int Crown(List<Vector3> v, List<Vector2> uv, List<int> tri, List<Vector3> normals,
            List<Color32> paint, int count, int skirtEnd, int end, Bounds bounds, float phase)
        {
            var mid = bounds.center; var size = bounds.size;
            var cuts = new Dictionary<(int, int), int>();
            var extra = new List<int>();
            int Split(int a, int b)
            {
                if (Mathf.Min(v[a].y, v[b].y) < mid.y || normals[a].y + normals[b].y < .84f ||
                    (v[a] - v[b]).sqrMagnitude <= .215f * .215f) return -1;
                var key = a < b ? (a, b) : (b, a);
                if (cuts.TryGetValue(key, out int hit)) return hit;
                int at = v.Count; cuts.Add(key, at);
                v.Add((v[a] + v[b]) * .5f); uv.Add((uv[a] + uv[b]) * .5f);
                normals.Add((normals[a] + normals[b]).normalized);
                paint.Add(Color32.Lerp(paint[a], paint[b], .5f));
                return at;
            }
            // 12-13 (QX-G, ground/stone): Preserve winding for all three cut patterns, keeping the foliage indices last. 建议
            void Add(int a, int b, int c) { extra.Add(a); extra.Add(b); extra.Add(c); }
            for (int t = 0; t < end; t += 3)
            {
                int a = tri[t], b = tri[t + 1], c = tri[t + 2];
                int ab = Split(a, b), bc = Split(b, c), ca = Split(c, a);
                if (ab < 0 && bc < 0 && ca < 0) continue;
                if (ab >= 0 && bc >= 0 && ca >= 0)
                {
                    tri[t + 1] = ab; tri[t + 2] = ca;
                    Add(ab, b, bc); Add(ca, bc, c); Add(ab, bc, ca);
                    continue;
                }
                while (ab < 0 || ca >= 0) { (a, b, c) = (b, c, a); (ab, bc, ca) = (bc, ca, ab); }
                tri[t] = a; tri[t + 1] = ab; tri[t + 2] = c;
                if (bc < 0) Add(ab, b, c);
                else { Add(ab, b, bc); Add(ab, bc, c); }
            }
            tri.InsertRange(end, extra);

            // 12-13 (QX-G, ground/stone): A soft, off-centre cushion spills over sheltered shoulders. Shade its underside instead of tracing a bright ring. 建议
            float turn = phase * 2 * Mathf.PI, cs = Mathf.Cos(turn), sn = Mathf.Sin(turn);
            Color foot = Pigment(76, 88, 73), tuft = Pigment(166, 181, 144);
            for (int i = 0; i < v.Count; i++)
            {
                if (i >= count && i < skirtEnd) continue;
                var d = v[i] - mid;
                float h = .5f + d.y / size.y;
                if (h < .32f) continue;
                float x = 2 * d.x / size.x, z = 2 * d.z / size.z;
                float u = x * cs + z * sn, w = z * cs - x * sn;
                float a = d.x * 14 + d.z * 5 + turn, b = d.z * 17 - d.x * 4 - turn;
                float curl = .50f * Mathf.Sin(a) + .37f * Mathf.Cos(b) + .24f * Mathf.Cos(d.x * 26 + d.z * 23 + turn * 2);
                // 12-13 (QX-G, ground/stone): Keep the middle gently convex even where one curl turns away from the light. 建议
                float radiusSq = .76f * (u + .18f) * (u + .18f) + 1.43f * (w - .075f) * (w - .075f);
                float spread = .88f - Mathf.Sqrt(radiusSq) + .18f * curl + .085f * Mathf.Sin(7 * u + 3 * w);
                Color stoneWash = paint[i];
                float grip = h * .64f + normals[i].y * .36f - .505f + .105f * curl + .13f * stoneWash.a;
                float band = Mathf.Min(spread, grip);
                float cover = .94f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.20f, .18f, band));
                float crown = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.055f, .28f, band));
                float alpha = cover + (1 - cover) * stoneWash.a;
                Color moss = Color.Lerp(foot, tuft, crown * (.465f + .29f * Mathf.Clamp01(1 - radiusSq) + .18f * curl));
                var tint = alpha > 0 ? Color.Lerp(stoneWash, moss, cover / alpha) : foot;
                tint.a = alpha; paint[i] = tint;
                // 12-13 (QX-G, ground/stone): Roll the lighting off the nap and lean it down the outer shoulder. No changes to the fitted Gale hull. 建议
                var slope = new Vector3(-.15f * Mathf.Cos(a), 0, .14f * Mathf.Sin(b));
                slope += new Vector3(x, 0, z) * (.29f * (1 - Mathf.SmoothStep(0, 1, band / .28f)));
                normals[i] = (normals[i] + slope * cover).normalized;
            }
            return end + extra.Count;
        }

        // 12-13 (QX-G, ground/stone): Subdivide inside one triangle. Keep its three outer edges, planar depth, UV interpolation and fitted footprint intact. 建议
        static void Inlay(List<Vector3> v, List<Vector2> uv, List<int> tri, List<Vector3> normals,
            List<Color32> paint, int end, float phase)
        {
            int at = -1;
            float best = .021f;
            for (int t = 0; t < end; t += 3)
            {
                int p = tri[t], q = tri[t + 1], r = tri[t + 2];
                var face = Vector3.Cross(v[q] - v[p], v[r] - v[p]);
                float area = face.magnitude;
                if (face.y < -.08f * area) continue;
                float score = area * (1 - (paint[p].a + paint[q].a + paint[r].a) / 765f);
                if (score > best) { best = score; at = t; }
            }
            if (at < 0) return;
            int a = tri[at], b = tri[at + 1], c = tri[at + 2];
            float width = Mathf.Min(.092f, .035f / Vector3.Distance(v[a], v[b]));
            Color dark = Pigment(46, 53, 68), rim = Pigment(239, 178, 88);
            int Point(float along, float across, float ink)
            {
                float u = (1 - along) * (.42f + .16f * phase) + across;
                float w = 1 - along - u;
                v.Add(v[a] * w + v[b] * u + v[c] * along);
                uv.Add(uv[a] * w + uv[b] * u + uv[c] * along);
                normals.Add((normals[a] * w + normals[b] * u + normals[c] * along).normalized);
                Color wash = (Color)paint[a] * w + (Color)paint[b] * u + (Color)paint[c] * along;
                paint.Add(Color.Lerp(wash, ink < 0 ? rim : dark, Mathf.Abs(ink)));
                return v.Count - 1;
            }
            // 12-13 (QX-G, ground/stone): Narrow the second shoulder and feather both ends. The original winding carries through both fans. 建议
            int start = Point(.06f, 0, 0), tip = Point(.79f, .013f, 0);
            int l = Point(.29f, .047f - width, 0), m = Point(.29f, .047f, 1), r1 = Point(.29f, .047f + width, -.84f);
            width *= .62f;
            int l2 = Point(.51f, -.018f - width, 0), m2 = Point(.51f, -.018f, .91f), r2 = Point(.51f, -.018f + width, -.67f);
            tri[at + 2] = start;
            tri.InsertRange(end, new[] {
                a,start,l, start,m,l, start,r1,m, start,b,r1,
                a,l,l2, l,m,l2, l2,m,m2, m,r1,m2, m2,r1,r2, r1,b,r2,
                a,l2,tip, l2,m2,tip, m2,r2,tip, r2,b,tip, a,tip,c, tip,b,c
            });
        }

        // 12-12 (QT, precision round): Sage, fresh grass, sun, slate and cream stone from IslandTerrain. Vertex paints arrive in working colour space. 建议
        static Color32 Pigment(byte r, byte g, byte b)
        {
            Color c = new Color32(r, g, b, 255);
            return QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
        }

        // 12-13 (QV, review round 11): Write into the same colour buffer as the moss without touching any body vertex.
        static void Skirt(List<Vector3> v, List<Vector2> uv, List<int> tri, Vector3[] rim,
            float bottom, float peak, System.Random rnd, int oreSide, Color32[] paint, int count)
        {
            bool ore = oreSide >= 0;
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
        }

        // 12-13 (QX-G, ground/stone): Batch the permanent hearth's fitted colour with the path. Its source shares a renderer with wood, leaves and hot coals. 建议
        internal static void HearthWash(Matrix4x4 toGround, List<Vector3> v, List<Vector2> uv, List<int> tri, List<Color32> paint)
        {
            byte[] data = System.Convert.FromBase64String(HearthFaces);
            int first = v.Count, count = data[0] | data[1] << 8;
            int k = 2;
            float Read(int i) => (short)(data[i] | data[i + 1] << 8) / 32768f;
            for (int i = 0; i < count; i++, k += 7)
            {
                // 12-13 (QX-G, ground/stone): C15's root turns local -Z up. Keep the slate wash inside a single pale atlas cell. 建议
                var p = new Vector3(Read(k), Read(k + 2), -Read(k + 4));
                v.Add(toGround.MultiplyPoint3x4(p));
                uv.Add(new Vector2(.75f + .18f * p.x, .75f + .18f * p.y - .11f * p.z));
                byte tone = data[k + 6];
                var c = Pigment(tone, (byte)(tone - 5), (byte)(tone - 12));
                c.a = 232; paint.Add(c);
            }
            for (; k < data.Length; k += 2) tri.Add(first + (data[k] | data[k + 1] << 8));
        }

        // 12-13 (QX-G, ground/stone): Only tools/art/qxg_hearth.py writes these C15 stone faces. Keep the normal stone bake independent.
        const string HearthFaces =
            "ZwGEwDf7xhGJysBxAHwHifbCA/O4F4eyws4FDhqQbMOX/aMDi1PGmvARBoSuw04BkgOM2MMa+rEDjV7EBwSFA4r/xf8JmwSLZsatAEkmnMvEFveN" +
            "A4iMxRgGRwN/J8ah9F8DgS/L/u86A4Sgx9/z+QKBCsnVDKoek0rKy/EMJ5emyt0NZwiNn83V7cgdiKLIoxUiEY/pynLiXwSIMcwvJuARhyXKJQnE" +
            "An8wyvnlwxaNCczqIfEEgbPLpereCIDZzCDuJBWGB8yGFW4DjkLPIux4C4SX0PcKOSOaZdGqDIIFitPOWg2sCop2zuYMFBmS3tHu0cIOjX7Nixzz" +
            "AnZ3zV4eKAN3UdBp1vMEjmPQ2+mHIZsR0xoO7RyNSNFxH8AmmYjSAw8nIZxU1FD+biCGlNEo7f8EhP3PTCXoA4Ar0Mrb9gJ+QNHI8XEjiIHTndWM" +
            "HZ2D0ssH1wN3RdLO78cEf67XGQjTB2ER03IHCgR509LNKA0EkVrVUQ27BXZh08rz5ANkbNfZCbEXemvZxywTIo+T0wr1xQNhGNQ2B3kEcOTa5PHZ" +
            "G18E1L/VhwOAeNai8AsHaBjYpQI4H3YU1bj0hgRdTtWw9X0EWJrYCvHDGWoS1rsEkAVj59jmCYIaZk/W9OmkA3LW2dvvRAheSdk/MDAGh3fW+yvc" +
            "A3/i1ob4kQVVStlU9xoJU9rcpxj2H4pO2JDoYgNwQdi80q4Dh17Yd+tmBGY53YzjRR+XTd1kDxMfdSTd+g9eBly52dotrAN309yhzCsSkBjbl+p5" +
            "BFvZ5QnU9iGhBt/ADEsUXDbjM81mBIyI3KLQoAOB8tweLh0DfgjmTyMeIIiS3rAUmQRjr974LecCgLLi6DAYBI1S5BMr9SOYw+Y93l0fixDvRORw" +
            "G2h65q0yEhiK6+1jIgAfbS3kFSqgAnuM7RXMCwuK5eU1LO8Cglrmzc/zAowG6RsvJwWCS+eB0MECi7Ln3SKUA2XV50QfeQRXnewjH1EIUGPoNyPH" +
            "A2Tu7G7QFgOC1u3AJXIGa4Hu2y5RF4Qd8FkhYRdcGepm4ogEWdHvc8+8GJXq78vg5QVZcOzRLakgk4DqxzJwCInb7Z0o1wZ4jPL12PMei0TwVCTF" +
            "GWUC7u8uTByV9uoeLkIEd17wNzp0EZAP8Oo4+gOUPPTB2S4Gcj7zitF7B4Rf8MMzkwKCpPD+M5ACgr7w9S0QA2n68OUqwQNiAvFSNaIChgbxLTa4" +
            "AooS8dY2wwKJd/EsKgcEXzPzPCW7B1Nw8g0uDQNunvUP4BQTWYby5ih8BFvD9W7TVReIT/Sc07IZhSf049ISBYgT9B3J6QyLzfM0OSUDiK/118vX" +
            "AoC99rzPrR2fOvtcOY4cmgv8Xz2RBo9I9fMn6wRUbvw4KP4ehN34D9qYB2GQ+VbFsASGjvZDOlQDh5z/4iOcGFZI97jT0QN4Uf2Y2S8bcCT5tNTI" +
            "A3R4+Y86TQN/hflD1fcDc+T5mNUGBG3z+TDIhgJ5Sfoz1dYDcgr7NtenBGj8/4bG8BqQy/vqxrcCe578Pjo8A36o/L/X7QRgQP4CxswCgQb/nzkw" +
            "A4F8A2Am/AZVLwU6wkIPiMoAZCjaBFnqAH04AAODtARyN9kDkn0HljQgFYw7CkjEuQSJtQFoxesCjdUFWyybHI4oAk0pdgRdjAIQK8YDYD8DACv3" +
            "A19xB1EtEAV85ARZMvMCefwEccXdAotGB/gqFBdzkwkx280UX04HHiOmDlY6BhAv/BCGtQf+KfsGbDwQftdQF4TfD5rQRB2e1wwI2rkIYvAHGMbH" +
            "AoRbCLDXDwVixg2ayY0cmC4K1iJWFmhoC24i0wVO+g9xLT0dk3oK/Ma4An2XDfcxzQOMPg6g1aAEeQ4S4SXnHX/NCzYoIwRhuQ/lytECgpQR1DVE" +
            "EY+gEoPIhg+KAA+G3FwSa/oNwNtWBmk0EGnW2RGMvxIh0j0HjYEX8zRbBIPtEb3a7AN2HhLA3ZkEWd8Tks+hA5XbFuzMugyShBUl27oYjUMThtpw" +
            "A2zBExIwjQJ7ihrl05MYoIMUBTCdAnnwGUfMdgOTHB54EvsSZyobSxO0B1ikHxXmExiM3xx07JcNVWQeHBR4BF7dHGDqOwVPWx8OLtQaldAePjSJ" +
            "DYr2GrzmUwRdIRsRMmMDeMAb1M8gAnxeIQzsCBNw8RyLzy4CeYUh1+z6B2/hHoQwogOJryU+zsYKkyQkXs0eBIqfJM0XlRyVuSD4DfkNXJMi0Aky" +
            "BVa9IsXsvxBofCQ77YsEYvYmviwaBYoBJAMTvwV/ryLbLZADhGEq6RW1FJANIwMXAAN3CiTRCqYWcygj8/V1E15II2n2tRNd2Cv92YwTnlsjtfWz" +
            "E2EOJcf1tRdhOSZX6O4Dbr0nAxakEoz4I930YxRg+CMf9YIUXwkkuvRzFGHQKVQWzwOB7yQA0PcCh1YpGiwcD4sbJfcEFQNWGSsjGUoDgXYrPuUX" +
            "DoocJ8ELtQJxTi+04ysSkO8qvQiWG5Z7JzQNtgJ01ydA0x0DkZkp2+rbFoaQKknkgwOIIyq38w8XiqgoLCcsA4RHLQbqcxiRQy11H6kDkv8pyuo7" +
            "FX5QKprqXBWAUCto6ecUi6kqb+plFXkHLrrqChiZJyv01woDg+MqSOpaFWCWLr7YhAWN4yt16WwVih0sPNr7An9BLPEB9RqWOSyQBHkago4s+QSW" +
            "Gpk0LT0EgxqZRS09A5MamfguaefPAo3bMiMNbxyi/y1YA2EamlAwPu25GJHrMu366RmVzS576dIUj6IuAwNCGpvrLibqwxWOCi8CAz0amXUvDAM2" +
            "Gpd/MIQYVBKR0i8QA0EalCUwCOttFpIrMAkDUhqdEDHs6qQVk6UwM+zLFoPJMZUBrxqf6TC164MWlLU1BRUtA5BeNuEVsgmOlTQR9pwYlKI0hui8" +
            "AoRgPTz3YhOVtTbp55AOjk00AwM/GZ6CNHz7nheThDTx+6wXknQ0owHoGJuUNF78uxeSnzQ5+58Xk6Q06gHqGJxPNq707hWTvjRu808WmM00Dft+" +
            "F5PaNPcCARmd1DQ/AtsYnPA0JvqvF5PwNEX6nxeTwzXq/ygYm/40FfqhF5QANWT6gBeT/DTx+l0Xkhw14fo9F5JqNbn4rxeUezXG+TIXlEw1wPod" +
            "F5JtNZ76DheTuDWP+OMWjdc1F/nYFo3YNQP4VhZ6/TYY994VkFA2Z/aSFpONNpf1IRaSoDZp9jIWk6M2bgC8F5yzNt4AzBecyzZ79cUVlN42i/XB" +
            "FZJDN/P1dxWTYTfa9BkVlfI38wx0AoJ4OukKvBKWmjlICd0CkO49QfO+BIxRPjUFoAeL4TpEBPICgOM7Pf7TAoACPDr4kQKHfD8X+iINh+sAGgHs" +
            "ABoB6wD6APoACQEaAfoA2QDeAAkBDgEaAeYA1ADoAKkAlgCiAM4A1wDSAMEAkAC9AM0A3gDWADkBBwEXAUIBOAE5AQ8BOAFCAfAAFwEHARcB8AAP" +
            "ATgBZgFhAWEBZgFiAWYBOAFiAV8BYgE4ASMBXwE4AU0BUgFRAVABJgFPASYBPgE8AfcACgEPAecA3gDNAI0AiwCQAFIAcQBjAFIAVgAiAIwAmQCb" +
            "AHEAdgCKAFQAcQBSAF4AXwB2AE4AXwBeABgALwAiABUAGAAiABgAJgAvAE4ALwAmADYAPQA5AEAAPQBIAEIAMgA6AAIAAwAKADsALgA+ACoAPgAu" +
            "AC4AEQAqAGIBXwE1ASwBNQFfAf4ALAEjAUgBWQFYAS8BMgEdASsBLQEdASMBCgH+AB0BKAEqASgBHQEkAQoB9wD+AMgA7QDcAMgA4gDtAOMA8gAE" +
            "AQQB4gDjAMsA4wDiALEAqACyAMQAyADCAMIAugDEALcAsACtAMQAugDLAJIArACtAJQAsACYALAAlACRAG8AbQBqAEoAWQBhAGEATwBKAGEAWQBz" +
            "ADoAMgAzAAkAEAADABwAIwAkACcAHgAQAEMAPgAnACoACgAeAGQAYgBmAHoAeAB0AIIAgwB7AHsAegB0AG4AcwBgAGAAcwBdADgAYABdAFgARgBR" +
            "AAwBAwHsAAwB7AAaARgBDAEaARoBHAEYARoBDgEcAdkA+gDrAAkB+gDeANsA6wDsAOsA2wDVANkA6wDVAK4AzADKAMoAzADQANsA1ADVANAAxwDK" +
            "AMwAvADQAK4AygDFAK4AvwC2ALYArwCuAJYArgCvAKYAlgCvAKkAzACuAMEAzACpAMEAqQCiAJYAqQCuAM4AzwDUAL4AxwDQAM8A1QDUAMwAvQC8" +
            "ANkA1QDPAL4A0AC8AOEAzgDTAOQA4QDTAOEA3wDOAMAAxwC+AMAAvgCVAKUAwACVAM0AzwDOAL4AvAC4AL4AuACVAJUAuACaAJAAwQCiAMEAvQDM" +
            "ANYA3gDZANkAzwDWAM0A1gDPAL0AkACaAJoAvAC9AJoAuAC8AAcBOQE3ASIBBwE3AWEBNwE5ATgBYQE5AUIBOQEXAQcBIgHxAP0ADgHpAA4BCQHp" +
            "AOkACQHnAOEA/QDpAPEA8AAHAecACQHeAOkA5wDfAGUBYQFiAWQBZQFiAWMBZAFiAQUB7wDxAO4A8ADxAO8A7gDxAO4A9wDwAA8BQgEXATEBMwEw" +
            "ASUBMAEuAREBJQEuATEBMAElAREBKQEnARsBFQERARUBGQENAREBFQENAQ0BFAETARYBDQEZARYBFAENAV0BQQFaAVoBQQFWATYBVgFBATYBXAFb" +
            "AVwBNgFXAU0BVAFVATYBTQFVAU0BUwFUASYBTQE2AUwBTwEmAUMBSwEmAUYBTQEmAUkBTgFNASYBSgFHAUcBRgEmAUMBJgE/AT8BJgE7ASYBPAE7" +
            "ATgBDwEKASMBOAEKAQ8B8AD3APwAAQH/AAAB/AD/APwA+wD4APkA/AD4AN8AzQDOAM0A3wDnAOEA6QDfAKYAowCWAJYAnwCPAKIAlgCNAKIAjQCQ" +
            "AI8AjQCWAI0AjwCMAI0AjACLAH0AbABjAHEAigBjAH0AYwCKAGcAZQBWAGwAVgBjAFIAYwBWAJUAoQClAJUAngCgAJsAnQCVAIwAmwCVAJ0AngCV" +
            "AIoAfAB9AJUAiwCMAHwAigCIAJoAiwCVAHIAfACIAIsAmgCQAHYAiACKAIgAdgBfAHYAcQBUAFQAXgB2AE4AXgBUAFYAVwBMACUAVgBMACUAIgBW" +
            "ACUALQAVADwAJQBMACIAJQAVAFIAIgAvAFQAUgAvAC8ATgBUAHAAcgBFAFMAcABFAHIAiABFAIgAXwBBAEUAiABBAF8ATgAmAEEAXwAmAEQASwAr" +
            "AE0AUwBFACsATQBFAD0AMQAdAB0AMQAOADsAPQAdABsAKwBFABsARQBBACsAGgAVABsAGAAVABoAGwAVAB0ADgAFAAUAEwAdABoAKwAbABMABQAC" +
            "AEkAPQA7AEAAPwA9AEgAPQBJAEkAOwAyADIAOwBDAEIASABJADIAQgBJAAUADgAPAA0ABQAPAAsABQANAAUACwAHAAEABQAHAAEAAgAFAAAAAgAB" +
            "AAQAAQAHAAYAAQAEAAMAAgAAAAEAAwAAACYAGwBBABMAOwAdADsAEwAuABsAJgAYABMAAgARAEMAOwA+AC4AEwARABEAAgAKAAoAKgARADQBYAFj" +
            "AWIBNAFjATQBXgFgATUBNAFiASwBXwEjAQsBAgEIAQIB7gDvAPcA7gD+ADQBNQEsAQIBNAEsAeAABgH2AAYB8wD1AP4AAgEsAe4AAgH+AN0A8wDg" +
            "AN0A3ADzANwA9QDzABIBBgH1AEABPQEyATIBRQFAATIBRAFFAUQBMgE6ASoBKwEdASQBHQEhAR0BHwEgAR4BHwEdAe0A9QDcAAQBEgH1APUA7QDi" +
            "AAQB9QDiAN0A4ADDAMMAuQDdALkA3ADdALkAwgDcAMgA3ADCABABEgHyAPIAEgEEAfQA8gDRAOoA9ADRANEA8gDjANgA2gDGALsAuQDDAMkAuwDD" +
            "AKgAqgCTAIYAqACTAMIAuQC6AJgAtwCoAMYAugC7ALoAuQC7AKgAtACzALQAqAC3ALQAtwCtAOUA6gDRAOMAywDRAMsAxgDRALQArAC1AKsArACS" +
            "AKcAqwCSALoAxgDLALQArQCsAJIArQCRAMQA4gDIAMsA4gDEAJgAsAC3AK0AsACRAFAAVQBqAGoAVQBvAGoAaQBaAFAAagBaAG0AaQBqAG8AVQBh" +
            "AFUATwBhAFkASgAoADAAMwAyADAAMgAfAFUAUAA1ADcAVQA1ACAANQAcAEMAHwAyACAANwA1AB8AQwAnADcAIAAhAAkAFwAfAAEABgAIAAkAAQAI" +
            "AAgADAAJAAkAAwABAAkAHwASACcAEgAfACcAEAASABQAIQAgABAACQASACQAGQAcABQAIAAcABkAFAAcABYAFAAZACkATwA3AFUANwBPADcAIQAp" +
            "AB4AJwA+ABQAKQAhAD4AKgAeAEoATwApABAACgADAB4ACgAQACgASgApACgAKQAUACgAFAAWAIcAgAB5AHcAmACoAIYAdwCoAJMAiQCGAIYAiQB5" +
            "AIYAdQB3AIUAeQCJAHkAhQCBAGgAbQBrAG8AbgBtAHkAdAB1AHcAdQB0AGYAbQBuAHcAdAB4AHkAfgB/AIQAewCDAKQApwCSAJwApACSAJcAnACS" +
            "AJEAegCSAHsAjgCXAJIAewCXAHsAkgB6AHsAdAB5AFwAZgBgAGAAZgBuAEYAXABgAEYAYAA4AJQAmAB3AJEAlAB4AJQAdwB4AHMAbgBvAGEAcwBv" +
            "AF0AcwBZAF0AWQA4AHoAkQB4AFsAXABGAFgAWwBGACwANAAZAEcAUQBGABkANABHAEYAGQBHABYAGQBGABYARgA4ADgAKAAWAFkAKAA4AA==";

        #region QV stone bake
        // 12-13 (QV, review round 11): tools/blender/qvs_stones.py stores the old foot, peak and XZ rim for skirts and cobbles. 建议
        static short[] Profile(int index) => index switch
        {
            0 => new short[] { -292,9360,13628,0,12327,2780,10449,5078,8179,6884,5599,8162,2828,8883,0,9060,-2772,8708,-5367,7824,-7638,6429,-9435,4585,-10625,2396,-11095,0,-10776,-2431,-9680,-4704,-7915,-6663,-5646,-8231,-2998,-9417,0,-10233,3365,-10572,6968,-10159,10355,-8716,12849,-6244,13940,-3144 },
            1 => new short[] { -280,10269,9706,0,9491,2320,8644,4552,7191,6558,5210,8230,2791,9501,0,10304,-3086,10504,-6277,9916,-9106,8305,-11033,5810,-11757,2873,-11354,0,-10215,-2496,-8586,-4521,-6700,-6110,-4649,-7343,-2416,-8222,0,-8635,2482,-8450,4826,-7623,6825,-6225,8342,-4393,9312,-2276 },
            2 => new short[] { -208,10956,10481,0,9852,2618,8592,4920,6865,6809,4805,8254,2495,9234,0,9747,-2621,9700,-5168,8877,-7283,7223,-8719,4993,-9474,2518,-9631,0,-9224,-2451,-8261,-4730,-6782,-6726,-4847,-8326,-2537,-9390,0,-9805,2596,-9609,5166,-8874,7561,-7500,9405,-5385,10374,-2757 },
            3 => new short[] { -363,9638,12611,0,12161,2635,10827,5054,8761,7084,6171,8642,3202,9663,0,10156,-3352,10116,-6755,9460,-10018,8101,-12680,5919,-14265,3091,-14554,0,-13567,-2939,-11543,-5388,-8889,-7187,-5995,-8396,-3041,-9176,0,-9600,3170,-9565,6330,-8865,9158,-7405,11137,-5199,12257,-2656 },
            4 => new short[] { -364,9948,11795,0,11445,2668,10249,5149,8336,7254,5860,8832,3012,9781,0,10055,-2975,9663,-5739,8649,-8146,7088,-10088,5068,-11585,2701,-12480,0,-12478,-2909,-11302,-5678,-8990,-7823,-6016,-9067,-2928,-9510,0,-9427,2756,-8950,5415,-8161,7859,-6838,9931,-4989,11276,-2629 },
            5 => new short[] { -318,10583,10342,0,10292,2590,9433,5115,7807,7332,5557,9040,2870,10058,0,10347,-2826,9904,-5401,8786,-7540,7082,-9087,4927,-10027,2523,-10613,0,-10978,-2763,-10695,-5799,-9213,-8652,-6506,-10583,-3200,-11216,0,-10730,2727,-9559,4963,-8074,6838,-6422,8429,-4571,9662,-2431 },
            6 => new short[] { -240,10934,10280,0,9811,2674,8718,5119,7077,7197,4984,8780,2571,9760,0,10069,-2558,9708,-4969,8753,-7174,7296,-9126,5359,-10689,2913,-11598,0,-11570,-3153,-10499,-6165,-8536,-8682,-5895,-10385,-2974,-11289,0,-11408,2870,-10894,5485,-9662,7651,-7782,9210,-5408,10070,-2744 },
            7 => new short[] { -389,7769,9797,0,9267,2745,8303,5300,6886,7613,5005,9584,2674,11032,0,11695,-2752,11356,-5233,10020,-7184,7942,-8528,5444,-9295,2754,-9515,0,-9200,-2725,-8361,-5337,-7017,-7758,-5176,-9912,-2830,-11677,0,-12797,3119,-12871,6052,-11589,8242,-9113,9466,-6042,9899,-2933 },
            8 => new short[] { -378,9022,13587,0,13138,3155,11702,6056,9359,8389,6381,9907,3144,10517,0,10318,-2852,9540,-5395,8376,-7660,6866,-9564,4949,-10906,2619,-11500,0,-11269,-2706,-10242,-5300,-8505,-7623,-6149,-9547,-3268,-10931,0,-11603,3415,-11425,6712,-10421,9585,-8591,11762,-6087,13116,-3150 },
            9 => new short[] { -313,9667,12581,0,11953,2215,10435,4167,8214,5682,5578,6683,2791,7205,0,7336,-2756,7116,-5426,6501,-7878,5449,-9929,3965,-11517,2135,-12292,0,-12038,-2231,-10733,-4286,-8585,-5938,-5913,-7084,-3023,-7805,0,-8111,3085,-7963,6142,-7358,8899,-6155,11007,-4395,12259,-2272 },
            10 => new short[] { -272,11616,13203,0,12815,2579,11568,5016,9324,7002,6302,8197,3050,8547,0,8328,-2760,7737,-5213,6781,-7291,5475,-8900,3859,-9945,2001,-10348,0,-10062,-2025,-9091,-3942,-7489,-5624,-5357,-6969,-2858,-8009,0,-8691,3179,-8911,6491,-8444,9479,-7119,11655,-5053,12852,-2586 },
            11 => new short[] { -255,11080,10258,0,9904,2171,8863,4186,7193,5884,5030,7127,2562,7823,0,7921,-2431,7420,-4535,6425,-6272,5131,-7729,3650,-8854,1941,-9405,0,-9210,-2019,-8316,-3928,-6865,-5616,-4949,-7012,-2617,-7990,0,-8400,2677,-8174,5181,-7341,7314,-5984,8927,-4216,9925,-2175 },
            _ => throw new System.ArgumentOutOfRangeException(nameof(index))
        };

        // 12-13 (QV, review round 11): Vertex count, little-endian XYZ shorts, tone and coverage bytes, then triangle indices. 建议
        static byte[] Sculpt(int index) => index switch
        {
            // 12-13 (QV, review round 11): slab fitted to its original footprint. 建议
            0 => new byte[] {
                247,67,215,81,3,36,12,0,0,169,212,51,3,186,2,132,0,203,216,241,254,139,6,72,0,85,213,16,3,121,8,57,
                0,112,215,92,0,132,10,0,0,160,213,21,1,37,8,66,0,118,213,17,1,50,4,129,0,99,216,68,255,155,8,24,
                0,134,214,238,255,128,5,109,0,114,245,217,2,100,35,140,0,121,235,104,3,85,32,163,0,134,242,229,254,239,31,239,
                0,19,240,234,3,140,34,143,0,47,240,83,1,168,34,151,0,71,244,228,0,246,34,152,0,250,236,35,1,190,32,186,
                0,162,241,17,0,72,34,169,0,26,240,54,255,18,32,236,0,129,238,244,255,172,32,208,0,175,39,129,4,61,23,90,
                0,58,31,169,2,176,28,228,0,133,33,235,254,100,24,167,0,34,36,18,4,97,26,126,0,156,39,201,1,33,23,83,
                0,129,36,80,1,71,26,119,0,117,32,223,0,221,27,206,0,163,35,60,255,11,24,127,0,55,37,0,0,77,24,104,
                0,160,32,187,255,181,26,202,0,166,35,94,0,54,26,135,0,231,53,145,3,157,254,203,0,164,50,237,254,47,250,149,
                0,245,52,69,3,142,245,31,0,155,53,69,1,237,253,203,0,116,54,38,4,41,250,145,0,74,54,128,1,108,250,142,
                0,95,52,236,255,131,248,98,0,82,52,137,255,212,252,205,0,177,53,128,0,212,250,152,0,189,52,25,1,218,246,56,
                0,11,32,65,3,60,218,149,0,151,25,220,254,113,219,149,0,72,22,8,2,180,214,132,0,201,30,10,1,59,218,147,
                0,215,27,36,3,160,215,99,0,191,27,3,1,20,216,103,0,187,24,157,255,237,216,115,0,255,28,119,255,5,219,162,
                0,190,27,56,0,210,216,114,0,87,23,115,0,181,215,118,0,11,219,62,3,243,226,255,0,57,226,47,2,241,220,76,
                0,74,224,236,254,129,226,168,0,126,221,181,2,112,223,215,0,137,220,119,0,41,227,255,0,235,221,138,0,63,224,210,
                0,241,225,127,0,16,222,87,0,195,222,5,1,37,223,177,0,108,225,163,255,126,223,112,0,39,218,178,30,187,1,69,
                211,166,213,245,25,168,254,88,0,88,216,145,26,230,7,0,23,182,215,166,29,136,1,63,187,51,217,223,29,114,4,20,
                211,116,214,23,28,13,254,99,99,31,214,246,26,212,2,46,0,207,214,156,28,216,2,44,77,170,216,197,28,8,6,4,
                173,98,235,7,28,198,25,158,30,179,244,254,28,78,28,189,211,191,240,103,32,245,22,255,211,133,239,49,28,219,27,212,
                60,196,239,141,30,165,26,226,211,237,237,221,30,43,25,214,211,178,242,64,31,89,26,240,211,104,30,144,33,15,16,113,
                0,100,28,118,29,124,22,201,0,157,36,124,29,69,17,159,0,232,29,219,32,188,18,156,0,188,33,53,32,128,17,148,
                0,49,33,83,29,106,20,169,0,181,27,121,31,100,21,191,0,74,32,200,31,119,19,164,0,1,45,246,32,13,246,201,
                0,230,49,167,28,141,251,208,0,199,48,227,28,121,242,74,0,30,47,112,32,196,248,191,0,197,47,88,31,206,243,123,
                0,130,48,171,31,178,246,160,0,98,50,233,28,88,247,160,0,86,48,16,31,251,250,203,0,105,49,252,30,33,247,161,
                0,74,23,38,31,165,219,236,0,30,29,193,26,28,218,242,0,135,19,221,27,252,214,222,0,186,24,31,30,113,217,228,
                0,186,20,193,29,66,216,228,0,0,29,216,28,39,219,255,0,56,26,189,27,129,216,206,0,202,24,71,29,120,216,214,
                0,182,23,244,26,110,215,198,0,204,219,140,25,64,226,252,0,109,226,195,29,103,225,91,0,32,227,112,26,107,220,132,
                0,252,220,167,27,42,226,221,0,136,222,186,25,156,222,223,0,223,222,148,27,15,223,211,0,64,226,117,28,22,222,139,
                0,1,223,40,29,90,226,162,0,56,223,84,28,200,223,195,0,16,17,132,25,216,23,222,0,140,15,222,28,143,24,191,
                19,197,19,29,30,113,23,211,69,6,18,32,25,44,25,194,0,243,15,224,24,140,25,180,0,64,16,23,31,49,23,221,
                163,134,19,181,31,246,21,232,173,137,18,166,32,44,20,255,205,84,251,38,27,179,217,233,0,65,43,17,29,105,6,168,
                0,220,252,117,30,134,222,207,0,74,222,59,30,145,241,226,211,115,229,141,31,88,12,219,211,147,7,251,32,130,19,171,
                211,180,37,67,33,14,3,49,0,38,34,14,32,217,232,106,0,221,225,76,27,214,16,180,0,64,36,188,30,160,230,95,
                0,228,38,222,28,208,230,76,0,125,251,27,29,44,219,241,0,9,41,162,31,61,6,126,0,195,38,0,33,106,4,64,
                0,32,217,209,26,39,240,127,0,148,220,237,29,10,242,211,211,75,227,209,29,153,15,202,103,144,227,94,30,206,14,204,
                168,32,2,238,28,111,26,57,27,158,2,243,31,67,23,63,211,4,4,198,31,77,249,255,211,150,233,21,31,46,252,175,
                211,217,26,91,32,218,245,123,211,122,2,10,30,192,25,58,109,222,34,139,31,191,231,103,0,99,38,24,30,123,231,78,
                0,147,251,194,29,212,220,238,0,228,250,41,28,137,218,251,0,122,42,70,30,32,6,155,0,109,40,83,32,34,5,106,
                0,184,217,223,27,28,240,136,52,187,218,159,28,51,240,149,131,92,219,103,29,241,241,187,211,34,227,183,28,136,16,199,
                20,249,228,35,31,180,13,221,211,121,1,43,31,197,24,51,211,164,1,135,32,145,21,65,211,78,26,44,32,218,241,97,
                0,199,28,71,32,106,242,138,0,193,26,83,32,41,245,119,211,46,27,88,32,66,245,127,211,0,218,177,26,117,9,0,
                0,158,216,59,26,64,8,0,0,17,216,206,29,144,1,64,211,83,216,190,29,188,2,46,211,182,216,157,29,30,4,26,
                211,242,216,89,29,50,5,11,211,83,237,50,30,79,25,202,211,52,239,58,30,136,26,221,211,229,217,173,27,240,238,127,
                0,83,217,43,27,35,240,130,0,52,219,107,28,64,237,123,0,7,218,218,27,201,238,128,0,162,222,183,29,75,234,92,
                0,155,221,154,29,105,235,106,0,115,222,254,29,54,238,147,211,234,220,210,29,225,239,171,211,77,216,59,26,232,7,0,
                0,84,216,60,26,245,7,0,0,124,235,96,30,55,23,184,211,81,234,130,30,235,21,180,211,18,232,149,30,81,19,199,
                211,138,22,159,31,192,21,214,0,66,21,95,30,14,23,212,0,72,22,43,32,172,20,221,0,252,11,92,31,55,23,207,
                211,55,4,39,31,122,24,78,211,115,22,184,32,174,19,223,0,55,22,239,32,230,18,229,0,94,239,67,27,6,28,211,
                0,98,235,141,27,231,25,158,0,244,243,241,24,80,29,191,0,139,239,57,27,31,28,211,0,133,244,6,28,140,28,190,
                211,31,243,192,28,43,28,210,211,154,15,88,28,176,24,189,0,129,16,191,26,27,24,212,0,35,17,227,25,168,23,225,
                0,113,17,41,26,202,23,221,0,176,242,201,30,45,238,2,0,88,1,72,31,79,239,202,0,161,240,218,30,88,241,27,
                211,65,2,115,31,181,242,218,211,226,9,150,31,70,240,106,0,227,7,166,31,88,243,202,211,56,214,72,27,120,1,60,
                0,242,213,190,26,111,254,92,0,91,214,133,27,213,2,45,0,137,215,182,26,13,6,12,0,187,239,51,30,211,26,224,
                211,158,220,81,29,141,236,119,0,188,219,191,28,242,236,122,0,66,219,71,29,171,241,181,211,113,219,102,29,150,241,182,
                211,238,226,125,28,149,16,196,0,70,233,222,27,203,23,140,0,10,228,160,30,111,14,210,211,252,20,6,30,78,23,211,
                0,146,1,15,31,222,24,51,211,177,17,157,32,86,20,255,211,28,18,165,32,53,20,255,211,209,244,229,24,107,29,179,
                0,186,244,3,28,146,28,187,211,2,17,224,25,206,23,222,0,143,4,55,28,71,26,80,0,85,7,45,26,107,26,111,
                0,67,248,250,28,207,27,136,211,39,249,82,28,219,27,121,211,5,19,249,27,47,24,206,0,175,19,74,33,174,17,255,
                0,84,18,168,32,41,20,255,211,187,14,42,33,110,18,255,211,212,221,24,30,19,9,3,211,249,217,127,29,221,247,221,
                211,200,218,64,29,93,243,199,211,28,250,103,29,77,27,106,211,147,216,21,27,6,243,146,0,31,28,202,32,63,255,77,
                0,70,30,164,32,5,250,193,0,17,27,110,32,123,247,130,211,113,27,104,32,147,246,137,211,201,30,125,32,229,245,218,
                0,136,27,97,32,220,245,137,211,27,224,6,30,122,234,82,0,32,223,35,30,76,238,153,211,238,228,57,30,197,234,67,
                0,252,229,107,30,182,238,144,211,54,19,206,32,104,6,117,0,11,14,116,32,243,1,101,211,51,103,42,93,85,40,1,
                60,50,118,42,103,60,101,50,19,119,77,85,32,40,76,9,20,125,92,155,125,155,156,157,158,156,157,156,155,157,140,158,
                19,30,84,126,159,160,126,160,10,159,61,160,11,2,52,3,4,0,6,5,1,8,5,6,7,5,8,13,14,9,15,13,
                10,18,13,15,11,16,17,17,16,18,22,24,19,25,24,20,29,24,25,21,29,28,27,24,29,33,35,30,38,35,33,31,
                36,37,36,35,38,35,39,32,43,45,40,48,45,43,41,46,47,46,45,48,45,49,42,53,55,50,57,55,53,56,57,51,
                58,57,56,52,55,58,161,62,162,59,161,162,59,162,63,67,66,61,163,66,67,163,67,164,63,163,164,165,68,166,73,165,
                166,73,166,72,74,72,69,70,72,74,78,82,79,80,82,76,79,82,77,83,88,87,86,91,88,89,91,84,87,91,85,88,
                91,87,92,95,96,96,99,94,95,99,96,104,106,101,109,106,104,102,107,108,107,106,109,106,107,103,142,92,125,97,127,143,
                93,128,85,42,100,44,44,93,40,84,34,89,89,32,85,47,36,31,47,39,36,43,32,39,23,33,30,23,37,33,26,31,
                37,20,14,25,25,16,28,28,11,21,10,4,15,15,4,18,18,7,17,17,2,11,1,54,6,6,54,8,8,52,2,42,
                56,51,49,58,56,46,52,58,101,53,50,105,51,53,144,96,129,145,94,118,146,90,130,147,86,131,167,101,132,167,132,168,
                148,167,168,169,104,170,149,169,170,149,170,148,171,108,172,173,171,172,173,172,174,121,173,174,121,174,133,76,22,80,80,19,
                77,175,3,0,175,0,176,61,175,176,65,1,3,151,177,178,151,178,134,177,73,178,134,178,179,134,179,135,178,73,179,152,
                70,122,81,180,181,116,112,181,116,181,180,81,182,180,182,117,116,182,116,180,115,183,184,137,153,184,137,184,183,78,75,186,
                78,186,185,117,185,186,10,187,188,71,68,188,71,188,187,12,189,190,192,71,190,192,190,189,192,189,191,191,69,192,0,10,
                160,0,160,176,160,61,176,114,110,194,114,194,193,111,193,194,9,113,114,113,110,114,195,110,196,195,196,112,195,112,117,120,
                197,198,197,199,200,197,200,198,199,139,138,199,138,200,122,70,139,155,92,201,157,155,201,157,201,202,140,157,202,140,202,138,
                52,41,11,41,31,21,11,41,21,111,141,136,3,5,4,1,5,3,2,7,8,7,4,5,12,13,9,10,13,12,18,16,
                13,16,14,13,19,24,23,28,29,25,20,24,22,27,23,24,21,26,29,26,27,29,37,38,33,30,35,34,37,36,38,36,
                39,35,34,35,32,47,48,43,40,45,44,47,46,48,46,49,45,44,45,42,50,55,54,51,57,53,58,55,57,52,54,55,
                62,64,66,60,65,203,60,203,204,203,64,204,65,205,203,66,64,203,66,203,205,205,65,206,66,205,206,66,206,61,162,62,
                66,162,66,163,63,162,163,71,207,166,71,166,68,207,72,166,207,71,192,72,207,192,72,192,69,70,73,72,78,81,82,75,
                78,79,76,82,81,77,82,80,86,90,91,83,86,88,84,91,90,85,91,89,95,97,99,93,98,97,100,99,98,98,99,97,
                94,99,100,108,109,104,101,106,105,108,107,109,105,106,103,142,127,95,143,128,97,42,94,100,44,100,98,44,98,93,84,30,
                34,89,34,32,41,47,31,47,43,39,43,40,32,19,23,30,23,27,37,27,26,37,26,21,31,20,9,14,25,14,16,28,
                16,11,10,0,4,18,4,7,17,7,2,1,50,54,8,54,52,42,49,56,49,46,58,46,41,52,101,105,53,105,103,51,
                120,96,144,129,94,145,119,90,146,90,147,130,86,124,131,60,132,101,208,108,209,149,210,211,149,211,208,149,208,209,210,150,
                211,172,108,208,174,172,208,174,208,211,133,174,211,133,211,150,76,20,22,80,22,19,65,3,175,65,175,206,61,206,175,65,
                60,1,212,126,213,151,212,213,151,213,68,214,135,179,152,214,179,152,179,73,81,181,215,81,215,76,181,112,215,141,115,184,
                141,184,216,153,216,184,81,78,185,81,185,182,185,117,182,123,70,154,217,117,218,137,217,218,137,218,154,12,190,187,12,187,
                10,190,71,187,12,9,219,12,219,189,220,191,189,220,189,219,220,69,191,221,110,195,115,221,195,115,195,117,194,110,221,111,
                194,221,111,221,115,114,222,223,136,224,225,136,225,223,136,223,222,224,69,225,215,226,113,215,113,76,215,112,226,9,76,113,
                114,223,219,114,219,9,225,220,219,225,219,223,225,69,220,113,226,196,113,196,110,226,112,196,116,117,112,74,154,70,186,75,
                227,227,229,228,227,228,117,227,117,186,123,228,229,69,153,74,230,135,214,230,214,152,230,152,63,159,126,212,159,212,151,159,
                151,61,231,62,161,59,150,231,59,231,161,232,210,149,232,149,64,232,150,210,75,131,124,79,130,147,77,119,146,107,129,145,
                102,120,144,85,143,87,87,142,83,136,141,233,136,233,224,69,224,233,74,153,137,63,122,59,67,135,230,67,230,164,230,63,
                164,61,134,67,59,121,133,64,149,148,168,132,234,148,168,234,148,234,64,79,131,75,77,130,79,145,103,107,144,107,102,87,
                143,127,83,142,125,118,94,42,19,84,119,235,75,124,235,124,236,237,235,236,237,236,238,140,237,238,124,83,239,124,239,236,
                239,240,238,239,238,236,240,140,238,125,156,239,125,239,83,158,240,239,158,239,156,158,140,240,188,213,126,188,126,10,188,68,
                213,142,95,92,97,95,127,93,97,128,170,104,101,170,101,167,148,170,167,209,108,104,209,104,169,149,209,169,241,102,108,241,
                108,171,242,241,171,242,171,173,121,242,173,115,117,217,115,217,183,217,137,183,201,92,120,201,120,198,202,201,198,202,198,200,
                138,202,200,102,243,197,102,197,120,244,199,197,244,197,243,244,139,199,139,70,138,243,102,241,243,241,242,243,242,244,244,242,
                121,244,121,139,121,59,139,59,122,139,138,70,123,227,75,245,229,227,245,229,245,246,123,229,246,123,246,138,75,235,245,235,
                237,246,235,246,245,140,138,246,140,246,237,111,115,141,120,92,96,129,96,94,119,84,90,90,86,147,86,83,124,60,204,234,
                60,234,132,204,64,234,68,165,177,68,177,151,165,73,177,73,70,152,114,193,222,111,136,222,111,222,193,74,137,154,218,117,
                228,123,154,218,123,218,228,233,141,216,233,216,153,233,153,69,59,133,150,64,62,231,64,231,232,231,150,232,85,128,143,87,
                127,142,63,152,122,67,134,135,61,151,134,79,147,131,77,146,130,145,118,103,144,129,107,
            },
            // 12-13 (QV, review round 11): river fitted to its original footprint. 建议
            1 => new byte[] {
                247,11,212,119,2,246,0,161,0,214,238,108,8,152,227,255,0,124,19,37,6,61,238,103,0,81,12,64,19,49,35,33,
                0,98,223,134,21,139,21,203,0,129,228,226,28,61,238,68,0,39,9,41,31,152,227,70,0,242,35,52,25,246,0,157,
                0,191,3,66,39,167,3,189,211,62,16,243,254,47,28,242,0,19,4,243,254,169,33,101,0,227,240,232,254,130,35,185,
                0,164,23,34,3,100,246,51,0,159,26,120,0,55,1,191,0,242,13,56,0,217,241,18,0,134,238,35,2,175,232,187,
                0,97,242,243,254,255,240,36,0,137,215,189,2,102,248,169,0,42,222,248,3,94,239,87,0,177,230,21,6,20,232,91,
                0,16,247,29,7,88,227,251,0,54,1,34,6,45,229,185,0,92,11,214,5,55,233,30,0,234,37,48,19,23,6,123,
                0,197,36,172,11,41,12,109,0,185,31,90,4,183,17,46,0,152,26,141,10,155,240,99,0,208,32,0,16,14,245,244,
                0,3,36,65,21,14,251,255,0,69,5,136,13,73,39,0,0,255,251,214,6,8,41,137,0,59,25,174,2,140,27,228,
                0,44,23,44,8,187,32,222,0,67,18,44,14,81,35,157,0,68,216,31,17,183,17,49,0,56,211,172,11,41,12,16,
                0,19,210,107,6,23,6,71,0,186,229,103,1,81,35,77,0,209,224,44,8,187,32,4,0,194,222,115,15,140,27,103,
                0,16,229,254,24,148,232,0,0,56,231,128,19,63,228,79,0,204,234,128,13,181,226,191,0,250,211,124,8,14,251,145,
                0,45,215,0,16,14,245,167,0,101,221,82,23,155,240,135,0,49,13,69,26,181,226,116,0,197,16,128,19,63,228,140,
                0,237,18,57,12,148,232,155,0,183,244,35,14,219,223,255,0,255,251,214,20,69,222,154,0,70,3,232,26,219,223,119,
                0,32,35,239,24,66,10,80,0,117,30,179,23,191,20,141,0,247,21,151,21,166,29,177,0,69,1,142,20,244,35,34,
                211,234,243,137,21,169,33,113,0,191,231,213,21,47,28,139,0,30,221,138,24,119,12,81,0,94,221,51,27,55,1,176,
                0,89,224,172,28,100,246,255,0,161,236,96,31,55,233,69,200,199,246,221,32,45,229,142,0,237,0,167,32,88,227,89,
                0,76,17,159,31,20,232,56,0,211,25,179,30,94,239,156,0,116,32,71,28,102,248,255,149,201,6,197,36,143,12,201,
                211,195,9,246,31,65,22,255,211,182,11,137,25,65,30,103,211,211,31,141,30,190,1,113,211,9,24,118,35,185,2,30,
                211,190,13,113,38,112,3,28,211,2,251,105,37,8,9,88,211,90,240,76,33,152,14,141,211,105,230,115,27,245,18,255,
                0,105,251,122,39,254,253,92,211,31,242,159,37,126,247,161,211,11,234,166,33,217,241,77,211,138,6,29,40,180,250,215,
                211,171,8,246,38,223,240,84,211,119,9,145,35,175,232,0,211,12,17,106,38,98,249,84,211,130,26,18,34,116,248,189,
                211,67,18,233,35,83,239,137,188,175,253,141,39,176,243,255,211,178,255,12,37,235,233,133,211,70,244,88,36,61,237,116,
                211,175,240,147,36,250,2,16,211,249,230,94,33,16,252,116,66,129,229,24,31,54,8,189,0,229,252,152,33,124,19,110,
                211,106,241,30,28,47,25,246,174,52,255,106,27,94,29,9,211,83,18,188,34,9,13,210,211,110,21,141,28,161,22,169,
                211,196,28,100,30,27,12,21,211,211,30,215,23,65,241,167,0,204,25,243,17,122,235,164,0,101,22,174,25,105,232,181,
                0,98,249,133,27,9,224,200,0,94,241,126,20,199,223,255,0,116,238,209,26,46,227,224,0,136,216,0,22,143,250,255,
                0,52,211,214,13,73,0,117,0,118,214,185,19,181,6,46,0,85,233,232,14,199,34,122,0,105,237,45,7,226,38,102,
                0,157,247,52,14,35,39,134,0,156,28,11,16,221,27,164,0,50,32,184,9,108,23,158,0,194,35,226,17,13,17,165,
                0,159,6,126,20,199,223,161,0,137,9,195,12,46,227,144,0,155,254,119,13,9,224,127,0,49,222,243,17,122,235,41,
                0,152,225,160,11,105,232,38,0,42,217,201,9,65,241,114,0,203,215,184,9,108,23,128,0,59,212,213,3,13,17,1,
                0,97,219,254,1,221,27,156,0,148,10,45,7,226,38,0,0,201,36,214,13,73,0,218,0,135,33,172,5,181,6,83,
                0,117,31,242,7,143,250,255,0,183,3,142,255,61,237,91,0,75,248,66,0,235,233,214,0,4,17,243,254,16,252,66,
                0,65,26,52,0,168,20,60,0,196,24,228,255,14,23,131,0,29,23,251,254,244,22,137,0,197,24,81,255,53,20,52,
                0,239,232,20,0,64,35,154,0,110,237,25,255,147,35,197,0,71,237,93,255,32,36,181,0,115,25,254,254,26,10,14,
                0,220,26,68,255,179,10,0,0,245,27,22,0,99,12,0,0,116,216,243,254,205,5,147,0,69,215,42,0,74,0,235,
                0,253,215,78,255,129,2,222,0,91,225,75,0,163,30,77,0,101,228,243,254,228,28,137,0,134,226,88,255,184,29,103,
                0,91,217,103,0,55,22,91,0,71,217,243,254,57,17,0,0,104,217,96,255,37,20,39,0,76,212,246,0,202,9,37,
                0,126,214,55,255,228,10,6,0,45,213,205,255,78,10,25,0,6,240,18,0,184,37,134,0,40,245,92,2,190,39,123,
                0,140,241,45,2,50,39,107,0,243,240,221,0,190,38,113,0,27,1,222,1,88,39,33,0,145,255,116,255,148,37,77,
                0,90,0,115,0,190,38,53,0,163,13,111,2,205,35,87,0,187,15,144,0,44,33,175,0,247,15,13,1,210,33,168,
                0,13,16,13,2,113,34,158,0,166,231,49,255,235,238,50,0,27,228,43,0,81,239,71,0,229,229,89,0,12,238,66,
                0,45,231,158,255,59,238,60,0,6,229,110,255,55,240,65,0,178,219,22,0,112,248,231,0,242,224,243,254,252,246,185,
                0,249,221,73,255,5,248,231,0,31,1,185,32,120,227,88,0,229,0,194,32,127,227,88,0,223,5,87,34,112,230,31,
                211,53,0,54,35,44,231,95,211,46,9,142,31,14,228,56,0,88,9,215,33,176,230,0,211,249,247,108,33,208,229,123,
                0,100,252,128,35,41,232,122,211,106,15,145,32,57,232,10,0,7,12,70,34,124,232,0,211,62,234,93,29,4,233,51,
                0,91,237,144,29,208,230,120,0,135,244,137,32,19,230,143,0,140,246,48,33,236,229,132,0,221,236,135,31,87,233,69,
                211,176,245,97,34,176,232,106,211,237,17,4,36,97,239,134,211,43,17,222,35,128,238,110,211,171,17,68,33,219,234,71,
                0,46,21,230,33,87,239,158,0,240,232,62,30,127,235,35,0,90,236,158,31,35,234,57,211,244,230,254,30,213,239,88,
                0,27,233,216,32,60,241,83,211,55,18,3,36,188,239,141,211,56,26,165,32,157,244,187,0,127,26,4,34,78,248,189,
                211,66,24,147,34,246,245,157,211,66,30,20,29,104,245,255,0,56,27,96,33,115,248,208,211,7,32,30,27,137,246,255,
                0,128,33,53,26,46,249,255,0,129,229,82,31,249,243,171,0,170,232,241,32,126,242,99,211,225,232,24,34,72,251,93,
                211,218,232,138,33,208,245,110,211,232,229,157,32,39,251,146,0,104,235,213,34,56,255,77,211,72,32,228,28,238,250,255,
                211,65,35,27,26,23,1,151,0,193,34,64,26,11,254,233,0,88,33,148,28,116,1,130,211,53,230,225,32,121,252,127,
                0,183,230,248,32,51,254,107,0,127,234,138,33,224,5,133,0,230,237,53,35,72,4,64,211,40,234,10,32,243,10,206,
                0,85,237,175,32,209,12,159,211,64,32,102,27,24,11,34,0,22,34,179,26,148,7,44,0,212,32,215,28,85,4,61,
                211,99,235,97,30,197,16,231,0,238,237,223,31,168,15,187,211,63,241,237,28,135,23,252,211,240,241,94,28,236,24,242,
                211,40,238,235,27,87,23,254,0,136,243,2,28,211,25,210,211,42,30,222,24,61,19,122,0,193,29,20,24,229,20,137,
                0,111,26,221,25,150,21,131,211,39,239,166,26,226,25,255,0,42,242,37,26,186,27,216,0,124,249,112,24,139,31,29,
                0,98,252,242,25,112,30,5,211,238,21,8,22,52,29,175,0,187,21,162,24,148,26,168,211,44,21,229,21,178,29,173,
                0,132,16,175,23,249,29,137,211,146,252,231,20,37,35,55,0,18,1,146,20,235,35,36,211,57,10,127,19,86,35,5,
                0,247,2,149,17,93,37,11,0,165,1,131,20,237,35,30,211,87,1,110,20,3,36,33,211,147,254,201,18,215,36,66,
                0,40,1,123,20,253,35,35,211,65,12,236,19,170,34,36,0,252,11,175,22,126,32,61,211,51,112,50,112,114,50,114,
                49,50,49,101,50,101,100,50,100,51,50,100,63,51,63,6,51,6,46,51,46,112,51,46,47,112,47,113,112,113,114,112,
                113,21,114,21,20,114,20,49,114,20,1,49,1,42,49,42,101,49,42,41,101,41,102,101,102,100,101,102,62,100,62,63,
                100,169,63,170,169,170,172,169,172,171,86,81,171,86,171,172,6,63,169,6,169,173,173,169,171,173,171,174,81,174,171,175,
                170,63,175,63,62,176,172,170,176,170,175,176,86,172,177,64,6,177,6,173,178,177,173,178,173,174,81,178,174,64,46,6,
                64,99,46,99,47,46,99,98,47,98,48,47,48,113,47,48,22,113,22,21,113,22,125,21,125,126,21,126,20,21,126,15,
                20,15,1,20,15,19,1,19,42,1,19,116,42,116,41,42,116,115,41,115,40,41,40,102,41,179,180,102,179,102,40,179,
                61,180,181,62,102,181,102,180,61,181,180,182,62,181,181,61,183,181,183,184,181,184,182,183,87,184,175,62,182,175,182,184,
                175,184,176,87,86,176,87,176,184,85,80,86,80,81,86,87,85,86,185,84,186,80,185,186,80,186,81,187,64,177,187,177,
                178,187,178,186,187,186,84,178,81,186,188,65,64,188,64,187,84,188,187,65,99,64,65,97,99,97,98,99,26,48,98,97,
                27,98,27,26,98,26,2,48,2,22,48,14,125,22,2,14,22,14,127,125,127,16,125,161,126,125,161,15,126,164,19,15,
                163,18,19,166,17,162,18,116,19,18,117,116,117,115,116,117,44,115,44,45,115,45,40,115,45,5,40,189,179,40,189,40,
                5,189,61,179,183,61,190,78,87,183,78,183,190,5,191,189,189,191,192,189,192,190,189,190,61,192,78,190,78,77,87,77,
                85,87,79,80,85,77,76,85,76,79,85,193,84,185,193,185,80,193,80,82,79,82,80,194,65,188,196,195,194,196,194,188,
                196,188,84,83,195,196,196,84,193,82,83,196,82,196,193,197,65,194,198,66,197,198,197,194,198,194,195,83,198,195,97,65,
                197,97,197,199,66,199,197,28,97,199,28,199,200,66,200,199,28,27,97,12,2,26,27,124,26,124,12,26,28,122,27,122,
                124,27,12,14,2,12,13,14,13,127,14,25,137,123,16,11,142,31,128,25,16,161,125,18,162,17,17,117,18,17,43,117,
                43,44,117,43,104,44,104,103,44,103,45,44,103,60,45,60,5,45,201,191,5,201,5,60,202,192,191,202,191,201,202,78,
                192,89,203,204,203,77,78,203,78,204,60,205,201,204,202,201,204,201,205,204,205,89,204,78,202,89,206,203,206,88,77,206,
                77,203,88,76,77,76,8,79,8,72,79,72,82,79,88,73,76,73,8,76,72,71,82,71,83,82,71,70,83,207,66,198,
                207,198,83,207,83,70,208,7,209,209,66,207,209,207,210,209,210,208,70,210,207,28,200,209,28,209,7,200,66,209,7,23,
                28,23,122,28,124,13,12,122,123,124,123,13,124,23,24,122,24,123,122,13,135,127,145,148,138,135,130,127,130,31,158,37,
                141,132,139,0,17,147,0,139,0,43,17,0,36,43,36,104,43,36,35,104,35,105,104,105,103,104,59,60,103,105,59,103,
                211,205,60,211,60,59,211,89,205,59,90,212,59,212,211,212,89,211,90,213,212,206,89,212,206,212,213,206,213,214,214,88,
                206,90,215,213,216,214,213,216,213,215,74,88,214,74,214,216,88,74,73,67,72,8,73,67,8,67,94,72,94,71,72,73,
                74,91,91,67,73,94,96,71,96,70,71,217,52,218,217,218,219,217,219,96,219,70,96,7,208,218,7,218,52,208,210,219,
                208,219,218,210,70,219,52,23,7,52,111,23,111,24,23,24,25,123,111,110,24,110,25,24,110,31,25,110,32,31,121,160,
                32,155,9,158,155,10,9,167,161,16,11,10,155,139,17,166,141,120,144,147,119,36,107,151,30,119,35,36,119,118,35,118,
                34,35,34,105,35,34,58,105,58,59,105,59,58,90,90,58,75,75,220,215,75,215,90,220,221,216,220,216,215,221,74,216,
                222,92,223,74,222,223,74,223,91,220,75,224,224,92,222,224,222,221,224,221,220,74,221,222,68,94,67,91,68,67,95,96,
                94,68,95,94,93,68,91,223,92,225,91,223,225,91,225,93,52,217,226,52,226,53,217,96,226,227,53,226,228,227,226,228,
                226,96,95,228,96,53,111,52,53,109,111,109,110,111,109,32,110,109,33,32,33,121,32,33,29,121,29,30,121,121,154,157,
                107,153,152,123,136,13,134,150,153,32,159,31,147,36,0,120,119,144,141,37,120,120,118,119,120,38,118,38,39,118,39,34,
                118,4,34,39,4,58,34,58,4,75,75,4,57,57,229,224,57,224,75,229,92,224,229,57,56,229,56,230,92,229,230,230,
                56,231,225,92,230,225,230,231,225,231,232,232,93,225,93,69,68,69,95,68,54,53,227,54,227,233,228,234,233,228,233,227,
                228,95,234,235,54,233,235,233,234,235,234,236,236,234,95,236,95,69,55,69,93,56,237,231,237,238,232,237,232,231,55,93,
                232,55,232,238,54,109,53,54,33,109,54,3,33,3,29,33,239,240,29,239,29,3,241,242,240,241,240,239,241,55,242,243,
                108,29,243,29,240,243,240,242,243,242,244,55,244,242,108,30,29,108,107,30,30,151,154,30,154,121,150,133,155,133,11,155,
                119,147,144,37,38,120,37,107,38,107,106,38,106,39,38,57,39,106,4,39,57,57,106,56,56,106,108,108,243,237,108,237,
                56,243,244,238,243,238,237,244,55,238,239,3,245,239,245,246,239,246,241,55,241,246,55,246,69,3,54,235,3,235,245,236,
                246,245,236,245,235,236,69,246,106,107,108,130,136,131,131,137,128,132,143,133,133,142,11,144,143,141,146,142,143,139,168,140,
                140,167,138,167,165,161,168,162,165,155,159,156,156,157,154,147,146,144,149,145,146,138,149,140,140,147,139,155,153,150,156,151,
                153,25,128,137,161,164,15,164,163,19,163,162,18,142,145,138,16,138,167,142,138,16,16,127,130,10,16,9,130,9,16,10,
                11,16,31,129,128,13,136,135,129,31,130,31,159,158,130,158,9,121,157,160,107,152,151,107,37,153,123,137,136,153,37,132,
                132,134,153,32,160,159,150,134,133,131,128,129,129,130,131,134,132,133,153,151,152,160,157,159,161,165,164,162,163,165,163,164,
                165,130,135,136,131,136,137,132,141,143,133,143,142,144,146,143,146,145,142,139,166,168,140,168,167,167,168,165,168,166,162,155,
                158,159,156,159,157,147,149,146,149,148,145,138,148,149,140,149,147,155,156,153,156,154,151,
            },
            // 12-13 (QV, review round 11): split fitted to its original footprint. 建议
            2 => new byte[] {
                245,97,218,128,255,187,19,103,0,155,218,85,255,251,19,112,0,118,11,176,255,222,37,99,0,132,10,151,255,19,38,81,
                0,250,10,48,255,181,37,95,0,210,9,161,255,233,37,73,0,91,10,148,255,246,37,80,0,241,40,98,255,184,15,185,
                0,170,33,99,255,119,228,115,0,52,251,208,0,37,218,13,0,177,251,48,255,38,218,2,0,11,252,99,255,179,217,0,
                0,201,250,135,255,243,217,15,0,66,223,96,255,62,234,40,0,84,225,254,45,254,4,116,0,56,226,73,46,142,5,125,
                0,132,225,221,45,166,5,129,0,239,225,111,46,212,4,110,0,202,225,88,46,26,5,117,0,70,22,208,32,82,3,53,
                211,105,17,219,31,128,238,176,66,209,247,213,37,77,233,83,211,141,228,167,42,29,241,145,0,49,229,99,43,30,241,147,
                0,163,228,39,43,84,241,148,0,219,228,147,43,154,241,151,0,61,8,81,13,67,227,203,0,72,8,137,13,211,227,190,
                0,1,252,214,36,42,234,84,211,246,8,166,33,245,236,0,99,239,9,84,13,179,227,201,0,156,9,155,13,53,228,186,
                0,253,4,227,37,23,13,223,100,8,5,52,38,118,12,218,111,171,4,251,37,185,12,223,97,199,4,13,38,204,12,223,
                107,83,9,200,33,238,236,0,125,19,245,9,42,142,10,69,58,152,0,150,13,22,28,135,0,100,0,92,13,186,28,124,
                0,248,1,153,13,98,28,166,0,12,2,94,13,241,28,161,0,88,4,117,32,230,17,239,0,221,3,98,31,199,18,234,
                0,3,4,16,32,65,18,236,0,125,4,179,36,233,13,229,33,16,234,253,36,35,12,170,95,211,233,125,36,78,12,176,
                57,110,11,110,255,237,37,99,0,46,10,104,255,248,37,78,0,38,11,56,255,215,37,96,0,78,11,77,255,234,37,97,
                0,184,10,55,255,216,37,89,0,114,10,74,255,240,37,83,0,113,251,55,255,9,218,5,0,48,251,75,255,246,217,9,
                0,242,250,105,255,241,217,13,0,104,225,43,46,236,4,115,0,138,225,78,46,222,4,114,0,185,225,102,46,214,4,112,
                0,147,228,80,43,119,241,150,0,177,228,120,43,134,241,150,0,240,8,110,13,34,228,186,0,206,4,236,37,23,13,225,
                107,177,4,238,37,255,12,225,99,78,1,110,13,58,28,152,0,135,1,103,13,129,28,154,0,140,4,180,36,23,14,230,
                27,167,4,165,36,59,14,230,19,56,232,218,43,7,252,0,211,136,241,19,41,31,248,209,211,63,235,81,44,240,6,96,
                94,89,250,110,18,12,25,83,0,84,245,113,25,80,20,161,123,153,235,71,44,101,7,98,114,252,234,106,44,59,7,105,
                78,117,227,229,44,250,250,76,0,51,227,241,44,60,251,78,0,12,227,209,44,57,251,82,0,45,236,177,43,157,8,102,
                103,100,250,142,18,252,24,83,0,74,227,253,44,56,251,76,0,89,234,27,44,30,8,130,12,30,227,227,44,50,251,81,
                0,85,233,150,38,39,11,180,36,253,226,189,44,50,251,85,0,31,5,110,13,46,0,236,0,68,234,134,37,229,11,164,
                116,114,246,239,39,238,249,253,211,112,4,143,13,245,255,245,0,170,7,137,15,82,28,254,0,47,236,217,43,123,8,101,
                113,116,5,121,6,102,33,141,0,103,234,64,44,0,8,128,19,72,6,122,6,130,33,141,0,144,227,233,44,249,250,74,
                4,255,6,237,35,182,252,144,118,32,236,0,44,70,8,100,119,31,2,19,25,182,230,63,198,116,5,132,13,66,0,231,
                0,130,234,94,44,214,7,124,30,138,248,111,39,92,250,240,211,79,13,163,32,156,10,91,0,255,235,33,44,1,8,99,
                121,196,4,130,13,28,0,241,0,204,15,76,33,32,248,159,211,166,234,111,44,164,7,118,44,167,13,130,35,228,7,24,
                127,37,2,47,25,254,230,59,210,213,250,208,27,82,19,167,211,208,235,57,44,179,7,99,119,202,5,154,13,76,0,225,
                0,209,6,209,35,215,252,145,104,208,234,115,44,110,7,112,61,187,250,179,27,164,19,163,211,73,233,74,38,79,11,182,
                37,244,2,96,22,220,23,209,0,49,7,124,15,109,28,249,0,137,25,159,15,124,233,193,0,46,234,70,37,4,12,166,
                113,61,233,238,37,123,11,184,39,156,31,25,16,133,9,69,0,161,13,89,35,53,8,31,105,181,227,214,44,86,251,65,
                21,51,233,138,37,167,11,186,41,129,238,156,40,54,237,151,178,44,233,41,37,207,11,188,42,165,22,236,15,207,16,43,
                0,52,26,137,255,203,26,151,0,40,233,212,36,240,11,189,39,231,7,18,16,226,27,255,0,45,7,254,35,178,252,142,
                131,30,233,98,35,116,12,191,0,248,27,26,16,229,243,167,0,215,19,86,32,233,248,156,211,172,8,135,35,231,251,134,
                211,10,14,28,35,13,5,0,211,127,1,112,22,96,229,85,0,140,3,85,22,232,229,88,0,190,239,186,36,89,235,138,
                0,99,248,158,31,194,230,62,0,121,240,6,40,98,236,149,211,6,248,143,35,95,232,68,211,197,16,69,30,147,237,147,
                0,106,9,177,30,137,235,0,0,68,6,253,34,240,0,130,0,13,8,62,33,186,243,89,0,173,3,71,22,52,230,84,
                0,129,2,92,23,233,234,22,0,128,248,164,31,202,230,61,0,17,248,145,35,98,232,68,211,12,9,16,31,212,235,0,
                0,21,9,36,31,208,235,0,0,7,1,45,27,84,231,50,211,10,2,97,25,12,231,58,211,148,227,244,44,7,252,56,
                0,137,227,240,44,34,251,72,0,104,238,167,32,66,15,99,0,175,246,153,23,144,21,154,0,139,232,112,39,137,10,189,
                0,4,234,50,44,4,8,134,0,123,232,18,39,185,10,192,0,125,232,49,39,168,10,191,0,147,237,253,32,235,14,107,
                0,116,235,99,35,63,13,141,0,174,234,135,35,250,12,159,0,172,234,132,35,251,12,159,0,94,233,199,35,102,12,186,
                0,163,4,111,36,106,14,231,0,159,4,112,36,106,14,231,0,130,4,104,36,90,14,231,0,159,4,111,36,105,14,231,
                0,247,16,65,32,39,241,197,211,73,18,8,32,65,242,216,211,166,233,158,37,19,11,167,0,92,233,215,35,85,12,185,
                0,2,252,202,31,242,231,46,0,1,252,188,35,174,233,72,211,164,8,148,35,0,12,169,0,124,13,33,34,73,9,57,
                0,221,17,244,30,56,238,178,0,228,233,97,44,217,7,134,0,183,8,21,32,120,238,0,0,57,8,137,31,246,241,49,
                0,217,4,178,36,37,14,229,0,149,227,228,44,217,250,76,0,145,249,54,27,201,19,161,211,246,249,167,29,103,18,177,
                211,185,233,140,44,159,7,132,0,135,233,174,44,93,7,130,0,82,233,197,44,27,7,127,0,105,232,199,38,219,10,195,
                0,34,233,207,44,224,6,124,0,63,238,148,32,69,15,101,0,39,238,164,32,56,15,101,0,86,232,121,38,251,10,197,
                0,72,232,44,38,24,11,199,0,85,232,205,37,67,11,199,0,34,233,8,36,57,12,190,0,18,252,121,24,146,21,133,
                0,38,252,145,24,82,21,138,0,223,250,94,27,215,19,160,211,247,250,123,27,134,19,164,211,115,4,88,36,61,14,230,
                0,92,245,153,41,25,7,26,211,30,237,150,43,195,4,44,211,152,3,82,22,6,230,87,0,135,4,210,36,202,13,228,
                0,174,233,20,44,74,1,10,211,98,237,55,43,229,1,28,211,18,229,33,45,6,1,15,0,155,227,239,44,8,252,56,
                0,37,231,73,44,187,253,0,211,146,230,54,44,198,251,10,211,9,233,204,44,153,6,118,0,161,253,88,32,94,238,147,
                0,92,252,219,35,20,235,101,211,201,230,162,43,219,246,92,0,183,234,90,42,65,244,114,0,187,231,199,43,68,250,23,
                211,0,238,189,41,30,246,136,211,100,235,138,41,132,238,146,0,227,238,171,40,149,238,155,211,253,251,131,24,169,21,131,
                0,221,250,95,27,217,19,160,211,43,253,240,30,211,246,247,0,66,252,140,35,237,236,145,211,132,10,177,33,254,238,32,
                211,196,246,223,23,104,21,155,0,64,15,172,32,9,9,43,0,104,22,177,26,53,8,46,0,113,18,189,32,112,6,6,
                211,89,22,122,29,253,5,49,211,152,25,222,26,135,5,89,0,22,24,146,29,134,4,81,211,204,15,215,34,193,6,0,
                211,122,24,88,26,89,253,195,0,1,23,4,26,245,246,205,0,122,23,73,29,16,0,121,211,148,21,221,28,214,247,189,
                211,71,18,144,30,241,238,190,0,202,227,193,44,195,250,73,0,48,16,153,34,195,6,0,211,15,250,186,29,36,18,179,
                211,231,245,105,41,172,6,29,211,22,13,14,22,12,13,133,8,118,131,107,136,131,136,135,105,135,136,14,13,0,46,119,
                47,62,89,104,137,138,26,137,26,11,137,98,138,9,139,140,139,125,141,139,141,142,139,142,140,141,21,142,127,7,121,8,
                7,4,7,133,121,143,30,144,143,144,36,143,36,20,43,145,146,112,29,146,112,146,145,27,147,148,27,148,89,147,108,148,
                48,3,51,53,6,49,7,51,50,7,48,51,54,12,11,13,55,54,13,56,55,56,13,12,57,16,58,78,58,83,22,60,
                24,77,83,58,16,15,18,60,23,24,99,40,111,24,23,22,27,62,30,68,32,63,64,63,33,67,63,64,66,40,65,22,
                9,12,10,54,11,56,12,55,9,140,149,9,149,11,142,150,149,142,149,140,142,21,150,31,30,62,27,30,26,31,151,152,
                31,152,30,151,29,152,98,153,154,98,154,108,153,28,154,96,29,112,17,155,156,123,95,156,123,156,155,17,59,18,58,18,
                59,14,16,57,157,80,158,73,87,157,73,157,158,15,159,160,159,84,82,159,82,160,161,162,15,161,15,16,161,115,162,4,
                3,52,1,49,5,52,3,53,5,49,6,0,13,1,16,0,1,72,163,164,72,164,3,163,46,164,165,166,5,165,5,3,
                165,47,166,166,167,132,166,132,5,166,47,167,90,43,117,40,116,43,38,39,65,39,66,65,34,64,35,45,64,34,63,32,
                33,124,129,84,42,168,169,42,169,44,168,68,169,170,43,171,68,67,170,68,170,171,70,88,21,20,172,173,105,134,173,105,
                173,172,128,127,130,119,87,47,87,79,71,79,91,97,97,103,79,103,110,79,110,74,79,74,71,79,174,132,175,174,175,87,
                174,87,71,132,167,175,47,87,175,47,175,167,104,86,62,11,149,176,150,177,176,150,176,149,150,21,28,150,28,177,26,30,
                11,30,8,11,178,102,179,178,179,122,178,122,32,1,13,4,13,10,4,10,8,4,118,30,143,118,143,180,143,20,180,15,
                162,159,162,115,84,162,84,159,15,160,181,160,82,93,160,93,181,111,40,183,111,183,182,29,182,183,43,146,183,43,183,40,
                146,29,183,109,28,101,53,3,6,1,53,49,5,6,3,50,51,3,1,52,53,54,55,12,12,9,11,85,57,78,77,81,
                25,60,61,23,25,23,61,65,99,86,168,42,184,68,168,184,68,184,32,33,35,64,67,68,63,34,35,33,66,41,40,39,
                41,66,42,44,43,22,23,9,22,14,60,14,85,60,8,10,11,33,122,107,131,29,96,18,15,17,185,23,76,95,185,76,
                76,81,59,58,16,18,41,94,117,73,186,187,73,187,37,186,114,187,37,79,87,41,92,94,15,181,188,181,93,100,181,100,
                188,37,103,97,15,188,189,188,100,106,188,106,189,37,110,103,15,189,190,189,106,113,189,113,190,16,191,161,191,120,115,191,
                115,161,15,190,192,190,113,75,190,75,192,37,91,79,4,50,3,48,7,128,1,4,52,25,81,76,48,2,3,10,13,54,
                4,7,50,17,156,76,156,95,76,16,14,0,30,152,144,152,29,36,152,36,144,193,194,72,193,72,80,193,119,194,37,97,
                91,59,81,77,38,65,86,16,195,191,195,124,120,195,120,191,16,196,195,196,126,124,196,124,195,3,164,165,46,47,165,46,
                165,164,16,197,196,197,129,126,197,126,196,197,16,132,197,132,198,129,197,198,16,1,132,1,5,132,199,38,200,201,199,200,
                201,200,202,114,201,202,114,202,109,130,43,90,203,43,170,203,170,67,203,67,45,37,204,205,37,205,71,204,88,205,45,67,
                64,2,90,117,100,93,82,82,84,71,84,115,120,71,84,129,120,124,84,124,126,129,198,132,174,129,198,174,129,174,71,71,
                75,82,75,113,82,113,106,82,106,100,82,33,96,112,147,27,206,98,108,147,98,147,206,44,169,171,44,171,43,169,68,171,
                62,99,111,207,43,203,45,34,207,45,207,203,71,74,37,28,88,101,208,71,209,69,208,209,69,209,70,15,210,211,211,210,
                212,211,212,213,211,213,123,212,69,213,15,192,214,75,71,214,75,214,192,37,74,110,25,61,83,89,148,215,154,216,215,154,
                215,148,154,148,108,154,28,216,15,214,210,208,212,210,208,210,214,208,214,71,208,69,212,23,217,218,219,220,218,219,218,217,
                69,70,220,69,220,219,221,23,218,222,125,221,222,221,218,222,218,220,220,70,222,141,125,222,21,141,222,21,222,70,28,21,
                88,130,42,43,223,39,38,223,38,199,223,199,201,223,201,224,114,224,201,80,157,193,157,87,119,157,119,193,72,3,80,41,
                39,92,37,87,73,116,41,117,117,43,116,94,3,117,131,36,29,33,32,122,14,57,85,65,40,99,61,60,85,78,61,85,
                200,38,225,202,200,225,202,225,226,109,202,226,109,226,28,31,111,182,31,182,151,29,151,182,118,8,30,42,102,178,42,178,
                184,32,184,178,127,42,130,128,7,127,130,2,128,20,36,227,20,227,172,227,105,172,40,41,116,72,194,163,119,46,163,119,
                163,194,228,158,80,228,80,39,228,73,158,92,39,80,80,3,92,17,15,211,17,211,155,211,123,155,78,57,58,83,61,78,
                43,207,145,34,112,145,34,145,207,7,8,133,102,42,127,102,127,230,102,230,229,231,229,230,231,230,232,19,231,232,121,233,
                230,121,230,127,233,234,232,233,232,230,234,19,232,23,221,139,23,139,9,221,125,139,11,176,137,153,98,137,153,137,176,153,
                176,177,177,28,153,62,27,89,131,33,107,227,36,131,227,131,135,105,227,135,107,235,136,19,105,136,19,136,235,236,133,237,
                236,237,239,236,239,238,134,19,238,134,238,239,237,133,240,173,239,237,173,237,240,173,240,20,173,134,239,118,180,240,118,240,
                133,180,20,240,38,104,89,121,133,236,121,236,233,233,236,238,233,238,234,19,234,238,89,215,225,89,225,38,215,216,226,215,
                226,225,216,28,226,25,83,77,62,111,31,27,26,138,27,138,206,98,206,138,33,112,34,23,185,241,95,123,241,95,241,185,
                2,117,3,71,205,209,88,70,209,88,209,205,19,134,105,38,86,104,179,102,229,229,231,242,229,242,122,229,122,179,19,242,
                231,37,243,244,109,101,244,109,244,243,59,77,58,62,86,99,235,107,122,235,122,242,19,235,242,33,131,96,17,76,59,25,
                76,23,39,223,228,186,73,228,186,228,223,186,223,224,224,114,186,3,94,92,37,187,243,187,114,109,187,109,243,2,130,90,
                37,244,204,244,101,88,244,88,204,23,241,217,241,123,213,241,213,219,241,219,217,213,69,219,48,128,2,
            },
            // 12-13 (QV, review round 11): slab fitted to its original footprint. 建议
            3 => new byte[] {
                246,24,211,145,2,216,32,91,0,71,204,115,4,9,27,117,0,96,210,149,254,153,28,105,0,247,207,193,2,103,31,78,
                0,207,211,182,0,228,32,103,0,27,208,161,0,52,31,87,0,72,204,233,2,210,26,119,0,35,205,7,1,112,27,104,
                0,14,206,9,4,157,29,82,0,129,206,44,1,30,30,86,0,64,210,95,255,6,31,105,0,6,207,61,255,122,27,85,
                0,70,207,23,0,12,30,87,0,229,22,175,2,230,35,84,0,142,10,181,1,172,39,116,0,56,14,153,254,188,35,146,
                0,232,19,120,3,95,37,111,0,199,17,193,0,46,38,137,0,33,21,159,0,18,36,109,0,16,12,44,0,19,39,130,
                0,158,15,1,3,197,38,142,0,218,15,182,0,200,38,146,0,183,16,230,254,247,35,140,0,108,18,145,255,168,36,133,
                0,166,12,66,255,229,37,136,0,31,16,211,255,43,38,144,0,218,47,209,2,169,6,73,0,101,45,179,2,248,15,41,
                0,76,43,162,254,228,9,101,0,222,47,208,2,83,10,2,0,145,46,155,0,247,6,88,0,191,46,80,0,97,11,14,
                0,14,45,174,0,2,15,39,0,85,47,140,3,182,12,0,0,207,46,2,1,117,12,2,0,175,45,148,255,9,9,69,
                0,3,44,43,255,86,13,64,0,145,36,106,3,102,229,109,0,214,28,160,254,168,227,157,0,85,28,78,2,44,223,112,
                0,53,36,24,2,150,229,105,0,208,34,162,0,228,228,109,0,26,34,115,3,116,226,138,0,77,32,169,0,126,225,141,
                0,96,29,126,255,103,225,141,0,80,32,23,255,209,228,120,0,43,32,249,255,74,226,138,0,157,31,72,2,161,224,145,
                0,45,28,109,0,249,223,119,0,48,242,158,254,151,222,150,0,214,234,205,2,156,220,147,0,157,246,59,2,128,218,54,
                0,63,240,240,254,224,221,149,0,188,238,164,255,223,220,128,0,16,243,135,255,36,220,88,0,147,240,117,0,92,219,80,
                0,29,238,24,3,128,219,102,0,213,236,191,0,150,220,129,0,143,244,123,0,38,219,64,0,160,242,129,2,177,218,66,
                0,38,199,75,3,117,249,168,0,6,203,7,3,165,240,168,0,49,204,172,254,61,245,185,0,250,199,82,3,230,244,133,
                0,104,200,55,0,130,248,166,0,34,200,23,1,195,245,139,0,250,202,207,0,193,241,170,0,200,200,73,1,4,244,138,
                0,136,202,241,254,7,247,179,0,221,200,54,0,80,245,147,0,6,203,166,255,65,243,173,0,116,215,83,29,51,26,127,
                0,255,213,108,32,203,19,157,0,47,207,197,28,199,20,110,0,228,213,33,31,209,23,112,0,85,213,10,29,202,25,83,
                0,127,209,28,29,185,23,52,0,252,210,136,30,144,23,63,0,193,211,79,32,98,19,131,0,31,209,71,31,42,20,109,
                0,49,210,253,30,118,22,72,0,72,13,44,25,77,31,87,0,227,23,149,23,253,28,50,0,100,18,196,27,169,25,45,
                0,94,19,39,24,186,30,28,0,140,18,212,25,215,29,23,0,13,15,202,26,92,29,64,0,216,21,151,25,110,28,27,
                0,4,19,154,26,162,28,20,0,14,44,40,27,121,7,54,0,200,46,26,22,11,13,46,0,239,48,57,23,149,2,73,
                0,218,45,161,25,125,10,53,0,111,46,164,26,239,4,32,0,7,48,63,25,37,8,8,0,141,48,180,22,179,9,0,
                0,75,46,69,23,217,12,59,0,65,48,33,25,5,4,41,0,67,49,202,22,75,4,43,0,60,49,62,22,62,7,0,
                0,163,48,155,24,58,7,5,0,33,33,188,29,93,234,0,0,231,37,2,25,198,232,3,0,44,30,72,26,39,227,103,
                0,180,34,187,28,219,231,0,0,250,31,165,29,50,232,0,0,157,31,35,29,96,230,5,0,199,37,254,26,252,233,0,
                0,192,35,31,26,116,230,1,0,157,34,216,27,60,230,0,0,241,30,59,28,191,228,52,0,126,33,91,25,118,228,51,
                0,218,243,49,33,162,228,89,0,110,248,85,29,121,223,98,0,185,237,247,29,109,225,241,0,107,245,78,32,26,226,96,
                0,158,241,133,32,207,226,173,0,212,242,241,28,180,223,194,0,20,243,201,30,117,224,178,0,235,243,172,31,252,224,151,
                0,248,239,171,31,0,226,213,0,60,202,179,30,247,250,210,0,120,208,143,34,140,246,255,0,27,206,85,30,46,241,255,
                0,135,203,179,32,137,249,245,0,38,202,89,30,9,249,252,0,30,203,104,30,28,245,255,0,238,203,167,32,152,245,255,
                0,249,206,227,33,124,244,255,0,221,205,40,34,237,248,255,0,174,204,114,33,75,246,255,0,153,206,118,31,109,241,255,
                0,192,206,228,32,186,242,255,0,202,224,180,28,247,26,191,0,156,224,135,25,45,28,174,0,211,225,160,28,17,27,181,
                0,122,225,166,29,221,25,209,0,77,11,206,27,80,225,255,0,41,226,224,33,151,237,57,0,59,211,126,33,44,5,165,
                0,50,244,24,30,186,22,144,211,57,31,118,27,145,16,239,0,152,38,114,28,235,248,131,0,126,10,119,31,128,231,106,
                211,181,204,188,29,223,7,26,0,76,224,52,33,165,235,0,0,92,223,71,32,93,234,0,0,234,9,107,31,106,230,129,
                211,132,10,184,30,61,228,186,175,110,9,244,29,221,226,231,108,207,208,60,33,40,6,120,0,126,207,183,32,140,6,89,
                0,120,242,246,28,151,26,85,131,200,39,48,28,166,247,122,0,91,43,27,25,73,246,98,0,111,32,29,26,144,19,255,
                0,142,247,230,26,47,29,0,0,237,228,207,32,55,252,42,211,31,3,123,30,38,255,110,211,195,25,192,28,3,2,206,
                139,11,225,138,33,173,236,17,0,121,223,199,32,62,235,0,0,60,222,110,31,19,234,0,0,41,222,183,30,109,233,0,
                0,179,10,249,30,38,229,161,211,196,9,104,30,174,227,206,158,176,11,200,28,28,226,241,0,238,209,74,33,92,6,145,
                0,83,206,253,31,218,6,60,0,174,205,253,30,144,7,49,0,97,247,105,27,149,28,7,0,67,248,56,28,156,27,27,
                17,134,242,155,29,148,24,114,211,145,40,176,27,101,246,118,0,27,42,209,26,117,247,100,0,4,43,15,26,1,247,98,
                0,23,35,109,23,235,20,255,0,223,34,155,24,189,19,255,0,217,33,156,25,118,19,255,0,137,31,225,26,14,18,255,
                0,37,23,243,28,175,1,170,211,222,17,39,30,79,244,255,211,138,3,177,31,19,229,122,0,163,5,74,31,108,228,167,
                0,233,7,129,31,254,229,139,211,241,5,195,30,98,227,197,0,54,6,11,31,205,227,189,0,224,6,220,29,91,226,235,
                0,39,11,15,29,74,226,241,0,247,237,37,29,101,26,112,0,59,247,73,28,136,27,30,0,166,236,235,29,108,24,112,
                0,80,239,51,29,72,26,107,0,49,241,173,29,139,24,114,211,128,242,83,29,117,25,102,211,202,222,166,32,231,5,59,
                0,207,219,41,33,212,0,146,0,190,224,179,32,210,2,12,211,181,222,12,33,92,255,94,211,166,26,223,28,42,255,246,
                0,115,27,182,28,209,0,228,0,23,3,247,31,221,229,100,0,247,3,246,31,172,230,97,0,197,7,151,31,62,230,132,
                211,233,8,150,31,77,231,108,211,227,6,40,30,165,226,227,0,45,6,157,30,60,227,204,0,154,248,43,28,172,27,26,
                0,2,248,252,27,228,27,21,0,16,235,204,30,215,21,114,0,42,236,60,30,131,23,111,0,188,239,112,30,75,22,115,
                211,20,241,192,29,86,24,115,211,169,251,45,29,146,24,124,0,81,248,9,29,140,25,82,0,215,247,165,29,161,23,135,
                211,214,243,122,29,204,24,109,211,131,12,31,30,209,227,186,0,163,12,61,30,8,228,180,0,62,14,169,30,91,229,143,
                0,104,14,190,30,174,229,138,0,36,15,18,31,166,231,123,0,95,15,23,31,30,232,124,0,158,11,94,31,137,231,109,
                211,172,11,96,31,166,231,107,211,152,245,185,28,228,26,54,0,160,248,50,28,163,27,27,0,106,11,203,29,10,227,216,
                0,139,13,126,30,139,228,161,0,19,15,1,31,213,230,126,0,138,11,73,31,140,230,126,211,22,251,232,31,50,241,165,
                0,79,253,131,31,14,245,165,211,71,9,99,29,215,9,10,0,244,24,165,28,154,4,168,0,148,7,176,29,226,6,8,
                211,66,236,255,32,162,240,185,0,185,226,168,33,146,240,118,0,237,233,240,32,81,244,173,211,108,227,99,33,70,244,157,
                211,28,214,20,34,28,248,214,0,210,218,172,33,106,249,208,211,69,252,121,29,131,23,155,0,35,248,202,29,28,23,149,
                211,138,26,145,28,22,4,182,0,198,27,147,28,157,2,201,0,137,51,113,61,123,50,180,159,181,158,180,181,158,181,143,
                123,114,50,121,60,1,144,1,73,13,27,90,103,39,51,91,37,102,15,2,49,13,90,82,91,26,37,0,3,4,3,5,
                4,3,9,5,6,8,1,7,9,6,12,9,7,2,10,11,10,5,12,5,9,12,20,17,16,17,18,13,19,21,14,25,
                21,19,15,25,24,23,17,25,17,21,25,29,31,26,34,31,29,32,34,27,31,34,32,28,35,36,40,42,37,41,43,40,
                46,43,41,38,44,45,44,43,46,47,48,39,52,55,54,56,57,50,59,55,56,58,59,51,54,55,58,63,65,60,67,65,
                63,66,67,61,70,67,66,64,65,69,68,69,70,65,67,69,74,75,71,74,77,75,78,80,74,76,80,73,77,80,76,84,
                85,81,85,86,81,87,84,82,88,85,87,89,92,93,95,96,90,95,94,96,100,94,95,97,98,91,97,100,98,94,100,97,
                101,104,105,105,104,106,110,109,103,106,109,110,112,119,116,117,118,113,118,119,113,120,118,114,118,117,114,116,119,120,124,125,
                121,124,127,125,130,127,124,122,128,129,128,127,130,126,131,123,127,132,131,125,63,60,126,61,63,62,52,49,62,53,52,70,
                57,53,66,50,57,160,116,145,161,120,146,162,114,163,163,123,131,113,59,117,117,56,114,115,182,183,184,164,183,184,183,182,
                184,147,164,185,115,186,165,185,186,165,186,148,187,188,166,187,166,113,187,149,188,37,108,102,42,111,108,47,103,111,38,54,
                44,44,58,48,48,51,39,37,26,40,40,30,41,41,35,45,45,28,38,13,32,27,18,36,32,22,28,36,14,4,19,19,
                10,24,24,2,15,60,6,1,60,7,6,64,11,7,68,2,11,75,3,0,76,8,3,76,1,8,167,129,150,150,129,151,
                169,121,144,189,136,190,152,189,190,152,190,171,191,74,192,193,191,192,193,192,152,193,152,194,172,193,194,173,101,153,107,173,
                174,102,154,91,177,92,178,178,92,155,179,89,141,90,33,95,95,29,99,99,26,98,98,26,91,13,82,16,16,84,20,20,
                81,14,71,0,14,133,134,136,71,14,134,139,72,195,139,195,196,197,198,196,197,196,195,197,157,198,140,158,157,142,101,199,
                142,199,200,199,159,200,62,49,2,49,38,15,38,28,15,3,8,9,11,12,7,6,9,8,10,4,5,11,10,12,16,17,
                13,20,21,17,24,25,19,14,21,20,23,18,17,15,22,25,22,23,25,33,34,29,26,31,30,36,31,32,27,34,33,35,
                30,31,36,35,31,45,46,41,40,43,42,44,48,43,45,44,46,47,42,43,47,43,48,49,52,54,52,53,55,53,57,55,
                56,55,57,58,55,59,60,65,64,61,67,63,70,69,67,68,64,69,62,68,70,75,77,76,74,80,77,79,80,78,72,78,
                74,73,80,79,87,85,84,83,86,88,88,86,85,93,92,94,99,100,95,96,94,92,93,94,97,98,100,99,104,107,109,102,
                108,107,108,111,109,108,109,107,103,109,111,106,104,109,112,115,119,120,119,118,129,130,124,125,127,126,129,128,130,128,132,127,
                126,127,131,121,125,60,125,126,63,126,123,61,62,70,53,70,66,57,66,61,50,138,116,160,145,120,161,146,114,162,113,51,
                59,117,59,56,114,56,50,201,112,202,203,201,202,203,202,204,147,203,204,147,204,143,186,115,183,164,148,186,164,186,183,205,
                119,206,165,149,205,165,205,206,166,137,113,37,42,108,42,47,111,47,39,103,38,49,54,44,54,58,48,58,51,40,26,30,
                41,30,35,45,35,28,13,18,32,18,23,36,23,22,36,22,15,28,14,0,4,19,4,10,24,10,2,60,64,7,64,68,
                11,68,62,2,71,75,0,75,76,3,76,73,1,139,129,167,151,124,168,168,121,169,170,156,81,74,71,136,71,133,136,207,
                208,170,207,170,81,207,171,208,209,72,210,211,209,210,211,210,212,140,211,212,140,212,172,142,153,101,174,175,107,175,154,107,
                90,176,82,96,177,176,92,179,155,90,27,33,95,33,29,99,29,26,16,82,84,20,84,81,14,81,134,156,134,81,134,133,
                71,136,134,135,88,155,179,82,176,177,91,175,97,97,174,93,93,142,89,86,213,214,215,216,214,215,214,213,140,172,216,140,
                216,215,170,208,190,170,190,136,208,171,190,135,170,136,79,168,169,79,151,168,72,139,167,103,166,110,110,217,218,110,218,106,
                217,165,218,106,219,220,106,220,105,219,164,220,105,221,222,105,222,101,221,223,224,221,224,222,223,143,224,132,146,162,128,145,
                161,122,138,160,179,83,88,87,155,88,82,178,87,93,174,173,93,173,153,86,214,225,216,194,152,216,152,225,216,225,214,216,
                172,194,86,225,226,225,152,171,225,171,226,79,144,73,78,151,79,167,78,72,166,188,227,166,227,110,188,149,227,106,218,228,
                218,165,148,218,148,228,105,220,229,220,164,230,220,230,229,164,147,230,162,131,132,161,132,128,122,145,128,137,103,51,202,112,
                231,202,231,232,202,232,204,143,204,232,143,232,158,233,83,234,180,235,233,180,233,234,180,234,159,158,235,180,199,101,222,181,
                159,199,181,199,222,181,222,224,224,143,181,144,121,1,163,114,123,115,112,201,115,201,182,203,184,182,203,182,201,203,147,184,
                206,119,115,206,115,185,165,206,185,113,119,205,113,205,187,205,149,187,192,74,136,192,136,189,152,192,189,210,72,74,210,74,
                191,212,210,191,212,191,193,172,212,193,173,104,101,107,104,173,102,107,154,236,112,138,236,138,237,238,236,237,238,237,239,157,
                238,239,138,122,240,138,240,237,241,239,237,241,237,240,241,157,239,139,196,240,139,240,122,196,198,241,196,241,240,198,157,241,
                195,72,209,197,195,209,197,209,211,197,211,140,197,140,157,242,83,233,242,233,235,242,235,243,140,243,235,140,235,158,231,112,
                236,231,236,238,231,238,232,232,238,157,232,157,158,234,83,141,234,141,244,159,234,244,141,89,245,141,245,244,245,159,244,142,
                200,245,142,245,89,200,159,245,138,112,116,145,116,120,146,120,114,139,122,129,151,129,124,168,124,121,81,86,226,81,226,207,
                226,171,207,90,96,176,96,92,177,92,89,179,156,135,134,91,154,175,97,175,174,93,153,142,86,83,242,86,242,213,243,215,
                213,243,213,242,243,140,215,135,156,170,103,137,166,110,227,217,227,149,165,227,165,217,106,228,219,228,148,164,228,164,219,105,
                229,221,229,230,223,229,223,221,230,147,143,230,143,223,179,141,83,87,178,155,82,177,178,79,169,144,78,150,151,167,150,78,
                162,163,131,161,146,132,122,160,145,
            },
            // 12-13 (QV, review round 11): river fitted to its original footprint. 建议
            4 => new byte[] {
                247,139,39,168,6,90,19,167,0,104,245,140,9,79,33,8,0,11,219,250,1,80,254,188,0,235,7,132,31,79,33,122,
                211,200,213,160,28,90,19,229,0,127,219,68,19,45,235,0,0,99,4,96,16,76,224,255,0,73,34,242,23,80,254,106,
                0,73,243,134,37,17,1,167,211,75,250,48,3,66,28,190,0,86,0,149,254,20,20,147,0,211,23,150,254,8,15,98,
                0,234,35,193,0,182,16,163,0,80,31,177,6,36,26,255,0,53,18,63,7,190,31,41,0,214,2,81,8,21,34,221,
                0,44,43,64,3,19,10,40,0,254,223,148,254,189,245,64,0,191,235,0,7,164,27,135,0,189,226,128,4,139,18,142,
                0,16,221,192,2,209,7,55,0,51,232,149,254,253,235,255,0,104,40,113,20,143,3,2,0,40,44,182,15,195,9,25,
                0,143,43,188,10,112,15,40,0,213,37,218,2,152,237,98,0,190,39,54,10,37,242,103,0,73,38,209,17,71,248,132,
                0,252,3,162,27,126,37,184,0,170,254,220,21,71,39,159,0,88,249,75,15,126,37,27,0,80,36,220,12,126,25,255,
                0,253,28,41,20,202,30,145,0,123,18,210,26,111,33,0,145,197,209,18,23,112,15,213,0,43,209,182,15,195,9,179,
                0,235,212,27,8,143,3,252,0,217,234,124,14,111,33,100,0,87,224,41,20,202,30,147,0,3,217,50,25,126,25,255,
                0,12,224,16,13,100,229,189,0,123,231,195,5,246,224,213,0,10,215,123,5,71,248,81,0,149,213,54,10,37,242,0,
                0,126,215,48,15,152,237,0,0,210,12,112,11,99,223,224,0,216,21,195,5,246,224,92,0,71,29,186,0,100,229,160,
                0,170,254,16,4,218,218,132,0,193,1,161,10,121,220,201,0,67,32,108,27,209,7,62,211,148,17,173,31,164,27,0,
                209,125,250,253,32,21,34,58,208,30,235,19,33,190,31,61,0,3,222,93,31,36,26,229,0,39,210,237,27,19,10,212,
                0,247,209,224,25,147,254,192,0,194,213,172,22,131,243,56,0,118,227,59,19,11,230,177,0,80,238,173,18,234,225,196,
                0,27,250,156,17,10,224,134,0,95,12,236,18,225,228,187,0,107,21,109,21,84,236,95,0,72,29,44,23,144,245,107,
                0,82,247,220,38,44,10,215,211,253,252,78,38,20,20,248,211,8,3,125,35,66,28,183,211,121,25,28,29,29,255,213,
                211,233,12,218,33,29,0,78,211,20,255,188,36,217,0,30,211,45,234,12,38,144,6,91,211,163,224,154,36,64,12,135,
                0,105,217,13,33,182,16,243,0,160,234,108,35,72,251,178,0,157,226,27,31,162,244,208,0,119,221,43,25,221,238,8,
                0,11,247,156,34,235,247,236,211,196,251,103,29,222,237,48,211,134,0,188,22,127,229,171,211,61,4,151,32,146,246,119,
                211,55,18,101,28,159,245,255,211,5,9,14,26,74,236,104,194,163,238,37,31,191,240,163,211,77,244,156,24,194,230,11,
                0,143,231,129,25,39,234,185,0,33,224,238,34,96,0,0,0,183,216,74,29,79,249,147,0,20,215,46,32,186,5,154,
                0,193,237,183,38,64,17,101,204,93,228,247,35,19,23,126,0,193,243,219,36,90,27,63,20,171,5,69,37,169,10,50,
                211,141,12,105,35,119,20,148,211,188,20,19,33,181,9,196,211,253,31,247,15,66,238,0,0,234,31,187,7,90,232,70,
                0,149,22,160,13,56,229,123,0,55,246,73,11,168,220,135,0,206,242,127,4,101,220,86,0,5,234,46,12,223,223,190,
                0,144,209,78,18,197,247,189,0,38,209,246,12,160,253,232,0,64,207,50,21,48,4,155,0,78,228,82,27,226,32,101,
                0,100,238,109,21,20,37,28,0,62,244,54,28,87,37,0,0,14,39,49,18,70,21,230,0,127,37,137,23,195,14,188,
                173,133,10,127,4,101,220,200,0,105,221,187,7,90,232,115,0,86,221,99,2,66,238,6,0,69,214,49,18,70,21,233,
                0,212,215,245,9,195,14,134,0,207,223,76,12,208,25,255,0,239,14,109,21,20,37,48,0,22,9,163,14,87,37,92,
                0,5,25,190,13,226,32,83,0,45,44,246,12,160,253,140,0,19,46,158,7,48,4,131,0,196,43,186,4,197,247,98,
                0,151,232,149,254,181,9,67,0,199,240,222,255,119,20,98,0,63,38,149,254,186,5,71,0,146,9,80,1,90,27,220,
                0,246,24,107,0,19,23,164,0,60,18,93,22,217,25,46,211,147,18,43,22,191,25,49,211,24,30,191,27,87,10,128,
                211,177,33,156,254,53,235,56,0,143,39,163,254,170,243,74,0,95,43,31,0,189,254,123,0,109,240,37,255,125,223,124,
                0,105,251,168,254,144,220,99,0,69,19,171,254,246,223,56,0,68,7,165,254,194,220,204,0,148,230,23,0,97,229,255,
                0,86,24,80,31,50,15,209,211,60,20,149,32,88,19,149,211,64,30,94,28,184,9,119,211,47,30,22,28,24,10,124,
                211,155,30,229,27,133,10,126,211,221,30,19,28,108,10,122,211,243,31,46,27,74,12,153,211,109,33,255,25,37,16,254,
                211,114,33,169,24,89,20,255,117,142,32,93,23,78,24,255,175,38,31,239,22,218,25,255,98,109,31,204,22,252,25,255,
                116,41,19,94,31,251,25,10,68,161,14,197,32,220,25,34,97,105,16,120,32,6,26,9,115,95,15,70,33,130,24,50,
                126,48,14,23,33,8,26,37,125,64,29,211,25,250,25,237,73,86,24,245,24,11,18,189,211,42,24,14,25,24,18,187,
                211,0,26,21,24,242,20,214,211,116,251,175,18,47,225,129,0,248,3,16,17,220,224,255,0,63,254,234,20,144,227,147,
                211,18,2,48,20,106,227,245,211,53,6,232,20,51,229,253,0,19,3,234,21,93,229,226,211,45,250,181,23,39,230,14,
                0,173,253,44,23,202,229,94,211,22,10,201,23,238,233,118,0,61,8,192,25,170,235,103,211,35,248,19,27,105,234,0,
                0,108,250,138,28,150,236,14,211,100,7,119,26,123,236,97,211,177,14,240,23,79,236,133,0,184,234,5,28,25,237,183,
                0,130,241,213,27,175,235,32,0,253,236,212,29,54,239,164,211,216,239,192,29,158,238,103,211,78,233,32,31,120,242,234,
                0,101,236,35,31,121,241,201,211,236,8,47,26,126,236,103,211,143,9,49,26,214,236,108,211,102,20,166,23,75,239,146,
                0,117,19,177,25,4,242,213,211,85,25,9,25,149,245,137,0,69,22,123,26,153,245,194,211,192,234,106,35,64,251,181,
                0,184,234,82,35,10,251,183,0,202,237,55,35,109,250,247,211,253,236,231,32,20,245,237,211,201,27,130,25,81,249,192,
                0,160,26,81,27,58,252,218,211,190,234,115,35,92,251,179,0,144,237,34,36,62,253,213,211,111,32,7,25,123,254,139,
                0,241,28,20,27,204,254,194,211,158,234,123,35,136,251,174,0,95,234,233,36,174,1,93,211,18,229,118,36,107,3,0,
                0,234,231,89,37,44,5,42,211,64,229,77,37,128,9,75,0,255,231,184,37,221,7,74,211,239,33,140,24,245,255,81,
                0,70,33,175,25,17,3,44,211,21,39,148,21,64,4,0,0,98,36,228,23,169,5,0,211,81,39,154,21,193,7,11,
                0,242,36,241,23,9,14,175,211,90,39,90,21,94,13,124,0,216,237,183,38,47,17,102,211,155,237,176,38,206,16,102,
                211,249,232,242,37,109,15,116,0,253,37,217,21,210,16,220,0,66,235,252,37,204,18,73,0,240,237,181,38,73,17,103,
                211,177,14,202,33,136,23,79,211,153,18,209,32,21,21,110,211,112,33,49,25,171,18,255,211,162,36,14,24,14,15,206,
                211,200,34,31,23,145,20,255,0,159,34,183,21,87,23,255,0,43,29,25,24,114,27,213,0,109,30,184,21,244,27,223,
                0,255,245,53,37,150,25,117,211,58,243,212,36,52,27,65,0,93,23,185,23,52,32,43,0,126,243,190,36,124,27,59,
                0,124,247,134,36,147,27,68,211,187,246,2,33,131,33,0,0,87,17,21,25,155,34,1,0,48,248,59,31,72,35,12,
                0,115,17,172,31,184,27,0,211,153,15,26,28,102,33,0,211,185,250,246,32,18,34,64,211,90,4,156,27,99,37,180,
                0,39,6,198,29,47,35,157,211,208,3,186,27,110,37,185,0,242,24,121,24,237,25,149,211,202,18,194,27,237,25,24,
                211,83,31,127,24,133,20,255,211,44,29,242,23,230,21,255,211,9,27,175,22,209,25,209,211,178,26,188,22,218,25,201,
                211,177,18,162,32,35,21,110,211,225,15,39,29,219,25,32,211,58,33,182,21,223,24,255,0,202,13,166,33,175,24,70,
                211,198,12,100,33,80,26,59,211,6,37,216,23,142,14,189,211,177,30,52,23,127,24,255,211,49,108,48,135,21,17,132,
                98,48,47,133,46,98,97,48,97,49,48,6,45,49,45,108,49,97,60,49,60,6,49,45,46,108,133,134,108,133,128,134,
                108,134,48,25,128,47,131,98,132,131,41,98,21,135,131,41,99,98,99,97,98,99,59,97,59,60,97,157,158,6,157,6,
                60,157,159,160,157,160,158,159,78,160,161,61,6,161,6,158,161,158,160,161,160,162,78,162,160,61,45,6,61,96,45,96,
                46,45,59,83,60,163,157,60,163,60,83,163,164,159,163,159,157,164,78,159,96,95,46,95,47,46,46,133,108,25,129,128,
                21,11,17,21,131,132,135,41,131,134,132,48,110,135,17,109,40,41,40,99,41,40,58,99,58,59,99,58,84,59,84,83,
                59,165,61,161,166,81,165,166,165,161,166,161,162,162,78,166,83,167,163,168,164,163,168,163,167,77,78,164,77,164,168,169,
                81,166,169,166,78,169,78,77,62,96,61,170,62,61,170,61,165,81,170,165,94,95,96,62,94,96,84,171,172,84,172,83,
                171,173,174,171,174,172,173,82,174,167,83,172,168,167,172,168,172,174,77,168,174,77,174,82,94,26,95,26,25,95,25,47,
                95,47,128,133,130,122,129,109,135,110,93,137,136,110,43,109,43,44,109,44,40,109,44,5,40,5,58,40,5,75,58,75,
                84,58,75,74,84,175,171,84,175,84,74,175,176,173,175,173,171,176,82,173,177,81,169,79,177,169,79,169,77,178,81,177,
                79,80,178,79,178,177,179,62,170,170,81,178,170,178,180,170,180,179,80,180,178,82,76,77,76,79,77,181,63,62,181,62,
                179,181,179,180,181,180,182,80,182,180,63,94,62,63,27,94,27,26,94,73,183,184,185,186,184,185,184,183,185,76,82,185,
                82,186,73,184,175,73,175,74,186,176,175,186,175,184,186,82,176,27,117,26,117,119,26,119,25,26,119,130,129,130,119,118,
                119,129,25,2,42,17,42,110,17,42,43,110,42,101,43,101,100,43,100,44,43,100,57,44,57,5,44,57,75,5,57,86,
                75,86,74,75,86,85,74,85,73,74,69,68,79,68,80,79,76,69,79,68,67,80,187,63,181,187,181,182,187,182,188,67,
                188,182,67,182,80,73,189,183,189,190,185,189,185,183,8,76,185,8,185,190,8,69,76,7,63,187,7,187,191,192,191,187,
                192,187,188,67,192,188,7,27,63,7,22,27,22,117,27,189,73,193,190,189,193,190,193,194,8,190,194,8,194,70,195,193,
                73,195,73,85,195,196,194,195,194,193,196,70,194,23,118,117,118,119,117,22,23,117,122,130,16,16,12,122,12,124,122,124,
                11,122,20,2,17,120,20,17,36,42,2,20,36,2,36,101,42,35,102,101,102,100,101,36,35,101,102,56,100,56,57,100,
                56,86,57,56,87,86,87,85,86,87,71,85,71,197,195,71,195,85,197,198,196,197,196,195,198,70,196,69,91,68,8,64,
                69,64,91,69,68,93,67,68,91,93,199,7,191,200,199,191,200,191,192,67,50,200,67,200,192,67,93,50,70,64,8,7,
                199,201,7,201,22,199,200,202,199,202,201,200,50,202,203,22,201,203,201,202,203,202,204,203,204,107,50,204,202,23,22,203,
                23,203,205,107,205,203,88,206,207,206,64,70,206,70,207,71,208,197,208,88,207,208,207,198,208,198,197,207,70,198,24,118,
                23,106,23,205,106,205,209,107,209,205,106,24,23,24,16,118,24,0,16,0,12,16,0,13,12,13,124,12,13,14,124,14,
                123,124,123,10,124,10,11,124,120,19,20,19,112,20,112,36,20,121,19,120,10,121,120,112,35,36,112,111,35,111,34,35,
                34,102,35,34,55,102,55,56,102,55,87,56,72,71,87,55,72,87,89,210,208,89,208,71,210,88,208,72,89,71,91,92,
                93,64,65,91,91,65,92,88,211,206,211,65,64,211,64,206,212,151,213,92,212,213,92,213,137,214,144,107,214,107,215,143,
                214,215,106,216,217,216,144,145,216,145,217,218,32,219,147,153,218,147,218,219,90,220,211,90,211,88,220,65,211,89,221,210,
                221,90,88,221,88,210,106,31,24,31,0,24,32,218,222,153,33,222,153,222,218,32,31,106,31,13,0,116,14,13,31,116,
                13,115,15,14,15,123,14,116,115,14,15,9,123,9,121,123,121,10,123,113,112,19,121,18,19,18,113,19,113,111,112,9,
                18,121,113,38,111,38,39,111,39,34,111,39,4,34,4,55,34,4,72,55,4,54,72,54,89,72,54,53,89,53,223,221,
                53,221,89,223,90,221,51,150,152,50,141,142,65,66,92,33,153,51,90,224,220,224,66,65,224,65,220,51,148,150,148,51,
                153,53,225,223,225,52,90,225,90,223,52,224,90,52,66,224,32,116,31,114,32,222,114,222,226,33,226,222,114,116,32,114,
                115,116,114,29,115,29,30,115,30,15,115,30,1,15,1,9,15,1,18,9,18,37,113,37,38,113,1,37,18,103,39,38,
                37,104,38,104,103,38,103,54,39,54,4,39,103,53,54,105,227,225,105,225,53,227,52,225,103,105,53,3,228,51,3,51,
                66,229,33,51,229,51,228,3,229,228,230,3,66,230,66,52,231,33,229,231,229,232,231,232,28,3,232,229,114,226,231,114,
                231,28,226,33,231,28,233,227,28,227,105,233,52,227,233,28,232,233,232,230,233,230,52,232,3,230,28,29,114,28,105,29,
                105,104,29,104,30,29,104,37,30,37,1,30,104,105,103,148,153,234,148,234,235,234,125,235,144,236,237,156,126,237,156,237,
                236,139,141,138,146,153,147,127,140,139,155,126,154,146,238,239,126,125,239,126,239,238,240,149,241,137,240,241,137,241,125,134,
                128,21,21,128,11,128,129,11,129,122,11,11,10,17,10,120,17,21,132,134,135,109,41,93,92,137,118,16,130,138,141,50,
                93,136,138,138,50,93,106,209,216,209,107,144,209,144,216,32,106,242,32,242,219,242,147,219,106,217,242,145,147,242,145,242,
                217,151,212,243,151,243,152,212,92,243,244,152,243,92,66,244,92,244,243,51,152,244,66,51,244,215,107,245,143,215,245,143,
                245,142,107,204,245,204,50,142,204,142,245,239,234,153,239,153,146,239,125,234,148,235,241,148,241,149,235,125,241,142,127,143,
                154,126,156,146,145,246,146,246,238,126,238,246,145,144,237,145,237,246,237,126,246,139,140,141,136,139,138,140,142,141,146,147,
                145,149,150,148,151,149,240,151,240,213,137,213,240,149,152,150,151,152,149,127,142,140,155,139,125,139,136,125,136,137,125,154,
                143,127,127,155,154,144,214,236,143,156,236,143,236,214,155,125,126,155,127,139,154,156,143,
            },
            // 12-13 (QV, review round 11): chunk fitted to its original footprint. 建议
            5 => new byte[] {
                244,45,213,235,254,223,5,199,0,61,213,247,254,246,5,196,0,30,213,204,254,202,5,201,0,36,213,213,254,236,5,199,
                0,45,213,196,254,251,5,198,0,35,213,195,254,221,5,200,0,57,213,218,254,14,6,196,0,55,213,205,254,19,6,196,
                0,37,213,204,254,245,5,199,0,50,251,215,254,106,40,148,0,65,251,209,254,105,40,149,0,30,251,209,254,99,40,147,
                0,34,251,200,254,99,40,147,0,49,251,202,254,107,40,148,0,56,251,197,254,98,40,148,0,44,251,194,254,88,40,148,
                0,99,40,207,254,233,4,106,0,102,40,212,254,211,4,107,0,96,40,200,254,219,4,106,0,87,40,211,254,251,4,104,
                0,84,40,195,254,233,4,105,0,93,40,201,254,238,4,105,0,253,226,17,15,20,2,73,0,9,227,22,15,19,2,73,
                0,243,226,16,15,22,2,72,0,234,226,21,15,23,2,71,0,252,226,11,15,30,2,72,0,244,226,2,15,53,2,70,
                0,180,29,208,254,67,218,163,0,180,29,195,254,85,218,164,0,169,29,201,254,67,218,162,0,193,29,200,254,79,218,164,
                0,202,29,214,254,80,218,165,0,40,229,204,254,48,212,59,0,11,229,195,254,76,212,60,0,18,229,207,254,53,212,60,
                0,255,228,205,254,74,212,60,0,30,229,197,254,57,212,59,0,14,229,200,254,57,212,60,0,115,226,164,18,99,253,164,
                0,123,226,173,18,57,253,168,0,114,226,168,18,76,253,166,0,109,226,159,18,50,253,169,0,123,0,75,33,161,25,129,
                0,153,0,107,33,145,25,128,0,153,0,99,33,153,25,128,0,128,0,95,33,145,25,129,0,126,0,100,33,130,25,129,
                0,149,0,111,33,130,25,128,0,86,0,63,33,133,25,130,0,59,0,64,33,94,25,131,0,55,36,77,41,139,252,60,
                0,70,36,74,41,120,252,62,0,54,36,86,41,127,252,61,0,67,36,82,41,98,252,64,0,72,36,75,41,97,252,64,
                0,65,36,85,41,116,252,62,0,54,36,87,41,103,252,64,0,222,27,11,33,127,217,236,104,230,27,21,33,139,217,237,
                107,200,27,5,33,119,217,234,105,217,27,21,33,130,217,236,108,216,27,30,33,146,217,237,111,13,239,204,16,134,212,2,
                0,22,239,215,16,150,212,3,0,29,239,199,16,125,212,3,0,254,238,201,16,148,212,1,0,214,230,238,12,245,13,70,
                0,230,230,244,12,240,13,70,0,206,230,229,12,252,13,70,0,188,230,234,12,221,13,69,0,154,239,177,11,163,22,213,
                0,96,239,194,11,91,22,206,0,152,239,191,11,146,22,213,0,65,239,208,11,35,22,201,0,153,239,203,11,134,22,213,
                0,66,250,167,19,182,27,191,0,63,250,144,19,197,27,191,0,82,250,136,19,226,27,189,0,46,252,228,29,172,23,200,
                0,28,252,233,29,146,23,202,0,177,250,140,30,24,20,255,179,181,250,143,30,1,20,255,182,181,250,135,30,47,20,255,
                174,20,228,99,19,185,254,144,0,10,228,108,19,181,254,144,0,255,227,102,19,195,254,142,0,0,228,109,19,170,254,144,
                0,238,227,95,19,197,254,141,0,245,227,103,19,184,254,142,0,106,226,100,15,126,2,54,0,119,226,99,15,133,2,54,
                0,131,226,93,15,132,2,55,0,97,226,200,14,62,3,41,0,99,226,211,14,31,3,44,0,92,226,219,14,21,3,44,
                0,78,226,204,14,45,3,41,0,64,226,192,14,55,3,40,0,36,228,104,19,172,254,146,0,13,228,102,19,190,254,143,
                0,33,228,111,19,152,254,147,0,47,228,116,19,144,254,148,0,54,228,111,19,170,254,146,0,41,228,115,19,111,254,151,
                0,53,246,224,27,231,12,211,211,57,246,230,27,193,12,207,211,45,246,223,27,210,12,209,211,46,246,215,27,234,12,211,
                211,216,219,206,8,172,1,108,0,189,232,187,17,231,232,155,0,181,232,180,17,227,232,156,0,255,233,203,7,111,212,0,
                0,4,222,223,5,5,10,0,0,6,222,238,5,249,9,0,0,253,221,241,5,233,9,0,0,104,18,88,37,18,11,255,
                202,103,18,96,37,8,11,255,203,102,18,99,37,244,10,255,204,20,32,52,37,247,234,49,0,49,237,172,23,152,5,179,
                211,27,233,105,13,44,12,87,0,31,233,110,13,33,12,87,0,75,233,107,13,82,12,87,0,81,233,113,13,76,12,87,
                0,182,227,182,8,190,232,197,0,56,13,158,34,148,4,80,211,118,15,243,35,52,8,152,211,9,9,130,30,41,243,242,
                211,167,242,95,22,172,240,11,211,160,233,37,18,131,233,144,0,228,242,209,19,184,17,253,0,232,233,157,15,152,10,108,
                0,215,219,208,8,161,1,109,0,207,219,201,8,149,1,110,0,205,219,197,8,136,1,111,0,197,219,181,8,126,1,113,
                0,201,232,194,17,232,232,155,0,104,18,92,37,14,11,255,203,102,18,99,37,1,11,255,204,23,32,48,37,246,234,50,
                0,13,32,56,37,250,234,49,0,7,32,58,37,252,234,49,0,115,5,230,24,250,214,80,105,107,5,232,24,254,214,81,
                107,115,5,241,24,4,215,81,108,119,5,246,24,12,215,82,110,119,5,251,24,20,215,83,113,50,237,163,23,202,5,177,
                211,50,237,167,23,190,5,177,211,46,237,170,23,177,5,178,211,52,237,173,23,169,5,178,211,191,219,220,6,150,4,54,
                0,254,27,112,31,148,217,236,0,47,29,87,34,226,222,255,0,228,251,214,29,46,23,212,0,250,251,248,29,64,23,209,
                0,102,249,247,28,178,18,255,211,43,250,53,30,83,19,255,211,83,253,209,31,164,22,187,0,107,16,10,34,151,13,247,
                0,225,9,115,35,6,18,144,0,152,6,170,23,34,215,71,0,224,27,101,31,129,217,233,0,98,253,222,31,141,22,187,
                0,103,253,225,31,135,22,187,0,89,253,216,31,160,22,187,0,89,253,217,31,147,22,187,0,71,250,78,30,83,19,255,
                211,57,250,69,30,86,19,255,211,57,250,68,30,87,19,255,211,45,250,55,30,84,19,255,211,218,9,118,35,8,18,143,
                0,209,9,120,35,10,18,143,0,189,9,118,35,18,18,142,0,47,29,88,34,227,222,255,0,44,29,105,34,14,223,255,
                0,42,29,106,34,17,223,255,0,246,2,4,24,185,214,104,0,244,2,9,24,189,214,105,0,234,2,9,24,196,214,106,
                0,222,2,9,24,202,214,107,0,245,27,110,31,137,217,235,0,244,27,110,31,137,217,235,0,12,248,24,24,176,19,255,
                0,8,248,18,24,173,19,255,0,59,247,187,25,187,16,255,211,57,247,184,25,185,16,255,211,46,23,244,37,208,3,153,
                0,0,23,123,37,25,1,126,0,53,19,236,36,19,6,180,211,249,18,77,36,136,2,133,211,115,22,73,38,165,7,216,
                0,75,18,86,37,220,10,255,211,46,0,63,24,69,222,247,211,214,5,141,25,252,217,163,211,64,235,228,18,162,8,139,
                0,39,241,252,20,19,14,162,0,106,236,188,21,237,6,163,211,200,238,147,22,28,9,136,211,74,250,80,30,84,19,255,
                211,214,9,119,35,10,18,143,0,187,9,119,35,9,18,141,0,186,9,118,35,16,18,141,0,45,29,103,34,10,223,255,
                0,246,2,3,24,184,214,104,0,242,2,9,24,190,214,105,0,180,5,77,34,142,19,105,0,186,10,38,35,182,13,121,
                211,88,253,63,31,129,18,218,211,84,252,234,30,167,18,243,211,104,241,111,20,216,230,46,0,47,237,207,19,85,236,55,
                0,250,241,81,21,84,235,0,211,174,239,250,20,80,238,0,211,0,234,160,20,228,248,239,0,243,237,108,21,35,245,158,
                211,103,232,110,21,204,1,169,0,69,235,198,22,18,4,191,211,117,22,63,38,196,7,218,0,7,3,4,24,181,214,103,
                0,120,22,66,38,191,7,217,0,120,22,72,38,183,7,217,0,120,22,74,38,175,7,216,0,96,232,102,21,237,1,167,
                0,98,232,107,21,228,1,167,0,65,235,193,22,47,4,189,211,66,235,195,22,43,4,190,211,97,232,100,21,243,1,167,
                0,67,235,191,22,56,4,189,211,99,232,108,21,216,1,168,0,67,235,197,22,23,4,191,211,98,232,107,21,222,1,168,
                0,67,235,196,22,33,4,190,211,125,25,17,37,193,248,102,0,56,22,195,35,165,247,133,211,203,27,254,35,126,236,19,
                0,17,24,231,34,209,237,42,211,220,25,215,32,70,220,203,211,176,243,196,21,141,16,251,0,199,244,107,24,247,14,240,
                211,98,232,98,21,249,1,167,0,68,235,188,22,66,4,189,211,117,22,68,38,190,7,217,0,120,22,74,38,166,7,216,
                0,29,20,15,119,105,128,139,32,152,139,152,153,152,59,153,11,78,71,51,10,19,154,80,155,83,157,156,83,156,154,83,
                154,155,107,156,157,124,2,135,158,155,80,158,80,50,158,83,155,65,28,33,111,124,110,131,123,75,159,160,45,159,45,10,
                159,115,160,55,17,32,92,95,25,28,161,162,161,142,60,161,60,162,68,27,93,2,3,0,5,3,2,4,8,5,6,3,
                8,9,13,10,11,13,9,15,13,12,16,18,17,21,16,19,18,16,21,23,22,26,22,24,26,34,38,37,35,38,36,37,
                38,33,41,40,42,47,46,44,49,46,50,43,46,49,56,53,51,54,56,55,61,58,60,59,61,62,63,66,64,69,67,70,
                71,73,72,75,74,73,87,86,85,86,89,88,96,94,95,93,96,97,98,100,99,102,101,98,100,101,103,104,106,107,132,41,
                133,134,42,135,2,34,5,42,40,109,35,111,66,65,33,35,29,37,30,30,33,28,29,18,20,31,17,18,15,20,14,14,
                21,10,15,4,5,12,7,4,69,72,67,67,74,68,112,7,69,1,6,112,10,45,9,9,43,11,50,80,49,49,79,43,
                79,77,78,80,76,77,71,78,73,73,77,75,47,48,164,47,164,163,82,163,164,50,47,166,50,166,165,81,165,166,88,91,
                86,86,92,99,99,92,84,88,41,39,89,40,41,93,67,68,97,70,67,90,96,91,91,95,92,82,167,168,82,168,81,167,
                106,168,81,169,170,81,170,83,169,104,170,45,160,171,45,171,44,160,115,171,44,172,173,44,173,48,172,116,173,139,153,174,
                139,174,118,153,59,174,140,175,176,140,176,141,175,62,176,177,63,178,143,177,178,143,178,144,179,64,180,179,180,146,179,146,
                145,100,87,85,148,106,149,150,105,119,32,28,182,32,182,181,58,181,182,17,52,16,16,51,19,121,27,120,123,26,122,95,
                24,25,94,27,24,23,98,22,22,98,24,24,84,25,76,183,184,76,184,77,185,186,184,185,184,183,185,107,186,108,1,151,
                5,34,15,34,29,15,187,57,188,187,188,190,187,190,189,125,126,189,125,189,190,191,57,187,189,192,117,189,117,191,189,191,
                187,126,192,189,127,105,125,146,193,194,193,128,127,193,127,194,40,129,136,40,87,103,71,69,7,11,43,78,43,79,78,71,
                7,11,183,76,80,183,80,154,183,154,156,183,156,185,107,185,156,77,130,75,131,130,196,131,196,195,195,196,198,195,198,197,
                147,197,198,92,25,84,68,120,27,0,3,1,5,8,3,4,7,8,6,8,7,6,1,3,11,12,13,14,10,13,15,14,
                13,20,18,21,24,27,26,29,30,31,28,31,30,28,32,31,34,36,38,33,38,35,48,47,44,45,44,46,47,50,46,45,
                46,43,52,56,51,57,56,54,55,56,52,57,53,56,59,58,61,72,73,74,99,85,86,87,89,86,93,94,96,84,98,99,
                98,101,100,39,41,132,133,42,134,2,36,34,66,109,136,66,63,35,63,65,35,29,34,37,30,37,33,29,31,18,31,32,
                17,14,20,21,10,21,19,15,12,4,12,11,7,69,71,72,67,72,74,70,114,113,9,45,43,49,80,79,79,80,77,73,
                78,77,166,47,163,81,166,163,81,163,82,158,50,165,83,158,165,83,165,81,88,90,91,86,91,92,88,89,41,89,87,40,
                93,97,67,90,97,96,91,96,95,82,199,167,199,105,106,199,106,167,81,168,169,168,106,104,168,104,169,83,170,157,104,107,
                157,104,157,170,172,44,200,116,172,200,116,200,137,201,48,202,201,202,138,201,138,117,118,203,175,118,175,140,203,62,175,65,
                63,177,65,177,204,177,143,204,205,64,179,144,205,179,144,179,145,99,100,85,100,103,87,147,106,148,106,105,150,182,28,162,
                60,58,182,60,182,162,152,32,181,58,59,152,58,152,181,17,55,52,16,52,51,122,26,121,95,94,24,94,93,27,23,102,
                98,24,98,84,90,88,39,114,97,151,97,90,39,1,114,151,64,136,129,48,206,164,208,82,164,208,164,206,208,206,207,207,
                126,208,82,209,199,209,125,105,209,105,199,108,97,39,23,131,102,42,124,135,210,64,129,210,129,211,212,210,211,212,211,213,
                128,212,213,129,103,214,129,214,211,215,213,211,215,211,214,215,128,213,103,216,214,217,215,214,217,214,216,119,128,215,119,215,
                217,139,55,32,124,36,2,110,66,111,111,36,124,124,42,110,51,218,159,51,159,10,218,115,159,65,219,161,65,161,28,219,
                142,161,0,1,133,1,132,133,2,0,135,0,134,135,109,66,110,110,42,109,35,36,111,112,6,7,112,69,113,113,1,112,
                218,51,220,218,220,137,218,137,115,200,44,171,137,200,171,137,171,115,221,53,222,221,222,138,221,138,116,202,48,173,202,173,
                116,202,116,138,54,55,118,55,139,118,57,54,141,54,140,141,61,60,144,60,143,144,62,61,146,61,145,146,102,223,224,102,
                224,101,223,225,226,223,226,224,225,149,226,102,227,223,227,228,225,227,225,223,228,148,149,228,149,225,101,229,216,101,216,103,
                229,230,217,229,217,216,230,119,217,101,231,229,231,232,230,231,230,229,232,150,119,232,119,230,120,74,121,121,26,27,122,75,
                123,123,23,26,188,57,233,188,233,234,188,234,190,125,190,234,125,234,127,141,235,233,141,233,57,236,234,233,236,233,235,236,
                127,234,141,176,235,176,62,237,176,237,236,176,236,235,237,127,236,237,62,146,237,146,194,127,237,194,180,64,210,193,146,180,
                193,180,210,193,210,212,212,128,193,128,105,127,40,103,129,184,238,130,184,130,77,186,239,238,186,238,184,186,107,239,130,238,
                196,239,198,196,239,196,238,107,147,198,107,198,239,240,102,131,240,131,195,241,240,195,241,195,197,147,241,197,131,75,130,68,
                74,120,132,1,108,108,39,132,134,0,133,133,41,42,136,64,66,109,40,136,113,69,70,114,1,113,51,53,242,51,242,220,
                137,220,242,53,221,242,116,137,242,116,242,221,222,53,243,222,243,117,222,117,138,53,57,191,53,191,243,191,117,243,140,54,
                118,118,174,203,174,59,62,174,62,203,143,60,142,219,65,204,219,204,143,219,143,142,145,61,144,178,63,64,178,64,205,144,
                178,205,227,102,240,228,227,240,228,240,241,148,228,241,148,241,147,147,107,106,231,101,224,232,231,224,232,224,226,150,232,226,
                150,226,149,149,106,150,121,74,122,74,75,122,114,70,97,48,201,206,207,206,201,207,201,117,207,117,192,192,126,207,82,208,
                209,208,126,125,208,125,209,108,151,97,23,123,131,
            },
            // 12-13 (QV, review round 11): chunk fitted to its original footprint. 建议
            6 => new byte[] {
                243,222,210,17,255,154,31,255,0,200,210,19,255,130,31,255,0,195,210,30,255,169,31,255,0,192,210,51,255,176,31,255,
                0,229,210,35,255,191,31,255,0,185,210,32,255,146,31,255,0,178,210,51,255,153,31,255,0,173,17,24,255,70,39,60,
                0,152,17,39,255,85,39,58,0,199,17,16,255,36,39,63,0,219,17,25,255,43,39,64,0,199,17,27,255,67,39,62,
                0,191,17,44,255,72,39,61,0,219,17,43,255,44,39,64,0,202,39,127,255,97,247,190,0,1,40,84,255,131,247,188,
                0,23,40,53,255,87,247,186,0,234,39,83,255,53,247,187,0,40,40,39,255,158,247,186,0,25,40,20,255,67,247,185,
                0,38,40,17,255,123,247,185,0,39,40,34,255,102,247,185,0,7,40,34,255,30,247,186,0,79,13,144,13,59,11,141,
                0,100,13,154,13,57,11,142,0,62,13,141,13,63,11,140,0,46,13,152,13,64,11,139,0,78,13,134,13,74,11,141,
                0,65,13,117,13,120,11,142,0,122,0,27,255,114,211,50,0,135,0,16,255,136,211,48,0,143,0,27,255,115,211,48,
                0,134,0,43,255,112,211,49,0,107,0,50,255,112,211,51,0,169,0,41,255,131,211,44,0,121,212,39,255,56,233,232,
                0,106,212,49,255,97,233,228,0,118,212,27,255,81,233,230,0,149,212,47,255,29,233,236,0,145,212,17,255,61,233,233,
                0,132,212,28,255,49,233,234,0,222,215,177,37,60,33,185,0,226,215,198,37,41,33,184,0,7,216,164,37,84,33,183,
                0,241,215,192,37,66,33,184,0,250,215,208,37,30,33,183,0,246,215,198,37,57,33,183,0,102,16,224,19,95,3,130,
                128,116,16,206,19,140,3,129,120,74,16,237,19,137,3,129,133,167,246,84,33,30,233,37,211,30,246,135,33,188,232,31,
                211,94,246,95,33,190,232,35,211,25,246,155,33,216,232,30,211,67,246,132,33,219,232,32,211,32,246,158,33,249,232,29,
                211,11,217,157,42,231,248,140,101,42,217,157,42,201,248,145,103,39,217,175,42,230,248,143,109,5,217,174,42,20,249,137,
                106,252,216,157,42,12,249,137,101,18,217,177,42,245,248,140,106,28,217,182,42,21,249,139,112,90,249,51,24,201,37,174,
                0,63,249,44,24,212,37,173,0,105,249,53,24,183,37,173,0,131,249,27,24,178,37,174,0,82,249,72,24,169,37,171,
                0,17,1,210,22,171,25,94,143,211,0,246,22,194,25,94,132,53,15,243,19,52,6,128,130,33,15,234,19,61,6,128,
                126,82,15,225,19,67,6,129,126,66,15,252,19,11,6,128,131,213,14,7,20,3,6,126,102,2,15,6,20,234,5,126,
                114,3,15,238,19,19,6,127,115,237,14,249,19,0,6,126,109,0,15,41,20,133,5,126,134,239,14,26,20,203,5,126,
                115,19,17,27,12,210,19,255,0,71,17,15,12,173,19,254,0,64,17,122,12,53,18,252,0,81,17,124,12,62,18,252,
                0,97,17,105,12,102,18,252,0,68,17,91,12,146,18,253,0,133,17,76,12,126,18,251,0,107,17,85,12,140,18,252,
                0,255,10,45,8,28,39,0,0,240,10,59,8,254,38,0,0,16,11,32,8,33,39,0,0,242,10,24,8,44,39,0,
                0,17,11,51,8,5,39,0,0,42,11,36,8,5,39,0,0,177,251,41,18,244,37,184,0,133,251,28,18,8,38,184,
                0,215,255,220,7,193,37,152,0,239,255,243,7,163,37,151,0,246,255,213,7,193,37,150,0,192,255,190,7,203,37,154,
                0,5,0,238,7,154,37,149,0,27,0,229,7,165,37,148,0,135,3,154,26,62,246,232,211,67,3,191,26,44,246,229,
                211,53,3,197,26,65,246,229,211,164,231,18,38,194,240,206,211,160,231,37,38,223,240,208,211,158,231,42,38,7,241,211,
                211,115,216,58,40,30,13,87,107,168,232,253,30,129,35,44,0,8,8,126,21,152,15,108,119,51,15,64,16,238,239,50,
                0,73,15,84,16,41,240,54,0,88,20,37,255,80,229,157,0,78,28,122,9,149,253,161,0,1,29,41,255,101,15,6,
                0,143,6,197,10,113,24,154,0,162,6,190,10,108,24,155,0,163,6,178,10,137,24,155,0,174,6,173,10,142,24,156,
                0,184,28,155,5,165,5,57,0,144,2,227,26,63,247,228,211,122,251,74,28,94,1,0,211,248,236,214,32,108,9,194,
                211,102,236,99,30,112,29,104,0,214,28,185,5,14,5,68,0,145,17,157,5,108,29,159,0,151,8,0,10,188,28,121,
                0,162,231,28,38,208,240,207,211,164,231,39,38,240,240,209,211,139,216,67,40,26,13,85,113,127,216,63,40,25,13,86,
                110,163,232,232,30,148,35,44,0,176,232,236,30,143,35,44,0,165,232,250,30,133,35,44,0,164,232,7,31,113,35,43,
                0,166,232,12,31,100,35,42,0,0,8,118,21,187,15,110,116,233,7,144,21,164,15,107,126,68,251,93,16,22,222,244,
                0,82,251,89,16,22,222,243,0,114,251,69,16,23,222,242,0,132,251,68,16,32,222,241,0,36,15,89,16,249,239,51,
                0,57,15,106,16,64,240,57,0,24,28,176,9,96,253,158,0,51,28,154,9,113,253,160,0,58,28,145,9,136,253,160,
                0,1,14,43,10,104,29,98,0,18,14,39,10,108,29,98,0,31,14,31,10,108,29,98,0,57,14,25,10,89,29,101,
                0,151,6,192,10,113,24,155,0,204,218,207,40,59,247,207,0,254,216,252,40,50,248,152,0,163,15,204,18,2,8,143,
                0,153,16,200,18,150,5,133,0,239,255,241,26,208,235,191,0,83,8,108,22,201,243,196,0,230,250,104,30,90,234,130,
                211,14,6,102,24,243,244,225,211,216,216,252,41,47,254,68,0,192,216,255,40,123,250,120,0,209,216,5,41,120,248,145,
                0,176,255,14,23,222,27,95,0,51,0,17,22,168,27,98,0,124,14,171,18,30,7,128,0,95,4,78,20,189,21,108,
                0,115,220,22,40,55,246,255,0,88,236,222,32,73,236,28,0,238,224,45,40,123,244,255,211,21,233,121,36,99,239,145,
                211,37,13,148,21,35,0,195,211,24,13,155,21,13,0,197,211,216,216,253,41,54,254,68,0,171,255,19,23,222,27,95,
                0,143,255,45,23,205,27,95,0,138,255,48,23,205,27,95,0,223,216,4,41,85,248,148,0,224,216,4,41,83,248,148,
                0,253,216,252,40,51,248,152,0,144,247,179,28,190,229,107,0,148,247,180,28,191,229,107,0,194,246,101,31,106,231,58,
                211,195,246,101,31,106,231,58,211,199,247,159,28,201,229,108,0,204,247,159,28,203,229,108,0,252,246,76,31,115,231,61,
                211,254,246,76,31,116,231,61,211,188,17,182,18,175,2,131,0,189,17,181,18,178,2,131,0,182,17,182,18,232,2,131,
                0,182,17,181,18,234,2,131,0,113,15,210,18,0,8,141,0,81,15,234,18,186,7,138,0,135,15,211,18,5,8,142,
                0,116,15,211,18,255,7,141,0,159,15,204,18,5,8,143,0,136,15,211,18,5,8,142,0,158,14,118,18,67,7,130,
                0,163,14,119,18,68,7,130,0,142,14,143,18,40,7,129,0,145,14,143,18,39,7,129,0,137,14,143,18,42,7,129,
                0,183,220,48,38,137,16,120,0,149,236,44,31,4,23,188,0,172,236,144,31,211,19,218,211,24,219,86,39,164,12,59,
                211,159,17,123,18,177,3,131,0,241,0,38,21,4,27,101,0,5,2,188,20,117,25,103,0,11,13,161,21,243,255,200,
                211,96,216,229,39,212,15,113,0,192,247,159,28,197,229,108,0,249,246,76,31,113,231,61,211,224,255,247,26,193,235,191,
                0,210,255,249,26,175,235,191,0,224,250,107,30,83,234,129,211,217,250,108,30,75,234,128,211,181,17,183,18,229,2,131,
                0,162,13,70,21,40,1,170,211,157,12,116,21,200,2,153,211,119,0,82,23,31,24,93,211,5,7,11,22,157,14,76,
                211,185,13,177,20,63,5,123,211,96,255,41,27,89,235,191,0,77,250,169,30,225,233,114,211,52,16,77,19,47,0,156,
                0,52,13,139,21,103,0,189,211,213,224,58,40,144,244,255,211,130,224,97,40,210,244,255,211,116,224,102,40,227,244,255,
                211,99,216,230,39,215,15,113,0,109,216,232,39,227,15,113,0,108,255,38,27,98,235,191,0,82,250,168,30,229,233,115,
                211,71,224,119,40,26,245,255,211,155,219,121,41,35,251,169,211,196,254,252,23,17,24,104,211,118,216,234,39,246,15,113,
                0,254,251,184,24,161,26,123,0,189,224,70,40,164,244,255,211,102,224,108,40,245,244,255,211,121,55,122,153,33,38,153,
                38,154,57,153,154,155,86,156,72,155,156,72,156,48,111,113,142,144,157,158,157,159,160,157,160,158,159,50,102,159,102,160,
                41,161,162,41,162,6,161,60,162,8,91,99,162,163,36,162,36,6,162,60,163,95,132,43,126,81,151,164,66,94,164,94,
                165,68,164,165,26,166,167,74,68,167,74,167,166,139,168,169,168,57,170,168,170,171,168,171,169,170,105,171,127,148,80,6,
                5,2,2,3,6,7,11,8,9,11,7,16,17,14,20,21,18,18,21,15,19,16,21,17,16,22,24,23,27,23,25,27,
                32,29,33,31,32,34,35,37,36,40,35,38,37,35,40,41,44,42,44,41,43,42,46,45,52,54,50,55,54,53,61,58,
                57,60,61,56,65,63,66,63,65,67,73,70,72,75,77,76,82,84,83,85,84,82,86,84,87,90,88,91,92,90,93,98,
                96,99,100,98,101,73,78,70,70,75,71,73,48,49,172,47,173,104,172,173,104,173,103,53,51,105,55,53,106,131,59,108,
                42,174,161,42,161,41,174,60,161,133,63,134,134,109,46,135,67,136,66,164,175,66,175,65,164,68,175,65,176,177,65,177,
                67,176,69,177,138,68,110,36,178,179,36,179,35,178,56,179,180,154,38,180,38,35,180,57,154,30,39,29,29,38,33,139,
                181,182,139,182,140,183,184,182,183,182,181,183,51,184,141,185,186,141,186,142,187,188,186,187,186,185,187,52,188,17,22,111,
                14,17,112,30,19,20,31,22,19,145,189,190,145,190,146,189,47,190,147,191,192,147,192,114,191,48,192,82,193,194,71,76,
                194,71,194,193,83,195,196,195,70,71,195,71,196,84,197,198,72,70,198,72,198,197,81,87,80,150,93,151,93,12,13,90,
                8,12,9,20,10,10,115,13,36,5,6,37,1,5,39,0,1,43,3,4,41,6,3,0,7,4,95,96,94,101,88,89,
                98,91,88,95,63,64,94,66,63,28,82,27,27,82,24,152,26,116,28,25,117,199,23,24,199,24,200,76,199,200,201,25,
                23,201,23,202,77,201,202,26,25,201,26,201,203,77,203,201,30,20,9,78,73,49,104,55,121,107,123,122,204,124,205,204,
                205,206,204,206,207,204,207,130,206,123,207,67,124,136,125,120,18,208,125,114,208,114,192,48,208,192,24,82,194,24,194,200,
                194,76,200,99,95,4,4,8,99,43,4,95,81,126,115,94,97,209,94,209,165,209,68,165,116,210,209,116,209,97,210,68,
                209,85,28,80,119,101,127,0,4,2,0,2,1,4,3,2,5,1,2,8,11,12,9,10,11,13,11,10,13,12,11,15,
                16,14,15,21,16,20,19,21,19,22,16,25,28,27,30,29,31,32,31,29,39,37,40,42,44,46,48,47,49,52,51,54,
                51,53,54,55,50,54,56,61,57,62,61,59,60,59,61,62,58,61,75,78,79,75,79,77,74,77,79,85,87,84,89,88,
                92,92,88,90,98,97,96,100,97,98,70,78,75,71,75,76,73,72,48,173,47,211,173,211,102,173,102,103,106,53,128,107,
                55,129,130,59,131,174,42,212,108,60,174,108,174,212,64,63,133,109,67,135,65,175,176,175,68,69,175,69,176,74,137,68,
                110,68,137,36,163,178,163,60,56,163,56,178,35,179,180,179,56,57,179,57,180,29,39,40,29,40,38,140,213,185,140,185,
                141,214,187,185,214,185,213,214,52,187,215,112,143,215,143,216,217,215,216,217,216,218,50,217,218,30,31,19,31,113,22,146,
                219,191,146,191,147,219,48,191,82,83,196,82,196,193,196,71,193,83,84,198,83,198,195,198,70,195,84,86,155,84,155,197,
                155,72,197,81,86,87,80,87,85,148,92,149,149,93,150,93,90,12,90,91,8,10,20,18,36,37,5,37,39,1,43,41,
                3,0,9,7,4,7,8,95,99,96,94,96,97,101,98,88,98,99,91,95,94,63,28,85,82,100,117,152,119,28,118,202,
                23,199,76,77,202,76,202,199,166,26,203,77,74,166,77,166,203,0,39,9,39,30,9,119,80,28,18,114,125,86,120,125,
                45,136,124,49,220,221,49,221,78,220,121,221,89,127,101,181,139,169,183,181,169,183,169,171,51,183,171,51,171,105,126,93,
                13,222,69,138,222,138,223,122,222,223,138,78,224,138,224,223,224,122,223,78,221,224,221,121,122,221,122,224,142,186,225,142,
                225,111,186,188,226,186,226,225,188,52,226,111,22,113,113,34,142,227,144,158,211,47,227,211,227,158,211,158,160,102,211,160,
                145,144,227,145,227,189,47,189,227,145,14,144,95,64,132,139,33,153,139,153,168,153,57,168,103,55,104,228,49,47,228,47,
                172,104,228,172,170,57,229,170,229,128,170,128,105,128,53,105,230,58,231,230,231,129,230,129,106,129,55,106,45,232,212,45,
                212,42,232,108,212,45,233,232,131,108,232,131,232,233,44,43,134,43,133,134,46,44,134,134,63,109,45,46,136,46,135,136,
                110,78,138,138,69,68,32,33,140,33,139,140,34,32,142,32,141,142,225,234,143,225,143,111,225,226,235,225,235,234,226,52,
                235,143,17,111,215,157,144,215,144,112,215,217,159,215,159,157,217,50,159,144,14,112,15,14,146,14,145,146,18,15,114,15,
                147,114,81,80,151,80,150,151,10,18,115,116,97,152,152,25,26,117,100,118,118,28,117,122,55,107,236,62,237,107,236,237,
                107,237,123,238,69,222,238,222,122,238,122,123,237,62,130,237,130,207,123,237,207,45,124,204,45,204,239,130,239,204,124,240,
                205,240,69,238,240,238,206,240,206,205,238,123,206,67,177,240,67,240,124,177,69,240,86,125,208,86,208,156,48,156,208,126,
                13,115,115,18,120,120,81,115,116,26,167,116,167,210,167,68,210,102,50,103,50,55,103,229,57,241,229,241,106,229,106,128,
                57,58,230,57,230,241,230,106,241,231,58,242,231,242,107,231,107,129,58,62,236,58,236,242,236,107,242,233,45,239,233,239,
                130,233,130,131,130,62,59,108,59,60,133,43,132,132,64,133,135,46,109,109,63,67,74,79,137,137,79,110,79,78,110,141,
                32,140,140,182,213,182,184,214,182,214,213,184,51,52,184,52,214,143,234,216,234,235,218,234,218,216,235,52,50,235,50,218,
                112,17,143,31,34,113,147,15,146,146,190,219,47,48,219,47,219,190,149,80,148,148,89,92,150,80,149,149,92,93,152,97,
                100,117,25,152,118,100,101,101,119,118,119,127,80,86,81,120,49,228,220,228,104,121,228,121,220,89,148,127,126,151,93,
            },
            // 12-13 (QV, review round 11): river fitted to its original footprint. 建议
            7 => new byte[] {
                246,141,29,88,0,171,20,81,0,200,243,198,255,49,38,122,0,210,221,67,1,64,250,255,0,185,246,192,2,143,212,110,
                0,202,24,46,2,56,226,255,0,243,227,82,18,171,20,218,0,182,232,40,20,56,226,109,0,199,10,186,20,143,212,102,
                0,175,35,61,19,64,250,255,0,7,3,89,30,180,253,241,211,12,238,124,254,217,26,255,0,14,24,123,254,89,17,24,
                0,236,28,172,0,176,236,165,0,174,20,123,254,218,230,242,0,176,226,123,254,65,251,221,0,120,247,123,254,23,219,174,
                0,87,225,146,0,67,239,106,0,157,231,143,0,171,227,108,0,109,239,104,1,80,218,152,0,165,254,170,1,61,212,20,
                0,49,8,25,1,151,214,21,0,130,17,89,1,198,219,161,0,122,38,10,15,214,0,199,0,167,38,182,9,160,8,131,
                0,51,35,110,4,193,15,65,0,110,30,250,5,66,229,255,0,249,34,202,10,249,234,109,0,182,36,142,15,171,242,206,
                0,35,8,161,13,113,43,17,0,192,0,129,8,175,45,121,0,94,249,136,3,113,43,206,0,42,29,3,4,96,28,212,
                0,3,26,214,8,8,35,181,0,54,20,202,13,89,38,176,0,77,222,134,14,193,15,98,0,218,218,182,9,160,8,14,
                0,6,219,242,4,214,0,247,0,74,237,177,3,89,38,93,0,125,231,214,8,8,35,74,0,86,228,27,14,96,28,82,
                0,50,234,125,16,245,218,129,0,112,237,170,11,101,213,111,0,1,242,182,6,107,211,104,0,202,220,118,5,171,242,142,
                0,135,222,202,10,249,234,80,0,18,227,18,16,66,229,50,0,127,15,207,16,107,211,180,0,16,20,170,11,101,213,170,
                0,78,23,101,6,245,218,153,0,57,251,223,6,194,207,71,0,192,0,255,11,185,205,97,0,72,6,248,16,194,207,45,
                0,166,34,238,19,47,6,42,0,50,30,241,19,166,19,126,200,45,3,214,18,42,39,25,185,166,246,103,19,57,36,106,
                0,116,235,39,19,49,29,203,0,147,225,212,19,5,9,112,0,177,225,209,20,148,250,255,0,148,228,221,20,176,236,42,
                0,254,239,137,21,198,219,255,0,79,249,59,22,151,214,151,0,219,2,219,21,61,212,0,0,19,18,153,21,80,218,239,
                0,227,25,177,21,171,227,255,0,42,32,195,20,67,239,131,0,3,6,73,29,36,9,137,211,91,9,121,26,149,21,255,
                211,209,30,119,23,65,251,255,211,159,22,89,27,131,252,72,211,122,12,180,29,111,253,157,211,16,251,114,29,156,4,10,
                211,188,241,207,26,192,11,56,211,114,233,177,22,89,17,238,0,112,251,246,29,114,246,255,211,97,243,227,27,25,238,56,
                211,211,236,61,24,218,230,109,0,199,5,31,30,56,242,129,211,86,8,56,28,154,229,37,211,8,10,184,24,23,219,188,
                0,233,15,176,28,135,240,82,211,140,25,65,25,85,239,117,0,226,17,182,25,158,227,125,0,234,253,248,28,55,233,154,
                152,159,0,255,25,172,220,100,0,2,246,210,25,240,224,255,0,212,241,58,28,215,252,126,211,165,233,20,25,247,243,76,
                211,71,232,130,24,142,3,155,131,45,253,124,27,7,18,117,211,89,243,196,23,87,25,255,211,43,0,151,23,182,30,34,
                211,25,17,196,27,192,9,137,211,211,20,224,23,17,22,210,211,165,27,85,24,143,8,0,211,195,31,140,16,23,230,194,
                0,116,28,71,11,173,222,255,0,237,23,2,17,190,218,190,0,246,252,120,17,253,207,37,0,223,246,234,11,169,207,54,
                0,205,242,75,17,7,212,109,0,109,222,23,16,9,242,164,0,213,218,64,10,99,249,255,0,128,220,133,15,160,1,196,
                0,11,238,82,14,168,37,102,0,50,243,150,8,237,42,141,0,81,251,37,14,65,43,228,0,180,29,154,14,200,28,164,
                115,103,34,57,9,21,23,150,0,90,36,16,15,232,14,116,0,161,10,234,11,169,207,109,0,179,14,46,6,7,212,172,
                0,138,4,91,6,253,207,67,0,13,229,71,11,173,222,82,0,147,233,230,5,190,218,76,0,189,225,112,5,23,230,91,
                0,25,223,57,9,21,23,166,0,39,221,244,3,232,14,22,0,204,227,126,3,200,28,102,0,78,14,150,8,237,42,86,
                0,47,6,8,3,65,43,0,0,118,19,53,3,168,37,175,0,171,38,64,10,99,249,253,0,0,37,105,4,160,1,213,
                0,19,35,251,4,9,242,167,0,189,6,126,254,51,222,84,0,81,235,124,254,8,233,151,0,72,25,124,254,181,251,113,
                0,232,15,198,19,0,25,244,84,109,16,114,19,245,24,242,124,115,22,12,255,199,28,255,0,208,10,148,254,31,36,25,
                0,208,253,179,254,27,39,121,0,163,31,182,255,224,249,233,0,200,31,172,255,186,9,0,0,152,235,241,254,123,31,253,
                0,108,227,227,254,151,19,152,0,205,222,211,255,193,5,154,0,163,17,0,25,20,20,255,211,133,17,98,24,10,21,255,
                211,240,10,130,22,91,31,57,141,17,19,219,23,33,23,229,211,227,20,210,18,191,31,185,110,208,11,91,22,104,30,87,
                99,79,8,42,18,182,38,0,0,251,21,28,19,101,31,194,32,203,21,145,17,41,33,193,39,227,20,11,18,188,32,185,
                113,159,15,117,16,53,38,88,0,254,7,127,15,74,41,0,0,154,10,131,15,248,40,4,115,243,11,162,17,37,33,36,
                115,54,12,120,17,32,33,40,134,191,5,121,27,154,226,118,0,229,8,18,27,39,226,115,0,246,7,29,28,42,229,51,
                211,107,8,14,28,26,229,47,211,143,12,28,27,185,228,34,0,243,8,15,28,121,229,32,211,77,250,136,27,111,229,147,
                0,142,254,68,28,62,230,139,0,108,4,129,28,245,230,78,211,56,238,4,25,101,232,83,0,92,245,84,26,46,228,200,
                0,50,240,30,26,148,234,41,211,154,244,237,26,251,231,109,211,88,252,207,28,241,233,160,211,216,16,71,27,104,234,24,
                0,36,16,86,28,3,239,58,211,129,254,14,29,228,233,158,211,51,20,40,27,255,239,103,0,249,16,79,28,101,240,88,
                211,192,253,9,29,20,234,162,211,37,231,0,23,97,240,75,0,200,235,131,24,37,235,28,0,222,232,110,24,218,242,77,
                211,79,234,231,24,57,241,37,211,58,24,50,26,70,245,121,0,110,23,196,26,220,248,108,211,92,28,76,24,179,245,194,
                0,15,30,185,23,139,249,255,211,110,31,60,22,203,245,255,0,1,31,22,23,146,249,255,211,55,34,131,20,141,250,255,
                0,221,31,142,22,10,251,255,211,100,229,205,22,129,247,202,0,82,232,94,24,17,245,112,211,29,230,76,23,155,0,160,
                0,231,232,197,24,108,252,146,211,71,233,230,24,219,2,150,211,190,233,221,24,211,4,154,211,146,34,0,20,246,5,44,
                0,249,31,102,22,141,254,216,211,143,34,252,19,55,6,40,0,145,31,222,21,58,7,0,211,211,230,127,23,190,4,159,
                0,7,234,251,22,245,16,233,0,32,233,48,23,149,13,223,0,135,236,57,24,69,15,193,211,24,235,223,22,174,18,235,
                0,47,242,164,23,103,24,255,211,100,29,71,20,219,19,126,211,24,30,29,20,55,19,117,211,131,34,238,19,152,6,35,
                0,144,32,17,18,211,17,110,0,119,31,185,14,26,25,168,0,169,30,130,13,159,27,164,0,5,29,136,13,241,29,168,
                0,63,240,244,21,219,26,255,0,233,242,131,23,142,25,255,211,194,244,231,21,252,29,158,0,202,250,57,21,212,33,64,
                0,140,243,129,23,255,25,245,211,111,253,99,22,75,32,40,211,178,10,30,23,220,29,96,211,29,14,177,23,2,26,214,
                211,82,8,198,22,51,31,54,211,74,21,246,21,209,25,199,211,219,2,89,19,66,38,27,211,174,254,10,19,28,38,103,
                0,195,21,115,18,67,32,193,0,129,26,84,14,1,32,188,0,177,0,90,17,117,40,88,0,175,6,96,18,219,38,0,
                0,77,9,206,19,239,35,0,0,220,14,81,16,160,38,72,0,110,9,158,14,37,42,5,0,143,21,2,17,237,33,191,
                0,30,6,191,15,180,41,0,0,125,17,76,24,29,21,255,211,102,17,87,24,60,21,255,211,43,15,151,16,137,37,72,
                0,20,9,1,16,48,39,0,0,66,15,236,23,76,24,251,211,153,17,64,24,74,21,255,211,175,19,38,22,12,26,200,
                211,240,9,29,20,218,34,0,0,109,16,179,16,95,37,104,0,187,17,214,16,123,36,131,0,125,17,63,24,37,21,255,
                211,185,19,202,22,253,24,208,211,191,8,128,15,50,41,0,0,35,12,249,18,205,31,64,0,221,9,240,17,86,36,0,
                0,188,15,225,16,86,36,82,0,34,9,28,16,242,38,0,0,51,110,50,110,112,50,112,49,50,49,99,50,99,98,50,
                98,51,50,98,62,51,62,7,51,7,46,51,46,110,51,46,47,110,47,111,110,111,112,110,111,20,112,20,19,112,19,49,
                112,19,3,49,3,42,49,42,99,49,42,41,99,41,100,99,100,98,99,100,61,98,61,62,98,79,7,62,61,84,62,84,
                79,62,63,46,7,79,63,7,63,97,46,97,47,46,97,96,47,96,48,47,48,111,47,48,21,111,21,20,111,125,15,20,
                15,19,20,21,125,20,15,3,19,18,42,3,15,18,3,18,114,42,114,41,42,114,113,41,113,40,41,40,100,41,60,61,
                100,40,60,100,60,85,61,85,84,61,153,154,79,153,79,84,155,156,154,155,154,153,155,78,156,82,79,154,82,154,157,158,
                157,154,158,154,156,78,158,156,82,63,79,85,159,160,85,160,84,159,83,160,153,84,160,161,155,153,161,153,160,161,160,83,
                161,78,155,82,64,63,64,97,63,64,95,97,95,96,97,95,26,96,26,25,96,25,48,96,25,4,48,4,21,48,4,13,
                21,13,125,21,120,131,121,126,17,15,17,18,15,17,114,18,17,115,114,115,113,114,115,44,113,44,45,113,45,40,113,45,
                6,40,6,60,40,6,76,60,76,85,60,76,162,163,76,163,85,162,164,165,162,165,163,164,75,165,159,85,163,159,163,165,
                159,165,166,159,166,83,75,166,165,77,80,78,167,82,157,167,157,158,167,158,168,168,158,78,168,78,80,83,169,161,169,77,
                78,169,78,161,81,82,167,81,167,170,170,167,168,170,168,171,80,171,168,81,64,82,172,83,166,75,74,172,75,172,166,169,
                83,172,77,169,172,77,172,74,81,65,64,65,95,64,65,27,95,27,26,95,27,122,26,122,124,26,124,25,26,124,12,25,
                12,4,25,12,13,4,133,127,13,123,134,133,126,16,17,16,115,17,16,43,115,43,44,115,43,102,44,102,101,44,101,45,
                44,101,59,45,59,6,45,59,76,6,59,173,174,59,174,76,173,175,176,173,176,174,175,87,176,162,76,174,164,162,174,164,
                174,176,75,164,176,75,176,87,86,74,75,87,86,75,9,70,77,70,80,77,74,9,77,70,69,80,177,81,170,177,170,171,
                177,171,178,178,171,80,178,80,69,179,81,177,179,177,178,179,178,180,68,180,178,68,178,69,65,81,179,65,179,181,181,179,
                180,181,180,182,68,182,180,86,71,74,71,9,74,8,65,181,8,181,183,183,181,182,183,182,184,68,184,182,8,27,65,22,
                122,27,8,22,27,23,123,122,123,124,122,22,23,122,134,127,133,12,133,13,123,133,124,24,134,123,14,16,126,14,2,16,
                2,43,16,36,102,43,2,36,43,35,103,102,103,101,102,36,35,102,103,58,101,58,59,101,185,173,59,185,59,58,186,175,
                173,186,173,185,186,87,175,58,187,185,188,186,185,188,185,187,188,187,88,188,87,186,88,189,188,86,87,188,86,188,189,72,
                71,86,88,190,189,190,72,86,190,86,189,66,70,9,71,66,9,92,69,70,66,92,70,94,68,69,92,94,69,52,8,183,
                52,183,191,183,184,192,183,192,191,184,68,192,193,52,191,194,193,191,194,191,192,94,194,192,94,192,68,71,89,66,72,89,
                71,52,22,8,52,109,22,109,23,22,109,108,23,108,24,23,24,123,23,127,134,11,121,130,31,137,36,2,136,137,14,138,
                93,92,117,35,36,117,116,35,116,34,35,34,103,35,34,57,103,57,58,103,57,195,187,57,187,58,195,88,187,73,196,197,
                197,196,198,197,198,190,197,190,88,198,72,190,57,73,197,57,197,195,197,88,195,90,89,72,73,199,196,199,200,198,199,198,
                196,90,72,198,90,198,200,66,67,92,66,89,67,92,93,94,201,53,202,93,201,202,93,202,94,203,52,193,194,202,53,194,
                53,203,194,203,193,94,202,194,109,52,203,109,203,204,53,204,203,89,90,91,89,91,67,205,109,204,53,107,205,53,205,204,
                108,109,205,108,205,206,107,206,205,207,32,108,207,108,206,107,207,206,32,31,108,31,24,108,31,0,24,134,0,130,121,131,
                130,131,11,130,126,125,127,118,117,136,135,118,136,37,135,1,117,137,136,137,2,14,118,116,117,38,39,116,39,34,116,118,
                38,116,39,5,34,5,57,34,5,73,57,5,56,73,56,208,199,56,199,73,208,209,200,208,200,199,209,90,200,210,55,211,
                210,211,213,210,213,212,90,212,213,90,213,91,56,55,210,56,210,208,212,209,208,212,208,210,212,90,209,214,140,215,67,214,
                215,67,215,138,140,214,216,67,91,216,67,216,214,217,145,53,217,53,201,93,217,201,216,218,54,216,54,140,216,91,218,145,
                107,53,211,55,219,219,54,218,219,218,213,219,213,211,91,213,218,220,33,221,145,220,221,145,221,107,32,207,221,32,221,33,
                207,107,221,33,119,32,119,121,32,121,31,32,119,120,121,120,132,131,132,10,131,30,132,120,10,135,136,10,136,14,37,38,
                118,105,104,38,104,39,38,37,105,38,104,56,39,56,5,39,104,55,56,104,106,55,106,222,219,106,219,55,222,54,219,28,
                149,144,223,144,224,54,223,224,54,224,140,148,225,226,148,226,28,225,150,226,33,220,227,220,145,146,220,146,227,222,106,28,
                222,28,228,54,222,228,28,119,33,28,29,119,29,120,119,29,30,120,135,10,132,30,37,1,30,105,37,30,29,105,29,106,
                105,106,104,105,29,28,106,128,229,230,128,230,143,229,139,230,31,130,0,148,231,232,148,232,149,231,152,232,139,141,138,233,
                143,230,138,233,230,138,230,139,234,142,235,234,235,141,234,141,139,224,144,236,140,224,236,140,236,143,237,148,238,147,237,238,
                147,238,146,147,145,142,152,128,151,239,229,128,239,128,129,239,139,229,24,0,134,134,130,11,137,117,36,138,141,93,92,67,
                138,126,15,125,125,13,127,127,11,10,127,10,126,11,131,10,10,14,126,145,217,240,93,141,240,93,240,217,135,132,1,30,
                1,132,37,118,135,144,223,228,144,228,28,223,54,228,226,241,149,226,149,28,226,150,241,28,33,148,238,148,33,238,33,227,
                146,238,227,133,12,124,236,144,242,143,236,242,143,242,128,144,243,242,151,128,242,151,242,243,244,148,237,147,129,244,147,244,
                237,215,140,143,215,143,233,138,215,233,145,240,235,145,235,142,240,141,235,147,146,145,149,241,225,149,225,148,241,150,225,129,
                147,142,129,142,234,129,234,239,139,239,234,149,232,245,152,151,245,152,245,232,148,244,231,244,129,152,244,152,231,152,129,128,
                144,149,245,144,245,243,245,151,243,
            },
            // 12-13 (QV, review round 11): slab fitted to its original footprint. 建议
            8 => new byte[] {
                247,138,212,35,3,207,9,59,0,6,212,196,2,40,254,214,0,42,214,154,254,20,2,255,0,126,211,199,3,47,4,164,
                0,20,211,11,1,250,3,168,0,97,212,203,0,68,8,103,0,242,211,162,0,106,255,215,0,45,213,23,255,248,5,175,
                0,146,211,12,0,51,4,179,0,108,212,134,255,220,0,229,0,213,235,119,3,154,37,172,0,228,226,222,2,97,32,102,
                0,64,232,142,254,22,31,252,0,226,230,120,3,185,35,148,0,182,235,13,1,154,36,199,0,135,230,12,1,22,35,157,
                0,226,230,118,0,223,34,171,0,175,227,200,0,105,32,126,0,212,232,135,255,55,34,225,0,44,230,230,254,82,31,204,
                0,214,228,157,255,26,32,161,0,235,26,46,2,240,33,127,0,111,17,153,2,15,39,181,0,196,20,159,254,26,33,225,
                0,163,22,194,2,128,37,173,0,69,22,176,0,208,36,189,0,129,25,103,0,200,33,166,0,90,18,143,0,169,37,196,
                0,175,23,108,255,194,33,200,0,211,20,183,255,56,36,209,0,152,48,142,254,118,248,17,0,19,53,255,3,190,243,48,
                0,174,50,35,2,83,255,161,0,250,49,222,254,145,246,2,0,205,51,195,255,166,247,60,0,195,49,82,255,118,251,102,
                0,154,52,115,1,121,243,30,0,11,53,211,2,89,247,94,0,146,52,204,0,97,248,93,0,181,50,102,0,231,252,140,
                0,36,52,117,3,0,252,150,0,6,39,141,254,183,215,81,0,126,37,112,2,173,210,112,0,62,45,69,3,40,216,103,
                0,237,38,113,255,5,213,116,0,113,42,42,255,86,216,88,0,220,41,17,0,134,213,132,0,73,42,121,3,140,212,147,
                0,12,42,252,0,184,212,147,0,250,37,122,0,151,211,118,0,77,44,229,0,245,215,98,0,69,231,108,2,155,218,123,
                0,175,240,75,2,108,212,59,0,184,237,134,254,203,217,124,0,115,235,31,3,168,214,117,0,56,235,202,0,205,214,118,
                0,59,232,145,0,11,218,119,0,89,239,106,0,127,213,79,0,56,234,10,255,28,218,118,0,36,235,229,255,149,215,116,
                0,43,238,108,255,244,214,95,0,122,221,146,24,209,11,133,0,111,226,30,29,72,7,128,0,51,221,38,25,211,1,186,
                0,44,223,107,27,141,9,136,0,145,220,242,24,236,6,106,0,5,222,25,27,182,6,109,0,124,223,28,28,1,6,110,
                0,218,222,18,27,97,1,165,0,19,241,170,27,5,34,130,0,84,233,139,22,91,34,167,0,204,238,107,26,12,36,166,
                0,42,242,29,26,222,37,129,0,192,234,17,25,197,33,184,0,103,236,161,23,176,36,180,0,219,238,93,25,109,37,165,
                0,224,239,245,22,201,38,152,0,12,20,249,27,191,35,182,0,216,17,141,23,21,41,251,0,188,27,44,24,223,35,51,
                0,239,19,250,26,127,38,228,0,215,23,132,27,153,35,144,0,16,23,193,23,134,39,195,0,98,17,128,25,122,40,246,
                0,211,21,197,25,126,39,223,0,34,26,39,26,11,36,96,0,31,23,50,26,183,38,193,0,152,47,170,26,219,1,89,
                0,224,49,136,26,216,246,103,0,246,44,148,30,122,251,88,0,181,49,240,25,27,252,124,0,8,49,12,28,9,252,112,
                0,29,47,122,28,54,0,90,0,134,48,183,28,33,252,105,0,178,48,154,28,100,248,100,0,167,46,153,29,254,253,89,
                0,114,47,172,29,169,249,93,0,111,34,167,29,207,214,111,0,69,36,90,32,236,220,144,0,97,43,192,27,191,219,175,
                0,177,35,255,30,65,216,154,0,217,37,217,28,37,215,162,0,9,39,109,30,202,216,180,0,181,38,6,32,107,221,128,
                0,132,41,191,30,12,221,145,0,233,39,220,30,250,217,177,0,61,36,197,31,242,217,167,0,32,41,113,28,21,217,180,
                0,222,237,250,27,114,222,255,0,137,246,204,31,210,222,217,211,253,246,134,28,115,216,172,0,34,240,245,29,142,222,255,
                60,50,242,81,28,95,218,251,0,204,242,101,30,186,219,255,0,58,246,59,31,220,219,234,24,230,242,77,31,84,223,255,
                211,8,248,30,30,83,217,177,0,232,243,35,30,187,218,253,0,156,252,49,21,137,31,0,0,71,253,223,20,5,32,0,
                0,50,254,106,27,130,27,18,188,75,254,78,28,4,26,37,211,21,1,96,19,194,38,31,0,13,2,222,18,187,39,23,
                0,8,249,7,19,84,38,71,0,55,248,83,18,56,39,95,0,93,246,53,24,31,39,118,0,163,244,46,24,156,39,137,
                0,164,6,74,24,89,40,34,0,105,6,167,25,84,39,33,0,196,247,118,26,39,36,41,0,229,245,202,25,96,38,106,
                0,141,6,230,26,196,37,36,0,171,246,208,26,202,36,64,0,174,4,172,27,4,35,49,0,76,248,163,27,86,34,5,
                0,170,37,107,25,221,18,255,0,182,12,22,29,161,215,255,0,129,32,70,29,157,15,169,0,158,40,119,31,51,236,31,
                0,103,13,19,32,223,221,255,211,124,236,117,30,13,243,85,211,193,233,100,28,166,20,226,0,160,46,36,27,75,233,75,
                0,137,229,144,26,34,240,69,0,103,227,142,23,22,23,246,0,159,36,81,27,33,18,255,0,103,34,12,29,137,15,216,
                0,123,44,53,30,90,235,42,0,214,41,77,31,114,236,39,0,60,13,128,31,231,218,255,194,60,13,226,29,17,216,255,
                0,49,233,181,29,170,242,82,126,126,231,132,28,248,239,72,0,29,228,209,24,203,22,248,0,252,230,235,26,205,22,232,
                0,221,36,105,26,243,18,255,0,122,35,255,27,232,17,252,0,63,35,143,28,203,16,245,0,178,45,164,28,242,233,57,
                0,27,45,172,29,184,234,47,0,20,43,217,30,138,235,36,0,64,13,202,31,100,220,255,211,35,14,241,30,162,217,255,
                111,221,13,143,30,202,216,255,48,170,234,54,30,78,243,79,211,207,231,9,29,72,242,87,19,92,230,134,27,233,239,69,
                0,246,228,62,26,169,21,255,0,157,232,196,27,170,21,233,0,44,9,36,28,226,30,128,0,161,21,113,29,191,10,65,
                181,192,17,48,31,38,237,145,211,106,250,13,30,107,252,207,211,93,240,182,28,166,16,117,0,8,242,69,30,138,220,255,
                0,112,239,89,29,134,222,255,0,130,246,192,31,148,222,220,211,3,243,77,31,53,223,255,211,180,245,252,30,155,219,242,
                0,137,244,209,30,203,219,255,0,49,1,183,30,1,218,86,0,156,4,150,30,128,217,136,0,52,242,48,31,182,224,255,
                211,79,234,22,30,38,243,79,211,5,236,69,29,216,230,160,0,189,231,235,28,196,241,85,0,51,251,246,27,79,30,0,
                0,210,249,23,28,185,28,0,0,114,253,54,28,50,27,9,211,17,253,63,28,194,26,12,211,202,251,129,27,75,30,0,
                0,55,254,157,27,44,27,22,211,121,0,129,27,37,30,38,0,53,1,4,28,31,30,51,0,24,255,58,28,36,27,35,
                211,212,253,204,24,80,29,5,0,133,253,194,24,58,29,2,0,207,242,124,30,22,220,255,0,229,242,71,31,58,223,255,
                211,200,242,63,31,75,223,255,211,122,246,20,31,131,219,228,0,60,13,141,31,42,219,255,211,50,6,158,31,59,220,191,
                211,130,8,115,30,235,216,226,0,116,13,30,30,81,216,255,0,45,252,30,27,57,30,0,0,253,3,56,28,144,28,127,
                0,220,255,72,28,183,26,55,211,146,16,234,28,236,18,238,0,63,15,34,29,236,14,213,211,82,21,149,29,101,8,43,
                211,105,20,120,29,26,10,65,211,69,245,146,28,242,19,166,0,240,241,236,28,123,13,42,0,209,251,97,28,89,24,52,
                211,9,244,51,29,66,9,0,211,222,231,125,29,76,245,97,0,158,231,3,29,188,242,91,0,76,233,8,30,118,249,75,
                0,174,232,242,29,32,248,84,0,59,235,74,30,146,245,83,211,112,234,46,30,219,243,80,211,227,14,131,30,176,216,255,
                0,236,14,148,30,195,216,255,0,109,16,243,30,125,217,255,0,124,16,8,31,171,217,255,0,187,18,201,31,207,219,253,
                0,232,18,238,31,134,220,247,0,203,14,202,31,58,220,255,211,216,14,212,31,110,220,255,211,142,231,250,28,182,242,92,
                0,56,232,159,29,160,245,93,0,43,17,139,31,189,218,255,0,96,20,41,32,149,221,223,0,168,16,29,32,189,221,255,
                211,99,21,55,29,151,14,105,0,46,24,103,29,227,11,52,0,148,24,150,29,209,8,44,0,42,26,0,31,148,241,195,
                0,31,26,74,31,205,236,163,0,254,22,18,31,233,239,201,211,247,22,64,31,239,236,194,211,216,24,162,31,239,230,191,
                0,43,22,119,31,71,233,189,211,166,237,142,29,51,2,47,0,207,240,173,29,197,0,65,211,136,32,87,1,108,51,52,
                137,97,99,31,43,52,97,42,31,143,88,1,144,108,79,21,32,0,145,61,12,2,53,10,22,78,4,5,0,6,4,1,
                9,4,6,7,5,8,7,8,9,13,15,10,17,15,11,20,15,17,12,18,19,19,16,20,25,26,21,27,25,22,29,25,
                27,28,25,29,30,34,35,39,38,32,34,38,39,41,44,45,44,48,46,48,49,42,50,48,43,46,48,50,55,56,51,57,
                55,52,60,55,57,58,56,59,58,59,60,64,66,61,62,67,64,65,66,63,69,71,72,72,75,127,71,75,72,77,80,81,
                80,84,86,82,84,78,82,86,84,85,86,79,90,91,87,91,92,87,94,91,88,91,90,88,96,93,94,95,93,96,100,101,
                97,100,102,101,106,102,100,103,105,106,107,105,99,102,105,107,113,108,176,113,176,175,111,175,176,177,114,178,109,177,178,109,
                178,115,117,113,180,117,180,179,114,179,180,112,117,110,112,113,117,41,33,30,45,34,33,45,36,34,43,31,36,42,101,47,
                47,99,43,32,26,39,39,28,35,35,23,30,14,27,22,14,29,27,18,23,29,0,17,11,5,20,17,7,19,20,7,12,
                19,51,6,1,56,9,6,58,2,9,52,49,57,57,44,60,60,41,53,156,79,136,157,85,146,138,81,147,159,104,160,160,
                104,148,161,103,149,40,90,87,37,88,90,108,54,51,112,52,54,162,109,140,116,181,182,150,163,182,150,182,181,137,116,151,
                22,82,78,24,79,82,10,123,125,127,131,72,83,132,129,83,129,128,77,132,80,69,133,135,70,13,74,74,13,76,76,10,
                127,0,65,3,3,63,1,183,152,184,165,115,183,165,183,184,185,153,186,166,111,185,166,185,186,167,108,144,168,61,154,169,
                64,155,70,0,11,118,130,126,135,187,188,135,188,69,189,190,188,189,188,187,189,121,190,122,119,124,135,191,187,189,187,191,
                189,191,120,189,120,192,192,121,189,193,134,194,195,192,120,195,120,193,195,193,194,195,121,192,124,126,125,123,128,129,124,123,
                122,126,131,127,130,133,131,134,129,132,130,135,133,124,119,118,196,197,118,196,118,119,196,120,197,53,41,30,30,23,53,23,
                12,53,3,4,0,1,4,3,9,8,4,2,7,9,8,5,4,10,15,14,15,16,14,11,15,13,20,16,15,18,14,16,
                19,18,16,24,25,21,22,25,24,23,28,29,28,26,25,34,36,38,30,33,34,31,37,36,37,40,38,37,38,36,35,34,
                39,32,38,40,45,44,46,44,49,48,47,48,42,45,46,50,43,48,47,54,55,51,52,55,54,60,59,55,53,58,60,59,
                56,55,61,66,65,64,67,66,67,68,66,63,66,68,71,73,75,70,74,73,76,75,74,74,75,73,127,75,76,80,83,84,
                81,80,86,78,84,83,81,86,85,79,86,82,91,93,92,94,93,91,89,95,96,95,92,93,106,105,102,103,104,105,98,103,
                106,101,102,107,99,105,104,198,113,175,175,111,200,175,200,199,175,199,198,115,199,200,108,113,112,201,116,117,201,117,179,114,
                201,179,180,113,198,198,199,178,198,178,114,198,114,180,115,178,199,110,117,116,41,45,33,45,50,36,50,43,36,42,97,101,
                47,101,107,47,107,99,32,21,26,39,26,28,35,28,23,10,14,22,14,18,29,18,12,23,0,5,17,5,7,20,7,2,
                12,51,56,6,56,58,9,58,53,2,52,42,49,57,49,44,60,44,41,156,146,85,157,158,81,158,147,81,143,104,159,104,
                161,148,103,139,149,32,40,87,40,37,90,37,31,88,108,112,54,112,110,52,150,114,203,150,203,202,162,202,203,204,116,182,
                163,164,204,163,204,182,151,116,204,151,204,205,164,205,204,22,24,82,24,21,79,78,128,123,125,127,10,10,78,123,83,80,
                132,133,72,131,77,134,132,69,72,133,78,83,128,70,11,13,76,13,10,0,61,65,3,65,63,141,115,165,152,111,166,153,
                108,167,145,154,61,168,155,64,169,142,62,126,124,118,118,197,206,118,206,130,197,120,206,134,170,207,134,207,194,208,195,194,
                208,194,207,208,121,195,207,170,209,210,208,207,210,207,209,210,209,171,210,121,208,140,109,172,171,211,212,172,173,212,172,212,
                211,174,213,214,213,215,216,213,216,214,121,173,216,121,216,215,69,174,142,135,130,206,135,206,191,206,120,191,125,126,127,124,
                125,123,126,130,131,122,123,119,193,196,119,193,119,134,193,120,196,119,123,134,123,129,134,62,142,174,69,169,71,73,155,168,
                70,154,145,68,153,167,67,217,218,152,166,218,152,218,217,62,219,220,221,222,220,221,220,219,141,165,222,141,222,221,97,223,
                224,97,224,100,223,164,224,100,225,226,100,226,106,225,163,226,106,227,228,106,228,98,227,229,230,227,230,228,229,162,230,89,
                149,139,96,148,161,88,143,159,95,147,158,92,158,157,87,146,156,71,169,155,73,168,154,68,144,63,68,67,218,68,218,231,
                166,231,218,232,217,67,232,67,62,232,152,217,97,137,151,106,226,233,163,150,233,163,233,226,98,228,234,228,230,235,228,235,
                234,230,162,140,230,140,235,96,149,89,94,148,96,88,160,94,89,138,147,92,157,146,87,156,136,136,79,32,52,110,137,31,
                99,143,1,63,144,0,70,145,156,85,79,157,81,85,138,77,81,203,114,177,203,177,109,203,109,162,116,201,181,114,150,181,
                114,181,201,137,110,116,168,64,61,169,62,64,143,99,104,104,103,161,103,98,139,141,109,115,183,200,111,183,111,152,183,115,
                200,185,176,108,185,108,153,185,111,176,134,77,170,77,236,209,77,209,170,236,171,209,138,237,236,138,236,77,237,171,236,138,
                89,238,138,238,237,238,171,237,239,89,139,239,139,240,241,239,240,241,240,242,172,241,242,139,98,243,139,243,240,244,242,240,
                244,240,243,244,172,242,98,234,243,234,235,244,234,244,243,140,172,244,140,244,235,210,171,212,121,210,212,121,212,173,238,89,
                239,211,171,238,211,238,239,211,239,241,241,172,211,172,109,173,173,109,141,219,62,245,219,245,246,219,246,221,141,221,246,141,
                246,173,174,214,245,174,245,62,216,246,245,216,245,214,216,173,246,69,188,213,69,213,174,188,190,215,188,215,213,190,121,215,
                69,142,169,73,71,155,70,73,154,151,205,223,151,223,97,205,164,223,100,224,225,224,164,163,224,163,225,106,233,227,229,227,
                233,229,233,150,229,150,202,202,162,229,95,89,147,92,95,158,87,92,146,68,167,144,153,68,231,153,231,186,166,186,231,62,
                220,232,222,184,152,222,152,232,222,232,220,222,165,184,96,161,149,94,160,148,88,159,160,
            },
            // 12-13 (QV, review round 11): chunk fitted to its original footprint. 建议
            9 => new byte[] {
                247,17,208,207,254,145,9,102,0,21,209,49,0,102,8,136,0,118,208,17,255,42,8,132,0,30,208,60,255,240,8,111,
                0,59,208,208,254,222,8,116,0,252,207,9,255,50,9,106,0,8,208,34,255,194,9,97,0,109,208,180,255,54,9,111,
                0,173,233,199,254,68,28,246,0,94,234,64,255,168,28,250,0,243,233,236,254,141,28,249,0,150,233,238,254,126,28,249,
                0,99,233,45,255,93,28,247,0,166,48,204,254,247,23,193,0,2,49,70,255,92,24,204,0,37,49,42,255,7,24,194,
                0,228,48,251,254,86,24,203,0,121,48,32,255,143,24,211,0,106,48,211,254,71,24,203,0,253,32,10,18,0,9,111,
                0,93,33,50,18,248,8,112,0,179,32,4,18,12,9,110,0,107,32,40,18,18,9,109,0,251,32,233,17,45,9,112,
                0,195,32,174,17,170,9,113,0,170,36,239,254,180,232,68,0,150,36,199,254,12,233,65,0,255,36,238,254,243,232,70,
                0,160,36,60,255,131,232,69,0,80,37,55,255,46,233,71,0,5,37,26,255,200,232,71,0,229,243,235,254,118,224,180,
                0,100,244,57,255,81,224,168,0,198,243,17,255,107,224,182,0,110,243,235,254,181,224,193,0,217,243,199,254,202,224,185,
                0,82,243,39,255,178,224,196,0,27,230,180,18,48,5,36,211,251,230,60,19,199,4,34,211,102,230,255,18,218,4,34,
                211,33,230,219,18,155,4,34,211,135,249,119,20,52,20,200,126,240,249,75,20,116,20,198,96,209,249,191,20,198,19,205,
                152,225,248,67,20,18,20,197,155,183,37,186,37,11,235,0,0,55,37,195,37,218,234,0,0,152,37,176,37,186,234,0,
                0,172,37,93,37,164,234,0,0,249,37,129,37,38,235,6,0,56,37,133,37,110,234,0,0,57,255,244,29,176,229,34,
                0,139,1,225,30,7,228,86,0,230,0,178,30,110,228,69,0,109,1,244,30,99,228,78,0,236,0,68,30,222,227,78,
                0,138,1,157,30,217,227,89,0,48,0,236,29,44,228,62,0,196,0,120,30,38,228,71,0,191,19,161,26,118,18,111,
                0,141,19,200,26,33,18,114,0,36,19,67,26,210,18,118,0,72,43,140,34,222,2,23,0,110,43,142,34,152,2,21,
                0,55,43,187,34,86,2,18,0,13,43,197,34,61,2,17,0,120,42,246,34,23,1,9,0,105,37,184,33,207,254,76,
                0,119,37,7,34,125,254,78,0,39,38,21,34,133,254,62,0,219,37,81,34,7,254,74,0,227,37,148,34,103,253,81,
                0,160,20,26,20,47,21,87,0,220,19,195,19,143,21,94,0,184,22,37,14,121,22,80,0,224,21,252,13,183,22,79,
                0,92,22,93,14,92,22,78,0,208,22,150,14,231,21,77,0,104,23,102,14,2,22,81,0,142,47,71,21,50,19,147,
                0,92,47,133,21,49,19,149,0,105,47,16,21,119,19,152,0,26,47,184,19,247,19,162,0,111,42,154,15,153,20,231,
                0,23,43,227,15,141,20,220,0,222,42,102,15,255,20,226,0,198,43,38,15,51,21,213,0,102,43,149,15,242,20,218,
                0,52,20,122,26,96,18,105,0,190,19,90,26,170,18,110,0,39,232,19,15,11,247,81,0,163,232,15,15,73,246,81,
                0,83,232,127,14,43,246,78,0,181,220,39,255,16,19,197,0,18,219,235,8,121,7,147,0,71,219,71,9,233,6,154,
                0,155,219,134,9,128,6,156,0,233,243,250,24,158,244,255,211,173,242,103,24,37,245,255,211,117,241,210,9,72,24,167,
                0,126,239,124,19,161,12,0,138,163,239,161,19,118,12,0,156,246,239,187,19,135,12,0,168,102,240,253,19,71,12,0,
                205,97,19,82,34,112,231,147,0,207,28,25,30,152,8,126,123,214,28,65,30,110,8,127,117,155,28,84,30,121,8,127,
                133,205,28,121,30,63,8,128,123,184,28,174,30,196,7,130,134,215,39,93,36,249,245,138,0,98,40,63,36,164,246,124,
                0,119,40,58,36,177,246,123,0,179,40,8,36,223,246,118,0,138,6,71,23,163,19,255,209,85,6,93,23,131,19,255,
                211,163,6,140,23,85,19,255,211,175,6,196,23,244,18,250,211,211,32,145,14,245,21,255,0,203,32,197,14,188,21,255,
                0,235,32,0,15,78,21,255,0,82,45,8,28,7,11,98,0,126,45,235,27,229,10,92,0,146,35,16,26,195,3,91,
                0,116,228,179,9,234,14,168,0,141,37,44,36,32,244,164,0,168,19,196,32,229,240,255,60,159,253,218,25,21,252,182,
                211,125,10,222,28,66,251,144,211,93,40,219,19,20,14,216,0,83,38,95,26,235,5,80,0,68,219,52,9,51,7,149,
                0,52,244,24,25,149,244,255,211,207,242,121,24,69,245,255,211,39,242,197,9,142,24,167,0,242,241,220,9,110,24,167,
                0,34,241,184,9,56,24,168,0,65,240,218,19,125,12,0,185,97,19,17,34,36,231,145,0,98,19,51,34,58,231,146,
                0,82,19,92,34,158,231,148,0,180,28,141,30,20,8,128,124,23,40,88,36,17,246,133,0,152,40,30,36,190,246,120,
                0,200,6,176,23,30,19,254,211,63,33,165,14,214,21,255,0,35,33,230,14,128,21,255,0,101,45,9,28,228,10,95,
                0,194,35,35,26,190,3,89,0,51,35,225,25,232,3,96,0,14,35,222,25,238,3,98,0,250,17,14,32,202,242,255,
                211,216,26,126,30,122,6,140,211,120,247,88,18,211,20,182,0,241,244,58,18,20,19,153,0,168,29,75,27,180,8,118,
                0,3,26,236,28,198,11,110,0,38,249,74,27,134,238,120,0,230,248,47,27,160,238,124,0,42,246,247,25,46,242,224,
                211,211,245,210,25,82,242,227,211,118,248,248,26,45,238,113,0,73,248,226,26,61,238,115,0,250,244,110,25,141,242,228,
                211,181,244,77,25,165,242,228,211,86,248,205,18,222,20,186,0,70,248,209,18,214,20,186,0,48,234,51,19,23,8,31,
                211,224,234,77,19,138,8,23,211,249,236,145,19,243,9,0,211,25,238,181,19,179,10,0,211,187,25,3,29,221,11,110,
                0,34,26,18,29,140,11,112,0,109,25,32,29,218,11,109,0,85,25,42,29,199,11,109,0,130,5,41,23,147,19,255,
                211,16,3,197,22,116,19,241,211,196,1,141,22,95,19,235,211,33,21,234,32,231,241,255,0,185,20,248,32,22,241,254,
                0,145,240,55,20,62,11,0,211,130,240,10,20,36,12,0,211,185,10,44,22,62,20,255,0,40,13,217,24,53,19,223,
                0,110,254,51,20,165,20,213,0,249,248,253,18,246,20,188,0,16,249,62,27,210,237,102,0,227,245,216,25,3,242,219,
                211,95,248,203,18,226,20,186,0,130,247,86,18,217,20,182,0,171,235,103,19,21,9,13,211,191,239,240,19,194,11,0,
                211,162,25,33,29,209,11,110,0,87,25,247,28,40,12,108,0,48,25,46,29,193,11,108,0,220,3,229,22,132,19,246,
                211,53,5,28,23,146,19,254,211,232,0,105,22,82,19,231,211,166,13,90,25,150,18,209,0,137,13,57,25,198,18,213,
                0,208,7,240,23,10,19,254,211,204,7,235,23,17,19,254,211,141,13,13,25,12,19,215,0,54,13,236,24,36,19,221,
                0,80,7,178,23,78,19,255,211,151,6,108,23,127,19,255,211,67,30,75,31,31,6,133,0,41,30,38,31,123,6,132,
                0,60,30,209,30,221,6,129,0,70,30,183,30,237,6,128,0,136,227,118,16,153,5,48,0,140,227,118,16,169,5,48,
                0,234,229,137,18,55,5,36,211,234,229,137,18,57,5,36,211,69,13,28,25,228,18,218,0,73,7,180,23,74,19,255,
                211,57,30,20,31,163,6,130,0,46,30,253,30,179,6,130,0,54,30,219,30,217,6,129,0,105,227,113,16,24,5,47,
                0,107,227,118,16,46,5,47,0,196,229,136,18,172,4,34,211,196,229,136,18,175,4,34,211,145,227,116,16,182,5,49,
                0,234,229,137,18,58,5,36,211,202,17,48,27,176,13,106,0,13,16,151,27,76,9,16,211,57,30,82,31,16,6,134,
                0,246,17,153,32,188,239,243,0,7,5,32,30,123,237,0,0,84,6,212,29,195,240,21,211,143,237,197,17,7,13,0,
                0,173,229,93,16,183,7,58,0,229,231,218,18,155,6,41,211,19,230,135,18,96,5,37,211,47,231,227,16,140,253,73,
                0,70,230,151,18,168,3,34,211,105,236,217,18,71,246,136,0,105,240,100,22,142,245,219,211,124,20,1,33,156,240,252,
                0,159,19,236,32,255,239,251,0,251,255,5,29,94,237,40,0,118,255,82,28,156,240,77,211,24,250,31,21,8,18,217,
                211,190,13,108,25,128,18,207,0,0,8,19,24,222,18,251,211,61,30,16,31,160,6,130,0,8,35,26,126,151,152,126,
                152,109,151,128,152,136,153,154,136,154,124,153,44,154,94,6,124,75,9,17,36,92,57,56,28,32,122,113,63,49,15,29,
                84,129,20,22,72,77,22,155,156,22,156,88,155,105,156,28,138,50,24,120,83,4,3,2,2,3,1,7,3,5,12,11,
                9,17,16,14,13,16,18,20,19,23,19,21,23,30,25,28,27,30,29,31,33,32,36,33,34,39,40,37,47,45,49,56,
                58,52,57,51,58,57,58,55,53,58,51,88,59,89,64,65,62,63,64,62,67,70,68,74,76,75,77,74,78,87,85,86,
                92,1,91,57,33,36,55,32,33,2,34,4,4,35,0,26,31,25,25,32,28,13,27,15,18,10,8,17,9,10,0,11,
                6,7,94,131,1,95,96,157,54,158,159,157,158,159,158,160,132,159,160,132,160,97,161,51,162,163,161,162,163,162,164,133,
                163,164,133,164,98,135,165,166,135,166,99,165,41,166,100,101,168,100,168,167,39,167,168,102,137,170,102,170,169,38,169,170,
                139,52,104,50,30,28,48,29,30,171,88,172,107,171,172,107,172,106,60,173,174,108,141,174,108,174,173,66,71,65,65,69,
                62,45,110,142,49,112,143,175,42,114,115,175,114,43,176,177,176,116,144,176,144,177,73,75,72,15,81,14,14,82,17,84,
                81,80,87,82,81,74,118,145,78,119,146,72,61,73,147,62,121,24,83,23,23,84,20,77,21,22,77,24,21,148,69,123,
                149,67,150,150,22,21,90,1,96,26,13,8,8,0,35,125,110,46,178,71,125,178,125,179,126,178,179,180,103,181,180,181,
                127,180,127,132,128,127,117,75,73,9,17,82,86,118,17,86,79,15,49,73,61,183,73,183,182,114,182,183,134,73,184,134,
                184,185,184,42,185,121,130,129,130,148,20,22,88,72,1,3,7,4,5,3,6,5,0,4,0,5,6,7,5,9,11,10,
                8,10,11,15,14,16,17,18,16,15,16,13,21,24,23,26,25,27,25,30,27,35,34,31,31,34,33,46,45,47,49,48,
                47,46,47,50,50,47,48,54,53,51,54,52,53,53,52,58,56,55,58,89,59,61,69,70,67,69,71,70,77,76,74,79,
                80,81,83,87,84,85,87,83,90,91,1,57,55,33,55,56,32,2,36,34,4,34,35,26,35,31,25,31,32,13,26,27,
                15,27,29,13,18,8,18,17,10,0,8,11,11,93,6,131,95,7,186,51,161,187,186,161,187,161,163,97,187,163,97,163,
                133,134,188,165,134,165,135,188,41,165,99,189,153,99,153,136,189,44,153,101,102,190,101,190,168,190,39,168,137,103,191,137,
                191,170,191,38,170,138,52,139,52,140,104,50,48,30,48,49,29,172,88,156,105,106,172,105,172,156,192,59,193,192,193,107,
                192,107,108,194,60,174,141,109,194,141,194,174,65,71,69,142,111,45,112,45,111,113,49,143,195,41,196,116,195,196,116,196,
                115,197,43,177,117,197,177,117,177,144,72,75,76,72,76,77,15,79,81,14,81,82,84,87,81,87,86,82,145,119,74,146,
                120,78,88,89,72,72,89,61,147,122,63,23,83,84,77,78,24,123,67,149,19,123,149,80,122,147,83,146,85,85,145,86,
                198,199,59,198,59,60,200,201,199,200,199,198,200,144,201,61,202,203,204,205,203,204,203,202,116,115,205,116,205,204,66,111,
                142,70,206,207,109,141,207,109,207,206,67,208,209,106,105,209,106,209,208,46,104,140,43,137,41,44,102,101,12,99,136,9,
                134,135,39,97,133,95,131,211,95,211,210,212,210,211,212,211,213,37,212,213,51,91,90,69,130,62,71,110,125,19,150,21,
                20,123,19,80,147,121,85,146,119,86,145,118,59,199,214,201,215,214,201,214,199,144,116,215,144,215,201,61,203,183,205,114,
                183,205,183,203,205,115,114,64,143,112,66,142,110,70,207,216,141,108,216,141,216,207,68,217,218,217,107,106,217,106,218,50,
                104,46,41,137,102,44,101,100,9,99,12,96,95,220,96,220,219,221,219,220,221,220,222,40,221,222,131,94,223,131,223,211,
                213,211,223,213,223,224,37,213,224,57,92,91,79,113,122,225,60,194,194,109,152,194,152,226,194,226,225,128,226,152,227,71,
                178,109,227,178,109,178,126,228,54,229,228,229,230,228,230,151,228,151,126,230,128,151,124,6,93,93,12,124,12,136,124,124,
                154,231,154,44,100,154,100,231,232,124,231,233,234,232,233,232,231,233,231,100,233,37,234,223,94,124,223,124,232,223,232,234,
                223,234,224,37,224,234,36,2,92,84,80,129,22,67,209,22,209,155,209,105,155,28,56,138,24,78,120,92,2,1,7,6,
                94,1,7,95,39,38,97,38,132,97,40,39,98,39,133,98,233,100,167,39,37,233,39,233,167,190,102,169,38,39,190,38,
                190,169,193,59,88,193,88,171,107,193,171,59,192,173,59,173,60,192,108,173,45,46,110,49,45,112,196,41,42,196,42,175,
                115,196,175,41,195,176,41,176,43,195,116,176,74,75,118,78,74,119,147,63,62,150,67,22,219,235,90,219,90,96,219,221,
                236,219,236,235,221,40,236,237,90,235,238,237,235,238,235,236,40,98,238,40,238,236,162,51,90,162,90,237,164,162,237,164,
                237,238,98,164,238,125,46,239,125,239,179,239,126,179,140,240,239,140,239,46,240,126,239,140,54,228,140,228,240,228,126,240,
                241,54,157,242,241,157,242,157,159,242,159,132,242,132,127,191,103,180,38,191,180,38,180,132,103,43,243,103,243,181,243,127,
                181,244,60,225,244,225,226,244,226,245,117,245,226,117,226,128,229,54,241,229,241,242,229,242,230,230,242,127,230,127,128,243,
                43,197,243,197,117,243,117,127,118,75,17,184,73,182,114,42,184,114,184,182,134,9,73,129,80,121,121,62,130,130,20,129,
                11,12,93,158,54,51,158,51,186,158,186,187,158,187,160,97,160,187,134,185,188,185,42,41,185,41,188,99,166,189,166,41,
                44,166,44,189,139,50,138,138,56,52,52,54,140,217,68,246,217,246,108,217,108,107,68,70,216,68,216,246,216,108,246,111,
                65,112,65,64,112,143,64,113,64,63,113,123,69,67,80,79,122,83,120,146,85,119,145,60,244,198,245,200,198,245,198,244,
                117,144,200,117,200,245,61,59,214,61,214,202,214,215,204,214,204,202,215,116,204,66,65,111,70,71,227,70,227,206,227,109,
                206,67,68,218,67,218,208,218,106,208,43,103,137,44,41,102,220,95,210,222,220,210,222,210,212,37,40,222,37,222,212,51,
                57,91,69,148,130,71,66,110,19,149,150,20,148,123,50,139,104,9,135,99,79,49,113,
            },
            // 12-13 (QV, review round 11): split fitted to its original footprint. 建议
            10 => new byte[] {
                246,123,225,15,255,30,28,249,0,111,225,84,255,45,28,250,0,64,37,135,255,99,33,185,0,13,37,16,255,83,33,185,
                0,121,51,56,255,223,243,126,0,147,51,59,255,109,244,134,0,22,51,240,254,36,244,124,0,53,9,83,255,49,221,227,
                0,49,9,3,255,95,221,229,0,13,229,85,255,147,232,242,0,18,229,16,255,168,232,243,0,148,215,101,255,18,8,200,
                0,158,215,12,255,25,8,200,0,72,240,86,31,6,16,116,211,235,33,135,44,16,19,255,78,194,33,205,44,196,18,255,
                107,138,44,221,48,208,249,61,0,73,44,24,49,88,249,66,0,252,43,60,49,227,249,50,0,99,13,158,41,211,236,189,
                187,89,13,63,41,116,236,178,173,9,243,251,33,37,243,221,211,196,242,152,33,224,242,213,211,13,233,20,30,193,4,40,
                211,38,246,101,17,110,234,0,0,27,11,236,40,89,237,168,173,66,11,155,40,215,236,160,136,180,10,140,40,167,237,166,
                184,57,246,237,34,194,242,204,211,228,245,170,34,54,242,191,211,108,246,185,34,100,242,193,211,116,246,81,11,90,232,27,
                0,20,246,254,10,221,231,38,0,249,247,76,11,207,231,27,0,254,247,12,11,77,231,33,0,35,0,12,11,219,26,253,
                0,255,0,40,11,68,26,255,0,76,0,72,11,82,26,255,0,219,254,11,20,238,23,233,0,230,11,11,29,47,22,171,
                0,198,1,71,11,89,26,255,0,16,2,9,11,8,27,255,0,107,252,80,34,137,16,255,101,3,252,167,34,28,16,255,
                132,28,252,112,34,195,16,255,127,221,17,137,40,153,17,153,211,33,18,123,40,15,18,144,211,148,30,76,27,190,17,255,
                211,169,34,56,43,198,7,104,0,51,247,40,11,67,232,24,0,224,246,32,11,26,232,28,0,34,26,108,25,140,24,170,
                211,66,25,86,31,161,22,148,211,44,25,174,38,85,20,152,129,8,31,215,42,124,19,255,0,55,33,214,42,168,19,255,
                0,117,34,191,25,23,25,255,4,53,26,230,42,190,17,194,100,56,26,229,42,209,17,193,102,39,26,224,42,208,17,192,
                106,190,27,220,42,222,18,210,0,136,25,67,42,189,18,171,113,138,35,224,25,203,24,255,0,152,35,233,25,167,24,255,
                0,79,34,216,42,101,19,255,0,87,37,16,43,147,12,226,0,39,37,220,37,123,15,255,0,114,35,216,25,230,24,255,
                0,204,19,66,42,72,255,120,211,55,34,215,42,126,19,255,0,25,35,17,46,208,5,63,211,124,252,58,11,10,1,157,
                0,192,251,56,11,75,1,162,0,159,32,66,35,194,12,212,211,25,252,40,11,68,1,160,0,56,249,176,34,64,1,97,
                112,214,28,91,45,21,243,120,0,88,35,211,25,244,24,255,0,38,39,213,46,74,6,55,133,10,34,214,42,147,19,255,
                0,251,6,10,20,156,24,252,0,160,15,19,41,54,255,73,211,140,1,252,25,83,234,79,140,70,35,208,25,254,24,255,
                0,240,1,44,20,255,254,111,0,204,33,214,42,162,19,255,0,77,11,203,34,235,1,5,195,136,242,94,32,110,10,108,
                211,134,247,81,34,160,1,115,211,9,35,201,25,14,25,255,0,131,33,214,42,169,19,255,0,96,251,76,11,86,1,164,
                0,138,1,28,26,148,234,76,155,193,34,195,25,23,25,255,0,81,224,189,14,106,6,0,0,130,220,92,255,32,18,182,
                0,214,6,41,20,68,24,252,0,223,252,73,11,20,1,155,0,249,25,203,42,13,18,187,111,82,26,227,42,18,18,192,
                86,86,1,236,25,187,234,72,162,72,14,138,40,160,255,55,211,59,39,178,46,112,6,59,123,206,25,173,42,73,18,181,
                113,160,1,212,25,18,234,84,123,124,14,187,40,121,255,59,211,140,26,225,42,84,18,193,63,175,28,109,45,91,243,124,
                0,171,25,138,42,125,18,176,113,223,38,4,47,83,6,57,154,219,232,85,15,26,22,105,0,209,28,44,45,230,242,118,
                0,227,26,223,42,143,18,196,36,107,249,133,34,118,1,94,96,30,249,202,34,111,1,97,123,147,25,102,42,165,18,173,
                111,11,238,8,32,243,251,240,211,77,27,221,42,191,18,202,6,233,237,214,31,208,251,239,211,62,229,180,14,119,16,121,
                0,249,18,68,40,85,18,138,211,228,18,170,40,33,18,141,211,251,236,109,28,204,249,242,0,15,241,82,29,151,241,167,
                0,197,237,83,31,131,251,241,211,65,242,79,32,125,242,199,211,231,243,42,28,11,240,106,0,28,243,246,31,6,242,183,
                211,0,13,191,37,46,235,137,0,112,17,73,42,40,238,249,0,109,246,147,26,92,19,255,0,204,252,213,30,143,18,255,
                0,190,241,52,30,209,16,152,211,122,245,178,32,89,16,248,211,204,32,224,43,58,19,255,0,119,33,112,43,114,19,255,
                0,39,29,62,43,234,18,237,0,179,229,49,24,100,5,0,0,90,232,181,24,213,255,81,0,71,231,246,26,23,5,13,
                211,174,232,60,27,38,2,52,211,106,11,3,35,213,1,6,211,235,10,139,40,191,238,188,211,0,34,98,43,105,19,255,
                0,30,34,98,43,90,19,255,0,104,19,243,40,187,17,149,211,104,19,246,40,175,17,150,211,66,14,180,41,85,239,255,
                211,136,13,149,41,4,238,218,211,97,19,246,40,163,17,151,211,232,18,178,40,26,18,142,211,235,18,181,40,21,18,142,
                211,225,18,173,40,30,18,141,211,240,10,142,40,195,238,188,211,180,17,169,42,146,238,255,0,188,17,179,42,174,238,255,
                0,205,247,205,34,100,250,221,211,214,247,218,34,237,250,212,211,1,33,0,43,150,14,255,0,95,28,223,42,134,18,225,
                0,68,35,1,26,51,24,255,0,31,34,252,32,134,16,255,211,27,33,153,26,58,21,255,211,213,15,67,36,149,19,137,
                0,208,21,62,36,205,20,101,0,4,18,69,40,35,18,143,211,166,33,103,43,118,19,255,0,250,245,221,28,153,239,87,
                0,235,245,233,32,107,241,161,211,203,247,101,34,152,1,112,211,88,248,97,34,69,4,106,211,85,246,228,28,182,239,90,
                0,43,250,53,28,16,3,103,0,101,246,242,32,147,241,164,211,144,247,189,32,120,247,251,211,133,250,151,31,3,6,128,
                0,195,247,162,34,31,249,237,211,123,238,115,27,128,17,88,0,218,239,105,30,96,16,108,211,22,2,56,24,74,233,104,
                0,146,0,54,24,197,233,79,0,31,11,218,37,204,235,133,0,117,1,200,24,191,238,39,0,40,9,114,31,64,1,32,
                0,27,20,116,30,117,22,75,0,60,25,46,33,13,22,149,211,169,24,60,31,156,22,135,211,33,20,243,26,141,23,67,
                0,178,24,202,25,79,24,134,211,106,20,209,23,144,24,63,0,196,24,9,25,141,24,136,211,177,27,203,21,201,25,205,
                0,39,28,128,25,173,24,218,211,130,26,141,24,215,24,179,211,29,21,108,22,16,25,68,0,238,24,180,24,171,24,140,
                211,47,34,96,43,74,19,255,0,214,33,99,43,115,19,255,0,142,34,192,25,23,25,255,0,246,39,125,47,173,3,0,
                0,175,38,88,47,0,1,0,0,185,36,165,46,162,3,1,211,242,37,200,46,51,6,54,211,171,23,163,43,23,250,178,
                0,53,32,199,45,129,253,97,0,107,21,214,42,27,253,153,211,202,33,239,45,13,2,37,211,84,19,243,40,159,17,151,
                211,238,252,83,31,22,18,255,0,156,245,216,32,16,16,249,211,100,27,221,42,197,18,204,0,252,37,78,44,122,10,172,
                0,37,40,18,47,66,4,5,0,205,35,185,43,126,15,255,0,151,15,38,36,89,19,142,0,163,17,24,40,198,17,151,
                211,182,17,157,42,135,238,255,0,198,247,181,34,144,249,232,211,133,26,214,35,175,19,196,211,251,31,141,35,105,13,226,
                211,13,29,1,43,99,14,241,0,233,28,119,40,99,15,242,0,116,27,222,42,168,18,206,0,146,34,195,25,12,25,255,
                0,176,32,116,26,189,21,255,211,177,33,111,39,37,10,158,0,168,32,104,35,170,12,210,211,199,32,90,35,219,12,215,
                211,16,40,73,47,241,3,0,0,101,11,232,40,230,238,200,211,141,11,240,40,30,239,208,211,66,34,70,45,239,13,255,
                211,59,0,22,24,51,234,69,0,90,0,38,24,3,234,73,0,253,13,37,37,87,8,29,211,171,231,126,24,2,9,36,
                0,104,237,1,27,36,16,68,0,82,232,31,27,2,7,33,211,153,239,78,30,13,16,101,211,131,23,161,42,249,9,236,
                211,167,29,32,44,30,13,237,211,129,11,217,32,200,8,0,0,2,0,217,23,81,234,66,0,135,250,76,34,56,15,255,
                211,95,0,38,24,244,233,74,0,35,40,52,47,0,4,0,0,120,53,61,120,61,121,46,120,121,110,119,1,9,122,123,
                122,124,125,122,125,123,124,118,22,124,22,125,24,9,123,24,123,126,127,126,123,127,123,125,22,127,125,13,87,23,38,37,
                24,111,7,128,111,128,129,128,20,129,130,38,131,133,132,130,133,130,131,133,131,44,13,132,133,16,2,5,3,0,8,15,
                58,99,134,54,55,134,55,135,14,134,135,54,134,136,54,136,60,134,14,136,94,137,138,94,138,9,137,139,140,137,140,138,
                139,23,140,34,7,9,17,4,7,49,91,72,86,141,142,86,142,27,141,101,142,16,17,18,28,30,29,32,31,50,49,34,
                50,41,1,2,12,0,1,10,12,9,10,7,8,6,8,4,3,5,2,2,1,0,118,23,116,21,29,22,20,25,19,34,
                32,50,71,49,74,82,26,104,27,92,100,37,38,35,2,77,83,143,79,69,143,69,144,14,143,144,103,98,146,103,146,145,
                45,145,146,147,19,148,147,148,81,147,81,68,35,40,37,98,59,149,98,149,146,45,146,149,108,103,151,108,151,150,46,150,
                151,115,108,150,115,150,152,46,152,150,15,117,14,16,66,63,61,115,152,61,152,121,46,121,152,153,27,142,105,153,142,105,
                142,101,15,102,78,76,154,155,76,155,107,154,19,155,75,156,157,75,157,114,156,28,157,16,5,4,33,34,49,50,31,49,
                119,94,95,52,51,47,103,108,61,158,65,54,158,54,159,57,158,159,89,83,63,65,48,66,66,160,63,161,162,160,161,160,
                66,161,47,162,163,39,164,120,165,163,120,163,164,120,164,53,46,165,120,135,55,90,135,90,166,14,135,166,167,24,126,167,
                126,127,167,127,168,22,29,168,22,168,127,114,169,170,114,170,43,169,88,170,116,87,88,91,24,37,24,171,172,24,172,38,
                171,173,174,171,174,172,173,30,174,175,38,172,113,175,172,113,172,174,113,174,176,174,30,176,110,38,130,110,130,177,132,178,
                177,132,177,130,132,13,178,12,10,0,10,8,0,8,6,3,179,7,34,179,34,180,104,179,180,128,7,181,26,20,128,26,
                128,181,9,24,32,9,32,34,2,62,67,72,74,49,182,84,183,182,183,86,182,86,100,97,96,84,6,4,5,37,40,36,
                164,39,184,185,53,164,185,164,184,185,184,186,52,185,186,184,39,187,186,184,187,186,187,188,52,186,188,52,188,51,189,187,
                39,189,39,80,189,190,188,189,188,187,190,51,188,2,56,191,192,193,191,192,191,56,192,51,193,35,38,1,191,194,41,191,
                41,2,191,193,195,191,195,194,193,51,195,41,35,1,42,43,44,12,95,11,9,12,11,10,9,7,4,8,7,3,6,5,
                3,2,0,21,28,29,171,24,167,171,167,168,171,168,173,29,30,173,29,173,168,20,26,25,31,32,24,71,97,33,82,92,
                25,2,67,77,144,69,64,144,64,196,14,144,196,197,85,79,197,79,143,14,197,143,2,83,89,166,90,85,166,85,197,14,
                166,197,2,89,93,151,103,145,45,46,151,45,151,145,93,198,56,93,56,2,57,58,15,199,18,200,199,200,201,199,201,202,
                199,202,109,201,70,202,107,203,204,205,206,204,205,204,203,68,70,206,68,206,205,81,105,45,59,57,207,59,207,149,45,149,
                207,96,80,39,35,41,40,38,208,131,208,42,44,208,44,131,44,43,209,44,209,133,209,13,133,210,60,136,117,210,136,117,
                136,14,15,99,106,15,106,112,15,112,117,63,62,2,65,16,212,65,212,211,102,211,212,64,65,213,64,213,196,14,196,213,
                63,2,16,16,65,66,39,163,214,163,165,215,163,215,214,165,46,45,165,45,215,78,109,15,111,216,154,111,154,76,216,19,
                154,113,176,217,113,217,75,176,30,217,17,16,4,115,61,108,61,53,57,53,185,218,52,47,218,52,218,185,219,53,218,73,
                219,218,73,218,47,48,220,221,57,53,221,57,221,220,57,59,61,59,98,61,98,103,61,58,57,99,48,65,158,48,158,220,
                57,220,158,60,222,159,60,159,54,222,57,159,65,64,54,54,64,55,64,69,79,85,90,64,90,55,64,60,210,222,117,57,
                222,117,222,210,117,112,57,57,112,106,106,99,57,64,79,85,83,77,63,77,67,62,63,77,62,63,160,223,160,162,224,160,
                224,56,160,56,223,162,47,224,192,56,224,51,192,224,51,224,47,223,198,93,223,93,63,223,56,198,93,89,63,66,48,225,
                225,226,227,225,227,66,226,73,227,43,42,113,18,199,228,109,78,228,109,228,199,40,41,80,25,229,230,105,81,230,105,230,
                229,109,202,231,109,231,15,202,70,231,33,232,233,232,92,82,232,82,233,36,40,97,37,36,74,28,21,88,76,107,18,68,
                81,45,118,116,21,141,86,234,101,141,234,101,234,45,235,119,236,237,235,236,237,236,238,13,23,237,13,237,238,225,48,221,
                219,226,225,219,225,221,219,221,53,73,226,219,111,129,216,129,20,19,129,19,216,213,65,211,14,213,211,14,211,102,239,57,
                240,239,240,70,239,70,68,107,155,203,147,205,203,147,203,155,147,155,19,147,68,205,18,107,204,18,204,200,200,204,206,200,
                206,201,70,201,206,12,1,95,80,41,194,80,194,189,194,195,190,194,190,189,195,51,190,96,39,84,97,40,96,84,33,97,
                84,39,241,84,241,183,241,86,183,33,84,182,33,182,242,100,242,182,86,27,100,181,7,179,104,26,181,104,181,179,110,1,
                38,208,38,175,42,208,175,42,175,113,91,31,24,243,43,170,87,243,170,87,170,88,116,23,87,88,21,116,94,11,95,235,
                137,94,235,94,119,237,139,137,237,137,235,237,23,139,95,1,119,75,217,156,217,30,28,217,28,156,15,14,102,25,27,153,
                25,153,229,105,229,153,27,25,92,82,25,26,71,33,49,49,31,91,9,11,94,111,17,7,209,43,243,209,243,87,209,87,
                13,9,138,122,140,124,122,140,122,138,140,23,118,140,118,124,236,119,110,236,110,177,238,236,177,238,177,178,13,238,178,37,
                72,91,241,39,214,234,86,241,234,241,214,234,214,215,45,234,215,118,21,22,36,71,74,34,244,180,244,82,104,244,104,180,
                33,242,232,100,92,232,100,232,242,207,57,239,45,207,239,45,239,68,45,105,101,16,245,212,78,102,212,78,212,245,76,18,
                17,43,75,114,169,114,157,88,169,157,88,157,28,37,74,72,36,97,71,33,233,244,33,244,34,233,82,244,15,231,240,15,
                240,57,231,70,240,25,230,148,25,148,19,230,81,148,40,80,96,18,228,245,18,245,16,228,78,245,17,111,76,43,113,75,
                66,227,161,73,47,161,73,161,227,
            },
            // 12-13 (QV, review round 11): split fitted to its original footprint. 建议
            11 => new byte[] {
                247,91,219,96,255,89,13,24,0,81,219,129,255,157,12,19,0,140,219,8,255,35,13,21,0,67,219,62,255,2,13,23,
                0,1,236,130,255,241,30,136,0,161,235,104,255,221,30,135,0,204,235,6,255,159,30,138,0,243,235,48,255,225,30,137,
                0,18,40,105,255,140,23,121,0,192,39,173,255,242,23,134,0,216,39,8,255,128,23,125,0,183,39,37,255,237,23,133,
                0,242,39,65,255,216,23,127,0,169,32,2,255,193,232,151,0,16,33,125,255,6,233,147,0,166,32,51,255,113,232,158,
                0,181,32,154,255,109,232,157,0,237,32,51,255,165,232,155,0,8,240,1,255,138,223,108,0,153,239,142,255,111,223,105,
                0,96,240,129,255,48,223,106,0,228,239,44,255,67,223,103,0,235,239,87,255,53,223,102,0,186,229,213,44,212,9,135,
                211,47,230,109,45,131,9,140,211,234,229,59,45,40,9,130,211,230,229,63,45,162,9,136,211,201,23,224,32,146,16,242,
                109,45,24,215,32,76,16,242,92,196,23,65,33,60,16,244,131,97,243,246,46,146,237,50,134,204,243,157,46,248,236,35,
                103,39,243,182,46,30,237,41,102,103,243,218,46,41,237,41,117,200,17,234,8,198,232,94,0,187,18,158,8,191,232,95,
                0,159,17,81,8,253,231,97,0,46,18,168,8,196,232,95,0,220,17,149,8,72,232,96,0,182,16,206,15,45,234,71,
                0,58,16,178,16,8,234,69,0,53,19,242,8,242,232,94,0,174,19,77,8,95,232,99,0,243,18,200,8,3,233,95,
                0,106,19,178,8,159,232,96,0,73,20,98,12,167,233,77,0,128,0,189,37,171,18,160,91,244,255,75,38,147,18,171,
                144,195,255,13,38,34,19,173,151,52,0,5,38,229,18,165,119,255,11,88,35,148,17,166,129,80,12,69,35,210,17,170,
                105,160,12,156,35,101,17,175,143,75,12,142,35,103,17,170,139,173,20,4,37,65,251,158,211,116,20,23,37,79,253,145,
                211,224,20,241,36,82,251,156,211,164,20,30,37,223,251,154,211,95,12,68,40,200,241,255,96,26,12,105,40,96,241,255,
                109,241,11,193,40,11,242,255,136,30,12,161,40,166,241,255,124,212,22,97,28,4,240,64,103,191,21,115,34,13,247,166,
                211,158,0,160,8,227,25,229,0,185,255,0,9,240,25,231,0,120,255,111,8,146,26,236,0,12,0,178,8,224,25,230,
                0,119,255,173,8,99,26,235,0,255,255,179,29,99,21,178,0,108,255,18,30,171,21,185,0,66,7,64,24,157,21,152,
                0,89,7,27,24,16,22,156,0,61,1,224,8,209,25,227,0,28,1,115,8,93,26,234,0,61,1,178,8,49,26,231,
                0,142,238,101,28,195,17,161,155,156,22,141,29,172,240,81,194,107,22,202,29,205,240,88,211,140,22,65,29,107,240,79,
                170,133,21,140,34,253,246,171,211,150,236,7,43,232,15,149,211,38,243,50,42,3,12,226,211,187,241,216,42,231,9,194,
                46,65,246,104,34,188,21,255,0,234,242,250,26,213,23,234,0,165,246,207,36,35,21,255,0,243,238,149,26,85,24,148,
                0,253,246,207,39,33,20,255,55,13,236,40,27,160,21,105,0,223,235,191,30,58,20,106,0,73,236,185,42,90,16,140,
                180,216,246,33,40,180,19,255,67,242,5,134,39,79,2,50,125,169,255,219,43,207,239,180,211,200,236,50,46,139,251,189,
                211,137,236,248,45,35,251,190,208,243,255,131,43,44,239,181,211,193,8,245,8,91,1,183,0,111,6,1,39,57,2,53,
                79,135,22,228,34,207,5,190,211,32,32,32,16,236,19,255,0,138,16,90,36,90,7,147,202,28,22,44,35,198,6,203,
                211,172,9,159,8,81,1,188,0,57,10,233,8,98,1,187,0,86,16,46,36,106,6,129,188,119,16,86,36,163,6,135,
                200,195,255,190,43,103,239,181,211,29,9,173,8,82,1,186,0,166,236,24,46,93,251,189,211,139,255,121,41,7,255,0,
                211,214,254,204,41,249,253,0,211,142,242,231,44,188,251,191,211,95,16,82,36,91,7,143,195,81,16,59,36,185,6,132,
                189,105,22,251,34,21,6,194,211,52,22,48,35,13,6,194,211,56,6,63,39,91,2,50,99,18,6,99,39,120,2,48,
                111,172,255,205,43,154,239,180,211,245,255,159,43,79,239,181,211,247,31,66,16,31,20,255,0,234,8,206,8,83,1,185,
                0,102,9,164,8,83,1,187,0,252,9,191,8,72,1,190,0,24,10,212,8,106,1,186,0,188,236,235,42,81,249,214,
                0,8,243,34,45,169,236,27,0,6,251,104,37,44,20,255,0,164,255,54,35,9,20,177,0,217,230,213,40,36,5,75,
                0,156,228,153,39,149,9,91,0,57,230,200,43,214,7,109,211,124,229,96,43,76,9,117,211,240,23,173,27,85,244,92,
                0,143,23,211,26,250,239,43,0,243,22,188,30,143,245,133,211,142,22,220,29,18,241,89,211,234,4,85,35,155,237,156,
                0,156,12,125,37,120,240,238,0,215,1,102,40,147,238,176,211,193,6,198,41,104,240,205,211,18,5,8,37,74,6,21,
                0,79,9,167,37,151,250,247,0,180,24,59,29,70,255,164,0,175,24,212,28,67,252,162,0,94,23,150,31,143,251,156,
                211,91,23,94,31,232,249,153,211,48,234,102,43,68,14,159,211,189,234,86,43,185,14,154,211,233,16,69,36,80,7,154,
                211,166,16,95,36,17,7,145,211,149,22,214,26,103,239,57,0,84,23,236,26,162,239,44,0,164,21,187,31,74,17,238,
                0,120,24,116,31,227,16,238,0,109,14,172,33,156,9,120,0,235,14,138,31,144,6,89,0,160,16,60,36,172,5,126,
                211,52,17,183,33,18,2,122,211,148,228,212,39,46,10,103,0,149,228,208,39,56,10,103,0,116,229,161,43,234,9,127,
                211,116,229,161,43,236,9,127,211,148,228,213,39,35,10,102,0,116,229,162,43,231,9,127,211,11,243,33,45,167,236,26,
                0,170,243,5,45,129,236,19,0,174,243,3,45,128,236,19,0,251,234,77,43,228,14,152,211,9,10,221,40,10,244,255,
                211,47,10,229,40,164,243,255,211,208,234,46,33,110,18,109,0,211,233,96,33,121,17,115,0,243,230,9,42,229,11,158,
                211,182,230,21,42,170,11,155,211,141,247,228,45,66,238,83,211,97,247,243,45,76,238,82,211,242,248,97,45,4,238,95,
                211,23,249,80,45,253,237,97,211,166,12,123,37,132,240,240,0,88,23,236,26,170,239,44,0,35,22,192,26,127,239,67,
                0,54,22,188,26,104,239,64,0,247,255,156,35,188,19,171,0,97,0,212,35,80,19,164,0,37,0,158,35,157,19,168,
                0,174,11,218,33,92,18,162,0,75,11,164,33,66,18,157,0,114,230,83,39,97,12,148,0,230,229,130,43,113,10,140,
                211,73,237,196,27,184,19,135,0,155,236,27,30,142,19,123,0,168,236,6,43,211,15,150,211,1,240,236,27,199,19,200,
                0,36,241,105,30,25,19,228,0,65,245,243,38,130,17,255,0,199,246,12,39,43,20,255,0,107,244,3,39,252,15,255,
                0,228,246,247,38,105,20,255,0,213,12,169,37,249,240,253,0,35,247,25,43,160,236,29,0,65,23,252,33,111,10,231,
                211,103,23,90,33,70,8,207,211,194,15,99,30,91,3,105,0,76,18,56,32,232,253,171,211,228,18,128,28,94,249,226,
                0,92,22,197,29,240,240,91,211,239,21,165,26,158,239,72,0,85,236,242,45,144,251,185,211,74,243,39,42,22,12,228,
                211,216,4,220,39,191,1,49,211,106,237,196,45,97,253,190,211,7,242,149,43,207,4,156,211,241,234,93,44,172,9,190,
                211,249,235,172,33,72,19,112,0,81,248,157,45,14,238,88,211,38,248,172,45,27,238,86,211,79,249,53,45,248,237,100,
                211,124,24,116,31,224,16,238,0,191,24,160,31,147,16,238,0,67,11,162,33,51,18,157,0,177,238,195,27,12,20,166,
                0,22,243,3,42,23,12,225,211,250,6,196,41,129,240,208,211,113,7,200,41,191,240,215,211,192,7,200,41,35,241,223,
                211,216,7,197,41,59,241,225,211,37,23,5,34,48,12,245,211,27,23,4,34,119,12,246,211,57,23,254,33,202,10,234,
                211,158,16,62,36,185,5,126,211,150,16,73,36,12,6,130,211,155,16,93,36,78,6,133,211,150,16,93,36,212,6,140,
                211,92,238,97,46,50,248,209,211,53,243,137,46,129,240,113,211,230,255,188,38,217,15,178,211,135,237,53,46,144,249,203,
                211,193,24,160,31,143,16,238,0,109,7,208,41,204,240,215,211,2,8,191,41,84,241,228,211,43,23,3,34,200,11,242,
                211,154,16,93,36,73,6,133,211,174,245,116,42,203,6,130,211,15,245,148,42,223,6,137,211,6,2,18,19,127,128,127,
                96,32,127,32,128,129,86,70,129,70,130,48,129,130,131,19,1,131,1,132,133,131,132,133,132,134,25,133,134,135,14,136,
                138,137,135,138,135,136,138,136,77,63,137,138,40,139,140,142,59,140,142,140,139,142,139,141,141,97,142,143,69,144,99,143,
                144,99,144,58,16,20,36,101,8,146,101,146,145,147,145,146,147,146,148,63,147,148,149,91,150,149,150,26,149,26,23,102,
                151,152,103,55,152,103,152,151,45,153,154,45,154,16,153,62,154,72,9,156,72,156,155,27,155,156,71,157,158,106,159,160,
                106,160,158,106,158,157,159,54,160,10,12,11,17,16,14,22,21,19,21,22,20,32,33,31,38,34,37,44,43,41,35,44,
                42,48,49,47,51,53,50,57,56,54,138,77,78,78,63,138,56,80,54,74,73,64,161,3,0,161,0,162,161,162,164,161,
                164,163,23,163,164,1,3,161,1,161,165,165,161,163,165,163,166,23,166,163,1,21,3,3,18,2,25,95,110,19,128,167,
                19,167,22,128,32,167,168,169,20,168,20,22,168,31,169,13,21,15,15,20,16,39,38,36,39,34,38,35,38,37,35,36,
                38,41,45,44,44,45,42,10,17,8,11,7,6,11,4,7,6,0,2,150,91,170,150,170,24,150,24,26,171,60,172,112,
                111,171,112,171,172,90,173,174,90,174,89,175,176,174,175,174,173,175,23,176,114,52,102,115,53,107,29,51,27,116,57,117,
                118,60,119,119,60,93,177,30,178,177,178,94,177,94,120,31,179,180,108,121,180,108,180,179,88,48,92,84,85,70,40,140,
                181,40,181,39,140,59,181,182,14,16,182,16,154,62,182,154,183,184,45,183,45,41,183,79,184,73,72,71,74,67,66,65,
                69,68,68,70,66,70,185,130,185,49,48,185,48,130,69,186,187,186,46,49,186,49,187,9,101,122,72,188,189,188,51,50,
                188,50,189,123,67,109,124,64,104,125,126,43,126,73,105,190,162,0,190,0,5,191,164,162,191,162,190,191,23,164,90,89,
                192,90,192,193,192,76,193,194,81,91,194,91,83,79,78,77,85,84,196,85,196,195,76,195,196,18,13,6,13,10,6,197,
                86,198,92,82,197,92,197,198,199,84,86,199,86,197,82,199,197,86,200,198,88,92,198,88,198,200,200,86,129,88,200,129,
                88,129,48,146,8,14,146,14,135,148,146,135,148,135,137,63,148,137,69,65,39,98,39,65,39,201,144,39,144,69,201,58,
                144,42,45,16,169,202,40,169,40,20,169,31,202,36,42,16,20,40,36,203,28,204,100,203,204,100,204,63,188,72,155,51,
                188,155,51,155,27,205,71,158,205,158,160,205,160,206,54,80,206,54,206,160,207,71,205,207,205,206,207,206,208,80,78,208,
                80,208,206,41,71,207,41,207,209,209,207,208,209,208,78,71,105,73,0,3,2,4,5,7,5,6,7,8,9,12,9,11,
                12,8,12,10,13,15,17,16,17,15,25,26,24,25,23,26,27,28,29,32,30,33,43,44,35,51,52,53,78,80,63,56,
                63,80,59,61,58,58,61,60,67,68,66,65,68,67,74,75,73,132,1,165,134,132,165,134,165,166,23,25,134,23,134,166,
                1,19,21,3,21,18,110,96,210,110,210,25,22,167,168,167,32,31,167,31,168,13,18,21,15,21,20,36,40,39,35,42,
                36,10,13,17,8,17,14,10,11,6,11,9,4,6,5,0,170,91,81,24,170,81,92,47,211,92,211,82,93,60,171,93,
                171,212,171,111,212,94,113,112,213,83,214,213,214,113,213,113,95,194,83,215,81,194,215,81,215,24,87,5,4,5,87,89,
                90,216,173,91,149,175,91,175,173,91,173,216,149,23,175,89,174,190,89,190,5,176,191,190,176,190,174,176,23,191,114,107,
                53,115,106,50,29,52,51,100,57,116,117,55,103,99,60,118,217,33,218,120,108,217,120,217,218,219,31,180,121,97,219,121,
                219,180,92,48,47,85,87,66,87,4,66,9,72,74,66,70,85,70,86,84,9,74,4,74,66,4,39,181,201,59,58,201,
                59,201,181,136,14,182,62,77,136,62,136,182,41,209,183,209,78,79,209,79,183,45,184,153,184,79,62,184,62,153,77,62,
                79,73,75,72,75,74,72,74,64,67,68,69,70,70,69,187,70,187,185,187,49,185,220,122,221,220,221,28,220,28,27,71,
                72,189,71,189,222,189,50,222,98,67,123,109,64,124,104,73,125,216,90,193,216,193,76,216,76,91,83,91,76,87,85,195,
                87,195,223,195,76,223,89,87,223,89,223,192,76,192,223,84,199,196,199,82,224,199,224,76,199,76,196,83,76,224,83,224,
                82,35,104,125,37,109,124,59,225,226,59,226,61,225,121,226,60,227,228,227,108,120,227,120,228,46,99,118,29,229,230,229,
                117,103,229,103,230,28,203,231,203,100,116,203,116,231,106,115,233,106,233,232,57,232,233,107,114,235,107,235,234,55,234,235,
                30,236,237,236,95,113,236,113,237,47,238,211,238,111,82,238,82,211,30,96,239,96,110,239,122,101,240,122,240,221,28,221,
                240,61,226,241,121,108,241,121,241,226,60,228,242,228,120,94,228,94,242,119,47,49,46,119,49,243,29,28,243,28,231,116,
                243,231,115,107,244,115,244,233,57,233,244,114,102,152,114,152,235,55,235,152,83,245,246,245,111,112,245,112,246,30,239,236,
                239,110,95,239,95,236,29,102,52,19,131,127,210,96,127,210,127,131,210,131,133,133,25,210,40,202,139,202,31,219,202,219,
                141,202,141,139,219,97,141,186,69,143,46,186,143,46,143,99,240,101,145,204,28,240,204,240,145,204,145,147,63,204,147,71,
                222,157,50,106,157,50,157,222,25,24,95,114,53,52,115,50,53,33,30,177,33,177,218,120,218,177,31,33,217,31,217,179,
                217,108,179,9,8,101,37,34,109,34,123,109,35,37,104,37,124,104,43,35,125,125,73,126,41,43,105,43,126,105,98,34,
                39,63,56,100,71,41,105,172,60,242,172,242,94,172,94,112,178,30,237,94,178,237,94,237,113,214,83,246,113,214,246,113,
                246,112,215,83,213,24,215,213,24,213,95,100,56,57,117,57,55,99,58,60,156,9,122,156,122,220,27,156,220,123,34,98,
                98,65,67,109,67,64,104,64,73,59,142,225,142,97,121,142,121,225,61,241,227,61,227,60,241,108,227,159,106,232,57,54,
                159,57,159,232,244,107,234,55,57,244,55,244,234,93,212,238,93,238,47,212,111,238,30,32,96,119,93,47,46,118,119,229,
                29,243,117,229,243,117,243,116,83,82,245,82,111,245,230,151,102,230,102,29,230,103,151,
            },
            _ => throw new System.ArgumentOutOfRangeException(nameof(index))
        };
        #endregion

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
