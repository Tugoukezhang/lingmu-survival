// 12-12 (QR, review round 9): A match owns the effects. Only the replay asks for beats, never the precomputed final state. 建议
using System.Collections.Generic;
using Lingmu.Rules;
using UnityEngine;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        // 12-13 (QX, battle 2.0): Bound loose mesh particles separately from Shuriken on each tier, even in long relays. 建议
        // 12-13 (QX, battle 2.0): Share the extra mid/high slots across relay crowns and BREAK rays. Keep the low cap. 建议
        const int ComboLimit = 152;
        float comboUntil;
        int Limit => clock < comboUntil ? (Detail == 0 ? 48 : Detail == 1 ? 112 : ComboLimit)
            : (Detail == 0 ? 36 : Detail == 1 ? 80 : 120);
        const float Tau = 2 * Mathf.PI;
        static readonly Vector3 Up = Vector3.up;
        static readonly Color Milk = new Color(1, .975f, .88f);
        static readonly Color Honey = new Color(1, .82f, .53f);
        // 12-13 (QV, review round 11): Reuse the battle fan and its private material for the sole visible beam.
        Vector3 lamp;
        MeshRenderer beam;
        Material beamInk;
        Pet guardian;
        static readonly Color Mist = new Color(.69f, .61f, .85f);
        readonly GaleBrush paint;
        // 12-12 (QS, review round 10): Bind the prewarmed arena renderers once and release their materials with the existing mesh list.
        readonly Material ink;
        readonly List<Object> owned;
        // 12-12 (QT, precision round): The pulse and the sheet are shared by every contact in this arena.
        internal readonly Material strokeInk;
        // 12-13 (QW, owner feedback): Only the flecks use this sheet. The coat now handles its own lighting.
        readonly GaleBrush impact;
        // 12-13 (QW, owner feedback): One arena-owned batch for all live skills. Read learned passives and the displayed outro only. 建议
        readonly GaleBrush skills;
        readonly Lingmu.UI.GaleView battle;
        int Detail => reduced || DeviceTier.ReduceParticles ? 0 : DeviceTier.Current == DeviceTier.Level.Mid ? 1 : 2;
        // 12-12 (QT, precision round): GaleArena owns the painted strength band. The effects only need the current shooter.
        Transform shooterRing;
        readonly Vector3 centre;
        readonly System.Random random;
        // 12-12 (QS, review round 10): Share the projected camera basis across all low cards in this draw.
        Vector3 right, up, front, alongTurf;
        // 12-12 (QT, precision round): Only the colliding pair stops. The camera, other pet poses and ambient ink keep time.
        float clock;
        internal float Clock => clock;
        internal Vector3 wind;
        // 12-12 (QT, precision round): Integrate field travel once, even when a recorded hit repaints the same frame.
        internal float strength;
        float windTravel;
        // 12-12 (QT, precision round): Keep a dense chronological prefix and share the cap with directly drawn accents.
        readonly Fleck[] pool = new Fleck[ComboLimit];
        int live, accents;
        // 12-13 (QX, battle 2.0): One encounter-local fit for the field, all visible actors, the tower and the HUD. 建议
        Vector3 baseEye, lastEye, towerTop, frameEye, pushPoint;
        float baseLens, rimRadius, frameLens, horizontalLens, pushAt = -1, pushEnd, pushFrom;
        float sideRoom, headRoom, footRoom, leftCard, leftFloor, rightCard, leftRoof, rightRoof, cardFloor;
        float toolLeft, toolFloor;
        RectTransform hud, foePanel, teamPanel, hintPanel, railPanel, quickPanel;
        Vector3[] caps, wisps;
        // 12-14 (QX-A r4): Keep the arena's rotated field transform for later summons.
        GaleArena boundArena;
        int wispCount, limitCount;
        readonly Vector4[] limits = new Vector4[32];
        // 12-13 (QX, battle 2.0): Spawn precedes Bind. Keep these references only until the landing pose and tin anchors have been measured. 建议
        readonly List<Pet> opening = new List<Pet>(6);
        // 12-13 (QW, owner feedback): The beat follows replay speed. Only movement and paint ease for a finish. 建议
        internal float Beat { get; private set; }
        internal float Delta { get; private set; }
        internal float Rate { get; private set; } = 1;
        int ticked = -1;
        float finishAt = -1, kickAt = -1, kickLife, kickZoom;
        // 12-13 (QW, owner feedback): Delay the flourish itself until the pair thaws so it cannot bury the first burst.
        Pet finishPet;
        bool kickPending;
        Vector3 impulse;
        // 12-13 (QW, owner feedback): Keep the resolved contact fixed through the shake. A metre spans at least
        // one eighth of the view height in the close-up. Compensate smaller projections up to the brush limits. 建议
        Vector3? kickPoint;
        float frameSlope;
        float Framing(Vector3 at) => Mathf.Clamp(Vector3.Dot(lastEye - at, front) * frameSlope, 1, 1.60f);
        const float FinishTime = .40f;
        bool reduced;
        internal bool ReducedMotion => reduced;

        // 12-12 (QR, review round 9): Ballistic sprites, expanding washes and flat circles all use the same bounded store. 建议
        struct Fleck
        {
            public Brush brush;
            public Vector3 start, velocity;
            public Color tint;
            public float born, life, size, end, angle, spin, gravity;
            public bool flat;
            // 12-13 (QW, owner feedback): A common birth time suffices for both silk and core paint.
            public Pet from, to;
        }

        // 12-12 (QR, review round 9): The shared buffer also covers three simultaneous 24-point ribbons, the cloth, and overlapping cast and catch effects. 建议
        internal GaleFx(Transform root, int seed, Material ink, List<Object> owned)
        {
            random = new System.Random(seed ^ 0x721a);
            centre = root.position;
            // 12-12 (QS, review round 10): The level turf is at the arena origin, including the rotated lighthouse stage. 建议
            this.ink = ink; this.owned = owned;
            ink.SetFloat("_GroundY", centre.y);
            paint = new GaleBrush(root, "gale strokes", ink, owned, 640, 1);
            // 12-12 (QT, precision round): Prewarm one stamp batch and allow extra segments for all relay pairs. 建议
            strokeInk = new Material(ink) { name = "Gale impact" };
            strokeInk.EnableKeyword("GALE_STROKE");
            strokeInk.SetTexture("_BaseMap", Resources.Load<Texture2D>("Gale/GaleImpact"));
            owned.Add(strokeInk);
            impact = new GaleBrush(root, "gale contacts", strokeInk, owned, ComboLimit + 128, 2);
            // 12-13 (QW, owner feedback): Resolve the replay and immutable sheets once, outside the hit path.
            var view = Object.FindAnyObjectByType<Lingmu.UI.GaleView>();
            if (view && view.State?.seed == seed) battle = view;
            var skillInk = new Material(ink) { name = "Gale skills" };
            skillInk.EnableKeyword("GALE_SKILL");
            skillInk.SetTexture("_BaseMap", Resources.Load<Texture2D>("Gale/GaleSkills"));
            owned.Add(skillInk);
            skills = new GaleBrush(root, "gale skills", skillInk, owned, ComboLimit + 96, 1);
            // 12-13 (QX, battle 2.0): Prewarm layered effects once, after the platform motion preference is known.
            ReadMotion();
            PrepareParticles(root);
            PrepareDrawn(root);
        }

        // 12-12 (QS, review round 10): Retain the original contact, progress, pull and break animations. No hierarchy searches during replay. 建议
        internal void Bind(GaleArena arena, Camera cam, Pet leadFoe)
        {
            // 12-14 (QX-A r4): Initial framing and later wisp waves use the same mapping.
            boundArena = arena;
            var root = arena.transform;
            shooterRing = root.Find("shooter ring");
            // 12-13 (QX, battle 2.0): Bind once after GaleView chooses yaw. Wait for the actual posed actors before fitting the lens.
            if (cam) PrepareFrame(arena, cam, leadFoe.boss);

            // 12-13 (QV, review round 11): The water ring adds an uncapped highlight. Leave the field edge to the posts and the long gusts.
            var rim = root.Find("wind ribbon");
            if (rim) rim.GetComponent<MeshRenderer>().enabled = false;
            var dir = arena.Dir(Gale.BeamDir);
            // 12-13 (QV, review round 11): The original fan ends at the ground. Its culling bounds must include the raised, moving endpoint. 建议
            if (leadFoe.boss)
            {
                guardian = leadFoe;
                lamp = arena.W(Gale.BeamApex, arena.LampHeight);
                beam = root.Find("灯塔光束").GetComponent<MeshRenderer>();
                beamInk = beam.sharedMaterial;
                var fan = beam.GetComponent<MeshFilter>().sharedMesh;
                fan.bounds = new Bounds(beam.transform.InverseTransformPoint(centre), Vector3.one * (Gale.Radius * 3));
            }
            // 12-13 (QX, battle 2.0): BossIntro saves the destination before its first yield. Set the landing lens now to avoid a visible cut.
            foreach (var p in opening) if (p.tin != null) BowlRadius(p);
            if (guardian != null && cam) FrameField(cam, opening, true);
            opening.Clear();
            Material veil = null;
            foreach (Transform child in root)
            {
                if (child.name == "calm ring")
                    PropFx.Tint(child.Find("track").GetComponent<Renderer>(), new Color(.48f, .43f, .39f, .61f));
                if (child.name != "fog wreath") continue;
                if (!veil)
                {
                    veil = new Material(ink) { name = "Gale veil" };
                    veil.EnableKeyword("GALE_VEIL");
                    veil.SetTexture("_BaseMap", Resources.Load<Texture2D>("Vfx/VeilTufts"));
                    // 12-12 (QT, precision round): Use the same lens as the visible beam.
                    veil.SetVector("_Lamp", lamp);
                    veil.SetVector("_Beam", new Vector4(dir.x, dir.z, Gale.BeamLength, Mathf.Tan(Gale.BeamAngle * .5f * Mathf.Deg2Rad)));
                    owned.Add(veil);
                }
                // 12-13 (QU, review round 10): Keep the central fog bank denser than its drifting perimeter.
                var mesh = child.GetComponent<MeshFilter>().sharedMesh;
                var core = new Color32[mesh.vertexCount];
                // 12-13 (QU, review round 10): Keep the rear bank visible beyond the wing, inside its existing disc.
                var delta = child.position - leadFoe.holder.position;
                bool rear = cam && Vector3.Dot(delta, cam.transform.forward) > 0 && Vector3.Dot(delta, cam.transform.right) > 0;
                byte wing = (byte)(rear ? 255 : 0);
                for (int i = 0; i < 4; i++) core[i] = new Color32(255, wing, 0, 255);
                mesh.colors32 = core;
                child.GetComponent<Renderer>().sharedMaterial = veil;
            }
        }

        // 12-12 (QR, review round 9): Private random stream so extra petals cannot affect the match or the host scene. 建议
        float R(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
        static Vector3 Radial(float a) => new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
        static Color Alpha(Color c, float a) { c.a *= Mathf.Clamp01(a); return c; }
        Vector3 Ground(Vector3 at) { at.y = centre.y + .095f; return at; }
        // 12-13 (QW, owner feedback): Age the silk, painted burst and trail only on the game's clock, including fixed captures.
        // 12-13 (QX, battle 2.0): Keep the graphic hit accents short while physical plumes and fragments ease through BREAK.
        static bool BeatAccent(Brush brush) => brush is Brush.Flare or Brush.Ray or Brush.Slash;
        float Age(in Fleck f) => (BeatAccent(f.brush) ? Beat : clock) - f.born;

        // 12-13 (QW, owner feedback): View and arena can Update in either order. Advance once, never on a same-frame redraw. 建议
        internal void Tick()
        {
            if (ticked == Time.frameCount) return;
            ticked = Time.frameCount;
            // 12-13 (QX, battle 2.0): Remember the visible drawing mode before release, including a rail that misses every foe.
            if (battle && battle.Phase is "rail" or "aim") drawingRail = battle.Phase == "rail";
            float speed = ReplaySpeed;
            float step = Time.deltaTime * speed;
            float progress = (Beat - finishAt) / FinishTime;
            float motion = progress < 0 || progress >= 1 ? 1 : Mathf.SmoothStep(.42f, 1, (progress - .45f) / .55f);
            // 12-13 (QX, battle 2.0): Overlapping BREAK and calm slowdowns take the slower rate once, never multiply. 建议
            float breaking = (Beat - breakAt) / BreakTime;
            if (breaking >= 0 && breaking < 1)
                motion = Mathf.Min(motion, Mathf.SmoothStep(.32f, 1, (breaking - .60f) / .40f));
            Rate = speed * motion;
            Delta = step * motion;
            Beat += step;
            clock += Delta;
            // 12-13 (QX, battle 2.0): Age physical particles here. The screen flash starts with the first rendered key.
            StepParticles();
            // 12-13 (QW, owner feedback): Reserve one shared cue after the longest same-frame hold. Victory already has its own seal. 建议
            if (finishPet == null) return;
            finishAt = Mathf.Max(finishAt, ContactUntil);
            if (Beat < finishAt) return;
            var pet = finishPet;
            finishPet = null;
            if (battle) battle.FinishCue();
            if (resultShown || (battle && battle.Phase == "done") || !pet.jelly || !pet.holder.gameObject.activeInHierarchy) return;
            float size = pet.DisplayHeight;
            Emit(Brush.JoySeal, Ground(pet.jelly.position), default, size, .43f, Alpha(Honey, .88f),
                spin: 1.2f, end: size * 1.86f, flat: true);
            Rise(pet, Brush.Glint, Brush.Blossom);
        }

        // 12-13 (QW, owner feedback): Multiple friends can settle together. Do not restart the slow motion for each one.
        internal void Finish(Pet pet)
        {
            // 12-13 (QW, owner feedback): An immediate final result can take over a pending friendship flourish.
            if (Beat - finishAt < FinishTime && (!battle || battle.Phase != "done")) return;
            finishAt = Mathf.Max(Beat, ContactUntil);
            finishPet = pet;
        }

        // 12-12 (QT, precision round): Compact once per Update in paint order. A second Draw in the same frame cannot age the core. 建议
        void Expire()
        {
            int keep = 0;
            for (int i = 0; i < live; i++)
            {
                ref var f = ref pool[i];
                if (Age(f) >= f.life) continue;
                if (i != keep) pool[keep] = f;
                keep++;
            }
            if (keep < live) System.Array.Clear(pool, keep, live - keep);
            live = keep;
        }

        // 12-12 (QT, precision round): On overflow shed the oldest loose marks first. Preserve a new contact when the relay reserve closes.
        void Trim(int budget)
        {
            if (live <= budget) return;
            int drop = live - budget, keep = 0;
            for (int i = 0; i < live; i++)
            {
                // 12-13 (QX, battle 2.0): Protect the pulse, shock fronts, capture and links before loose debris.
                // 12-13 (QX, battle 2.0): Keep the leading stroke and footprint if loose sparks have to make room.
                // 12-13 (QX, battle 2.0): A crowded low-tier relay may shed a trailing glint. Preserve the starburst at the centre.
                bool key = pool[i].brush is Brush.Flare or Brush.Slash or Brush.Shock or Brush.Closing or Brush.GoldSilk or Brush.Boing or Brush.Sunburst ||
                    (pool[i].flat && (int)pool[i].brush >= (int)Brush.Glow) ||
                    IsSeal(pool[i].brush) || pool[i].from != null;
                if (drop > 0 && (!key || keep >= budget)) { drop--; continue; }
                if (i != keep) pool[keep] = pool[i];
                keep++;
            }
            System.Array.Clear(pool, keep, live - keep);
            live = keep;
        }

        // 12-12 (QT, precision round): Reserve delayed flecks in the same pool, including the segment chain for a relay.
        void Emit(Brush brush, Vector3 start, Vector3 velocity, float size, float life, Color tint,
            float gravity = 0, float spin = 0, float angle = 0, float end = 0, bool flat = false, float delay = 0,
            Pet from = null, Pet to = null)
        {
            Trim(Limit - 1);
            // 12-13 (QW, owner feedback): A refreshed link uses this same time origin.
            pool[live++] = new Fleck { brush = brush, start = start, velocity = velocity, size = size,
                // 12-13 (QX, battle 2.0): A capture coroutine can emit after the last Draw. Arm its short flash at first submission.
                life = life, tint = tint, born = BeatAccent(brush) ? float.PositiveInfinity : clock + delay,
                gravity = gravity, spin = spin, angle = angle, end = end,
                flat = flat, from = from, to = to };
        }

        // 12-12 (QS, review round 10): Space out the secondary beat without a coroutine or another pool. 建议
        internal void Ring(Vector3 at, Color tint, float diameter, float life, float delay = 0)
            => Emit(Brush.Ring, Ground(at), default, .58f, life, tint, end: diameter, flat: true, delay: delay);

        // 12-12 (QS, review round 10): Thin decorative fans by about a third while retaining single cues and even angular spacing. 建议
        internal void Scatter(Brush brush, Vector3 at, int count, float size, float speed, Color tint, float delay = 0)
        {
            count = Mathf.Max(1, Mathf.RoundToInt(count * .65f));
            float angle = R(0, Tau);
            for (int i = 0; i < count; i++)
            {
                var radial = Radial(angle + Tau * i / count);
                bool soft = brush is Brush.Puff or Brush.Mist;
                float spin = brush == Brush.Heart ? R(-.7f, .7f) : R(-5, 5);
                Emit(brush, at + radial * size * .52f, (radial * R(.6f, 1) + Up * R(.52f, 1.26f)) * speed,
                    size * R(.81f, 1.2f), soft ? .49f : R(.57f, .88f), tint, soft ? .4f : speed * 1.9f,
                    // 12-12 (QS, review round 10): Offset the birth time to preserve the original start point. 建议
                    spin, R(-.45f, .45f), soft ? size * 1.7f : size * .37f, delay: delay);
            }
        }

        // 12-12 (QT, precision round): Only the participants hold their poses, so no arena clock or system setting needs to pause.
        // 12-12 (QR, review round 9): Read OS preferences at entry and on return from Settings, never in the draw loop. 建议
#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.I1)]
        static extern bool UIAccessibilityIsReduceMotionEnabled();
#endif
        internal static bool MotionReduced()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var os = new AndroidJavaClass("android.os.Build$VERSION");
                if (os.GetStatic<int>("SDK_INT") >= 26)
                {
                    using var anim = new AndroidJavaClass("android.animation.ValueAnimator");
                    return !anim.CallStatic<bool>("areAnimatorsEnabled");
                }
                else
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    using var resolver = activity.Call<AndroidJavaObject>("getContentResolver");
                    using var settings = new AndroidJavaClass("android.provider.Settings$Global");
                    return settings.CallStatic<float>("getFloat", resolver, "animator_duration_scale", 1f) <= 0;
                }
            }
            catch (AndroidJavaException) { return true; }
