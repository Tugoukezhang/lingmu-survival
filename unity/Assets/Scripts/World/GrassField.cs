using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public class GrassField : MonoBehaviour
    {
        public IslandTerrain terrain;
        public IslandWalkMap walk;
        public int seed = 1;
        public float tuftsPerTile = 6.5f, flowersPerTile = .45f, meadowFlowers = 4f;
        // 12-12 (QR, review round 9): Set before Build to calm this island's grass cards and painted turf together. 建议
        [Range(0, 1)] public float tickContrast = 1f;
        // 11-28 (owner: grass "一簇一簇的", fields in 原神 / 塞尔达 are continuous): a dense lawn of small camera-facing cards
        // cut from one painted strip of blades (Art/Ground/grass_lawn.png) covers the grass; the old tufts stay as accents
        // 12-06 (质感大修, owner: "草的纹理也很小了，也不见了"): a thicker, taller lawn and fuller tufts   // 建议
        public bool quietOpenTurf;        // expedition islands: lawn gathered round the resources (OpenTurf)
        public float lawnPerTile = 26f;   // cards are twice as wide since half of each is buried (LawnBury)
        const float LawnBury = .5f;   // must match GrassLawn.mat _Bury
        const float TuftShare = .62f;   // 建议 (bigger clumps, gathered in patches)

        // Below the 511-matrix limit of instancing variants which also upload worldToObject.
        const int Batch = 480, Chunk = 12;
        struct Draw { public Mesh mesh; public Material mat; public Matrix4x4[] matrices; public Bounds bounds; public bool lawn; }
        readonly List<Draw> draws = new List<Draw>();
        readonly List<Material> owned = new List<Material>();
        Mesh tuft, petal, quad;
        Texture2D builtFor;
        MaterialPropertyBlock groundProps;
        public int TuftCount { get; private set; }

        void Start() => Build();
        void OnDisable() => Clear();

        static void Drop(Object o)
        {
            if (!o) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
        void Clear()
        {
            foreach (var m in owned) Drop(m);
            owned.Clear(); draws.Clear(); Drop(tuft); Drop(petal); Drop(quad);
            tuft = petal = quad = null; builtFor = null; groundProps = null; TuftCount = 0;
        }
        Material InstanceMaterial(string key)
        {
            var src = Resources.Load<Material>("Materials/" + key);
            if (!src) return null;
            var m = new Material(src) { name = key, enableInstancing = true, hideFlags = HideFlags.DontSave };
            owned.Add(m); return m;
        }
        static int Count(System.Random rnd, float mean)
        {
            mean = Mathf.Max(0, mean); int n = (int)mean;
            return n + (rnd.NextDouble() < mean - n ? 1 : 0);
        }

        public void Build()
        {
            Clear();
            if (!terrain) terrain = GetComponent<IslandTerrain>();
            if (!walk) walk = GetComponent<IslandWalkMap>();
            if (!terrain || !terrain.Ground) return;
            builtFor = terrain.Ground;
            var grass = InstanceMaterial("Grass"); if (!grass) return;
            var lawnMat = InstanceMaterial("GrassLawn");
            // the whole field leans with the same gusts (Shaders/LingmuGrass.shader _Gust / _GustSheen)
            grass.SetFloat("_Gust", .06f); grass.SetFloat("_GustSheen", .16f);
            grass.SetFloat("_TipMix", .22f);   // 建议
            if (lawnMat) lawnMat.SetFloat("_TipMix", .07f);   // 建议: GPT review "yellow-green ticks"
            // 12-07 建议 (GPT review "lawn noise competes with pets and flowers"): far blades melt into the ground, a softer sheen
            if (lawnMat) { lawnMat.SetVector("_DistCalm", new Vector4(3, 13, .65f, 0)); lawnMat.SetFloat("_GustSheen", .14f); }
            // 12-07 (GPT + Antigravity review: "yellow stitches over mottled green compete with flowers and creatures"): the
            // open lawn's thin blades take a third of the ground colour, so their value range sits close to the turf; the
            // tufts along banks and paths keep their bright tips. 建议
            if (lawnMat) lawnMat.SetFloat("_GroundMix", .35f);
            // 12-08 (QJ, GPT round 5 #2: "lemon blade strokes stay distinct all the way back to the pets"): the expedition camera
            // stands farther off, so its open lawn melts into the turf sooner and more fully; the clumps by resources keep their tips 建议
            if (lawnMat && quietOpenTurf) { lawnMat.SetVector("_DistCalm", new Vector4(2.5f, 10, .82f, 0)); lawnMat.SetFloat("_GroundMix", .45f); }
            // Water-edge reeds stay muted olive-sage with wet root shade and never mix bright pond-sand ground colour
            // 12-07: the pond beds have their own painted sheet (Materials/Reed: reeds, cattails, iris, rush); the tinted grass
            // sheet is only the fallback
            var reedMat = InstanceMaterial("Reed");
            if (!reedMat && (reedMat = InstanceMaterial("Grass")))
            {
                reedMat.name = "Reed";
                // 12-06 建议 (GPT review "dark conical reeds"): a lighter sage, less root shade, so the beds read as soft
                // clumps rather than little dark pines
                reedMat.SetColor("_Color", new Color(0.63f, 0.75f, 0.49f));
                reedMat.SetFloat("_RootShade", 0.48f);
                reedMat.SetFloat("_Vary", 0.52f);
            }
            if (reedMat)
            {
                reedMat.SetFloat("_SideShade", 0.48f);
                reedMat.SetFloat("_Gust", 0.08f);
                reedMat.SetFloat("_GustSheen", 0.06f);
            }
            var flowers = new List<Material>();
            foreach (var key in new[] { "FlowerDaisy", "FlowerYellow", "FlowerBlue", "FlowerPink" })
            { var m = InstanceMaterial(key); if (m) { m.SetFloat("_Gust", .035f); flowers.Add(m); } }
            bool mapped = walk && walk.Cols == terrain.Cols && walk.Rows == terrain.Rows;
            if (mapped) terrain.ConformToWalk(walk);
            tuft = Cards(false); petal = Cards(true); quad = Quad();
            var tr = terrain.transform; var world = tr.localToWorldMatrix;
            float sx = tr.lossyScale.x * terrain.Cols, sz = tr.lossyScale.z * terrain.Rows;
            groundProps = new MaterialPropertyBlock();
            groundProps.SetTexture("_GroundMap", builtFor);
            groundProps.SetVector("_GroundST", new Vector4(1 / sx, 1 / sz, -tr.position.x / sx, 1 - tr.position.z / sz));
            groundProps.SetFloat("_GroundMix", .56f);   // 建议 (was .68): the blades keep more of their own painted green
            // 12-12 (QR, review round 9): Only grass and lawn draws use this block. IslandTerrain also gives each Top its own material clone.
            float contrast = Mathf.Clamp01(tickContrast);
            groundProps.SetFloat("_TickContrast", contrast);
            // 12-12 (QS, review round 10): Keep the neutral tip lift local to expedition grass, including its lawn cards. 建议
            var beds = terrain.shape?.edgePlants;
            if (beds != null) groundProps.SetFloat("_TipLift", .065f);
            var lily = beds != null ? Resources.Load<Material>("Materials/LilyPad") : null;
            var top = tr.Find("Top")?.GetComponent<MeshRenderer>()?.sharedMaterial;
            if (top && top.HasProperty("_TickContrast")) top.SetFloat("_TickContrast", contrast);
            var meadow = terrain.Meadow;
            bool zones = terrain.UsesGroundZones;
            var rnd = new System.Random(seed ^ 0x4825);
            float R() => (float)rnd.NextDouble();
            // Filter at emission, after the original candidate has consumed its random values. Every
            // accepted matrix belongs to the original same-seed population of the same mesh.
            float KeepRoll(float x, float y) => IslandTerrain.Hash(Mathf.FloorToInt(x * 64), Mathf.FloorToInt(y * 64), seed);
            bool Free(float x, float y) => x >= 0 && y >= 0 && x < terrain.Cols && y < terrain.Rows &&
                (!mapped || walk.IsFree((int)x, (int)y));
            bool Blocked(int x, int y) => mapped && x >= 0 && y >= 0 && x < terrain.Cols && y < terrain.Rows &&
                walk.IsLand(x, y) && !walk.IsFree(x, y);
            // 12-07 night (GPT round 4 #2: "the pale wild partner nearly disappears into grass flecks ... gather the fine grass
            // into patches around the fixed resource nodes, leaving the open turf quiet"): with quietOpenTurf the lawn cards
            // keep their full count within two tiles of a tree, rock or bush and thin to about half in the open 建议
            float OpenTurf(int x, int y, float patch)
            {
                if (!quietOpenTurf) return 1;
                for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++)
                    if (dx * dx + dy * dy <= 5 && Blocked(x + dx, y + dy)) return 1;
                return .38f + .3f * patch;
            }

            for (int cy = 0; cy < terrain.Rows; cy += Chunk) for (int cx = 0; cx < terrain.Cols; cx += Chunk)
            {
                var leaves = new List<Matrix4x4>();
                var reeds = new List<Matrix4x4>();
                var lawn = new List<Matrix4x4>();
                var heads = new List<Matrix4x4>[flowers.Count];
                for (int i = 0; i < heads.Length; ++i) heads[i] = new List<Matrix4x4>();
                int xmax = Mathf.Min(cx + Chunk, terrain.Cols), ymax = Mathf.Min(cy + Chunk, terrain.Rows);
                void AddBlade(List<Matrix4x4> target, float x, float y, float h, float w, float yaw, float lean)
                {
                    if (zones && target == reeds && terrain.PlantCoverAt(x, y) < .60f) return;
                    var p = new Vector3(x, terrain.SurfaceHeightAt(x, y) - .007f, -y);
                    target.Add(world * Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(lean, 0, 0), new Vector3(w, h, w)));
                }
                void Leaf(float x, float y, float h, float w, float yaw, float lean)
                {
                    if (!zones) { AddBlade(leaves, x, y, h, w, yaw, lean); return; }
                    float growth = terrain.LongGrassAt(x, y), cover = terrain.PlantCoverAt(x, y);
                    if (cover < .14f || KeepRoll(x, y) > cover * Mathf.Lerp(.10f, 1f, growth)) return;
                    float flow = Mathf.PerlinNoise(x * .29f + (seed & 63), y * .29f + 7) * 245f;
                    flow = terrain.GrassHeadingAt(x, y, flow);
                    float size = Mathf.Lerp(.40f, 1.18f, growth);
                    AddBlade(leaves, x, y, h * size, w * Mathf.Lerp(.53f, 1.08f, growth),
                        Mathf.LerpAngle(flow, yaw, .24f), lean * Mathf.Lerp(.55f, 1.18f, growth));
                }
                void Colony(float x, float y, int count, float spread)
                {
                    if (heads.Length == 0 || !Free(x, y) || terrain.GrassAt(x, y) < .44f) return;
                    int accent = heads.Length <= 2 ? heads.Length - 1 : 2 + rnd.Next(heads.Length - 2);
                    float size = .102f + .042f * R(), turn = R() * 6.283f;
                    bool bloom = !zones || (terrain.LongGrassAt(x, y) > .43f && terrain.PlantCoverAt(x, y) > .82f);
                    // Daisy, buttercup, then a cool (occasionally pink) accent; satellites echo the dominant colour.
                    for (int j = 0; j < count; ++j)
                    {
                        float ang = turn + j * 2.40f + R() * .40f, rad = spread * Mathf.Sqrt(j / (float)count) * (.8f + R() * .3f);
                        float px = x + rad * Mathf.Cos(ang), py = y + rad * Mathf.Sin(ang);
                        if (!Free(px, py) || terrain.GrassAt(px, py) < .38f) continue;
                        int kind = j == 1 ? Mathf.Min(1, heads.Length - 1) : j == 2 ? accent : 0;
                        float s = size * (.76f + R() * .47f);
                        float stem = .095f + .073f * R() + (j == 0 ? .045f : 0);
                        var p = new Vector3(px, terrain.SurfaceHeightAt(px, py) + stem, -py);
                        var rot = Quaternion.Euler(0, R() * 360, 0) * Quaternion.Euler(53 + 24 * R(), 0, 0);
                        if (bloom && (!zones || (terrain.LongGrassAt(px, py) > .27f && terrain.PlantCoverAt(px, py) > .82f)))
                            heads[kind].Add(world * Matrix4x4.TRS(p, rot, Vector3.one * s));
                    }
                    Leaf(x, y, .16f + R() * .04f, .20f, R() * 360, 4);
                }

                for (int ty = cy; ty < ymax; ++ty) for (int tx = cx; tx < xmax; ++tx)
                {
                    if (!Free(tx + .5f, ty + .5f)) continue;
                    float patch = Mathf.PerlinNoise(tx * .20f + (seed & 63), ty * .20f + 7);
                    float tall = Mathf.InverseLerp(.59f, .79f, Mathf.PerlinNoise(tx * .125f + (seed & 31) + 11, ty * .125f + 5));
                    if (lawnMat)
                    {
                        // even cover, a little thinner and shorter on worn ground; taller sweeps where the "tall" noise is high
                        int n = Count(rnd, lawnPerTile * (.72f + .4f * patch) * OpenTurf(tx, ty, patch));
                        for (int j = 0; j < n; ++j)
                        {
                            float x = tx + R(), y = ty + R(), g = terrain.GrassAt(x, y);
                            if (g < .16f || R() > g * 1.25f || !Free(x, y)) continue;
                            // mixed heights and widths, so neighbouring cards never line up into flat-topped blocks
                            float r = R(), width = .7f + .5f * R();
                            float h = (.09f + .14f * r * r + .09f * tall) * Mathf.Lerp(.65f, 1f, Mathf.InverseLerp(.16f, .6f, g));   // 建议
                            if (zones)
                            {
                                float growth = terrain.LongGrassAt(x, y), cover = terrain.PlantCoverAt(x, y);
                                if (cover < .13f || KeepRoll(x, y) > cover * Mathf.Lerp(.65f, 1f, growth)) continue;
                                h *= Mathf.Lerp(.50f, 1.07f, growth);
                            }
                            // the card is twice as tall and half under the ground (LawnBury): the strip's solid lower half never
                            // shows, only the blades of its upper half stand out of the ground
                            var p = new Vector3(x, terrain.SurfaceHeightAt(x, y) - h * LawnBury / (1 - LawnBury), -y);
                            float full = h / (1 - LawnBury);
                            lawn.Add(world * Matrix4x4.TRS(p, Quaternion.identity, new Vector3(h * width / (1 - LawnBury), full, 1)));
                        }
                    }
                    int count = Count(rnd, TuftShare * tuftsPerTile * (.2f + 1.9f * patch * patch + .53f * tall) / 3.4f);
                    for (int j = 0; j < count; ++j)
                    {
                        float x = tx + R(), y = ty + R(), g = terrain.GrassAt(x, y);
                        if (g < .13f || R() > g) continue;
                        float r = R(); float h = .26f + r * r * .27f + .22f * tall;   // 建议 (about 1.3x the old clumps)
                        int blades = 4 + rnd.Next(3); float phase = R() * 6.283f;
                        for (int k = 0; k < blades; ++k)
                        {
                            float a = phase + 2.4f * k + .45f * R(), rad = k == 0 ? 0 : .075f + .15f * R();
                            float px = x + rad * Mathf.Cos(a), py = y + rad * Mathf.Sin(a);
                            if (!Free(px, py) || terrain.GrassAt(px, py) < .25f) continue;
                            float hh = h * (k == 0 ? 1.08f : .50f + R() * .37f);
                            Leaf(px, py, hh, hh * (1.03f + R() * .40f), 90 + a * Mathf.Rad2Deg, k == 0 ? 3 : 6 + R() * 12);
                        }
                    }

                    // Search the free side of the verge / neighbouring occupied cell, not the prop's centre.
                    bool west = Blocked(tx - 1, ty), east = Blocked(tx + 1, ty), north = Blocked(tx, ty - 1), south = Blocked(tx, ty + 1);
                    float bx = tx + .5f, by = ty + .5f, best = 0;
                    for (int j = 0; j < 6; ++j)
                    {
                        float u = R(), v = R(), x = tx + u, y = ty + v;
                        if (terrain.GrassAt(x, y) < .46f) continue;
                        float edge = Mathf.Max(west ? 1 - u : 0, east ? u : 0);
                        edge = Mathf.Max(edge, Mathf.Max(north ? 1 - v : 0, south ? v : 0));
                        float score = Mathf.Max(terrain.VergeAt(x, y), Mathf.InverseLerp(.53f, .96f, edge));
                        if (score > best) { best = score; bx = x; by = y; }
                    }
                    if (best > .25f)
                    {
                        int n = 2 + rnd.Next(3);
                        for (int j = 0; j < n; ++j)
                        {
                            float x = bx + (R() - .5f) * .36f, y = by + (R() - .5f) * .36f;
                            if (Free(x, y) && terrain.GrassAt(x, y) > .25f)
                                Leaf(x, y, .19f + .18f * R(), .18f + .14f * R(), R() * 360, 8 + R() * 12);
                        }
                        if (R() < .5f * best) Colony(bx, by, 3 + rnd.Next(3), .26f);
                    }

                    float flowerRate = flowersPerTile * (.62f + patch);
                    if (meadow is Vector2 m)
                    {
                        float dx = (tx - m.x) / 4.2f, dy = (ty - m.y) / 3;
                        flowerRate += meadowFlowers * Mathf.Max(0, 1 - dx * dx - dy * dy);
                    }
                    int colonies = Count(rnd, flowerRate / 3.6f);
                    for (int j = 0; j < colonies; ++j) Colony(tx + R(), ty + R(), 3 + rnd.Next(4), .20f + .18f * R());
                    float shore = terrain.WaterDepthAt(tx + .5f, ty + .5f);
                    if (shore > .005f && shore < .49f)
                        for (int j = 0; j < 5; ++j)
                        {
                            float x = tx + R(), y = ty + R(), d = terrain.WaterDepthAt(x, y);
                            if (!(d > .055f && d < .35f)) continue;
                            float h = .40f + .26f * R(), w = .16f + .09f * R(), yaw = 360 * R(), lean = R() * 9;
                            // 12-06 (GPT review "the pond looks fenced in"): reeds grow in a few beds with open bank between
                            // them (the same random draws as before, so nothing else on the island moves)
                            float bed = Mathf.PerlinNoise(x * .62f + 13.7f, y * .62f + 5.3f);
                            // 12-07 建议: wider cards for the square reed pictures (cattails and iris read as plants, not slivers)
                            if (bed > .46f) AddBlade(reeds, x, y, h * (.85f + .5f * (bed - .46f)), w * 1.8f, yaw, lean);
                        }
                }

                // 12-12 (QS, review round 10): Nest two different heights in each wash, using the existing tuft mesh and chunk. Keep the seeded scatter intact. 建议
                List<Matrix4x4> pads = null;
                if (beds != null) foreach (var (at, floating) in beds)
                {
                    if (at.x < cx || at.x >= xmax || at.y < cy || at.y >= ymax) continue;
                    float turn = KeepRoll(at.x, at.y) * 360;
                    var off = new Vector2(Mathf.Cos(turn * Mathf.Deg2Rad), Mathf.Sin(turn * Mathf.Deg2Rad));
                    for (int j = 0; j < 2; j++)
                    {
                        // 12-12 (QS, review round 10): Separate the two broad floating leaves a little more than the grass roots. 建议
                        float offset = floating ? (j == 0 ? -.17f : .21f) : (j == 0 ? -.09f : .16f);
                        var p = at + off * offset;
                        if (floating)
                        {
                            // 12-12 (QS, review round 10): Stay above the small swell and avoid coplanar overlap with each other and the existing pads. 建议
                            if (!lily || terrain.SurfaceHeightAt(p.x, p.y) >= IslandTerrain.PondY) continue;
                            pads ??= new List<Matrix4x4>();
                            pads.Add(world * Matrix4x4.TRS(new Vector3(p.x, IslandTerrain.PondY + .010f + j * .003f, -p.y),
                                Quaternion.Euler(90, turn + j * 137, 0), Vector3.one * (j == 0 ? .51f : .32f)));
                            continue;
                        }
                        // 12-12 (QS, review round 10): Keep low, broad fans readable after the shader's subpixel fade, clear of water and worn soil. 建议
                        if (!Free(p.x, p.y) || terrain.PlantCoverAt(p.x, p.y) < .75f || terrain.WaterDepthAt(p.x, p.y) > .19f) continue;
                        float size = .88f + .24f * KeepRoll(p.x, p.y);
                        AddBlade(leaves, p.x, p.y, (j == 0 ? .38f : .24f) * size, (j == 0 ? .62f : .46f) * size,
                            turn + j * 97, j == 0 ? 4 : 11);
                    }
                }
                var bounds = new Bounds(world.MultiplyPoint3x4(new Vector3(cx, 0, -cy)), Vector3.zero);
                foreach (float x in new[] { cx - 1f, xmax + 1f }) foreach (float z in new[] { -cy + 1f, -ymax - 1f })
                { bounds.Encapsulate(world.MultiplyPoint3x4(new Vector3(x, -1, z))); bounds.Encapsulate(world.MultiplyPoint3x4(new Vector3(x, 1.5f, z))); }
                void Pack(List<Matrix4x4> list, Mesh mesh, Material mat, bool lawn)
                {
                    for (int i = 0; i < list.Count; i += Batch)
                    {
                        var arr = new Matrix4x4[Mathf.Min(Batch, list.Count - i)]; list.CopyTo(i, arr, 0, arr.Length);
                        draws.Add(new Draw { matrices = arr, mesh = mesh, mat = mat, bounds = bounds, lawn = lawn });
                    }
                }
                TuftCount += leaves.Count + reeds.Count + lawn.Count;
                Pack(leaves, tuft, grass, true);
                // 12-12 (QS, review round 10): Reuse the two-sided flower card without the grounded grass property block.
                if (pads != null) Pack(pads, petal, lily, false);
                if (reedMat && reeds.Count > 0) Pack(reeds, tuft, reedMat, false);
                if (lawnMat) Pack(lawn, quad, lawnMat, true);
                for (int j = 0; j < heads.Length; ++j) Pack(heads[j], petal, flowers[j], false);
            }
        }

        void Update()
        {
            if (!terrain || !terrain.Ground) return;
            if (builtFor != terrain.Ground) Build();
            if (!SystemInfo.supportsInstancing) return;
            foreach (var d in draws)
            {
                var rp = new RenderParams(d.mat) { worldBounds = d.bounds, receiveShadows = true,
                    shadowCastingMode = ShadowCastingMode.Off, matProps = d.lawn ? groundProps : null, layer = gameObject.layer };
                Graphics.RenderMeshInstanced(rp, d.mesh, 0, d.matrices);
            }
        }

        // one upright card, root at the bottom edge; the shader turns it to face the camera
        static Mesh Quad()
        {
            var m = new Mesh { name = "lawn card", hideFlags = HideFlags.DontSave };
            m.SetVertices(new List<Vector3> { new Vector3(-.5f, 0, 0), new Vector3(.5f, 0, 0), new Vector3(-.5f, 1, 0), new Vector3(.5f, 1, 0) });
            m.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) });
            m.SetTriangles(new[] { 0, 2, 1, 1, 2, 3 }, 0); m.RecalculateNormals(); m.bounds = new Bounds(new Vector3(0, .5f, 0), new Vector3(1.5f, 1.2f, 1.5f));
            return m;
        }

        static Mesh Cards(bool flower)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            int cards = flower ? 1 : 3, rows = flower ? 2 : 3;
            for (int k = 0; k < cards; ++k)
            {
                var right = Quaternion.Euler(0, 60 * k, 0) * Vector3.right;
                var bend = Vector3.Cross(right, Vector3.up) * (.065f + .024f * k);
                int b = v.Count;
                for (int j = 0; j < rows; ++j)
                {
                    float t = j / (rows - 1f);
                    var p = flower ? Vector3.up * (t - .5f) : Vector3.up * (t * (1 - .06f * k)) + bend * (t * t);
                    var d = right * (flower ? .5f : .50f - t * .056f);
                    v.Add(p - d); v.Add(p + d); uv.Add(new Vector2(0, t)); uv.Add(new Vector2(1, t));
                    if (j == 0) continue;
                    int a = b + 2 * (j - 1); tri.AddRange(new[] { a, a + 3, a + 1, a, a + 2, a + 3 });
                }
            }
            var m = new Mesh { name = flower ? "flower" : "grass tuft", hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }
    }
}
