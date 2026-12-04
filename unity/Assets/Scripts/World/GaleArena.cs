// The 「乘风」 battle stage (docs/23): a small round islet floating over the cloud sea, made with the same terrain and grass
// as the real islands, with a rim of stones to bounce off, a few rocks, and the battle's wind shown three ways: the grass
// leans with it (WindField), streaks of air and a few leaves drift along it, and the aiming line bends with it.
// Field coordinates (Rules/Gale.cs): x to the right of the screen, y away from the camera; the islet's centre is (0, 0).
using System.Collections.Generic;
using Lingmu.Rules;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public class GaleArena : MonoBehaviour
    {
        public const float PetHeight = 1.4f;    // pets stand taller here than on the islands so they read on a phone screen
        const int Tiles = 19;                   // the islet's terrain grid (1 m tiles)

        public class PetView
        {
            public Transform holder, model; public Animator anim; public string species; public float height;
            public bool speedParam; public float squash, circleScale = 1; public Vector3 lastPos;
        }

        IslandTerrain terrain;
        ParticleSystem streaks, leaves;
        ParticleSystem fogRing, litStars;
        readonly Dictionary<GaleBody, Transform> fogViews = new Dictionary<GaleBody, Transform>();
        public int FogCount => fogViews.Count;
        readonly List<Renderer> dots = new List<Renderer>();
        readonly List<(Transform t, float phase, float size)> puffs = new List<(Transform, float, float)>();
        readonly List<(Transform t, float baseYaw)> flags = new List<(Transform, float)>();
        readonly List<Object> arenaOwned = new List<Object>();
        MeshRenderer ribbonRenderer;
        Material ribbonMat;
        class CalmUi { public Transform root; public MeshFilter fill; public Renderer renderer; public float shown = -1; }
        Transform aimRoot, powerRing;
        MeshFilter powerFill;
        Renderer powerRenderer;
        LineRenderer band, railGlow;
        readonly Dictionary<PetView, CalmUi> calmUis = new Dictionary<PetView, CalmUi>();
        readonly Dictionary<PetView, Transform> circleHints = new Dictionary<PetView, Transform>();
        float hintPulse;
        static Material Soft => PropFx.Ink("dot");
        static Material Solid => PropFx.Ink("white");

        public Vector3 W(GV p, float up = 0) => transform.TransformPoint(new Vector3(p.x, up, p.y));
        public GV F(Vector3 world) { var l = transform.InverseTransformPoint(world); return new GV(l.x, l.z); }

        public static GaleArena Build(Vector3 origin, GaleState g)
        {
            var go = new GameObject("gale arena"); go.transform.position = origin;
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

            // Delicate translucent wind-ribbon boundary around the bounce radius (replaces the heavy cotton-ball ring)
            BuildWindRibbon(g.field.radius);

            // Rustic wooden rim posts with small pastel wind pennants, perimeter shrubs & edge pebbles outside the bounce ring
            var rnd = new System.Random(seed);
            var cedar = new Color(.64f, .47f, .33f);
            Color[] flagColors = { new Color(.94f, .86f, .64f), new Color(.89f, .55f, .47f), new Color(.65f, .82f, .88f) };
            int postCount = 11;
            for (int i = 0; i < postCount; i++)
            {
                float ang = (i + .25f + (float)rnd.NextDouble() * .45f) / postCount * Mathf.PI * 2f;
                float rr = g.field.radius + .22f + (float)rnd.NextDouble() * .14f;
                var localPos = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * rr;
                float h = .36f + (float)rnd.NextDouble() * .14f;
                var post = PropFx.Piece(transform, "rim post", localPos + Vector3.up * (h * .46f), new Vector3(.085f, h * .5f, .085f), cedar, PrimitiveType.Cylinder);
                post.transform.localRotation = Quaternion.Euler(((float)rnd.NextDouble() - .5f) * 8f, 0, ((float)rnd.NextDouble() - .5f) * 8f);
                if (i % 2 == 0)
                {
                    var pivot = new GameObject("wind flag").transform;
                    pivot.SetParent(transform, false);
                    pivot.localPosition = localPos + Vector3.up * (h * .86f);
                    var cloth = PropFx.Piece(pivot, "pennant", new Vector3(0, 0, .16f), new Vector3(.02f, .12f, .32f), flagColors[i % flagColors.Length]);
                    cloth.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                    flags.Add((pivot, 0f));
                }
            }
            for (int i = 0; i < 6; i++)
            {
                float ang = (i + .4f + (float)rnd.NextDouble() * .35f) / 6f * Mathf.PI * 2f;
                float edgeR = RadiusAt(ang) - .35f;
                if (edgeR <= g.field.radius + .28f) continue;
                var pos = W(new GV(Mathf.Cos(ang), Mathf.Sin(ang)) * edgeR, 0);
                if (i % 2 == 0)
                    ModelLibrary.Place("shrub", transform, pos, .44f + (float)rnd.NextDouble() * .14f, true, (float)rnd.NextDouble() * 360f);
                else
                    StoneKit.ShoreStones(transform, pos, seed * 19 + i * 43);
            }

            // Distant floating mini-islets & visible cloud banks around the horizon so the arena reads as high above the cloud sea
            var isletSpots = new[]
            {
                (new Vector3(-7.6f, -1.45f, 8.2f), 1.45f, true),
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

            // Sparse, soft low-alpha drifting wisps under the cliff rim + lower cloud shelf cards for aerial depth
            for (int i = 0; i < 14; i++)
            {
                float ang = (i + (float)rnd.NextDouble() * .5f) / 14f * Mathf.PI * 2f;
                var p = new GV(Mathf.Cos(ang), Mathf.Sin(ang)) * (g.field.radius + .75f + (float)rnd.NextDouble() * .6f);
                var q = PropFx.Piece(transform, "rim wisp", Vector3.zero, Vector3.one, Color.white, PrimitiveType.Quad);
                var r = q.GetComponent<Renderer>(); r.sharedMaterial = PropFx.Ink("mist");
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                float size = 1.25f + .65f * (float)rnd.NextDouble();
                q.transform.position = W(p, -.28f + (float)rnd.NextDouble() * .28f);
                PropFx.Tint(r, new Color(1, .98f, .94f, .28f + .10f * (float)rnd.NextDouble()));
                puffs.Add((q.transform, (float)rnd.NextDouble() * 6.3f, size));
            }
            for (int i = 0; i < 8; i++)
            {
                float ang = (i + (float)rnd.NextDouble() * .4f) / 8f * Mathf.PI * 2f;
                var p = new GV(Mathf.Cos(ang), Mathf.Sin(ang)) * (7.2f + (float)rnd.NextDouble() * 3.4f);
                var q = PropFx.Piece(transform, "deep cloud", Vector3.zero, Vector3.one, Color.white, PrimitiveType.Quad);
                var r = q.GetComponent<Renderer>(); r.sharedMaterial = PropFx.Ink("mist");
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                float size = 4.6f + (float)rnd.NextDouble() * 2.6f;
                q.transform.position = W(p, -1.7f - (float)rnd.NextDouble() * 1.9f);
                PropFx.Tint(r, new Color(.91f, .95f, 1f, .52f));
                puffs.Add((q.transform, (float)rnd.NextDouble() * 6.3f, size));
            }

            for (int i = 0; i < g.field.rocks.Count; i++)
            {
                var rk = g.field.rocks[i];
                var rock = StoneKit.Rock(transform, W(rk.p, -.05f), seed * 7 + i * 31, rk.r * 2.15f);
                rock.name = "rock " + i;
                ContactShadow.AddStatic(rock, .85f);
            }
            if (g.Boss) BuildLighthouse(g);
            BuildWind(); BuildAim(); SetWind(g.field.wind);
        }

        void BuildLighthouse(GaleState g)
        {
            // 12-05 (WP-3B): the painted fan shares its apex, heading and reach with the rules.
            var beam = PropFx.Child(transform, "灯塔光束", new Vector3(Gale.BeamApex.x, .055f, Gale.BeamApex.y));
            beam.localRotation = Quaternion.Euler(90, 0, 0);
            float heading = Mathf.Atan2(Gale.BeamDir.x, Gale.BeamDir.y) / (2 * Mathf.PI), half = Gale.BeamAngle / 720f;
            var fan = Arc(null, heading - half, heading + half, 0, Gale.BeamLength);
            arenaOwned.Add(fan); beam.gameObject.AddComponent<MeshFilter>().sharedMesh = fan;
            var floor = beam.gameObject.AddComponent<MeshRenderer>(); floor.sharedMaterial = Solid;
            floor.shadowCastingMode = ShadowCastingMode.Off; floor.receiveShadows = false;
            PropFx.Tint(floor, new Color(1, .81f, .43f, .48f));

            foreach (var cloud in g.fog)
            {
                var root = PropFx.Child(transform, "雾团", new Vector3(cloud.p.x, .43f, cloud.p.y)); fogViews.Add(cloud, root);
                for (int i = 0; i < 3; i++)
                {
                    var offset = Quaternion.Euler(0, i * 120f, 0) * Vector3.forward * .19f;
                    var puff = PropFx.Piece(root, "雾", offset, new Vector3(.78f, .78f + .07f * i, .74f), Color.white, PrimitiveType.Sphere);
                    var r = puff.GetComponent<Renderer>(); r.sharedMaterial = PropFx.Ink("mist");
                    r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                    PropFx.Tint(r, new Color(.74f, .79f, .85f, .83f));
                }
            }
            fogRing = Emitter("守护雾环", PropFx.Ink("mist"), 10);
            fogRing.transform.position = W(g.Foe.body.p, .58f);
            var main = fogRing.main; main.startSize = .85f; main.startLifetime = 2; main.startColor = new Color(.7f, .75f, .82f, .62f);
            var shape = fogRing.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = Gale.BossR;
            shape.scale = Vector3.one; shape.radiusThickness = .08f; shape.rotation = new Vector3(90, 0, 0);
            var emission = fogRing.emission; emission.rateOverTime = 4;
            fogRing.Play();
            litStars = PropFx.Emitter(transform, "star", .04f);
        }

        public void BreakFog(GaleBody cloud)
        {
            if (!fogViews.TryGetValue(cloud, out var root)) return;
            fogViews.Remove(cloud); Destroy(root.gameObject);
            if (FogCount == 0) fogRing.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        public void LitTrail(PetView pet)
        {
            PropFx.Emit(litStars, pet.holder.position + Vector3.up * .38f, Vector3.up * .32f, PropFx.Gold, .16f, .52f);
        }

        void BuildWindRibbon(float radius)
        {
            var go = new GameObject("wind ribbon");
            go.transform.SetParent(transform, false);
            const int seg = 72;
            var verts = new Vector3[(seg + 1) * 2];
            var uvs = new Vector2[verts.Length];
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
                if (i == seg) continue;
                int b = i * 2, k = i * 6;
                tris[k] = b; tris[k + 1] = b + 2; tris[k + 2] = b + 1;
                tris[k + 3] = b + 1; tris[k + 4] = b + 2; tris[k + 5] = b + 3;
            }
            var mesh = new Mesh { name = "wind ribbon" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            arenaOwned.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            ribbonRenderer = go.AddComponent<MeshRenderer>();
            var wShader = Shader.Find("Lingmu/FountainWater");
            if (wShader)
            {
                ribbonMat = new Material(wShader) { name = "wind ribbon mat" };
                ribbonMat.SetColor("_ShallowColor", new Color(0.90f, 0.96f, 1.0f, 0.36f));
                ribbonMat.SetColor("_HighlightColor", new Color(1.0f, 0.99f, 0.94f, 0.66f));
                ribbonMat.SetFloat("_ScrollSpeed", 0.9f);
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
            streaks = Emitter("wind streaks", Soft, 70);
            var r = streaks.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = .0f; r.lengthScale = 9f;
            var main = streaks.main; main.startLifetime = 1.5f; main.startSize = .07f; main.startColor = new Color(1, 1, 1, .5f);
            var em = streaks.emission; em.enabled = true; em.rateOverTime = 16;
            leaves = Emitter("wind leaves", PropFx.Ink("leaf"), 30);
            var lm = leaves.main; lm.startLifetime = 2.6f; lm.startSize = new ParticleSystem.MinMaxCurve(.09f, .15f);
            lm.startColor = new ParticleSystem.MinMaxGradient(new Color(.55f, .78f, .35f), new Color(.95f, .86f, .45f));
            lm.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var le = leaves.emission; le.enabled = true; le.rateOverTime = 2.2f;
            var rot = leaves.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-3, 3);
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
            WindField.Set(new Vector2(d.x, d.y), .05f + .03f * s, 1.6f + .5f * s);
            float flagYaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
            for (int i = 0; i < flags.Count; i++)
            {
                float y = flagYaw + Mathf.Sin(i * 1.7f) * 8f;
                flags[i] = (flags[i].t, y);
                if (flags[i].t) flags[i].t.localRotation = Quaternion.Euler(0, y, 0);
            }
            foreach (var ps in new[] { streaks, leaves })
            {
                if (!ps) continue;
                var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
                float k = ps == streaks ? 1.7f * s : 1.0f * s;
                v.x = new ParticleSystem.MinMaxCurve(d.x * k); v.y = new ParticleSystem.MinMaxCurve(ps == leaves ? -.05f : 0);
                v.z = new ParticleSystem.MinMaxCurve(d.y * k);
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

        // the cloud rim breathes a little and always faces the camera
        void LateUpdate()
        {
            var cam = Camera.main; if (!cam) return;
            float t = Time.time;
            foreach (var (pt, ph, size) in puffs)
            {
                pt.rotation = Quaternion.LookRotation(pt.position - cam.transform.position, Vector3.up);
                pt.localScale = Vector3.one * size * (1 + .05f * Mathf.Sin(t * 1.3f + ph));
            }
            for (int i = 0; i < flags.Count; i++)
                if (flags[i].t) flags[i].t.localRotation = Quaternion.Euler(0, flags[i].baseYaw + Mathf.Sin(t * 5.2f + i * 1.4f) * 9f, 0);
            foreach (var cloud in fogViews.Values) cloud.Rotate(0, 24f * Time.deltaTime, 0);
        }

        // ---- pets ----
        public PetView Spawn(string species, GV at, GV facing, bool boss = false)
        {
            var holder = new GameObject("pet " + species).transform; holder.SetParent(transform, false);
            holder.position = W(at);
            float h = PetHeight * (species is "starbear" or "shark" ? 1.1f : 1f);
            if (boss) h *= Gale.BossR / Gale.PetR;
            var model = ModelLibrary.Place("pet_" + species, holder, holder.position, h, true, 0).transform;
            var v = new PetView { holder = holder, model = model, species = species, height = h, anim = model.GetComponentInChildren<Animator>(), lastPos = holder.position };
            if (boss)
            {
                v.circleScale = 1.45f;
                foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>()) PropFx.Tint(r, new Color(.69f, .76f, .86f));
            }
            if (v.anim && v.anim.runtimeAnimatorController)
            {
                v.anim.applyRootMotion = false;
                foreach (var p in v.anim.parameters) if (p.name == "Speed" && p.type == AnimatorControllerParameterType.Float) v.speedParam = true;
            }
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
            if (v.speedParam)
            {
                var (param, rate) = PetClips.Stride(v.species, Mathf.Min(speed, 6f), v.height);
                v.anim.SetFloat("Speed", param); v.anim.speed = rate;
            }
            float stretch = Mathf.Clamp01(speed / 12f) * .16f;
            v.squash = Mathf.MoveTowards(v.squash, 0, Time.deltaTime * 2.5f);
            float sq = v.squash;
            v.holder.localScale = new Vector3(1 - stretch * .45f + sq * .6f, 1 - stretch * .3f - sq, 1 + stretch - sq * .3f);
        }

        public static void Rest(PetView v)
        {
            if (v.speedParam) { v.anim.SetFloat("Speed", 0); v.anim.speed = 1; }
            v.holder.localScale = Vector3.one;
        }

        public static void Act(PetView v, string act) { if (v.anim) PetClips.Play(v.anim, act, .12f); }

        public static void BackToMove(PetView v)
        {
            if (v.anim && v.anim.runtimeAnimatorController && v.anim.HasState(0, Animator.StringToHash("Move")))
            { v.anim.speed = 1; v.anim.CrossFadeInFixedTime("Move", .2f, 0); }
        }

        // ---- aiming: a dotted line along the predicted path, the pull band and a power ring under the pet ----
        void BuildAim()
        {
            aimRoot = new GameObject("aim").transform; aimRoot.SetParent(transform, false);
            for (int i = 0; i < 46; i++)
            {
                var q = PropFx.Piece(aimRoot, "dot", Vector3.zero, Vector3.one * .15f, Color.white, PrimitiveType.Quad);
                var r = q.GetComponent<Renderer>(); r.sharedMaterial = Soft; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                q.transform.localRotation = Quaternion.Euler(90, 0, 0); q.SetActive(false); dots.Add(r);
            }
            band = new GameObject("pull band").AddComponent<LineRenderer>(); band.transform.SetParent(aimRoot, false);
            band.sharedMaterial = Solid; band.widthMultiplier = .07f; band.numCapVertices = 4;
            band.shadowCastingMode = ShadowCastingMode.Off; band.receiveShadows = false; band.enabled = false;
            SetPullBand();
            powerRing = new GameObject("power ring").transform; powerRing.SetParent(aimRoot, false);
            powerRing.localRotation = Quaternion.Euler(90, 0, 0);
            powerFill = powerRing.gameObject.AddComponent<MeshFilter>();
            powerRenderer = powerRing.gameObject.AddComponent<MeshRenderer>(); powerRenderer.sharedMaterial = Solid;
            powerRenderer.shadowCastingMode = ShadowCastingMode.Off; powerRing.gameObject.SetActive(false);
        }

        // path: predicted positions (Gale.Preview); cut: last index shown; power 0..1
        public void ShowAim(PetView me, List<GV> path, int cut, float power, Vector3 pullWorld, List<GV> partner = null, int bump = 0)
        {
            int used = 0;
            void Trail(List<GV> points, int start, int end, float limit, float alpha)
            {
                float next = .55f, walked = 0;
                for (int i = start + 1; i <= end && used < dots.Count; i++)
                {
                    walked += (points[i] - points[i - 1]).Len;
                    if (walked > limit) break;
                    if (walked < next) continue;
                    next += .3f;
                    var r = dots[used++]; r.gameObject.SetActive(true);
                    r.transform.position = W(points[i], .06f);
                    float fade = 1 - (float)used / dots.Count * .55f;
                    r.transform.localScale = Vector3.one * (.16f * (.75f + .25f * fade));
                    PropFx.Tint(r, new Color(1, .98f, .9f, alpha * fade));
                }
            }
            Trail(path, 0, cut, float.PositiveInfinity, .92f);
            // 12-04 (WP-2C): a short, fainter trail shares the existing mobile dot pool.
            if (partner != null) Trail(partner, bump, partner.Count - 1, 1.5f, .45f);
            for (int i = used; i < dots.Count; i++) dots[i].gameObject.SetActive(false);
            band.enabled = true;
            var at = me.holder.position + Vector3.up * .25f; band.SetPosition(0, at); band.SetPosition(1, pullWorld + Vector3.up * .25f);
            powerRing.gameObject.SetActive(true); powerRing.position = me.holder.position + Vector3.up * .04f;
            powerFill.sharedMesh = Arc(powerFill.sharedMesh, 0, Mathf.Max(.02f, power), .62f, .74f);
            PropFx.Tint(powerRenderer, Color.Lerp(new Color(1, .96f, .84f, .8f), new Color(1, .8f, .32f, .95f), power));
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
            band.enabled = false; powerRing.gameObject.SetActive(false);
        }

        // ---- calm: a ring over each wild pet's head that fills as it calms down, with a heart in it ----
        public void CalmRing(PetView foe, int calm)
        {
            if (foe == null || !foe.holder) return;
            if (!calmUis.TryGetValue(foe, out var ui))
            {
                var root = new GameObject("calm ring").transform; root.SetParent(transform, false);
                var back = new GameObject("track").AddComponent<MeshFilter>(); back.transform.SetParent(root, false);
                back.sharedMesh = Arc(null, 0, 1, .2f, .29f);
                var br = back.gameObject.AddComponent<MeshRenderer>(); br.sharedMaterial = Solid; br.shadowCastingMode = ShadowCastingMode.Off;
                PropFx.Tint(br, new Color(.24f, .2f, .17f, .45f));
                var fill = new GameObject("fill").AddComponent<MeshFilter>(); fill.transform.SetParent(root, false);
                fill.transform.localPosition = new Vector3(0, 0, -.005f);
                var ren = fill.gameObject.AddComponent<MeshRenderer>(); ren.sharedMaterial = Solid; ren.shadowCastingMode = ShadowCastingMode.Off;
                var heart = new GameObject("heart").AddComponent<SpriteRenderer>(); heart.transform.SetParent(root, false);
                heart.sprite = UI.UiKit.Kit("heart"); heart.transform.localPosition = new Vector3(0, 0, -.01f);
                if (heart.sprite) heart.transform.localScale = Vector3.one * (.26f / Mathf.Max(.01f, heart.sprite.bounds.size.x));
                ui = new CalmUi { root = root, fill = fill, renderer = ren, shown = -1 };
                calmUis[foe] = ui;
            }
            ui.root.gameObject.SetActive(true);
            ui.root.position = foe.holder.position + Vector3.up * (foe.height + .42f);
            var cam = Camera.main; if (cam) ui.root.rotation = Quaternion.LookRotation(ui.root.position - cam.transform.position, cam.transform.up);
            if (ui.shown != calm)
            {
                ui.shown = calm; float f = Mathf.Clamp01(calm / (float)Gale.CalmMax);
                ui.fill.sharedMesh = Arc(ui.fill.sharedMesh, 0, Mathf.Max(.001f, f), .2f, .29f, true);
                PropFx.Tint(ui.renderer, f >= 1 ? new Color(1, .82f, .3f) : Color.Lerp(new Color(1, .62f, .7f), new Color(1, .78f, .45f), f));
            }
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
                    seg.sharedMesh = Arc(null, i / 14f, i / 14f + .045f, 1.02f, 1.12f, true);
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
        static Mesh Arc(Mesh m, float from, float to, float inner, float outer, bool clockwise = true)
        {
            if (!m) m = new Mesh { name = "arc", hideFlags = HideFlags.DontSave };
            int seg = Mathf.Max(2, Mathf.CeilToInt((to - from) * 64));
            var v = new Vector3[(seg + 1) * 2]; var tri = new int[seg * 6];
            for (int i = 0; i <= seg; i++)
            {
                float t = Mathf.Lerp(from, to, i / (float)seg) * Mathf.PI * 2;
                var d = new Vector3(Mathf.Sin(t) * (clockwise ? 1 : -1), Mathf.Cos(t), 0);
                v[i * 2] = d * inner; v[i * 2 + 1] = d * outer;
                if (i == seg) break;
                int k = i * 6, a = i * 2;
                tri[k] = a; tri[k + 1] = a + 1; tri[k + 2] = a + 2; tri[k + 3] = a + 1; tri[k + 4] = a + 3; tri[k + 5] = a + 2;
            }
            m.Clear(); m.vertices = v; m.triangles = tri; m.RecalculateBounds();
            return m;
        }
    }
}
