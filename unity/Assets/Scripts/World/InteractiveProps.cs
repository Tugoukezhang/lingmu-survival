using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    // Shared, bounded set of runtime stamps. No per-particle GameObjects or material instances.
    public static class PropFx
    {
        static readonly Dictionary<string, Material> inks = new Dictionary<string, Material>();
        static readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static Material solid;
        public static readonly Color Gold = new Color(1f, .81f, .36f);
        public static readonly Color Cream = new Color(1f, .97f, .82f);
        public static readonly Color Green = new Color(.54f, .83f, .35f);
        public static readonly Color Blue = new Color(.55f, .86f, 1f);

        public static Transform Child(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        public static void Tint(Renderer r, Color c)
        {
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c);
            r.SetPropertyBlock(block);
            block.Clear();
        }

        public static GameObject Piece(Transform parent, string name, Vector3 pos, Vector3 size, Color tint,
            PrimitiveType type = PrimitiveType.Cube)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = name;
            var col = g.GetComponent<Collider>();
            if (col) { col.enabled = false; Object.Destroy(col); }
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = size;
            var r = g.GetComponent<Renderer>();
            if (!solid)
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (sh) solid = new Material(sh) { name = "Prop wood and hardware" };
                // 12-07: matte like the painted props around them (URP Lit's default .5 put a white sheen streak on the
                // dock's fishing-ledge planks at noon) 建议
                if (solid && solid.HasProperty("_Smoothness")) solid.SetFloat("_Smoothness", .12f);
            }
            if (solid) r.sharedMaterial = solid;
            Tint(r, tint);
            return g;
        }

        public static Material Ink(string shape)
        {
            if (inks.TryGetValue(shape, out var old) && old) return old;
            var source = Resources.Load<Material>("Materials/FxAlpha");
            var mat = source ? new Material(source) :
                new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            mat.name = "World ink: " + shape;
            var tex = shape switch
            {
                "heart" => Resources.Load<Texture2D>("Vfx/PetBlush"),
                "heartline" => Resources.Load<Texture2D>("Vfx/AimHeart"),
                "gale mist" => Resources.Load<Texture2D>("Vfx/GaleMist"),
                "blade wake" => Resources.Load<Texture2D>("Vfx/ToolSweep"),
                _ => StampTexture(shape)
            };
            if (!tex) throw new System.InvalidOperationException($"Missing paint for {shape}");
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;
            inks[shape] = mat;
            return mat;
        }

        static Texture2D StampTexture(string shape)
        {
            const int n = 48;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) {
                name = shape, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + .5f) * 2 / n - 1, v = (y + .5f) * 2 / n - 1;
                    float a;
                    if (shape == "star")
                    {
                        float d = Mathf.Pow(Mathf.Abs(u), .62f) + Mathf.Pow(Mathf.Abs(v), .62f);
                        a = Mathf.Clamp01((1 - d) * 14);
                    }
                    else if (shape == "leaf") a = Mathf.Clamp01((1 - Mathf.Abs(v) - 1.8f * u * u) * 9);
                    else if (shape == "chip")   // docs/28 #4: a wood chip is a short slanted splinter, not a leaf
                    {
                        float len = .95f - Mathf.Abs(u), thick = .34f - Mathf.Abs(v + u * .16f) - u * u * .1f;
                        a = Mathf.Clamp01(Mathf.Min(len * 3, thick) * 16);
                    }
                    else if (shape == "white") a = 1;
                    // 12-06 (GaleFx): a soft annulus for ground rings; a band soft across, full along, for wind ribbons
                    else if (shape == "ring") { float d = Mathf.Sqrt(u * u + v * v); a = Mathf.Clamp01((1 - Mathf.Abs(d - .80f) / .17f) * 1.3f) * Mathf.Clamp01((1 - d) * 12); }
                    else if (shape == "band") a = Mathf.Pow(Mathf.Clamp01(1 - v * v), 1.6f);
                    else a = Mathf.Pow(Mathf.Clamp01(1 - u * u - v * v), shape == "mist" ? 2.4f : .65f);
                    pixels[y * n + x] = new Color(1, 1, 1, a);
                }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        public static ParticleSystem Emitter(Transform parent, string stamp, float gravity)
        {
            var go = Child(parent, stamp + " emitter", Vector3.zero).gameObject;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true; main.maxParticles = 96;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.gravityModifier = gravity;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, .12f));
            var fade = ps.colorOverLifetime;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(1, .25f), new GradientAlphaKey(0, 1) });
            fade.enabled = true; fade.color = grad;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Ink(stamp); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        public static void Emit(ParticleSystem ps, Vector3 p, Vector3 v, Color c, float size, float life, float degrees = 0)
        {
            var e = new ParticleSystem.EmitParams {
                position = p, velocity = v, startColor = c, startSize = size, startLifetime = life, rotation = degrees
            };
            ps.Emit(e, 1);
        }

        public static void Bits(Vector3 p, string stamp, Color a, Color b, int count, float speed, float gravity,
            float size, float life, float spread = .05f, Vector3 bias = default)
        {
            var ps = Emitter(null, stamp, gravity);
            ps.transform.position = p;
            for (int i = 0; i < count; i++)
            {
                var d = Random.insideUnitCircle;
                var side = new Vector3(d.x, 0, d.y);
                Emit(ps, p + side * spread, bias + (side + Vector3.up * Random.Range(.55f, 1.35f)) * speed,
                    Color.Lerp(a, b, Random.value), size * Random.Range(.6f, 1.2f), life * Random.Range(.72f, 1),
                    stamp == "heart" ? Random.Range(-18, 18) : Random.Range(0, 360));
            }
            Object.Destroy(ps.gameObject, life + .15f);
        }
    }

    // 12-23 (Claude): box and lid are two pieces of the prop kit (CampKit.Treasure); before, the imported chest was cut in two at run time.
    [DisallowMultipleComponent]
    public class ChestProp : MonoBehaviour
    {
        public bool IsOpen { get; private set; }
        Transform lid, spill;
        Light glow;
        ParticleSystem hints;
        MeshRenderer shine;
        Bounds box;
        float elapsed = -1, hintAt;
        bool released;
        Vector3 restScale;

        void Awake()
        {
            restScale = transform.localScale; lid = transform.Find("lid");
            box = new Bounds(Vector3.up * CampKit.ChestTall / 2, new Vector3(CampKit.ChestWide, CampKit.ChestTall, CampKit.ChestDeep));
            hints = PropFx.Emitter(transform, "star", 0);
            hintAt = Time.time + Random.value;
        }

        void Swing(float share) { if (lid) lid.localRotation = Quaternion.Euler(CampKit.LidOpen * share, 0, 0); }

        public void SetOpened()
        {
            IsOpen = true; elapsed = -1;
            transform.localScale = restScale; Swing(1);
            if (spill) spill.gameObject.SetActive(false);
            if (hints) hints.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true; elapsed = 0; released = false;
            hints.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        void ReleaseLight()
        {
            Lingmu.UI.GameAudio.Play("sparkle");
            // 12-23 (Claude): warm light wells up out of the box, a soft round glow; before, a cone with hard edges stood in it.
            spill = PropFx.Child(transform, "gold spilling out", new Vector3(0, CampKit.ChestHigh + .06f, 0));
            glow = spill.gameObject.AddComponent<Light>(); glow.type = LightType.Point;
            glow.color = PropFx.Gold; glow.range = 2.4f; glow.shadows = LightShadows.None; glow.intensity = 0;
            var add = Resources.Load<Material>("Materials/FxAdd");
            if (add) { shine = FogSmoke.Quad(spill, "glow", add); PropFx.Tint(shine, Color.clear); }
            GameplayFx.Chest(transform.position);   // 12-12 (QT, F5 wiring): a matte glow oval and rising motes replace the 27-star burst
        }

        void Update()
        {
            if (!IsOpen)
            {
                if (Time.time >= hintAt)
                {
                    float a = Time.time * 2.1f;
                    var p = transform.TransformPoint(box.center + new Vector3(Mathf.Sin(a) * box.extents.x * .78f,
                        box.extents.y * (1.06f + .16f * Mathf.Cos(a)), Mathf.Cos(a) * box.extents.z * .66f));
                    PropFx.Emit(hints, p, Vector3.up * .10f, PropFx.Gold, .06f + .024f * Mathf.Sin(a), .86f, a * 12);
                    hintAt = Time.time + .50f + .19f * Mathf.Cos(a);
                }
                return;
            }
            if (elapsed < 0) return;
            elapsed += Time.deltaTime;
            float down = elapsed < .09f ? Mathf.SmoothStep(0, 1, elapsed / .09f) :
                1 - Mathf.SmoothStep(0, 1, (elapsed - .09f) / .13f);
            transform.localScale = Vector3.Scale(restScale, Vector3.Lerp(Vector3.one, new Vector3(1.12f, .84f, 1.12f), down));
            float t = Mathf.Clamp01((elapsed - .09f) / .33f), x = t - 1;
            Swing(1 + 2.8f * x * x * x + 1.8f * x * x);
            if (elapsed >= .09f && !released) { released = true; ReleaseLight(); }
            if (spill)
            {
                float light = Mathf.SmoothStep(0, 1, (elapsed - .09f) / .10f) *
                    (1 - Mathf.SmoothStep(0, 1, (elapsed - .28f) / .50f));   // QT F5: the light ends with the motes 建议
                glow.intensity = light * 2.5f;
                if (shine)
                {
                    PropFx.Tint(shine, new Color(1, .74f, .30f, .85f * light)); shine.transform.localScale = new Vector3(1.05f, .80f, 1) * (.6f + .5f * light);
                    var eye = Camera.main; if (eye) shine.transform.rotation = Quaternion.LookRotation(eye.transform.forward, eye.transform.up);
                }
            }
            if (elapsed >= .86f) SetOpened();
        }
    }

    [DisallowMultipleComponent]
    public class DoorProp : MonoBehaviour
    {
        // For an authored door this is the hinged panel, NOT the centre of the doorway.
        public Transform panelHinge;
        static readonly List<DoorProp> live = new List<DoorProp>();
        Quaternion shut;
        Renderer spill;
        Light lamp;
        bool ready;
        float age = -1, angle, from;
        void OnEnable() => live.Add(this);
        void OnDisable() => live.Remove(this);

        public static DoorProp At(Transform parent, Vector3 threshold, Vector3 outward)
        {
            foreach (var d in live)
                if (d && d.gameObject.scene == parent.gameObject.scene && (d.transform.position - threshold).sqrMagnitude < 1.15f)
                    return d;
            var root = new GameObject("Doorway").transform;
            root.SetParent(parent, true);
            root.position = threshold - outward * .40f;
            root.rotation = Quaternion.LookRotation(outward, Vector3.up);
            return root.gameObject.AddComponent<DoorProp>();
        }

        // 12-23 (Claude): its light is made when the door opens for the first time; a door that hangs in the scene keeps no pool on the ground all day.
        void Build()
        {
            if (ready) return;
            ready = true;
            if (!panelHinge)
                panelHinge = PropFx.Child(transform, "hinge", Vector3.zero);
            shut = panelHinge.localRotation;
            var pool = PropFx.Piece(transform, "threshold light", new Vector3(0, .022f, .36f),
                new Vector3(1.28f, .96f, 1), Color.white, PrimitiveType.Quad);
            pool.transform.localRotation = Quaternion.Euler(90, 0, 0);
            spill = pool.GetComponent<Renderer>(); spill.sharedMaterial = Resources.Load<Material>("Materials/FxAdd") ?? PropFx.Ink("mist");      // 12-23: light on the ground adds to it; the mist card lay there as an opaque yellow sheet
            spill.shadowCastingMode = ShadowCastingMode.Off; spill.receiveShadows = false;
            lamp = PropFx.Child(transform, "porch glow", new Vector3(0, .68f, .18f)).gameObject.AddComponent<Light>();
            lamp.type = LightType.Point; lamp.shadows = LightShadows.None; lamp.range = 1.8f; lamp.color = new Color(1, .74f, .44f);
            Draw(0);
        }

        public void SwingOpen()
        {
            Build(); from = angle; age = 0; Draw(Mathf.Max(angle, .05f));
            PropFx.Bits(transform.position + Vector3.up * .45f, "star", PropFx.Gold, PropFx.Cream, 8, .55f, -.03f, .075f, .65f, .18f);
        }
        void Draw(float a)
        {
            angle = a;
            if (panelHinge && panelHinge.childCount > 0) panelHinge.localRotation = shut * Quaternion.Euler(0, -84 * a, 0);
            spill.enabled = a > .001f; PropFx.Tint(spill, new Color(1, .74f, .40f, .30f * a));
            lamp.intensity = .08f + a * 1.05f;
        }
        void Update()
        {
            if (age < 0) return;
            age += Time.deltaTime;
            if (age < .31f)
            {
                float x = age / .31f - 1;
                Draw(Mathf.LerpUnclamped(from, 1, 1 + 2.2f * x * x * x + 1.2f * x * x));
            }
            else Draw(1 - Mathf.SmoothStep(0, 1, (age - .82f) / .37f));
            if (age >= 1.19f) age = -1;
        }
    }

    // World samples, not baked-in arcs: the ribbon follows the animated head of this particular tool.
    [DefaultExecutionOrder(180)]
    public class ToolTrail : MonoBehaviour
    {
        struct Sample { public Vector3 tip, grip; public float at; }
        readonly List<Sample> path = new List<Sample>(32);
        readonly List<Vector3> vertices = new List<Vector3>(256);
        readonly List<Color32> colors = new List<Color32>(256);
        readonly List<int> indices = new List<int>(1024);
        Transform tool;
        Vector3 tipLocal, previous;
        bool havePrevious;
        float start, end, lastMotion;
        Mesh mesh;
        MeshRenderer draw;
        const float Life = .205f;
        readonly List<Vector2> uv = new List<Vector2>(288);

        public void Arm(Transform grip, Vector3 tip, float delay, float duration)
        {
            tool = grip; tipLocal = tip; start = Time.time + delay; end = start + duration;
            path.Clear(); havePrevious = false;
        }
        public void Release() { tool = null; havePrevious = false; }
        void Awake()
        {
            mesh = new Mesh { name = "Swing crescent" }; mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            draw = gameObject.AddComponent<MeshRenderer>(); draw.sharedMaterial = PropFx.Ink("blade wake");
            draw.shadowCastingMode = ShadowCastingMode.Off; draw.receiveShadows = false; draw.enabled = false;
        }
        static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) =>
            .5f * (2 * b + (-a + c) * t + (2 * a - 5 * b + 4 * c - d) * (t * t) + (-a + 3 * b - 3 * c + d) * (t * t * t));
        void LateUpdate()
        {
            float now = Time.time;
            while (path.Count > 0 && now - path[0].at > Life) path.RemoveAt(0);
            if (tool && now >= start && now <= end)
            {
                var tip = tool.TransformPoint(tipLocal);
                float travel = havePrevious ? Vector3.Distance(tip, previous) : 0;
                // A low frame rate can put consecutive samples far apart on an otherwise continuous swing.
                if (travel > Mathf.Max(.65f, Time.deltaTime * 18f) || now - lastMotion > .105f) path.Clear();
                if (!havePrevious || travel > Mathf.Max(.004f, Time.deltaTime * .22f))
                {
                    if (path.Count == 32) path.RemoveAt(0);
                    path.Add(new Sample { tip = tip, grip = tool.position, at = now }); lastMotion = now;
                }
                previous = tip; havePrevious = true;
            }
            if (path.Count < 2) { draw.enabled = false; return; }
            vertices.Clear(); indices.Clear(); colors.Clear(); uv.Clear();
            int sections = (path.Count - 1) * 3;
            for (int i = 0; i <= sections; i++)
            {
                int j = Mathf.Min(i / 3, path.Count - 2);
                float k = (i - j * 3) / 3f;
                var a = path[Mathf.Max(0, j - 1)]; var b = path[j]; var c = path[j + 1]; var d = path[Mathf.Min(path.Count - 1, j + 2)];
                var tip = Curve(a.tip, b.tip, c.tip, d.tip, k);
                var grip = Curve(a.grip, b.grip, c.grip, d.grip, k);
                float along = (float)i / sections, fresh = Mathf.Clamp01(1 - (now - Mathf.Lerp(b.at, c.at, k)) / Life);
                float belly = Mathf.Sqrt(Mathf.Max(0, Mathf.Sin(Mathf.PI * along)));
                // Keep the highlight on the moving tip and fade both margins into transparent paint.
                var radius = (tip - grip).normalized * (.022f + .20f * belly);
                vertices.Add(transform.InverseTransformPoint(tip - radius));
                vertices.Add(transform.InverseTransformPoint(tip));
                vertices.Add(transform.InverseTransformPoint(tip + radius));
                float u = along;
                uv.Add(new Vector2(u, .31f)); uv.Add(new Vector2(u, .49f)); uv.Add(new Vector2(u, .67f));
                var ink = new Color(1, 1, .96f, Mathf.Sqrt(fresh) * Mathf.Clamp01(2 * belly));
                colors.Add(ink); colors.Add(ink); colors.Add(ink);
                if (i == 0) continue;
                int h = (i - 1) * 3;
                for (int q = h; q < h + 2; q++)
                {
                    indices.Add(q); indices.Add(q + 3); indices.Add(q + 1);
                    indices.Add(q + 1); indices.Add(q + 3); indices.Add(q + 4);
                }
            }
            mesh.Clear(); mesh.SetVertices(vertices); mesh.SetColors(colors); mesh.SetUVs(0, uv); mesh.SetTriangles(indices, 0);
            draw.enabled = true;
        }
        void OnDestroy() { if (mesh) Destroy(mesh); }
    }
}
