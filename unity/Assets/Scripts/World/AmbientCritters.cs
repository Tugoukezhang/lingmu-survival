// 12-05 P16 (written by GPT to my spec, reviewed): butterflies over the grass by day, fireflies near trees and grass at
// night, on every island with painted ground. Pure decoration; one Update drives them all.
using System.Collections.Generic;
using Lingmu.Game;
using Lingmu.Rules;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Random = System.Random;

namespace Lingmu.World
{
    [DisallowMultipleComponent]
    public sealed class AmbientCritters : MonoBehaviour
    {
        const float Tau = 2f * Mathf.PI;
        const float PhoneShare = 2f / 3f, PhasePeriod = 0.5f, FadeTime = 1.5f, VisibleScale = 0.5f; // 建议
        const int GrassTries = 200, GrassSites = 16, SitesPerCrown = 2, ParticleCap = 40; // 建议
        // 12-05 (round-3 review: "fireflies float up in the sky like white noise"): keep them grass to low-branch high
        const float CrownRadius = 2.5f, GlowLow = 0.25f, GlowHigh = 1.15f, GlowDrift = 0.09f; // 建议
        // one wing is a square quad, like its texture (Textures/Critters/butterfly_wing: hinge on the left edge)
        // 12-05 (round-3 review: "the butterflies are near invisible"): 0.3 m still lost itself in the flowers
        const float HalfSpan = 0.2f, HalfChord = HalfSpan * .5f; // 建议：翼展 0.4 米（比真蝴蝶大得多，手机上才看得见）
        const float RoamRadius = 3f, CruiseSpeed = 0.6f, LowY = 0.35f, HighY = 1.3f; // 建议
        const float ShyRange = 1.6f, ShyTime = 2f, ShySpeed = 1.6f, ShyHeight = 2f, ShyLead = 1.5f; // 建议
        const float PlanPeriod = 0.2f, NoiseRate = 0.27f, SeekGain = 1.6f, TurnGain = 5f; // 建议
        const float BobHeight = 0.035f, BobHz = 0.85f, MinHeadingSq = 0.000025f; // 建议
        const float HalfOpen = 34f, FlapSweep = 49f, BeatRunMin = 2.4f, BeatRunMax = 5.8f; // 建议

        static readonly Color[] Tints =
        {
            // 12-05 review: the first pastel tints on the near-white wing vanished against the grass at game-camera distance
            new Color(1f, 0.76f, 0.28f), // 建议：暖琥珀
            new Color(0.45f, 0.7f, 1f), // 建议：晴空蓝
            new Color(1f, 0.55f, 0.68f) // 建议：玫瑰粉
        };
        static readonly Material[] WingMaterials = new Material[Tints.Length];
        static Mesh wingMesh;
        static Material glowMaterial;
        static Texture2D fallbackWing, glowDot;

        struct Flyer
        {
            public Transform body, left, right;
            public MeshRenderer leftRenderer, rightRenderer;
            public Vector3 home, pos, goal, velocity, away;
            public float noiseX, noiseZ, phase, flapOmega, glideIn, glideLeft, shyLeft, planIn;
        }

        IslandTerrain terrain;
        Transform group;
        ParticleSystem swarm;
        readonly List<Vector3> sites = new List<Vector3>(GrassSites);
        Random rng;
        Flyer[] flyers;
        int count;
        float wingScale, flightTime, emitRate, emitCarry;
        float nextPhaseCheck = float.NegativeInfinity;
        bool ready, night, hidden, emitting;

        public int Butterflies => wingScale > VisibleScale ? count : 0;
        public int Fireflies => !hidden && swarm != null ? swarm.particleCount : 0;
        public int Count => count;                                   // for tests
        public Vector3 ButterflyAt(int i) => flyers[i].pos;           // for tests
        public void MoveHomeForTest(int i, Vector3 home)              // for tests: a butterfly in plain view
        {
            ref var f = ref flyers[i];
            f.home = home; f.pos = new Vector3(home.x, f.pos.y, home.z); f.goal = f.pos; f.velocity = Vector3.zero;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            // Also safe when entering Play mode without a domain reload.
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
            Application.quitting -= ReleaseArt;
            Application.quitting += ReleaseArt;
            for (int i = 0; i < SceneManager.sceneCount; i++) Install(SceneManager.GetSceneAt(i));
        }

