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
        const int Tiles = 17;                   // the islet's terrain grid (1 m tiles)

        public class PetView
        {
            public Transform holder, model; public Animator anim; public string species; public float height;
            public bool speedParam; public float squash; public Vector3 lastPos;
        }

        IslandTerrain terrain;
        ParticleSystem streaks, leaves;
        readonly List<Renderer> dots = new List<Renderer>();
        readonly List<(Transform t, float phase, float size)> puffs = new List<(Transform, float, float)>();
        Transform aimRoot, powerRing, calmRoot, circleHint;
        MeshFilter powerFill, calmFill;
        Renderer powerRenderer, calmRenderer;
        LineRenderer band;
        float shownCalm = -1, hintPulse;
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
            // the islet: land within a slightly wobbly circle a little wider than the stone rim, all of it level
            float landR = g.field.radius + .45f; int seed = g.seed;
            float c = Tiles * .5f;
            var shape = new IslandShape
            {
                cols = Tiles, rows = Tiles, seed = 4000 + seed % 997,
                land = (x, y) =>
                {
                    float dx = x + .5f - c, dy = y + .5f - c, ang = Mathf.Atan2(dy, dx);
                    float r = landR + .12f * Mathf.Sin(ang * 3 + seed % 7) + .08f * Mathf.Sin(ang * 5 + seed % 11);
                    return dx * dx + dy * dy <= r * r;
                },
            };
            shape.levelGround.Add(new RectInt(0, 0, Tiles, Tiles));
            var ground = new GameObject("islet"); ground.SetActive(false);
            ground.transform.SetParent(transform, false); ground.transform.localPosition = new Vector3(-c, 0, c);
            terrain = ground.AddComponent<IslandTerrain>(); terrain.shape = shape; ground.SetActive(true);
            var grass = ground.AddComponent<GrassField>(); grass.terrain = terrain; grass.seed = seed; grass.flowersPerTile = .3f;

            // the rim: a ring of soft cloud puffs on the islet's edge, the wall a shot bounces off ("撞到云边弹回来")
            var rnd = new System.Random(seed);
            int n = Mathf.RoundToInt(2 * Mathf.PI * g.field.radius / .42f);
            for (int i = 0; i < n; i++)
            {
                float ang = (i + (float)rnd.NextDouble() * .4f) / n * Mathf.PI * 2;
                for (int layer = 0; layer < 2; layer++)
                {
                    var p = new GV(Mathf.Cos(ang), Mathf.Sin(ang)) * (g.field.radius + (layer == 0 ? .3f : .05f));
                    var q = PropFx.Piece(transform, "cloud puff", Vector3.zero, Vector3.one, Color.white, PrimitiveType.Quad);
                    var r = q.GetComponent<Renderer>(); r.sharedMaterial = PropFx.Ink("mist");
                    r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                    float size = (layer == 0 ? .95f : .62f) * (.85f + .3f * (float)rnd.NextDouble());
                    q.transform.position = W(p, layer == 0 ? .34f : .24f);
                    PropFx.Tint(r, layer == 0 ? new Color(1, 1, 1, .95f) : new Color(1, .98f, .94f, .9f));
                    puffs.Add((q.transform, (float)rnd.NextDouble() * 6.3f, size));
                }
            }
            for (int i = 0; i < g.field.rocks.Count; i++)
            {
                var rk = g.field.rocks[i];
                var rock = StoneKit.Rock(transform, W(rk.p, -.05f), seed * 7 + i * 31, rk.r * 2.15f);
                rock.name = "rock " + i;
            }
            BuildWind(); BuildAim(); SetWind(g.field.wind);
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

        void OnDestroy() => WindField.Clear();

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
        }

        // ---- pets ----
        public PetView Spawn(string species, GV at, GV facing)
        {
            var holder = new GameObject("pet " + species).transform; holder.SetParent(transform, false);
            holder.position = W(at);
            float h = PetHeight * (species is "starbear" or "shark" ? 1.1f : 1f);
            var model = ModelLibrary.Place("pet_" + species, holder, holder.position, h, true, 0).transform;
            var v = new PetView { holder = holder, model = model, species = species, height = h, anim = model.GetComponentInChildren<Animator>(), lastPos = holder.position };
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
            band.sharedMaterial = Solid; band.positionCount = 2; band.widthMultiplier = .07f; band.numCapVertices = 4;
            band.shadowCastingMode = ShadowCastingMode.Off; band.receiveShadows = false; band.enabled = false;
            band.startColor = new Color(1, .97f, .86f, .25f); band.endColor = new Color(1, .97f, .86f, .85f);
            powerRing = new GameObject("power ring").transform; powerRing.SetParent(aimRoot, false);
            powerRing.localRotation = Quaternion.Euler(90, 0, 0);
            powerFill = powerRing.gameObject.AddComponent<MeshFilter>();
            powerRenderer = powerRing.gameObject.AddComponent<MeshRenderer>(); powerRenderer.sharedMaterial = Solid;
            powerRenderer.shadowCastingMode = ShadowCastingMode.Off; powerRing.gameObject.SetActive(false);
        }

        // path: predicted positions (Gale.Preview); cut: last index shown; power 0..1
        public void ShowAim(PetView me, List<GV> path, int cut, float power, Vector3 pullWorld)
        {
            float step = .3f, next = .55f, walked = 0; int used = 0;
            for (int i = 1; i <= cut && used < dots.Count; i++)
            {
                walked += (path[i] - path[i - 1]).Len;
                if (walked < next) continue;
                next += step;
                var r = dots[used++]; r.gameObject.SetActive(true);
                r.transform.position = W(path[i], .06f);
                float fade = 1 - (float)used / dots.Count * .55f;
                r.transform.localScale = Vector3.one * (.16f * (.75f + .25f * fade));
                PropFx.Tint(r, new Color(1, .98f, .9f, .92f * fade));
            }
            for (int i = used; i < dots.Count; i++) dots[i].gameObject.SetActive(false);
            band.enabled = true;
            var at = me.holder.position + Vector3.up * .25f; band.SetPosition(0, at); band.SetPosition(1, pullWorld + Vector3.up * .25f);
            powerRing.gameObject.SetActive(true); powerRing.position = me.holder.position + Vector3.up * .04f;
            powerFill.sharedMesh = Arc(powerFill.sharedMesh, 0, Mathf.Max(.02f, power), .62f, .74f);
            PropFx.Tint(powerRenderer, Color.Lerp(new Color(1, .96f, .84f, .8f), new Color(1, .8f, .32f, .95f), power));
        }

        public void HideAim()
        {
            foreach (var d in dots) d.gameObject.SetActive(false);
            band.enabled = false; powerRing.gameObject.SetActive(false);
        }

        // ---- calm: a ring over the wild pet's head that fills as it calms down, with a heart in it ----
        public void CalmRing(PetView foe, int calm)
        {
            if (!calmRoot)
            {
                calmRoot = new GameObject("calm ring").transform; calmRoot.SetParent(transform, false);
                var back = new GameObject("track").AddComponent<MeshFilter>(); back.transform.SetParent(calmRoot, false);
                back.sharedMesh = Arc(null, 0, 1, .2f, .29f);
                var br = back.gameObject.AddComponent<MeshRenderer>(); br.sharedMaterial = Solid; br.shadowCastingMode = ShadowCastingMode.Off;
                PropFx.Tint(br, new Color(.24f, .2f, .17f, .45f));
                calmFill = new GameObject("fill").AddComponent<MeshFilter>(); calmFill.transform.SetParent(calmRoot, false);
                calmFill.transform.localPosition = new Vector3(0, 0, -.005f);
                calmRenderer = calmFill.gameObject.AddComponent<MeshRenderer>(); calmRenderer.sharedMaterial = Solid; calmRenderer.shadowCastingMode = ShadowCastingMode.Off;
                var heart = new GameObject("heart").AddComponent<SpriteRenderer>(); heart.transform.SetParent(calmRoot, false);
                heart.sprite = UI.UiKit.Kit("heart"); heart.transform.localPosition = new Vector3(0, 0, -.01f);
                if (heart.sprite) heart.transform.localScale = Vector3.one * (.26f / Mathf.Max(.01f, heart.sprite.bounds.size.x));
            }
            calmRoot.position = foe.holder.position + Vector3.up * (foe.height + .42f);
            var cam = Camera.main; if (cam) calmRoot.rotation = Quaternion.LookRotation(calmRoot.position - cam.transform.position, cam.transform.up);
            if (shownCalm != calm)
            {
                shownCalm = calm; float f = Mathf.Clamp01(calm / (float)Gale.CalmMax);
                calmFill.sharedMesh = Arc(calmFill.sharedMesh, 0, Mathf.Max(.001f, f), .2f, .29f, true);
                PropFx.Tint(calmRenderer, f >= 1 ? new Color(1, .82f, .3f) : Color.Lerp(new Color(1, .62f, .7f), new Color(1, .78f, .45f), f));
            }
        }

        // a dashed circle on the ground round a calm wild pet: "draw a circle round it"
        public void CircleHint(PetView foe, bool on)
        {
            if (!circleHint && on)
            {
                circleHint = new GameObject("circle hint").transform; circleHint.SetParent(transform, false);
                for (int i = 0; i < 14; i++)
                {
                    var seg = new GameObject("dash").AddComponent<MeshFilter>(); seg.transform.SetParent(circleHint, false);
                    seg.sharedMesh = Arc(null, i / 14f, i / 14f + .045f, 1.02f, 1.12f, true);
                    seg.transform.localRotation = Quaternion.Euler(90, 0, 0);
                    var r = seg.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterial = Solid; r.shadowCastingMode = ShadowCastingMode.Off;
                    PropFx.Tint(r, new Color(1, .93f, .62f, .9f));
                }
            }
            if (!circleHint) return;
            circleHint.gameObject.SetActive(on);
            if (!on) return;
            hintPulse += Time.deltaTime;
            circleHint.position = foe.holder.position + Vector3.up * .05f;
            circleHint.localScale = Vector3.one * (1 + .06f * Mathf.Sin(hintPulse * 4));
            circleHint.Rotate(0, Time.deltaTime * 40, 0, Space.World);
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
