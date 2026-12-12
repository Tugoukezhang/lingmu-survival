// 12-06 (质感大修 2, owner: 喷泉 固定的蓝色水柱一下就穿帮)
// Only the pond surface belongs in edit mode. In play, a thin moving core joins the spray to the nozzle.
// 12-06 (3rd, GPT review "the fountain spits pellets"): the jet is no longer a plume of particles. The column opens at the
// top into a ring of falling water arcs (tapered tubes along parabolas, Shaders/LingmuFountainWater scrolls streaks
// along them), a few sparkling drops ride the column, and the splashes and rings sit where the arcs come down.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    [ExecuteAlways]
    public class WaterDisc : MonoBehaviour
    {
        public float radius = 1f;
        [Range(0, 1)] public float rimDepth = .4f;
        public float spoutHeight;
        public Material streamMaterial;

        // 建议：tune in local basin metres, seconds and particles/s, independent of the fitted FBX scale.
        const float Gravity = 9.81f, NozzleY = .11f;
        const float PlumeAngle = 5f, PlumeRadius = .015f, PlumeSpread = .06f, PlumeRate = 34f, PlumeGravity = 1f;
        // 12-06 (3rd): the column and the arcs carry the water now; the drops are a light sprinkle along them
        const float PlumeMinSize = .010f, PlumeMaxSize = .018f, PlumeFadeIn = .08f, PlumeStretch = .02f, StretchLength = 1f;
        // 建议: the arcs (local basin units: share of the basin radius / of the spout height)
        const int Arcs = 8, ArcSides = 6, ArcSegments = 16;
        // 12-12 (QS, review round 10): End just below the surface so the falling stream meets the foam. 建议
        const float ArcReach = .52f, ArcRise = .10f, ArcTopRadius = .032f, ArcEndRadius = .019f, ArcEndY = -.005f;
        const int CoreSides = 10, CoreRings = 8;
        const float CoreHeight = .82f, CoreBaseRadius = .046f, CoreTipRadius = .024f, CoreBoundsPad = .05f;
        const float CrownHeight = .92f, CrownRadius = .035f, CrownRate = 16f, CrownGravity = .6f;
        const float CrownMinLife = .30f, CrownMaxLife = .45f, CrownMinSpeed = .15f, CrownMaxSpeed = .35f;
        const float CrownMinSize = .05f, CrownMaxSize = .09f, CrownGrowth = 1.3f;
        // 12-12 (QS, review round 10): Small outward kicks come from the actual landings. 建议
        const float SplashY = .01f, SplashRate = 40f, SplashScatter = .14f, SplashGravity = 1.3f;
        const float SplashMinLife = .22f, SplashMaxLife = .40f, SplashMinSpeed = .45f, SplashMaxSpeed = .95f;
        const float SplashMinSize = .025f, SplashMaxSize = .05f, SplashStretch = .05f;
        // 12-12 (QS, review round 10): Start a fresh foam lip as each previous ring thins out. 建议
        const float RingY = .012f, RingRate = 16f, RingMinLife = .70f, RingMaxLife = .88f;
        const float RingMinSize = .13f, RingMaxSize = .17f, RingFrom = .52f, RingTo = 1.9f, RingPeak = .64f, RingPeakTime = .12f;
        const float FootY = .015f, FootRate = 6f, FootMinLife = 1f, FootMaxLife = 1.4f;
        const float FootMinSize = .22f, FootMaxSize = .32f, FootGrowth = 1.6f, FootSpin = .4f; // rad/s
        static readonly Vector3 FaceUp = new(-90, 0, 0);
        static readonly Color PlumeTint = new(.95f, .99f, 1, .75f), CrownTint = new(1, 1, 1, .32f);
        static readonly Color SplashTint = new(.95f, .99f, 1, .8f), FootTint = new(1, 1, 1, .35f);

        static Material mist, drop, ringMat;
        Mesh mesh, core, arcs;
        Material mat;
        Transform effects;
        float metre;
        // 12-12 (QS, review round 10): Share the seeded arc layout without adding per-stream objects.
        readonly Vector3[] impacts = new Vector3[Arcs];
        ParticleSystem splash, rings;
        float splashCount, ringCount;
        int splashIndex, ringIndex;

        // 12-12 (QT, precision round): The island creates its own Water material without a disc. Bind the same two paintings before either scene loads.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BindBed()
        {
            var sand = Resources.Load<Texture2D>("Textures/Water/ShallowSand");
            var light = Resources.Load<Texture2D>("Textures/Water/ShallowCaustics");
            Shader.SetGlobalFloat("_LingmuBedReady", sand && light ? 1 : 0);
            if (!sand || !light) return;
            Shader.SetGlobalTexture("_LingmuSand", sand);
            Shader.SetGlobalTexture("_LingmuCaustics", light);
        }

        void OnEnable()
        {
            // 12-12 (QT, precision round): ExecuteAlways previews do not run the player startup hook.
            if (!Application.isPlaying) BindBed();
            var tpl = Resources.Load<Material>("Materials/Water");
            if (!tpl) return;
            // 12-12 (QT, precision round): An unfitted pond and a fountain both lack baked shore span. Mark only the spouted bowl. 建议
            mesh = Disc(radius, rimDepth, streamMaterial && spoutHeight > 0);
            mat = new Material(tpl) { name = "Water (basin)", hideFlags = HideFlags.DontSave };
            var mf = GetComponent<MeshFilter>(); if (!mf) mf = gameObject.AddComponent<MeshFilter>();
            var mr = GetComponent<MeshRenderer>(); if (!mr) mr = gameObject.AddComponent<MeshRenderer>();
            mf.hideFlags = mr.hideFlags = HideFlags.DontSave;
            mf.sharedMesh = mesh; mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = true;
            if (!streamMaterial || spoutHeight <= 0) return;

            mat.SetFloat("_Rings", .12f);
            mat.SetFloat("_RippleStrength", .40f);
            mat.SetColor("_Foam", new Color(.72f, .88f, .85f));
            // 12-06: a stone basin is shallow and clear, not a pond's deep green-blue (owner: the old basin read as flat blue)
            mat.SetColor("_Deep", new Color(.22f, .50f, .55f)); mat.SetColor("_Shallow", new Color(.48f, .74f, .70f));   // 建议
            if (!Application.isPlaying) return;

            metre = Mathf.Abs(transform.lossyScale.y);
            if (metre <= Mathf.Epsilon) return;
            effects = PropFx.Child(transform, "落水", Vector3.zero);
            effects.gameObject.hideFlags = HideFlags.DontSave;
            core = MakeCore();
            Part("水芯", core, streamMaterial);
            float reach = ArcReach * radius;
            arcs = MakeArcs(reach);
            Part("水伞", arcs, streamMaterial);
            if (!mist) mist = PropFx.Ink("mist");
            if (!drop) drop = PropFx.Ink("drop");   // a round drop with a soft rim
            if (!ringMat) ringMat = Resources.Load<Material>("Materials/FxRing");

            var v = Mathf.Sqrt(2f * Gravity * spoutHeight);
            var life = FlightTime(v);
            // 12-12 (QS, review round 10): Use the offsets cached by MakeArcs.
            Plume(v); Crown(); LandingFx(); BaseFoam();
        }

        static float FlightTime(float v) => (v + Mathf.Sqrt(v * v + 2f * Gravity * NozzleY)) / Gravity;
        static ParticleSystem.MinMaxCurve Between(float a, float b) => new ParticleSystem.MinMaxCurve(a, b);
        ParticleSystem.MinMaxCurve Fitted(float a, float b) => Between(a * metre, b * metre);

        ParticleSystem Source(string label, float y, float rate, ParticleSystem.MinMaxCurve life,
            float minSpeed, float maxSpeed, float minSize, float maxSize, float gravity, Color tint,
            Material material, ParticleSystemRenderMode mode = ParticleSystemRenderMode.Billboard, float stretch = 0)
        {
            var t = PropFx.Child(effects, label, Vector3.up * y);
            t.gameObject.hideFlags = HideFlags.DontSave;
            // Keep the origin on the fitted basin, but don't apply the fit twice to world-space particle lengths.
            t.localScale = Vector3.one / metre;
            var ps = t.gameObject.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.playOnAwake = false;
            main.loop = true; main.prewarm = true;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = life; main.startSpeed = Fitted(minSpeed, maxSpeed); main.startSize = Fitted(minSize, maxSize);
            main.startColor = tint; main.gravityModifier = gravity;
            // a phone-sized budget: just what the rate and lifetime keep alive, plus headroom
            main.maxParticles = Mathf.CeilToInt(rate * Mathf.Max(life.constant, life.constantMax) * 1.4f) + 8;
            var em = ps.emission; em.enabled = true; em.rateOverTime = rate;
            var shape = ps.shape; shape.enabled = false;
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.renderMode = mode; r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            if (mode == ParticleSystemRenderMode.Stretch) { r.velocityScale = stretch; r.lengthScale = StretchLength; }
            if (gravity > 0) BasinGravity(ps, gravity);
            return ps;
        }

        MeshRenderer Part(string label, Mesh shape, Material material)
        {
            var g = PropFx.Child(effects, label, Vector3.zero).gameObject;
            g.hideFlags = HideFlags.DontSave;
            g.AddComponent<MeshFilter>().sharedMesh = shape;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return r;
        }

        void BasinGravity(ParticleSystem ps, float gravity)
        {
            // Gravity needs the same length conversion as launch speed to keep flight times in basin seconds.
            var extraY = (-Gravity * metre - Physics.gravity.y) * gravity;
            if (!Mathf.Approximately(extraY, 0))
            {
                var f = ps.forceOverLifetime; f.space = ParticleSystemSimulationSpace.World; f.y = extraY; f.enabled = true;
            }
            // A waterline plane catches short flights without testing against town geometry.
            var hit = ps.collision; hit.type = ParticleSystemCollisionType.Planes;
            hit.AddPlane(transform); hit.radiusScale = 0; hit.lifetimeLoss = 1; hit.enabled = true;
        }

        Mesh MakeCore()
        {
            var top = CoreHeight * spoutHeight;
            var v = new List<Vector3>(); var normals = new List<Vector3>();
            var uv = new List<Vector2>(); var tri = new List<int>();
            for (int k = 0; k < CoreRings; k++)
            {
                var t = k / (float)(CoreRings - 1);
                var p = Vector3.up * Mathf.Lerp(NozzleY, top, t);
                var r = Mathf.Lerp(CoreBaseRadius, CoreTipRadius, t);
                for (int i = 0; i <= CoreSides; i++)
                {
                    var u = i / (float)CoreSides; var angle = 2f * Mathf.PI * u;
                    var n = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    v.Add(p + n * r); normals.Add(n); uv.Add(new(u, t));
                    if (k == 0 || i == CoreSides) continue;
                    int b = k * (CoreSides + 1) + i, a = b - CoreSides - 1;
                    tri.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            }
            var m = new Mesh { name = "水芯", hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetNormals(normals); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateBounds();
            var bounds = m.bounds; bounds.Expand(CoreBoundsPad); m.bounds = bounds; // Include the shader's moving silhouette.
            return m;
        }

        // the umbrella: Arcs tapered tubes, each a parabola from the top of the column out and down to the water,
        // spaced round the column with a little jitter so it is not a perfect star
        Mesh MakeArcs(float reach)
        {
            float top = CoreHeight * spoutHeight, rise = ArcRise * spoutHeight;
            var v = new List<Vector3>(); var normals = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            var rnd = new System.Random(7);
            for (int a = 0; a < Arcs; a++)
            {
                float yaw = (a + (float)rnd.NextDouble() * .35f) / Arcs * Mathf.PI * 2;
                float far = reach * (.88f + .24f * (float)rnd.NextDouble()), lift = rise * (.8f + .4f * (float)rnd.NextDouble());
                var dir = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
                var p0 = Vector3.up * top + dir * CoreTipRadius;
                // 12-12 (QS, review round 10): Store the horizontal footprint before adding the waterline offset.
                impacts[a] = dir * far;
                var p2 = Vector3.up * ArcEndY + impacts[a];
                var p1 = Vector3.up * (top + lift * 2) + dir * (far * .32f);   // quadratic Bezier = a parabola, crest ≈ lift
                var side = Vector3.Cross(Vector3.up, dir);
                int start = v.Count;
                for (int k = 0; k <= ArcSegments; k++)
                {
                    float t = k / (float)ArcSegments;
                    var p = (1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * p1 + t * t * p2;
                    var tan = (2 * (1 - t) * (p1 - p0) + 2 * t * (p2 - p1)).normalized;
                    var nrm = Vector3.Cross(tan, side).normalized;
                    // thinnest where it falls fastest; starts thin where it peels off the column
                    float r = Mathf.Lerp(ArcTopRadius, ArcEndRadius, t) * Mathf.SmoothStep(.45f, 1, Mathf.Min(1, t * 6));
                    for (int i = 0; i <= ArcSides; i++)
                    {
                        float u = i / (float)ArcSides, ang = u * Mathf.PI * 2;
                        var n = side * Mathf.Cos(ang) + nrm * Mathf.Sin(ang);
                        v.Add(p + n * r); normals.Add(n); uv.Add(new Vector2(u, t * .9f + a * .13f % 1 * .1f));
                        if (k == 0 || i == ArcSides) continue;
                        int b = start + k * (ArcSides + 1) + i, c = b - ArcSides - 1;
                        tri.AddRange(new[] { c, b, c + 1, c + 1, b, b + 1 });
                    }
                }
            }
            var m = new Mesh { name = "水伞", hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetNormals(normals); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateBounds();
            var bounds = m.bounds; bounds.Expand(CoreBoundsPad); m.bounds = bounds;
            return m;
        }

        void Plume(float v)
        {
            var lo = v * (1f - PlumeSpread); var hi = v * (1f + PlumeSpread);
            // Use the exact return time at the fast end as the cap: a nominal cap would pop fast drops in mid-air.
            // The plane ends each actual (speed- and angle-dependent) flight at the waterline.
            var ps = Source("喷柱", NozzleY, PlumeRate, FlightTime(hi), lo, hi, PlumeMinSize, PlumeMaxSize,
                PlumeGravity, PlumeTint, drop, ParticleSystemRenderMode.Stretch, PlumeStretch);
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.rotation = FaceUp;
            shape.angle = PlumeAngle; shape.radius = PlumeRadius * metre; shape.radiusThickness = 0; shape.enabled = true;
            Alpha(ps, new(0, 0), new(1, PlumeFadeIn), new(1, 1));
            ps.Play();
        }

        void Crown()
        {
            var ps = Source("水花冠", CrownHeight * spoutHeight, CrownRate, Between(CrownMinLife, CrownMaxLife),
                CrownMinSpeed, CrownMaxSpeed, CrownMinSize, CrownMaxSize, CrownGravity, CrownTint, mist);
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = CrownRadius * metre; shape.enabled = true;
            Grow(ps, 1, CrownGrowth); Alpha(ps, new(1, 0), new(0, 1));
            ps.Play();
        }

        // 12-12 (QS, review round 10): Feed the two existing emitters the very same eight end points as the
        // tubes. Keep their sizes, growth and alpha curves on the particle systems. 建议
        void LandingFx()
        {
            splash = Source("落水花", SplashY, SplashRate, Between(SplashMinLife, SplashMaxLife),
                0, 0, SplashMinSize, SplashMaxSize, SplashGravity, SplashTint, mist, ParticleSystemRenderMode.Stretch, SplashStretch);
            var emission = splash.emission; emission.enabled = false;
            var vel = splash.velocityOverLifetime; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = vel.z = Between(0, 0); vel.y = Fitted(SplashMinSpeed, SplashMaxSpeed); vel.enabled = true;
            splash.Play();

            rings = Source("落点波纹", RingY, RingRate, Between(RingMinLife, RingMaxLife),
                0, 0, RingMinSize, RingMaxSize, 0, new Color(.94f, .98f, .95f), ringMat, ParticleSystemRenderMode.HorizontalBillboard);
            emission = rings.emission; emission.enabled = false;
            Grow(rings, RingFrom, RingTo);
            Alpha(rings, new(0, 0), new(RingPeak, RingPeakTime), new(0, 1));
            rings.Play();
            splashCount = ringCount = 0;
            splashIndex = ringIndex = 0;
        }

        // 12-12 (QS, review round 10): Stagger neighbouring arcs and cap catch-up after a pause. Transform
        // from basin coordinates once because both emitters simulate in world metres. 建议
        void Update()
        {
            if (!Application.isPlaying || !rings || !splash) return;
            float dt = Mathf.Min(Time.deltaTime, .10f);
            for (splashCount += dt * SplashRate; splashCount >= 1; splashCount--)
            {
                var at = impacts[splashIndex];
                splashIndex = (splashIndex + 3) % Arcs;
                splash.Emit(new ParticleSystem.EmitParams {
                    position = transform.TransformPoint(at + Vector3.up * SplashY),
                    velocity = transform.TransformVector(at.normalized * SplashScatter)
                }, 1);
            }
            for (ringCount += dt * RingRate; ringCount >= 1; ringCount--)
            {
                var at = impacts[ringIndex];
                ringIndex = (ringIndex + 3) % Arcs;
                rings.Emit(new ParticleSystem.EmitParams { position = transform.TransformPoint(at + Vector3.up * RingY) }, 1);
            }
        }

        void BaseFoam()
        {
            var ps = Source("底沫", FootY, FootRate, Between(FootMinLife, FootMaxLife),
                0, 0, FootMinSize, FootMaxSize, 0, FootTint, mist, ParticleSystemRenderMode.HorizontalBillboard);
            var main = ps.main; main.startRotation = Between(0, 2f * Mathf.PI);
            var spin = ps.rotationOverLifetime; spin.z = Between(-FootSpin, FootSpin); spin.enabled = true;
            Grow(ps, 1, FootGrowth); Alpha(ps, new(1, 0), new(0, 1));
            ps.Play();
        }

        static void Grow(ParticleSystem ps, float a, float b)
        {
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, a, 1, b));
        }

        static void Alpha(ParticleSystem ps, params GradientAlphaKey[] keys)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, keys);
            var col = ps.colorOverLifetime; col.color = gradient; col.enabled = true;
        }

        void OnDisable()
        {
            // 12-12 (QS, review round 10): Stop manual emission before deferred destruction.
            splash = rings = null;
            if (effects) { effects.gameObject.SetActive(false); Release(effects.gameObject); effects = null; }
            var mf = GetComponent<MeshFilter>(); if (mf && mf.sharedMesh == mesh) mf.sharedMesh = null;
            var mr = GetComponent<MeshRenderer>(); if (mr && mr.sharedMaterial == mat) mr.sharedMaterial = null;
            Release(core); Release(arcs); Release(mesh); Release(mat);
            core = arcs = mesh = null; mat = null;
        }

        static void Release(Object o)
        {
            if (!o) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // 12-12 (QT, precision round): Reserve vertex alpha zero for the stone basin. Terrain water already writes full alpha. 建议
        static Mesh Disc(float r, float rim, bool basin)
        {
            const int sides = 32;
            // 12-12 (QT, precision round): Keep red as the only depth ramp on this mesh. 建议
            byte pond = basin ? (byte)0 : (byte)255;
            var v = new List<Vector3> { Vector3.zero }; var c = new List<Color32> { new(255, 0, 0, pond) };
            var tri = new List<int>();
            // 12-12 (QS, review round 10): Spread the depth ramp across the bowl with the same vertex count. 建议
            foreach (float f in new[] { .34f, .67f, .89f, 1f })
            {
                int start = v.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides;
                    v.Add(new Vector3(Mathf.Cos(a) * r * f, 0, Mathf.Sin(a) * r * f));
                    // 12-12 (QS, review round 10): Let only parts of the rim meet the shore band. 建议
                    float edge = rim - .12f + .19f * (.5f + .5f * Mathf.Sin(3 * a + .7f * Mathf.Sin(a)));
                    float d = Mathf.SmoothStep(1, edge, Mathf.InverseLerp(.22f, 1, f));
                    // 12-12 (QT, precision round): The rim and centre must agree on which shore treatment to use. 建议
                    c.Add(new Color32((byte)(Mathf.Clamp01(d) * 255), 0, 0, pond));
                    int x = start + i, y = start + (i + 1) % sides;
                    if (start == 1) tri.AddRange(new[] { 0, y, x });
                    else tri.AddRange(new[] { x - sides, y - sides, x, y - sides, y, x });
                }
            }
            var m = new Mesh { name = "water disc", hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }
}
