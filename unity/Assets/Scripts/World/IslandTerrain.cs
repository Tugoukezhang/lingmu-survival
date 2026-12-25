using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    // Coordinates in this file are metres: x east, y south. World z = -y.
    public class IslandShape
    {
        public int cols, rows, seed;
        public System.Func<int, int, bool> land, water;
        public List<(Vector2 a, Vector2 b, float bend, float w)> curves =
            new List<(Vector2, Vector2, float, float)>();
        public RectInt? field;
        public Vector2? meadow;
        public Vector2? dock;
        // 12-12 (QS, review round 10): Only the expedition supplies these visual anchors, in terrain metres.
        internal List<(Vector2 at, bool floating)> edgePlants;
        internal HomeIslandLayout home;
        // Geometry reservations, not navigation obstacles.
        public List<RectInt> levelGround = new List<RectInt>();

        public static Vector2 HomeChestCentre(HomeIslandLayout layout) =>
            new Vector2(layout.Storage.x + .68f, layout.Storage.y - .35f);

        internal static Vector2 HomeWoodpileCentre(HomeIslandLayout layout) =>
            new Vector2(layout.Campfire.x - .26f, layout.Campfire.y + .24f);

        public static Vector2 HomeBowlCentre(HomeIslandLayout layout)
        {
            var lot = layout.ExpandRect;
            return new Vector2(lot.x + lot.w * .5f + .62f, lot.y + lot.h + .33f);
        }

        public static IslandShape Home(HomeIslandLayout L)
        {
            var f = L.FarmRect;
            var c = L.CottageRect;
            var e = L.ExpandRect;
            var s = new IslandShape
            {
                cols = HomeIslandLayout.Cols, rows = HomeIslandLayout.Rows, seed = L.Seed, home = L,
                land = (x, y) => L.IsLand(x, y), field = new RectInt(f.x, f.y, f.w, f.h),
                meadow = new Vector2(L.Meadow.x, L.Meadow.y),
                dock = new Vector2(L.DockTile.x + .5f, L.DockTile.y + .5f)
            };
            s.levelGround.Add(new RectInt(c.x, c.y, c.w, c.h));
            s.levelGround.Add(new RectInt(e.x, e.y, e.w, e.h));
            void Reserve(int x, int y) => s.levelGround.Add(new RectInt(x, y, 1, 1));
            Reserve(L.Tent.x, L.Tent.y); Reserve(L.Storage.x, L.Storage.y);
            Reserve(L.Campfire.x, L.Campfire.y); Reserve(L.ShipBox.x, L.ShipBox.y);
            Reserve(L.SeedStand.x, L.SeedStand.y); Reserve(L.DockTile.x, L.DockTile.y);
            foreach (var t in L.Trees) Reserve(t.x, t.y);
            foreach (var r in L.Rocks) Reserve(r.x, r.y);

            var sp = new Vector2(L.Spawn.x + .5f, L.Spawn.y + .5f);
            s.curves.Add((sp + new Vector2(-1.4f, -.9f), sp + new Vector2(1.4f, -.9f), 0, -1.6f));
            s.curves.Add((sp, new Vector2(L.DockTile.x + .5f, L.DockTile.y + 1.3f), .06f, .8f));
            s.curves.Add((sp, new Vector2(L.BridgeTile.x, L.BridgeTile.y + .5f), -.07f, .8f));
            s.curves.Add((sp + new Vector2(-.6f, -1.4f), new Vector2(c.x + c.w / 2f, c.y + c.h + .7f), .12f, .8f));
            s.curves.Add((sp + new Vector2(.8f, 0), new Vector2(f.x - .2f, f.y + 1.5f), -.12f, .7f));
            return s;
        }

        internal static Vector2 OnCurve(Vector2 a, Vector2 b, float bend, float t)
        {
            var d = b - a;
            return a + d * t + new Vector2(-d.y, d.x) * (2 * bend * t * (1 - t));
        }

        public List<(Vector2 a, Vector2 b, float w)> PathSegments()
        {
            var result = new List<(Vector2, Vector2, float)>();
            foreach (var (a, b, bend, w) in curves)
            {
                int n = w < 0 ? 1 : 14;
                var prev = a;
                for (int i = 1; i <= n; ++i)
                {
                    var p = OnCurve(a, b, w < 0 ? 0 : bend, i / (float)n);
                    result.Add((prev, p, Mathf.Abs(w))); prev = p;
                }
            }
            return result;
        }

        // 12-12 (QS, review round 10): Reuse the curve segments across all expedition planting candidates.
        public float PathClearance(Vector2 p) => PathClearance(p, PathSegments());
        internal static float PathClearance(Vector2 p, List<(Vector2 a, Vector2 b, float w)> segments)
        {
            float best = float.MaxValue;
            foreach (var (a, b, w) in segments)
            {
                var d = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(1e-7f, d.sqrMagnitude));
                best = Mathf.Min(best, (p - a - t * d).magnitude - w * .5f);
            }
            return best;
        }
    }

    [ExecuteAlways]
    public class IslandTerrain : MonoBehaviour
    {
        public int seed = HomeIslandLayout.DefaultSeed;
        [System.NonSerialized] public IslandShape shape;
        public string preset = "home";
        IslandShape S;
        // 12-13 (QX-G, ground/stone): Let the editor fixture rebuild the old surfaces from the same seed. No player switch.
        internal static bool ReferencePaint { get;
#if UNITY_EDITOR
            set;
#endif
        }

        // 12-05 P13: phones paint the runtime ground maps at half density (2 maps on HomeIsland: ~17.7 -> ~4.4 MiB).
#if UNITY_ANDROID || UNITY_IOS
        const int PixPerTile = 16;
#else
        const int PixPerTile = 32;
#endif
        const int MaskPerTile = 8, Sub = 4;
        const float Step = 1f / Sub, Tau = 2 * Mathf.PI;
        float[] mask, depths, heights;
        int mw, mh, dw, dh, nx, ny, gw, gh;
        byte[] grassMap, vergeMap, wearMap, growthMap;
        bool[] pathFlat;
        float ox, oy;

        Texture2D ground, splatMap;
        // 12-05 P14: what the ground is made of, one cell per KindStep x KindStep paint pixels (the splat map itself is
        // GPU-only): footsteps ask for it. ~100 KB on PC, a quarter on phones.
        const int KindStep = 4;
        const byte KindOff = 0, KindGrass = 1, KindDirt = 2, KindStone = 3;
        byte[] kinds; int kw, kh;
        Mesh top, cliff, bank, water, campDetails, fringe;
        readonly List<List<TurfRim.Edge>> rims = new();   // the outlines, noted while the cliff is built
        Texture2D campPalette;
        Material campMat;
        Material topMat, cliffMat, waterMat;
        // 12-13 (QX-G, ground/stone): The small buried endstone and its attached contact mark belong to the terrain, never the harvest list.
        GameObject sillRock, camp;
        bool analyticCourse;

        public int Cols => S?.cols ?? 0;
        public int Rows => S?.rows ?? 0;
        public Vector2? Meadow => S?.meadow;
        public Texture2D Ground => ground;
        // 12-12 (QT, precision round): Use the actual generated curves and field reservations for verge placement, including baked scenes.
        internal IslandShape Layout => S;
        /// <summary>"grass", "dirt" (paths, the field, sand), "stone" (the town plaza), or null off the painted ground
        /// (piers, bridges), for footsteps.</summary>
        public string GroundAt(Vector3 world)
        {
            if (kinds == null) return null;
            var l = transform.InverseTransformPoint(world);
            int i = Mathf.FloorToInt(l.x * PixPerTile) / KindStep, j = Mathf.FloorToInt(gh + l.z * PixPerTile) / KindStep;
            if (i < 0 || j < 0 || i >= kw || j >= kh) return null;
            return kinds[j * kw + i] switch { KindGrass => "grass", KindDirt => "dirt", KindStone => "stone", _ => null };
        }
        internal bool UsesGroundZones => wearMap != null;

        static Color Ink(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
        static float Fade(float a, float b, float x)
        {
            float t = Mathf.InverseLerp(a, b, x);
            return t * t * (3 - 2 * t);
        }
        internal static float Hash(int x, int y, int salt)
        {
            unchecked
            {
                uint h = (uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u ^ (uint)salt * 0xcb1ab31fu;
                h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu;
                return ((h ^ (h >> 16)) & 0xffffffu) / 16777216f;
            }
        }
        static void Drop(Object o)
        {
            if (!o) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        void OnEnable() => Build();
        void OnDisable() => Release();

        void Release()
        {
            // 12-13 (QX-G, ground/stone): Disable the whole assembly before deferred destruction on a same-frame rebuild.
            if (sillRock) { sillRock.SetActive(false); Drop(sillRock); sillRock = null; }
            if (camp) { camp.SetActive(false); Drop(camp); camp = null; }
            Drop(ground); Drop(splatMap);
            Drop(top); Drop(cliff); Drop(bank); Drop(water); Drop(fringe); Drop(topMat); Drop(cliffMat); Drop(waterMat);
            Drop(campDetails); Drop(campPalette); Drop(campMat);
            campDetails = null; campPalette = null; campMat = null;
            Drop(stoneMesh); Drop(stoneMat); stoneMesh = null; stoneMat = null;
            ground = splatMap = null; top = cliff = bank = water = fringe = null;
            topMat = cliffMat = waterMat = null;
            grassMap = vergeMap = wearMap = growthMap = null; depths = mask = heights = null; pathFlat = null;
            pathGeometry.Clear();
        }

        public void Build()
        {
            Release();
            S = shape ?? (preset == "town" ? Lingmu.Game.TownArea.Shape() : IslandShape.Home(HomeIslandLayout.Generate(seed)));
            // ExpeditionArea has assigned Island before activating this terrain, even on a return visit.
            var expedition = S.water == null ? null : FindAnyObjectByType<Lingmu.Game.ExpeditionArea>()?.Island;
            if (expedition != null && (expedition.seed != S.seed || expedition.cols != S.cols || expedition.rows != S.rows)) expedition = null;
            if (expedition != null) S.dock = new Vector2(expedition.airship.tx + .5f, expedition.airship.ty + .5f);
            ox = (S.seed & 1023) * .337f; oy = ((S.seed >> 5) & 1023) * .231f;
            BuildMask();
            cliff = CliffMesh(); // The small bite in the dock's outer turf lip must also reach the ground alpha.
            BuildDepths();
            // 12-13 (QX-G, ground/stone): Retain the painted joints if the relief swatch is missing on import.
            var relief = ReferencePaint ? null : Resources.Load<Texture2D>("Textures/Ground/QxgRelief");
            analyticCourse = Flush && relief;
            ground = PaintGround(expedition);
            // 12-13 (QV, review round 11): Keep the visual lawn slope separate from the heights shared with the collider.
            top = TopMesh(BakeHeights(GetComponent<IslandWalkMap>()));

            Material Clone(string key)
            {
                var tpl = Resources.Load<Material>("Materials/" + key);
                var m = tpl ? new Material(tpl) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.name = key; m.hideFlags = HideFlags.DontSave; return m;
            }
            topMat = Clone("IslandTop");
            // 12-13 (QX-G, ground/stone): Plot copies inherit this tile. A missing tile leaves a neutral material, including on the arena. 建议
            if (relief && topMat.HasProperty("_ReliefMap"))
            {
                topMat.SetTexture("_ReliefMap", relief);
                topMat.SetVector("_SurfaceDetail", new Vector4(UsesGroundZones ? 1 : .48f, S.field.HasValue ? 1 : 0,
                    Flush ? S.cols * .5f : 0, Flush ? S.rows * .5f : 0));
            }
            if (!ReferencePaint && UsesGroundZones && topMat.HasProperty("_Orchard"))
            {
                var meadow = Resources.Load<Texture2D>("Textures/Ground/SunGrass");
                var trail = Resources.Load<Texture2D>("Textures/Ground/OrchardTrail");
                if (meadow && trail)
                {
                    topMat.SetTexture("_MeadowMap", meadow);
                    topMat.SetTexture("_PathMap", trail);
                    var scale = topMat.GetVector("_TileScales");
                    scale.y = 1f / 7.85f; scale.z = 1f / 3.75f;
                    topMat.SetVector("_TileScales", scale);
                    topMat.SetFloat("_Orchard", 1);
                }
            }
            if (topMat.HasProperty("_GroundZones")) topMat.SetFloat("_GroundZones", UsesGroundZones ? 1 : 0);
            topMat.SetColor("_BaseColor", Color.white); topMat.SetTexture("_BaseMap", ground);
            if (splatMap && topMat.HasProperty("_SplatMap")) topMat.SetTexture("_SplatMap", splatMap);
            if (topMat.HasProperty("_Cutoff")) topMat.SetFloat("_Cutoff", .5f);
            // 12-13 (QW, owner feedback): Only FarmField's private mound copies use the raised-soil branch.
            if (topMat.HasProperty("_FieldFurrows")) topMat.SetFloat("_FieldFurrows", 0);
            if (S.field.HasValue && topMat.HasProperty("_TileScales"))
            {
                // 12-13 (QW, owner feedback): Keep the painted clods legible at the phone's grazing angle, in square world metres. 建议
                var soil = Resources.Load<Texture2D>("Textures/Ground/FarmSoil");
                if (soil) topMat.SetTexture("_SlotGMap", soil);
                var ts = topMat.GetVector("_TileScales"); ts.w = 1f / 1.35f; topMat.SetVector("_TileScales", ts);
                // 12-13 (QX-G, ground/stone): FarmSoil replaces the colour but not the old normal. Let the new matched crumb slopes carry the mound. 建议
                topMat.SetFloat("_SlotGBump", topMat.HasProperty("_SurfaceDetail") && topMat.GetVector("_SurfaceDetail").y > 0 ? .08f : .24f);
            }
            // 12-13 (QW, owner feedback): Seat the existing pebble painting on the real expedition bed, visible through the shallow strip. 建议
            if (expedition != null && topMat.HasProperty("_SandMap"))
            {
                var bed = Resources.Load<Texture2D>("Textures/Water/ShallowSand");
                if (bed)
                {
                    topMat.SetTexture("_SandMap", bed);
                    topMat.SetFloat("_SandTile", .56f);
                }
            }
            if (preset == "town" && topMat.HasProperty("_PlazaTex"))
            {
                var plazaTex = topMat.GetTexture("_PlazaTex");
                var plazaNrm = topMat.GetTexture("_PlazaNormal");
                if (plazaTex) topMat.SetTexture("_SlotGMap", plazaTex);
                if (plazaNrm) topMat.SetTexture("_SlotGNormal", plazaNrm);
                if (topMat.HasProperty("_TileScales"))
                {
                    var ts = topMat.GetVector("_TileScales"); ts.w = .5f; topMat.SetVector("_TileScales", ts);
                }
                if (topMat.HasProperty("_SlotGBump")) topMat.SetFloat("_SlotGBump", .85f);
            }
            topMat.SetOverrideTag("RenderType", "TransparentCutout"); topMat.renderQueue = 2450;
            cliffMat = Clone("IslandCliff");
            // 12-13 (QX-G, ground/stone): Keep the arena cloud rim quiet. Only island walls receive the extra bedding contrast. 建议
            if (!ReferencePaint && UsesGroundZones && cliffMat.HasProperty("_Bedding")) cliffMat.SetFloat("_Bedding", 1);
            if (cliffMat.HasProperty("_CoastalCooling"))
                cliffMat.SetFloat("_CoastalCooling", S.dock.HasValue ? (S.home != null ? 1f : .62f) : 0f);
            BuildStones();
            Show("Top", top, topMat); Show("Cliff", cliff, cliffMat);
            if (bank || transform.Find("Bank")) Show("Bank", bank, topMat);
            // 12-23 (owner: "贴图质量、精细度、场景"): painted turf hangs over the rolled rim, blades and flowers stand along it
            // and slabs of bedrock break the smooth wall
            fringe = ReferencePaint ? null : TurfRim.Build(rims, S.seed, UsesGroundZones);
            if (fringe) Show("Fringe", fringe, KitMesh.Cards).sharedMaterials = fringe.subMeshCount > 1 ? new[] { KitMesh.Cards, KitMesh.Solid } : new[] { KitMesh.Cards };
            if (S.home != null)
            {
                campDetails = HomeCampMesh(S.home);
                campMat = Clone("Toon");
                campMat.SetTexture("_BaseMap", campPalette);
                campMat.SetColor("_BaseColor", Color.white);
                campMat.SetShaderPassEnabled("SRPDefaultUnlit", false);
                Show("Camp details", campDetails, campMat);
                if (Application.isPlaying && !ReferencePaint)
                {
                    camp = new GameObject("Camp pieces") { hideFlags = HideFlags.DontSave }; camp.transform.SetParent(transform, false);
                    void Set(string piece, Vector2 p, float yaw, float size) => KitMesh.Place(piece, camp.transform, transform.TransformPoint(new Vector3(p.x, SurfaceHeightAt(p.x, p.y), -p.y)), yaw, size);
                    Set("bowl_0", IslandShape.HomeBowlCentre(S.home), 12, 1.22f); Set("woodpile_0", IslandShape.HomeWoodpileCentre(S.home), -16, .98f);
                }
                // 12-13 (QX-G, ground/stone): One low natural stone beds the cut sill beside the farm corner, clear of the route and existing log. No collider or interaction. 建议
                if (Application.isPlaying && !ReferencePaint)
                {
                    var f = S.home.FarmRect;
                    var end = new Vector3(f.x - .47f, -.045f, -f.y + .20f);
                    sillRock = StoneKit.Rock(transform, transform.TransformPoint(end), 6, .40f);
                    sillRock.hideFlags = HideFlags.DontSave;
                }
            }
            var wt = Resources.Load<Material>("Materials/Water");
            if (S.water != null && wt)
            {
                waterMat = new Material(wt) { name = "Water", hideFlags = HideFlags.DontSave };
                // 12-08 (QK, GPT round 6 #7: "tight parallel silver ripples run almost bank to bank: brushed metal against the matte
                // meadow"): the pond's ripples twice as long, a little weaker, and a softer sun glint 建议
                waterMat.SetFloat("_RippleScale", .16f); waterMat.SetFloat("_RippleStrength", .38f); waterMat.SetFloat("_Glint", 1.5f);
                water = WaterMesh(); Show("Water", water, waterMat);
            }
            else
            {
                var old = transform.Find("Water");
                if (old) { old.name = "retired water"; old.gameObject.SetActive(false); Drop(old.gameObject); }
            }
        }

        MeshRenderer Show(string label, Mesh mesh, Material mat)
        {
            var t = transform.Find(label);
            if (!t) { t = new GameObject(label).transform; t.SetParent(transform, false); }
            t.gameObject.hideFlags = HideFlags.DontSave | HideFlags.NotEditable;
            var mf = t.GetComponent<MeshFilter>(); if (!mf) mf = t.gameObject.AddComponent<MeshFilter>();
            var mr = t.GetComponent<MeshRenderer>(); if (!mr) mr = t.gameObject.AddComponent<MeshRenderer>();
            mf.sharedMesh = mesh; mr.sharedMaterial = mat;
            mr.shadowCastingMode = label == "Water" ? ShadowCastingMode.Off : ShadowCastingMode.On;
            mr.receiveShadows = true;
            if (label == "Top")
            {
                var mc = t.GetComponent<MeshCollider>(); if (!mc) mc = t.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
            }
            return mr;
        }

        static float Sample(float[] a, int w, int h, float x, float y)
        {
            x = Mathf.Clamp(x, 0, w - 1); y = Mathf.Clamp(y, 0, h - 1);
            int i = (int)x, j = (int)y, ii = Mathf.Min(i + 1, w - 1), jj = Mathf.Min(j + 1, h - 1);
            return Mathf.Lerp(Mathf.Lerp(a[j * w + i], a[j * w + ii], x - i),
                Mathf.Lerp(a[jj * w + i], a[jj * w + ii], x - i), y - j);
        }

        void BuildMask()
        {
            mw = S.cols * MaskPerTile; mh = S.rows * MaskPerTile;
            var hard = new byte[mw * mh];
            float radius = .74f * MaskPerTile;
            for (int y = 0; y < S.rows; ++y) for (int x = 0; x < S.cols; ++x)
            {
                if (!S.land(x, y)) continue;
                float cx = (x + .5f) * MaskPerTile, cy = (y + .5f) * MaskPerTile;
                for (int j = Mathf.Max(0, (int)(cy - radius - 1)); j <= Mathf.Min(mh - 1, (int)(cy + radius)); ++j)
                    for (int i = Mathf.Max(0, (int)(cx - radius - 1)); i <= Mathf.Min(mw - 1, (int)(cx + radius)); ++i)
                    {
                        float dx = i + .5f - cx, dy = j + .5f - cy;
                        if (dx * dx + dy * dy <= radius * radius) hard[j * mw + i] = 1;
                    }
            }
            mask = new float[hard.Length];
            for (int y = 0; y < mh; ++y) for (int x = 0; x < mw; ++x)
            {
                int v = 0;
                for (int j = -1; j <= 1; ++j) for (int i = -1; i <= 1; ++i)
                    v += hard[Mathf.Clamp(y + j, 0, mh - 1) * mw + Mathf.Clamp(x + i, 0, mw - 1)];
                mask[y * mw + x] = v / 9f;
            }
        }
        float MaskAt(float x, float y) =>
            x < 0 || y < 0 || x > S.cols || y > S.rows ? 0 : Sample(mask, mw, mh, x * MaskPerTile - .5f, y * MaskPerTile - .5f);

        // Cache the pond kernel once. Painting millions of texels must not call a layout delegate 16 times per texel.
        void BuildDepths()
        {
            waterDist = null;
            if (S.water == null) return;
            var wet = new bool[S.cols * S.rows];
            for (int y = 0; y < S.rows; ++y) for (int x = 0; x < S.cols; ++x) wet[y * S.cols + x] = S.water(x, y);
            BuildWaterDistance(wet);
            dw = S.cols * MaskPerTile + 1; dh = S.rows * MaskPerTile + 1;
            depths = new float[dw * dh];
            for (int j = 0; j < dh; ++j) for (int i = 0; i < dw; ++i)
            {
                float x = i / (float)MaskPerTile, y = j / (float)MaskPerTile;
                // 12-23 (Claude): the block of wet tiles showed through as a rounded rectangle, a swimming pool. Bays and noses of up to half a tile bend the shore.
                float wx = Mathf.PerlinNoise(x * .47f + 5.3f, y * .47f + 40.1f) - .5f, wy = Mathf.PerlinNoise(x * .47f + 71.9f, y * .47f + 12.7f) - .5f, wz = Mathf.PerlinNoise(x * 1.3f + 9.1f, y * 1.3f + 3.3f) - .5f;
                x += 1.25f * wx + .34f * wz; y += 1.25f * wy - .34f * wz;
                int ix = Mathf.FloorToInt(x - .5f), iy = Mathf.FloorToInt(y - .5f);
                float sum = 0, count = 0;
                for (int b = iy - 1; b <= iy + 2; ++b) for (int a = ix - 1; a <= ix + 2; ++a)
                {
                    float dx = x - a - .5f, dy = y - b - .5f;
                    float k = Mathf.Max(0, 1.6f - Mathf.Sqrt(dx * dx + dy * dy));
                    count += k;
                    if (a >= 0 && b >= 0 && a < S.cols && b < S.rows && wet[b * S.cols + a]) sum += k;
                }
                depths[j * dw + i] = sum / Mathf.Max(count, .001f);
            }
        }
        // 12-05 P14: metres from each tile's centre to the nearest pond tile's centre (two-pass chamfer), for the water layer
        float[] waterDist;
        void BuildWaterDistance(bool[] wet)
        {
            int w = S.cols, h = S.rows; waterDist = new float[w * h];
            const float Far = 1e4f, D = 1.41421f;
            for (int i = 0; i < waterDist.Length; ++i) waterDist[i] = wet[i] ? 0 : Far;
            float At(int x, int y) => x < 0 || y < 0 || x >= w || y >= h ? Far : waterDist[y * w + x];
            for (int y = 0; y < h; ++y) for (int x = 0; x < w; ++x)
                waterDist[y * w + x] = Mathf.Min(waterDist[y * w + x], At(x - 1, y) + 1, At(x, y - 1) + 1, At(x - 1, y - 1) + D, At(x + 1, y - 1) + D);
            for (int y = h - 1; y >= 0; --y) for (int x = w - 1; x >= 0; --x)
                waterDist[y * w + x] = Mathf.Min(waterDist[y * w + x], At(x + 1, y) + 1, At(x, y + 1) + 1, At(x + 1, y + 1) + D, At(x - 1, y + 1) + D);
        }
        /// <summary>Metres to the nearest pond (from tile centres; float.MaxValue on an island without one).</summary>
        public float WaterDistance(Vector3 world)
        {
            if (waterDist == null) return float.MaxValue;
            var l = transform.InverseTransformPoint(world);
            int x = Mathf.Clamp(Mathf.FloorToInt(l.x), 0, S.cols - 1), y = Mathf.Clamp(Mathf.FloorToInt(-l.z), 0, S.rows - 1);
            float d = waterDist[y * S.cols + x];
            return d >= 1e4f ? float.MaxValue : d * HomeIslandLayout.TileSize;
        }
        // 12-06 (质感大修 2, owner: "水……现在的感觉就是一滩"): the pond was a flat blue sheet lying level with the turf. Now
        // it sits in a hollow: the ground slopes down a sandy bank and the water surface, 10 cm below the turf, meets that
        // bank along a real shoreline (at a depth value of about .28), so the shallows show the bed and the rim casts a
        // lip. Lily pads float on PondY.
        public const float PondY = -.10f;
        static float PondBank(float wd) => .17f * Fade(.08f, .44f, wd) + .25f * Fade(.38f, 1, wd);   // 建议
        public float WaterDepthAt(float tx, float ty) => depths == null ? 0 : Sample(depths, dw, dh, tx * MaskPerTile, ty * MaskPerTile);

        // 12-12 (QS, review round 10): Depth is a smoothed weight. Probe 30 cm towards deeper water and soften the crossing of the actual pond plane. 建议
        float DampBank(float x, float y, float wd)
        {
            if (PondBank(wd) >= -PondY) return 1;
            var toward = new Vector2(WaterDepthAt(x + Step, y) - WaterDepthAt(x - Step, y),
                WaterDepthAt(x, y + Step) - WaterDepthAt(x, y - Step)).normalized * .30f;
            return Fade(-.032f, .032f, PondBank(WaterDepthAt(x + toward.x, y + toward.y)) + PondY);
        }

        struct Segment
        {
            public Vector2 a, d; public float invLen2, half, visibleHalf;
            public Vector2 TowardsAxis(Vector2 p) => a + d * Mathf.Clamp01(Vector2.Dot(p - a, d) * invLen2) - p;
            public float Distance(Vector2 p)
            {
                var v = p - a;
                return (v - d * Mathf.Clamp01(Vector2.Dot(v, d) * invLen2)).magnitude - half;
            }
        }
        readonly List<Segment> pathGeometry = new List<Segment>();

        // 12-23 (Claude): how much of the painted track shows at a point (0 lawn .. 1 dirt): the same uneven line as PaintGround draws, for the grass
        // that leans over it (PathTrim).
        internal float TrackAt(float x, float y)
        {
            var p = new Vector2(x, y); float d = 99, visible = 99;
            foreach (var seg in pathGeometry) { float edge = seg.Distance(p); d = Mathf.Min(d, edge); visible = Mathf.Min(visible, edge + seg.half - seg.visibleHalf); }
            if (Mathf.Min(d, visible) > .6f) return 0;
            float mid = Mathf.PerlinNoise(ox + 17 + .49f * x, oy + .37f * y), stroke = Mathf.PerlinNoise(x * 1.65f + .42f * y + ox, y * .91f + 37), fine = Mathf.PerlinNoise(31 + x * 5.1f, 17 + y * 4.5f), crumb = Mathf.PerlinNoise(x * 9.3f + 5, y * 9.1f + 11);
            d += (stroke - .5f) * .16f + (fine - .5f) * .07f + (crumb - .5f) * .06f;
            visible += (mid - .5f) * .22f + (stroke - .5f) * .30f + (fine - .5f) * .10f + (crumb - .5f) * .12f;
            float inside = 1 - Fade(-.16f, .20f, visible);
            return S.home != null || preset == "town" ? Mathf.Max(inside, .79f * (1 - Fade(0, .28f, d + (fine - .5f) * .06f))) : inside;
        }

        public Vector3 DirectionToNearestPath(Vector3 worldPosition)
        {
            var local = transform.InverseTransformPoint(worldPosition);
            var p = new Vector2(local.x, -local.z);
            float best = float.MaxValue;
            var delta = Vector2.zero;
            foreach (var segment in pathGeometry)
            {
                var toAxis = segment.TowardsAxis(p);
                float length = toAxis.magnitude, clearance = length - segment.visibleHalf;
                if (clearance >= best) continue;
                best = clearance;
                delta = length > .0001f ? toAxis * (clearance / length) : Vector2.zero;
            }
            if (delta.sqrMagnitude < .000001f) return Vector3.zero;
            var world = transform.TransformVector(new Vector3(delta.x, 0, -delta.y));
            world.y = 0;
            return world.normalized;
        }
        // 12-06 (质感大修 2, owner: "地面上的那些破石头，像斑点一样的石板"; 11-28: "不像铺好的石板"): stones dotted along a dirt
        // track read as spots however they were drawn (round bumps, flush stickers, chunky ovals: three rounds of the same
        // complaint). Home and town paths are now LAID: irregular flagstones fitted edge to edge across the track (a Voronoi
        // cut of seeds set in rough courses), narrow soil joints, rounded corners, and a ragged edge where the outer stones
        // meet the grass. Wild islands keep a bare trail.
        struct Slab
        {
            public Vector2 c;                  // centroid, tile coordinates
            public Vector2[] poly;             // convex outline with rounded corners, positive winding in tile coordinates
            public float top, tone, reach;     // height above the soil (m), 0..1 variety, farthest outline point from c
            // 12-12 (QS, review round 10): Keep the buried appearance and the height queried by feet in sync.
            public bool buried;
            // 12-13 (QX-G, ground/stone): A fitted border shares the same mesh and contact query, without extending the path.
            public bool dressed;
            // signed distance to the outline in metres, negative inside (exact inside a convex outline, close enough outside)
            public float Edge(Vector2 p)
            {
                float best = float.MinValue;
                for (int i = 0, n = poly.Length; i < n; ++i)
                {
                    Vector2 a = poly[i], e = poly[(i + 1) % n] - a;
                    best = Mathf.Max(best, Vector2.Dot(p - a, new Vector2(e.y, -e.x).normalized));
                }
                return best;
            }
        }
        readonly List<Slab> slabs = new List<Slab>();

        void Bin<T>(List<T>[] bins, T item, Vector2 lo, Vector2 hi)
        {
            for (int y = Mathf.Max(0, Mathf.FloorToInt(lo.y)); y <= Mathf.Min(S.rows - 1, Mathf.FloorToInt(hi.y)); ++y)
                for (int x = Mathf.Max(0, Mathf.FloorToInt(lo.x)); x <= Mathf.Min(S.cols - 1, Mathf.FloorToInt(hi.x)); ++x)
                {
                    int k = y * S.cols + x;
                    if (bins[k] == null) bins[k] = new List<T>();
                    bins[k].Add(item);
                }
        }

        void PreparePaths(List<Segment>[] roads, List<Slab>[] stones)
        {
            pathFlat = new bool[roads.Length];
            pathGeometry.Clear();
            slabs.Clear();
            var rnd = new System.Random(S.seed ^ 16457);
            float R() => (float)rnd.NextDouble();
            bool pave = S.home != null || preset == "town";
            var seeds = new List<Vector2>();
            // 12-12 (QR, review round 9): Remember the last shop course inside the normal plaza exclusion, including its unjittered edges.
            (int first, int count, Vector2 at, Vector2 forward, float half) shopEnd = default;
            // 12-12 (QQ, GPT round 8 #5): Remember the original courses and their tangents before filtering can separate a pair.
            var pairs = new List<(int first, int path, Vector2 at, Vector2 forward)>();
            var spans = new List<(int start, int end)>();
            foreach (var (a, b, bend, w) in S.curves)
            {
                // 12-12 (QQ, GPT round 8 #5): All segments of this bend belong to the same path, not separate junctions.
                int segmentStart = pathGeometry.Count;
                int n = w < 0 ? 1 : 14;
                float width = Mathf.Abs(w), arc = 0, next = .10f + R() * .12f;
                var prev = a;
                for (int i = 1; i <= n; ++i)
                {
                    var p = IslandShape.OnCurve(a, b, w < 0 ? 0 : bend, i / (float)n);
                    var d = p - prev;
                    float len = d.magnitude;
                    if (len < .0001f) continue;
                    var seg = new Segment { a = prev, d = d, invLen2 = 1 / d.sqrMagnitude, half = width / 2,
                        visibleHalf = width * Mathf.Lerp(.38f, .50f, Mathf.InverseLerp(.7f, 1f, width)) };
                    pathGeometry.Add(seg);
                    var pad = Vector2.one * (seg.half + .85f);
                    Bin(roads, seg, Vector2.Min(p, prev) - pad, Vector2.Max(p, prev) + pad);
                    // 12-07: the town's 2.5 m main street too (its separate slab course in LingmuScenes is gone: GPT review
                    // "oversized slabs ... reuse the cottage path stones, laid tighter and sunk flush"): a 1.3 m flagged walk
                    // down the middle, dirt verges either side
                    if (pave && w > 0 && width < 2.6f)
                    {
                        // rough courses across the track: as many stones as fit at the paver pitch, each nudged along and across
                        var forward = d / len; var side = new Vector2(-forward.y, forward.x);
                        float half = (Flush ? Mathf.Min(seg.visibleHalf, .62f) : seg.visibleHalf) + .03f;   // 建议
                        int across = Mathf.Max(1, Mathf.RoundToInt(2 * half / Pitch));
                        float pitch = 2 * half / across;
                        while (next <= arc + len)
                        {
                            var at = prev + forward * (next - arc);
                            for (int k = 0; k < across; ++k)
                                seeds.Add(at + forward * ((R() - .5f) * .15f) + side * (-half + pitch * (k + .5f) + (R() - .5f) * pitch * .42f));
                            // 12-12 (QR, review round 9): Only the wide westbound street needs a fitted course against the kerb.
                            if (Flush && w == Lingmu.Game.TownArea.StreetWidth && b.x < a.x && next < PlazaStart)
                                shopEnd = (seeds.Count - across, across, at, forward, half);
                            // 12-12 (QQ, GPT round 8 #5): Only a two-slot course has the zipper seam; retain both original jitter draws per slot.
                            if (across == 2) pairs.Add((seeds.Count - across, spans.Count, at, forward));
                            next += Pitch * (.90f + .22f * R());   // 建议
                        }
                    }
                    arc += len; prev = p;
                }
                // 12-12 (QQ, GPT round 8 #5): Keep a segment range for every curve so its index still matches S.curves.
                spans.Add((segmentStart, pathGeometry.Count));
            }
            // 12-12 (QQ, GPT round 8 #5): Wait for the complete road layout so junctions with later paths are protected too.
            if (pave)
            {
                bool InOpenRun(int path, Vector2 q)
                {
                    const float Clearance = 1.2f;   // 建议
                    var curve = S.curves[path];
                    if (Vector2.Distance(q, curve.a) <= Clearance || Vector2.Distance(q, curve.b) <= Clearance) return false;
                    var span = spans[path];
                    for (int i = 0; i < pathGeometry.Count; ++i)
                    {
                        if (i >= span.start && i < span.end) continue;
                        if (pathGeometry[i].Distance(q) <= Clearance) return false;
                    }
                    return true;
                }

                // 12-12 (QQ, GPT round 8 #5): A quarter chance on unblocked rows gives about one in five after the mandatory gap, without advancing R().
                const float WideChance = .25f;   // 建议
                var wideRows = new Dictionary<int, (Vector2 mid, Vector2 forward)>();
                foreach (var (first, path, at, forward) in pairs)
                {
                    if (wideRows.ContainsKey(first - 2)) continue;
                    if (Hash(Mathf.RoundToInt(at.x * MaskPerTile), Mathf.RoundToInt(at.y * MaskPerTile), S.seed) >= WideChance) continue;
                    var mid = (seeds[first] + seeds[first + 1]) * .5f;
                    if (InOpenRun(path, at) && InOpenRun(path, mid)) wideRows.Add(first, (mid, forward));
                }
                // 12-12 (QR, review round 9): Fit the kerb after the regular flags so other streets keep their seeded shapes and tones.
                LayPavers(seeds, stones, R, wideRows, shopEnd);
                // 12-13 (QX-G, ground/stone): A short chamfered sill on the lawn side of the north bed log. Keep the corner cobbles and all existing seeds clear. 建议
                if (!ReferencePaint && S.home != null)
                {
                    var f = S.home.FarmRect;
                    for (int i = 0; i < 4; i++)
                    {
                        float wear = Hash(i, 83, S.seed);
                        var c = new Vector2(f.x + .52f + i * .48f, f.y - .21f);
                        float x = .228f, y = .106f, cut = .025f + wear * .032f;
                        var corners = new Vector2[] { new(-x + cut,-y), new(x - .02f,-y), new(x,-y + .02f), new(x,y - .02f),
                            new(x - .02f,y), new(-x + .02f,y), new(-x,y - .02f), new(-x,-y + cut) };
                        for (int j = 0; j < corners.Length; j++) corners[j] += c;
                        var block = new Slab { c = c, poly = corners, reach = .26f, top = .022f + .005f * wear, tone = wear, dressed = true };
                        slabs.Add(block);
                        Bin(stones, block, c - Vector2.one * .37f, c + Vector2.one * .37f);
                    }
                }
            }
            for (int i = 0; i < roads.Length; ++i)
            {
                if (roads[i] == null) continue;
                var p = new Vector2(i % S.cols + .5f, i / S.cols + .5f);
                foreach (var seg in roads[i]) if (seg.Distance(p) < .8f) { pathFlat[i] = true; break; }
            }
        }

        const float PaverSize = .34f, Joint = .035f, Bevel = .028f;   // 建议: stone pitch, soil joint, rounded lip (m)
        // 12-07: the town's stones sit flush in the street (no skirt below the lip, a lower top, plain cell corners: a 2 cm
        // rounding is sub-pixel at the phone camera's distance) and are a little larger (town flags, 建议 .40 m pitch), so
        // the long main streets can be paved within the town budget
        bool Flush => preset == "town";
        float Pitch => Flush ? .40f : PaverSize;
        // 12-12 (QR, review round 9): Retain the existing seed exclusion for all ordinary town stones.
        const float PlazaStart = 3.95f;

        // Fit one flagstone around every seed: the seed's Voronoi cell, shrunk by half a joint on each side, capped by a
        // rough octagon so the outermost stones end in rounded shapes, with its corners rounded off.
        // 12-12 (QR, review round 9): The shop end uses its original seeds and the street's own width and tangent.
        void LayPavers(List<Vector2> raw, List<Slab>[] stones, System.Func<float> R,
            Dictionary<int, (Vector2 mid, Vector2 forward)> wideRows,
            (int first, int count, Vector2 at, Vector2 forward, float half) shopEnd)
        {
            var plaza = new Vector2(S.cols * .5f, S.rows * .5f);
            var keep = new List<Vector2>();
            var grid = new Dictionary<long, List<int>>();
            long Key(int x, int y) => ((long)x << 32) ^ (uint)y;
            // 12-12 (QQ, GPT round 8 #5): Consume both slots together so just their midpoint goes through the usual land, plaza, clearing and near tests.
            var wideAxes = new Dictionary<int, Vector2>();
            // 12-12 (QR, review round 9): Revisit only the omitted shop row at the end, keeping the land and duplicate checks.
            for (int i = 0; i < raw.Count + shopEnd.count; ++i)
            {
                bool wide = wideRows.TryGetValue(i, out var row);
                bool terminal = i >= raw.Count;
                var q = wide ? row.mid : raw[terminal ? shopEnd.first + (i - raw.Count) : i];
                if (wide) ++i;
                if (q.x < 0 || q.y < 0 || q.x >= S.cols || q.y >= S.rows || !S.land((int)q.x, (int)q.y)) continue;
                // 12-12 (QR, review round 9): Accept the shop seeds up to the painted kerb at 3.60 m 建议
                if (Flush && (q - plaza).magnitude < (terminal ? 3.60f : PlazaStart)) continue;
                // 12-12 (QR, review round 9): The town's oblong dirt clearing swallows this row. Its circular cut below is the boundary here.
                bool clearing = false;   // the camp clearing stays bare soil; the paths start at its edge
                if (!terminal)
                    foreach (var (a, b, bend, w) in S.curves)
                        if (w < 0 && SegDistance(q, a, b) < -w * .5f - .05f) { clearing = true; break; }
                if (clearing) continue;
                int gx = Mathf.FloorToInt(q.x * 2), gy = Mathf.FloorToInt(q.y * 2);
                bool near = false;   // two paths meeting: one stone where their seeds crowd
                for (int y = gy - 1; y <= gy + 1 && !near; ++y)
                    for (int x = gx - 1; x <= gx + 1 && !near; ++x)
                        if (grid.TryGetValue(Key(x, y), out var cellList))
                            foreach (int k in cellList) if ((keep[k] - q).sqrMagnitude < .045f) { near = true; break; }
                if (near) continue;
                if (!grid.TryGetValue(Key(gx, gy), out var list)) grid[Key(gx, gy)] = list = new List<int>();
                // 12-12 (QQ, GPT round 8 #5): Remap the wide flag to the accepted seed index only after de-duplication.
                if (wide) wideAxes.Add(keep.Count, row.forward);
                list.Add(keep.Count); keep.Add(q);
            }
            var poly = new List<Vector2>(24); var tmp = new List<Vector2>(24);
            for (int s = 0; s < keep.Count; ++s)
            {
                var q = keep[s];
                poly.Clear();
                // 12-12 (QQ, GPT round 8 #5): Spin the octagon in its local frame before stretching it, so the long radius always crosses the seam.
                const int CapSides = 8;
                bool wide = wideAxes.TryGetValue(s, out var forward);
                float spin = R() * Tau;
                Vector2 axisX, axisY;
                if (wide)
                {
                    float across = Pitch * (1.02f + .08f * R());   // 建议
                    float along = Pitch * (.66f + .08f * R());   // 建议
                    axisX = forward * along;
                    axisY = new Vector2(-forward.y, forward.x) * across;
                    // 12-12 (QQ, GPT round 8 #5): The extra radius takes the retired cap draw; reserve its spin, corner jitters and tone so later stones keep their draws.
                    for (int skip = 0; skip < CapSides + 2; ++skip) R();   // 建议
                }
                else
                {
                    // 12-12 (QQ, GPT round 8 #5): Ordinary flags retain their circular cap and original random-call order.
                    float cap = Pitch * (.60f + .14f * R());   // 12-06 (2nd): roomier, so neighbours, not the cap, shape most edges
                    axisX = Vector2.right * cap; axisY = Vector2.up * cap;
                }
                // 12-12 (QQ, GPT round 8 #5): Both cap shapes share the existing roughness and subsequent Voronoi joint clipping.
                for (int k = 0; k < CapSides; ++k)
                {
                    float ang = spin + k * Tau / CapSides;
                    var offset = axisX * Mathf.Cos(ang) + axisY * Mathf.Sin(ang);
                    poly.Add(q + offset * (.90f + .20f * R()));
                }
                // 12-12 (QR, review round 9): Clip the full strip to each flag's kerb tangent before cutting joints (3.57 m radius, .55/.30 m reach) 建议
                if (Flush && (q - plaza).magnitude < PlazaStart)
                {
                    var side = new Vector2(-shopEnd.forward.y, shopEnd.forward.x) * shopEnd.half;
                    var inner = shopEnd.at - shopEnd.forward * .55f;
                    var outer = shopEnd.at + shopEnd.forward * .30f;
                    poly.Clear();
                    poly.Add(inner - side); poly.Add(outer - side); poly.Add(outer + side); poly.Add(inner + side);
                    var inward = (plaza - q).normalized;
                    ClipHalf(poly, tmp, inward, Vector2.Dot(inward, plaza) - 3.57f);
                }
                int gx = Mathf.FloorToInt(q.x * 2), gy = Mathf.FloorToInt(q.y * 2);
                for (int y = gy - 2; y <= gy + 2 && poly.Count >= 3; ++y)
                    for (int x = gx - 2; x <= gx + 2 && poly.Count >= 3; ++x)
                        if (grid.TryGetValue(Key(x, y), out var cellList))
                            foreach (int t in cellList)
                            {
                                if (t == s) continue;
                                var dl = keep[t] - q; float dd = dl.magnitude;
                                if (dd < 1e-4f || dd > Pitch * 2.4f) continue;
                                var nrm = dl / dd;
                                ClipHalf(poly, tmp, nrm, Vector2.Dot(nrm, (q + keep[t]) * .5f) - Joint * .5f);
                                if (poly.Count < 3) break;
                            }
                if (poly.Count < 3) continue;
                tmp.Clear();   // drop the slivers clipping leaves behind
                foreach (var v in poly) if (tmp.Count == 0 || (tmp[tmp.Count - 1] - v).sqrMagnitude > 1e-5f) tmp.Add(v);
                if (tmp.Count > 1 && (tmp[0] - tmp[tmp.Count - 1]).sqrMagnitude <= 1e-5f) tmp.RemoveAt(tmp.Count - 1);
                if (tmp.Count < 3) continue;
                poly.Clear(); poly.AddRange(tmp); tmp.Clear();
                for (int i = 0, c = poly.Count; i < c; ++i)   // round every corner (a short quadratic curve)
                {
                    Vector2 v = poly[i], pv = poly[(i + c - 1) % c], nv = poly[(i + 1) % c];
                    float lp = (pv - v).magnitude, ln = (nv - v).magnitude;
                    float cut = Mathf.Min(.022f, .18f * Mathf.Min(lp, ln));   // 建议 (12-06 2nd: .05 rounded every slab into a pebble)
                    // 12-13 (QX-G, ground/stone): Plane off occasional corners, staying inside the joint and keeping every cell convex. No new RNG advance. 建议
                    if (!ReferencePaint && Mathf.Min(lp, ln) > .095f && Hash(s, i + 343, S.seed) < (Flush ? .10f : .16f))
                    {
                        float chip = Mathf.Min(.058f, .34f * Mathf.Min(lp, ln));
                        // 12-13 (QX-G, ground/stone): The town has a fixed paving triangle cap. Wear down its corner in place. 建议
                        if (Flush) tmp.Add(v + ((pv - v) / lp + (nv - v) / ln) * (.46f * chip));
                        else { tmp.Add(v + (pv - v) * (chip / lp)); tmp.Add(v + (nv - v) * (.62f * chip / ln)); }
                        continue;
                    }
                    if (cut < .004f || Flush) { tmp.Add(v); continue; }
                    Vector2 a1 = v + (pv - v) * (cut / lp), a2 = v + (nv - v) * (cut / ln);
                    tmp.Add(a1); tmp.Add(.25f * a1 + .5f * v + .25f * a2); tmp.Add(a2);
                }
                float area = 0; var cen = Vector2.zero;
                for (int i = 0, c = tmp.Count; i < c; ++i)
                {
                    Vector2 a = tmp[i], b = tmp[(i + 1) % c];
                    float cr = a.x * b.y - b.x * a.y; area += cr; cen += (a + b) * cr;
                }
                area *= .5f;
                if (Mathf.Abs(area) < .018f) continue;   // 建议: a gap shows soil rather than a pebble-sized chip
                cen /= 6 * area;
                if (area < 0) tmp.Reverse();
                float reach = 0; foreach (var v in tmp) reach = Mathf.Max(reach, (v - cen).magnitude);
                // 12-12 (QQ, GPT round 8 #5): Bias the spanning flag toward the lighter end so it reads as a deliberate inset rather than a gap.
                float tone = wide ? .55f + .45f * R() : R();   // 建议
                // 12-12 (QS, review round 10): Give each slab a readable lip and store the actual height before binning it for foot contact. 建议
                bool buried = !Flush && Hash(Mathf.FloorToInt(cen.x * 1.4f) * 7 + Mathf.FloorToInt(cen.y * 1.4f) * 131, 29, S.seed) < .22f;
                float top = Flush ? .014f + .008f * tone : .024f + .012f * tone;
                var slab = new Slab { c = cen, poly = tmp.ToArray(), tone = tone, top = buried ? top * .55f : top, reach = reach, buried = buried };
                Bin(stones, slab, cen - Vector2.one * (reach + .12f), cen + Vector2.one * (reach + .12f));
                slabs.Add(slab);
            }
        }

        static float SegDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var d = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(d.sqrMagnitude, 1e-6f));
            return (a + d * t - p).magnitude;
        }

        // keep the part of a convex outline where dot(n, p) <= d
        static void ClipHalf(List<Vector2> poly, List<Vector2> tmp, Vector2 n, float d)
        {
            tmp.Clear();
            for (int i = 0, c = poly.Count; i < c; ++i)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % c];
                float da = Vector2.Dot(n, a) - d, db = Vector2.Dot(n, b) - d;
                if (da <= 0) tmp.Add(a);
                if ((da <= 0) != (db <= 0)) tmp.Add(a + (b - a) * (da / (da - db)));
            }
            poly.Clear(); poly.AddRange(tmp);
        }

        static readonly Color Sage = Ink(0x3e733a), Grass = Ink(0x5e9b40), Sun = Ink(0x8ec449),
            Pollen = Ink(0xc0d95d), Fresh = Ink(0x81be68), Loam = Ink(0xb39b60), Path = Ink(0xe5bc86),
            // 12-13 (QV, review round 11): Three quiet washes on the plaza, centred on the painted limestone. 建议
            PlazaGrey = Ink(0xc4b5a1), PlazaSand = Ink(0xd0bfa5), PlazaCream = Ink(0xdccbad),
            PathDeep = Ink(0xcd9c68), PathRim = Ink(0xa57b52);

        // The ground under the paving: dark damp soil (a little moss) in the joints and hugging the outer stones, so each
        // stone reads as bedded in, not laid on top.
        static readonly Color JointSoil = Ink(0x6c583f), JointMoss = Ink(0x5d6a3b);
        // 12-08 (QO, GPT round 7 #7: "nearly every slab has a closed contour, so the paving looks laid on the earth rather than
        // set into it; lose whole stretches of outline"): one mask in tile space (~.9 m blobs, about two stones across), so
        // neighbouring stones lose the same stretch: there the dark seat fades to the path's own soil and the slab's lip keeps
        // its face colour instead of the darker painted rim. About two-fifths of the outline goes 建议
        static float OutlineLoss(Vector2 p) => Fade(.44f, .58f, Mathf.PerlinNoise(p.x * 1.15f + 23.7f, p.y * 1.15f + 61.3f));
        static Color StoneSeat(Color under, Slab s, Vector2 p, float fine, float loss, out float coverage)
        {
            float e = s.Edge(p);
            coverage = 1 - Fade(-.012f, .004f, e);
            // 12-06 (2nd): the dark seat reaches 9 cm out (a joint is 1-2 terrain texels): the gaps between slabs fill with
            // damp soil and moss, so the path reads as one paved surface instead of light stones dotted on light dirt
            float joint = 1 - Fade(.004f, .09f, e);
            if (joint <= 0) return under;
            return Color.Lerp(under, Color.Lerp(JointSoil, JointMoss, Fade(.40f, .75f, fine) * .7f), joint * joint * .9f * (1 - .85f * loss));
        }

        Mesh stoneMesh; Material stoneMat;
        List<Slab>[] slabBins;
        // How far a stone lifts the feet at (x, y): GroundContact and the contact shadow step up onto stone tops.
        public float StoneTopAt(float x, float y)
        {
            if (slabBins == null || x < 0 || y < 0 || x >= S.cols || y >= S.rows) return 0;
            var list = slabBins[(int)y * S.cols + (int)x];
            if (list == null) return 0;
            float best = 0; var p = new Vector2(x, y);
            foreach (var s in list)
                if ((p - s.c).sqrMagnitude < s.reach * s.reach) best = Mathf.Max(best, s.top * (1 - Fade(-.03f, 0, s.Edge(p))));
            return best;
        }
        public float FootHeightAt(float x, float y) => SurfaceHeightAt(x, y) + StoneTopAt(x, y);

        // Fallback face when Resources/Terrain/slab_faces.png is missing: plain grey stone with a little mottling.
        static Texture2D slabPaint;
        static Texture2D SlabPaint()
        {
            if (slabPaint) return slabPaint;
            const int N = 128;
            var cool = new Color(.60f, .61f, .60f); var warm = new Color(.68f, .66f, .62f);   // 建议
            var px = new Color32[N * N];
            for (int y = 0; y < N; ++y) for (int x = 0; x < N; ++x)
            {
                float mottle = .6f * Mathf.PerlinNoise(x * .09f + 3, y * .09f + 7) + .4f * Mathf.PerlinNoise(x * .31f + 11, y * .31f);
                px[y * N + x] = Color.Lerp(cool, warm, x / (N - 1f)) * (.93f + .1f * mottle);
            }
            slabPaint = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "slab paint", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            slabPaint.SetPixels32(px); slabPaint.Apply(true, true);
            return slabPaint;
        }

        void BuildStones()
        {
            Drop(stoneMesh); stoneMesh = null;
            var old = transform.Find("Stepping stones");
            if (slabs.Count == 0 || heights == null) { if (old) old.gameObject.SetActive(false); return; }
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            // 12-13 (QX-G, ground/stone): Use the stone shader's existing paint channel for matte lip light, buried faces and moss. 建议
            var paint = new List<Color32>();
            Color Swatch(int rgb) => QualitySettings.activeColorSpace == ColorSpace.Linear ? Ink(rgb).linear : Ink(rgb);
            Color chalk = Swatch(0xe7dabe), shale = Swatch(0x918b80), joint = Swatch(0x74634e), moss = Swatch(0x798060);
            // 12-13 (QX-G, ground/stone): A rubbed, less yellow face and one cool mineral wash for the loose flags. 建议
            Color worn = Swatch(0xe2dcd1), vein = Swatch(0x888783);
            int index = 0;
            foreach (var s in slabs)
            {
                // one of the four painted faces (Resources/Terrain/slab_faces.png, 2x2), turned at random. The top maps
                // inside the cell's clean middle; the lip ring maps onto the cell's painted soil rim, so every stone darkens
                // into its joint along the whole outline.
                int n = s.poly.Length;
                float h1 = Hash(index, 71, S.seed), h2 = Hash(index, 13, S.seed);
                var cell = new Vector2((int)(h1 * 4) % 2 * .5f + .25f, (int)(h1 * 4) / 2 * .5f + .25f);
                float turn = h2 * Tau, cs = Mathf.Cos(turn), sn = Mathf.Sin(turn), k = .25f * .64f / Mathf.Max(s.reach, .05f);
                // 12-08 (QK, GPT round 6 #5: "pale pavers march two abreast almost without a break, a bright zipper"): about one
                // group in five (neighbours share a coarse cell) lies half-buried: lower, its face stretched toward one side of
                // the painted soil rim, so that side's outline dissolves into the joint 建议
                // 12-12 (QS, review round 10): Use the same top for rendering and foot contact.
                bool buried = s.buried;
                float top = s.top;
                var sink = buried ? new Vector2(Mathf.Cos(h1 * 40), Mathf.Sin(h1 * 40)) * .07f : Vector2.zero;
                if (buried) k *= 1.3f;
                // 12-13 (QX-G, ground/stone): Shift the face crop across existing painted fissures. Keep mortar lines straight on dressed blocks. 建议
                if (!ReferencePaint && !buried)
                {
                    k *= s.dressed ? 1.13f : .95f + .17f * s.tone;
                    sink = new Vector2(h1 - .5f, h2 - .5f) * .060f;
                    if (s.dressed) { cs = 1; sn = 0; }
                }
                Vector2 Turn(Vector2 q) => new Vector2(cs * q.x - sn * q.y, sn * q.x + cs * q.y);
                Vector3 W(Vector2 q, float lift) => new Vector3(q.x, SurfaceHeightAt(q.x, q.y) + lift, -q.y);
                int centre = v.Count;
                v.Add(W(s.c, top)); uv.Add(cell + sink);
                int topRing = v.Count;
                foreach (var q in s.poly)
                {
                    // 12-13 (QX-G, ground/stone): Cap inset at short corners so the fan keeps a nonzero centre. Dressed stones retain a slimmer arris. 建议
                    var d = q - s.c;
                    float cut = ReferencePaint ? Bevel : Mathf.Min(.36f * d.magnitude, s.dressed ? .016f :
                        Bevel * (.72f + .55f * Hash(index, v.Count - topRing, S.seed)));
                    var inner = s.c + d * Mathf.Max(0, 1 - cut / Mathf.Max(d.magnitude, 1e-4f));
                    var at = Turn(inner - s.c) * k + sink;
                    if (at.magnitude > .25f * .93f) at *= .25f * .93f / at.magnitude;   // stay inside the cell's painted rim
                    v.Add(W(inner, top)); uv.Add(cell + at);
                }
                int lip = v.Count;
                // QO: where the outline is lost (OutlineLoss) the lip stays on the face colour, not the darker painted rim
                // 12-12 (QS, review round 10): Show the home skirt and take the skirtless town lip just below grade. 建议
                foreach (var q in s.poly) { v.Add(W(q, Flush ? -.002f : top * .46f)); uv.Add(cell + Turn((q - s.c).normalized) * (.25f * Mathf.Lerp(.93f, .66f, OutlineLoss(q)))); }
                int skirt = v.Count;
                if (!Flush) foreach (var q in s.poly)
                {
                    var dir = (q - s.c).normalized;
                    v.Add(W(q + dir * .012f, -.03f)); uv.Add(cell + Turn(dir) * (.25f * Mathf.Lerp(.97f, .70f, OutlineLoss(q))));
                }
                // 12-13 (QX-G, ground/stone): Dry worn centre, intermittent chalk shoulder, shaded dirt seat. Paint is coverage, not extra geometry. 建议
                if (!ReferencePaint)
                {
                    Color32 Wash(Color c, float amount) { c.a = amount; return c; }
                    var body = Color.Lerp(shale, chalk, s.dressed ? .38f + .26f * s.tone : s.tone);
                    // 12-13 (QX-G, ground/stone): Preserve the plaza and sill. Rub the path centre and let one broad second tone cross just one shoulder per slab. 建议
                    if (Flush || s.dressed)
                    {
                        paint.Add(Wash(body, buried ? .28f : .14f));
                        for (int i = 0; i < n; i++)
                            paint.Add(Wash(Color.Lerp(body, chalk, .60f), .12f + .16f * Hash(index, i, S.seed)));
                    }
                    else
                    {
                        paint.Add(Wash(Color.Lerp(body, worn, buried ? .32f : .74f), buried ? .28f : .31f));
                        foreach (var q in s.poly)
                        {
                            float side = Fade(-.23f, .65f, Turn(q - s.c).x / Mathf.Max(s.reach, .05f));
                            var face = Color.Lerp(Color.Lerp(body, worn, .24f), vein, .83f * side);
                            paint.Add(Wash(face, .13f + .19f * side));
                        }
                    }
                    foreach (var q in s.poly)
                    {
                        float lichen = Fade(.49f, .70f, Mathf.PerlinNoise(q.x * 2.7f, q.y * 2.7f));
                        paint.Add(Wash(Color.Lerp(joint, moss, lichen), (buried ? .39f : .18f) + .32f * lichen));
                    }
                    if (!Flush) for (int i = 0; i < n; i++) paint.Add(Wash(joint, .64f));
                }
                // the tile -> world flip (z = -y) mirrors the outline: pick the winding that faces up
                bool flip = Vector3.Cross(v[topRing] - v[centre], v[topRing + 1] - v[centre]).y < 0;
                void T(int a, int b, int c) { if (flip) Tri(tri, a, c, b); else Tri(tri, a, b, c); }
                for (int i = 0; i < n; ++i)
                {
                    int j = (i + 1) % n;
                    T(centre, topRing + i, topRing + j);
                    T(topRing + i, lip + i, lip + j); T(topRing + i, lip + j, topRing + j);
                    if (!Flush) { T(lip + i, skirt + i, skirt + j); T(lip + i, skirt + j, lip + j); }
                }
                index++;
            }
            stoneMesh = NewMesh("Stepping stones");
            stoneMesh.SetVertices(v); stoneMesh.SetUVs(0, uv); stoneMesh.SetTriangles(tri, 0);
            // 12-13 (QX-G, ground/stone): Supply a complete stream only when the material consumes stone paint.
            if (!ReferencePaint) stoneMesh.SetColors(paint);
            stoneMesh.RecalculateNormals();
            // 12-06: keep most of the real bevel normal (the old .55 lean toward up flattened every stone into a disc);
            // a little lean keeps the shaded side from going navy at dusk
            var ns = new List<Vector3>(); stoneMesh.GetNormals(ns);
            for (int i = 0; i < ns.Count; i++) ns[i] = Vector3.Lerp(ns[i], Vector3.up, .12f).normalized;   // 建议
            stoneMesh.SetNormals(ns);
            stoneMesh.RecalculateTangents(); stoneMesh.RecalculateBounds();
            if (!stoneMat)
            {
                var tpl = Resources.Load<Material>("Materials/Stone");
                stoneMat = tpl ? new Material(tpl) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                stoneMat.name = "Stepping stone"; stoneMat.hideFlags = HideFlags.DontSave;
                var faces = Resources.Load<Texture2D>("Terrain/slab_faces");
                stoneMat.SetTexture("_BaseMap", faces ? faces : SlabPaint()); stoneMat.SetTexture("_BumpMap", null);
                stoneMat.SetTextureScale("_BaseMap", Vector2.one); stoneMat.SetTextureOffset("_BaseMap", Vector2.zero);
                stoneMat.DisableKeyword("_NORMALMAP");
                stoneMat.SetColor("_BaseColor", Color.white);
                if (stoneMat.HasProperty("_Smoothness")) stoneMat.SetFloat("_Smoothness", .10f);
                // 12-05 (R3): light the slabs like the ground they sit in (Outdoor Surface, stone role: navy at dusk under
                // plain Lit). The weather's own swap never reaches them, as FindObjectsByType skips DontSave objects.
                var painted = OutdoorFixture.Painted(stoneMat, OutdoorFixture.Surface.Stone, default);
                // 12-13 (QX-G, ground/stone): Negative coverage enables rock paint. Zero burial prevents vertex displacement in every pass. 建议
                if (painted && !ReferencePaint) painted.SetVector("_Foot", new Vector4(0, 0, 0, -.09f));
                if (painted) { painted.name = stoneMat.name; painted.hideFlags = HideFlags.DontSave; Drop(stoneMat); stoneMat = painted; }
                // 12-13 (QX-G, ground/stone): The thin C15 wash wins equal depth on a 16-bit buffer. Keep home paving opaque and ahead of the cutout ground. 建议
                if (!ReferencePaint && S.home != null) stoneMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry + 1;
            }
            var t = old ? old : new GameObject("Stepping stones").transform;
            if (!old) t.SetParent(transform, false);
            t.gameObject.SetActive(true);
            t.gameObject.hideFlags = HideFlags.DontSave | HideFlags.NotEditable;
            var mf = t.GetComponent<MeshFilter>(); if (!mf) mf = t.gameObject.AddComponent<MeshFilter>();
            var mr = t.GetComponent<MeshRenderer>(); if (!mr) mr = t.gameObject.AddComponent<MeshRenderer>();
            mf.sharedMesh = stoneMesh; mr.sharedMaterial = stoneMat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = true;
        }

        // 12-13 (QV, review round 11): Centres measured on the repeating stone_plaza swatch in metres. Keep the brushwork and vary whole stones across repeats. 建议
        static readonly Vector2[] PlazaCentres =
        {
            new(0,0), new(.54f,-.03f), new(1.01f,0), new(1.46f,.03f), new(1.21f,.32f), new(1.81f,.28f),
            new(.37f,.38f), new(.88f,.51f), new(1.56f,.43f), new(1.95f,.55f), new(1.22f,.65f), new(.33f,.70f),
            new(.67f,.81f), new(1.53f,.90f), new(1.01f,1), new(0,1.01f), new(.50f,1.10f), new(1.29f,1.30f),
            new(1.70f,1.28f), new(.23f,1.35f), new(.89f,1.51f), new(1.98f,1.50f), new(.50f,1.49f),
            new(1.58f,1.64f), new(.24f,1.65f), new(1.21f,1.69f)
        };

        // 12-13 (QV, review round 11): Use the existing slot G / base blend, without a second set of joints crossing the painted ones. 建议
        Color Plaza(Vector2 p, Vector2 q, float r, float noise)
        {
            float rr = r + (noise - .5f) * .017f;
            // One course of radially cut grey-green stone between amber lips around the fountain basin.
            if (rr >= 1.09f && rr <= 1.72f)
            {
                float wedge = Mathf.Repeat(Mathf.Atan2(q.y, q.x) / Tau + .013f, 1) * 20;
                // 12-13 (QX-G, ground/stone): Only the broad amber border has to survive baking at phone density. 建议
                float border = Mathf.Min(rr - 1.09f, 1.72f - rr);
                var inset = Color.Lerp(Ink(0x909d92), Ink(0xc0c0a4), Hash((int)wedge, 17, S.seed));
                inset = Color.Lerp(Ink(0xcda674), inset, Fade(.045f, .085f, border));
                // 12-13 (QX-G, ground/stone): Keep only broad watercolour in the mobile base. The forward pass cuts the matching joint once. 建议
                if (analyticCourse) return inset * (.96f + .08f * noise);
                // 12-13 (QX-G, ground/stone): Defer the old distance math to reference takes and missing-tile fallback. 建议
                float part = wedge - Mathf.Floor(wedge);
                float seam = Mathf.Min(border, Mathf.Min(part, 1 - part) * Tau * rr / 20);
                // 12-13 (QV, review round 11): Soften the radial paving joints by the same fraction as the surrounding flags. 建议
                return Color.Lerp(inset, Ink(0x897e69), .65f * (1 - Fade(.003f, .036f, seam))) * (.96f + .08f * noise);
            }
            // 12-13 (QV, review round 11): Wrap on both axes so flags crossing a texture seam keep their tint. 建议
            float best = float.MaxValue;
            Vector2 nearest = default;
            foreach (var at in PlazaCentres)
            {
                var d = p - at;
                d.x -= 2 * Mathf.Round(d.x * .5f); d.y -= 2 * Mathf.Round(d.y * .5f);
                if (d.sqrMagnitude >= best) continue;
                best = d.sqrMagnitude; nearest = p - d;
            }
            int x = Mathf.RoundToInt(nearest.x * 100), y = Mathf.RoundToInt(nearest.y * 100);
            float tone = Hash(x, y, S.seed);
            var stone = tone < 1f / 3 ? PlazaGrey : tone < 2f / 3 ? PlazaSand : PlazaCream;
            return stone * Mathf.Lerp(.94f, 1.06f, Hash(y, x, S.seed ^ 31));
        }

        // 12-13 (QV, review round 11): Expose loam at four joints on the outside course, clear of the street entrances. 建议
        static float PlazaChip(Vector2 q)
        {
            float Cut(float x, float y) => Mathf.Abs(q.x - x) + Mathf.Abs(q.y - y);
            float d = Mathf.Min(Mathf.Min(Cut(3.12f, 1.80f), Cut(-2.76f, 2.31f)),
                Mathf.Min(Cut(-1.80f, -3.12f), Cut(3.26f, -1.52f)));
            return .18f * (1 - Fade(.045f, .25f, d));
        }

        static float RectDistance(Vector2 p, RectInt r)
        {
            var q = new Vector2(Mathf.Abs(p.x - r.x - r.width * .5f) - r.width * .5f,
                Mathf.Abs(p.y - r.y - r.height * .5f) - r.height * .5f);
            return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0);
        }

        // These two byte fields share the 8 samples/metre coastline grid. Only the existing splat and base
        // textures are uploaded. Grass uses the same metre-space patches as the ground under its roots.
        // 12-12 (QS, review round 10): Return a temporary colour mask separate from the seeded grass density.
        byte[] PrepareGroundZones(List<Segment>[] roads, Lingmu.Rules.IslandMap expedition)
        {
            wearMap = new byte[mask.Length]; growthMap = new byte[mask.Length];
            void Stamp(byte[] map, float cx, float cy, float rx, float ry, bool hollow = false, float minY = 0)
            {
                int x0 = Mathf.Max(0, Mathf.FloorToInt((cx - rx) * MaskPerTile));
                int x1 = Mathf.Min(mw - 1, Mathf.CeilToInt((cx + rx) * MaskPerTile));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Max(cy - ry, minY) * MaskPerTile));
                int y1 = Mathf.Min(mh - 1, Mathf.CeilToInt((cy + ry) * MaskPerTile));
                for (int j = y0; j <= y1; ++j) for (int i = x0; i <= x1; ++i)
                {
                    float u = ((i + .5f) / MaskPerTile - cx) / rx, v = ((j + .5f) / MaskPerTile - cy) / ry;
                    float rr = u * u + v * v, w = 1 - Fade(.30f, 1, rr);
                    if (hollow) w *= Fade(.09f, .34f, rr);
                    int k = j * mw + i;
                    map[k] = (byte)Mathf.Max(map[k], Mathf.RoundToInt(w * 255));
                }
            }
            void Foot(float x, float y, float rx, float ry) => Stamp(wearMap, x, y, rx, ry);
            void Corner(float x, float y) => Stamp(growthMap, x, y, 1.05f, .87f);
            void Canopy(float x, float y) => Stamp(growthMap, x, y, 2.18f, 1.95f, true);

            foreach (var curve in S.curves) { Corner(curve.a.x, curve.a.y); Corner(curve.b.x, curve.b.y); }
            var home = S.home;
            if (home != null)
            {
                var f = home.FarmRect; var e = home.ExpandRect; var c = home.CottageRect;
                Foot(home.Tent.x + .5f, home.Tent.y + .98f, 1.12f, .84f);
                var chest = IslandShape.HomeChestCentre(home);
                // 12-08 (QN, Antigravity round 7 #2: "oversized blurry soil halos under the mailbox and chest, like decals"): the
                // two smallest props' trampled patches shrink by about a quarter; the tent door and campfire keep theirs 建议
                Foot(chest.x, chest.y + .11f, .50f, .45f);
                Foot(home.Campfire.x + .5f, home.Campfire.y + .52f, 1.13f, .91f);
                // The stacked logs sit outside the hearth ring. Include their cut ends in the worn patch.
                var pile = IslandShape.HomeWoodpileCentre(home);
                Foot(pile.x, pile.y, .89f, .86f);
                Foot(c.x + c.w * .5f, c.y + c.h + .48f, 1.16f, .90f);
                Foot(c.x + c.w - .5f, c.y + c.h + .52f, .48f, .40f);
                Foot(home.ShipBox.x + .5f, home.ShipBox.y + .65f, .80f, .69f);
                Foot(home.SeedStand.x + .5f, home.SeedStand.y + .73f, .89f, .77f);
                var bowl = IslandShape.HomeBowlCentre(home);
                Stamp(wearMap, bowl.x, bowl.y + .08f, .42f, .40f, minY: e.y + e.h);
                for (int i = 0; i < 3; ++i)
                    Stamp(wearMap, bowl.x - .78f + i * .28f, bowl.y + .81f - i * .27f, .37f, .33f, minY: e.y + e.h);
                for (int x = e.x; x <= e.x + e.w; x++)
                {
                    Corner(x, e.y);
                    if (Mathf.Abs(x - (e.x + e.w * .5f)) > 1f) Corner(x, e.y + e.h);
                }
                for (int y = e.y; y <= e.y + e.h; y++) { Corner(e.x, y); Corner(e.x + e.w, y); }
                Corner(f.x, f.y); Corner(f.x, f.y + f.h); Corner(f.x + f.w, f.y + f.h);
                foreach (var tree in home.Trees)
                {
                    var p = new Vector2(tree.x + .5f, tree.y + .5f);
                    bool onPath = false;
                    // The editor's tree builder also excludes trees within 0.9 m of the original path.
                    foreach (var seg in pathGeometry) if (seg.Distance(p) <= .9f) { onPath = true; break; }
                    if (!onPath) Canopy(p.x, p.y);
                }
            }
            if (preset == "town")
                foreach (var h in Lingmu.Game.TownArea.Houses)
                {
                    float face = h.y < S.rows / 2 ? 1 : -1;
                    Foot(h.sx + .5f, h.sy + .5f, 1.26f, .87f);
                    Foot(h.sx + .5f + face * 1.20f, h.sy + .5f - face * .62f, .77f, .66f);
                    Corner(h.x, h.y); Corner(h.x + h.w, h.y);
                    Corner(h.x, h.y + h.h); Corner(h.x + h.w, h.y + h.h);
                }
            if (expedition != null)
            {
                Foot(expedition.landing.tx + .5f, expedition.landing.ty + .65f, 1.32f, .90f);
                foreach (var camp in expedition.camps) Foot(camp.tx + .5f, camp.ty + .5f, .98f, .87f);
                foreach (var chest in expedition.chests) Foot(chest.tx + .5f, chest.ty + .59f, .70f, .66f);
                foreach (var prop in expedition.resources)
                {
                    if (prop.type == "tree") Canopy(prop.tx + .5f, prop.ty + .5f);
                    else if (prop.type == "crystal" || prop.type == "rock")
                        Foot(prop.tx + .5f, prop.ty + .53f, .71f, .52f);
                }
            }
            var centre = new Vector2(S.cols * .5f, S.rows * .5f);
            const int reach = MaskPerTile + 2;
            for (int j = 0; j < mh; ++j) for (int i = 0; i < mw; ++i)
            {
                int k = j * mw + i;
                if (mask[k] < .5f) { growthMap[k] = 0; continue; }
                float rim = 1 - Mathf.Min(Mathf.Min(mask[j * mw + Mathf.Max(0, i - reach)], mask[j * mw + Mathf.Min(mw - 1, i + reach)]),
                    Mathf.Min(mask[Mathf.Max(0, j - reach) * mw + i], mask[Mathf.Min(mh - 1, j + reach) * mw + i]));
                float habitat = Mathf.Max(growthMap[k] / 255f, rim);
                if (habitat <= 0) continue;
                var p = new Vector2((i + .5f) / MaskPerTile, (j + .5f) / MaskPerTile);
                var near = roads[(int)p.y * S.cols + (int)p.x];
                if (near != null)
                {
                    float d = 99;
                    foreach (var seg in near) d = Mathf.Min(d, seg.Distance(p));
                    habitat *= Fade(.18f, .58f, d);
                }
                if (preset == "town") habitat *= Fade(3.85f, 4.25f, (p - centre).magnitude);
                if (S.field is RectInt field) habitat *= Fade(.08f, .30f, RectDistance(p, field));
                if (home != null)
                {
                    var e = home.ExpandRect;
                    if (p.x >= e.x && p.x < e.x + e.w && p.y >= e.y && p.y < e.y + e.h) habitat = 0;
                }
                float patch = Mathf.PerlinNoise(ox + .73f * p.x + .27f * p.y, oy + .58f * p.y);
                growthMap[k] = (byte)(255 * habitat * Fade(.28f, .63f, patch) * (1 - wearMap[k] / 255f));
            }
            // 12-12 (QS, review round 10): Offset a small wash from the broad one so neighbouring root and shore patches merge unevenly. 建议
            if (S.edgePlants == null) return null;
            var patches = new byte[mask.Length];
            foreach (var (at, floating) in S.edgePlants)
            {
                if (floating) continue;
                float turn = Hash((int)at.x, (int)at.y, S.seed) * Tau;
                Stamp(patches, at.x, at.y, .91f, .72f);
                Stamp(patches, at.x + .62f * Mathf.Cos(turn), at.y + .53f * Mathf.Sin(turn), .55f, .48f);
            }
            return patches;
        }

        float ZoneAt(byte[] map, float x, float y)
        {
            if (map == null) return 0;
            x = Mathf.Clamp(x * MaskPerTile - .5f, 0, mw - 1); y = Mathf.Clamp(y * MaskPerTile - .5f, 0, mh - 1);
            int i = (int)x, j = (int)y, a = j * mw + i, b = Mathf.Min(j + 1, mh - 1) * mw + i;
            int next = i + 1 < mw ? 1 : 0;
            return Mathf.Lerp(Mathf.Lerp(map[a], map[a + next], x - i), Mathf.Lerp(map[b], map[b + next], x - i), y - j) / 255f;
        }
        internal float LongGrassAt(float x, float y) => ZoneAt(growthMap, x, y);
        internal float GrassHeadingAt(float x, float y, float regionalYaw)
        {
            int i = Mathf.Clamp((int)(x * MaskPerTile), 1, mw - 2), j = Mathf.Clamp((int)(y * MaskPerTile), 1, mh - 2);
            int k = j * mw + i, dx = growthMap[k + 1] - growthMap[k - 1], dy = growthMap[k + mw] - growthMap[k - mw];
            float slope = Mathf.Abs(dx) + Mathf.Abs(dy);
            if (slope < 8) return regionalYaw;
            // Follow the contour around a fence foot or canopy, choosing the tangent closest to the regional slant.
            float tangent = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            if (Mathf.Abs(Mathf.DeltaAngle(regionalYaw, tangent)) > 90) tangent += 180;
            return Mathf.LerpAngle(regionalYaw, tangent, Fade(8, 80, slope));
        }

        bool InsideExpansion(float x, float y)
        {
            if (S.home == null) return false;
            var e = S.home.ExpandRect;
            return x >= e.x && x < e.x + e.w && y >= e.y && y < e.y + e.h;
        }

        internal float PlantCoverAt(float x, float y)
        {
            return InsideExpansion(x, y) ? 0 : 1 - ZoneAt(wearMap, x, y);
        }

        Texture2D PaintGround(Lingmu.Rules.IslandMap expedition)
        {
            gw = S.cols * PixPerTile; gh = S.rows * PixPerTile;
            var px = new Color32[gw * gh]; var splatPx = new Color32[px.Length];
            kw = (gw + KindStep - 1) / KindStep; kh = (gh + KindStep - 1) / KindStep; kinds = new byte[kw * kh];
            grassMap = new byte[px.Length]; vergeMap = new byte[px.Length];
            var roads = new List<Segment>[S.cols * S.rows]; var stones = new List<Slab>[roads.Length];
            PreparePaths(roads, stones);
            slabBins = stones;
            var centre = new Vector2(S.cols * .5f, S.rows * .5f);
            bool town = preset == "town";
            bool zones = S.home != null || town || expedition != null;
            // 12-12 (QS, review round 10): Reuse the existing meadow and sand channels, without another GPU texture.
            var patches = zones ? PrepareGroundZones(roads, expedition) : null;
            // 12-13 (QU, review round 10): Neutral loam between the painted crumbs, without extra red in the troughs. 建议
            var drySoil = Ink(0xb98f6c); var moistSoil = Ink(0x86654e);
            // 12-13 (QU, review round 10): IslandGround is sRGB. Apply the wet multiplier in linear albedo before encoding it. 建议
            var sand = Ink(0xe5d29c);
            var wetSand = (sand.linear * .72f).gamma;
            for (int j = 0; j < gh; ++j)
            {
                float y = (gh - j - .5f) / PixPerTile;
                for (int i = 0; i < gw; ++i)
                {
                    float x = (i + .5f) / PixPerTile, alpha = MaskAt(x, y);
                    int k = j * gw + i;
                    if (alpha < .001f)
                    {
                        var empty = Sun; empty.a = 0; px[k] = empty;
                        splatPx[k] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    var p = new Vector2(x, y);
                    float big = Mathf.PerlinNoise(ox + .133f * x, oy + .133f * y);
                    float mid = Mathf.PerlinNoise(ox + 17 + .49f * x, oy + .37f * y);
                    float stroke = Mathf.PerlinNoise(x * 1.65f + .42f * y + ox, y * .91f + 37);
                    float fine = Mathf.PerlinNoise(31 + x * 5.1f, 17 + y * 4.5f);
                    float sun = Fade(.26f, .72f, big * .66f + mid * .34f);
                    var c = Color.Lerp(Sage, Grass, .50f + .50f * Fade(.25f, .6f, mid));
                    c = Color.Lerp(c, Sun, .20f + sun * .78f);
                    c = Color.Lerp(c, Fresh, .22f * Fade(.55f, .77f, stroke) * (1 - sun));
                    float meadowW, wear = 0;
                    if (zones)
                    {
                        meadowW = LongGrassAt(x, y); wear = ZoneAt(wearMap, x, y);
                        // 12-12 (QS, review round 10): Feather the low sage patches with the existing brush strokes and leave worn ground clear. 建议
                        if (patches != null)
                        {
                            float patch = ZoneAt(patches, x, y) * (1 - wear) * (.55f + .45f * stroke);
                            meadowW = Mathf.Max(meadowW, patch);
                        }
                        if (InsideExpansion(x, y)) { wear = 0; meadowW = 0; }
                        c = Color.Lerp(c, Color.Lerp(Sage, Fresh, mid), meadowW * .69f) * (.972f + fine * .055f);
                        c = Color.Lerp(c, Color.Lerp(Loam, PathDeep, fine * .42f), wear * .72f);
                    }
                    else
                    {
                        float gold = .50f * Fade(.55f, .78f, mid * .76f + stroke * .24f);
                        meadowW = Fade(.40f, .78f, big * .68f + mid * .32f) * .62f;
                        if (S.meadow is Vector2 m)
                        {
                            float mx = (x - m.x - .5f) / 3.8f, my = (y - m.y - .5f) / 2.6f;
                            float mw0 = 1 - Fade(.05f, 1, mx * mx + my * my);
                            gold += .42f * mw0; meadowW = Mathf.Max(meadowW, mw0 * .92f);
                        }
                        c = Color.Lerp(c, Pollen, gold) * (.972f + fine * .055f);
                    }
                    float g = 1, verge = 0;
                    float rPath = wear * .66f, gSlot = 0, bSandWater = 0;
                    // 12-13 (QV, review round 11): Keep the extra loam and broken corners out of the footstep and vegetation masks. 建议
                    float shoulder = 0, chipLoss = 0;
                    int bin = (int)y * S.cols + (int)x;
                    float d = 99;
                    if (roads[bin] != null)
                    {
                        float visible = 99;
                        foreach (var seg in roads[bin])
                        {
                            float edge = seg.Distance(p);
                            d = Mathf.Min(d, edge);
                            visible = Mathf.Min(visible, edge + seg.half - seg.visibleHalf);
                        }
                        float crumb = Mathf.PerlinNoise(x * 9.3f + 5, y * 9.1f + 11);
                        // Keep the seeded candidate/clearance mask fixed. Visible shoulders can retreat into it.
                        d += (stroke - .5f) * .16f + (fine - .5f) * .07f + (crumb - .5f) * .06f;
                        visible += (mid - .5f) * .22f + (stroke - .5f) * .30f + (fine - .5f) * .10f + (crumb - .5f) * .12f;
                        float mott = Mathf.PerlinNoise(x * 2.3f + 41, y * 2.1f + 7);
                        float packed = 1 - Fade(-.32f, -.04f, visible);
                        var dirt = Color.Lerp(PathRim, Path, .19f + .73f * packed) * (.95f + fine * .07f + (mott - .5f) * .08f);
                        float inside = 1 - Fade(-.16f, .20f, visible);
                        // 12-13 (QV, review round 11): A continuous dirt bed fairs into the lawn over 28 cm. The closest branch wins at forks. 建议
                        if (S.home != null || town)
                        {
                            float edge = d + (fine - .5f) * .06f;
                            shoulder = .79f * (1 - Fade(0, .28f, edge));
                            inside = Mathf.Max(inside, shoulder);
                        }
                        c = Color.Lerp(c, dirt, inside);
                        rPath = Mathf.Max(rPath, 1 - Fade(-.24f, .24f, visible));
                        g = Fade(.015f, .17f, d);
                        verge = Fade(.01f, .18f, d) * (1 - Fade(.30f, .64f, d));
                    }
                    bool paved = false;
                    float outlineLoss = stones[bin] != null ? OutlineLoss(p) : 0;
                    if (stones[bin] != null)
                        foreach (var s in stones[bin])
                        {
                            if ((p - s.c).sqrMagnitude > (s.reach + .07f) * (s.reach + .07f)) continue;
                            c = StoneSeat(c, s, p, fine, outlineLoss, out float coverage);
                            // 12-13 (QX-G, ground/stone): The short bed sill only suppresses grass. Preserve the previous surface sound. 建议
                            g *= 1 - coverage; paved |= !s.dressed && coverage > .5f;
                        }
                    if (town)
                    {
                        var q = p - centre; float r = q.magnitude;
                        if (r < 3.96f)
                        {
                            // 12-13 (QV, review round 11): Preserve the seeded boundary, but carry worn earth under each chipped corner and out through the verge. 建议
                            float a = 1 - Fade(3.57f, 3.63f, r);
                            g *= 1 - a;
                            float plazaW = 1 - Fade(3.52f, 3.74f, r);
                            float edge = r + (r > 3.30f ? PlazaChip(q) : 0);
                            float stone = 1 - Fade(3.52f, 3.74f, edge);
                            chipLoss = plazaW - stone;
                            float bed = .82f * (1 - Fade(3.62f, 3.90f, edge + (fine - .5f) * .09f));
                            shoulder = Mathf.Max(shoulder, bed) * (1 - stone);
                            c = Color.Lerp(c, Color.Lerp(Loam, PathDeep, fine), bed);
                            if (stone > 0) c = Color.Lerp(c, Plaza(p, q, r, fine), stone);
                            gSlot = Mathf.Max(gSlot, plazaW);
                            rPath *= 1 - plazaW;
                            float fountainCourse = Fade(1.06f, 1.11f, r) * (1 - Fade(1.70f, 1.75f, r));
                            // 12-13 (QV, review round 11): IslandTop smoothstep(.50,.90,.66) mixes in 35.2% wash, retaining 64.8% of painted joint contrast. 建议
                            meadowW = Mathf.Lerp(meadowW, Mathf.Lerp(.66f, 1, fountainCourse), stone);
                            verge = Mathf.Max(verge, Fade(3.60f, 3.70f, r) * (1 - Fade(3.77f, 3.96f, r)));
                        }
                    }
                    if (S.field is RectInt field)
                    {
                        float fd = RectDistance(p, field);
                        if (fd < .28f)
                        {
                            float mix = 1 - Fade(-.06f, .28f, fd + (fine - .5f) * .038f);
                            // 12-13 (QW, owner feedback): Break the long straight bands into short uneven furrows while keeping two crests per tile. 建议
                            float row = y * 2f + .53f * (stroke - .5f) + .22f * (fine - .5f);
                            float ridge = .5f - .5f * Mathf.Cos(Tau * row);
                            float contact = Fade(0, .065f, -fd) * (1 - Fade(.08f, .26f, -fd + (fine - .5f) * .05f));
                            // 12-13 (QW, owner feedback): Let clumps cut across troughs and vary the wash within each row. 建议
                            float relief = Mathf.Lerp(.5f, ridge, .36f + .64f * Fade(.28f, .72f, stroke + .5f * (fine - .5f)));
                            var soil = Color.Lerp(moistSoil, drySoil, .62f * relief + .28f * fine + .10f * mid) * (1 - .22f * contact);
                            c = Color.Lerp(c, soil, mix);
                            float soilW = 1 - Fade(-.06f, .24f, fd + (fine - .5f) * .038f);
                            gSlot = Mathf.Max(gSlot, soilW);
                            rPath *= 1 - soilW * .9f;
                            // 12-13 (QW, owner feedback): Leave most of the world-space pigment visible under the low-resolution wash. 建议
                            meadowW = Mathf.Lerp(meadowW * (1 - soilW), .64f + .08f * (stroke - .5f) + .08f * contact, Fade(0, .08f, -fd));
                            shoulder *= 1 - soilW;
                            g *= Fade(.11f, .28f, fd);
                        }
                    }
                    // 12-12 (QS, review round 10): Keep the shore's rendering weight apart from the footstep classification.
                    float wetInk = 0;
                    if (depths != null)
                    {
                        float wd = WaterDepthAt(x, y);
                        if (wd > .01f)
                        {
                            // dry sand up the bank, darker wet sand at the waterline (~.28), then the bed: olive silt going
                            // dark green-brown in the middle. The water shader adds the colour of the water itself on top.
                            // 12-07 (GPT + Antigravity review: "a nearly continuous cream collar ... the pond reads as a lined
                            // basin"): along two or three broad stretches the turf runs down to the water, damp moss at the
                            // waterline instead of sand. 建议
                            float turfBank = .88f * Fade(.34f, .62f, Mathf.PerlinNoise(   // first try .50–.64 broke only the far edge
x * .21f + 31.7f, y * .21f + 8.3f));
                            // 12-23 (Claude): the sand narrows into the turf stretches and ends in a ragged line; it used to stop as if cut with scissors
                            float sandF = Fade(.02f + .17f * turfBank, .20f + .12f * turfBank, wd + .10f * (fine - .5f)) * (1 - .55f * turfBank);
                            float waterF = Fade(.30f, .40f, wd);
                            // 12-13 (QU, review round 10): The 30 cm probe follows the bank normal. Let wet sand continue under the shallows without painting over moss. 建议
                            float damp = DampBank(x, y, wd);
                            float reveal = damp * (1 - Fade(.20f, .74f, turfBank));
                            var beach = Color.Lerp(sand, wetSand, damp) * (.96f + .07f * fine);
                            c = Color.Lerp(c, beach, Mathf.Max(sandF, reveal));
                            c = Color.Lerp(c, Ink(0x6f7745) * (.94f + .1f * fine), damp * turfBank);
                            wetInk = Mathf.Lerp(.5f * sandF, .82f, Mathf.Max(reveal, waterF));
                            meadowW = Mathf.Max(meadowW, damp * turfBank);
                            c = Color.Lerp(c, Color.Lerp(Ink(0x7c7a52), Ink(0x34402f), Fade(.42f, .95f, wd)) * (.92f + .14f * mid), Fade(.30f, .46f, wd));
                            bSandWater = sandF * .5f + waterF * .5f;
                            rPath *= 1 - sandF; gSlot *= 1 - sandF; meadowW *= 1 - sandF;
                            g *= 1 - Fade(.03f, .22f, wd) * (1 - .85f * turfBank);
                        }
                    }
                    c.a = alpha; px[k] = c;
                    // 12-13 (QV, review round 11): Paint the verge and missing corners only into the displayed weights.
                    splatPx[k] = new Color(Mathf.Clamp01(Mathf.Max(rPath, shoulder)), Mathf.Clamp01(gSlot - chipLoss), Mathf.Clamp01(Mathf.Max(bSandWater, wetInk)), Mathf.Clamp01(meadowW));
                    if (i % KindStep == 0 && j % KindStep == 0)
                        kinds[j / KindStep * kw + i / KindStep] = paved || gSlot > .5f ? (paved || town ? KindStone : KindDirt)
                            : rPath > .5f || bSandWater > .2f ? KindDirt : KindGrass;
                    grassMap[k] = (byte)(255 * Mathf.Clamp01(g) * Fade(.80f, .98f, alpha));
                    vergeMap[k] = (byte)(255 * Mathf.Clamp01(verge));
                }
            }
            // 12-13 (QX-G, ground/stone): Extend the built-in trunk flare into broken compressed grass. Only dirt remains under a stump, never a detached root or shadow. 建议
            if (!ReferencePaint)
            {
                if (S.home != null)
                {
                    // 12-13 (QX-G, ground/stone): Ash belongs only to the permanent hearth, never to a portable camp or its expired footprint. 建议
                    HearthBed(px, new Vector2(S.home.Campfire.x + .5f, S.home.Campfire.y + .5f));
                    foreach (var tree in S.home.Trees)
                    {
                        var at = new Vector2(tree.x + .5f, tree.y + .5f);
                        if (!pathGeometry.Exists(seg => seg.Distance(at) <= .9f)) RootBed(px, splatPx, at);
                    }
                }
                if (expedition != null)
                    foreach (var prop in expedition.resources)
                        if (prop.type == "tree") RootBed(px, splatPx, new Vector2(prop.tx + .5f, prop.ty + .5f));
            }
            var tex = new Texture2D(gw, gh, TextureFormat.RGBA32, true)
            { name = "IslandGround", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            tex.SetPixels32(px); tex.Apply(true);
            splatMap = new Texture2D(gw, gh, TextureFormat.RGBA32, true, true)
            { name = "IslandSplat", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            splatMap.SetPixels32(splatPx); splatMap.Apply(true, true);
            return tex;
        }

        // 12-13 (QX-G, ground/stone): Leave charcoal under the logs and a few broken ash deposits just outside the one-metre fire ring. No walk, grass or rain mask edits. 建议
        void HearthBed(Color32[] colour, Vector2 at)
        {
            int reach = Mathf.CeilToInt(.66f * PixPerTile);
            int cx = (int)(at.x * PixPerTile), cy = (int)(at.y * PixPerTile);
            Color ash = Ink(0xbaafa0), soot = Ink(0x554d48);
            for (int y = Mathf.Max(0, cy - reach); y <= Mathf.Min(gh - 1, cy + reach); y++)
                for (int x = Mathf.Max(0, cx - reach); x <= Mathf.Min(gw - 1, cx + reach); x++)
                {
                    var d = new Vector2(x + .5f - cx, y + .5f - cy) / PixPerTile;
                    float patch = Mathf.PerlinNoise(d.x * 6 + 9, d.y * 6 + 3);
                    float r = d.magnitude + .13f * (patch - .5f);
                    int k = (gh - 1 - y) * gw + x;
                    Color ground = colour[k];
                    var c = Color.Lerp(ground, soot, .86f * (1 - Fade(.37f, .54f, r)));
                    c = Color.Lerp(c, ash, .82f * Fade(.35f, .61f, patch) * (1 - Fade(.025f, .12f, Mathf.Abs(r - .49f))));
                    c.a = ground.a;
                    colour[k] = c;
                }
        }

        // 12-13 (QX-G, ground/stone): Taper three irregular earth fingers away from the existing planted wood. Stamp only the small footprint, clear of the shore and sills. 建议
        void RootBed(Color32[] colour, Color32[] weights, Vector2 at)
        {
            int x = (int)at.x, y = (int)at.y, reach = Mathf.CeilToInt(.78f * PixPerTile);
            int cx = (int)(at.x * PixPerTile), cy = (int)(at.y * PixPerTile);
            float turn = Hash(x, y, S.seed) * Tau;
            // 12-23 (Claude): the three fingers read as an orange Y on the lawn whenever the tree above steps aside for the camera. Now it is
            // one thin, shady patch with a ragged edge: right under a trunk, unremarkable without one.
            for (int j = Mathf.Max(0, cy - reach); j <= Mathf.Min(gh - 1, cy + reach); j++)
                for (int u = Mathf.Max(0, cx - reach); u <= Mathf.Min(gw - 1, cx + reach); u++)
                {
                    var d = new Vector2((u + .5f) / PixPerTile, (j + .5f) / PixPerTile) - at;
                    float a = Mathf.Atan2(d.y, d.x), r = d.magnitude;
                    float edge = .47f + .08f * Mathf.Sin(3 * a + turn) + .05f * Mathf.Sin(5 * a - 2 * turn) + .20f * (Mathf.PerlinNoise(d.x * 7 + x, d.y * 7 + y) - .5f);
                    float fade = 1 - Fade(edge - .22f, edge + .07f, r);
                    if (fade <= 0) continue;
                    int k = (gh - j - 1) * gw + u;
                    var s = weights[k];
                    if (s.b != 0 || s.g != 0 || colour[k].a < 245) continue;
                    s.r = (byte)Mathf.Max(s.r, 84 * fade);
                    weights[k] = s;
                    var bed = Color.Lerp(JointSoil, JointMoss, .62f);
                    bed.a = colour[k].a / 255f;
                    colour[k] = Color.Lerp(colour[k], bed, .55f * fade);
                }
        }

        float MapAt(byte[] a, float x, float y)
        {
            if (a == null || x < 0 || y < 0 || x >= S.cols || y >= S.rows) return 0;
            return a[(gh - 1 - (int)(y * PixPerTile)) * gw + (int)(x * PixPerTile)] / 255f;
        }
        public float GrassAt(float tx, float ty) => MapAt(grassMap, tx, ty);
        public float VergeAt(float tx, float ty) => MapAt(vergeMap, tx, ty);

        // 12-13 (QV, review round 11): The optional second height field is only for shading. The arena keeps its original normals.
        float[] BakeHeights(IslandWalkMap walk)
        {
            int w = S.cols, h = S.rows;
            bool useWalk = walk && walk.Cols == w && walk.Rows == h;
            var dist = new float[w * h];
            for (int y = 0; y < h; ++y) for (int x = 0; x < w; ++x)
            {
                var p = new Vector2(x + .5f, y + .5f);
                bool flat = !S.land(x, y) || pathFlat[y * w + x] || WaterDepthAt(p.x, p.y) > .006f ||
                    (S.field is RectInt f && RectDistance(p, f) < .8f) ||
                    (preset == "town" && (p - new Vector2(w * .5f, h * .5f)).sqrMagnitude < 19.4f) ||
                    (useWalk && !walk.IsFree(x, y));
                dist[y * w + x] = flat ? 0 : 999;
            }
            void Reserve(int x0, int y0, int ww, int hh)
            {
                for (int y = Mathf.Max(0, y0); y < Mathf.Min(h, y0 + hh); ++y)
                    for (int x = Mathf.Max(0, x0); x < Mathf.Min(w, x0 + ww); ++x) dist[y * w + x] = 0;
            }
            foreach (var r in S.levelGround) Reserve(r.x, r.y, r.width, r.height);
            if (preset == "town")
                foreach (var b in Lingmu.Game.TownArea.Houses) { Reserve(b.x, b.y, b.w, b.h); Reserve(b.sx, b.sy, 1, 1); }

            // Two-pass chamfer distance. Flat footprints have a smooth apron, not a step at a tile boundary.
            for (int pass = 0; pass < 2; ++pass)
            {
                int s = pass == 0 ? 1 : -1;
                for (int j = 0; j < h; ++j) for (int i = 0; i < w; ++i)
                {
                    int x = pass == 0 ? i : w - 1 - i, y = pass == 0 ? j : h - 1 - j, k = y * w + x;
                    if (i > 0) dist[k] = Mathf.Min(dist[k], dist[k - s] + 1);
                    if (j == 0) continue;
                    dist[k] = Mathf.Min(dist[k], dist[k - s * w] + 1);
                    if (i > 0) dist[k] = Mathf.Min(dist[k], dist[k - s * w - s] + 1.4142f);
                    if (i + 1 < w) dist[k] = Mathf.Min(dist[k], dist[k - s * w + s] + 1.4142f);
                }
            }
            nx = w * Sub; ny = h * Sub;
            heights = new float[(nx + 1) * (ny + 1)];
            // 12-13 (QV, review round 11): Reuse the exact path, plot, bank and building exclusions for the grass nap.
            var lawn = S.home != null || Flush || S.water != null ? new float[heights.Length] : null;
            for (int j = 0; j <= ny; ++j) for (int i = 0; i <= nx; ++i)
            {
                float x = i * Step, y = j * Step;
                float clear = Fade(.85f, 2.45f, Sample(dist, w, h, x - .5f, y - .5f)) * Fade(.90f, 1, MaskAt(x, y));
                float amp = .03f + .05f * Mathf.PerlinNoise(ox + x * .19f, oy + y * .19f);
                float roll = 2 * Fade(.23f, .77f, Mathf.PerlinNoise(oy + x * .33f + 11, ox + y * .33f)) - 1;
                heights[j * (nx + 1) + i] = clear * amp * roll - PondBank(WaterDepthAt(x, y));
                // 12-13 (QV, review round 11): A shorter, oblique 2–5 cm wave only on open lawn. No extra offsets in heights or SurfaceHeightAt. 建议
                if (lawn != null && clear > 0 && GrassAt(x, y) > .9f)
                    lawn[j * (nx + 1) + i] = clear * Mathf.Lerp(.02f, .05f, Mathf.InverseLerp(.03f, .08f, amp))
                        * Mathf.Sin(x * 1.87f + y * .91f + roll) * Mathf.Cos(y * 1.53f - x * .52f);
            }
            return lawn;
        }

        // 12-13 (QV, review round 11): Tilt normals in the x,-z grid before rebuilding tangents. Preserve UV2 contact stamps on refit. 建议
        void FinishTop(Mesh mesh, float[] lawn)
        {
            mesh.RecalculateNormals();
            if (lawn != null)
            {
                var normals = mesh.normals;
                int stride = nx + 1;
                for (int j = 1; j < ny; ++j) for (int i = 1; i < nx; ++i)
                {
                    int k = j * stride + i;
                    if (lawn[k] == 0) continue;
                    var slope = new Vector3(lawn[k - 1] - lawn[k + 1], 0, lawn[k + stride] - lawn[k - stride]);
                    normals[k] = (normals[k] + slope / (2 * Step)).normalized;
                }
                mesh.normals = normals;
            }
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
        }

        // Some expedition props are assigned *after* enabling terrain. Refit the same mesh, never the walk grid.
        public void ConformToWalk(IslandWalkMap walk)
        {
            if (!top || !walk || walk.Cols != Cols || walk.Rows != Rows) return;
            // 12-13 (QV, review round 11): Expedition reservations are final here. Reapply the same visual-only slopes.
            var lawn = BakeHeights(walk);
            var v = top.vertices;
            for (int i = 0; i < v.Length; ++i) v[i].y = heights[i];
            top.vertices = v; FinishTop(top, lawn);
            BuildStones();
            var t = transform.Find("Top");
            if (t && t.TryGetComponent<MeshCollider>(out var mc)) { mc.sharedMesh = null; mc.sharedMesh = top; }
        }

        // Exact triangle interpolation (including the pond bowl), for grass roots and other surface dressings.
        public float SurfaceHeightAt(float x, float y)
        {
            if (heights == null) return 0;
            x = Mathf.Clamp(x * Sub, 0, nx); y = Mathf.Clamp(y * Sub, 0, ny);
            int i = Mathf.Min((int)x, nx - 1), j = Mathf.Min((int)y, ny - 1), k = j * (nx + 1) + i;
            float u = x - i, v = y - j, a = heights[k], b = heights[k + 1], c = heights[k + nx + 1], d = heights[k + nx + 2];
            return u + v <= 1 ? a + u * (b - a) + v * (c - a) : d + (1 - u) * (c - d) + (1 - v) * (b - d);
        }

        static Mesh NewMesh(string label) => new Mesh { name = label, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
        static void Tri(List<int> tri, int a, int b, int c) { tri.Add(a); tri.Add(b); tri.Add(c); }

        // 12-13 (QV, review round 11): Keep the regular contact grid and collider topology intact.
        Mesh TopMesh(float[] lawn)
        {
            var v = new Vector3[heights.Length]; var uv = new Vector2[v.Length]; var tri = new List<int>();
            for (int j = 0; j <= ny; ++j) for (int i = 0; i <= nx; ++i)
            {
                int k = j * (nx + 1) + i;
                v[k] = new Vector3(i * Step, heights[k], -j * Step); uv[k] = new Vector2(i / (float)nx, 1 - j / (float)ny);
                if (i == nx || j == ny || MaskAt((i + .5f) * Step, (j + .5f) * Step) < .15f) continue;
                Tri(tri, k, k + 1, k + nx + 1); Tri(tri, k + 1, k + nx + 2, k + nx + 1);
            }
            var m = NewMesh("IslandTop"); m.vertices = v; m.uv = uv; m.SetTriangles(tri, 0);
            // 12-13 (QU merge review): LingmuIslandTop reads contact from UV2. Islands without ContactShadow.BakeGround (expeditions) need explicit zeros.
            m.uv2 = new Vector2[v.Length];
            // 12-13 (QV, review round 11): Use the same tangent frame on initial build and after grass placement.
            FinishTop(m, lawn); return m;
        }

        Mesh WaterMesh()
        {
            var v = new List<Vector3>(); var col = new List<Color32>(); var tri = new List<int>();
            var ids = new Dictionary<int, int>();
            int V(int i, int j)
            {
                int k = j * (nx + 1) + i;
                if (ids.TryGetValue(k, out int index)) return index;
                ids[k] = index = v.Count;
                v.Add(new Vector3(i * Step, PondY, -j * Step));
                col.Add(new Color32((byte)(255 * WaterDepthAt(i * Step, j * Step)), 0, 0, 255)); return index;
            }
            for (int j = 0; j < ny; ++j) for (int i = 0; i < nx; ++i)
            {
                if (WaterDepthAt((i + .5f) * Step, (j + .5f) * Step) < .14f) continue;
                int a = V(i, j), b = V(i + 1, j), c = V(i, j + 1), d = V(i + 1, j + 1);
                Tri(tri, a, b, c); Tri(tri, b, d, c);
            }
            var m = NewMesh("PondWater"); m.SetVertices(v); m.SetColors(col); m.SetTriangles(tri, 0);
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        // 12-13 (QU, review round 10): Intersect the ground triangles with the pond plane. Weather owns vertex RGB, so keep signed metres and breakers in UV2. 建议
        internal void BakePondShore(List<Vector2> stones)
        {
            if (!water) return;
            var vertices = water.vertices; var indices = water.triangles;
            var points = new Vector2[vertices.Length]; var depth = new float[vertices.Length];
            for (int i = 0; i < vertices.Length; ++i)
            {
                var v = vertices[i]; points[i] = new Vector2(v.x, -v.z);
                depth[i] = PondY - SurfaceHeightAt(v.x, -v.z);
            }
            Vector2 Crossing(int a, int b) => Vector2.Lerp(points[a], points[b], depth[a] / (depth[a] - depth[b]));
            var bank = new List<(Segment edge, float rank)>();
            float length = 0;
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                bool wa = depth[a] > 0, wb = depth[b] > 0, wc = depth[c] > 0;
                if (wa == wb && wb == wc) continue;
                if (wa == wb) (a, c) = (c, a);
                else if (wa == wc) (a, b) = (b, a);
                var start = Crossing(a, b); var delta = Crossing(a, c) - start;
                float span = delta.magnitude;
                if (span < .0001f) continue;
                // 12-13 (QU, review round 10): Favour stone feet and inlets where both tangent probes land high. Break ties in short wave groups. 建议
                var p = start + delta * .5f; var side = delta * (.62f / span);
                float near = 1;
                foreach (var stone in stones) near = Mathf.Min(near, (p - stone).sqrMagnitude);
                float inlet = .56f - WaterDepthAt(p.x + side.x, p.y + side.y) - WaterDepthAt(p.x - side.x, p.y - side.y);
                float wave = Mathf.Sin(p.x * 3.1f + 1.7f * Mathf.Sin(p.y * 2.3f)) + Mathf.Sin(p.y * 3.9f - p.x * 1.8f);
                float rank = .60f * (1 - Fade(.04f, .64f, near)) + inlet + .16f * wave;
                bank.Add((new Segment { a = start, d = delta, invLen2 = 1 / delta.sqrMagnitude }, rank));
                length += span;
            }
            if (bank.Count == 0) return;
            // 12-13 (QU, review round 10): Budget by actual arc length, not vertex count. Only the nearest edge matters within the shallow strip. 建议
            bank.Sort((a, b) => b.rank.CompareTo(a.rank));
            float left = length * .30f;
            int breaks = 0;
            while (breaks < bank.Count && left > 0) left -= bank[breaks++].edge.d.magnitude;
            // 12-13 (QU, review round 10): Reuse terrain bins. A cell diagonal beyond the shelf covers all vertices interpolating into it. 建议
            // 12-13 (QW, owner feedback): Fit the whole visible shelf plus the interpolation guard on the quarter-metre grid. 建议
            const float width = .48f;
            float reach = width + Step * Mathf.Sqrt(2f);
            var pad = Vector2.one * reach;
            var bins = new List<int>[S.cols * S.rows];
            for (int j = 0; j < bank.Count; ++j)
            {
                var e = bank[j].edge; var end = e.a + e.d;
                Bin(bins, j, Vector2.Min(e.a, end) - pad, Vector2.Max(e.a, end) + pad);
            }
            var shore = new Vector2[points.Length];
            for (int i = 0; i < points.Length; ++i)
            {
                var p = points[i];
                var nearby = bins[Mathf.Min((int)p.y, S.rows - 1) * S.cols + Mathf.Min((int)p.x, S.cols - 1)];
                float best = reach * reach; int nearest = -1;
                if (nearby != null)
                    foreach (int j in nearby)
                    {
                        float sq = bank[j].edge.TowardsAxis(p).sqrMagnitude;
                        if (sq < best) { best = sq; nearest = j; }
                    }
                shore[i] = new Vector2(Mathf.Sign(depth[i]) * Mathf.Sqrt(best), nearest >= 0 && nearest < breaks ? 1 : 0);
            }
            water.uv2 = shore;
            waterMat.SetFloat("_InvShallowWidth", 1f / width);
        }

        // Paw prints that lead to the bowl.
        Mesh HomeCampMesh(HomeIslandLayout layout)
        {
            var vertices = new List<Vector3>(); var uvs = new List<Vector2>(); var triangles = new List<int>();
            var colours = new[] { Ink(0x795039), Ink(0x986540), Ink(0xd4a46c), Ink(0x608d89),
                Ink(0xe8d7ad), Ink(0x76503a), Ink(0xbf8651), Ink(0x937453) };
            campPalette = new Texture2D(colours.Length, 1, TextureFormat.RGBA32, false)
                { name = "Camp pigments", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            campPalette.SetPixels(colours); campPalette.Apply(false, true);

            Vector3 GroundPoint(Vector2 p) => new Vector3(p.x, SurfaceHeightAt(p.x, p.y), -p.y);
            Vector3[] Ring(Vector3 centre, Vector3 a, Vector3 b, int sides)
            {
                var points = new Vector3[sides];
                for (int i = 0; i < sides; ++i)
                {
                    float angle = i * Tau / sides;
                    points[i] = centre + a * Mathf.Cos(angle) + b * Mathf.Sin(angle);
                }
                return points;
            }
            void Face(int pigment, params Vector3[] points)
            {
                int first = vertices.Count;
                var uv = new Vector2((pigment + .5f) / colours.Length, .5f);
                foreach (var p in points) { vertices.Add(p); uvs.Add(uv); }
                for (int i = 2; i < points.Length; ++i) Tri(triangles, first, first + i - 1, first + i);
            }
            void Join(Vector3[] a, Vector3[] b, int pigment)
            {
                for (int i = 0; i < a.Length; ++i)
                {
                    int j = (i + 1) % a.Length;
                    Face(pigment, a[i], a[j], b[j], b[i]);
                }
            }

            var bowl = GroundPoint(IslandShape.HomeBowlCentre(layout));      // the bowl itself and the firewood: tools/kit/camp.py, placed in Build
            var toward = new Vector3(.68f, 0, .73f).normalized;
            var across = Vector3.Cross(Vector3.up, toward);
            for (int step = 0; step < 4; ++step)
            {
                var paw = bowl - toward * (1.16f - step * .26f) + across * (step % 2 == 0 ? -.055f : .055f);
                paw.y = SurfaceHeightAt(paw.x, -paw.z) + .006f;
                Face(7, Ring(paw, across * .057f, -toward * .045f, 8));
                for (int toe = -1; toe <= 1; ++toe)
                {
                    var tip = paw + toward * (.077f - .015f * Mathf.Abs(toe)) + across * (toe * .049f);
                    Face(7, Ring(tip, across * .022f, -toward * .027f, 7));
                }
            }
            var mesh = NewMesh("Tracks to the bowl");
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }

        static readonly Vector2[] Rings =
        {
            // 12-12 (QT, precision round): Roll the same two courses out over the rock and back under the sod. Keep the top contact fixed. 建议
            new Vector2(-.006f,.045f), new Vector2(-.18f,-.20f), new Vector2(-.53f,.045f),
            new Vector2(-1.55f,.16f), new Vector2(-2.95f,.72f), new Vector2(-4.85f,1.8f), new Vector2(-6.9f,3.5f)
        };

        // Only trim the turf apron that extends over empty tiles. The deeper bite is in the rock beneath it.
        void CutDockLip(Vector2 at, Vector2 outward, float size)
        {
            var along = new Vector2(outward.y, -outward.x);
            for (int j = Mathf.Max(0, (int)((at.y - 1.3f) * MaskPerTile)); j < Mathf.Min(mh, (at.y + 1.3f) * MaskPerTile); ++j)
                for (int i = Mathf.Max(0, (int)((at.x - 1.3f) * MaskPerTile)); i < Mathf.Min(mw, (at.x + 1.3f) * MaskPerTile); ++i)
                {
                    // Preserve the bilinear samples of every land tile, including grass candidates at its edge.
                    bool supportsLand = false;
                    for (int y = Mathf.Max(0, j - 1) / MaskPerTile; y <= Mathf.Min(mh - 1, j + 1) / MaskPerTile; ++y)
                        for (int x = Mathf.Max(0, i - 1) / MaskPerTile; x <= Mathf.Min(mw - 1, i + 1) / MaskPerTile; ++x)
                            supportsLand |= S.land(x, y);
                    if (supportsLand) continue;
                    var d = new Vector2((i + .5f) / MaskPerTile, (j + .5f) / MaskPerTile) - at;
                    float bite = 1 - Fade(.06f, .94f * size, Mathf.Abs(Vector2.Dot(d, along)));
                    if (bite <= 0 || Mathf.Abs(Vector2.Dot(d, outward)) > .8f) continue;
                    float cover = 1 - Fade(-.11f, .11f, Vector2.Dot(d, outward) + bite * .44f * size);
                    int k = j * mw + i;
                    mask[k] = Mathf.Min(mask[k], cover);
                }
        }

        Mesh CliffMesh()
        {
            const int stride = 2;
            int w = mw / stride + 2, h = mh / stride + 2;
            float Val(int i, int j)
            {
                int x = (i - 1) * stride, y = (j - 1) * stride;
                return x < 0 || y < 0 || x >= mw || y >= mh ? 0 : mask[y * mw + x];
            }
            Vector2 P(int i, int j) => new Vector2(((i - 1) * stride + .5f) / MaskPerTile, ((j - 1) * stride + .5f) / MaskPerTile);
            Vector2 Cut(Vector2 a, Vector2 b, float va, float vb) => Vector2.Lerp(a, b, Mathf.InverseLerp(va, vb, .5f));
            var centre = new Vector2(S.cols * .5f, S.rows * .5f);
            var verts = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            var segs = new List<(Vector2 p, Vector2 q)>();
            void AddSeg(Vector2 p, Vector2 q)
            {
                var d = q - p; if (d.sqrMagnitude < 1e-9f) return;
                var n = new Vector2(-d.y, d.x).normalized * .09f; var m = (p + q) * .5f;
                if (MaskAt(m.x + n.x, m.y + n.y) < MaskAt(m.x - n.x, m.y - n.y)) { var swap = p; p = q; q = swap; }
                segs.Add((p, q));
            }
            for (int j = 0; j < h - 1; ++j) for (int i = 0; i < w - 1; ++i)
            {
                float a = Val(i, j), b = Val(i + 1, j), c = Val(i + 1, j + 1), d = Val(i, j + 1);
                int code = (a > .5f ? 8 : 0) | (b > .5f ? 4 : 0) | (c > .5f ? 2 : 0) | (d > .5f ? 1 : 0);
                if (code == 0 || code == 15) continue;
                var nw = P(i, j); var ne = P(i + 1, j); var se = P(i + 1, j + 1); var sw = P(i, j + 1);
                var t = Cut(nw, ne, a, b); var r = Cut(ne, se, b, c); var bot = Cut(sw, se, d, c); var l = Cut(nw, sw, a, d);
                switch (code)
                {
                    case 1: case 14: AddSeg(l, bot); break;
                    case 2: case 13: AddSeg(bot, r); break;
                    case 3: case 12: AddSeg(l, r); break;
                    case 4: case 11: AddSeg(t, r); break;
                    case 6: case 9: AddSeg(t, bot); break;
                    case 7: case 8: AddSeg(l, t); break;
                    case 5: AddSeg(l, t); AddSeg(bot, r); break;
                    case 10: AddSeg(l, bot); AddSeg(t, r); break;
                }
            }

            // Stitch Marching-Squares segments into closed loops so U advances by true world arc-length
            // with an integer repeat count per loop (eliminates polar-angle stretching in bays & seams).
            long Key(Vector2 v) => ((long)Mathf.RoundToInt(v.x * 512f) << 32) | (uint)Mathf.RoundToInt(v.y * 512f);
            var byStart = new Dictionary<long, List<int>>(segs.Count);
            for (int i = 0; i < segs.Count; ++i)
            {
                long k = Key(segs[i].p);
                if (!byStart.TryGetValue(k, out var list)) byStart[k] = list = new List<int>(2);
                list.Add(i);
            }
            // 12-12 (QT, precision round): Measure the actual sloping wall in EmitEdge, including the dock notch.
            int dockSegment = -1; float dockT = 0;
            if (S.dock is Vector2 dock)
            {
                float best = float.MaxValue;
                for (int i = 0; i < segs.Count; ++i)
                {
                    var (p, q) = segs[i]; var d = q - p;
                    float t = Mathf.Clamp01(Vector2.Dot(dock - p, d) / d.sqrMagnitude);
                    float dist = (p + t * d - dock).sqrMagnitude;
                    if (dist < best) { best = dist; dockSegment = i; dockT = t; }
                }
            }
            Vector2 notch = default, notchNormal = default;
            float strength = 0;
            // 12-13 (QV, review round 11): All dry land can become walkable, even after harvesting or wading. Raise the outer sod only, beyond the fixed Top seam. 建议
            bool dress = S.home != null || Flush || S.water != null;
            var paths = S.PathSegments();
            var banks = new List<(Vector2 at, Vector2 view)>();
            if (S.water != null && S.dock is Vector2 landing)
                for (int y = 1; y < S.rows; ++y) for (int x = 0; x < S.cols; ++x)
                    if (S.water(x, y) && !S.water(x, y - 1))
                    {
                        // 12-13 (QV, review round 11): Compute each landing sightline once, outside the contour loop. 建议
                        var at = new Vector2(x + .5f, y + .5f);
                        banks.Add((at, (at - landing).normalized));
                    }

            // 12-13 (QV, review round 11): Frame the fence, the shop side of town and the distant shore as seen from landing. Leave paths, bridges and dock notches clear. 建议
            float Rise(Vector2 p)
            {
                // 12-13 (QV, review round 11): Two broad crossing waves leave long quiet stretches between the small rim rolls. 建议
                float wave = .64f * Mathf.Sin(ox + p.x * .68f + p.y * .27f) + .36f * Mathf.Cos(oy + p.y * .81f - p.x * .35f);
                // 12-23 (Claude): only on the far side. Near the lens the same swell slopes away from it and shows as a dark step in the lawn.
                float rise = .18f * Fade(.25f, .84f, wave) * Fade(-.05f, .55f, (centre.y - p.y) / Mathf.Max(.01f, (p - centre).magnitude));
                if (S.home != null)
                {
                    var e = S.home.ExpandRect;
                    // 12-13 (QV, review round 11): The longest unbroken turf shelf is behind the left quarter of the fence. 建议
                    if (p.y < e.y) rise = Mathf.Max(rise, .34f * (1 - Fade(0, 4.6f, Mathf.Abs(p.x - e.x - e.w * .25f))));
                }
                if (Flush && p.y < centre.y)
                    rise = Mathf.Max(rise, .24f * (1 - Fade(0, 3.8f, Mathf.Abs(p.x - centre.x + 4.2f))));
                if (S.dock is Vector2 pier)
                {
                    foreach (var (bank, view) in banks)
                    {
                        var beyond = p - bank;
                        float side = Mathf.Abs(view.x * beyond.y - view.y * beyond.x);
                        rise = Mathf.Max(rise, .40f * Fade(0, 3, Vector2.Dot(view, beyond)) * (1 - Fade(0, 3.6f, side)));
                    }
                    rise *= Fade(5.8f, 7.4f, (p - pier).magnitude);
                }
                return rise * Fade(1.2f, 2.5f, IslandShape.PathClearance(p, paths));
            }

            // 12-13 (QV, review round 11): Reject folds into a concave bay or any land cell. Taper neighbouring spans at either end of a rejected stretch. 建议
            var loop = new List<int>();
            const float Run = 3f;
            float[] Crest()
            {
                int n = loop.Count;
                var lifts = new float[n];
                for (int i = 0; i < n; ++i) lifts[i] = Rise(segs[loop[i]].p);
                for (int i = 0; i < n; ++i)
                {
                    int next = (i + 1) % n;
                    float run = Run * Mathf.Max(lifts[i], lifts[next]);
                    if (run <= 0) continue;
                    var (p, q) = segs[loop[i]];
                    var outP = (p - centre).normalized; var outQ = (q - centre).normalized;
                    bool clear = Vector2.Dot(new Vector2(q.y - p.y, p.x - q.x), outP) > 0;
                    // 12-13 (QV, review round 11): Include the actual inset of the first ring in the full swept footprint.
                    p -= outP * Rings[0].y; q -= outQ * Rings[0].y;
                    var lo = Vector2.Min(Vector2.Min(p, q), Vector2.Min(p + outP * run, q + outQ * run));
                    var hi = Vector2.Max(Vector2.Max(p, q), Vector2.Max(p + outP * run, q + outQ * run));
                    // 12-13 (QV, review round 11): Only query in-range cells, even where the contour reaches the last column. 建议
                    for (int y = Mathf.Max(0, Mathf.FloorToInt(lo.y)); clear && y <= hi.y && y < S.rows; ++y)
                        for (int x = Mathf.Max(0, Mathf.FloorToInt(lo.x)); x <= hi.x && x < S.cols; ++x)
                            if (S.land(x, y)) { clear = false; break; }
                    if (!clear) lifts[i] = lifts[next] = 0;
                }
                // 12-13 (QV, review round 11): Limit the slope per metre, including short diagonal segments. Suppress stubs between close turns. 建议
                float StepUp(int i) => .22f * Vector2.Distance(segs[loop[i]].p, segs[loop[i]].q);
                for (int i = 0; i < 2 * n; ++i)
                {
                    int k = i % n, back = n - 1 - k, prev = (k + n - 1) % n;
                    lifts[k] = Mathf.Min(lifts[k], lifts[prev] + StepUp(prev));
                    lifts[back] = Mathf.Min(lifts[back], lifts[(back + 1) % n] + StepUp(back));
                }
                for (int i = 0; i < n; ++i) lifts[i] *= Fade(.04f, .15f, lifts[i]);
                return lifts;
            }

            // 12-13 (QV, review round 11): Roll up from the original seam, carrying the grass lip and easing back into the unchanged lower cliff. 建议
            Vector3 Wall(Vector2 p, int course, float lift)
            {
                int ring = Mathf.Max(0, course);
                var inward = (centre - p).normalized;
                // 12-12 (QT, precision round): Taper the rock wobble at the fold so it never pokes through the outer roll. 建议
                float wob = ring == 0 ? 0 : .14f * Mathf.Sin(p.x * 1.3f + ring) + .09f * Mathf.Sin(p.y * 1.7f - ring);
                if (ring <= 2) wob *= .22f;
                // 12-25 (Claude): seen from the pier the corners of the coast were ruled lines, four metres long. The lower courses now sit back by up to 90 cm, each its own way. 建议
                else if (!ReferencePaint) wob += (ring == 3 ? .3f : .9f) * Mathf.Clamp01(Mathf.PerlinNoise(p.x * .8f + ring * 7.3f, p.y * .8f + ring * 3.1f));
                var q = p + inward * (Rings[ring].y + wob);
                if (strength > 0 && (p - notch).sqrMagnitude < 1.45f)
                {
                    if (ring == 0 && MaskAt(p.x, p.y) < .49f)
                    {
                        float lo = 0, hi = .54f * strength;
                        for (int k = 0; k < 6; ++k)
                        {
                            float mid = (lo + hi) * .5f; var probe = p - mid * notchNormal;
                            if (MaskAt(probe.x, probe.y) < .5f) lo = mid; else hi = mid;
                        }
                        q -= notchNormal * hi;
                    }
                    else if (ring > 0)
                    {
                        float weight = (1 - Fade(.06f, 1.19f, (p - notch).magnitude)) * strength;
                        float inset = ring == 1 ? .34f : ring == 2 ? .77f : ring == 3 ? 1.02f : ring == 4 ? .45f : 0;
                        q -= notchNormal * (inset * weight);
                    }
                }
                // 12-12 (QT, precision round): Dip the soft shoulder a few centimetres without moving the ground or the dock cut. 建议
                float drop = ring == 1 || ring == 2 ? .036f * Mathf.Sin(p.x * 1.7f + p.y * 1.1f) : 0;
                // 12-13 (QV, review round 11): The first new course stays at the original contact. No Top vertices or collider values change. 建议
                float t = course <= 0 ? 1 + course / 3f : ring == 1 ? 1 : ring == 2 ? .56f : 0;
                q -= inward * (Run * lift * t);
                return new Vector3(q.x, Rings[ring].x + drop + lift * Fade(0, 1, t), -q.y);
            }
            // 12-23 (Claude): the raised sod beyond the lawn's seam wore the flat green of the cliff's swatch and cut through the lawn in a row of pale
            // triangles. It is a strip of its own now, in the lawn's material: the same drawing in world space, its zone taken from just inside the seam.
            var sod = new List<Vector3>(); var sodZone = new List<Vector2>(); var sodTri = new List<int>();
            void EmitSod(Vector2 p, Vector2 q, float hp, float hq)
            {
                var d = q - p; var inside = new Vector2(-d.y, d.x).normalized * .24f;
                Vector2 Zone(Vector2 s) => new Vector2((s.x + inside.x) / S.cols, 1 - (s.y + inside.y) / S.rows);
                for (int k = -3; k <= 0; ++k)
                {
                    int b = sod.Count - 2;
                    sod.Add(Wall(p, k, hp)); sod.Add(Wall(q, k, hq)); sodZone.Add(Zone(p)); sodZone.Add(Zone(q));
                    if (k == -3) continue;
                    if (hp > 0) Tri(sodTri, b, b + 2, b + 1);
                    if (hq > 0) Tri(sodTri, b + 1, b + 2, b + 3);
                }
            }
            var wall = new List<int>();   // the ring strips (not the outcrops and roots), for the shared normals below
            // 12-13 (QV, review round 11): Spend three strips only on raised spans. Keep the crest in the grass portion of the existing cliff swatch. 建议
            void EmitEdge(Vector2 p, Vector2 q, float u0, float u1, float hp, float hq)
            {
                int first = hp > 0 || hq > 0 ? -3 : 0;
                if (first < 0 && !ReferencePaint) { EmitSod(p, q, hp, hq); first = 0; }
                for (int k = first; k < Rings.Length; ++k)
                {
                    // At docked islands the deep, cloud-covered slope uses one strip for its last two courses.
                    if (k == 5 && dockSegment >= 0 && ReferencePaint) continue;
                    int b = verts.Count - 2;
                    wall.Add(verts.Count); wall.Add(verts.Count + 1);
                    // 12-13 (QV, review round 11): Both sides agree on V at shared ends. Skip collapsed triangles at the foot of a slope. 建议
                    verts.Add(Wall(p, k, hp)); verts.Add(Wall(q, k, hq));
                    uv.Add(new Vector2(u0, k <= 0 ? hp * (k + 3) * .12f : uv[b].y + Vector3.Distance(verts[b], verts[b + 2])));
                    uv.Add(new Vector2(u1, k <= 0 ? hq * (k + 3) * .12f : uv[b + 1].y + Vector3.Distance(verts[b + 1], verts[b + 3])));
                    if (k == first) continue;
                    if (k > 0 || hp > 0) Tri(tri, b, b + 2, b + 1);
                    if (k > 0 || hq > 0) Tri(tri, b + 1, b + 2, b + 3);
                }
            }

            // 12-13 (QV, review round 11): Reuse the loop that supplies the crest samples.
            var used = new bool[segs.Count]; rims.Clear();
            for (int start = 0; start < segs.Count; ++start)
            {
                if (used[start]) continue;
                loop.Clear();
                int cur = start;
                float totalLen = 0, dockArc = -1;
                while (cur >= 0 && !used[cur])
                {
                    used[cur] = true; loop.Add(cur);
                    float length = Vector2.Distance(segs[cur].p, segs[cur].q);
                    if (cur == dockSegment) dockArc = totalLen + dockT * length;
                    totalLen += length;
                    int next = -1;
                    if (byStart.TryGetValue(Key(segs[cur].q), out var cands))
                        foreach (int idx in cands) if (!used[idx]) { next = idx; break; }
                    cur = next;
                }
                strength = 0;
                if (dockArc >= 0 && totalLen > 8f)
                {
                    // Follow the same continuous shoreline as the dock, including concave expedition bays.
                    (Vector2 p, Vector2 outward) Bank(float offset)
                    {
                        float left = Mathf.Repeat(dockArc + offset, totalLen);
                        foreach (int idx in loop)
                        {
                            var (p, q) = segs[idx]; var delta = q - p; float length = delta.magnitude;
                            if (left > length) { left -= length; continue; }
                            var at = p + delta * (left / length);
                            var n = new Vector2(MaskAt(at.x - .16f, at.y) - MaskAt(at.x + .16f, at.y),
                                MaskAt(at.x, at.y - .16f) - MaskAt(at.x, at.y + .16f));
                            return (at, n.sqrMagnitude > .01f ? n.normalized : new Vector2(delta.y, -delta.x) / length);
                        }
                        var first = segs[loop[0]];
                        return (first.p, new Vector2(first.q.y - first.p.y, first.p.x - first.q.x).normalized);
                    }
                    bool home = S.home != null;
                    strength = home ? 1f : .64f;
                    (notch, notchNormal) = Bank(home ? 1.85f : 3.05f);
                    // 12-23: the two smooth shelves beside the dock are gone, TurfRim sets faceted slabs all along the wall
                    // 12-07 night (Antigravity round 4: "a bent brown stick juts from the cliff left of the expedition dock"; the
                    // round before: "a dark spike under the dock"): the roots arc out over the rim and hang in the air (the
                    // cliff tapers in below them), so against the cloud sea they read as broken sticks.
                    // 12-08 (QM): home's three went too. Both reviewers flagged "a dark spike / brown sliver" beside the home dock
                    // in rounds 5-7; an A/B render with the dock hidden showed it was the root at the rim (StoneKit.CliffRoot).
                    CutDockLip(notch, notchNormal, strength);
                }
                float repeats = Mathf.Max(1, Mathf.RoundToInt(totalLen / 4.3f));
                float scale = totalLen > 1e-4f ? repeats / totalLen : 1f / 4.3f;
                // 12-13 (QV, review round 11): Keep the arena on its original courses and share each crest height across both adjacent strips. 建议
                var crest = dress ? Crest() : null; var rim = new List<TurfRim.Edge>(loop.Count); rims.Add(rim);
                float arc = 0;
                for (int i = 0; i < loop.Count; ++i)
                {
                    var (p, q) = segs[loop[i]];
                    float len = Vector2.Distance(p, q), rise = crest?[i] ?? 0, open = Fade(.05f, .55f, IslandShape.PathClearance(p, paths));
                    if (S.dock is Vector2 berth) open = Mathf.Min(open, Fade(.95f, 1.7f, (p - berth).magnitude));
                    rim.Add(new TurfRim.Edge { lawn = Wall(p, 0, rise), bulge = Wall(p, 1, rise), open = open, rise = rise });
                    EmitEdge(p, q, arc * scale, (arc + len) * scale, crest?[i] ?? 0, crest?[(i + 1) % loop.Count] ?? 0);
                    arc += len;
                }
            }
            var mesh = NewMesh("IslandCliff"); mesh.SetVertices(verts); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            // 12-08 (QI, GPT round 5 #7 + Antigravity #3: "the rim looks extruded; hard triangular facets"): every outline
            // segment emits its own strip, so each marching-squares turn (45 degree steps every ~25 cm) shaded as a separate
            // flat face all the way down. Average the strips' normals where their corners meet: the lip and the rock read as
            // one rounded surface; the silhouette and UVs are unchanged.
            var normals = mesh.normals;
            var shared = new Dictionary<Vector3Int, Vector3>(wall.Count);
            Vector3Int At(Vector3 v) => new Vector3Int(Mathf.RoundToInt(v.x * 400), Mathf.RoundToInt(v.y * 400), Mathf.RoundToInt(v.z * 400));
            foreach (int i in wall) { var key = At(verts[i]); shared[key] = (shared.TryGetValue(key, out var sum) ? sum : Vector3.zero) + normals[i]; }
            foreach (int i in wall) normals[i] = shared[At(verts[i])].normalized;
            mesh.normals = normals;
            bank = null;
            if (sod.Count > 0)
            {
                bank = NewMesh("IslandBank"); bank.SetVertices(sod); bank.SetUVs(0, sodZone); bank.uv2 = new Vector2[sod.Count]; bank.SetTriangles(sodTri, 0); bank.RecalculateNormals();
                // the seam lies flat like the lawn it continues; beyond it neighbouring strips share their normals
                var lean = bank.normals; var frame = new Vector4[lean.Length]; shared.Clear();
                for (int i = 0; i < lean.Length; ++i) { var key = At(sod[i]); shared[key] = (shared.TryGetValue(key, out var sum) ? sum : Vector3.zero) + lean[i]; }
                for (int i = 0; i < lean.Length; ++i) { lean[i] = i % 8 < 2 || shared[At(sod[i])].sqrMagnitude < 1e-6f ? Vector3.up : shared[At(sod[i])].normalized; frame[i] = new Vector4(1, 0, 0, -1); }
                bank.normals = lean; bank.tangents = frame; bank.RecalculateBounds();
            }
            mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;
        }
    }
}
