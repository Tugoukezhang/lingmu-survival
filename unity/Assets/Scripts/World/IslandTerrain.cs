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
        // Geometry reservations, not navigation obstacles.
        public List<RectInt> levelGround = new List<RectInt>();

        public static IslandShape Home(HomeIslandLayout L)
        {
            var f = L.FarmRect;
            var c = L.CottageRect;
            var e = L.ExpandRect;
            var s = new IslandShape
            {
                cols = HomeIslandLayout.Cols, rows = HomeIslandLayout.Rows, seed = L.Seed,
                land = (x, y) => L.IsLand(x, y), field = new RectInt(f.x, f.y, f.w, f.h),
                meadow = new Vector2(L.Meadow.x, L.Meadow.y)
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

        public float PathClearance(Vector2 p)
        {
            float best = float.MaxValue;
            foreach (var (a, b, w) in PathSegments())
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

        const int MaskPerTile = 8, PixPerTile = 32, Sub = 4;
        const float Step = 1f / Sub, Tau = 2 * Mathf.PI;
        float[] mask, depths, heights;
        int mw, mh, dw, dh, nx, ny, gw, gh;
        byte[] grassMap, vergeMap;
        bool[] pathFlat;
        float ox, oy;

        Texture2D ground, cliffTex, detailMask;
        Mesh top, cliff, water;
        Material topMat, cliffMat, waterMat;

        public int Cols => S?.cols ?? 0;
        public int Rows => S?.rows ?? 0;
        public Vector2? Meadow => S?.meadow;
        public Texture2D Ground => ground;

        static Color Ink(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
        static float Fade(float a, float b, float x)
        {
            float t = Mathf.InverseLerp(a, b, x);
            return t * t * (3 - 2 * t);
        }
        static float Hash(int x, int y, int salt)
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
            Drop(ground); Drop(detailMask); if (!cliffShared) Drop(cliffTex);
            Drop(top); Drop(cliff); Drop(water); Drop(topMat); Drop(cliffMat); Drop(waterMat);
            Drop(stoneMesh); Drop(stoneMat); stoneMesh = null; stoneMat = null;
            ground = detailMask = cliffTex = null; top = cliff = water = null;
            topMat = cliffMat = waterMat = null;
            grassMap = vergeMap = null; depths = mask = heights = null; pathFlat = null;
        }

        public void Build()
        {
            Release();
            S = shape ?? (preset == "town" ? Lingmu.Game.TownArea.Shape() : IslandShape.Home(HomeIslandLayout.Generate(seed)));
            ox = (S.seed & 1023) * .337f; oy = ((S.seed >> 5) & 1023) * .231f;
            BuildMask(); BuildDepths();
            ground = PaintGround();
            BakeHeights(GetComponent<IslandWalkMap>());
            top = TopMesh(); cliffTex = CliffTexture(); cliff = CliffMesh();
            BuildStones();

            Material Clone(string key)
            {
                var tpl = Resources.Load<Material>("Materials/" + key);
                var m = tpl ? new Material(tpl) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.name = key; m.hideFlags = HideFlags.DontSave; return m;
            }
            topMat = Clone("IslandTop");
            topMat.SetColor("_BaseColor", Color.white); topMat.SetTexture("_BaseMap", ground);
            topMat.SetFloat("_Smoothness", .09f); topMat.SetFloat("_AlphaClip", 1);
            topMat.SetFloat("_Cutoff", .5f); topMat.EnableKeyword("_ALPHATEST_ON");
            topMat.SetOverrideTag("RenderType", "TransparentCutout"); topMat.renderQueue = 2450;
            topMat.SetTexture("_DetailMask", detailMask);
            topMat.SetTextureScale("_DetailAlbedoMap", new Vector2(S.cols * 1.4f, S.rows * 1.4f));
            if (topMat.HasProperty("_DetailAlbedoMapScale")) topMat.SetFloat("_DetailAlbedoMapScale", .42f);
            cliffMat = Clone("IslandCliff"); cliffMat.SetTexture("_BaseMap", cliffTex);
            cliffMat.SetFloat("_Smoothness", .08f); cliffMat.SetFloat("_Cull", (float)CullMode.Off);
            Show("Top", top, topMat); Show("Cliff", cliff, cliffMat);
            var wt = Resources.Load<Material>("Materials/Water");
            if (S.water != null && wt)
            {
                waterMat = new Material(wt) { name = "Water", hideFlags = HideFlags.DontSave };
                water = WaterMesh(); Show("Water", water, waterMat);
            }
            else
            {
                var old = transform.Find("Water");
                if (old) { old.name = "retired water"; old.gameObject.SetActive(false); Drop(old.gameObject); }
            }
        }

        void Show(string label, Mesh mesh, Material mat)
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
            if (S.water == null) return;
            var wet = new bool[S.cols * S.rows];
            for (int y = 0; y < S.rows; ++y) for (int x = 0; x < S.cols; ++x) wet[y * S.cols + x] = S.water(x, y);
            dw = S.cols * MaskPerTile + 1; dh = S.rows * MaskPerTile + 1;
            depths = new float[dw * dh];
            for (int j = 0; j < dh; ++j) for (int i = 0; i < dw; ++i)
            {
                float x = i / (float)MaskPerTile, y = j / (float)MaskPerTile;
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
        public float WaterDepthAt(float tx, float ty) => depths == null ? 0 : Sample(depths, dw, dh, tx * MaskPerTile, ty * MaskPerTile);

        struct Segment
        {
            public Vector2 a, d; public float invLen2, half;
            public float Distance(Vector2 p)
            {
                var v = p - a;
                return (v - d * Mathf.Clamp01(Vector2.Dot(v, d) * invLen2)).magnitude - half;
            }
        }
        struct Slab
        {
            public Vector2 p, axis; public float length, width, skew, tone;
            // outline in (u, v) slab space, the same shape the ground seat is painted from
            // 11-28 owner: the path stones looked "像痘一样" (pale round bumps). Now a flagstone: a rounded polygon of 5-7
            // corners (70 % polygon, 30 % circle), laid flush with the ground.
            public float Radius(float ang)
            {
                int n = 5 + (int)(tone * 2.99f); float seg = Mathf.PI * 2 / n;
                float a = Mathf.Repeat(ang + skew * 4f, seg) - seg * .5f;
                float poly = Mathf.Cos(seg * .5f) / Mathf.Cos(a);
                return Mathf.Lerp(1, poly, .7f) * (1 + .03f * Mathf.Sin(ang * 3 + tone * 6.2f));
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
            slabs.Clear();
            var rnd = new System.Random(S.seed ^ 16457);
            float R() => (float)rnd.NextDouble();
            var placed = new List<Vector2>();
            foreach (var (a, b, bend, w) in S.curves)
            {
                int n = w < 0 ? 1 : 14;
                float width = Mathf.Abs(w), arc = 0, next = .25f + R() * .48f;
                var prev = a;
                for (int i = 1; i <= n; ++i)
                {
                    var p = IslandShape.OnCurve(a, b, w < 0 ? 0 : bend, i / (float)n);
                    var d = p - prev;
                    float len = d.magnitude;
                    if (len < .0001f) continue;
                    var seg = new Segment { a = prev, d = d, invLen2 = 1 / d.sqrMagnitude, half = width / 2 };
                    var pad = Vector2.one * (seg.half + .85f);
                    Bin(roads, seg, Vector2.Min(p, prev) - pad, Vector2.Max(p, prev) + pad);
                    var forward = d / len; var side = new Vector2(-forward.y, forward.x);
                    while (next <= arc + len)
                    {
                        float lane = width >= .75f ? ((placed.Count & 1) == 0 ? -.22f : .22f) * width : 0;
                        var cp = prev + forward * (next - arc) + side * (lane + (R() - .5f) * Mathf.Min(.12f, width * .14f));
                        bool clear = width < 2.5f && !(preset == "town" && (cp - new Vector2(S.cols * .5f, S.rows * .5f)).magnitude < 4.3f);   // no slabs on the paved plaza
                        for (int k = 0; clear && k < placed.Count; ++k) clear = (placed[k] - cp).sqrMagnitude > .16f;
                        if (clear)
                        {
                            var stone = new Slab
                            {
                                p = cp, axis = (forward + side * ((R() - .5f) * 1.15f)).normalized,
                                length = .2f + .07f * R(), width = Mathf.Clamp(width * (width >= .75f ? .2f : .3f) + R() * .05f, .16f, .26f),
                                tone = R(), skew = (R() - .5f) * .52f
                            };
                            Bin(stones, stone, cp - Vector2.one * .48f, cp + Vector2.one * .48f);
                            placed.Add(cp); slabs.Add(stone);
                        }
                        next += (width >= .75f ? .3f : .52f) + R() * .14f + (R() < .1f ? .3f : 0);
                    }
                    arc += len; prev = p;
                }
            }
            for (int i = 0; i < roads.Length; ++i)
            {
                if (roads[i] == null) continue;
                var p = new Vector2(i % S.cols + .5f, i / S.cols + .5f);
                foreach (var seg in roads[i]) if (seg.Distance(p) < .8f) { pathFlat[i] = true; break; }
            }
        }

        static readonly Color Sage = Ink(0x3e733a), Grass = Ink(0x5e9b40), Sun = Ink(0x8ec449),
            Pollen = Ink(0xc0d95d), Fresh = Ink(0x81be68), Loam = Ink(0xb39b60), Path = Ink(0xe5bc86),
            Slate = Ink(0xaaaFA4), CreamStone = Ink(0xead7b8), Glint = Ink(0xffedcd),
            PathDeep = Ink(0xcd9c68), PathRim = Ink(0xa57b52);

        // The stepping stones themselves are real low slabs (BuildStones); the ground only gets the seat they sit in:
        // a darker, damp-looking ring of packed soil hugging the outline, so each stone reads as bedded in the path.
        static Color StoneSeat(Color under, Slab s, Vector2 p, out float coverage)
        {
            var d = p - s.p;
            float u = Vector2.Dot(d, s.axis) / s.length;
            float v = (d.y * s.axis.x - d.x * s.axis.y) / s.width;
            u += s.skew * v * v;
            float r = Mathf.Sqrt(u * u + v * v) / s.Radius(Mathf.Atan2(v, u));
            coverage = 1 - Fade(.98f, 1.04f, r);
            float seat = 1 - Fade(.96f, 1.12f, r);
            if (seat <= 0) return under;
            return Color.Lerp(under, Ink(0xa27e58), seat * .38f);
        }

        Mesh stoneMesh; Material stoneMat; static Texture2D speckle;

        // pale, slightly cool flagstone with soft mottling and a few darker flecks - reads clearly on the warm path
        static Texture2D StoneSpeckle()
        {
            if (speckle) return speckle;
            const int n = 128; var px = new Color32[n * n];
            // 11-28: warm grey-beige close to the path's dirt so the slabs read as paving, not white pebbles (the stone
            // material ignores vertex colours, so the colour lives here)
            var light = Ink(0xcdbfa9); var mid = Ink(0xa99b86); var dark = Ink(0x7d705f);
            for (int j = 0; j < n; ++j) for (int i = 0; i < n; ++i)
            {
                float u = i / (float)n, v = j / (float)n;
                float blot = Mathf.PerlinNoise(u * 4 + 3.1f, v * 4 + 7.7f), fine = Mathf.PerlinNoise(u * 19 + 1, v * 19 + 5);
                var c = Color.Lerp(mid, light, Fade(.25f, .8f, blot)) * (.92f + .12f * fine);
                if (Hash(i, j, 71) > .985f) c = Color.Lerp(c, dark, .6f);
                c.a = 1; px[j * n + i] = c;
            }
            speckle = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "StoneSpeckle", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            speckle.SetPixels32(px); speckle.Apply(true); return speckle;
        }

        // One mesh for every stepping stone on the island: a slightly domed top with a rounded bevel and a skirt that
        // sinks into the ground. UVs sit in the bare-stone half of Art/Stone/stone.png (the moss half is for boulders).
        void BuildStones()
        {
            Drop(stoneMesh); stoneMesh = null;
            var old = transform.Find("Stepping stones");
            if (slabs.Count == 0 || heights == null) { if (old) old.gameObject.SetActive(false); return; }
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            const int N = 16;
            foreach (var s in slabs)
            {
                var perp = new Vector2(-s.axis.y, s.axis.x);
                float baseY = SurfaceHeightAt(s.p.x, s.p.y);
                float lift = .010f + .006f * s.tone;
                Vector3 At(float ang, float scale, float y)
                {
                    float rr = s.Radius(ang) * scale, cu = Mathf.Cos(ang) * rr, cv = Mathf.Sin(ang) * rr;
                    cu -= s.skew * cv * cv;
                    var q = s.p + s.axis * (cu * s.length) + perp * (cv * s.width);
                    return new Vector3(q.x, baseY + y, -q.y);
                }
                Vector2 Uv(Vector3 w) => new Vector2(w.x * 1.3f + s.tone * 3.1f, w.z * 1.3f + s.skew * 2.3f);
                var tint = Color.Lerp(new Color(.70f, .66f, .60f), new Color(.86f, .81f, .73f), s.tone);
                int centre = v.Count;
                var c0 = At(0, 0, lift + .007f); v.Add(c0); uv.Add(Uv(c0)); col.Add(tint);
                // rings: top (0.78), bevel shoulder (0.94), edge (1.0), sunk skirt (1.05)
                float[] scale = { .86f, .97f, 1f, 1.03f }, height = { lift + .002f, lift - .002f, lift - .007f, -.02f };
                int first = v.Count;
                for (int ring = 0; ring < scale.Length; ++ring)
                    for (int i = 0; i < N; ++i)
                    {
                        var w = At(i * Tau / N, scale[ring], height[ring]);
                        v.Add(w); uv.Add(Uv(w)); col.Add(ring >= 2 ? tint * .82f : tint);
                    }
                // the tile -> world flip (z = -y) mirrors the outline, so the fan runs the other way round to face up
                for (int i = 0; i < N; ++i) Tri(tri, centre, first + i, first + (i + 1) % N);
                for (int ring = 0; ring < scale.Length - 1; ++ring)
                    for (int i = 0; i < N; ++i)
                    {
                        int a = first + ring * N + i, b = first + ring * N + (i + 1) % N;
                        Tri(tri, a, b + N, b); Tri(tri, a, a + N, b + N);
                    }
            }
            stoneMesh = NewMesh("Stepping stones");
            stoneMesh.SetVertices(v); stoneMesh.SetUVs(0, uv); stoneMesh.SetColors(col); stoneMesh.SetTriangles(tri, 0);
            stoneMesh.RecalculateNormals(); stoneMesh.RecalculateBounds();
            if (!stoneMat)
            {
                var tpl = Resources.Load<Material>("Materials/Stone");
                stoneMat = tpl ? new Material(tpl) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                stoneMat.name = "Stepping stone"; stoneMat.hideFlags = HideFlags.DontSave;
                stoneMat.SetTexture("_BaseMap", StoneSpeckle());
                stoneMat.SetColor("_BaseColor", Color.white);
                if (stoneMat.HasProperty("_Smoothness")) stoneMat.SetFloat("_Smoothness", .12f);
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

        Color Plaza(Vector2 q, float r, float noise)
        {
            // Reserve the last course for a narrow dressed kerb. Joints have a width in metres, not in UV.
            float rr = r + (noise - .5f) * .017f;
            if (rr < .62f) return Color.Lerp(CreamStone, Ink(0xd9b78c), noise);
            int ring = Mathf.Clamp(Mathf.FloorToInt((rr - .62f) / .46f), 0, 6);
            float inner = .62f + ring * .46f, outer = ring == 6 ? 3.60f : inner + .46f;
            int n = Mathf.RoundToInt(Tau * (inner + outer) * .5f / (ring == 6 ? .48f : .67f));
            float sector = Mathf.Repeat(Mathf.Atan2(q.y, q.x) / Tau + Hash(ring, 31, S.seed), 1) * n;
            int id = Mathf.Min(n - 1, (int)sector);
            float f = sector - id, arc = Tau * rr / n;
            float joint = Mathf.Min(Mathf.Min(rr - inner, outer - rr), Mathf.Min(f, 1 - f) * arc);
            float tint = Hash(id, ring, S.seed);
            var face = Color.Lerp(Ink(0xc5b6a2), Ink(0xead5b2), tint);
            if (ring == 6 || ring == 1) face = Color.Lerp(face, Ink(0xdab488), .32f);
            if (tint < .21f) face = Color.Lerp(face, Ink(0xc7b4a9), .48f);
            face *= .956f + noise * .089f;
            face = Color.Lerp(face, Glint, .38f * (1 - Fade(.028f, .064f, joint)) * (.45f + .55f * f));
            return Color.Lerp(Ink(0xb3a28c), face, Fade(.002f, .032f, joint));
        }

        static float RectDistance(Vector2 p, RectInt r)
        {
            var q = new Vector2(Mathf.Abs(p.x - r.x - r.width * .5f) - r.width * .5f,
                Mathf.Abs(p.y - r.y - r.height * .5f) - r.height * .5f);
            return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0);
        }

        Texture2D PaintGround()
        {
            gw = S.cols * PixPerTile; gh = S.rows * PixPerTile;
            var px = new Color32[gw * gh]; var detail = new byte[px.Length];
            grassMap = new byte[px.Length]; vergeMap = new byte[px.Length];
            var roads = new List<Segment>[S.cols * S.rows]; var stones = new List<Slab>[roads.Length];
            PreparePaths(roads, stones);
            var centre = new Vector2(S.cols * .5f, S.rows * .5f);
            bool town = preset == "town";
            var drySoil = Ink(0xb58052); var moistSoil = Ink(0x93613f);
            var sand = Ink(0xe5d29c); var aqua = Ink(0x81cbd0); var deep = Ink(0x509ab8);
            for (int j = 0; j < gh; ++j)
            {
                float y = (gh - j - .5f) / PixPerTile;
                for (int i = 0; i < gw; ++i)
                {
                    float x = (i + .5f) / PixPerTile, alpha = MaskAt(x, y);
                    int k = j * gw + i;
                    if (alpha < .001f) { var empty = Sun; empty.a = 0; px[k] = empty; continue; }
                    var p = new Vector2(x, y);
                    float big = Mathf.PerlinNoise(ox + .133f * x, oy + .133f * y);
                    float mid = Mathf.PerlinNoise(ox + 17 + .49f * x, oy + .37f * y);
                    float stroke = Mathf.PerlinNoise(x * 1.65f + .42f * y + ox, y * .91f + 37);
                    float fine = Mathf.PerlinNoise(31 + x * 5.1f, 17 + y * 4.5f);
                    float sun = Fade(.26f, .72f, big * .66f + mid * .34f);
                    var c = Color.Lerp(Sage, Grass, .50f + .50f * Fade(.25f, .6f, mid));
                    c = Color.Lerp(c, Sun, .20f + sun * .78f);
                    c = Color.Lerp(c, Fresh, .22f * Fade(.55f, .77f, stroke) * (1 - sun));
                    float gold = .50f * Fade(.55f, .78f, mid * .76f + stroke * .24f);
                    if (S.meadow is Vector2 m)
                    {
                        float mx = (x - m.x - .5f) / 3.8f, my = (y - m.y - .5f) / 2.6f;
                        gold += .42f * (1 - Fade(.05f, 1, mx * mx + my * my));
                    }
                    c = Color.Lerp(c, Pollen, gold) * (.972f + fine * .055f);
                    float g = 1, det = .8f, verge = 0;
                    int bin = (int)y * S.cols + (int)x;
                    float d = 99;
                    if (roads[bin] != null)
                    {
                        foreach (var seg in roads[bin]) d = Mathf.Min(d, seg.Distance(p));
                        // ~10 cm crumbs on top of the broad wander, so the edge is ragged but crisp (owner: the old
                        // 20 cm olive blend read as a pale glow round every path)
                        float crumb = Mathf.PerlinNoise(x * 9.3f + 5, y * 9.1f + 11);
                        d += (stroke - .5f) * .16f + (fine - .5f) * .07f + (crumb - .5f) * .06f;
                        // trampled verge: the grass right outside the dirt is a touch darker and drier, not lighter
                        c = Color.Lerp(c, Color.Lerp(c, Loam, .45f) * .92f, .5f * (1 - Fade(0f, .15f, d)));
                        // packed dirt, mottled, with a darker compacted rim just inside the edge
                        float mott = Mathf.PerlinNoise(x * 2.3f + 41, y * 2.1f + 7);
                        var dirt = Color.Lerp(Path, PathDeep, .5f * Fade(.38f, .78f, mott)) * (.95f + fine * .08f + (crumb - .5f) * .07f);
                        float inside = 1 - Fade(-.05f, .02f, d);
                        c = Color.Lerp(c, dirt, inside);
                        c = Color.Lerp(c, PathRim, .34f * (1 - Fade(0f, .075f, Mathf.Abs(d + .05f))) * inside);
                        if (inside > .5f)
                        {
                            // grit: a few small pebbles per square metre, each with a darker lower lip
                            float gu = x * 6.5f, gv = y * 6.5f; int ga = Mathf.FloorToInt(gu), gb = Mathf.FloorToInt(gv);
                            float gh0 = Hash(ga, gb, S.seed + 7);
                            if (gh0 > .58f)
                            {
                                float px0 = ga + .25f + .5f * Hash(gb, ga, 3), py0 = gb + .25f + .5f * Hash(ga + 9, gb, 5);
                                float rr = Mathf.Sqrt((gu - px0) * (gu - px0) + (gv - py0) * (gv - py0)) / (.16f + .12f * gh0);
                                if (rr < 1.3f)
                                {
                                    c = Color.Lerp(c, PathRim, (1 - Fade(.85f, 1.3f, rr)) * .45f * Mathf.Clamp01((py0 - gv) * 8 + .5f));
                                    c = Color.Lerp(c, Color.Lerp(Slate, CreamStone, Hash(ga, gb, 11)), 1 - Fade(.7f, 1f, rr));
                                }
                            }
                        }
                        g = Fade(.015f, .17f, d);
                        det = Mathf.Lerp(.18f, det, g);
                        verge = Fade(.01f, .18f, d) * (1 - Fade(.30f, .64f, d));
                    }
                    if (stones[bin] != null)
                        foreach (var s in stones[bin])
                        {
                            c = StoneSeat(c, s, p, out float coverage);
                            g *= 1 - coverage; det *= 1 - coverage * .92f;
                        }
                    if (town)
                    {
                        var q = p - centre; float r = q.magnitude;
                        if (r < 3.96f)
                        {
                            float a = 1 - Fade(3.57f, 3.63f, r);
                            if (a > 0) c = Color.Lerp(c, Plaza(q, r, fine), a);
                            det *= 1 - a * .96f; g *= 1 - a;
                            verge = Mathf.Max(verge, Fade(3.60f, 3.70f, r) * (1 - Fade(3.77f, 3.96f, r)));
                        }
                    }
                    if (S.field is RectInt field)
                    {
                        float fd = RectDistance(p, field);
                        if (fd < .28f)
                        {
                            float mix = 1 - Fade(-.06f, .28f, fd + (fine - .5f) * .038f);
                            float ridge = .5f + .5f * Mathf.Cos(Tau * (y + .037f * (stroke - .5f)));
                            var soil = Color.Lerp(moistSoil, drySoil, .15f + .70f * ridge) * (.94f + .12f * fine);
                            c = Color.Lerp(c, soil, mix);
                            if (fd > -.065f)
                            {
                                float u = x * 5.5f, v = y * 5.5f;
                                int a = (int)u, b = (int)v;
                                float h = Hash(a, b, S.seed);
                                float dx = (u - a - .34f - .32f * h) / (.17f + .12f * h);
                                float dy = (v - b - .34f - .32f * Hash(b, a, 19)) / (.12f + .10f * h);
                                float peb = (1 - Fade(.55f, 1, dx * dx + dy * dy)) * (1 - Fade(.19f, .28f, fd));
                                c = Color.Lerp(c, Color.Lerp(Slate, CreamStone, h), peb * .86f);
                            }
                            g *= Fade(.11f, .28f, fd); det = Mathf.Lerp(det, .19f, mix);
                        }
                    }
                    if (depths != null)
                    {
                        float wd = WaterDepthAt(x, y);
                        if (wd > .01f)
                        {
                            c = Color.Lerp(c, sand * (.96f + .07f * fine), Fade(.015f, .30f, wd));
                            c = Color.Lerp(c, Color.Lerp(aqua, deep, Fade(.43f, .98f, wd)), Fade(.30f, .5f, wd));
                            // The water plane intersects the bowl near depth .45. Keep the lace on the visible side.
                            float line = wd + (stroke - .5f) * .044f;
                            float lace = 1 - Fade(.005f, .024f, Mathf.Abs(line - .416f));
                            float fleck = 1 - Fade(.003f, .016f, Mathf.Abs(line - .364f));
                            c = Color.Lerp(c, Ink(0xf4f5d7), lace * (.47f + .41f * mid) + fleck * .34f * Fade(.42f, .7f, fine));
                            g *= 1 - Fade(.03f, .22f, wd); det *= 1 - Fade(.08f, .36f, wd);
                        }
                    }
                    c.a = alpha; px[k] = c;
                    detail[k] = (byte)(255 * Mathf.Clamp01(det));
                    grassMap[k] = (byte)(255 * Mathf.Clamp01(g) * Fade(.80f, .98f, alpha));
                    vergeMap[k] = (byte)(255 * Mathf.Clamp01(verge));
                }
            }
            var tex = new Texture2D(gw, gh, TextureFormat.RGBA32, true)
            { name = "IslandGround", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            tex.SetPixels32(px); tex.Apply(true);
            detailMask = new Texture2D(gw, gh, TextureFormat.Alpha8, true, true)
            { name = "IslandDetailMask", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            detailMask.SetPixelData(detail, 0); detailMask.Apply(true, true);
            return tex;
        }

        float MapAt(byte[] a, float x, float y)
        {
            if (a == null || x < 0 || y < 0 || x >= S.cols || y >= S.rows) return 0;
            return a[(gh - 1 - (int)(y * PixPerTile)) * gw + (int)(x * PixPerTile)] / 255f;
        }
        public float GrassAt(float tx, float ty) => MapAt(grassMap, tx, ty);
        public float VergeAt(float tx, float ty) => MapAt(vergeMap, tx, ty);

        void BakeHeights(IslandWalkMap walk)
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
            for (int j = 0; j <= ny; ++j) for (int i = 0; i <= nx; ++i)
            {
                float x = i * Step, y = j * Step;
                float clear = Fade(.85f, 2.45f, Sample(dist, w, h, x - .5f, y - .5f)) * Fade(.90f, 1, MaskAt(x, y));
                float amp = .03f + .05f * Mathf.PerlinNoise(ox + x * .19f, oy + y * .19f);
                float roll = 2 * Fade(.23f, .77f, Mathf.PerlinNoise(oy + x * .33f + 11, ox + y * .33f)) - 1;
                heights[j * (nx + 1) + i] = clear * amp * roll - .32f * Fade(.3f, 1, WaterDepthAt(x, y));
            }
        }

        // Some expedition props are assigned *after* enabling terrain. Refit the same mesh, never the walk grid.
        public void ConformToWalk(IslandWalkMap walk)
        {
            if (!top || !walk || walk.Cols != Cols || walk.Rows != Rows) return;
            BakeHeights(walk);
            var v = top.vertices;
            for (int i = 0; i < v.Length; ++i) v[i].y = heights[i];
            top.vertices = v; top.RecalculateNormals(); top.RecalculateTangents(); top.RecalculateBounds();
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

        Mesh TopMesh()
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
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds(); return m;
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
                v.Add(new Vector3(i * Step, -.04f, -j * Step));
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

        // Value noise with an integer horizontal period: no vertical seam where the cliff texture wraps.
        float RockNoise(float u, float y, int cycles, int salt)
        {
            float x = Mathf.Repeat(u, 1) * cycles; int i = (int)x, j = Mathf.FloorToInt(y);
            float a = Fade(0, 1, x - i), b = Fade(0, 1, y - j); int next = (i + 1) % cycles;
            int s = S.seed ^ salt;
            return Mathf.Lerp(Mathf.Lerp(Hash(i, j, s), Hash(next, j, s), a),
                Mathf.Lerp(Hash(i, j + 1, s), Hash(next, j + 1, s), a), b);
        }

        bool cliffShared;   // the painted strip is a project asset: never destroy it on Release

        Texture2D CliffTexture()
        {
            // 11-27: a hand-painted, horizontally seamless strip (Codex) - moss lip, golden strata, cool misty base
            var painted = Resources.Load<Texture2D>("Terrain/cliff_strip");
            cliffShared = painted;
            if (painted) return painted;
            const int w = 512, h = 256;
            var px = new Color32[w * h];
            var ochre = Ink(0xd8a872); var buff = Ink(0xe8c796); var shale = Ink(0xa89b8d); var shade = Ink(0x767f98);
            for (int j = 0; j < h; ++j) for (int i = 0; i < w; ++i)
            {
                float u = (i + .5f) / w, t = 1 - (j + .5f) / h;
                float warp = .030f * (RockNoise(u, 2.7f, 3, 14) - .5f) + .013f * (RockNoise(u, 8.1f, 9, 7) - .5f);
                float layer = (t + warp) * 10;
                int row = Mathf.FloorToInt(layer); float f = layer - row;
                float broad = RockNoise(u + .13f * row, row + .41f, 4, 16);
                var c = Color.Lerp(ochre, buff, Fade(.18f, .76f, broad));
                c = Color.Lerp(c, shale, .36f * Fade(.42f, .88f, Hash(row, 8, S.seed)));
                float lamina = RockNoise(u, (t + warp) * 112, 5, 71);
                float grain = RockNoise(u, t * 196, 56, 8);
                c *= .92f + lamina * .11f + grain * .042f + .05f * Fade(.04f, .21f, f);
                c = Color.Lerp(c, Ink(0x7c6858), .42f * (1 - Fade(.008f, .075f, Mathf.Min(f, 1 - f))));
                c = Color.Lerp(c, shade, .68f * Fade(.52f, 1, t));
                c = Color.Lerp(Ink(0x9e7952), c, Fade(.08f, .17f, t));
                float moss = .045f + .082f * RockNoise(u, 2.4f, 8, 44) + .028f * RockNoise(u, 6, 25, 91);
                var green = Color.Lerp(Sage, Sun, .34f + .56f * RockNoise(u, t * 18, 14, 93));
                c = Color.Lerp(green, c, Fade(moss - .009f, moss + .010f, t)); c.a = 1;
                px[j * w + i] = c;
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
            { name = "IslandCliff", wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            tex.SetPixels32(px); tex.Apply(true, true); return tex;
        }

        static readonly Vector2[] Rings =
        {
            new Vector2(-.006f,.045f), new Vector2(-.23f,-.11f), new Vector2(-.72f,-.06f),
            new Vector2(-1.55f,.16f), new Vector2(-2.95f,.72f), new Vector2(-4.85f,1.8f), new Vector2(-6.9f,3.5f)
        };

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
            int repeats = Mathf.Max(2, Mathf.RoundToInt(Mathf.PI * (S.cols + S.rows) / 9f));
            Vector3 Wall(Vector2 p, int ring)
            {
                var inward = (centre - p).normalized;
                float wob = ring < 2 ? 0 : .14f * Mathf.Sin(p.x * 1.3f + ring) + .09f * Mathf.Sin(p.y * 1.7f - ring);
                var q = p + inward * (Rings[ring].y + wob);
                return new Vector3(q.x, Rings[ring].x, -q.y);
            }
            float Angle(Vector2 p) => Mathf.Atan2(p.y - centre.y, p.x - centre.x) * Mathf.Rad2Deg;
            void Edge(Vector2 p, Vector2 q)
            {
                var d = q - p; if (d.sqrMagnitude < 1e-9f) return;
                var n = new Vector2(-d.y, d.x).normalized * .09f; var m = (p + q) * .5f;
                if (MaskAt(m.x + n.x, m.y + n.y) < MaskAt(m.x - n.x, m.y - n.y)) { var swap = p; p = q; q = swap; }
                float a = Angle(p), u = a * repeats / 360f, v = u + Mathf.DeltaAngle(a, Angle(q)) * repeats / 360f;
                int first = verts.Count;
                for (int k = 0; k < Rings.Length; ++k)
                {
                    verts.Add(Wall(p, k)); verts.Add(Wall(q, k));
                    float t = 1 - k / (Rings.Length - 1f); uv.Add(new Vector2(u, t)); uv.Add(new Vector2(v, t));
                    if (k == 0) continue;
                    int b = first + 2 * (k - 1); Tri(tri, b, b + 2, b + 1); Tri(tri, b + 1, b + 2, b + 3);
                }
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
                    case 1: case 14: Edge(l, bot); break;
                    case 2: case 13: Edge(bot, r); break;
                    case 3: case 12: Edge(l, r); break;
                    case 4: case 11: Edge(t, r); break;
                    case 6: case 9: Edge(t, bot); break;
                    case 7: case 8: Edge(l, t); break;
                    case 5: Edge(l, t); Edge(bot, r); break;
                    case 10: Edge(l, bot); Edge(t, r); break;
                }
            }
            var mesh = NewMesh("IslandCliff"); mesh.SetVertices(verts); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }
    }
}