        static void SceneLoaded(Scene scene, LoadSceneMode mode) => Install(scene);

        static void Install(Scene scene)
        {
            if (!scene.isLoaded) return;
            var terrains = Object.FindObjectsByType<IslandTerrain>(FindObjectsSortMode.None);
            for (int i = 0; i < terrains.Length; i++)
            {
                var t = terrains[i];
                if (t.gameObject.scene == scene && !t.TryGetComponent<AmbientCritters>(out _))
                    t.gameObject.AddComponent<AmbientCritters>();
            }
        }

        public static AmbientCritters Of(Scene s)
        {
            var all = Object.FindObjectsByType<AmbientCritters>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++) if (all[i].gameObject.scene == s) return all[i];
            return null;
        }

        void Awake() => terrain = GetComponent<IslandTerrain>();

        void Update()
        {
            var session = GameSession.I;
            if (!terrain || session == null || session.S == null) { HideAll(); return; }
            if (!ready)
            {
                if (terrain.Cols <= 0 || terrain.Rows <= 0) return;
                Build(session);
            }

            PollPhase(session);
            var battle = session.Battle;
            if (battle != null && battle.over == null) { HideAll(); return; }
            hidden = false;
            SetEmission(night && sites.Count != 0);

            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            SetWingScale(Mathf.MoveTowards(wingScale, night ? 0f : 1f, dt / FadeTime));
            if (emitting) EmitLights(dt);
            if (wingScale == 0f || count == 0) return;

            flightTime += dt;
            var player = session.player;
            bool hasPlayer = player != null;
            Vector3 playerPos = hasPlayer ? player.position : Vector3.zero;
            float turn = Mathf.Min(1f, TurnGain * dt);
            for (int i = 0; i < count; i++) Fly(ref flyers[i], dt, turn, hasPlayer, playerPos);
        }

        void PollPhase(GameSession session)
        {
            float now = Time.unscaledTime;
            if (now < nextPhaseCheck) return;
            nextPhaseCheck = now + PhasePeriod;
            night = GameTime.PhaseAt(session.S.clock) == "night";
        }

        void Build(GameSession session)
        {
            var scene = gameObject.scene;
            rng = new Random(SceneSeed(scene.name));
            string id = session.Area is { } area ? area.Id : null;
            int capacity = id == "town" ? 3 : id == "expedition" ? 5 : 6; // 建议
            emitRate = id == "town" ? 2.5f : 4f; // 建议
            if (Application.isMobilePlatform)
            {
                capacity = Mathf.CeilToInt(capacity * PhoneShare);
                emitRate *= PhoneShare;
            }

            EnsureArt();
            group = Child(transform, "ambient critters");
            flyers = new Flyer[capacity];
            for (int i = 0; i < capacity; i++) if (TryGrass(out var home)) AddButterfly(home);
            BuildSites(scene);
            BuildSwarm();
            ready = true;
        }

        // String.GetHashCode need not be the same on the next launch.
        static int SceneSeed(string name)
        {
            unchecked
            {
                int hash = 17; // 建议
                for (int i = 0; i < name.Length; i++) hash = hash * 31 + name[i]; // 建议
                return hash;
            }
        }

        float Between(float low, float high) => low + (high - low) * (float)rng.NextDouble();

        bool TryGrass(out Vector3 point)
        {
            for (int i = 0; i < GrassTries; i++)
            {
                point = HomeIslandLayout.TileToWorld(rng.Next(terrain.Cols), rng.Next(terrain.Rows));
                if (terrain.GroundAt(point) == "grass") return true;
            }
            point = default;
            return false;
        }

        static Transform Child(Transform parent, string label)
        {
            var t = new GameObject(label).transform;
            t.SetParent(parent, false);
            return t;
        }

