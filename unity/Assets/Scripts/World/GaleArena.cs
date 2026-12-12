// The 「乘风」 battle stage (docs/23): a small round islet floating over the cloud sea, made with the same terrain and grass
// as the real islands, with a rim of stones to bounce off, a few rocks, and the battle's wind shown three ways: the grass
// leans with it (WindField), streaks of air and a few leaves drift along it, and the aiming line bends with it.
// Field coordinates (Rules/Gale.cs): x to the right of the screen, y away from the camera; the islet's centre is (0, 0).
using System.Collections;
using System.Collections.Generic;
using Lingmu.Rules;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public class GaleArena : MonoBehaviour
    {
        public const float PetHeight = 1.4f;    // pets stand taller here than on the islands so they read on a phone screen
        public const float GuardianSpan = 4.4f; // 建议翼展，米。
        const int Tiles = 19;                   // the islet's terrain grid (1 m tiles)

        public class PetView
        {
            public Transform holder, model; public Animator anim; public string species; public float height;
            public bool speedParam; public float circleScale = 1; public Vector3 lastPos;
            // 12-06 (QB-3, owner: "软绵绵的回弹 弹性足"): the body is a soft toy on a spring. `jelly` sits between the
            // holder and the artwork, at the feet; Wobble() rings its scale after every knock and adds the bounce, the
            // twirl, the dizzy sway and the lean into speed (QB-4: "宠物动作多样化")
            internal Transform jelly;
            // 12-12 (QQ, Antigravity round 8 #8): 头顶随可见模型走，根节点继续提供场地坐标。
            internal bool foe;
            internal SkinnedMeshRenderer skin;
            internal Vector3 Head
            {
                get
                {
                    var head = jelly.TransformPoint(Vector3.up * height);
                    if (skin) head.y = Mathf.Max(head.y, skin.bounds.max.y);
                    return head;
                }
            }
            internal TrailRenderer windTrail;
            internal LineRenderer[] windLines;
            // 12-12 (QR, review round 9): Keep the projected ellipse and visual-only recoil separate from the replay holder.
            internal Vector3 centre, screen, setback;
            internal Vector2 axes, travel;
            internal float Reach(Vector2 direction) => Vector2.Scale(axes, direction).magnitude;
            internal Vector3 squish, squishVel;   // compression along the holder's x / y / z (negative: stretched)
            internal float stretch, lean, hop, hopVel, twirl, dizzy, twirlCool;
            internal Renderer aimMark;
            internal int revealedCalm;
            internal Coroutine reaction;
            internal Vector3 modelScale;
            internal int pose;
            internal bool boss;
        }

        IslandTerrain terrain;
        // 12-12 (QQ, Antigravity round 8 #8): 记录场边和地表装饰的占地，给模型横移留出净空。
        float fieldRadius;
        readonly List<(Vector3 at, float reach)> keepClear = new List<(Vector3, float)>();
        public float LampHeight { get; private set; }
        ParticleSystem streaks, petals, litStars;
        // Billboard-plane centres and full sizes, in units of the rules body's radius.
        static readonly (float x, float y, float width, float height)[] FogPuffs = {
            (0f, 0f, 3.4f, 2.1f), (-1.4f, .24f, 3.2f, 1.92f), (1.32f, -.10f, 2.95f, 1.64f),
            (-1.12f, 1.18f, 3.4f, 1.95f), (.58f, -.78f, 2.61f, 1.52f)
        };
        static readonly Color FogInk = new Color(.78f, .75f, .84f, .37f);
        const float FogBreakDuration = .6f;
        class FogView
        {
            public GaleBody body;
            public MeshRenderer renderer;
            public Mesh mesh;
            public readonly Vector3[] vertices = new Vector3[4 * FogPuffs.Length];
            public float phase, brokenAt = -1f;
        }
        readonly List<FogView> fogViews = new List<FogView>();
        public int FogCount { get; private set; }
        readonly List<Renderer> dots = new List<Renderer>();
        readonly Transform[] cloudBands = new Transform[3];
        GaleCloudFloor cloudFloor;
        Vector3 windDrift;
        readonly List<(Transform t, float baseYaw)> flags = new List<(Transform, float)>();
        readonly List<Object> arenaOwned = new List<Object>();
        MeshRenderer ribbonRenderer, beamRenderer;
        // 12-12 (QQ, Antigravity round 8 #8): 两条风线和可复用的命中光斑共用暖白色 #fff6e3 建议
        static readonly Color32 WindWhite = new Color32(255, 246, 227, 255);
        // 12-12 (QR, review round 9): Both lanes share their warm edge. One reusable flash bridges the latest pair.
        Material windInk;
        MeshRenderer hitGlow, hitCore;
        PetView glowTarget, glowSource;
        float glowStarted;
        Material ribbonMat;
        class CalmUi { public Transform root; public Mesh fill; public Renderer renderer; public float shown; public int segments, drawn = -1; }
        Transform aimRoot, shooterRing, landing;
        readonly List<Renderer> activeMarks = new List<Renderer>();
        readonly Renderer[] orbMarks = new Renderer[Gale.OrbMax];
        Mesh linkLoop;
        LineRenderer band, railGlow;
        readonly Dictionary<PetView, CalmUi> calmUis = new Dictionary<PetView, CalmUi>();
        readonly Dictionary<PetView, Transform> circleHints = new Dictionary<PetView, Transform>();
        float hintPulse;
        static Material Soft => PropFx.Ink("dot");
        static Material Solid => PropFx.Ink("white");

        static MeshRenderer Stamp(Transform parent, string name, Material ink, Color color, Vector3 size, Mesh mesh = null)
        {
            MeshRenderer r;
            if (mesh)
            {
                var t = PropFx.Child(parent, name, Vector3.zero); t.localScale = size;
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                r = t.gameObject.AddComponent<MeshRenderer>();
            }
            else r = PropFx.Piece(parent, name, Vector3.zero, size, color, PrimitiveType.Quad).GetComponent<MeshRenderer>();
            r.sharedMaterial = ink; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            PropFx.Tint(r, color);
            return r;
        }

        public Vector3 W(GV p, float up = 0) => transform.TransformPoint(new Vector3(p.x, up, p.y));
        public GV F(Vector3 world) { var l = transform.InverseTransformPoint(world); return new GV(l.x, l.z); }

        public static GaleArena Build(Vector3 origin, GaleState g)
        {
            var go = new GameObject("gale arena"); go.transform.position = origin;
            // Point the rules' immutable beam apex north in world space; W/F keep all field coordinates reciprocal.
            if (g.Boss) go.transform.rotation = Quaternion.Inverse(Quaternion.LookRotation(new Vector3(Gale.BeamApex.x, 0, Gale.BeamApex.y)));
            var a = go.AddComponent<GaleArena>(); a.Make(g); return a;
        }

        void Make(GaleState g)
        {
            // Asymmetric, organic floating islet outline (avoids symmetrical cookie-cutter lobes while keeping the bounce ring on turf)
            float baseR = g.field.radius + .55f; int seed = g.seed;
            float c = Tiles * .5f;
            float nx0 = (seed % 97) * .37f, ny0 = ((seed / 97) % 89) * .41f;
            float RadiusAt(float ang)
            {
                float u = Mathf.Cos(ang) * 1.3f + nx0, v = Mathf.Sin(ang) * 1.3f + ny0;
                float n = Mathf.PerlinNoise(u + 4f, v + 4f);
                float lobe = .32f * Mathf.Sin(ang * 2f + seed % 5) + .22f * Mathf.Cos(ang * 3f - seed % 7);
                return Mathf.Clamp(baseR + (n - .38f) * 1.6f + lobe, g.field.radius + .36f, c - .6f);
            }
            var shape = new IslandShape
            {
                cols = Tiles, rows = Tiles, seed = 4000 + seed % 997,
                land = (x, y) =>
                {
                    float dx = x + .5f - c, dy = y + .5f - c, ang = Mathf.Atan2(dy, dx);
                    float r = RadiusAt(ang);
                    return dx * dx + dy * dy <= r * r;
                },
            };
            shape.levelGround.Add(new RectInt(0, 0, Tiles, Tiles));
            var ground = new GameObject("islet"); ground.SetActive(false);
            ground.transform.SetParent(transform, false); ground.transform.localPosition = new Vector3(-c, 0, c);
            terrain = ground.AddComponent<IslandTerrain>(); terrain.shape = shape; ground.SetActive(true);
            var grass = ground.AddComponent<GrassField>(); grass.terrain = terrain; grass.seed = seed; grass.flowersPerTile = .55f;
            grass.tickContrast = .5f;   // 12-12 (QR, review round 9): halve the arena lawn's stroke and blade-tip contrast so the action reads 建议

            // Perimeter shrubs & edge pebbles outside the bounce ring, then rustic wooden rim posts with small pastel wind pennants.
            // 12-08 (QO, Antigravity round 7 #4: "a hard white ring cuts straight through the rock at the lower right; the flag
            // posts are thin as toothpicks and one stands in a bush"): a stone cluster spreads up to ~.8 m, so where the turf
            // outside the ring is narrow its pebbles reach the ring. The shrubs and stones now come first: the posts step aside
            // from them, and the wind ribbon fades out where one reaches it (a broken wind line passing behind the stones) 建议
            var rnd = new System.Random(seed);
            // 12-12 (QQ, Antigravity round 8 #8): 用本场的边界限制外观偏移。
            fieldRadius = g.field.radius;
            for (int i = 0; i < 6; i++)
            {
                float ang = (i + .4f + (float)rnd.NextDouble() * .35f) / 6f * Mathf.PI * 2f;
                float edgeR = RadiusAt(ang) - .35f;
                if (edgeR <= g.field.radius + .28f) continue;
                var pos = W(new GV(Mathf.Cos(ang), Mathf.Sin(ang)) * edgeR, 0);
                if (i % 2 == 0)
                {
                    ModelLibrary.Place("shrub", transform, pos, .44f + (float)rnd.NextDouble() * .14f, true, (float)rnd.NextDouble() * 360f);
                    keepClear.Add((transform.InverseTransformPoint(pos), .45f));
                }
                else
                {
                    StoneKit.ShoreStones(transform, pos, seed * 19 + i * 43);
                    keepClear.Add((transform.InverseTransformPoint(pos), .82f));
                }
            }
            bool Crowded(Vector3 p)
            {
                foreach (var (at, reach) in keepClear)
                    if (new Vector2(p.x - at.x, p.z - at.z).magnitude < reach + .14f) return true;
                return false;
            }

            // Delicate translucent wind-ribbon boundary around the bounce radius (replaces the heavy cotton-ball ring)
            BuildWindRibbon(g.field.radius, keepClear);

            var cedar = new Color(.64f, .47f, .33f);
            Color[] flagColors = { new Color(.94f, .86f, .64f), new Color(.89f, .55f, .47f), new Color(.65f, .82f, .88f) };
            int postCount = 11;
            for (int i = 0; i < postCount; i++)
            {
                float ang = (i + .25f + (float)rnd.NextDouble() * .45f) / postCount * Mathf.PI * 2f;
                float rr = g.field.radius + .22f + (float)rnd.NextDouble() * .14f;
                float h = .36f + (float)rnd.NextDouble() * .14f;
                var tilt = Quaternion.Euler(((float)rnd.NextDouble() - .5f) * 8f, 0, ((float)rnd.NextDouble() - .5f) * 8f);
                var localPos = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * rr;
                for (int step = 1; step <= 4 && Crowded(localPos); step++)   // ±.6 m, then ±1.2 m along the rim
                {
                    float a = ang + (step % 2 == 1 ? 1 : -1) * ((step + 1) / 2) * .11f;
                    localPos = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rr;
                }
                if (Crowded(localPos)) continue;
                // QO: 8.5 → 11 cm thick, pennants a fifth bigger, so they still read as posts on a phone 建议
                var post = PropFx.Piece(transform, "rim post", localPos + Vector3.up * (h * .46f), new Vector3(.11f, h * .5f, .11f), cedar, PrimitiveType.Cylinder);
                post.transform.localRotation = tilt;
                if (i % 2 == 0)
                {
                    var pivot = new GameObject("wind flag").transform;
                    pivot.SetParent(transform, false);
                    pivot.localPosition = localPos + Vector3.up * (h * .86f);
                    var cloth = PropFx.Piece(pivot, "pennant", new Vector3(0, 0, .2f), new Vector3(.025f, .15f, .39f), flagColors[i % flagColors.Length]);
                    cloth.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                    flags.Add((pivot, 0f));
                }
            }

            // Distant floating mini-islets & visible cloud banks around the horizon so the arena reads as high above the cloud sea
            var isletSpots = new[]
            {
                // 12-08 (QN, Antigravity rounds 6-7 #8: "the islet with the tree sits right behind the enemy and pulls focus"):
                // further out, lower and to the screen's left (the camera looks along about (-.68, .73) here), into the empty sky
                // between the pet card and the enemy, so it reads as distance, not as a second stage 建议 (was -7.6, -1.45, 8.2, size 1.45)
                (new Vector3(-15.5f, -2.5f, 7.1f), 1.30f, true),
                (new Vector3(8.2f, -1.65f, 7.6f), 1.35f, false),
                (new Vector3(-8.8f, -2.05f, 1.4f), 1.20f, false),
            };
            for (int i = 0; i < isletSpots.Length; i++)
            {
                var (off, sz, withTree) = isletSpots[i];
                var wp = transform.TransformPoint(off);
                var rock = StoneKit.Rock(transform, wp + Vector3.down * .28f, seed * 29 + i * 13, sz * 1.45f);
                rock.name = "distant islet rock " + i;
                var cap = StoneKit.Rock(transform, wp + Vector3.up * .04f, seed * 41 + i * 7, sz * 1.15f);
                cap.name = "distant islet cap " + i;
                if (withTree)
                    ModelLibrary.Place("tree", transform, wp + new Vector3(-.15f, .18f, .1f), 1.55f, true, i * 75f);
                else
                    ModelLibrary.Place("bush", transform, wp + new Vector3(.1f, .14f, -.05f), .72f, true, i * 110f);
            }

            // Broad banks below the playing surface. Keep their value close to the sky, especially at night.
            var bankColor = Color.Lerp(RenderSettings.fogColor, new Color(.87f, .90f, .92f), .32f);
            bankColor.a = .34f;
            for (int i = 0; i < cloudBands.Length; i++)
            {
                float a = (i + .12f) * Mathf.PI * 2 / cloudBands.Length;
                var bank = PropFx.Child(transform, "cloud band", new Vector3(9 * Mathf.Cos(a), -1.5f - i * .45f, 9 * Mathf.Sin(a)));
                cloudBands[i] = bank;
                Stamp(bank, "wash", PropFx.Ink("mist"), bankColor, new Vector3(10 + i, 1.2f, 1));
                Stamp(bank, "curl", PropFx.Ink("mist"), bankColor, new Vector3(6, 1.65f, 1)).transform.localPosition = new Vector3(1.6f, .28f, .05f);
            }
            // 12-05 R5: and far below them, two drifting layers of painted cloud instead of a flat grey
            cloudFloor = GaleCloudFloor.Build(transform);

            for (int i = 0; i < g.field.rocks.Count; i++)
            {
                var rk = g.field.rocks[i];
                var rock = StoneKit.Rock(transform, W(rk.p, -.05f), seed * 7 + i * 31, rk.r * 2.15f);
                rock.name = "rock " + i;
                // 12-08 (QJ, GPT round 5 #8: "the patterned moss boulder is wider than either pet and claims the clearest patch of
                // arena"): where and how wide the rocks are is the rules' (Gale), so the bigger ones only sit lower, as mossy
                // mounds: same footprint for the bounces, less height to outweigh the pets 建议
                var lowered = rock.transform.localScale;
                lowered.y *= Mathf.Lerp(.95f, .70f, Mathf.InverseLerp(.42f, .72f, rk.r));
                rock.transform.localScale = lowered;
                // 12-12 (QQ, Antigravity round 8 #8): 从成品石块取占地，横移也避开主石旁的小石头。
                foreach (var piece in rock.GetComponentsInChildren<MeshRenderer>())
                {
                    var bounds = piece.bounds;
                    var at = transform.InverseTransformPoint(bounds.center);
                    at.y = 0;
                    keepClear.Add((at, new Vector2(bounds.extents.x, bounds.extents.z).magnitude));
                }
                ContactShadow.AddStatic(rock, .85f);
                rockViews.Add((rock.transform, rock.transform.localScale));
            }
            rockSquish = new float[rockViews.Count]; rockVel = new float[rockViews.Count];
            if (g.Boss) BuildLighthouse(g);
            BuildWind(); BuildAim(); SetWind(g.field.wind);
        }

        void BuildLighthouse(GaleState g)
        {
            var post = PropFx.Child(transform, "lighthouse lantern", new Vector3(Gale.BeamApex.x, 0, Gale.BeamApex.y));
            LampHeight = LighthouseView.Place(post, true).LampHeight;

            // Four triangles share the physical lens. The first and last rails follow the rules' sector exactly.
            var beam = PropFx.Child(transform, "灯塔光束", new Vector3(Gale.BeamApex.x, 0, Gale.BeamApex.y));
            var fan = new Mesh { name = "lamp to turf" }; arenaOwned.Add(fan);
            var vertices = new Vector3[6]; var uv = new Vector2[6];
            vertices[0] = Vector3.up * LampHeight;
            for (int i = 0; i <= 4; i++)
            {
                float fraction = i / 4f;
                var ray = Gale.BeamDir.Rotate((fraction - .5f) * Gale.BeamAngle * Mathf.Deg2Rad);
                vertices[i + 1] = new Vector3(ray.x * Gale.BeamLength, .055f, ray.y * Gale.BeamLength);
                uv[i + 1] = new Vector2(1 - Mathf.Abs(2 * fraction - 1), 1);
            }
            fan.vertices = vertices; fan.uv = uv;
            fan.triangles = new[] { 0,1,2, 0,2,3, 0,3,4, 0,4,5 };
            beam.gameObject.AddComponent<MeshFilter>().sharedMesh = fan;
            beamRenderer = beam.gameObject.AddComponent<MeshRenderer>(); beamRenderer.sharedMaterial = LampInk();
            beamRenderer.shadowCastingMode = ShadowCastingMode.Off; beamRenderer.receiveShadows = false;

            var mist = PropFx.Ink("mist");
            foreach (var cloud in g.fog) AddFog(cloud, mist);
            litStars = PropFx.Emitter(transform, "star", .04f);
        }

        Material LampInk()
        {
            const int n = 48;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) {
                name = "lighthouse wash", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[n * n];
            // 12-05: U and V grow together from the apex, so U/V feathers the angle independently of distance.
            for (int y = 0; y < n; y++)
            {
                float depth = y / (n - 1f), along = .68f * Mathf.SmoothStep(1, 0, depth);
                var gold = Color.Lerp(PropFx.Gold, PropFx.Cream, .4f * depth);
                for (int x = 0; x < n; x++)
                {
                    gold.a = y == 0 ? 0 : along * Mathf.SmoothStep(0, 1, x / (float)y);
                    pixels[y * n + x] = gold;
                }
            }
            tex.SetPixels32(pixels); tex.Apply(false, true);
            var mat = new Material(Solid) { name = "lighthouse ink" };
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.One);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)CullMode.Off);
            arenaOwned.Add(tex); arenaOwned.Add(mat);
            return mat;
        }

        void AddFog(GaleBody cloud, Material mist)
        {
            var mesh = new Mesh { name = "fog puffs" };
            mesh.MarkDynamic();
            arenaOwned.Add(mesh);
            var fog = new FogView { body = cloud, mesh = mesh, phase = fogViews.Count * 2.17f };
            ShapeFog(fog, Time.time, 0);
            var uv = new Vector2[fog.vertices.Length];
            var triangles = new int[6 * FogPuffs.Length];
            for (int i = 0; i < FogPuffs.Length; i++)
            {
                int v = 4 * i, k = 6 * i;
                uv[v] = Vector2.zero; uv[v + 1] = Vector2.up; uv[v + 2] = Vector2.one; uv[v + 3] = Vector2.right;
                triangles[k] = v; triangles[k + 1] = v + 1; triangles[k + 2] = v + 2;
                triangles[k + 3] = v; triangles[k + 4] = v + 2; triangles[k + 5] = v + 3;
            }
            mesh.uv = uv; mesh.triangles = triangles;
            // The battle scene checks locate this renderer by its original name and field position.
            fog.renderer = Stamp(transform, "fog wreath", mist, FogInk, Vector3.one * cloud.r, mesh);
            fog.renderer.transform.position = W(cloud.p, .94f);
            fogViews.Add(fog);
            FogCount++;
        }

        static void ShapeFog(FogView fog, float time, float spread)
        {
            // Drift the five density peaks inside the mesh so the renderer stays on its hit centre.
            float side = fog.body.p.x < 0 ? -1f : 1f;
            for (int i = 0; i < FogPuffs.Length; i++)
            {
                var puff = FogPuffs[i];
                float phase = fog.phase + i * 2.4f;
                float breath = 1 + .06f * Mathf.Sin(time * .84f + phase);
                float x = side * (puff.x * (1 + spread) + .16f * Mathf.Sin(time * .55f + phase));
                float y = puff.y * (1 - .22f * spread) + .10f * Mathf.Cos(time * .68f + phase);
                float w = .5f * puff.width * breath * (1 + .4f * spread);
                float h = .5f * puff.height * breath * (1 - .28f * spread);
                int v = i * 4;
                fog.vertices[v]     = new Vector3(x - w, y - h, 0);
                fog.vertices[v + 1] = new Vector3(x - w, y + h, 0);
                fog.vertices[v + 2] = new Vector3(x + w, y + h, 0);
                fog.vertices[v + 3] = new Vector3(x + w, y - h, 0);
            }
            fog.mesh.vertices = fog.vertices;
            fog.mesh.RecalculateBounds();
        }

        public void EntranceFog(Vector3 guardian, Vector3 cameraForward, float landed)
        {
            // 建议：入场雾退后 3 米，左右隔 2 米，落地时回到命中位置。
            var behind = Vector3.ProjectOnPlane(cameraForward, Vector3.up).normalized;
            var side = Vector3.Cross(Vector3.up, behind);
            for (int i = 0; i < fogViews.Count; i++)
            {
                var fog = fogViews[i];
                var bank = guardian + behind * 3 + side * ((i - 1) * 2f);
                fog.renderer.transform.position = Vector3.Lerp(bank, W(fog.body.p, .94f), landed);
            }
        }

        public void BreakFog(GaleBody cloud)
        {
            foreach (var fog in fogViews)
                if (fog.body == cloud && fog.brokenAt < 0)
                {
                    fog.brokenAt = Time.time;
                    FogCount--;
                    return;
                }
        }

        void UpdateFog(Camera cam, float time)
        {
            for (int i = fogViews.Count - 1; i >= 0; i--)
            {
                var fog = fogViews[i];
                float spread = 0;
                if (fog.brokenAt >= 0)
                {
                    spread = (time - fog.brokenAt) / FogBreakDuration;
                    if (spread >= 1)
                    {
                        Destroy(fog.renderer.gameObject);
                        fogViews.RemoveAt(i);
                        continue;
                    }
                    var ink = FogInk;
                    ink.a *= Mathf.SmoothStep(1, 0, spread);
                    PropFx.Tint(fog.renderer, ink);
                }
                if (cam) fog.renderer.transform.rotation = cam.transform.rotation;
                ShapeFog(fog, time, spread);
            }
        }

        // 12-12 (QR, review round 9): Bake a 32-sample cross-section once. Feather #fff6e3 into a 40% #e0a860 edge without another draw 建议
        Material WindInk()
        {
            if (windInk) return windInk;
            const int n = 32;
            var tex = new Texture2D(1, n, TextureFormat.RGBA32, false) { name = "wind strand", wrapMode = TextureWrapMode.Clamp };
            Color edge = new Color32(224, 168, 96, 102);
            for (int y = 0; y < n; y++)
            {
                float v = Mathf.Abs((y + .5f) * 2 / n - 1);
                var ink = Color.Lerp(WindWhite, edge, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.36f, .67f, v)));
                ink.a *= 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.76f, 1, v));
                tex.SetPixel(0, y, ink);
            }
            tex.Apply(false, true);
            windInk = new Material(Solid) { name = "wind strand" };
            if (windInk.HasProperty("_BaseMap")) windInk.SetTexture("_BaseMap", tex);
            if (windInk.HasProperty("_MainTex")) windInk.SetTexture("_MainTex", tex);
            arenaOwned.Add(tex); arenaOwned.Add(windInk);
            return windInk;
        }

        // 12-06 (GaleFx): a wind ribbon behind a sliding pet, tinted for my side or the wild side
        public void Trail(PetView v, bool on, Color tint)
        {
            if (v == null || !v.holder) return;
            // 12-12 (QQ, Antigravity round 8 #8): 拖尾从错开后的模型发出，保留路径供风线取样。
            var tr = v.windTrail;
            if (!tr)
            {
                if (!on) return;
                // 12-12 (QQ, Antigravity round 8 #8): 发射点跟随身体原有的起跳与回弹。
                var go = PropFx.Child(v.jelly, "gale trail", Vector3.up * (v.height * .42f)).gameObject;
                tr = v.windTrail = go.AddComponent<TrailRenderer>();
                tr.sharedMaterial = PropFx.Ink("band"); tr.textureMode = LineTextureMode.Stretch; tr.alignment = LineAlignment.View;
                tr.time = .34f; tr.minVertexDistance = .05f; tr.numCapVertices = 2;   // 建议
                tr.widthMultiplier = Mathf.Max(.18f, v.height * .55f);
                tr.widthCurve = new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0));
                tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; tr.receiveShadows = false;
                // 12-12 (QR, review round 9): Ramp to 90% by the first third so more than the tip reads on pale grass 建议
                var strand = new Gradient();
                strand.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                    new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.90f, .33f), new GradientAlphaKey(1, 1) });
                v.windLines = new LineRenderer[2];
                for (int i = 0; i < v.windLines.Length; i++)
                {
                    var line = PropFx.Child(go.transform, "wind streamline", Vector3.zero).gameObject.AddComponent<LineRenderer>();
                    line.useWorldSpace = true;
                    line.positionCount = 5;
                    // 12-12 (QR, review round 9): Include the thin edge in the existing two lines at 14% of ribbon width 建议
                    line.sharedMaterial = WindInk();
                    line.widthMultiplier = tr.widthMultiplier * .14f;
                    line.colorGradient = strand;
                    line.numCapVertices = tr.numCapVertices;
                    line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
                    line.sortingOrder = tr.sortingOrder + 1;
                    line.enabled = false;
                    v.windLines[i] = line;
                }
            }
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(tint, 0), new GradientColorKey(tint, 1) },
                new[] { new GradientAlphaKey(.62f, 0), new GradientAlphaKey(0, 1) });
            tr.colorGradient = grad;
            if (on) { tr.Clear(); tr.emitting = true; } else tr.emitting = false;
        }

        // 12-12 (QQ, Antigravity round 8 #8): 风线沿真实拖尾绕过反弹点，扫过半段尾迹、横距取带宽的 22% 建议
        static void SweepWindLines(PetView pet, Camera cam, float time)
        {
            var trail = pet.windTrail;
            int last = trail.positionCount - 1;
            if (last < 1 && !pet.windLines[0].enabled) return;
            bool headFirst = last > 0 && (trail.GetPosition(0) - trail.transform.position).sqrMagnitude <
                (trail.GetPosition(last) - trail.transform.position).sqrMagnitude;
            for (int lane = 0; lane < pet.windLines.Length; lane++)
            {
                var line = pet.windLines[lane];
                line.enabled = last > 0;
                if (!line.enabled) continue;
                float phase = Mathf.Repeat(time / trail.time + lane / (float)pet.windLines.Length, 1);
                for (int i = 0; i < line.positionCount; i++)
                {
                    float u = Mathf.Clamp01(1.5f * phase - .5f + .5f * i / (line.positionCount - 1));
                    float index = (headFirst ? 1 - u : u) * last;
                    int low = Mathf.Min((int)index, last - 1);
                    var a = trail.GetPosition(low); var b = trail.GetPosition(low + 1);
                    var across = Vector3.Cross(cam.transform.forward, b - a).normalized;
                    float spread = trail.widthMultiplier * .22f * u * (lane == 0 ? -1 : 1);
                    line.SetPosition(i, Vector3.Lerp(a, b, index - low) + across * spread);
                }
            }
        }

        // 12-12 (QR, review round 9): Remember the actual hitter, including a relay. Nest a 44% warm-white core inside the same flash 建议
        public void WindHit(PetView source, PetView target)
        {
            // 12-12 (QR, review round 9): Reuse both stamps and keep the small centre above the wash.
            if (!hitGlow)
            {
                hitGlow = Stamp(transform, "wind hit glow", Soft, WindWhite, Vector3.one);
                hitCore = Stamp(hitGlow.transform, "wind hit core", Soft, WindWhite, Vector3.one * .44f);
                hitCore.sortingOrder = hitGlow.sortingOrder + 1;
            }
            glowSource = source; glowTarget = target; glowStarted = Time.time;
            hitGlow.enabled = hitCore.enabled = true;
        }

        // 12-12 (QR, review round 9): Bridge the two visible edges at contact, then let the flash settle onto the target.
        void UpdateHitGlow(Camera cam, float time)
        {
            if (!hitGlow || !hitGlow.enabled) return;
            float age = (time - glowStarted) / .28f;
            // 12-12 (QR, review round 9): Limit the bridge to half the intended gap as the hitter bounces away.
            if (age >= 1 || !glowTarget.holder.gameObject.activeInHierarchy || !glowSource.holder.gameObject.activeInHierarchy)
            { hitGlow.enabled = hitCore.enabled = false; return; }
            var pixel = glowTarget.screen;
            Vector2 delta = glowSource.screen - pixel;
            var toward = delta.normalized;
            float edge = glowTarget.Reach(toward);
            float middle = (delta.magnitude + edge - glowSource.Reach(toward)) * .5f;
            float bridge = Mathf.Clamp(middle, 0, edge + HeadGap(glowTarget, glowSource) * .5f);
            pixel += (Vector3)toward * (bridge * Mathf.SmoothStep(1, 0, age));
            pixel.z -= glowTarget.skin ? glowTarget.skin.bounds.extents.magnitude : glowTarget.height * .5f;
            hitGlow.transform.SetPositionAndRotation(cam.ScreenToWorldPoint(pixel), cam.transform.rotation);
            hitGlow.transform.localScale = Vector3.one * (glowTarget.height * Mathf.Lerp(.36f, .64f, age));
            Color ink = WindWhite; ink.a = .72f * (1 - age);
            PropFx.Tint(hitGlow, ink);
            // 12-12 (QR, review round 9): A near-white centre at 96% fades faster than the outer wash 建议
            PropFx.Tint(hitCore, new Color(1, .985f, .94f, .96f * (1 - age) * (1 - age)));
        }

        // 12-06 (GaleFx): the kick-off: a ring of wind and dust under the feet, opposite the launch direction
        public void LaunchFx(PetView v, GV dir)
        {
            if (v == null || !v.holder) return;
            // 12-12 (QQ, Antigravity round 8 #8): 起步的风环和尘土从模型脚下扬起。
            var feet = v.jelly.position + Vector3.up * .05f;
            var fwd = W(dir) - W(new GV(0, 0)); fwd.y = 0;
            GaleFx.Ring(feet, new Color(1, .98f, .9f, .8f), .2f, 1.05f, .38f);   // 建议
            GaleFx.Dust(feet + Vector3.up * .08f, -fwd, 5);
            GaleFx.Shake(.035f, .14f);
        }

        // world direction of a field direction
        public Vector3 Dir(GV d) { var w = W(d) - W(new GV(0, 0)); w.y = 0; return w.sqrMagnitude > 1e-8f ? w.normalized : Vector3.forward; }

        public void LitTrail(PetView pet)
        {
            // 12-12 (QQ, Antigravity round 8 #8): 点亮后的星迹与宠物拖尾共用可见位置。
            PropFx.Emit(litStars, pet.jelly.position + Vector3.up * .38f, Vector3.up * .32f, PropFx.Gold, .16f, .52f);
        }

        void BuildWindRibbon(float radius, List<(Vector3 at, float reach)> keepClear)
        {
            var go = new GameObject("wind ribbon");
            go.transform.SetParent(transform, false);
            const int seg = 72;
            var verts = new Vector3[(seg + 1) * 2];
            var uvs = new Vector2[verts.Length];
            var hide = new Vector2[verts.Length];
            var tris = new int[seg * 6];
            for (int i = 0; i <= seg; i++)
            {
                float u = i / (float)seg, a = u * Mathf.PI * 2f;
                float wave = .045f * Mathf.Sin(a * 5f);
                float rIn = radius - .09f + wave, rOut = radius + .20f + wave;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                verts[i * 2] = dir * rIn + Vector3.up * (.06f + .03f * Mathf.Sin(a * 3f));
                verts[i * 2 + 1] = dir * rOut + Vector3.up * (.13f + .03f * Mathf.Cos(a * 4f));
                uvs[i * 2] = new Vector2(0, u * 4f);
                uvs[i * 2 + 1] = new Vector2(1, u * 4f);
                // QO: second channel = how much is hidden: all of it within a stone cluster's or shrub's reach, none .45 m past it
                for (int side = 0; side < 2; side++)
                {
                    var p = verts[i * 2 + side]; float gap = 99;
                    foreach (var (at, reach) in keepClear) gap = Mathf.Min(gap, new Vector2(p.x - at.x, p.z - at.z).magnitude - reach);
                    hide[i * 2 + side] = new Vector2(1 - Mathf.SmoothStep(0, 1, gap / .45f), 0);
                }
                if (i == seg) continue;
                int b = i * 2, k = i * 6;
                tris[k] = b; tris[k + 1] = b + 2; tris[k + 2] = b + 1;
                tris[k + 3] = b + 1; tris[k + 4] = b + 2; tris[k + 5] = b + 3;
            }
            var mesh = new Mesh { name = "wind ribbon" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetUVs(1, hide); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            arenaOwned.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            ribbonRenderer = go.AddComponent<MeshRenderer>();
            var wShader = Shader.Find("Lingmu/FountainWater");
            if (wShader)
            {
                ribbonMat = new Material(wShader) { name = "wind ribbon mat" };
                // QO: warm white instead of a cool blue-white (it read as a debug wire on the lime turf), a little fainter 建议
                ribbonMat.SetColor("_ShallowColor", new Color(0.98f, 0.96f, 0.90f, 0.21f));
                ribbonMat.SetColor("_HighlightColor", new Color(1.0f, 0.97f, 0.89f, 0.44f));
                ribbonMat.SetFloat("_ScrollSpeed", 0.9f);
                ribbonMat.SetFloat("_Strokes", 1);   // 12-08 (QP): tapered brush strokes, not parallel lanes
                ribbonMat.SetFloat("_EndFade", 0);   // 12-06: the whole ring, not one quarter of it (GPT review: "a white sweep along the empty edge")
                arenaOwned.Add(ribbonMat);
                ribbonRenderer.sharedMaterial = ribbonMat;
            }
            else ribbonRenderer.sharedMaterial = PropFx.Ink("white");
            ribbonRenderer.shadowCastingMode = ShadowCastingMode.Off;
            ribbonRenderer.receiveShadows = false;
        }

        // ---- wind ----
        void BuildWind()
        {
            streaks = Emitter("wind streaks", Soft, 18);
            var r = streaks.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = .0f; r.lengthScale = 9f;
            var main = streaks.main; main.startLifetime = 1.5f; main.startSize = .05f; main.startColor = new Color(1, 1, 1, .23f);
            var em = streaks.emission; em.enabled = true; em.rateOverTime = 5;
            petals = Emitter("wind petals", PropFx.Ink("leaf"), 12);
            var lm = petals.main; lm.startLifetime = 2.8f; lm.startSize = new ParticleSystem.MinMaxCurve(.13f, .19f);
            lm.startColor = new ParticleSystem.MinMaxGradient(new Color(.94f, .65f, .67f), new Color(1, .86f, .66f));
            lm.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var le = petals.emission; le.enabled = true; le.rateOverTime = 2.2f;
            var rot = petals.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-2, 2);
        }

        ParticleSystem Emitter(string name, Material mat, int max)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.playOnAwake = false; main.maxParticles = max; main.startSpeed = 0;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(13, .9f, 13);
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .25f), new GradientAlphaKey(1, .7f), new GradientAlphaKey(0, 1) });
            col.color = grad;
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return ps;
        }

        // the air moves at a speed that reads well on screen, faster in a stronger wind
        public void SetWind(GV wind)
        {
            var d = wind.Norm; float s = wind.Len;
            windDrift = new Vector3(wind.x, 0, wind.y);
            if (cloudFloor) cloudFloor.SetWind(new Vector2(d.x, d.y));
            var worldWind = transform.TransformDirection(new Vector3(d.x, 0, d.y));
            WindField.Set(new Vector2(worldWind.x, worldWind.z), .05f + .03f * s, 1.6f + .5f * s);
            float flagYaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
            for (int i = 0; i < flags.Count; i++)
            {
                float y = flagYaw + Mathf.Sin(i * 1.7f) * 8f;
                flags[i] = (flags[i].t, y);
                if (flags[i].t) flags[i].t.localRotation = Quaternion.Euler(0, y, 0);
            }
            foreach (var ps in new[] { streaks, petals })
            {
                if (!ps) continue;
                var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
                float k = ps == streaks ? 1.7f * s : 1.0f * s;
                v.x = new ParticleSystem.MinMaxCurve(worldWind.x * k); v.y = new ParticleSystem.MinMaxCurve(ps == petals ? -.05f : 0);
                v.z = new ParticleSystem.MinMaxCurve(worldWind.z * k);
                // emit upwind so the air crosses the whole islet
                ps.transform.position = W(-d * 2.5f, .45f);
                if (!ps.isPlaying) ps.Play();
            }
        }

        void OnDestroy()
        {
            WindField.Clear();
            foreach (var o in arenaOwned) if (o) Destroy(o);
            arenaOwned.Clear();
        }

        // 12-12 (QR, review round 9): Ease both sides of contact over 80 ms 建议
        const float GapEase = .08f;
        void Update()
        {
            var cam = Camera.main;
            float dt = Mathf.Min(Time.deltaTime, .05f);
            pets.RemoveAll(p => p == null || !p.holder);
            // 12-12 (QR, review round 9): Two exponential time constants release 86% of the setback during the ease 建议
            float release = Mathf.Exp(-2f * dt / GapEase);
            foreach (var p in pets)
            {
                // 12-12 (QR, review round 9): Advance the springs just once even if replay also moves this frame.
                if (p.jelly) Wobble(p, dt);
                p.setback *= release;
            }
            // 12-12 (QR, review round 9): Place bodies before sampling the wind, in time for coroutine captures.
            PlacePets(cam);
            if (cam) foreach (var p in pets)
                if (p.windTrail && p.holder.gameObject.activeInHierarchy) SweepWindLines(p, cam, Time.time);
        }

        // 12-12 (QR, review round 9): Keep independent scenery animation on its original clock.
        void LateUpdate()
        {
            var cam = Camera.main;
            float t = Time.time;
            float dt = Mathf.Min(Time.deltaTime, .05f);
            for (int i = 0; i < rockViews.Count; i++)
            {
                if (!rockViews[i].t || (rockSquish[i] == 0 && rockVel[i] == 0)) continue;
                float w = 2 * Mathf.PI * 5.5f;   // 建议: stone is stiffer than a pet
                // 12-07: one step per frame went unstable once a frame took longer than ~1/21 s (w·dt past ~1.7): the rocks'
                // scale grew to millions ("Invalid worldAABB" in the suites). Small sub-steps like Wobble, and a clamp.
                int n = Mathf.CeilToInt(w * dt / .25f); float h = dt / Mathf.Max(n, 1);
                for (int k = 0; k < n; k++)
                {
                    rockVel[i] += (-w * w * rockSquish[i] - 2 * .18f * w * rockVel[i]) * h;
                    rockSquish[i] += rockVel[i] * h;
                }
                rockSquish[i] = Mathf.Clamp(rockSquish[i], -.35f, .35f);
                if (Mathf.Abs(rockSquish[i]) < 1e-4f && Mathf.Abs(rockVel[i]) < 1e-3f) rockSquish[i] = rockVel[i] = 0;
                float q = rockSquish[i];
                rockViews[i].t.localScale = Vector3.Scale(rockViews[i].scale, new Vector3(1 + q * .5f, 1 - q, 1 + q * .5f));
            }
            UpdateFog(cam, t);
            if (!cam) return;
            // 12-12 (QR, review round 9): Pet-bound effects now follow the resolved pose in PlacePets.
            if (beamRenderer) PropFx.Tint(beamRenderer, new Color(1, 1, 1, .925f + .075f * Mathf.Sin(t * (2f * Mathf.PI / 3f))));
            for (int i = 0; i < cloudBands.Length; i++)
            {
                var cloud = cloudBands[i];
                var p = cloud.localPosition + windDrift * ((.06f + i * .025f) * Time.deltaTime);
                p.x = Mathf.Repeat(p.x + 18, 36) - 18; p.z = Mathf.Repeat(p.z + 18, 36) - 18;
                cloud.localPosition = p; cloud.rotation = cam.transform.rotation;
            }
            for (int i = 0; i < flags.Count; i++)
                if (flags[i].t) flags[i].t.localRotation = Quaternion.Euler(0, flags[i].baseYaw + Mathf.Sin(t * 5.2f + i * 1.4f) * 9f, 0);
            // 12-05 (R7-N02): the predicted-hit hearts breathe, so they read as "will happen", not "happened"
            float breathe = .62f * (1 + .09f * Mathf.Sin(t * 6.3f));   // 建议
            foreach (var mark in activeMarks)
                if (mark && mark.name.StartsWith("heartline")) mark.transform.localScale = Vector3.one * breathe;
        }

        // ---- pets ----
        public PetView Spawn(string species, GV at, GV facing, bool boss = false)
        {
            var holder = new GameObject("pet " + species).transform; holder.SetParent(transform, false);
            holder.position = W(at);
            float h = PetHeight * (species is "starbear" or "shark" ? 1.1f : 1f);
            if (boss) h *= Gale.BossR / Gale.PetR;
            bool winged = boss && ModelLibrary.HasModel("boss_guardian");
            // 建议：按 4.4 米翼展构图，头顶名牌仍取模型的实际高度。
            var model = ModelLibrary.Place(winged ? "boss_guardian" : "pet_" + species, holder, holder.position,
                winged ? GuardianSpan : h, !winged, holder.eulerAngles.y).transform;
            if (winged) h = ModelLibrary.Bounds(model.gameObject).size.y;
            var jelly = new GameObject("jelly").transform; jelly.SetParent(holder, false);
            model.SetParent(jelly, true);
            var v = new PetView { holder = holder, model = model, species = species, height = h, boss = boss, jelly = jelly,
                // 12-12 (QQ, Antigravity round 8 #8): 缓存身体渲染器，按实际轮廓取身宽与头顶。
                skin = model.GetComponentInChildren<SkinnedMeshRenderer>(),
                anim = model.GetComponentInChildren<Animator>(), lastPos = holder.position };
            v.modelScale = model.localScale;
            pets.Add(v);
            if (boss)
            {
                v.circleScale = 1.45f;
                // One baked-in probe for the guardian. Its lamp-facing normals pick up amber even on the night rig.
                var probe = RenderSettings.ambientProbe;
                probe.AddDirectionalLight((W(Gale.BeamApex, LampHeight) - W(at, h * .5f)).normalized, new Color(1, .63f, .31f), 1.35f);
                var probes = new[] { probe }; var paint = new MaterialPropertyBlock();
                foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    r.lightProbeUsage = LightProbeUsage.CustomProvided;
                    r.GetPropertyBlock(paint); paint.CopySHCoefficientArraysFrom(probes);
                    paint.SetColor("_RimColor", new Color(1, .76f, .47f)); paint.SetFloat("_Rim", .60f);
                    paint.SetColor("_EmissiveRim", new Color(.11f, .065f, .028f)); paint.SetFloat("_AlwaysRim", .55f);
                    r.SetPropertyBlock(paint);
                }
            }
            if (v.anim && v.anim.runtimeAnimatorController)
            {
                v.anim.applyRootMotion = false;
                foreach (var p in v.anim.parameters) if (p.name == "Speed" && p.type == AnimatorControllerParameterType.Float) v.speedParam = true;
            }
            if (boss) PetClips.Guardian(v.anim, "hover");
            Face(v, facing, true);
            return v;
        }

        public static void Face(PetView v, GV dir, bool snap = false)
        {
            if (dir.Len2 < 1e-4f) return;
            var want = Quaternion.Euler(0, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, 0);
            v.holder.localRotation = snap ? want : Quaternion.Slerp(v.holder.localRotation, want, 1 - Mathf.Exp(-14 * Time.deltaTime));
        }

        // move a pet to a field position this frame: faces where it goes, runs with its feet keeping pace, stretches a little
        public void Move(PetView v, GV p, float speed, GV dir)
        {
            v.holder.position = W(p);
            if (speed > .2f) Face(v, dir);
            if (v.speedParam && v.reaction == null)
            {
                var (param, rate) = PetClips.Stride(v.species, Mathf.Min(speed, 6f), v.height);
                v.anim.SetFloat("Speed", param); v.anim.speed = rate;
            }
            v.stretch = Mathf.Clamp01(speed / 12f) * .16f;
            v.lean = Mathf.Clamp01(speed / 8f) * 7f;   // 建议: leans into a fast slide, degrees
        }

        public static void Rest(PetView v)
        {
            if (v.speedParam) { v.anim.SetFloat("Speed", 0); v.anim.speed = 1; }
            v.stretch = 0; v.lean = 0;   // the jelly keeps ringing until it settles by itself
        }

        // ---- QB-3 / QB-4: the soft body ----
        readonly List<PetView> pets = new List<PetView>();
        const float TwirlTime = .5f;

        // A knock along a world direction: the body squashes along it and rings back. `amount` is the peak compression
        // (.1 a tap, .3 a hard knock); `up` lifts the body off the ground for a small bounce, in metres.
        public static void Bump(PetView v, Vector3 along, float amount, float up = 0)
        {
            if (v == null || !v.jelly) return;
            float w = Omega(v);
            if (v.boss) { amount *= .45f; up *= .3f; }
            along.y = 0;
            if (along.sqrMagnitude > 1e-6f)
            {
                var local = v.holder.InverseTransformDirection(along.normalized);
                v.squishVel += new Vector3(local.x * local.x, 0, local.z * local.z) * (amount * w);
            }
            else v.squishVel.y += amount * w;
            if (up > 0) v.hopVel = Mathf.Max(v.hopVel, Mathf.Sqrt(2 * HopGravity * up));
        }

        // stand tall first, then sink (a settling sigh); negative = squash first
        public static void Sigh(PetView v, float amount) { if (v != null && v.jelly) v.squishVel.y -= amount * Omega(v); }

        public static void Twirl(PetView v) { if (v != null && v.jelly && !v.boss && v.twirlCool <= 0) { v.twirl = TwirlTime; v.twirlCool = .9f; } }
        public static void Dizzy(PetView v, float seconds) { if (v != null && v.jelly && !v.boss) v.dizzy = Mathf.Max(v.dizzy, seconds); }

        // 建议: a pet rings at 4.2 Hz, the big guardian at 2.4 Hz
        static float Omega(PetView v) => 2 * Mathf.PI * (v.boss ? 2.4f : 4.2f);
        const float HopGravity = 22f;   // 建议: snappier than real gravity, so a bounce is quick and light

        // 12-12 (QR, review round 9): Integrate the bounce separately so replay can refresh placement without stepping it twice.
        void Wobble(PetView v, float dt)
        {
            float w = Omega(v), z = .15f;   // 建议 damping ratio: rings three or four times, settles within a second
            for (int i = 0; i < 3; i++)
            {
                float h = dt / 3;
                v.squishVel += (-w * w * v.squish - 2 * z * w * v.squishVel) * h;
                v.squish += v.squishVel * h;
            }
            var j = v.squish; float st = v.stretch;
            // a squeeze along one axis bulges the other two by half as much, so the body keeps its volume
            var scale = new Vector3(1 - j.x + .5f * (j.y + j.z) - st * .45f, 1 - j.y + .5f * (j.x + j.z) - st * .3f, 1 - j.z + .5f * (j.x + j.y) + st);
            v.jelly.localScale = Vector3.Max(scale, Vector3.one * .55f);

            if (v.hop > 0 || v.hopVel > 0)
            {
                v.hopVel -= HopGravity * dt; v.hop += v.hopVel * dt;
                if (v.hop <= 0) { if (v.hopVel < -.6f) v.squishVel.y += -v.hopVel * .55f; v.hop = 0; v.hopVel = 0; }   // lands with a squish
            }
            float yaw = 0, roll = 0, pitch = v.lean;
            v.twirlCool -= dt;
            if (v.twirl > 0)
            {
                v.twirl = Mathf.Max(0, v.twirl - dt);
                float k = 1 - v.twirl / TwirlTime; k = 1 - (1 - k) * (1 - k) * (1 - k);
                yaw = 360f * k;
            }
            if (v.dizzy > 0)
            {
                v.dizzy = Mathf.Max(0, v.dizzy - dt);
                float fade = Mathf.Clamp01(v.dizzy / .6f), a = Time.time * 8.5f;
                roll += Mathf.Sin(a) * 10 * fade; pitch += Mathf.Cos(a) * 5 * fade;   // 建议: a woozy circle, degrees
            }
            // 12-12 (QR, review round 9): Finish the pose before projecting the bounds.
            v.jelly.localRotation = Quaternion.Euler(pitch, yaw, roll);
        }

        // 12-12 (QR, review round 9): Replay may move holders again after Update. Always start from the current feet, never the last pose.
        internal void PlacePets(Camera cam)
        {
            var right = cam ? Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized : transform.right;
            // 12-12 (QR, review round 9): Idle, aiming and entrance poses need no ellipse projections or pair checks.
            bool moving = hitGlow && hitGlow.enabled;
            foreach (var p in pets) if (p.stretch > 0 && p.holder.gameObject.activeInHierarchy) { moving = true; break; }
            float pixels = cam && moving ? cam.pixelHeight * .5f * cam.projectionMatrix.m11 : 0;
            foreach (var p in pets)
            {
                p.screen.z = 0;
                if (!p.jelly || !p.holder.gameObject.activeInHierarchy) continue;
                p.jelly.localPosition = SideOffset(p, right) + Vector3.up * p.hop;
                if (p.setback != Vector3.zero)
                {
                    p.setback = ClearStep(p, p.setback);
                    p.jelly.position += p.setback;
                }
                if (!cam || !moving) { p.lastPos = p.holder.position; continue; }
                ProjectPet(p, cam, pixels);
                var step = p.holder.position - p.lastPos;
                p.travel = step == Vector3.zero ? Vector2.zero : (Vector2)(p.screen - cam.WorldToScreenPoint(p.centre - step));
                p.lastPos = p.holder.position;
            }
            if (!cam) return;
            // 12-12 (QR, review round 9): A second pass accounts for changed perspective and adjacent partners. Only the first anticipates motion 建议
            for (int pass = 0; moving && pass < 2; pass++)
                for (int i = 0; i < pets.Count; i++)
                    for (int j = i + 1; j < pets.Count; j++)
                        Separate(pets[i], pets[j], cam, pass == 0);
            UpdateHitGlow(cam, Time.time);
            foreach (var pair in calmUis)
            {
                var at = pair.Key.jelly.position; at.y = transform.position.y + .103f;
                pair.Value.root.position = at;
            }
        }

        // 12-12 (QR, review round 9): Project the oriented bounds as an ellipsoid so a turning box's empty corners don't push pets apart.
        static void ProjectPet(PetView p, Camera cam, float pixels)
        {
            p.centre = p.jelly.position + Vector3.up * (p.height * .5f);
            p.axes = new Vector2(p.boss ? Gale.BossR : Gale.PetR, p.height * .5f);
            if (p.skin)
            {
                var box = p.skin.localBounds;
                var matrix = p.skin.localToWorldMatrix;
                p.centre = matrix.MultiplyPoint3x4(box.center);
                var transpose = matrix.transpose;
                p.axes.x = Vector3.Scale(transpose.MultiplyVector(cam.transform.right), box.extents).magnitude;
                p.axes.y = Vector3.Scale(transpose.MultiplyVector(cam.transform.up), box.extents).magnitude;
            }
            p.screen = cam.WorldToScreenPoint(p.centre);
            if (p.screen.z > 0) p.axes *= pixels / (cam.orthographic ? 1 : p.screen.z);
        }

        // 12-12 (QR, review round 9): A plush head is roughly half the projected height. Leave a quarter of the smaller head clear 建议
        static float HeadGap(PetView a, PetView b) => .25f * Mathf.Min(a.axes.y, b.axes.y);

        // 12-12 (QR, review round 9): Prefer the actual hitter during hit-stop, then the launching pet or faster sliding partner.
        void Separate(PetView a, PetView b, Camera cam, bool anticipate)
        {
            if (a.screen.z <= 0 || b.screen.z <= 0) return;
            bool hit = hitGlow && hitGlow.enabled && (glowSource == a && glowTarget == b || glowSource == b && glowTarget == a);
            if (!hit && a.stretch == 0 && b.stretch == 0) return;
            var mover = a.stretch >= b.stretch ? a : b;
            if (hit) mover = glowSource;
            else if (a.stretch > 0 && a.windTrail && a.windTrail.emitting) mover = a;
            else if (b.stretch > 0 && b.windTrail && b.windTrail.emitting) mover = b;
            Vector2 delta = a.screen - b.screen;
            float distance = delta.magnitude;
            // 12-12 (QR, review round 9): For coincident centres, back up along the last approach instead of flipping to a random side.
            var axis = distance > 0 ? delta / distance : (b.travel - a.travel).normalized;
            if (axis == Vector2.zero) axis = Vector2.left;
            float clear = a.Reach(axis) + b.Reach(axis) + HeadGap(a, b);
            float push = clear - distance;

            // 12-12 (QR, review round 9): Round the stop over 80 ms of approach, bounded to half the contact distance. Never ease below the gap 建议
            float closing = anticipate ? -Vector2.Dot(a.travel - b.travel, axis) : 0;
            float ease = Time.deltaTime > 0 ? .5f * Mathf.Clamp(closing * GapEase / Time.deltaTime, 0, clear) : 0;
            if (push <= -ease) return;
            if (push < ease) push = (push + ease) * (push + ease) / (4 * ease);

            // 12-12 (QR, review round 9): Intersect the corrected pixel ray at the original body height. Leave the holder and hop untouched.
            var ray = cam.ScreenPointToRay(mover.screen + (Vector3)axis * (mover == a ? push : -push));
            if (ray.direction.y >= 0) return;
            var desired = ray.GetPoint((mover.centre.y - ray.origin.y) / ray.direction.y);
            var step = ClearStep(mover, desired - mover.centre);
            mover.setback += step;
            mover.jelly.position += step;
            mover.centre += step;
            float depth = mover.screen.z;
            mover.screen = cam.WorldToScreenPoint(mover.centre);
            if (!cam.orthographic && mover.screen.z > 0) mover.axes *= depth / mover.screen.z;
        }

        // 12-12 (QR, review round 9): Clip the visual step to the rim and the near edge of each rock, allowing a pet to move away.
        Vector3 ClearStep(PetView p, Vector3 step)
        {
            step.y = 0;
            float length = step.magnitude;
            if (step == Vector3.zero) return Vector3.zero;
            var dir = transform.InverseTransformDirection(step / length);
            var feet = transform.InverseTransformPoint(p.jelly.position); feet.y = 0;
            float radius = p.boss ? Gale.BossR : Gale.PetR;
            float rim = fieldRadius - radius, along = Vector3.Dot(feet, dir);
            float limit = Mathf.Sqrt(along * along + Mathf.Max(0, rim * rim - feet.sqrMagnitude)) - along;
            foreach (var (at, reach) in keepClear)
            {
                var to = at - feet;
                float forward = Vector3.Dot(to, dir);
                if (forward <= 0) continue;
                float chord = (reach + radius) * (reach + radius) - (to.sqrMagnitude - forward * forward);
                if (chord > 0) limit = Mathf.Min(limit, forward - Mathf.Sqrt(chord));
            }
            return step * Mathf.Clamp01(limit / length);
        }

        // 12-12 (QQ, Antigravity round 8 #8): 按镜头方向投影模型宽度，双方各挪四分之一身宽 建议
        Vector3 SideOffset(PetView pet, Vector3 screenRight)
        {
            float radius = pet.boss ? Gale.BossR : Gale.PetR;
            float halfWidth = radius;
            if (pet.skin)
            {
                var axis = pet.skin.localToWorldMatrix.transpose.MultiplyVector(screenRight);
                var extents = pet.skin.localBounds.extents;
                halfWidth = Mathf.Abs(axis.x) * extents.x + Mathf.Abs(axis.y) * extents.y + Mathf.Abs(axis.z) * extents.z;
                var footprint = pet.skin.bounds.extents;
                radius = Mathf.Max(radius, new Vector2(footprint.x, footprint.z).magnitude);
            }
            var side = pet.foe ? screenRight : -screenRight;
            var localSide = transform.InverseTransformDirection(side);
            var feet = pet.holder.localPosition; feet.y = 0;
            float shift = halfWidth * .5f, rim = Mathf.Max(0, fieldRadius - radius);
            if ((feet + localSide * shift).sqrMagnitude > rim * rim) shift = Mathf.Min(shift, rim - feet.magnitude);
            foreach (var (at, reach) in keepClear)
            {
                var toProp = at - feet;
                if (Vector3.Dot(localSide, toProp) > 0) shift = Mathf.Min(shift, toProp.magnitude - reach - radius);
            }
            return pet.holder.InverseTransformDirection(side) * Mathf.Max(0, shift);
        }

        // rocks give a little too when a pet bounces off them
        readonly List<(Transform t, Vector3 scale)> rockViews = new List<(Transform, Vector3)>();
        float[] rockSquish = new float[0], rockVel = new float[0];
        public void KnockRock(int index, float amount)
        {
            if (index < 0 || index >= rockViews.Count || !rockViews[index].t) return;
            rockVel[index] += amount * 2 * Mathf.PI * 5.5f;
        }

        public static void Act(PetView v, string act)
        {
            v.pose++;
            if (v.boss) PetClips.Guardian(v.anim, act switch { "hit" => "hurt", "attack" => "fog_cast", _ => act });
            else if (v.anim) PetClips.Play(v.anim, act, .12f);
        }

        public void Soothe(PetView pet, float speed)
        {
            if (pet.reaction != null) StopCoroutine(pet.reaction);
            Act(pet, "hit");
            pet.reaction = StartCoroutine(Settle(pet, speed, pet.pose));
        }

        IEnumerator Settle(PetView pet, float speed, int pose)
        {
            if (pet.boss)
            {
                yield return new WaitForSeconds(.5f);
                pet.reaction = null;
                if (pet.pose == pose) BackToMove(pet);
                yield break;
            }
            bool relaxed = false;
            Sigh(pet, .12f);   // 12-06 (QB-3): stands tall, then sinks and rings soft; readable on rigs without either clip
            for (float t = 0; t < .66f && pet.pose == pose; t += Time.deltaTime * speed)
            {
                if (!relaxed && t >= .13f)
                {
                    PetClips.Play(pet.anim, "eat", .16f); // head dips and tail settles; the biped rigs sit
                    relaxed = true;
                }
                yield return null;
            }
            pet.reaction = null;
            if (pet.pose == pose) BackToMove(pet);
        }

        public static void BackToMove(PetView v)
        {
            if (v.boss) { Act(v, "hover"); return; }
            if (v.anim && v.anim.runtimeAnimatorController && v.anim.HasState(0, Animator.StringToHash("Move")))
            { v.anim.speed = 1; v.anim.CrossFadeInFixedTime("Move", .2f, 0); }
        }

        // ---- shot preview ----
        void BuildAim()
        {
            aimRoot = PropFx.Child(transform, "aim", Vector3.zero);
            var dash = new Mesh { name = "tapered brush dash" };
            dash.vertices = new[] { new Vector3(-.34f,-.50f), new Vector3(-.50f,.03f), new Vector3(0,.50f),
                new Vector3(.50f,.03f), new Vector3(.34f,-.50f), new Vector3(-.25f,-.32f,-.01f),
                new Vector3(0,.35f,-.01f), new Vector3(.25f,-.32f,-.01f) };
            dash.triangles = new[] { 0,1,2, 0,2,4, 4,2,3, 5,6,7 };
            Color edge = new Color(.29f, .47f, .41f);
            dash.colors = new[] { edge, edge, edge, edge, edge, PropFx.Cream, Color.white, PropFx.Cream };
            dash.RecalculateBounds(); arenaOwned.Add(dash);
            for (int i = 0; i < 48; i++)
            {
                var r = Stamp(aimRoot, "dot", Solid, Color.white, Vector3.one, dash);
                r.gameObject.SetActive(false); dots.Add(r);
            }
            band = new GameObject("pull band").AddComponent<LineRenderer>(); band.transform.SetParent(aimRoot, false);
            band.sharedMaterial = Solid; band.widthMultiplier = .07f; band.numCapVertices = 4;
            band.shadowCastingMode = ShadowCastingMode.Off; band.receiveShadows = false; band.enabled = false;
            SetPullBand();

            shooterRing = Stamp(transform, "shooter ring", Solid, new Color(.62f, .38f, .20f), Vector3.one, Arc(0, 1, .66f, .84f)).transform;
            Stamp(shooterRing, "warm band", Solid, new Color(1, .81f, .44f), Vector3.one, Arc(0, 1, .69f, .81f)).transform.localPosition = Vector3.back * .006f;
            shooterRing.gameObject.SetActive(false);
            landing = Stamp(aimRoot, "wind landing", Soft, new Color(1, .84f, .57f, .58f), Vector3.one * 1.08f).transform;
            landing.localRotation = Quaternion.Euler(90, 0, 0);
            Stamp(landing, "landing edge", Soft, new Color(.32f, .53f, .47f, .73f), Vector3.one, Arc(0, 1, .32f, .49f)).transform.localPosition = Vector3.back * .006f;
            landing.gameObject.SetActive(false);
        }

        public void SetShooter(PetView me)
        {
            if (shooterRing.parent == me.holder) return;
            shooterRing.SetParent(me.holder, false); shooterRing.localPosition = Vector3.up * .10f;
            shooterRing.localRotation = Quaternion.Euler(90, 0, 0); shooterRing.gameObject.SetActive(true);
        }

        void DrawDashes(List<GV> path, int budget, bool partner, ref int used)
        {
            float total = 0;
            for (int i = 1; i < path.Count; i++) total += (path[i] - path[i - 1]).Len;
            float walked = 0, next = partner ? .30f : .77f;
            float spacing = Mathf.Max(.39f, (total - next) / Mathf.Max(1, budget - 1));
            int limit = Mathf.Min(dots.Count, used + budget);
            for (int i = 1; i < path.Count && used < limit; i++)
            {
                var step = path[i] - path[i - 1]; float length = step.Len;
                walked += length;
                if (walked < next || length < .0001f) continue;
                var at = path[i] - step * ((walked - next) / length);
                next += spacing;
                var r = dots[used++]; r.gameObject.SetActive(true);
                r.transform.SetPositionAndRotation(W(at, .12f), transform.rotation * Quaternion.Euler(90, Mathf.Atan2(step.x, step.y) * Mathf.Rad2Deg, 0));
                float taper = Mathf.Lerp(1, .7f, i / (float)(path.Count - 1));
                r.transform.localScale = new Vector3(.175f * taper, .29f * taper, 1);
                PropFx.Tint(r, new Color(1, 1, 1, partner ? .70f : 1));
            }
        }

        void Mark(ref Renderer mark, string shape, Vector3 at, Color ink)
        {
            if (!mark)
            {
                bool link = shape == "link";
                if (link && !linkLoop) linkLoop = Arc(0, 1, .30f, .51f);
                mark = Stamp(aimRoot, shape + " aim mark", link ? Solid : PropFx.Ink(shape), ink, Vector3.one * .62f);
                if (link)
                {
                    // Two interlocking loops on a single dark backing.
                    var loops = mark.transform;
                    var first = Stamp(loops, "link", Solid, ink, new Vector3(.54f, .32f, 1), linkLoop);
                    var second = Stamp(loops, "link", Solid, ink, first.transform.localScale, linkLoop);
                    first.transform.localPosition = new Vector3(-.14f, -.07f, -.01f);
                    second.transform.localPosition = new Vector3(.14f, .07f, -.01f);
                    first.transform.localRotation = second.transform.localRotation = Quaternion.Euler(0, 0, 28);
                    first.sortingOrder = second.sortingOrder = 4; mark.enabled = false;
                }
                var back = Stamp(mark.transform, "ink backing", Soft, new Color(.23f, .21f, .26f, .92f), Vector3.one * 1.46f);
                back.transform.localPosition = Vector3.forward * .02f; back.sortingOrder = 2;
                mark.sortingOrder = 3;
            }
            if (!activeMarks.Contains(mark))
            {
                activeMarks.Add(mark); mark.gameObject.SetActive(true);
                mark.transform.position = at; mark.transform.rotation = Camera.main.transform.rotation;
                PropFx.Tint(mark, ink);
            }
            else if (ink == PropFx.Gold) PropFx.Tint(mark, ink);
        }

        public void ShowAim(GaleState g, GaleShot shot, List<PetView> team, List<PetView> foes, Vector3 pullWorld)
        {
            foreach (var mark in activeMarks) mark.gameObject.SetActive(false);
            activeMarks.Clear();
            int used = 0;
            // Leave enough strokes for both relay paths, even on a long tailwind shot.
            int reserve = shot.hits.Exists(h => h.kind == "mate") ? (team.Count - 1) * 8 : 0;
            DrawDashes(shot.path, dots.Count - reserve, false, ref used);
            foreach (var h in shot.hits)
            {
                if (h.kind == "body" && !g.foes[h.index].fled)
                {
                    var pet = foes[h.index]; var hitter = g.b.me.mons[h.by < 0 ? g.b.me.active : h.by];
                    bool strong = !h.blocked && Gale.ElementFactor(hitter.element, g.foes[h.index].mon.element) > 1;
                    // 12-05 (R7-N02): hollow while it's only a prediction; the solid heart flies only on real contact
                    // 12-12 (QQ, Antigravity round 8 #8): 预测心形跟随画面里的头顶。
                    Mark(ref pet.aimMark, "heartline", pet.Head + Vector3.up * .31f,
                        strong ? PropFx.Gold : new Color(1, .70f, .77f));
                }
            }
            for (int slot = 0; slot < team.Count; slot++)
            {
                if (slot == g.b.me.active || !shot.hits.Exists(h => h.kind == "mate" && (h.index == slot || h.by == slot))) continue;
                var pet = team[slot];
                DrawDashes(shot.partners[slot], 8, true, ref used);
                // 12-12 (QQ, Antigravity round 8 #8): 接力标记对齐队友的可见轮廓。
                Mark(ref pet.aimMark, "link", pet.Head + Vector3.up * .31f, new Color(.72f, 1, .89f));
            }
            for (int i = 0; i < g.orbs.Count; i++)
            {
                var orb = g.orbs[i];
                // Boss light is swept per party member. In ordinary battles TakeOrbs samples only the shooter's path.
                bool picked = g.Boss ? shot.orbsTaken.Exists(t => t.orb == orb) : shot.path.Exists(p => (p - orb.p).Len < Gale.PetR + Gale.OrbR);
                if (picked) Mark(ref orbMarks[i], "star", W(orb.p, 1.02f), PropFx.Gold);
            }
            for (int i = used; i < dots.Count; i++) dots[i].gameObject.SetActive(false);
            landing.position = W(shot.end, .10f); landing.gameObject.SetActive(true);
            band.enabled = true;
            band.SetPosition(0, team[g.b.me.active].holder.position + Vector3.up * .25f);
            band.SetPosition(1, pullWorld + Vector3.up * .25f);
        }

        void SetPullBand()
        {
            band.positionCount = 2; band.numCornerVertices = 0;
            band.startColor = new Color(1, .97f, .86f, .25f); band.endColor = new Color(1, .97f, .86f, .85f);
        }

        // 12-05 (WP-2C): the pull band supplies the bright centre; one wider, translucent line softens its edges.
        public void ShowRail(List<GV> path)
        {
            if (path.Count < 2) { HideAim(); return; }
            if (!railGlow)
            {
                railGlow = Instantiate(band, aimRoot); railGlow.name = "rail glow";
                railGlow.widthMultiplier = .24f; railGlow.numCornerVertices = 4;
                railGlow.startColor = railGlow.endColor = new Color(.59f, .96f, 1, .42f);
                railGlow.sortingOrder = band.sortingOrder - 1;
            }
            band.startColor = new Color(.85f, 1, .98f); band.endColor = new Color(1, .98f, .78f);
            band.numCornerVertices = 4;
            band.positionCount = railGlow.positionCount = path.Count;
            for (int i = 0; i < path.Count; i++)
            {
                var at = W(path[i], .18f);
                railGlow.SetPosition(i, at); band.SetPosition(i, at + Vector3.up * .01f);
            }
            band.enabled = railGlow.enabled = true;
        }

        public void HideAim()
        {
            foreach (var d in dots) d.gameObject.SetActive(false);
            if (railGlow && railGlow.enabled) { railGlow.enabled = false; SetPullBand(); }
            foreach (var mark in activeMarks) mark.gameObject.SetActive(false);
            activeMarks.Clear();
            band.enabled = false; landing.gameObject.SetActive(false);
        }

        // One fixed mesh per fill: reveal triangle pairs without allocating geometry as the ring grows.
        public void CalmRing(PetView foe, int calm)
        {
            if (foe == null || !foe.holder) return;
            if (!calmUis.TryGetValue(foe, out var ui))
            {
                var root = PropFx.Child(transform, "calm ring", Vector3.zero);
                root.rotation = Quaternion.Euler(90, 0, 0); root.localScale = Vector3.one * foe.circleScale;
                // 12-07 night (GPT round 4 #7: "thick charcoal hoops pull the eye off the animals and make them look mounted
                // on counters"): a thin, faint track; the pink fill is the one crisp coloured edge 建议 (was .66–.81, alpha .72)
                Stamp(root, "track", Solid, new Color(.40f, .28f, .31f, .34f), Vector3.one, Arc(0, 1, .695f, .785f));
                var mesh = Arc(0, 1, .705f, .775f);
                var fill = Stamp(root, "fill", Solid, Color.white, Vector3.one, mesh);
                fill.transform.localPosition = Vector3.back * .008f;
                ui = new CalmUi { root = root, fill = mesh, renderer = fill, segments = (int)mesh.GetIndexCount(0) / 6, shown = calm };
                calmUis.Add(foe, ui);
            }
            ui.root.gameObject.SetActive(true);
            ui.shown = Mathf.MoveTowards(ui.shown, calm, Time.deltaTime * 105);
            int drawn = Mathf.RoundToInt(ui.shown * ui.segments / Gale.CalmMax);
            if (drawn == ui.drawn) return;
            ui.drawn = drawn; ui.renderer.enabled = drawn > 0;
            var part = ui.fill.GetSubMesh(0); part.indexCount = drawn * 6;
            ui.fill.SetSubMesh(0, part, MeshUpdateFlags.DontRecalculateBounds);
            PropFx.Tint(ui.renderer, drawn == ui.segments ? new Color(1, .76f, .79f) : new Color(1, .57f, .66f));
        }

        public void HideCalmRing(PetView foe)
        {
            if (foe != null && calmUis.TryGetValue(foe, out var ui) && ui.root) ui.root.gameObject.SetActive(false);
        }

        // a dashed circle on the ground round a calm wild pet: "draw a circle round it"
        public void CircleHint(PetView foe, bool on)
        {
            if (foe == null) return;
            if (!circleHints.TryGetValue(foe, out var hint) && on)
            {
                hint = new GameObject("circle hint").transform; hint.SetParent(transform, false);
                for (int i = 0; i < 14; i++)
                {
                    var seg = new GameObject("dash").AddComponent<MeshFilter>(); seg.transform.SetParent(hint, false);
                    seg.sharedMesh = Arc(i / 14f, i / 14f + .045f, 1.02f, 1.12f);
                    seg.transform.localRotation = Quaternion.Euler(90, 0, 0);
                    var r = seg.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterial = Solid; r.shadowCastingMode = ShadowCastingMode.Off;
                    PropFx.Tint(r, new Color(1, .93f, .62f, .9f));
                }
                circleHints[foe] = hint;
            }
            if (!hint) return;
            hint.gameObject.SetActive(on);
            if (!on) return;
            hintPulse += Time.deltaTime;
            hint.position = foe.holder.position + Vector3.up * .05f;
            hint.localScale = Vector3.one * (1 + .06f * Mathf.Sin(hintPulse * 4)) * foe.circleScale;
            hint.Rotate(0, Time.deltaTime * 40, 0, Space.World);
        }

        // a flat ring from `from` to `to` (0..1 of a turn, starting at the top and going clockwise as seen from the front)
        Mesh Arc(float from, float to, float inner, float outer)
        {
            var m = new Mesh { name = "arc", hideFlags = HideFlags.DontSave }; arenaOwned.Add(m);
            int seg = Mathf.Max(2, Mathf.CeilToInt((to - from) * 64));
            var v = new Vector3[(seg + 1) * 2]; var uv = new Vector2[v.Length]; var tri = new int[seg * 6];
            for (int i = 0; i <= seg; i++)
            {
                float t = Mathf.Lerp(from, to, i / (float)seg) * Mathf.PI * 2;
                var d = new Vector3(Mathf.Sin(t), Mathf.Cos(t), 0);
                v[i * 2] = d * inner; v[i * 2 + 1] = d * outer;
                uv[i * 2] = new Vector2(0, .5f); uv[i * 2 + 1] = new Vector2(1, .5f);
                if (i == seg) break;
                int k = i * 6, a = i * 2;
                tri[k] = a; tri[k + 1] = a + 1; tri[k + 2] = a + 2; tri[k + 3] = a + 1; tri[k + 4] = a + 3; tri[k + 5] = a + 2;
            }
            m.vertices = v; m.uv = uv; m.triangles = tri; m.RecalculateBounds();
            return m;
        }
    }
}
