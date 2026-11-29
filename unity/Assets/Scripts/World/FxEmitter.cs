// Particle effects built when the game starts, so a scene only stores this small component:
//   fire      flames licking up from the base, embers drifting up, a little smoke, and a flickering light
//             (its own, or a light already under it; when that light is switched off the fire stops)
//   fountain  water thrown up from the spout and falling back into the basin, splashes on the water, spreading ripples
//   motes     tiny glowing specks drifting in the air around the player (docs/参考资料/拆解/负责人参考3: 光点), a few more
//             in the evening; the emitter follows its parent (the player), the specks stay where they are
// The emitter's position is the effect's base (the fire's bed / the basin's water surface).
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public class FxEmitter : MonoBehaviour
    {
        public string kind = "fire";
        public float size = 0.5f;        // fire: flame height (m); fountain: basin radius (m)
        public float spout = 1f;         // fountain: spout height above the water (m)
        public bool addLight = true;     // fire: make a flickering light (otherwise flicker the one already under it)

        Light lit; float baseIntensity, seed;
        ParticleSystem[] fireSystems = new ParticleSystem[0];
        Transform[] flameCards = new Transform[0];   // painted flame cards over the particles (owner 11-23: the fire looked crude)

        void Start()
        {
            seed = Random.value * 100;
            if (kind == "fire") Fire(); else if (kind == "fountain") Fountain(); else if (kind == "motes") Motes();
        }

        static Material Mat(string n) => Resources.Load<Material>("Materials/" + n);

        ParticleSystem Make(string name, Material mat, Vector3 at, ParticleSystemRenderMode mode = ParticleSystemRenderMode.Billboard)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false); go.transform.localPosition = at;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.renderMode = mode; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.sortingFudge = mode == ParticleSystemRenderMode.HorizontalBillboard ? 10 : 0;
            var m = ps.main; m.simulationSpace = ParticleSystemSimulationSpace.World; m.scalingMode = ParticleSystemScalingMode.Hierarchy; m.playOnAwake = true;
            return ps;
        }

        static Gradient Fade(params (float t, Color c)[] keys)
        {
            var g = new Gradient();
            var ck = new GradientColorKey[keys.Length]; var ak = new GradientAlphaKey[keys.Length];
            for (int i = 0; i < keys.Length; i++) { ck[i] = new GradientColorKey(keys[i].c, keys[i].t); ak[i] = new GradientAlphaKey(keys[i].c.a, keys[i].t); }
            g.SetKeys(ck, ak); return g;
        }

        static ParticleSystem.MinMaxCurve Shrink(float from, float to) => new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, from, 1, to));

        // ---------- motes ----------
        ParticleSystem motes;
        void Motes()
        {
            motes = Make("motes", Mat("FxAdd"), new Vector3(0, 1.6f, 0));
            var m = motes.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.08f); m.maxParticles = 160;
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.75f, 0.9f), new Color(0.92f, 1f, 0.85f, 0.75f));
            var em = motes.emission; em.rateOverTime = 7;
            var sh = motes.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(18, 3.5f, 18);
            var col = motes.colorOverLifetime; col.enabled = true;
            col.color = Fade((0, new Color(1, 1, 1, 0)), (0.2f, Color.white), (0.8f, Color.white), (1, new Color(1, 1, 1, 0)));
            var noise = motes.noise; noise.enabled = true; noise.strength = 0.25f; noise.frequency = 0.25f; noise.scrollSpeed = 0.1f;
            var vel = motes.velocityOverLifetime; vel.enabled = true; vel.y = new ParticleSystem.MinMaxCurve(0.02f, 0.08f); vel.x = new ParticleSystem.MinMaxCurve(0.03f, 0.1f); vel.z = new ParticleSystem.MinMaxCurve(-0.02f, 0.04f);
            motes.Play();
        }

        void LateUpdate()
        {
            if (!motes) return;
            var s = Game.GameSession.I;
            if (s == null || s.S == null) return;
            int c = s.S.clock;
            float evening = c >= 16 * 60 && c < 20 * 60 ? 1 : 0;   // golden hour: more specks; in the fog the expedition's own effects take over
            var em = motes.emission; em.rateOverTime = Mathf.Lerp(7, 16, evening);
        }

        // ---------- fire ----------
        void Fire()
        {
            float s = size;
            var flames = Make("flames", Mat("FxFlame"), Vector3.zero);
            var m = flames.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.55f * s, 1.0f * s);
            m.startSize3D = true; m.startSizeX = new ParticleSystem.MinMaxCurve(0.22f * s, 0.38f * s); m.startSizeY = new ParticleSystem.MinMaxCurve(0.42f * s, 0.7f * s); m.startSizeZ = 1;
            m.startRotation = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f); m.maxParticles = 80;
            var em = flames.emission; em.rateOverTime = 34;
            var sh = flames.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 5; sh.radius = 0.16f * s; sh.rotation = new Vector3(-90, 0, 0);
            var col = flames.colorOverLifetime; col.enabled = true;
            col.color = Fade((0, new Color(1f, 0.9f, 0.55f, 0.0f)), (0.12f, new Color(1f, 0.82f, 0.4f, 0.95f)), (0.55f, new Color(1f, 0.45f, 0.12f, 0.7f)), (1, new Color(0.7f, 0.12f, 0.05f, 0)));
            var sz = flames.sizeOverLifetime; sz.enabled = true; sz.size = Shrink(1f, 0.35f);
            var nz = flames.noise; nz.enabled = true; nz.strength = 0.3f * s; nz.frequency = 1.6f; nz.scrollSpeed = 1.2f;
            var r = flames.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Billboard;

            var embers = Make("embers", Mat("FxAdd"), new Vector3(0, 0.15f * s, 0));
            m = embers.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.9f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.5f * s, 1.3f * s);
            m.startSize = new ParticleSystem.MinMaxCurve(0.025f * s, 0.06f * s); m.maxParticles = 40;
            em = embers.emission; em.rateOverTime = 8;
            sh = embers.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 18; sh.radius = 0.15f * s; sh.rotation = new Vector3(-90, 0, 0);
            col = embers.colorOverLifetime; col.enabled = true;
            col.color = Fade((0, new Color(1f, 0.8f, 0.35f, 1)), (0.6f, new Color(1f, 0.45f, 0.1f, 0.8f)), (1, new Color(0.8f, 0.2f, 0.05f, 0)));
            nz = embers.noise; nz.enabled = true; nz.strength = 0.6f * s; nz.frequency = 0.9f;

            var smoke = Make("smoke", Mat("FxAlpha"), new Vector3(0, 0.75f * s, 0));
            m = smoke.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.4f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.25f * s, 0.45f * s);
            m.startSize = new ParticleSystem.MinMaxCurve(0.35f * s, 0.55f * s); m.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f); m.maxParticles = 20;
            em = smoke.emission; em.rateOverTime = 3;
            sh = smoke.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 8; sh.radius = 0.08f * s; sh.rotation = new Vector3(-90, 0, 0);
            col = smoke.colorOverLifetime; col.enabled = true;
            col.color = Fade((0, new Color(0.45f, 0.42f, 0.4f, 0)), (0.2f, new Color(0.42f, 0.4f, 0.38f, 0.22f)), (1, new Color(0.6f, 0.6f, 0.62f, 0)));
            sz = smoke.sizeOverLifetime; sz.enabled = true; sz.size = Shrink(0.6f, 2.2f);
            var rot = smoke.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);

            fireSystems = new[] { flames, embers, smoke };
            foreach (var ps in fireSystems) ps.Play();
            // a painted flame (GPT, Resources/UI/Fx/flame.png): one big card facing the camera and two smaller ones behind it,
            // each flickering and swaying on its own rhythm; the particles stay for embers, sparks and smoke
            var ftex = Resources.Load<Texture2D>("UI/Fx/flame");
            var fmat = Mat("FxAdd");
            if (ftex && fmat)
            {
                var cm = new Material(fmat) { name = "flame card" }; cm.SetTexture("_BaseMap", ftex); cm.mainTexture = ftex;
                if (cm.HasProperty("_BaseColor")) cm.SetColor("_BaseColor", new Color(1f, 0.85f, 0.7f, 0.9f));
                var cards = new System.Collections.Generic.List<Transform>();
                foreach (var (x, z, k) in new[] { (0f, 0f, 1f), (-0.12f, 0.06f, 0.72f), (0.13f, 0.08f, 0.66f) })
                {
                    var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
                    q.name = "flame card"; q.transform.SetParent(transform, false); q.transform.localPosition = new Vector3(x * s, 0.42f * s * k, z * s);
                    q.transform.localScale = new Vector3(0.7f * s * k, 0.85f * s * k, 1);
                    var cr = q.GetComponent<Renderer>(); cr.sharedMaterial = cm; cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; cr.receiveShadows = false;
                    q.AddComponent<FaceCamera>(); cards.Add(q.transform);
                }
                flameCards = cards.ToArray();
            }

            lit = GetComponentInChildren<Light>();
            if (!lit && addLight)
            {
                lit = new GameObject("fire light").AddComponent<Light>(); lit.transform.SetParent(transform, false); lit.transform.localPosition = new Vector3(0, 0.6f * s, 0);
                lit.type = LightType.Point; lit.color = new Color(1f, 0.62f, 0.3f); lit.range = 7f * s; lit.intensity = 1.6f; lit.shadows = LightShadows.None;
            }
            if (lit) baseIntensity = lit.intensity;
            AnimateProp(1, 1.1f);
        }

        // 11-28 owner: "喷泉和火焰现在看起来都是不动的". The Tripo fountain and campfire carry their water jet and flames as
        // static painted geometry that the particles can't hide. Give the prop (this emitter's parent: SceneKit.AddFire,
        // LingmuScenes fountain, ExpeditionArea campfires) a second pass that moves exactly those texels
        // (Shaders/LingmuFlowOverlay: water streaks run down, flames lick up and flicker).
        Material overlay;
        void AnimateProp(float mode, float strength)
        {
            var src = Mat("FlowOverlay"); var prop = transform.parent;
            if (!src || !prop) return;
            foreach (var r in prop.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r.transform.IsChildOf(transform) || r.name.Contains("pool") || r.name.Contains("flame card")) continue;
                var mats = r.sharedMaterials;
                if (mats.Length == 0 || !mats[0] || System.Array.Exists(mats, m => m && m.shader == src.shader)) continue;
                var tex = mats[0].HasProperty("_BaseMap") ? mats[0].GetTexture("_BaseMap") : mats[0].mainTexture;
                if (!tex) continue;
                var m = new Material(src) { name = "flow overlay" };
                m.SetTexture("_BaseMap", tex); m.SetFloat("_Mode", mode); m.SetFloat("_Strength", strength);
                if (mats[0].HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", mats[0].GetTextureScale("_BaseMap"));
                var list = new System.Collections.Generic.List<Material>(mats) { m };
                r.sharedMaterials = list.ToArray(); overlay = m;
            }
        }
        void OnDestroy()
        {
            if (overlay) Destroy(overlay);
            foreach (var o in fountainOwned) if (o) Destroy(o);
            fountainOwned.Clear();
        }

        void Update()
        {
            if (kind != "fire" || !lit) return;
            bool burning = lit.enabled;
            if (burning) lit.intensity = baseIntensity * (0.62f + 0.38f * Mathf.PerlinNoise(Time.time * 6.5f, seed) + 0.22f * (Mathf.PerlinNoise(Time.time * 2.1f, seed + 7) - 0.5f));
            foreach (var ps in fireSystems) { var e = ps.emission; if (e.enabled != burning) e.enabled = burning; }
            for (int i = 0; i < flameCards.Length; i++)
            {
                var c = flameCards[i]; if (!c) continue;
                if (c.gameObject.activeSelf != burning) c.gameObject.SetActive(burning);
                float k = i == 0 ? 1f : 0.7f - 0.04f * i, t = Time.time * (5.5f + i * 1.3f) + seed * 3 + i * 7;
                float fy = 1 + 0.16f * (Mathf.PerlinNoise(t, i) - 0.5f) * 2, fx = 1 + 0.08f * (Mathf.PerlinNoise(i, t * 0.8f) - 0.5f) * 2;
                c.localScale = new Vector3(0.7f * size * k * fx, 0.85f * size * k * fy, 1);
                c.localPosition = new Vector3(c.localPosition.x, 0.42f * size * k * fy, c.localPosition.z);
            }
        }

        // ---------- fountain ----------
        readonly System.Collections.Generic.List<Object> fountainOwned = new System.Collections.Generic.List<Object>();

        void Fountain()
        {
            float R = size, H = spout;
            HideSolidFountainJet();
            BuildFountainWaterMeshes(R, H);

            // Fine falling droplets & white spray emitted from the top of the clear water jet
            var water = Make("water", Mat("FxAlpha"), new Vector3(0, H * 0.72f, 0));
            var m = water.main;
            float v = Mathf.Sqrt(2 * 9.81f * 0.28f * Mathf.Max(H, 0.3f));
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.85f); m.startSpeed = new ParticleSystem.MinMaxCurve(v * 0.75f, v);
            m.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.095f); m.gravityModifier = 1.15f; m.maxParticles = 110;
            m.startColor = new Color(0.92f, 0.98f, 1f, 0.78f);
            var em = water.emission; em.rateOverTime = 56;
            var sh = water.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 36; sh.radius = 0.05f; sh.rotation = new Vector3(-90, 0, 0);
            var col = water.colorOverLifetime; col.enabled = true;
            col.color = Fade((0, new Color(1, 1, 1, 0.85f)), (0.7f, new Color(1, 1, 1, 0.75f)), (1, new Color(1, 1, 1, 0)));

            var splash = Make("splash", Mat("FxAlpha"), new Vector3(0, 0.03f, 0));
            m = splash.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.42f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f); m.gravityModifier = 1.25f; m.maxParticles = 60;
            m.startColor = new Color(0.95f, 0.99f, 1f, 0.82f);
            em = splash.emission; em.rateOverTime = 34;
            sh = splash.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = R * 0.62f; sh.radiusThickness = 0.25f; sh.rotation = new Vector3(-90, 0, 0);
            sh.randomDirectionAmount = 0.25f;

            var ripples = Make("ripples", Mat("FxRing"), new Vector3(0, 0.035f, 0), ParticleSystemRenderMode.HorizontalBillboard);
            m = ripples.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.5f); m.startSpeed = 0; m.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.42f); m.maxParticles = 20;
            m.startColor = new Color(0.94f, 0.99f, 1f, 0.58f);
            em = ripples.emission; em.rateOverTime = 6;
            sh = ripples.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = R * 0.62f; sh.rotation = new Vector3(-90, 0, 0);
            var sz = ripples.sizeOverLifetime; sz.enabled = true; sz.size = Shrink(0.4f, 2.2f);
            col = ripples.colorOverLifetime; col.enabled = true;
            col.color = Fade((0, new Color(1, 1, 1, 0)), (0.15f, new Color(1, 1, 1, 0.65f)), (1, new Color(1, 1, 1, 0)));

            water.Play(); splash.Play(); ripples.Play();
        }

        void HideSolidFountainJet()
        {
            var prop = transform.parent;
            var baseShader = Shader.Find("Lingmu/FountainBase");
            if (!prop || !baseShader) return;
            foreach (var r in prop.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r.transform.IsChildOf(transform) || r.name.Contains("pool")) continue;
                var mats = r.sharedMaterials;
                if (mats.Length == 0 || !mats[0]) continue;
                var b = r.bounds;
                float clipY = b.min.y + 0.348f * b.size.y;
                float waterY = b.min.y + 0.302f * b.size.y;
                var m = new Material(baseShader) { name = "fountain stone cutout" };
                var tex = mats[0].HasProperty("_BaseMap") ? mats[0].GetTexture("_BaseMap") : mats[0].mainTexture;
                if (tex) m.SetTexture("_BaseMap", tex);
                m.SetColor("_BaseColor", Color.white);
                m.SetFloat("_ClipY", clipY);
                m.SetFloat("_WaterY", waterY);
                r.sharedMaterials = new[] { m };
                fountainOwned.Add(m);
            }
        }

        void BuildFountainWaterMeshes(float R, float H)
        {
            // Carved stone nozzle finial at the centre dish so water emerges cleanly from stonework
            var stoneTpl = Resources.Load<Material>("Materials/Stone");
            var stoneMat = stoneTpl ? new Material(stoneTpl) { name = "fountain nozzle" } : new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "fountain nozzle" };
            stoneMat.SetColor("_BaseColor", new Color(0.84f, 0.76f, 0.62f));
            if (stoneMat.HasProperty("_Smoothness")) stoneMat.SetFloat("_Smoothness", 0.14f);
            fountainOwned.Add(stoneMat);
            void NozzlePart(string label, PrimitiveType type, Vector3 pos, Vector3 scale)
            {
                var g = GameObject.CreatePrimitive(type);
                Destroy(g.GetComponent<Collider>());
                g.name = label;
                g.transform.SetParent(transform, false);
                g.transform.localPosition = pos;
                g.transform.localScale = scale;
                g.GetComponent<Renderer>().sharedMaterial = stoneMat;
            }
            NozzlePart("stone nozzle base", PrimitiveType.Cylinder, new Vector3(0, 0.055f, 0), new Vector3(0.24f, 0.045f, 0.24f));
            NozzlePart("stone nozzle", PrimitiveType.Cylinder, new Vector3(0, 0.125f, 0), new Vector3(0.14f, 0.07f, 0.14f));
            NozzlePart("stone nozzle lip", PrimitiveType.Sphere, new Vector3(0, 0.175f, 0), new Vector3(0.16f, 0.055f, 0.16f));

            var waterShader = Shader.Find("Lingmu/FountainWater");
            if (!waterShader) return;
            var wMat = new Material(waterShader) { name = "fountain flowing water" };
            wMat.SetColor("_ShallowColor", new Color(0.56f, 0.88f, 0.96f, 0.56f));
            wMat.SetColor("_HighlightColor", new Color(0.96f, 0.99f, 1.0f, 0.90f));
            wMat.SetFloat("_ScrollSpeed", 1.7f);
            fountainOwned.Add(wMat);

            // Upward central spout column + 4 parabolic translucent water arcs falling back into the basin
            var mesh = new Mesh { name = "fountain water streams" };
            var verts = new System.Collections.Generic.List<Vector3>();
            var norms = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var tris = new System.Collections.Generic.List<int>();

            float jetTop = Mathf.Max(0.55f, H * 0.72f);
            const int seg = 12, rings = 8;
            int baseV = verts.Count;
            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings;
                float y = Mathf.Lerp(0.14f, jetTop, v);
                float rad = Mathf.Lerp(0.065f, 0.032f, v) + 0.015f * Mathf.Sin(v * Mathf.PI);
                for (int s = 0; s <= seg; s++)
                {
                    float a = s / (float)seg * Mathf.PI * 2f;
                    var n = new Vector3(Mathf.Cos(a), 0.15f, Mathf.Sin(a)).normalized;
                    verts.Add(new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad));
                    norms.Add(n);
                    uvs.Add(new Vector2(s / (float)seg, 1f - v));
                }
            }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < seg; s++)
                {
                    int a = baseV + r * (seg + 1) + s, b = a + 1, c = a + seg + 1, d = c + 1;
                    tris.AddRange(new[] { a, c, b, b, c, d });
                }

            const int arcs = 4, steps = 12;
            float reach = R * 0.62f;
            for (int k = 0; k < arcs; k++)
            {
                float ang = (k + 0.25f) * Mathf.PI * 2f / arcs;
                var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                var side = new Vector3(-dir.z, 0, dir.x);
                int start = verts.Count;
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    float dist = Mathf.Lerp(0.03f, reach, t);
                    float y = jetTop + 0.14f * Mathf.Sin(t * Mathf.PI) - t * t * (jetTop - 0.01f);
                    var center = dir * dist + Vector3.up * y;
                    float halfW = Mathf.Lerp(0.045f, 0.105f, t);
                    var n = (Vector3.up + dir * 0.35f).normalized;
                    verts.Add(center - side * halfW); norms.Add(n); uvs.Add(new Vector2(0, t));
                    verts.Add(center + side * halfW); norms.Add(n); uvs.Add(new Vector2(1, t));
                    if (i == 0) continue;
                    int p = start + (i - 1) * 2;
                    tris.AddRange(new[] { p, p + 2, p + 1, p + 1, p + 2, p + 3 });
                }
            }

            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            fountainOwned.Add(mesh);

            var streamGo = new GameObject("water streams");
            streamGo.transform.SetParent(transform, false);
            streamGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            var sr = streamGo.AddComponent<MeshRenderer>();
            sr.sharedMaterial = wMat;
            sr.shadowCastingMode = ShadowCastingMode.Off;
            sr.receiveShadows = false;
        }
    }
}