#elif UNITY_IOS && !UNITY_EDITOR
            return UIAccessibilityIsReduceMotionEnabled();
#else
            return false;
#endif
        }

        internal void ReadMotion()
        {
            reduced = MotionReduced();
            // 12-13 (QW, owner feedback): Discard any pending kick when the OS switches to reduced motion. 建议
            // 12-13 (QX, battle 2.0): Clear the entire push on an accessibility change, including the BREAK hold. 建议
            if (reduced) { kickAt = pushAt = -1; kickPending = false; }
        }

        // 12-13 (QW, owner feedback): Keep a single winning impulse and its focus when several contacts coincide. 建议
        internal void Shake(float amp, Vector3 direction, float zoom = 0, float life = .18f, Vector3? point = null)
        {
            if (reduced) return;
            float left = kickPending ? 1 : kickAt < 0 ? 0 : Mathf.Clamp01(1 - (Beat - kickAt) / kickLife);
            if (amp < impulse.magnitude * left * left) return;
            impulse = Vector3.ProjectOnPlane(direction, front).normalized * amp;
            kickLife = life;
            // 12-13 (QW, owner feedback): Clear the previous focus on an unanchored kick.
            kickZoom = zoom;
            kickPoint = point;
            kickPending = true;
        }

        // 12-13 (QX, battle 2.0): Project the playable rim at the previous reference depth. A shallower view spends less height on empty turf. 建议
        void PrepareFrame(GaleArena arena, Camera cam, bool boss)
        {
            var eye = cam.transform;
            float lens = Mathf.Tan(.5f * cam.fieldOfView * Mathf.Deg2Rad);
            float depth = Vector3.Dot(centre - eye.position, eye.forward);
            if (!boss)
            {
                // 12-13 (QX, battle 2.0): Preserve the old reference size across aspects without retreating on every moving head. 建议
                var far = Vector3.ProjectOnPlane(eye.forward, Up).normalized;
                var head = centre + far * (Gale.Radius - Gale.PetR) + Up * (GaleArena.PetHeight * 1.21f + .55f);
                var local = eye.InverseTransformPoint(head);
                depth += Mathf.Max(0, local.y / (.80f * lens) - local.z);
            }
            else towerTop = arena.W(Gale.BeamApex, LighthouseView.ModelHeight);

            // 12-13 (QX, battle 2.0): Keep the selected yaw and the intro's landing pose. Never rotate the lens during a drag. 建议
            float angle = Mathf.Asin(-eye.forward.y) * Mathf.Rad2Deg;
            // 12-13 (QX, battle 2.0): The field camera starts closer on 20:9. Compensate without stretching the world or changing yaw. 建议
            float wide = Mathf.InverseLerp(1.78f, 2.22f, cam.aspect);
            float pitch = boss ? 29f : Mathf.Lerp(33, 23.5f, Mathf.InverseLerp(1.22f, 1.78f, cam.aspect)) - 1.5f * wide;
            eye.rotation = Quaternion.AngleAxis(Mathf.Min(0, pitch - angle), eye.right) * eye.rotation;
            right = eye.right; up = eye.up; front = -eye.forward;
            baseEye = centre + front * depth;
            baseLens = lens / (boss ? 1.29f : 1.12f * 1.20f);
            rimRadius = battle ? battle.State.field.radius : Gale.Radius;
            lastEye = eye.position = baseEye - up * (boss ? -.48f : .15f);
            if (!battle) return;

            // 12-13 (QX, battle 2.0): Cache only fixed HUD cards. Ignore temporary pop scales and moving intent bubbles.
            hud = (RectTransform)battle.transform;
            foePanel = hud.Find("foe card") as RectTransform;
            teamPanel = hud.Find("me card") as RectTransform;
            hintPanel = hud.Find("hint") as RectTransform;
            railPanel = hud.Find("button 风轨") as RectTransform;
            quickPanel = hud.Find("button 一键安抚") as RectTransform;
            var field = battle.State.field;
            caps = new Vector3[field.bumpers.Count];
            for (int i = 0; i < caps.Length; i++) caps[i] = arena.W(field.bumpers[i].p, Gale.BumperR);
            // 12-14 (QX-A r4): A boss starts with an empty field and replenishes it during replay.
            SyncWisps(field);
        }

        // 12-14 (QX-A r4): Replace the live prefix at summon time. Reuse storage even after a pop swapped the last wisp in. 建议
        internal void SyncWisps(GaleField field)
        {
            wispCount = boundArena ? field.wisps.Count : 0;
            if (wisps == null || wisps.Length < wispCount) wisps = new Vector3[wispCount];
            for (int i = 0; i < wispCount; i++) wisps[i] = boundArena.W(field.wisps[i], .31f);
        }

        // 12-13 (QX, battle 2.0): Physics consumes the entire shot on release. Remove a wisp from framing only on its replayed pop. 建议
        void ForgetWisp(Vector3 at)
        {
            for (int i = 0; i < wispCount; i++)
                if (Vector3.ProjectOnPlane(wisps[i] - at, Up).sqrMagnitude < .001f)
                {
                    wisps[i] = wisps[--wispCount];
                    return;
                }
        }

        // 12-13 (QX, battle 2.0): A new hit can extend a push without snapping out first. Use the stamp's own visible lifetime. 建议
        void PushIn(Vector3 at)
        {
            if (reduced) return;
            pushFrom = PushWeight();
            pushAt = Beat;
            pushEnd = Beat + .1f;
            pushPoint = at;
        }

        // 12-13 (QX, battle 2.0): Three replay frames in, ten back. The hold is independent of the physical slow motion. 建议
        float PushWeight()
        {
            if (reduced || pushAt < 0) return 0;
            if (Stamping) pushEnd = Mathf.Max(pushEnd, Beat);
            float rise = Mathf.SmoothStep(pushFrom, 1, (Beat - pushAt) / .1f);
            return rise * Mathf.SmoothStep(1, 0, (Beat - pushEnd) * 3);
        }

        // 12-13 (QX, battle 2.0): Use the same safe-area coordinates and logical card dimensions as GaleView. 建议
        void ReadHud(Camera cam, bool landing)
        {
            var safe = Lingmu.UI.UiKit.SafeArea;
            float w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
            if (safe.width <= 0 || safe.height <= 0) safe = new Rect(0, 0, w, h);
            float width = hud ? Mathf.Max(1, hud.rect.width) : 1920;
            float height = hud ? Mathf.Max(1, hud.rect.height) : 1080;
            float sx = 2 * safe.width / (width * w), sy = 2 * safe.height / (height * h);
            float left = 2 * safe.xMin / w - 1, edge = 2 * safe.xMax / w - 1;
            float top = 2 * safe.yMax / h - 1, bottom = 1 - 2 * safe.yMin / h;
            float hint = guardian != null ? 94 : 188;
            if (!landing && hintPanel && hintPanel.gameObject.activeSelf)
                hint = Mathf.Max(hint, 104 + hintPanel.rect.height);
            float opponent = foePanel ? foePanel.rect.width : 566;
            float team = teamPanel ? teamPanel.rect.width : 557;
            float card = teamPanel ? teamPanel.rect.height : 236;
            // 12-13 (QX, battle 2.0): Express clearances in half-screen units. The two upper corners and the mode card have different depths. 建议
            sideRoom = Mathf.Max(.25f, Mathf.Min(-left, edge) - .025f) * cam.aspect;
            headRoom = Mathf.Max(.22f, top - sy * (hint + 9));
            footRoom = Mathf.Max(.22f, bottom - sy * 182);
            leftCard = left + sx * (opponent + 68);
            leftFloor = left + sx * (team + 68);
            rightCard = edge - sx * 354;
            leftRoof = Mathf.Max(.22f, top - sy * 228);
            rightRoof = Mathf.Max(.22f, top - sy * 271);
            cardFloor = Mathf.Max(.22f, bottom - sy * (card + 40));
            toolFloor = Mathf.Max(.22f, bottom - sy * 308);
            // 12-13 (QX, battle 2.0): Only the raised rail or quick-action button consumes this second row. 建议
            bool rail = !landing && railPanel && railPanel.gameObject.activeSelf;
            bool quick = !landing && quickPanel && quickPanel.gameObject.activeSelf;
            // 12-13 (QX, battle 2.0): Widening the lens can move a prop from the outer margin onto the right-hand buttons. 建议
            toolLeft = rail || quick ? edge - sx * (rail ? 464 : 283) : float.PositiveInfinity;
        }

        // 12-13 (QX, battle 2.0): Each projected footprint gives two linear constraints on camera elevation at any lens slope. 建议
        void Reserve(Vector3 at, float halfWidth, float halfHeight = 0)
        {
            var d = at - frameEye;
            float z = Mathf.Max(.1f, Vector3.Dot(d, -front));
            float x = Vector3.Dot(d, right), y = Vector3.Dot(d, up);
            frameLens = Mathf.Max(frameLens, (Mathf.Abs(x) + halfWidth) / (sideRoom * z));
            float l = (x - halfWidth) / (horizontalLens * z), r = (x + halfWidth) / (horizontalLens * z);
            float roof = headRoom, floor = footRoom;
            if (l < leftCard) roof = Mathf.Min(roof, leftRoof);
            if (r > rightCard) roof = Mathf.Min(roof, rightRoof);
            if (l < leftFloor) floor = Mathf.Min(floor, cardFloor);
            if (r > toolLeft) floor = Mathf.Min(floor, toolFloor);
            limits[limitCount++] = new Vector4(halfHeight - y, z * floor, -halfHeight - y, z * roof);
        }

        // 12-13 (QX, battle 2.0): Solve the nearest admissible lens once. Only test pairs when the requested zoom cannot fit vertically. 建议
        float FitElevation(float preferred)
        {
            float low = float.MinValue, high = float.MaxValue;
            for (int pass = 0; pass < 2; pass++)
            {
                low = float.MinValue; high = float.MaxValue;
                for (int i = 0; i < limitCount; i++)
                {
                    var v = limits[i];
                    low = Mathf.Max(low, v.x - v.y * frameLens);
                    high = Mathf.Min(high, v.z + v.w * frameLens);
                }
                if (low <= high || pass != 0) break;
                for (int i = 0; i < limitCount; i++)
                for (int j = 0; j < limitCount; j++)
                {
                    var a = limits[i]; var b = limits[j];
                    frameLens = Mathf.Max(frameLens, (a.x - b.z) / (a.y + b.w));
                }
            }
            return Mathf.Clamp(preferred, low, Mathf.Max(low, high));
        }

        // 12-13 (QX, battle 2.0): Resolve the whole visible pose together. The camera cannot chase the saved end state or the hidden tall coat. 建议
        void FrameField(Camera cam, List<Pet> pets, bool landing = false)
        {
            if (rimRadius <= 0 || cam.transform.position != lastEye) return;
            // 12-13 (QX, battle 2.0): Leave the entrance animation and an in-progress gesture in their own fixed projection. 建议
            if (!landing && battle)
            {
                if (battle.Phase is "intro" or "rail") return;
                if (battle.Phase == "aim" && !Stamping && !kickPending && Beat > pushEnd + .34f)
                    foreach (var p in pets) if (p.charging || p.pull > 0) return;
            }
            ReadHud(cam, landing);
            if (kickPending) { kickAt = Beat; kickPending = false; }
            float t = Beat - kickAt;
            float kick = reduced || kickAt < 0 ? 0 : Mathf.Clamp01(1 - t / kickLife);
            kick *= kick;
            float push = PushWeight();
            float finish = reduced ? 0 : Mathf.Clamp01((Beat - finishAt) / FinishTime);
            float extra = Mathf.Max(kickZoom * kick, .048f * Mathf.Sin(Mathf.PI * finish));
            float zoom = Mathf.Max(extra, .06f * push);
            var offset = impulse * (kick * Mathf.Cos(Tau * 6 * t));
            var point = push > 0 ? pushPoint : kickPoint ?? centre;
            offset += Vector3.ProjectOnPlane(point - centre, front) * zoom;
            frameEye = baseEye + right * Vector3.Dot(offset, right);
            frameLens = Mathf.Tan(Mathf.Atan(baseLens) * (1 - zoom));
            horizontalLens = frameLens * cam.aspect;
            limitCount = 0;

            // 12-13 (QX, battle 2.0): Fit the rule rim horizontally, with the reachable tin centres between the upper and lower HUD strips. 建议
            float z = Vector3.Dot(centre - frameEye, -front);
            float r = rimRadius + .06f, dz = r * up.y;
            float x = Mathf.Abs(Vector3.Dot(centre - frameEye, right));
            float den = Mathf.Max(.01f, z * z - dz * dz);
            frameLens = Mathf.Max(frameLens, (x * z + r * Mathf.Sqrt(den + up.y * up.y * x * x)) / (sideRoom * den));
            var far = Vector3.ProjectOnPlane(-front, Up).normalized;
            // 12-13 (QX, battle 2.0): The guardian needs room above both wings and the tower. Keep all active props clear independently. 建议
            float wide = Mathf.InverseLerp(1.78f, 2.22f, cam.aspect);
            float reach = (guardian != null ? .69f * rimRadius : rimRadius - Gale.PetR - .60f * wide) * (1 - .11f * push);
            Reserve(centre - far * reach, 0);
            // 12-13 (QX, battle 2.0): Even at the closest aim retain the physical near lip, allowing only scenery to run under the controls. 建议
            float near = rimRadius * front.y;
            limits[limitCount++] = new Vector4(near, (z - rimRadius * up.y) * (.982f + .12f * push), near, z);
            Reserve(centre + far * r, 0);
            if (guardian != null) Reserve(towerTop, .43f);
            if (caps != null)
                for (int i = 0; i < caps.Length; i++) Reserve(caps[i], Gale.BumperR, Gale.BumperR);
            for (int i = 0; i < wispCount; i++) Reserve(wisps[i], Gale.WispR * 1.47f, Gale.WispR);
            foreach (var p in pets)
            {
                if (!p.jelly || !p.holder.gameObject.activeInHierarchy) continue;
                // 12-13 (QX, battle 2.0): Use the separated footprint while resting. Idle breathing must not move the camera.
                var feet = p.tail.live || p.locked ? p.jelly.position : p.holder.position + p.setback;
                float h = p.DisplayHeight;
                Reserve(feet, p.Footprint, .09f);
                Reserve(feet + Up * h, p.Footprint);
                if (p.boss) Reserve(feet + Up * (.52f * h), GaleArena.GuardianSpan * .5f, .23f * h);
                else if (p.tail.left > 0) Reserve(feet + Up * (.51f * h), .66f * h, .64f * h);
            }

            // 12-13 (QX, battle 2.0): Apply the bounded elevation instead of resetting to the old trio pose after the punch. 建议
            float rise = FitElevation((guardian != null ? -.48f : .15f) - Vector3.Dot(offset, up));
            cam.transform.position = lastEye = frameEye - up * rise;
            cam.fieldOfView = 2 * Mathf.Atan(frameLens) * Mathf.Rad2Deg;
        }

        // 12-12 (QR, review round 9): Age once per frame even if a coroutine repaints the just-resolved pose later this frame. 建议
        // 12-12 (QT, precision round): Follow the fastest travelling body, including the receiver of a pass.
        internal void Advance(Camera cam, List<Pet> pets)
        {
            // 12-12 (QT, precision round): The held pair no longer pauses unrelated trails and field animation. Keep wind phase continuous across turns. 建议
            // 12-13 (QW, owner feedback): Keep the coat accent on the beat even while the finishing motion slows. 建议
            Tick();
            windTravel += Mathf.Lerp(1.5f, 4.5f, strength) * Delta;
            Expire();
            foreach (var pet in pets)
                if (pet.tail.flashUntil > 0 && Beat + .0001f >= pet.tail.flashUntil) WarmHit(pet, 0);
            // 12-13 (QX, battle 2.0): Resolve placement once poses are available in Draw, also reached by replay and intro coroutines.
        }

        void Card(Brush b, Vector3 at, float size, Color tint, float roll = 0)
        {
            float height = at.y - centre.y;
            // 12-12 (QT, precision round): Count free-standing hearts and cheer stars before reserving the transient slots.
            if (height <= 0) return;
            accents++;
            float x = Mathf.Cos(roll) * size, y = Mathf.Sin(roll) * size;
            float reach = GaleBrush.HalfSpan(b) * (Mathf.Abs(x) + Mathf.Abs(y));
            var vertical = Vector3.Lerp(alongTurf, up, height / Mathf.Max(.01f, reach));
            at.y = Mathf.Max(at.y, centre.y + .11f + reach * vertical.y);
            paint.Stamp(b, at, right * x + vertical * y, vertical * x - right * y, Alpha(tint, height / .09f), air: true);
        }

        // 12-13 (QV, review round 11): Aim the existing additive fan at the live pendant and measure the coat edge along its screen direction. 建议
        void Lamplight(Pet pet, Camera cam)
        {
            float h = pet.DisplayHeight;
            var aim = pendant ? pendant.position : chest ? chest.position : pet.jelly.TransformPoint(Up * (.48f * h));
            // 12-13 (QW, owner feedback): Land on the lamp-facing edge of the live front fog bank. Return to the pendant once it clears. 建议
            if (fogVisible)
            {
                var bank = pet.jelly.position + Up * (.22f * h) + front * .95f;
                aim = bank + Vector3.ProjectOnPlane(lamp - bank, front).normalized * (.27f * GaleArena.GuardianSpan);
            }
            var axis = aim - lamp;
            var start = cam.WorldToScreenPoint(lamp);
            var end = cam.WorldToScreenPoint(aim);
            Vector2 ray = end - start;
            beam.enabled = start.z > 0 && end.z > 0 && ray.sqrMagnitude >= 1;
            if (!beam.enabled) return;
            var along = (right * ray.x + up * ray.y).normalized;
            var side = Vector3.Cross(front, along);
            // 12-13 (QV, review round 11): Project the fitted coat at its own depth so the feather begins before the chest, even side-on. 建议
            var mid = pet.jelly.position + Up * (.5f * h);
            float reach = .5f * h;
            if (pet.skin)
            {
                var box = pet.skin.localBounds;
                var pose = pet.skin.localToWorldMatrix;
                mid = pose.MultiplyPoint3x4(box.center);
                reach = Vector3.Scale(pose.transpose.MultiplyVector(along), box.extents).magnitude;
            }
            var edge = cam.WorldToScreenPoint(mid - along * reach);
            float screenT = Mathf.Clamp01(Vector2.Dot(edge - start, ray) / ray.sqrMagnitude);
            float coatT = screenT * start.z / Mathf.Lerp(end.z, start.z, screenT);
            // 12-13 (QW, owner feedback): Reserve both soft cones against the same viewport allowance, including the intro close-up. 建议
            if (fogVisible) coatT = 1;
            float width = .24f * h;
            width *= skills.LampScale(lamp, aim, side * width);
            if (width <= 0) { beam.enabled = false; return; }
            beamInk.SetVector("_Lamp", new Vector4(lamp.x, lamp.y, lamp.z, width));
            beamInk.SetVector("_Beam", new Vector4(axis.x, axis.y, axis.z, coatT * axis.magnitude));
            // 12-13 (QW, owner feedback): One cream centre inside the existing additive feather. The two ellipses use the painted fog and gold seals. 建议
            var edgeWorld = side * width;
            var tip = lamp + axis * coatT;
            var rootEdge = edgeWorld * .055f;
            var tipEdge = edgeWorld * (.66f * coatT);
            paint.Strip(Brush.Haze, lamp - rootEdge, lamp + rootEdge, tip + tipEdge, tip - tipEdge,
                Alpha(Milk, .83f), Alpha(Honey, fogVisible ? .63f : .07f), .32f, .73f, true);
            if (fogVisible)
            {
                float phase = reduced ? .35f : Mathf.Repeat(clock * 1.36f, 1);
                float span = width * (1.15f + .65f * phase);
                float fade = 1 - Mathf.SmoothStep(0, 1, (phase - .55f) / .45f);
                skills.Stamp(Brush.FogSeal, tip, side * span, along * (.70f * span), Alpha(Color.white, .92f * fade), true);
                skills.Stamp((Brush)((int)Brush.Seal + 2), tip, side * (.78f * span), along * (.54f * span),
                    Alpha(Color.white, .94f - .34f * phase), true);
            }
            // 12-13 (QV, review round 11): Keep motes on the clear part of the same cone and out of the protected coat. 建议
            int motes = DeviceTier.ReduceParticles ? 3 : 6;
            for (int i = 0; i < motes; i++)
            {
                float t = Mathf.Repeat(.105f * clock + i * .618f, 1);
                float u = (.17f + .74f * t) * coatT;
                float sway = Mathf.Sin(1.4f * clock + i * 2.4f);
                var at = lamp + axis * u + side * (width * u * sway * .58f);
                float fade = Mathf.Sin(t * Mathf.PI);
                Card(Brush.Dot, at, .064f + .042f * fade, Alpha(Milk, fade * .35f));
            }
        }

        // 12-13 (QU, review round 10): Offset the banks in depth, phase and height. Even the last shield has a translucent front and back. 建议
        void Shield(Pet pet, int layers)
        {
            // 12-13 (QW, owner feedback): Use the last displayed wreath count for the next cast, never the simulated end of a shot. 建议
            fogVisible = layers > 0;
            if (layers <= 0) return;
            float h = pet.DisplayHeight, density = Mathf.Clamp01(layers / 3f);
            int banks = DeviceTier.ReduceParticles || layers < 3 ? 2 : 3;
            accents += banks;
            for (int layer = 0; layer < banks; layer++)
            {
                float phase = clock * (.64f + .16f * layer) + layer * 2.4f;
                float width = GaleArena.GuardianSpan * (.44f + .13f * density - .04f * layer);
                var vertical = up * (h * (.12f + .095f * density));
                var mid = pet.jelly.position + Up * (h * (.22f - .037f * layer))
                    + right * (.35f * Mathf.Sin(phase)) + front * (.95f + .42f * layer);
                var tint = Color.Lerp(Mist, Color.white, .32f + .28f * layer);
                tint.a = (.12f + .33f * density) * (1 - .11f * layer);
                var prev = Vector3.zero;
                for (int i = 0; i <= 6; i++)
                {
                    float u = i / 6f, x = 2 * u - 1;
                    var point = mid + right * (x * width) - front * (1.65f * x * x)
                        + up * (.068f * Mathf.Sin(phase + 4 * x));
                    if (i > 0) paint.Strip(Brush.FogBank, prev - vertical, prev + vertical, point + vertical, point - vertical,
                        tint, tint, u - 1f / 6, u, true);
                    prev = point;
                }
            }
        }

        // 12-12 (QT, precision round): Read the shield state again on same-frame coroutine redraws.
        internal void Draw(List<Pet> pets, Camera cam, int fogCount)
        {
            right = cam.transform.right; up = cam.transform.up; front = -cam.transform.forward;
            alongTurf = Vector3.ProjectOnPlane(-front, Up).normalized;
            var shooter = shooterRing && shooterRing.gameObject.activeSelf ? shooterRing.parent : null;
            // 12-12 (QT, precision round): Include the independent ambient marks in the budget on each redraw.
            accents = 0;
            // 12-13 (QW, owner feedback): Resolve each contact once and reserve the visible main shape before any trail, decal or loose chip.
            // 12-13 (QX, battle 2.0): Only a currently drawn HDR core can turn on bloom. All scrolling follows the replay clock. 建议
            // 12-13 (QX, battle 2.0): Replay once at the resolved pose, before coroutine capture.
            DrawBreak();
            // 12-13 (QX, battle 2.0): Place the camera before projecting any contacts, including same-frame coroutine redraws. 建议
            FrameField(cam, pets);
            frameSlope = .25f / cam.projectionMatrix.m11;
            if (glow) glow.weight = 0;
            flowInk.SetFloat(FlowClock, clock);
            skills.BeginSkills(cam, impact);
            // 12-13 (QW, owner feedback): Bind after all pets have spawned, while the wild list is still in replay order.
            if (!movesBound) BindWildMoves(pets);
            for (int i = 0; i < pending; i++) Burst(cam, bonks[i]);
            // 12-13 (QX, battle 2.0): No contact movie pass or retained pet references after this draw.
            if (pending > 0) System.Array.Clear(bonks, 0, pending);
            pending = 0;
            Outro();
            // 12-13 (QV, review round 11): Keep the beam and its source together when the last guardian holder disappears.
            if (beam && (!guardian.holder || !guardian.holder.gameObject.activeInHierarchy)) beam.enabled = false;
            Wind(pets, cam);
            foreach (var p in pets)
            {
                // 12-13 (QX, battle 2.0): Discard pending lid cues on hide so capture cannot replay them on a later reveal. 建议
                if (!p.jelly || !p.holder.gameObject.activeInHierarchy) { p.tail.lidCue = 0; continue; }
                // 12-12 (QR, review round 9): Ground the visible paws. The contact patch softens as the pet lifts or shrinks and never tilts with the rig. 建议
                var feet = p.jelly.position;
                float lift = Mathf.Clamp01((feet.y - centre.y) / p.height);
                float span = p.height * p.holder.localScale.x * (1.04f + .35f * lift);
                paint.Stamp(Brush.Haze, Ground(feet), Vector3.right * span, Vector3.forward * span,
                    new Color(.16f, .14f, .18f, .64f * (1 - lift)));
                // 12-12 (QS, review round 10): Non-shooters had no team marker. Centre gold on the same visible feet as the shadow. 建议
                if (!p.foe && shooter && shooter != p.holder)
                    paint.Stamp(Brush.Ring, Ground(feet), Vector3.right * 1.64f, Vector3.forward * 1.64f, new Color(1, .87f, .58f, .56f));
                // 12-12 (QT, precision round): Draw from the resolved pose even while the holder advances through a pass. 建议
                // 12-13 (QW, owner feedback): Rail drawing and wild wind-up have no pull value. Clear the stamp immediately on cancel. 建议
                if (p.charging || p.pull > 0) { Gather(p); Charge(p); }
                else { p.tail.chargeAt = -1; Uncharge(p); }
                // 12-13 (QU, review round 10): Place both effects after pose resolution, including a coroutine repaint before LateUpdate.
                if (p.boss)
                {
                    Shield(p, fogCount);
                    Lamplight(p, cam);
                }
                // 12-13 (QW, owner feedback): Give the runner priority over the idle affection wash.
                // 12-13 (QX, battle 2.0): Update persistent rings and veil after separation, before the screenshot coroutine.
                DrawShell(p, cam);
                Travel(p);
                Ribbon(p, cam);
                if (p.snackUntil > 0) SnackArc(p);
                if (p.dizzy > 0 && !p.boss) DizzyStars(p);
            }
            if (vineEnd > clock) Vines();
            // 12-13 (QW, owner feedback): Count loose cards and the calm wash with contacts, after the permanent shadows and environment.
            paint.budget = skills;
            Trim(Mathf.Max(0, Limit - accents));
            // 12-13 (QW, owner feedback): Protect the latest paw print before the optional airborne flecks.
            for (int i = live - 1; i >= 0; i--)
            {
                ref var mark = ref pool[i];
                if (!IsSeal(mark.brush)) continue;
                float age = Age(mark);
                if (age >= 0) DrawSkill(mark, age, age / mark.life);
            }
            for (int i = 0; i < live; i++)
            {
                ref var f = ref pool[i];
                // 12-13 (QX, battle 2.0): Only footprints still use the priority pass.
                if (IsSeal(f.brush)) continue;
                // 12-13 (QX, battle 2.0): Start once, even if the same captured frame is redrawn after a contact. 建议
                if (float.IsPositiveInfinity(f.born)) f.born = Beat;
                float t = Age(f);
                if (t < 0 || t >= f.life) continue;
                // 12-13 (QX, battle 2.0): Draw replay mesh particles ahead of the legacy skill index range.
                float k = t / f.life;
                if ((int)f.brush >= (int)Brush.Shock) { DrawLayer(f, t, k); continue; }
                // 12-13 (QW, owner feedback): Keep skill cells out of the existing impact sheet's shard fallback.
                if ((int)f.brush >= (int)Brush.Ember) { DrawSkill(f, t, k); continue; }
                if ((int)f.brush >= (int)Brush.Pearl) { DrawImpact(f, t, k); continue; }
                float fade = f.brush is Brush.Heart or Brush.Petal ? 1 - Mathf.SmoothStep(0, 1, (k - .64f) / .36f) : 1 - k * k;
                float size = Mathf.Lerp(f.size, f.end, f.end > f.size ? 1 - (1 - k) * (1 - k) : k * k);
                var at = f.start + f.velocity * t - Up * (.5f * f.gravity * t * t);
                var tint = Alpha(f.tint, fade);
                if (f.flat) paint.Stamp(f.brush, at, Vector3.right * size, Vector3.forward * size, tint);
                else
                {
                    if (f.brush == Brush.Star) size *= .86f + .24f * Mathf.Cos(k * 12);
                    Card(f.brush, at, size, tint, f.angle + t * f.spin);
                }
            }
            // 12-13 (QW, owner feedback): Give idle hearts the remaining area only. Release the shared sheet before the next camera redraw.
            foreach (var p in pets)
                if (p.foe && p.jelly && p.holder.gameObject.activeInHierarchy) Affection(p);
            paint.budget = null;
            paint.Flush();
            // 12-13 (QW, owner feedback): Flush even an empty frame so no retired glyph or link stays visible.
            skills.Flush();
            impact.Flush();
            // 12-13 (QX, battle 2.0): Flush empty frames too, so a captured foe cannot leave its last ring on the field.
            streams.Flush();
            petals.Flush();
            drawn.Draw(cam, clock);
        }

        // 12-12 (QR, review round 9): Reuse the visible guide samples plus the few live pet positions. Never sample the simulated end state. 建议
        internal readonly List<Vector3> windGaps = new List<Vector3>(64);

        // 12-13 (QV, review round 11): Mask the whole projected segment, including its width, so a raised head or a winged boss is safe between samples. 建议
        readonly List<Vector3> faces = new List<Vector3>(6);
        float maxProjection, skillUntil, windAlpha;
        // 12-13 (QW, owner feedback): The runner's solid mesh naturally occludes its low wake. Keep protecting the other eyes.
        bool CrossesFace(Vector3 a, Vector3 b, float halfWidth, Tail runner = null)
        {
            float z = Mathf.Min(a.z, b.z) - halfWidth;
            if (z <= 0) return true;
            float pad = halfWidth * maxProjection / z;
            Vector2 segment = b - a;
            float length2 = Mathf.Max(.0001f, segment.sqrMagnitude);
            // 12-13 (QW, owner feedback): Retain the generous gap for free wind but trim only the actual face area for a paw trail. 建议
            for (int i = 0; i < faces.Count; i++)
            {
                if (runner != null && i == runner.faceIndex) continue;
                var face = faces[i];
                Vector2 offset = face - a;
                float t = Mathf.Clamp01(Vector2.Dot(offset, segment) / length2);
                float radius = face.z * (runner == null ? 1 : .58f) + pad;
                if ((offset - segment * t).sqrMagnitude <= radius * radius) return true;
            }
            return false;
        }

        // 12-13 (QV, review round 11): Sample visible joints after separation, even in still air when only a runner's wake remains. 建议
        void Wind(List<Pet> pets, Camera cam)
        {
            // 12-13 (QW, owner feedback): Emphasize the same wind strokes as the fastest visible runner picks up speed. 建议
            float rush = 0;
            faces.Clear();
            float focal = .5f * cam.pixelHeight * cam.projectionMatrix.m11;
            // 12-13 (QV, review round 11): Allow for the greater projected width of a world-space strip near a viewport corner. 建议
            maxProjection = Mathf.Sqrt(focal * focal + .25f * (cam.pixelWidth * cam.pixelWidth + cam.pixelHeight * cam.pixelHeight));
            foreach (var p in pets)
            {
                if (!p.jelly || !p.holder.gameObject.activeInHierarchy) continue;
                var head = cam.WorldToScreenPoint(HeadPoint(p));
                // 12-13 (QW, owner feedback): Refresh the runner's exclusion even on a same-frame camera repaint. 建议
                p.tail.faceIndex = head.z > 0 ? faces.Count : -1;
                // 12-13 (QW, owner feedback): Leave faces clear and settle the wind during a held impact. 建议
                if (!reduced && p.tail.live && !p.locked) rush = Mathf.Max(rush, Mathf.Clamp01(p.gait / Gale.MaxLaunch));
                if (head.z <= 0) continue;
                head.z = .42f * p.DisplayHeight * focal / head.z;
                faces.Add(head);
            }
            // 12-13 (QV, review round 11): A few long, quiet strokes leave space for the hit. Only a recorded skill raises their ceiling. 建议
            // 12-13 (QW, owner feedback): No new quads, only the existing speed-line opacity changes. 建议
            float alpha = Mathf.Lerp(.10f, .16f, strength) + .12f * rush;
            // 12-13 (QW, owner feedback): Use the same fixed-step exposure clock for wind accents. 建议
            windAlpha = Mathf.Lerp(alpha, .35f, Mathf.SmoothStep(0, 1, (skillUntil - clock) / SweepTime));
            float speed = wind.magnitude;
            if (speed < .001f) return;
            var dir = wind / speed;
            var cross = Vector3.Cross(Up, dir);
            int count = DeviceTier.ReduceParticles ? 2 : strength > .5f ? 4 : 3;
            accents += count;
            for (int i = 0; i < count; i++)
            {
                float side = (Mathf.Repeat(.12f + i * .618f, 1) - .5f) * 8;
                float span = Mathf.Sqrt(Gale.Radius * Gale.Radius - side * side);
                float u = Mathf.Repeat(windTravel / (2 * span) + .18f + i * .38197f, 1);
                var at = centre + dir * ((2 * u - 1) * span) + cross * side + Up * (.26f + .08f * (i % 3));
                float fade = Mathf.SmoothStep(0, 1, Mathf.Min(u, 1 - u) * 6);
                float length = 5.15f + 1.15f * strength + .22f * (i % 3);
                float bow = (i % 2 == 0 ? 1 : -1) * (.32f + .09f * strength);
                WindStroke(cam, at, dir, cross, length, .067f + .024f * strength, bow, Alpha(Milk, windAlpha * fade));
            }
        }

        // 12-13 (QV, review round 11): Keep the existing aim gaps independent of the projected head masks.
        void WindStroke(Camera cam, Vector3 at, Vector3 along, Vector3 across, float length, float halfWidth, float bow, Color ink)
        {
            Vector3 low = default, high = default;
            Color previous = default;
            // 12-13 (QV, review round 11): Use short joins on the longer strokes, projecting each sample just once. 建议
            const int segments = 10;
            Vector3 last = default;
            for (int i = 0; i <= segments; i++)
            {
                float u = i / (float)segments, arc = 4 * u * (1 - u);
                var axis = at + along * ((u - .5f) * length);
                var mid = axis + across * (arc * bow);
                var edge = across * (halfWidth * (.22f + .78f * u));
                float visibility = Mathf.Clamp01((Gale.Radius * Gale.Radius - (mid - centre).sqrMagnitude) * .2f);
                for (int j = 0; j < windGaps.Count; j++)
                {
                    var d = windGaps[j] - mid;
                    float a = Vector3.Dot(d, along), b = Vector3.Dot(d, across);
                    float gap = a * a + b * b;
                    // 12-13 (QV, review round 11): The list now contains guide points only. 建议
                    visibility = Mathf.Min(visibility, (gap - .10f) / .25f);
                    if (visibility <= 0) break;
                }
                // 12-13 (QV, review round 11): Clip even when both ends land outside a face. Keep the original taper. 建议
                var tint = Alpha(ink, visibility);
                var screen = cam.WorldToScreenPoint(mid);
                if (i > 0 && (previous.a > 0 || tint.a > 0) && !CrossesFace(last, screen, halfWidth))
                    paint.Strip(Brush.Haze, low, high, mid + edge, mid - edge, previous, tint, u - 1f / segments, u);
                last = screen;
                low = mid - edge; high = mid + edge; previous = tint;
            }
        }

        // 12-13 (QX, battle 2.0): Cache the last 24 rendered positions for a continuous ribbon through ricochets. 建议
        internal sealed class Tail
        {
            internal readonly Vector3[] points = new Vector3[24];
            internal readonly float[] times = new float[24];
            internal int first, count, emitted;
            // 12-13 (QW, owner feedback): The face list contains only pets visible in this draw.
            internal int faceIndex;
            internal float next;
            // 12-13 (QW, owner feedback): Timestamp each pet independently of the shared launch pose. 建议
            internal float chargeAt = -1;
            internal int charge;                                       // 12-23 (Claude): the drawn light a pull gathers (ToonFlip)
            // 12-13 (QW, owner feedback): Per-pet exposure and affection deadlines survive a restarted trail.
            // 12-13 (QW, owner feedback): Expire on the replay beat, independent of rendering frequency.
            internal float flashUntil;
            internal float calmAt;
            // 12-13 (QW, owner feedback): Wild tackles carry a neutral stroke and still shed the charging animal's own element.
            internal string moveElement;
            internal bool live;
            // 12-13 (QX, battle 2.0): Per-owner state survives a trail restart and follows holder visibility. 建议
            internal MeshRenderer shell;
            // 12-13 (QX, battle 2.0): Remember the old count only for the crumbling plate, never for the rules.
            internal int left, total, banks, previousPlates;
            // 12-13 (QX, battle 2.0): Cache only the exposed rendering anchors of this tin, with one pending lid edge.
            internal Transform hinge, bowl;
            internal float rim;
            internal int lidCue;
            internal bool measured;
            internal float cracked = -1, nextWave;
            internal bool wasMoving, rail;

            internal void Start(Vector3 at, float t)
            {
                first = emitted = 0; count = 1; points[0] = at; times[0] = next = t; live = true;
            }
        }

        // 12-12 (QR, review round 9): Join tapered sections edge to edge. Discard short or stationary samples to avoid billboarding a knot at rest. 建议
        // 12-13 (QV, review round 11): Check the screen segment even during a fast relay.
        void Ribbon(Pet p, Camera cam)
        {
            var tail = p.tail;
            // 12-13 (QX, battle 2.0): Reserve a longer path for a deliberate wind ride. 建议
            float life = tail.rail ? .31f : .20f;
            int n = tail.points.Length;
            while (tail.count > 0 && clock - tail.times[tail.first] >= life)
            {
                tail.first = (tail.first + 1) % n;
                tail.count--;
            }
            // 12-12 (QR, review round 9): Include the contact point on the entering frame. Locked poses add no distance on subsequent repaints. 建议
            if (tail.live)
            {
                var head = p.jelly.position + Up * (p.height * .41f);
                int end = (tail.first + tail.count) % n;
                var delta = head - tail.points[(end + n - 1) % n];
                // 12-12 (QT, precision round): Skip short jitter at a settling paw. 建议
                if (tail.count == 0 || delta.sqrMagnitude > .15f * .15f)
                {
                    // 12-13 (QW, owner feedback): Use the replay speed, independent of rig stretch. Thin secondary marks on slower phones. 建议
                    if (tail.count != 0 && clock >= tail.next && p.gait > Gale.StopSpeed)
                    {
                        Element(p, head, delta.normalized, tail.emitted++);
                        // 12-13 (QW, owner feedback): Thin the flecks at low speed, retaining the existing maximum cadence. 建议
                        // 12-13 (QX, battle 2.0): Reserve a few extra glitter samples for wind travel. 建议
                        tail.next = clock + (Detail == 0 ? .14f : Detail == 1 ? .10f : .08f) *
                            (tail.rail ? .8f : Mathf.Lerp(1.85f, 1, Mathf.Clamp01(p.gait / Gale.MaxLaunch)));
                    }
                    tail.points[end] = head; tail.times[end] = clock;
                    if (tail.count < n) tail.count++;
                    else tail.first = (tail.first + 1) % n;
                }
            }
            if (tail.count < 2) return;
            // 12-13 (QW, owner feedback): Walk backwards over resolved positions. Cap projected length, including the last partial segment at double speed. 建议
            int newest = (tail.first + tail.count - 1) % n;
            // 12-13 (QW, owner feedback): Fast flight stretches a longer, brighter wake in the same mesh and budget. 建议
            float rush = Mathf.InverseLerp(Gale.StopSpeed, Gale.MaxLaunch, p.gait);
            // 12-13 (QX, battle 2.0): A speed-shaped mesh carries the elemental wake instead of a stretched atlas image. 建议
            float h = p.DisplayHeight, reach = (tail.rail ? 1.94f : .59f + 1.01f * rush) * h;
            float fade = 1 - Mathf.SmoothStep(0, 1, (clock - tail.times[newest] - life * .28f) / (.72f * life));
            var low = Up * (p.height * .13f);
            var last = tail.points[newest] - low;
            var lastScreen = cam.WorldToScreenPoint(last);
            var edge = Vector3.zero;
            // 12-13 (QX, battle 2.0): A fast mover leaves a wider, brighter stroke with a distinct rail colour. 建议
            var tint = tail.rail ? Zephyr : PigmentFor(School(p));
            float width = h * (.092f + .12f * rush + (tail.rail ? .09f : 0));
            fade *= .59f + .41f * rush;
            Color lastInk = Alpha(Color.Lerp(tint, Milk, .4f), fade);
            float u = 1;
            for (int i = 1; i < tail.count && u > 0; i++)
            {
                var point = tail.points[(newest - i + n) % n] - low;
                var delta = last - point;
                var normal = Vector3.Cross(front, delta);
                float step = normal.magnitude / reach;
                if (step < .001f) continue;
                if (step > u) point = last - delta * (u / step);
                float v = Mathf.Max(0, u - step);
                normal.Normalize();
                if (Vector3.Dot(normal, edge) < 0) normal = -normal;
                // 12-13 (QX, battle 2.0): Taper at either natural or length-clipped end and keep adjacent faces unobscured. 建议
                var screen = cam.WorldToScreenPoint(point);
                if (edge == Vector3.zero) edge = normal * width;
                var next = normal * (width * (.29f + .71f * v));
                bool tip = v <= 0 || i == tail.count - 1;
                var pigment = Alpha(tint, tip ? 0 : fade * (.36f + .64f * v));
                // 12-13 (QX, battle 2.0): Encode ribbon mode and erosion on the strip, preserving face clearance. 建议
                if (!CrossesFace(screen, lastScreen, Mathf.Max(edge.magnitude, next.magnitude), tail))
                    streams.Layer(point - next, point + next, last + edge, last - edge, pigment, lastInk,
                        v, u, new Color32(255, (byte)(86 * (1 - u)), 113, 0));
                lastInk = pigment;
                lastScreen = screen;
                last = point; edge = next; u = v;
            }
        }

        // 12-13 (QX, battle 2.0): Followers use their own palette. A wind ride sheds a second mint curl. 建议
        void Element(Pet p, Vector3 head, Vector3 forward, int i)
        {
            var side = Vector3.Cross(front, forward).normalized * (i % 2 == 0 ? 1 : -1);
            var at = head + side * (i % 3 == 0 ? .32f : .19f);
            var v = side * .58f - forward * .9f + Up * .64f;
            var chip = (Brush)((int)Brush.Tongue + School(p));
            float gravity = chip is Brush.Splash or Brush.Blade ? 4 : 0;
            Emit(chip, at, v, i % 3 == 0 ? .34f : .22f, .39f, Color.white, gravity, chip == Brush.Blade ? 6 : 1);
            if (p.tail.rail || Detail == 2 || (Detail == 1 && i % 2 == 0))
                Emit(p.tail.rail ? Brush.Swirl : Brush.Wish, at, v * 1.74f, p.tail.rail ? .42f : .15f, .42f, Milk);
        }
    }
}
