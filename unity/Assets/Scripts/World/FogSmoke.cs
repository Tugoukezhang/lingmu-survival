// 12-06 (质感大修 2, owner: "黑色的雾妖我看都是实体，而不是那种烟雾缭绕的特效"): the night fog monster is a churning smoke
// body (dark puffs with a pale fringe, Resources/Textures/Fx/smoke_puffs.png), trailing wisps and a pair of warm eyes,
// instead of a solid Tripo model. Presentation only: ExpeditionArea moves the root and owns the rules.
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    [DisallowMultipleComponent]
    public sealed class FogSmoke : MonoBehaviour
    {
        // 12-06 (质感大修 2, owner: "烟雾缭绕的特效"): a pale fringe separates the moving dark puffs from the grass.
        // 建议：位置、半径与粒径用米，时间用秒，旋转用度。
        const float BodyY = .05f, ShapeY = -.06f, BodySpeedMin = .04f, BodySpeedMax = .10f;
        const float CoreRadius = .26f, CoreRate = 22f, CoreLifeMin = 1.4f, CoreLifeMax = 2f, CoreSizeMin = .42f, CoreSizeMax = .72f;
        const float RimRadius = .34f, RimRate = 10f, RimLifeMin = 1.2f, RimLifeMax = 1.7f, RimSizeMin = .30f, RimSizeMax = .48f;
        const int CoreCap = 48, RimCap = 24, TrailCap = 40;
        const float RotationDegrees = 360f, SpinDegrees = 25f, BodyNoise = .22f, BodyFrequency = .9f, Scroll = .35f;
        const float GrowFrom = .55f, GrowAt = .4f, GrowTo = 1.15f, FadeInAt = .18f, FadeMidAt = .6f, FadeMidAlpha = .85f;
        const float TrailY = -.30f, TrailZ = -.12f, TrailRadius = .12f, TrailRate = 4f, TrailPerMeter = 9f;
        const float TrailLifeMin = 1.1f, TrailLifeMax = 1.6f, TrailSpeedMin = .02f, TrailSpeedMax = .06f, TrailGravity = -.025f;
        const float TrailSizeMin = .22f, TrailSizeMax = .40f, TrailGrowTo = 1.6f, TrailNoise = .30f, TrailFrequency = .7f;
        const int Tiles = 2, EyeOrder = 1;
        const float LastFrame = 3.999f;
        const float EyeX = .10f, EyeY = .10f, EyeZ = .30f, EyeWidth = .085f, EyeHeight = .11f;
        const float BlinkMin = 2.4f, BlinkMax = 5f, BlinkTime = .14f, BlinkClosed = .12f;
        const float SpawnScale = .25f, SpawnTime = .7f, BreathSpeed = 2.1f, EyeBob = .025f;
        const float BreathMin = .24f, BreathMax = .29f, RetireDelay = 2.2f;
        static readonly Color CoreDeep = new Color(.16f, .15f, .25f, .62f), CoreDusk = new Color(.30f, .27f, .42f, .50f);
        static readonly Color RimTint = new Color(.58f, .56f, .72f, .34f), TrailTint = new Color(.24f, .22f, .34f, .42f);
        static readonly Color EyeTint = new Color(1f, .90f, .62f, .95f);

        static readonly AnimationCurve PuffSize = new AnimationCurve(new Keyframe(0, GrowFrom), new Keyframe(GrowAt, 1), new Keyframe(1, GrowTo));
        static readonly AnimationCurve WispSize = AnimationCurve.Linear(0, 1, 1, TrailGrowTo);
        static readonly Gradient PuffAlpha = Alpha(new GradientAlphaKey(0, 0), new GradientAlphaKey(1, FadeInAt),
            new GradientAlphaKey(FadeMidAlpha, FadeMidAt), new GradientAlphaKey(0, 1));
        static readonly Gradient WispAlpha = Alpha(new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1));
        static Texture2D atlas;
        static Material smokeMat, eyeMat;
        static Mesh quad;
        Transform body, left, right;
        ParticleSystem core, trail;
        System.Random rng;
        float born, phase, nextBlink, blinkStart;

        static Gradient Alpha(params GradientAlphaKey[] keys)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, keys);
            return g;
        }

        static Material Mapped(Material tpl, Texture map, Color tint, string label)
        {
            var m = new Material(tpl) { name = label };
            m.SetTexture("_BaseMap", map); if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", map);
            m.SetColor("_BaseColor", tint); return m;
        }

        public static bool Available
        {
            get
            {
                if (smokeMat) return true;
                atlas = Resources.Load<Texture2D>("Textures/Fx/smoke_puffs");
                var alpha = Resources.Load<Material>("Materials/FxAlpha");
                if (!atlas && !alpha) return false;
                smokeMat = atlas ? Mapped(alpha ? alpha : PropFx.Ink("mist"), atlas, Color.white, "fog smoke") : PropFx.Ink("mist");
                return smokeMat != null;
            }
        }

        static Material EyeInk()
        {
            if (eyeMat) return eyeMat;
            var add = Resources.Load<Material>("Materials/FxAdd"); if (!add) return null;
            var dot = PropFx.Ink("mist").GetTexture("_BaseMap");
            if (dot) eyeMat = Mapped(add, dot, EyeTint, "fog eyes");
            return eyeMat;
        }

        static Transform Child(Transform parent, string label, Vector3 at)
        {
            var t = new GameObject(label).transform; t.SetParent(parent, false); t.localPosition = at;
            return t;
        }

        // Share the unit quad without creating a primitive collider, even for the spawn frame.
        public static MeshRenderer Quad(Transform parent, string label, Material mat)
        {
            if (!quad) quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var go = Child(parent, label, Vector3.zero).gameObject;
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; return r;
        }

        static ParticleSystem.MinMaxCurve Between(float min, float max) => new ParticleSystem.MinMaxCurve(min, max);

        static ParticleSystem Puffs(Transform parent, string label, Vector3 at, float radius, float rate, int cap,
            ParticleSystem.MinMaxCurve life, ParticleSystem.MinMaxCurve size, ParticleSystem.MinMaxGradient tint, bool world = false)
        {
            var ps = Child(parent, label, at).gameObject.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.playOnAwake = false;
            main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.scalingMode = world ? ParticleSystemScalingMode.Local : ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = life; main.startSize = size; main.startColor = tint; main.maxParticles = cap;
            main.startSpeed = world ? Between(TrailSpeedMin, TrailSpeedMax) : Between(BodySpeedMin, BodySpeedMax);
            main.startRotation = Between(0, RotationDegrees * Mathf.Deg2Rad); main.gravityModifier = world ? TrailGravity : 0f;
            var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius; shape.radiusThickness = 1; shape.position = world ? Vector3.zero : Vector3.up * ShapeY;
            var em = ps.emission; em.enabled = true; em.rateOverTime = rate; em.rateOverDistance = world ? TrailPerMeter : 0f;
            var rot = ps.rotationOverLifetime; rot.enabled = true;
            var spin = SpinDegrees * Mathf.Deg2Rad; rot.z = Between(-spin, spin);
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, world ? WispSize : PuffSize);
            var col = ps.colorOverLifetime; col.enabled = true; col.color = world ? WispAlpha : PuffAlpha;
            var noise = ps.noise; noise.enabled = true; noise.strength = world ? TrailNoise : BodyNoise;
            noise.frequency = world ? TrailFrequency : BodyFrequency; noise.scrollSpeed = Scroll;
            noise.damping = true; noise.quality = ParticleSystemNoiseQuality.Medium;

            var ts = ps.textureSheetAnimation; ts.enabled = atlas != null;
            if (ts.enabled)
            {
                ts.mode = ParticleSystemAnimationMode.Grid; ts.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
                ts.numTilesX = Tiles; ts.numTilesY = Tiles; ts.animation = ParticleSystemAnimationType.WholeSheet;
                // Pick one frame at birth so the outline churns without flicking between puffs.
                ts.startFrame = new ParticleSystem.MinMaxCurve(0f, LastFrame);
                ts.frameOverTime = new ParticleSystem.MinMaxCurve(0f); ts.cycleCount = 1;
            }
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = smokeMat; r.sortingFudge = 0; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            if (!world) ps.Play();
            return ps;
        }

        Transform Eye(string label, float x, Material mat)
        {
            var r = Quad(body, label, mat); r.sortingOrder = EyeOrder;
            var t = r.transform; t.localPosition = new Vector3(x, EyeY, EyeZ); t.localScale = new Vector3(EyeWidth, EyeHeight, 1);
            r.gameObject.AddComponent<FaceCamera>(); return t;
        }

        public void Build()
        {
            if (body || !Available) return;
            body = Child(transform, "body", Vector3.zero); body.localScale = Vector3.one * SpawnScale;
            var at = Vector3.up * BodyY;
            core = Puffs(body, "smoke core", at, CoreRadius, CoreRate, CoreCap, Between(CoreLifeMin, CoreLifeMax),
                Between(CoreSizeMin, CoreSizeMax), new ParticleSystem.MinMaxGradient(CoreDeep, CoreDusk));
            Puffs(body, "smoke rim", at, RimRadius, RimRate, RimCap, Between(RimLifeMin, RimLifeMax), Between(RimSizeMin, RimSizeMax), RimTint);
            trail = Puffs(transform, "smoke trail", new Vector3(0, TrailY, TrailZ), TrailRadius, TrailRate, TrailCap,
                Between(TrailLifeMin, TrailLifeMax), Between(TrailSizeMin, TrailSizeMax), TrailTint, true);
            var mat = EyeInk(); if (mat) { left = Eye("eye L", -EyeX, mat); right = Eye("eye R", EyeX, mat); }

            // Blinking must not consume the expedition's gameplay random stream.
            rng = new System.Random(GetInstanceID()); phase = (float)rng.NextDouble() * (2f * Mathf.PI);
            born = Time.time; nextBlink = NextBlink(born); blinkStart = born - BlinkTime;
        }

        void Start()
        {
            // ExpeditionArea has now placed the root: don't count the jump to spawn as trail distance.
            if (trail) trail.Play();
        }

        float NextBlink(float now) => now + Mathf.Lerp(BlinkMin, BlinkMax, (float)rng.NextDouble());

        void Update()
        {
            if (!body) return;
            var now = Time.time; var u = 1f - Mathf.Clamp01((now - born) / SpawnTime);
            body.localScale = Vector3.one * (1f - (1f - SpawnScale) * u * u * u);
            var wave = Mathf.Sin(now * BreathSpeed + phase);
            var shape = core.shape; shape.radius = Mathf.Lerp(BreathMin, BreathMax, (1f + wave) * .5f);
            if (!left || !right) return;
            var y = EyeY + EyeBob * wave;
            left.localPosition = new Vector3(-EyeX, y, EyeZ); right.localPosition = new Vector3(EyeX, y, EyeZ);
            if (now >= nextBlink) { blinkStart = now; nextBlink = NextBlink(now); }
            var k = Mathf.Clamp01((now - blinkStart) / BlinkTime);
            var open = Mathf.Lerp(BlinkClosed, 1f, Mathf.Abs(2f * k - 1f));
            left.localScale = right.localScale = new Vector3(EyeWidth, EyeHeight * open, 1);
        }

        public static void Retire(GameObject root)
        {
            if (!root) return;
            var fx = root.GetComponent<FogSmoke>();
            if (!fx) { Object.Destroy(root); return; }
            foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true)) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (fx.left) fx.left.gameObject.SetActive(false);
            if (fx.right) fx.right.gameObject.SetActive(false);
            var aura = root.transform.Find("spirit aura"); if (aura) aura.gameObject.SetActive(false);
            fx.enabled = false; Object.Destroy(root, RetireDelay);
        }
    }
}