        void AddButterfly(Vector3 home)
        {
            ref var b = ref flyers[count];
            b.home = b.pos = home;
            b.pos.y = Between(LowY + BobHeight, HighY - BobHeight);
            b.goal = b.pos;
            b.noiseX = Between(0f, 251f); b.noiseZ = Between(0f, 251f); // 建议
            b.planIn = Between(0f, PlanPeriod);
            b.phase = Between(0f, Tau);
            b.flapOmega = Tau * Between(8f, 11f); // 建议
            b.glideIn = Between(BeatRunMin, BeatRunMax);
            b.body = Child(group, "butterfly");
            b.body.position = b.pos;
            b.body.localScale = Vector3.zero;
            var mat = WingMaterials[count % WingMaterials.Length];
            b.leftRenderer = AddWing(b.body, mat, false, out b.left);
            b.rightRenderer = AddWing(b.body, mat, true, out b.right);
            count++;
        }

        static MeshRenderer AddWing(Transform body, Material mat, bool mirrored, out Transform wing)
        {
            wing = Child(body, mirrored ? "right wing" : "left wing");
            if (mirrored) wing.localScale = new Vector3(-1f, 1f, 1f);
            wing.gameObject.AddComponent<MeshFilter>().sharedMesh = wingMesh;
            var r = wing.gameObject.AddComponent<MeshRenderer>();
            Dress(r, mat);
            r.enabled = false;
            return r;
        }

        void SetWingScale(float value)
        {
            if (wingScale == value) return;
            bool show = value > 0f;
            bool toggle = show != (wingScale > 0f);
            wingScale = value;
            Vector3 scale = Vector3.one * value;
            for (int i = 0; i < count; i++)
            {
                ref var b = ref flyers[i];
                b.body.localScale = scale;
                if (toggle) b.leftRenderer.enabled = b.rightRenderer.enabled = show;
            }
        }

        void Fly(ref Flyer b, float dt, float turn, bool hasPlayer, Vector3 playerPos)
        {
            if (b.shyLeft > 0f) b.shyLeft -= dt;
            b.planIn -= dt;
            if (b.planIn <= 0f)
            {
                b.planIn = PlanPeriod;
                Plan(ref b, hasPlayer, playerPos);
            }

            // Ease between sparse field samples; the bob doesn't disturb the heading.
            float speed = b.shyLeft > 0f ? ShySpeed : CruiseSpeed;
            var desired = Vector3.ClampMagnitude((b.goal - b.pos) * SeekGain, speed);
            b.velocity = Vector3.Lerp(b.velocity, desired, turn);
            b.pos += b.velocity * dt;
            Vector3 display = b.pos;
            display.y += BobHeight * Mathf.Sin(Tau * BobHz * flightTime + b.phase);
            if (b.velocity.x * b.velocity.x + b.velocity.z * b.velocity.z > MinHeadingSq)
                b.body.SetPositionAndRotation(display, Quaternion.LookRotation(b.velocity));
            else b.body.position = display;
            Flap(ref b, dt);
        }

