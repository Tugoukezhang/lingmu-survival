// 2026-12-23 (Claude, owner: "宠物进化动画没有修，现在还是沿用老的，质量差了点"): the place where a companion grows up, in the round.
// A small green islet over the cloud sea at dusk. The pet lights up from its paws and floats; petals of light rise under it and close to a bud,
// like a lotus that goes to sleep; three heartbeats, and at each the bud glows through: a shape inside, and it is no longer the same shape; a breath
// held; it opens, day breaks over the clouds, and the grown form drops out of the light, lands and shakes itself. The set hangs far below the islands on the layer of the pet stages, under a lamp of its own,
// so it looks the same at noon, at night and in the rain. Pose(t) places everything for the second `t`; the UI (EvolveCeremony) owns
// the clock, the words and the result card.
// 12-24 (Claude, owner: "进化的时候会出现穿模的情况"): the cocoon was a heap of cloud cards; they cut through the pet and one flew past the lens. Now the pet is
// scaled to fit the bud with room to spare (Fit), and nothing solid ever stands between it and the lens.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Lingmu.World
{
    [DefaultExecutionOrder(260)]
    public sealed class EvolutionStage : MonoBehaviour
    {
        // the beats of the show, seconds
        public const float Kindle = .95f, Lift = 1.35f, Wrap = 2.15f, Closed = 3.10f, Burst = 5.05f, Land = 5.50f, Rest = 6.25f;
        public static readonly float[] Beats = { 3.30f, 3.92f, 4.42f };
        const float Facing = -6;             // degrees: a little past the lens, which comes from the right
        const int Layer = 29, Petals = 10, Rows = 15, Across = 9, Motes = 48, Signs = 26, Dust = 11;

        public RenderTexture Picture { get; private set; }
        public bool Ready { get; private set; }
        // Where the pet stands on the screen when the card is shown: -.5 left edge .. .5 right edge.
        public float Aside = -.17f;

        Transform set, young, grown, blob;
        Camera cam;
        Light lamp, sun;
        bool sunWas;
        Camera world; int worldMask; CameraClearFlags worldClear;
        Color sky0, equator0, ground0; AmbientMode mode0; Vector4 tone0;
        static readonly int NightTone = Shader.PropertyToID("_LingmuNightTone");
        Material glow, petals, bank, heaven, cards, near;
        Mesh bud; Vector3 fitYoung, fitGrown;       // x: scale that fits the bud, y: height of the middle of the body, z: how far the middle lies ahead
        Color tint;
        int school;
        float tallYoung, tallGrown;
        float clock;
        int beat;
        bool woke, burst, landed;
        Animator dancer;
        MaterialPropertyBlock ink;

        static readonly int Rise = Shader.PropertyToID("_Rise"), Way = Shader.PropertyToID("_Way"), Floor = Shader.PropertyToID("_Floor"), Tall = Shader.PropertyToID("_Tall"),
            Inflate = Shader.PropertyToID("_Inflate"), Candle = Shader.PropertyToID("_Candle"), Pulse = Shader.PropertyToID("_Pulse"), Glow = Shader.PropertyToID("_Glow"),
            Dawn = Shader.PropertyToID("_Dawn"), Halo = Shader.PropertyToID("_Halo"), Rays = Shader.PropertyToID("_Rays"), Heart = Shader.PropertyToID("_Heart"), Clock = Shader.PropertyToID("_Clock"),
            Core = Shader.PropertyToID("_Core"), Pull = Shader.PropertyToID("_Pull");

        // school: the battle's numbering (0 fire, 1 water, 2 light, 3 dark, 4 forest, 5 none). body: metres for one unit of the model.
        public static EvolutionStage Create(string youngKey, float youngBody, string grownKey, float grownBody, Color tint, int school)
        {
            if (!ModelLibrary.HasModel(youngKey) || !ModelLibrary.HasModel(grownKey)) return null;
            var s = new GameObject("evolution stage").AddComponent<EvolutionStage>();
            s.tint = tint; s.school = school; s.Build(youngKey, youngBody, grownKey, grownBody);
            return s;
        }

        // ---------------------------------------------------------------- the set
        Material Paint(int job, int queue, BlendMode src = BlendMode.One, BlendMode dst = BlendMode.Zero, bool z = true, bool both = false)
        {
            var m = new Material(Resources.Load<Shader>("Shaders/EvolveShow")) { name = "evolve " + job, hideFlags = HideFlags.DontSave, renderQueue = queue };
            m.SetFloat("_Job", job); m.SetFloat("_Src", (float)src); m.SetFloat("_Dst", (float)dst); m.SetFloat("_Z", z ? 1 : 0); m.SetFloat("_Cull", both ? 0 : 2);
            m.SetColor("_Tint", tint); m.SetColor("_Pale", Color.Lerp(tint.b > tint.r ? new Color(.97f, .985f, 1) : new Color(1, .985f, .90f), tint, .12f));
            return m;
        }

        void Build(string youngKey, float youngBody, string grownKey, float grownBody)
        {
            ink = new MaterialPropertyBlock();
            set = transform; set.position = new Vector3(4000, -3400, -400);
            glow = Paint(0, 2590, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha); heaven = Paint(2, 1000, z: false, both: true); cards = Paint(3, 3000, BlendMode.One, BlendMode.OneMinusSrcAlpha, false, true);
            petals = Paint(4, 3004, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, false, true); bank = SoftCloud.Paint(Color.white, Color.white, 2990, 0);

            young = Actor(youngKey, youngBody, out tallYoung); grown = Actor(grownKey, grownBody, out tallGrown);
            fitYoung = Fit(young); fitGrown = Fit(grown);
            grown.gameObject.SetActive(false);
            dancer = grown.GetComponentInChildren<Animator>(true);

            // the islet and what grows on it; the middle stays free for the paws
            float span = 7.3f * tallGrown;                                 // its near edge stays below the picture, also when the burst throws the lens back
            string land = KitMesh.Has("islet_3") ? "islet_3" : "islet_0"; var mound = KitMesh.Get(land, true);
            var isle = KitMesh.Place(land, set, set.position, 0, 1, "islet").transform;
            float size = span / Mathf.Max(.1f, mound.bounds.size.x);
            isle.localScale = Vector3.one * size;
            // 12-25 (Claude): it is a mound, .16 of a grown body high in the middle; who landed at nought stood in it up to the belly. Its turf comes to nought under the paws.
            var hill = mound.vertices; var faces = mound.GetTriangles(0);
            float Turf(float x, float z)
            {
                x /= size; z /= size; float top = float.NegativeInfinity;
                for (int i = 0; i < faces.Length; i += 3)
                {
                    Vector3 a = hill[faces[i]], b = hill[faces[i + 1]], c = hill[faces[i + 2]]; float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z); if (Mathf.Abs(d) < 1e-9f) continue;
                    float p = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d, q = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                    if (p >= -1e-4f && q >= -1e-4f && p + q <= 1.0001f) top = Mathf.Max(top, p * a.y + q * b.y + (1 - p - q) * c.y);
                }
                return float.IsInfinity(top) ? 0 : top * size;
            }
            float paws = 0; for (int i = 0; i < 6; i++) paws += Turf(.24f * tallGrown * Mathf.Cos(i * 1.0472f), .24f * tallGrown * Mathf.Sin(i * 1.0472f)) / 6;
            isle.localPosition = new Vector3(0, -paws, 0);
            var dice = new System.Random(11);
            float R(float a, float b) => Mathf.Lerp(a, b, (float)dice.NextDouble());
            for (int i = 0; i < 9; i++)
            {
                // along the far rim only; nothing between the lens and the paws
                float a = Mathf.Lerp(.30f, Mathf.PI - .30f, (i + .5f) / 9) + R(-.09f, .09f), r = tallGrown * R(1.65f, 2.25f);
                float tx = Mathf.Cos(a) * r, tz = Mathf.Sin(a) * r * .86f;
                KitMesh.Place("tuft_" + dice.Next(6), set, set.position + new Vector3(tx, Turf(tx, tz) - paws - .01f * tallGrown, tz), R(0, 360), tallGrown * R(.34f, .52f));
            }

            // the bud: its petals are drawn anew every frame (Bud)
            var flower = new GameObject("bud of light", typeof(MeshFilter), typeof(MeshRenderer)); flower.transform.SetParent(set, false);
            bud = new Mesh { name = "evolve bud", hideFlags = HideFlags.DontSave }; bud.MarkDynamic(); flower.GetComponent<MeshFilter>().sharedMesh = bud; Dress(flower.GetComponent<MeshRenderer>(), petals);
            // a sea of cloud behind the islet, and banks that lap at its foot
            for (int i = 0; i < 9; i++)
            {
                float x = (i - 4) * 1.55f + R(-.3f, .3f), z = R(5.4f, 9.5f), w = tallGrown * R(4.2f, 6.2f);
                SoftCloud.Heap(set, new Vector3(x * (1 + .10f * z), -1.75f - .10f * z + R(-.25f, .25f), z) * tallGrown, w, bank, i * 3 + 1, R(.72f, 1.0f), Layer);
            }
            for (int i = 0; i < 13; i++)
            {
                float a = 6.2832f * i / 13 + R(-.12f, .12f), w = tallGrown * R(2.4f, 3.4f);
                SoftCloud.Bank(set, new Vector3(Mathf.Cos(a) * span * R(.50f, .62f), -tallGrown * R(.98f, 1.22f), Mathf.Sin(a) * span * R(.44f, .54f)), w, bank, i, R(1.1f, 1.5f), Layer);
            }

            blob = Card("shade", new Color(.13f, .20f, .10f, .0f)).transform;
            // 12-25 (Claude): and a small dark one under each paw, or a body that stands seems to hover
            foreach (var who in new[] { young, grown }) Paws(who);

            var cg = new GameObject("camera"); cg.transform.SetParent(set, false);
            cam = cg.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.5f, .5f, .7f, 1); cam.cullingMask = 1 << Layer;
            cam.fieldOfView = 27; cam.nearClipPlane = .1f; cam.farClipPlane = 80; cam.allowHDR = false; cam.depth = -5;
            var data = cg.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false; data.antialiasing = AntialiasingMode.None; data.renderShadows = false;
            Resize();
            // the sky hangs behind everything the camera sees
            var back = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(back.GetComponent<Collider>());
            back.name = "sky"; back.transform.SetParent(cg.transform, false); back.transform.localPosition = Vector3.forward * 60;
            float high = 2 * 60 * Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad) * 1.16f;
            back.transform.localScale = new Vector3(high * cam.aspect, high, 1);
            Dress(back.GetComponent<MeshRenderer>(), heaven);

            near = new Material(cards) { hideFlags = HideFlags.DontSave, renderQueue = 3010 }; near.SetFloat("_Test", (float)CompareFunction.Always);      // light in the air is never cut off by a hummock
            for (int i = 0; i < 2; i++)
            {
                var cardsOn = new GameObject(i == 0 ? "light and wind" : "light and wind, near", typeof(MeshFilter), typeof(MeshRenderer)); cardsOn.transform.SetParent(set, false);
                var m = sheaf[i].mesh = new Mesh { name = "evolve cards", hideFlags = HideFlags.DontSave }; m.MarkDynamic(); cardsOn.GetComponent<MeshFilter>().sharedMesh = m; Dress(cardsOn.GetComponent<MeshRenderer>(), i == 0 ? cards : near);
            }

            var lg = new GameObject("lamp"); lg.transform.SetParent(set, false); lg.transform.localRotation = Quaternion.Euler(38, -32, 0);
            lamp = lg.AddComponent<Light>(); lamp.type = LightType.Directional; lamp.shadows = LightShadows.None; lamp.cullingMask = 1 << Layer;
            SetLayer(set);
            TakeLight();
            Ready = true; Pose(0);
        }

        // The coats themselves. Once a body is light from paw to crown they are put away: nothing can poke through it, and nothing is drawn twice.
        readonly Dictionary<Transform, List<Renderer>> coats = new Dictionary<Transform, List<Renderer>>();
        void Coat(Transform who, bool seen) { if (coats.TryGetValue(who, out var all) && all.Count > 0 && all[0].enabled != seen) foreach (var r in all) r.enabled = seen; }

        Transform Actor(string key, float body, out float tall)
        {
            var holder = new GameObject(key).transform; holder.SetParent(set, false);
            var model = ModelLibrary.PlacePet(key, holder, holder.position, body, 180);          // looks down -z, at the lens
            var shadow = model.GetComponent<ContactShadow>(); if (shadow) shadow.Remove();
            var an = model.GetComponentInChildren<Animator>();
            if (an) { an.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
            var b = ModelLibrary.Bounds(model); tall = Mathf.Max(.1f, b.size.y);
            // Every skin gets a second one over it, made of light, thick enough to lie outside the fur.
            var own = coats[holder] = new List<Renderer>();
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                if (r.name == "far") { r.enabled = false; continue; }
                if (r.enabled) own.Add(r);
                if (r is SkinnedMeshRenderer skin && skin.sharedMesh)
                {
                    var g = new GameObject("light"); g.transform.SetParent(skin.transform, false);
                    var s = g.AddComponent<SkinnedMeshRenderer>();
                    s.sharedMesh = skin.sharedMesh; s.bones = skin.bones; s.rootBone = skin.rootBone; s.localBounds = skin.localBounds; s.updateWhenOffscreen = true;
                    s.sharedMaterials = Same(skin.sharedMesh.subMeshCount); s.shadowCastingMode = ShadowCastingMode.Off;
                    skin.updateWhenOffscreen = true;
                }
                else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh)
                {
                    var g = new GameObject("light"); g.transform.SetParent(r.transform, false);
                    g.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh; var s = g.AddComponent<MeshRenderer>();
                    s.sharedMaterials = Same(f.sharedMesh.subMeshCount); s.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            return holder;
        }
        // The bud is an egg of these half axes, in heights of the grown form. The scale lets the box round a body stay well inside it.
        const float Girth = .68f, Height = .84f;
        Vector3 Fit(Transform who)
        {
            var b = ModelLibrary.Bounds(who.gameObject); var e = b.extents; float r = Girth * tallGrown, h = Height * tallGrown; var m = who.InverseTransformPoint(b.center);
            return new Vector3(Mathf.Min(1, .90f / Mathf.Sqrt((e.x * e.x + e.z * e.z) / (r * r) + e.y * e.y / (h * h))), m.y, m.z);
        }
        Material[] Same(int n) { var all = new Material[Mathf.Max(1, n)]; for (int i = 0; i < all.Length; i++) all[i] = glow; return all; }
        static void Dress(MeshRenderer r, Material m)
        {
            r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        GameObject Card(string name, Color c)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(g.GetComponent<Collider>()); g.name = name; g.transform.SetParent(set, false);
            g.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var m = new Material(Resources.Load<Material>("Materials/TransparentUnlit")) { hideFlags = HideFlags.DontSave, renderQueue = 2940 };      // among the see-through things, before clouds and light
            m.SetTexture("_BaseMap", Soft()); m.SetColor("_BaseColor", c); Dress(g.GetComponent<MeshRenderer>(), m); return g;
        }
        // The lowest joints of the legs, with the shade each of them throws.
        readonly List<(Transform who, Transform paw, Transform shade, float low)> paws = new List<(Transform, Transform, Transform, float)>();
        void Paws(Transform who)
        {
            var skin = who.GetComponentInChildren<SkinnedMeshRenderer>(true); if (!skin) return;
            float tall = who == young ? tallYoung : tallGrown; var ends = new List<Transform>();
            foreach (var b in skin.bones) if (b && b.position.y - set.position.y < .20f * tall && !ends.Exists(e => Vector3.ProjectOnPlane(e.position - b.position, Vector3.up).magnitude < .10f * tall)) ends.Add(b);
            foreach (var b in ends) { if (paws.Count >= 12) break; paws.Add((who, b, Card("paw shade", new Color(.08f, .13f, .07f, 0)).transform, b.position.y - set.position.y)); }
        }
        static Texture2D soft;
        static Texture2D Soft()
        {
            if (soft) return soft;
            const int n = 64; soft = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float a = Mathf.Clamp01(1 - new Vector2((x + .5f) / n * 2 - 1, (y + .5f) / n * 2 - 1).magnitude); a = a * a * (3 - 2 * a);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * a));
            }
            soft.SetPixels32(px); soft.Apply(false, true); return soft;
        }
        static void SetLayer(Transform t) { t.gameObject.layer = Layer; foreach (Transform c in t) SetLayer(c); }

        public void Resize()
        {
            float k = Application.isMobilePlatform ? .82f : 1;
            int w = Mathf.Clamp(Mathf.RoundToInt(Screen.width * k), 320, 2560), h = Mathf.Clamp(Mathf.RoundToInt(Screen.height * k), 180, 1440);
            if (Picture && Picture.width == w && Picture.height == h) return;
            if (Picture) { cam.targetTexture = null; Picture.Release(); Destroy(Picture); }
            Picture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "evolution", antiAliasing = Application.isMobilePlatform ? 2 : 4 };
            cam.targetTexture = Picture; cam.aspect = w / (float)h;
            var back = cam.transform.Find("sky");
            if (back) back.localScale = new Vector3(back.localScale.y * cam.aspect, back.localScale.y, 1);
        }

        // ---------------------------------------------------------------- light: the island's sun, sky and night are put aside
        void TakeLight()
        {
            world = Camera.main; if (world) { worldMask = world.cullingMask; worldClear = world.clearFlags; world.cullingMask = 0; world.clearFlags = CameraClearFlags.SolidColor; }
            sun = RenderSettings.sun; if (!sun) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l != lamp && l.type == LightType.Directional && l.enabled) { sun = l; break; }
            if (sun) { sunWas = sun.enabled; sun.enabled = false; }
            mode0 = RenderSettings.ambientMode; sky0 = RenderSettings.ambientSkyColor; equator0 = RenderSettings.ambientEquatorColor; ground0 = RenderSettings.ambientGroundColor;
            tone0 = Shader.GetGlobalVector(NightTone);
        }
        void GiveLightBack()
        {
            if (world) { world.cullingMask = worldMask; world.clearFlags = worldClear; world = null; }
            if (sun) { sun.enabled = sunWas; sun = null; }
            RenderSettings.ambientMode = mode0; RenderSettings.ambientSkyColor = sky0; RenderSettings.ambientEquatorColor = equator0; RenderSettings.ambientGroundColor = ground0;
            Shader.SetGlobalVector(NightTone, tone0);
        }
        void Shine(float dawn, float flare)
        {
            lamp.color = Color.Lerp(new Color(1, .93f, .93f), new Color(1, .95f, .86f), dawn);
            lamp.intensity = Mathf.Lerp(1.46f, 1.66f, dawn) + .5f * flare;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(new Color(.70f, .68f, .84f), new Color(.72f, .81f, .95f), dawn);
            RenderSettings.ambientEquatorColor = Color.Lerp(new Color(.64f, .59f, .68f), new Color(.68f, .70f, .74f), dawn);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(.48f, .45f, .50f), new Color(.54f, .52f, .48f), dawn);
            Shader.SetGlobalVector(NightTone, Vector4.zero);
        }

        // ---------------------------------------------------------------- the show
        static float Smooth(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
        static float Out(float u) { u = Mathf.Clamp01(u); return 1 - (1 - u) * (1 - u) * (1 - u); }
        static float Back(float u) { u = Mathf.Clamp01(u) - 1; return 1 + 2.4f * u * u * u + 1.4f * u * u; }
        // The beat of the heart inside: quick swell, slower fall.
        static float Throb(float t)
        {
            float p = 0; foreach (float b in Beats) { float d = t - b; if (d >= 0 && d < .5f) p = Mathf.Max(p, d < .10f ? d / .10f : 1 - (d - .10f) / .40f); }
            return p * p * (3 - 2 * p);
        }

        // Everything that happens once is told here, so a skipped show stays silent.
        public System.Action<int> OnBeat; public System.Action OnBurst, OnLand;

        public void Pose(float t)
        {
            if (!Ready) return;
            clock = t;
            float throb = Throb(t), dawn = Smooth(Burst - .02f, Burst + .75f, t);
            float hold = Smooth(Beats[2] + .28f, Burst - .04f, t) * (t < Burst ? 1 : 0);
            Shine(dawn, Mathf.Max(0, 1 - Mathf.Abs(t - Burst) / .30f));

            // --- the bud: it grows open under the paws, closes, swells at the beats, holds its breath, and opens like a flower
            float after = t - Burst, girth = Girth * tallGrown * (1 + .075f * throb) * (1 - .10f * hold), high = Height * tallGrown * (1 + .045f * throb) * (1 - .07f * hold);
            float lift = Out(Mathf.InverseLerp(Lift, Closed, t)), sway = t > Lift && t < Burst ? .020f * tallGrown * Mathf.Sin((t - Lift) * 3.1f) : 0;
            var mid = Vector3.up * (Mathf.Lerp(.5f * tallYoung, (Height + .13f) * tallGrown, lift) + sway);
            float grow = Smooth(Wrap - .42f, Wrap + .16f, t), open = 1 - Smooth(Wrap + .02f, Closed + .06f, t); open += .055f * throb;
            if (after >= 0) open = Mathf.Lerp(0, 1.22f, Out(after / .42f));
            float faded = after < 0 ? 1 : 1 - Smooth(.02f, .26f, after);

            // --- the young one: it lights up from the paws, leaves the ground and curls up in the light
            // At the first beat the shape in the light is the young one, at the second it flickers, from the third it is the grown one.
            int k = -1; for (int i = 0; i < Beats.Length; i++) if (t >= Beats[i]) k = i;
            bool other = t >= Burst || k == 2 || (k == 1 && Mathf.Repeat(t - Beats[1], .16f) < .08f && t < Beats[1] + .32f);
            if (young.gameObject.activeSelf == other) young.gameObject.SetActive(!other);
            if (grown.gameObject.activeSelf != other) grown.gameObject.SetActive(other);
            if (!woke && t >= .22f && t < Kindle) { woke = true; var an = young.GetComponentInChildren<Animator>(); if (an) PetClips.Play(an, "startle"); }
            float candle = Smooth(Closed - .45f, Closed + .05f, t);
            if (t < Burst)
            {
                var spin = Quaternion.Euler(0, Facing + 34 * Smooth(Lift, Closed, t), 0); var who = other ? grown : young; var fit = other ? fitGrown : fitYoung;
                float s = other ? fit.x : Mathf.Lerp(1, fit.x, Smooth(Wrap - .25f, Wrap + .60f, t)); s *= 1 + .045f * throb - .05f * hold;
                float held = Smooth(Lift, Wrap + .4f, t);                                                    // from standing on its paws to floating round its own middle
                who.localScale = Vector3.one * s; who.localRotation = spin;
                who.localPosition = mid - Vector3.up * (s * Mathf.Lerp(.5f * tallYoung, fit.y, held)) - spin * Vector3.forward * (s * fit.z * held);
                if (!other) Body(young, Mathf.Lerp(-.12f, 1.46f, Smooth(Kindle, Lift + .62f, t)), 1, tallYoung * s, .5f * throb, candle);
                else Body(grown, 1.5f, 1, tallGrown * s, .5f * throb, candle);
                Coat(young, t < Lift + .62f); Coat(grown, false);
            }
            else
            {
                // --- the grown one: out of the light, down, and a landing that is felt
                float fall = Mathf.InverseLerp(Burst + .10f, Land, t), full = Mathf.Lerp(fitGrown.x, 1, Back(after / .30f)), y = (1 - fall * fall) * ((Height + .13f) * tallGrown - fitGrown.x * fitGrown.y);
                float s = t - Land, squash = s < 0 ? -.05f * (1 - fall) : Mathf.Exp(-7.5f * s) * Mathf.Cos(19 * s) * .17f;
                grown.localPosition = Vector3.up * (t < Land ? y : 0);
                grown.localScale = new Vector3(1 + .52f * squash, 1 - squash, 1 + .52f * squash) * full;
                grown.localRotation = Quaternion.Euler(0, Facing, 0);
                Body(grown, Mathf.Lerp(-.10f, 1.32f, Mathf.InverseLerp(Burst + .10f, Burst + .92f, t)), -1, tallGrown, Mathf.Clamp01(1 - after / .5f), 0);
                Coat(grown, true);
            }

            float inside = t < Burst ? Smooth(Closed - .5f, Closed + .1f, t) * (.30f + .22f * Smooth(Beats[0], Beats[2], t)) + .42f * throb + .36f * hold : 1;
            petals.SetFloat(Glow, Mathf.Clamp01(inside)); petals.SetFloat(Pulse, throb); petals.SetFloat(Clock, t);
            SoftCloud.Tone(bank, Color.Lerp(new Color(.99f, .81f, .86f), new Color(1, 1, .985f), dawn), Color.Lerp(new Color(.42f, .40f, .69f), new Color(.63f, .79f, .97f), dawn));
            float tip = after < 0 ? 0 : after;
            Film(t, throb, hold);
            Bud(mid, girth, high, grow, open, faded, tip, .42f * t);
            Heavens(t, dawn, throb, hold, Mathf.Lerp(mid.y, .50f * tallGrown, Smooth(Burst + .10f, Land + .15f, t)));      // the light stays behind the pet, also when it has come down
            Air(t, mid, girth, throb, hold, inside * faded);
            Ground(t, t < Burst ? Mathf.Lerp(0, (Height + .13f) * tallGrown - .5f * tallYoung, lift) : grown.localPosition.y);

            // --- what is told once
            while (beat < Beats.Length && t >= Beats[beat]) { OnBeat?.Invoke(beat); beat++; }
            if (!burst && t >= Burst) { burst = true; OnBurst?.Invoke(); }
            if (!landed && t >= Land) { landed = true; OnLand?.Invoke(); if (dancer) PetClips.Play(dancer, "happy"); }
        }

        // Petals of light. Closed they lie on an egg, each a strip of it from the foot to the tip; opened, the same strip is bent outwards from its foot, so nothing
        // is stretched. Two rings of five, the inner one behind the gaps of the outer one. Far petals are written first.
        readonly List<Vector3> budPos = new List<Vector3>(), budNormal = new List<Vector3>(); readonly List<Vector2> budUv = new List<Vector2>(); readonly List<Color> budInk = new List<Color>(); readonly List<int> budIdx = new List<int>();
        readonly Vector3[] sheet = new Vector3[Rows * Across]; readonly int[] order = new int[Petals]; readonly float[] deep = new float[Petals];
        void Bud(Vector3 mid, float girth, float high, float grow, float open, float faded, float flown, float turned)
        {
            budPos.Clear(); budNormal.Clear(); budUv.Clear(); budInk.Clear(); budIdx.Clear();
            if (grow > .01f && faded > .01f)
            {
                var ahead = cam.transform.localRotation * Vector3.forward;
                for (int p = 0; p < Petals; p++) { float a = turned + p * 6.2832f / Petals; order[p] = p; deep[p] = -(Mathf.Cos(a) * ahead.x + Mathf.Sin(a) * ahead.z); }
                System.Array.Sort(deep, order);
                foreach (int p in order)
                {
                    bool outer = (p & 1) == 0; float az = turned + p * 6.2832f / Petals, size = outer ? 1 : .955f, wide = (outer ? .74f : .70f);
                    Vector3 away = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az)), side = new Vector3(-away.z, 0, away.x);
                    float bend = open * (outer ? 1.62f : 1.40f), curl = .55f * Mathf.Max(0, open - .25f), r = 0, y = 0, r0 = 0, y0 = 0;
                    for (int j = 0; j < Rows; j++)
                    {
                        float v = j / (Rows - 1f), phi = Mathf.Lerp(.10f, Mathf.PI - .02f, v), rc = girth * size * Mathf.Sin(phi) * (1 + .13f * Mathf.Cos(phi)), yc = -high * size * Mathf.Cos(phi);
                        // walk along the closed outline, each step turned outwards by what the petal is open here
                        float theta = bend * Mathf.SmoothStep(0, 1, v / .38f) + curl * v * v;
                        if (j == 0) { r = rc; y = yc; } else { float dr = rc - r0, dy = yc - y0, c = Mathf.Cos(theta), z = Mathf.Sin(theta); r += dr * c + dy * z; y += dy * c - dr * z; }
                        r0 = rc; y0 = yc;
                        var spine = away * r + Vector3.up * y; var face = away * Mathf.Cos(theta) - Vector3.up * Mathf.Sin(theta);
                        float half = wide * (v < .5f ? Mathf.Lerp(.62f, 1, Mathf.SmoothStep(0, 1, v / .5f)) : Mathf.Sqrt(Mathf.Max(0, 1 - Mathf.Pow((v - .5f) / .5f, 2.6f)))), flat = Mathf.Lerp(1, .55f, Mathf.Clamp01(open));
                        for (int i = 0; i < Across; i++)
                        {
                            float u = 2f * i / (Across - 1) - 1, a = u * half * flat, reach = Mathf.Max(rc, .30f * girth * open);
                            sheet[j * Across + i] = spine + side * (reach * Mathf.Sin(a) / Mathf.Max(.4f, flat)) - face * (reach * (1 - Mathf.Cos(a)));
                        }
                    }
                    int first = budPos.Count; var foot = mid - Vector3.up * high; var fly = away * (1.5f * girth * (1 - Mathf.Exp(-3.2f * flown))) + Vector3.up * (.35f * girth * flown - .5f * girth * flown * flown);
                    float melt = grow * (1 - .60f * Smooth(.02f, .30f, flown));                          // they draw together as they fade: soft flakes of light, not shards
                    for (int j = 0; j < Rows; j++) for (int i = 0; i < Across; i++)
                    {
                        int at = j * Across + i; var du = sheet[j * Across + Mathf.Min(i + 1, Across - 1)] - sheet[j * Across + Mathf.Max(i - 1, 0)]; var dv = sheet[Mathf.Min(j + 1, Rows - 1) * Across + i] - sheet[Mathf.Max(j - 1, 0) * Across + i];
                        var n = Vector3.Cross(dv, du); if (n.sqrMagnitude < 1e-12f) n = away; budNormal.Add(n.normalized);
                        budPos.Add(foot + (sheet[at] + Vector3.up * high) * melt + fly); budUv.Add(new Vector2(i / (Across - 1f), j / (Rows - 1f))); budInk.Add(new Color(outer ? 1 : 0, 0, 0, faded * Smooth(.42f, .95f, grow)));      // no tips that stick out of the grass before there is a flower

                        if (j == Rows - 1 || i == Across - 1) continue;
                        int q = first + at; budIdx.Add(q); budIdx.Add(q + Across); budIdx.Add(q + 1); budIdx.Add(q + 1); budIdx.Add(q + Across); budIdx.Add(q + Across + 1);
                    }
                }
            }
            bud.Clear(); bud.SetVertices(budPos); bud.SetNormals(budNormal); bud.SetUVs(0, budUv); bud.SetColors(budInk); bud.SetTriangles(budIdx, 0, false); bud.bounds = new Bounds(Vector3.zero, Vector3.one * 60);
        }

        void Body(Transform who, float rise, float way, float tall, float pulse, float candle)
        {
            glow.SetFloat(Candle, candle);
            glow.SetFloat(Rise, rise); glow.SetFloat(Way, way); glow.SetFloat(Floor, who.position.y); glow.SetFloat(Tall, tall);
            var fit = who == grown ? fitGrown : fitYoung; glow.SetVector(Core, who.TransformPoint(new Vector3(0, fit.y, fit.z)));
            // over the fur while the coat is there; close to the body, so its true outline is seen, once the coat has been put away
            glow.SetFloat(Inflate, tall * (clock < Burst ? Mathf.Lerp(.030f, .005f, Smooth(Lift + .62f, Lift + .95f, clock)) : .030f)); glow.SetFloat(Pull, .02f * tall);
            glow.SetFloat(Pulse, pulse); glow.SetFloat(Clock, clock);
        }

        void Film(float t, float throb, float hold)
        {
            // how much of the world stands in the picture (metres high), from where, and where the pet is in it
            float a = 1.62f * tallYoung, b = 2.45f * tallGrown, c = 2.62f * tallGrown, d = 3.0f * tallGrown, e = 1.62f * tallGrown, f = 1.55f * tallGrown;
            float view = Mathf.Lerp(a, b, Smooth(Kindle - .2f, Wrap, t)); view = Mathf.Lerp(view, c, Smooth(Wrap, Closed, t));
            view *= 1 - .055f * throb - .12f * hold;
            float turn = Mathf.Lerp(-24, 10, Smooth(.1f, Burst - .3f, t)), pitch = Mathf.Lerp(3.5f, 7.5f, Smooth(Kindle, Closed, t));
            var aim = Vector3.up * Mathf.Lerp(.56f * tallYoung, .86f * tallGrown, Smooth(Kindle, Closed, t)); float side = 0;
            if (t >= Burst)
            {
                // thrown back by the burst, then low and close as it lands, then beside the card
                float kick = Out((t - Burst) / .30f), near = Smooth(Land - .12f, Land + .24f, t), calm = Smooth(Land + .55f, Rest + .30f, t);
                view = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(c * .88f, d, kick), f, near), e, calm);
                turn = Mathf.Lerp(Mathf.Lerp(10, -27, near), -18, calm); pitch = Mathf.Lerp(Mathf.Lerp(7.5f, 1.2f, near), 3.6f, calm);
                aim = Vector3.up * (tallGrown * Mathf.Lerp(Mathf.Lerp(.86f, .53f, near), .53f, calm)); side = Aside * calm;
                turn += 5 * Mathf.Sin((t - Rest) * .32f) * Smooth(Rest, Rest + 2, t);                                  // the lens breathes while the card is read
            }
            float dist = view / (2 * Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad));
            var look = Quaternion.Euler(pitch, turn, 0); var p = aim - look * Vector3.forward * dist - look * Vector3.right * (side * view * cam.aspect);
            float jolt = t >= Burst ? Mathf.Exp(-7 * (t - Burst)) * .050f + (t >= Land ? Mathf.Exp(-10 * (t - Land)) * .020f : 0) : .006f * throb + .010f * hold;
            p += (look * new Vector3(Mathf.Sin(t * 71), Mathf.Sin(t * 83 + 1), 0)) * (jolt * tallGrown);
            cam.transform.localPosition = p; cam.transform.localRotation = look;
        }

        void Heavens(float t, float dawn, float throb, float hold, float heart)
        {
            var v = cam.WorldToViewportPoint(set.position + Vector3.up * heart);
            heaven.SetVector(Heart, new Vector4((v.x - .5f) / 1.16f * cam.aspect, (v.y - .5f) / 1.16f, cam.aspect, 0));
            heaven.SetFloat(Dawn, dawn); heaven.SetFloat(Clock, t);
            float lit = Smooth(Kindle, Closed, t);
            heaven.SetFloat(Halo, t < Burst ? .10f + .34f * lit + .34f * throb + .30f * hold : Mathf.Lerp(1.5f, .30f, Smooth(Burst, Burst + .9f, t)));
            heaven.SetFloat(Rays, t < Burst ? .10f * lit + .30f * throb + .55f * hold : Mathf.Lerp(1, .22f, Smooth(Burst + .2f, Rest, t)));
        }

        void Ground(float t, float up)
        {
            float tall = t < Burst ? tallYoung : tallGrown, y = t < Burst ? up : grown.localPosition.y, near = 1 - Mathf.Clamp01(y / (.9f * tallGrown));
            blob.localPosition = Vector3.up * .015f; blob.localScale = Vector3.one * (tall * (1.30f - .35f * (1 - near)));
            blob.GetComponent<MeshRenderer>().sharedMaterial.SetColor("_BaseColor", new Color(.10f, .17f, .10f, .40f * near));
            foreach (var (who, paw, shade, low) in paws)
            {
                bool on = who.gameObject.activeSelf; if (shade.gameObject.activeSelf != on) shade.gameObject.SetActive(on); if (!on) continue;
                float size = who == young ? tallYoung : tallGrown; var p = paw.position - set.position; float up1 = Mathf.Max(0, p.y - low * who.localScale.y) / (.35f * size);
                shade.localPosition = new Vector3(p.x, .018f, p.z); shade.localScale = Vector3.one * (size * .34f * (1 + .4f * Mathf.Clamp01(up1)));
                shade.GetComponent<MeshRenderer>().sharedMaterial.SetColor("_BaseColor", new Color(.08f, .13f, .07f, .58f * (1 - Mathf.Clamp01(up1))));
            }
        }

        // Light and small things in the air, each a card: what lies behind the heart of the bud is drawn before its petals, the rest after them.
        sealed class Sheaf
        {
            public readonly List<Vector3> pos = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<Color> col = new List<Color>(); public readonly List<int> idx = new List<int>(); public Mesh mesh;
            public void Clear() { pos.Clear(); uv.Clear(); col.Clear(); idx.Clear(); }
            public void Quad(Vector3 at, Vector3 x, Vector3 y, int shape, Color c)
            {
                int v = pos.Count; float u = shape * 4; pos.Add(at - x - y); pos.Add(at - x + y); pos.Add(at + x + y); pos.Add(at + x - y);
                uv.Add(new Vector2(u, 0)); uv.Add(new Vector2(u, 1)); uv.Add(new Vector2(u + 1, 1)); uv.Add(new Vector2(u + 1, 0));
                for (int k = 0; k < 4; k++) col.Add(c); idx.Add(v); idx.Add(v + 1); idx.Add(v + 2); idx.Add(v); idx.Add(v + 2); idx.Add(v + 3);
            }
            public void Write() { mesh.Clear(); mesh.SetVertices(pos); mesh.SetUVs(0, uv); mesh.SetColors(col); mesh.SetTriangles(idx, 0, false); mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 60); }
        }
        readonly Sheaf[] sheaf = { new Sheaf(), new Sheaf() };
        // the shapes of job 3 in the shader
        const int Round = 0, LeafShape = 1, DropShape = 2, FlameShape = 3, FlakeShape = 4, StarShape = 5, SunShape = 6, HoopShape = 7;
        // clear colours for the drawn things: the tint of the light is too pale to be read against the morning sky
        Color SignInk => school switch { 0 => new Color(1, .47f, .17f), 1 => new Color(.25f, .62f, .95f), 2 => new Color(1, .74f, .22f), 3 => new Color(.58f, .43f, .88f), 4 => new Color(.38f, .72f, .27f), 5 => new Color(.47f, .76f, .97f), _ => new Color(1, .77f, .32f) };
        int Sign => school switch { 0 => FlameShape, 1 => DropShape, 4 => LeafShape, 5 => FlakeShape, _ => StarShape };

        void Air(float t, Vector3 mid, float egg, float throb, float hold, float inside)
        {
            foreach (var s in sheaf) s.Clear();
            var view = cam.transform.localRotation; Vector3 right = view * Vector3.right, over = view * Vector3.up, ahead = view * Vector3.forward;
            Color pale = Color.Lerp(tint, Color.white, .55f), white = new Color(1, 1, .96f), warm = Color.Lerp(tint, white, .45f); float after = t - Burst, big = tallGrown;
            Color A(Color c, float a) { c.a = a; return c; }
            Sheaf Side(Vector3 at) => sheaf[Vector3.Dot(at - mid, ahead) < 0 ? 1 : 0];
            void Dot(Sheaf s, Vector3 at, float size, Color c) => s.Quad(at, right * size, over * size, Round, c);
            void Turned(Sheaf s, Vector3 at, float size, float roll, int shape, Color c) { float k = Mathf.Cos(roll), z = Mathf.Sin(roll); s.Quad(at, (right * k + over * z) * size, (over * k - right * z) * size, shape, c); }
            void Hoop(float since, float life, float from, float to, float strength)
            {
                float u = since / life; if (u < 0 || u >= 1) return; float r = big * Mathf.Lerp(from, to, Out(u)); var at = Vector3.up * (.03f * big);
                sheaf[0].Quad(at, Vector3.right * r, Vector3.forward * r, HoopShape, A(pale, strength * (1 - u) * (1 - u)));
            }

            // the light in the heart of the bud, behind the shape that sleeps in it
            if (after < 0)
            {
                float core = Smooth(Closed - .6f, Closed, t) * (.42f + .58f * throb) + .4f * hold;
                if (core > .01f) { Dot(sheaf[0], mid + ahead * (.9f * egg), egg * (1.75f + .4f * throb), A(warm, Mathf.Min(1, .35f + core))); Dot(sheaf[1], mid - ahead * (1.3f * egg), egg * 2.1f, A(warm, .26f * throb + .20f * hold)); }
                float hug = Smooth(Kindle, Wrap, t) * (1 - Smooth(Wrap + .3f, Closed, t)); if (hug > .01f) Dot(sheaf[0], mid + ahead * (.4f * tallYoung), big * .95f, A(warm, .55f * hug));
                foreach (float b in Beats) Hoop(t - b, .62f, .45f, 1.75f, .9f);
            }
            else
            {
                if (after < .95f) Turned(sheaf[0], mid + ahead * (.55f * big), big * (2.5f + .9f * after), .25f * after, SunShape, A(Color.Lerp(white, pale, .35f), Mathf.Pow(1 - after / .95f, 1.4f)));
                if (after < .60f) { float r = big * (.4f + 2.6f * Out(after / .60f)), q = 1 - after / .60f; Turned(sheaf[1], mid + ahead * (.5f * big), r, 0, HoopShape, A(white, .40f * q * q)); }      // before everything: the hill cut it to an arch
                if (after < .34f) Dot(sheaf[1], mid - ahead * big, big * 2.6f, A(Color.Lerp(white, pale, .25f), .86f * Mathf.Pow(1 - after / .34f, 1.6f)));
                Hoop(after - .04f, .75f, .4f, 2.5f, 1); Hoop(t - Land, .60f, .3f, 1.6f, .9f);
                float glowing = Mathf.Clamp01(1 - after / 1.1f); if (glowing > .01f) Dot(sheaf[0], grown.localPosition + Vector3.up * (.5f * big) + ahead * (.45f * big), big * 1.25f, A(warm, .6f * glowing));
            }

            // its light on the grass; and what the landing blows aside: low soft dust, to the sides and behind, the paws stay in sight
            if (inside > .01f && after < 0) sheaf[0].Quad(Vector3.up * (.02f * big), Vector3.right * (1.5f * big), Vector3.forward * (1.5f * big), Round, A(warm, .55f * inside));
            for (int i = 0; i < Dust; i++)
            {
                float d = t - Land, u = d / (.75f + .25f * (i % 3)), a = (-20 + 220 * (i + .5f) / Dust) * Mathf.Deg2Rad, r = big * (.34f + .95f * (1 - Mathf.Exp(-4.2f * d))); if (d < 0 || u >= 1) continue;
                float size = big * (.11f + .035f * (i % 3)) * (1 + 1.1f * Out(u)); var at = new Vector3(Mathf.Cos(a) * r, .74f * size, Mathf.Sin(a) * r * .8f);      // it touches the grass with its rim: a card that reaches into the turf ends in a hard line
                sheaf[0].Quad(at, right * (size * 1.35f), over * (size * .78f), Round, A(new Color(1, .985f, .94f), .62f * Mathf.Min(1, d * 14) * (1 - u) * (1 - u)));
            }

            // motes that rise out of the grass and are drawn into the bud; thrown out by the burst
            float pull = Smooth(Wrap, Beats[2], t), wake = Smooth(.15f, Kindle + .3f, t);
            for (int i = 0; i < Motes; i++)
            {
                float s = Mathf.Repeat(i * .61803f, 1), q = Mathf.Repeat(i * .75488f + .2f, 1), speed = .34f + .30f * q, u = Mathf.Repeat(t * speed + s, 1), a = i * 2.399f + t * (.5f + .9f * pull) * (i % 2 == 0 ? 1 : .7f);
                if (after < 0)
                {
                    float r = Mathf.Lerp(1.05f + .95f * s, .60f, Mathf.Lerp(.15f * u, u, pull)) * big, k = wake * Mathf.Sin(Mathf.PI * u); if (k < .02f) continue;
                    var at = new Vector3(Mathf.Cos(a) * r, Mathf.Lerp(.02f, 1.35f, u) * big, Mathf.Sin(a) * r);
                    Dot(Side(at), at, big * (.018f + .026f * q) * (1 + .6f * pull), A(Color.Lerp(tint, white, .35f + .5f * q), .92f * k));
                }
                else
                {
                    float life = 1.5f + 1.7f * q, w = after / life; if (w >= 1) continue;
                    var way = new Vector3(Mathf.Cos(i * 2.399f), .35f + .9f * s, Mathf.Sin(i * 2.399f)); float run = 1 - Mathf.Exp(-2.6f * after);
                    var at = mid + way * (big * (.5f + 1.7f * q) * run) + new Vector3(Mathf.Sin(t * 1.7f + i) * .10f, -.03f * after * after, 0) * big;
                    Dot(Side(at), at, big * (.022f + .034f * q), A(Color.Lerp(tint, white, .35f + .5f * q), .95f * (1 - w * w)));
                }
            }
            // the sign of its element: flames, drops, leaves, stars turn round the newcomer, some of them stay
            if (after > 0)
                for (int i = 0; i < Signs; i++)
                {
                    float s = Mathf.Repeat(i * .61803f + .11f, 1), q = Mathf.Repeat(i * .75488f + .37f, 1), roll = Sign == LeafShape || Sign == StarShape || Sign == FlakeShape ? i * 1.7f + t * (.7f + q) * (i % 2 == 0 ? 1 : -1) : .24f * Mathf.Sin(t * 2.2f + i); float there, y, r, a;
                    if (i % 3 > 0)
                    {
                        there = Mathf.Clamp01(after * 9) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.0f + 1.2f * q, 2.0f + 1.6f * q, after))); float run = 1 - Mathf.Exp(-2.6f * after);
                        a = i * 2.399f + 2.4f * run + .35f * after; r = big * (.30f + (.60f + .65f * q) * run); y = big * (.45f + (s - .40f) * 1.25f * run) + .05f * big * Mathf.Sin(t * 1.6f + i);
                    }
                    else
                    {
                        float u = Mathf.Repeat(t * (.13f + .07f * q) + s, 1); there = Smooth(Land, Rest, t) * Mathf.Sin(Mathf.PI * u) * .85f;
                        a = i * 2.399f + t * .35f; r = big * (.72f + .45f * q); y = big * (.05f + 1.15f * u);
                    }
                    // small, each with a breath of light round it; those that drift close to the lens go out before they can fill the picture
                    var at = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); var eye = cam.transform.localPosition; float size = big * (.034f + .026f * q);
                    there *= Mathf.InverseLerp(.70f, .90f, Vector3.Dot(at - eye, ahead) / Mathf.Max(.1f, Vector3.Dot(mid - eye, ahead)));
                    if (there < .02f) continue;
                    Dot(Side(at), at, size * 2.4f, A(SignInk, .30f * there)); Turned(Side(at), at, size, roll, Sign, A(Color.Lerp(SignInk, white, .10f * s), there));
                }

            // three ribbons of wind that turn round the bud
            float wind = Smooth(Kindle + .1f, Wrap, t) * (after < 0 ? 1 : Mathf.Clamp01(1 - after / .35f));
            if (wind > .01f)
                for (int b = 0; b < 3; b++)
                {
                    const int steps = 40; var c = b == 0 ? pale : b == 1 ? white : tint; Vector3 a0 = default, a1 = default; Color c0 = default;
                    float radius = Mathf.Lerp(1.28f, .98f, pull) * big * (1 + .10f * b) + (after >= 0 ? after * 5 * big : 0), head = t * (3.1f + .35f * b) + b * 2.094f;
                    for (int j = 0; j <= steps; j++)
                    {
                        float u = j / (float)steps, a = head - 3.3f * u, y = (.18f + .30f * b + .16f * Mathf.Sin(a * .5f + b + t)) * big + .30f * u * big * (b - 1) + .10f * big;
                        var at = new Vector3(Mathf.Cos(a) * radius, y + .10f * big * Mathf.Sin(2 * a + t), Mathf.Sin(a) * radius);
                        float wide = big * .058f * Mathf.SmoothStep(0, 1, u * 3.2f) * Mathf.Pow(1 - u, .7f); var edge = new Vector3(Mathf.Cos(a) * .35f, .94f, Mathf.Sin(a) * .35f) * wide;
                        var k = A(c, wind * .95f * (1 - u) * Mathf.SmoothStep(0, 1, u * 4.5f)); Vector3 e0 = at - edge, e1 = at + edge;
                        if (j > 0)
                        {
                            var s = Side(at); int v = s.pos.Count; s.pos.Add(a0); s.pos.Add(a1); s.pos.Add(e0); s.pos.Add(e1);
                            for (int n = 0; n < 4; n++) s.uv.Add(new Vector2(2, n & 1)); s.col.Add(c0); s.col.Add(c0); s.col.Add(k); s.col.Add(k);
                            s.idx.Add(v); s.idx.Add(v + 1); s.idx.Add(v + 2); s.idx.Add(v + 2); s.idx.Add(v + 1); s.idx.Add(v + 3);
                        }
                        a0 = e0; a1 = e1; c0 = k;
                    }
                }
            foreach (var s in sheaf) s.Write();
        }

        // A tap skips the show: everything that strikes once is taken as told.
        public void Skip(float t) { beat = Beats.Length; burst = true; if (!landed) { landed = true; grown.gameObject.SetActive(true); if (dancer) PetClips.Play(dancer, "happy"); } clock = t; Pose(t); }

        void OnDestroy()
        {
            GiveLightBack();
            foreach (var m in new Object[] { glow, petals, bank, heaven, cards, near, bud, sheaf[0].mesh, sheaf[1].mesh }) if (m) Destroy(m);
            if (blob) Destroy(blob.GetComponent<MeshRenderer>().sharedMaterial);
            foreach (var (_, _, shade, _) in paws) if (shade) Destroy(shade.GetComponent<MeshRenderer>().sharedMaterial);
            if (Picture) { Picture.Release(); Destroy(Picture); }
        }
    }
}