        void Plan(ref Flyer b, bool hasPlayer, Vector3 playerPos)
        {
            if (hasPlayer && b.shyLeft <= 0f)
            {
                Vector3 away = b.pos - playerPos;
                away.y = 0f;
                float sq = away.sqrMagnitude;
                if (sq < ShyRange * ShyRange)
                {
                    b.away = sq > MinHeadingSq ? away.normalized : new Vector3(Mathf.Cos(b.phase), 0f, Mathf.Sin(b.phase));
                    b.shyLeft = ShyTime;
                }
            }
            if (b.shyLeft > 0f)
            {
                b.goal = b.pos + b.away * ShyLead;
                b.goal.y = ShyHeight;
                // 12-12 (QS, review round 10): an escape aimed off the grass (a path, a rock, the shore) used to fall back to
                // the butterfly's home — often right where the hero stands. Swing the escape 40° at a time, either way, until
                // it lands over grass; only if none does, the home fallback below still applies. 建议
                for (int k = 1; k <= 4 && terrain.GroundAt(b.goal) != "grass"; k++)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var turned = Quaternion.AngleAxis(side * 40f * k, Vector3.up) * b.away;
                        var g = b.pos + turned * ShyLead;
                        if (terrain.GroundAt(g) != "grass") continue;
                        b.away = turned; b.goal = new Vector3(g.x, ShyHeight, g.z);
                        break;
                    }
            }
            else
            {
                float t = flightTime * NoiseRate;
                float x = 2f * Mathf.PerlinNoise(t, b.noiseX) - 1f;
                float z = 2f * Mathf.PerlinNoise(b.noiseZ, t) - 1f;
                b.goal = b.home + RoamRadius * Vector3.ClampMagnitude(new Vector3(x, 0f, z), 1f);
                b.goal.y = Mathf.Lerp(LowY + BobHeight, HighY - BobHeight, Mathf.PerlinNoise(t + b.noiseX, b.noiseZ));
            }
            // A valid destination alone wouldn't catch a path crossing an inlet.
            if (terrain.GroundAt(b.pos) != "grass" || terrain.GroundAt(b.goal) != "grass")
            {
                b.goal.x = b.home.x;
                b.goal.z = b.home.z;
            }
        }

        void Flap(ref Flyer b, float dt)
        {
            b.glideIn -= dt;
            if (b.glideLeft > 0f) { b.glideLeft -= dt; return; }
            float angle = HalfOpen;
            if (b.glideIn <= 0f)
            {
                b.glideLeft = Between(0.4f, 0.9f); // 建议
                b.glideIn = b.glideLeft + Between(BeatRunMin, BeatRunMax);
            }
            else angle += FlapSweep * Mathf.Sin(b.flapOmega * flightTime + b.phase);
            var q = Quaternion.AngleAxis(angle, Vector3.forward);
            b.right.localRotation = q;
            b.left.localRotation = new Quaternion(0f, 0f, -q.z, q.w);
        }

        void BuildSites(Scene scene)
        {
            var crowns = Foliage.Crowns;
            for (int i = 0; i < crowns.Count; i++)
            {
                var crown = crowns[i];
                if (!crown || crown.gameObject.scene != scene || !crown.gameObject.activeInHierarchy) continue;
                Vector3 trunk = crown.position;
                for (int j = 0; j < SitesPerCrown; j++)
                {
                    float a = Between(0f, Tau), r = CrownRadius * Mathf.Sqrt((float)rng.NextDouble());
                    var p = trunk + r * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    if (terrain.GroundAt(p) == null)
                    {
                        p = trunk;
                        if (terrain.GroundAt(p) == null) continue;
                    }
                    p.y = Between(GlowLow, GlowHigh);
                    sites.Add(p);
                }
            }
            for (int i = 0; i < GrassSites; i++)
            {
                if (!TryGrass(out var p)) break;
                p.y = Between(GlowLow, GlowHigh);
                sites.Add(p);
            }
        }

        void BuildSwarm()
        {
            swarm = group.gameObject.AddComponent<ParticleSystem>();
            swarm.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            Dress(swarm.GetComponent<ParticleSystemRenderer>(), glowMaterial);
            var m = swarm.main;
            m.loop = true; m.playOnAwake = false; m.useUnscaledTime = false;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            m.cullingMode = ParticleSystemCullingMode.AlwaysSimulate; // Daylight tails should age off camera too.
            m.maxParticles = ParticleCap;
            m.startSpeed = 0f; m.gravityModifier = 0f;
            m.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f); // 建议
            // 12-05 review: at the game camera's 7 m the first 6–10 cm dots were faint white specks
            m.startSize = new ParticleSystem.MinMaxCurve(0.11f, 0.17f); // 建议
            m.startColor = new Color(.82f, 1f, .38f); // 建议：黄绿（12-05 复查：原来的淡黄叠在亮处发白）
            var em = swarm.emission; em.enabled = false;
            var shape = swarm.shape; shape.enabled = false;
            var noise = swarm.noise;
            noise.enabled = true; noise.quality = ParticleSystemNoiseQuality.Low;
            noise.strength = 0.25f; noise.frequency = 0.4f; noise.scrollSpeed = 0.15f; // 建议
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), // 建议
                        new GradientAlphaKey(0.55f, 0.46f), new GradientAlphaKey(1f, 0.58f), // 建议
                        new GradientAlphaKey(0.85f, 0.78f), new GradientAlphaKey(0f, 1f) }); // 建议
            var col = swarm.colorOverLifetime; col.enabled = true; col.color = g;
        }

        void SetEmission(bool on)
        {
            if (emitting == on) return;
            emitting = on;
            emitCarry = 0f;
            if (on) swarm.Play(false);
            else swarm.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        void EmitLights(float dt)
        {
            emitCarry = Mathf.Min(ParticleCap, emitCarry + emitRate * dt);
            while (emitCarry >= 1f)
            {
                emitCarry -= 1f;
                var p = new ParticleSystem.EmitParams();
                p.position = sites[rng.Next(sites.Count)];
                p.velocity = new Vector3(Between(-GlowDrift, GlowDrift), Between(0f, GlowDrift), Between(-GlowDrift, GlowDrift));
                swarm.Emit(p, 1);
            }
        }

        void HideAll()
        {
            if (!ready || hidden) return;
            hidden = true;
            SetWingScale(0f);
            emitting = false; emitCarry = 0f;
            if (swarm) swarm.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void OnDisable() { HideAll(); nextPhaseCheck = float.NegativeInfinity; }
        void OnDestroy() { if (group) Destroy(group.gameObject); }

        static void Dress(Renderer r, Material mat)
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        static void EnsureArt()
        {
            if (wingMesh) return;
            // Both UV hinges run down local Z; only the outboard edge is mirrored.
            wingMesh = new Mesh { name = "hinged butterfly wing" };
            wingMesh.vertices = new[] { new Vector3(0f, 0f, -HalfChord), new Vector3(-HalfSpan, 0f, -HalfChord),
                                        new Vector3(-HalfSpan, 0f, HalfChord), new Vector3(0f, 0f, HalfChord) };
            wingMesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            wingMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            wingMesh.RecalculateNormals(); wingMesh.RecalculateBounds();

            var wing = Resources.Load<Texture2D>("Textures/Critters/butterfly_wing");
            if (!wing) wing = fallbackWing = MakeMask(true);
            var template = Resources.Load<Material>("Materials/TransparentUnlit");
            for (int i = 0; i < WingMaterials.Length; i++)
            {
                var mat = WingMaterials[i] = new Material(template);
                mat.SetTexture("_BaseMap", wing); mat.SetColor("_BaseColor", Tints[i]);
                mat.SetFloat("_Cull", (float)CullMode.Off);
            }
            glowDot = MakeMask(false);
            glowMaterial = new Material(Resources.Load<Material>("Materials/FxAdd"));
            glowMaterial.SetTexture("_BaseMap", glowDot);
        }

        static Texture2D MakeMask(bool wing)
        {
            int size = wing ? 64 : 32; // 建议
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                float alpha;
                if (wing)
                {
                    // Overlapping lobes meet the hinge without a rectangular seam.
                    float fx = (u - 0.46f) / 0.52f, fy = (v - 0.5f - 0.24f * u) / 0.24f; // 建议
                    float bx = (u - 0.32f) / 0.41f, by = (v - 0.44f + 0.18f * u) / 0.24f; // 建议
                    float inside = 1f - Mathf.Min(fx * fx + fy * fy, bx * bx + by * by);
                    alpha = Mathf.SmoothStep(0f, 1f, inside * 8f); // 建议
                }
                else
                {
                    float dx = 2f * u - 1f, dy = 2f * v - 1f, r2 = dx * dx + dy * dy;
                    // a bright core and a soft halo: reads as a light, not a dot
                    alpha = Mathf.Clamp01(Mathf.Exp(-r2 * 22f) + .45f * Mathf.Exp(-r2 * 4f)) * Mathf.SmoothStep(1f, .85f, Mathf.Sqrt(r2)); // 建议
                }
                pixels[y * size + x] = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, (byte)Mathf.RoundToInt(byte.MaxValue * alpha));
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = wing ? "soft butterfly wing" : "firefly glow",
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            tex.SetPixels32(pixels); tex.Apply(true, true);
            return tex;
        }

        // Keep the cache across visits, but release only art we actually created.
        static void ReleaseArt()
        {
            for (int i = 0; i < WingMaterials.Length; i++) { Object.Destroy(WingMaterials[i]); WingMaterials[i] = null; }
            Object.Destroy(glowMaterial); glowMaterial = null;
            Object.Destroy(wingMesh); wingMesh = null;
            Object.Destroy(fallbackWing); fallbackWing = null;
            Object.Destroy(glowDot); glowDot = null;
        }
    }
}
