// 12-12 (QR, review round 9): A match owns the effects. Only the replay asks for beats, never the precomputed final state. 建议
using System.Collections.Generic;
using Lingmu.Rules;
using UnityEngine;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        // 12-12 (QT, precision round): Share a hard transient cap across launches, banks, hits and trailing accents. 建议
        const int NormalLimit = 64, ComboLimit = 120;
        float comboUntil;
        // 12-13 (QW, owner feedback): Screenshot encoding must not close a relay's particle reserve.
        int Limit => clock < comboUntil ? ComboLimit : NormalLimit;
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
        // 12-13 (QW, owner feedback): A single foreground sheet keeps the coloured hit above every pet's white dust.
        readonly GaleBrush bursts;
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
        // 12-12 (QT, precision round): Keep an absolute rest frame so small tracking offsets never accumulate. 建议
        Vector3 baseEye, lastEye, follow;
        // 12-13 (QV, review round 11): Use a stable base lens independent of the travelling body's speed. 建议
        float baseLens, trioBlend;
        Vector3 trioOffset;
        float trioZoom = 1;
        bool rowFramed;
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
            // 12-13 (QW, owner feedback): Use the ordinary unlit, depth-tested ink pass for all close-cropped contact frames. 建议
            var burstInk = new Material(ink) { name = "Gale bursts" };
            burstInk.SetTexture("_BaseMap", Resources.Load<Texture2D>("Gale/GaleBursts"));
            owned.Add(burstInk);
            bursts = new GaleBrush(root, "gale bursts", burstInk, owned, NormalLimit, 3);
            // 12-13 (QW, owner feedback): No extra overlay material or pass is needed.
            ReadMotion();
        }

        // 12-12 (QS, review round 10): Retain the original contact, progress, pull and break animations. No hierarchy searches during replay. 建议
        internal void Bind(GaleArena arena, Camera cam, Pet leadFoe)
        {
            var root = arena.transform;
            shooterRing = root.Find("shooter ring");
            // 12-12 (QT, precision round): The entire guide lies inside the already fitted rim. Also fit the farthest head plus its marker once, before input. 建议
            if (cam)
            {
                var eye = cam.transform;
                if (!leadFoe.boss)
                {
                    var far = Vector3.ProjectOnPlane(eye.forward, Up).normalized;
                    var head = centre + far * (Gale.Radius - Gale.PetR) + Up * (GaleArena.PetHeight * 1.21f + .55f);
                    var local = eye.InverseTransformPoint(head);
                    float back = local.y * cam.projectionMatrix.m11 / .80f - local.z;
                    if (back > 0) eye.position -= eye.forward * back;
                }
                // 12-13 (QV, review round 11): Measure from the original field camera on every shot, without cumulative zoom. 建议
                baseLens = Mathf.Tan(.5f * cam.fieldOfView * Mathf.Deg2Rad);
                baseEye = lastEye = eye.position;
            }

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
        float Age(in Fleck f) => clock - f.born;

        // 12-13 (QW, owner feedback): View and arena can Update in either order. Advance once, never on a same-frame redraw. 建议
        internal void Tick()
        {
            if (ticked == Time.frameCount) return;
            ticked = Time.frameCount;
            float speed = battle ? battle.Speed : 1;
            float step = Time.deltaTime * speed;
            float progress = (Beat - finishAt) / FinishTime;
            float motion = progress < 0 || progress >= 1 ? 1 : Mathf.SmoothStep(.42f, 1, (progress - .45f) / .55f);
            Rate = speed * motion;
            Delta = step * motion;
            Beat += step;
            clock += Delta;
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
                bool key = pool[i].brush is Brush.Pearl or Brush.Violet or Brush.DryRing or Brush.GoldSilk;
                // 12-13 (QW, owner feedback): Shed loose trail flecks before a burst or a real heal.
                // 12-13 (QW, owner feedback): Preserve the matching imprint along with the impact during a relay.
                key |= IsFilm(pool[i].brush) || IsSeal(pool[i].brush) || pool[i].brush == Brush.Sweep || pool[i].from != null;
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
                life = life, tint = tint, born = clock + delay, gravity = gravity, spin = spin, angle = angle, end = end,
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
        internal void ReadMotion()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var os = new AndroidJavaClass("android.os.Build$VERSION");
                if (os.GetStatic<int>("SDK_INT") >= 26)
                {
                    using var anim = new AndroidJavaClass("android.animation.ValueAnimator");
                    reduced = !anim.CallStatic<bool>("areAnimatorsEnabled");
                }
                else
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    using var resolver = activity.Call<AndroidJavaObject>("getContentResolver");
                    using var settings = new AndroidJavaClass("android.provider.Settings$Global");
                    reduced = settings.CallStatic<float>("getFloat", resolver, "animator_duration_scale", 1f) <= 0;
                }
            }
            catch (AndroidJavaException) { reduced = true; }
#elif UNITY_IOS && !UNITY_EDITOR
            reduced = UIAccessibilityIsReduceMotionEnabled();
#else
            reduced = false;
#endif
            // 12-13 (QW, owner feedback): Discard any pending kick when the OS switches to reduced motion. 建议
            if (reduced) { kickAt = -1; kickPending = false; }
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

        // 12-13 (QW, owner feedback): Add a single damped kick to the resolved solo, party or guardian framing. 建议
        void Punch(Camera cam, List<Pet> pets)
        {
            if (reduced) return;
            if (kickPending) { kickAt = Beat; kickPending = false; }
            float t = Beat - kickAt;
            float left = kickAt < 0 ? 0 : Mathf.Clamp01(1 - t / kickLife);
            float finish = Mathf.Clamp01((Beat - finishAt) / FinishTime);
            if (left <= 0 && (finish <= 0 || finish >= 1)) return;
            // 12-13 (QW, owner feedback): Measure at the current trio lens, so a pulled-back camera keeps a similar
            // pixel kick. Bias normal and stronger punches toward the seam before clamping the combined move. 建议
            float lens = Mathf.Tan(.5f * cam.fieldOfView * Mathf.Deg2Rad);
            frameSlope = .25f * lens;
            float wide = kickPoint.HasValue ? Framing(kickPoint.Value) : 1;
            float punch = kickZoom * left * left * wide;
            float zoom = Mathf.Max(punch, .048f * Mathf.Sin(Mathf.PI * finish));
            var step = impulse * (wide * left * left * Mathf.Cos(Tau * 6 * t));
            if (wide > 1 && kickZoom >= Feel[(int)Weight.Hit].zoom && kickPoint.HasValue)
                step += Vector3.ProjectOnPlane(kickPoint.Value - lastEye, front) *
                    (Mathf.InverseLerp(1, 1.35f, wide) * punch / (1 + zoom));
            float amount = 1;
            var safe = Screen.safeArea;
            var offset = new Vector2(Vector3.Dot(step, right) / cam.aspect, Vector3.Dot(step, up)) * (.5f * (1 + zoom) / lens);

            // 12-13 (QW, owner feedback): Bound the additional displacement of every head, paw and wing against the safe area and HUD. 建议
            foreach (var p in pets)
            {
                if (!p.jelly || !p.holder.gameObject.activeInHierarchy) continue;
                var feet = cam.WorldToViewportPoint(p.jelly.position);
                var head = cam.WorldToViewportPoint(p.Head);
                if (head.z <= 0 || feet.z <= 0) return;
                float half = (p.boss ? GaleArena.GuardianSpan * .5f : Mathf.Max(p.radius, p.Footprint)) /
                    (2 * lens * cam.aspect * Mathf.Min(feet.z, head.z));
                float lo = Mathf.Min(head.x, feet.x) - half, hi = Mathf.Max(head.x, feet.x) + half;
                float xMin = safe.xMin / Screen.width + .025f, xMax = safe.xMax / Screen.width - .025f;
                var move = (new Vector2(head.x, head.y) - Vector2.one * .5f) * zoom - offset / head.z;
                var footMove = (new Vector2(feet.x, feet.y) - Vector2.one * .5f) * zoom - offset / feet.z;
                // 12-13 (QW, owner feedback): A horizontal kick can cross into a corner card even with no vertical motion. Test the swept width. 建议
                float leftEdge = half * zoom - Mathf.Min(move.x, footMove.x);
                float rightEdge = half * zoom + Mathf.Max(move.x, footMove.x);
                LimitMove(lo - xMin, leftEdge, ref amount);
                LimitMove(xMax - hi, rightEdge, ref amount);
                lo -= Mathf.Max(0, leftEdge);
                hi += Mathf.Max(0, rightEdge);
                float yMin = safe.yMin / Screen.height + (lo < .35f || hi > .88f ? .18f : .05f);
                float yMax = safe.yMax / Screen.height - (hi > .8f ? .245f : lo < .34f ? .18f : .12f);
                if (feet.y < yMin || head.y > yMax) return;
                LimitMove(feet.y - yMin, -footMove.y, ref amount);
                LimitMove(yMax - head.y, move.y, ref amount);
                if (amount <= 0) return;
            }
            float gain = 1 + zoom * amount;
            cam.fieldOfView = 2 * Mathf.Atan(lens / gain) * Mathf.Rad2Deg;
            lastEye += step * (amount * (1 + zoom) / gain);
            cam.transform.position = lastEye;
        }

        // 12-13 (QW, owner feedback): Tight framing can only reduce a shake, never move the original camera away from the action. 建议
        static void LimitMove(float room, float travel, ref float amount)
        {
            if (travel > 0) amount = Mathf.Min(amount, room / travel);
        }

        // 12-13 (QV, review round 11): Bound the three projected bodies independently of tail animation. 建议
        bool FrameTrio(Camera cam, List<Pet> pets, bool moving)
        {
            int allies = 0, visible = 0;
            foreach (var p in pets)
            {
                if (!p.jelly || !p.holder.gameObject.activeInHierarchy) continue;
                visible++;
                if (!p.foe) allies++;
            }
            bool party = allies == 3;
            bool focus = !reduced && (party || (moving && visible == 3));
            if (!focus && trioBlend <= 0) return false;
            if (moving || !party || reduced) rowFramed = false;
            // 12-13 (QW, owner feedback): Even a cached row must restore its original lens before the next impulse.
            if (focus && !rowFramed && Beat >= ContactUntil)
            {
                // 12-13 (QV, review round 11): Measure each body at its own depth. Keep any extra opponents inside the vertical fit. 建议
                float left = float.MaxValue, rightEdge = float.MinValue, low = float.MaxValue, high = float.MinValue;
                float depth = 0, extraLeft = float.MaxValue, extraRight = float.MinValue;
                foreach (var p in pets)
                {
                    if (!p.jelly || !p.holder.gameObject.activeInHierarchy) continue;
                    float half = .5f * p.DisplayHeight;
                    // 12-13 (QW, owner feedback): A brief lunge must not cause another zoom when the trio starts tracking again. 建议
                    var feet = moving && p.holdUntil > 0 && Beat < p.holdUntil + GaleArena.ContactEase
                        ? p.planted + p.setback : p.jelly.position;
                    var delta = feet + Up * half - baseEye;
                    float z = Mathf.Max(.01f, Vector3.Dot(delta, -front));
                    float y = Vector3.Dot(delta, up);
                    low = Mathf.Min(low, (y - half) / z);
                    high = Mathf.Max(high, (y + half) / z);
                    float x = Vector3.Dot(delta, right);
                    if (party && p.foe)
                    {
                        extraLeft = Mathf.Min(extraLeft, (x - half) / z);
                        extraRight = Mathf.Max(extraRight, (x + half) / z);
                        continue;
                    }
                    float radius = p.Footprint;
                    if (p.skin)
                    {
                        var axis = p.skin.localToWorldMatrix.transpose.MultiplyVector(right);
                        radius = Mathf.Clamp(Vector3.Scale(axis, p.skin.localBounds.extents).magnitude, .7f * half, half);
                    }
                    left = Mathf.Min(left, (x - radius) / z);
                    rightEdge = Mathf.Max(rightEdge, (x + radius) / z);
                    depth += z;
                }
                // 12-13 (QV, review round 11): Target 48% across and a third of the viewport, preserving space above and below for the HUD. 建议
                const float centreX = .48f, span = .33f;
                float mid = .5f * (left + rightEdge);
                float lens = Mathf.Max((rightEdge - left) / (2 * span * cam.aspect), (high - low) / 1.36f);
                if (party)
                {
                    float room = Mathf.Max(mid - extraLeft, extraRight - mid);
                    lens = Mathf.Max(lens, room / (.78f * cam.aspect));
                    rowFramed = !moving;
                }
                lens = Mathf.Clamp(lens, baseLens / 1.65f, baseLens * 1.45f);
                trioZoom = baseLens / lens;
                float dx = mid + (1 - 2 * centreX) * lens * cam.aspect;
                float dy = .5f * (low + high) - .04f * lens;
                trioOffset = (right * dx + up * dy) * (depth / 3);
            }
            // 12-13 (QV, review round 11): Ease in after release, freeze through contact, then return to the full rim for aiming. 建议
            // 12-13 (QW, owner feedback): Freeze tracking for the contact, then resume in replay time.
            if (!focus || Beat >= ContactUntil)
                trioBlend = Mathf.MoveTowards(trioBlend, focus ? 1 : 0, Delta / .15f);
            float mix = Mathf.SmoothStep(0, 1, trioBlend);
            cam.fieldOfView = 2 * Mathf.Atan(baseLens / Mathf.Lerp(1, trioZoom, mix)) * Mathf.Rad2Deg;
            cam.transform.position = lastEye = baseEye + trioOffset * mix;
            return true;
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
            if (!cam) return;
            var eye = cam.transform;
            right = eye.right; up = eye.up; front = -eye.forward;
            // 12-12 (QT, precision round): Never own the entry close-up or a restored exploration camera. Return exactly to the fitted eye before input. 建议
            if (eye.position != lastEye) return;
            Pet runner = null;
            foreach (var p in pets)
                if (p.tail.live && p.jelly && p.holder.gameObject.activeInHierarchy && (runner == null || p.gait > runner.gait)) runner = p;
            // 12-13 (QV, review round 11): Keep the guardian and smaller encounters on their existing follow path.
            // 12-13 (QW, owner feedback): Respect the existing trio framing and never accumulate punch zoom across frames. 建议
            if (guardian != null || !FrameTrio(cam, pets, runner != null))
            {
                var goal = Vector3.zero;
                if (!reduced && runner != null)
                {
                    var track = Vector3.ProjectOnPlane(runner.jelly.position - centre, front);
                    goal = Vector3.ClampMagnitude(track * .055f, .18f) * Mathf.InverseLerp(.6f, 5f, runner.gait);
                }
                follow = Vector3.MoveTowards(Vector3.Lerp(follow, goal, 1 - Mathf.Exp(-10 * Delta)), goal, Delta * .45f);
                eye.position = lastEye = baseEye + follow;
                cam.fieldOfView = 2 * Mathf.Atan(baseLens) * Mathf.Rad2Deg;
            }
            Punch(cam, pets);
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
            // 12-13 (QW, owner feedback): Use the final lens for in-flight stamps, including same-frame coroutine redraws. 建议
            frameSlope = .25f / cam.projectionMatrix.m11;
            alongTurf = Vector3.ProjectOnPlane(-front, Up).normalized;
            var shooter = shooterRing && shooterRing.gameObject.activeSelf ? shooterRing.parent : null;
            // 12-12 (QT, precision round): Include the independent ambient marks in the budget on each redraw.
            accents = 0;
            // 12-13 (QW, owner feedback): Resolve each contact once and reserve the visible main shape before any trail, decal or loose chip.
            skills.BeginSkills(cam, impact, bursts);
            // 12-13 (QW, owner feedback): Bind after all pets have spawned, while the wild list is still in replay order.
            if (!movesBound) BindWildMoves(pets);
            for (int i = 0; i < pending; i++) Burst(cam, bonks[i]);
            pending = 0;
            for (int i = live - 1; i >= 0; i--)
            {
                ref var mark = ref pool[i];
                if (IsFilm(mark.brush)) DrawFilm(cam, mark, Age(mark));
            }
            Outro();
            // 12-13 (QV, review round 11): Keep the beam and its source together when the last guardian holder disappears.
            if (beam && (!guardian.holder || !guardian.holder.gameObject.activeInHierarchy)) beam.enabled = false;
            Wind(pets, cam);
            foreach (var p in pets)
            {
                if (!p.jelly || !p.holder.gameObject.activeInHierarchy) continue;
                // 12-12 (QR, review round 9): Ground the visible paws. The contact patch softens as the pet lifts or shrinks and never tilts with the rig. 建议
                var feet = p.jelly.position;
                float lift = Mathf.Clamp01((feet.y - centre.y) / p.height);
                float span = p.height * p.holder.localScale.x * (1.04f + .35f * lift);
                paint.Stamp(Brush.Haze, Ground(feet), Vector3.right * span, Vector3.forward * span,
                    new Color(.16f, .14f, .18f, .64f * (1 - lift)));
                // 12-12 (QS, review round 10): Non-shooters had no team marker. Centre gold on the same visible feet as the shadow. 建议
                if (!p.foe && shooter && shooter != p.holder)
                    paint.Stamp(Brush.Ring, Ground(feet), Vector3.right * 1.91f, Vector3.forward * 1.91f, new Color(1, .87f, .58f, .88f));
                // 12-12 (QT, precision round): Draw from the resolved pose even while the holder advances through a pass. 建议
                // 12-13 (QW, owner feedback): Rail drawing and wild wind-up have no pull value. Clear the stamp immediately on cancel. 建议
                if (p.charging || p.pull > 0) Gather(p);
                else p.tail.chargeAt = -1;
                // 12-13 (QU, review round 10): Place both effects after pose resolution, including a coroutine repaint before LateUpdate.
                if (p.boss)
                {
                    Shield(p, fogCount);
                    Lamplight(p, cam);
                }
                // 12-13 (QW, owner feedback): Give the runner priority over the idle affection wash.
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
                // 12-13 (QW, owner feedback): The two priority passes already submitted these.
                if (IsFilm(f.brush) || IsSeal(f.brush)) continue;
                float t = Age(f);
                if (t < 0) continue;
                float k = t / f.life;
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
            // 12-13 (QW, owner feedback): Retire the foreground renderer on the first empty frame.
            bursts.Flush();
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

        // 12-12 (QR, review round 9): A 24-sample circular buffer per pet keeps both taper and stamped element wakes on the rendered bounce path. 建议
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
            // 12-13 (QW, owner feedback): Per-pet exposure and affection deadlines survive a restarted trail.
            // 12-13 (QW, owner feedback): Expire on the replay beat, independent of rendering frequency.
            internal float flashUntil;
            internal float calmAt;
            // 12-13 (QW, owner feedback): Wild tackles carry a neutral stroke and still shed the charging animal's own element.
            internal string moveElement;
            internal bool live;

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
            // 12-13 (QW, owner feedback): Retain the previous four displayed positions at 30 fps, regardless of replay speed. 建议
            const float life = .14f;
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
                    tail.next = clock + (Detail == 0 ? .14f : Detail == 1 ? .10f : .08f) *
                        Mathf.Lerp(1.85f, 1, Mathf.Clamp01(p.gait / Gale.MaxLaunch));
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
            float h = p.DisplayHeight, reach = (.58f + .59f * rush) * h;
            float focal = cam.pixelHeight * .5f * cam.projectionMatrix.m11;
            float fade = 1 - Mathf.SmoothStep(0, 1, (clock - tail.times[newest] - .05f) / .09f);
            var low = Up * (p.height * .21f);
            var last = tail.points[newest] - low;
            var lastScreen = cam.WorldToScreenPoint(last);
            var edge = Vector3.zero;
            var wake = (Brush)((int)Brush.Wake + ElementIndex(p));
            // 12-13 (QW, owner feedback): Let the ribbon settle with the feet instead of a full-strength streak at rest. 建议
            fade *= .55f + .45f * rush;
            Color lastInk = Alpha(Color.white, fade);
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
                // 12-13 (QW, owner feedback): The painted tail covers at least nine of 32 texels. Keep its quad at least 30 px high at 900p. 建议
                var screen = cam.WorldToScreenPoint(point);
                float floor = cam.pixelHeight * (15f / 900) / focal;
                if (edge == Vector3.zero) edge = normal * Mathf.Max(.18f * h, floor * lastScreen.z);
                var next = normal * Mathf.Max(h * (.095f + .085f * v), floor * screen.z);
                var pigment = Alpha(Color.white, fade * (.88f + .12f * v));
                // 12-13 (QW, owner feedback): Close the cropped stroke with its own soft brush tips over the last few pixels. 建议
                if (!CrossesFace(screen, lastScreen, Mathf.Max(edge.magnitude, next.magnitude), tail))
                {
                    if (v <= 0 || i == tail.count - 1)
                    {
                        float trim = Mathf.Min(.35f, .04f / (u - v));
                        var join = Vector3.Lerp(point, last, trim);
                        var across = Vector3.Lerp(next, edge, trim);
                        skills.Strip(wake, point - next, point + next, join + across, join - across,
                            Alpha(pigment, 0), pigment, .07f, .24f + .71f * v);
                        point = join;
                        next = across;
                    }
                    skills.Strip(wake, point - next, point + next, last + edge, last - edge,
                        pigment, lastInk, .24f + .71f * v, .24f + .71f * u);
                }
                lastInk = pigment;
                lastScreen = screen;
                last = point; edge = next; u = v;
            }
        }

        // 12-13 (QW, owner feedback): Vary the silhouette and motion as well as colour, keeping each emission rooted in a real path sample. 建议
        void Element(Pet p, Vector3 head, Vector3 forward, int i)
        {
            var side = Vector3.Cross(front, forward).normalized * (i % 2 == 0 ? 1 : -1);
            var at = head + side * (i % 3 == 0 ? .32f : .19f);
            var v = side * .58f - forward * .9f + Up * .64f;
            bool extra = Detail == 2 || (Detail == 1 && i % 2 == 0);
            float size = i % 3 == 0 ? .39f : .25f;
            switch (p.element)
            {
                case "火":
                    Emit(Brush.Ember, at, v + Up * .42f, size, .39f, Color.white, angle: .32f * Mathf.Sin(i));
                    if (extra) Emit(Brush.Glint, at, v * 1.9f, .14f, .46f, Color.white);
                    break;
                case "水":
                    Emit(Brush.Dew, at, v * 1.5f, size, .42f, Color.white, 6);
                    if (extra) Emit(Brush.Dew, at, v * 2 + Up * .52f, .17f, .43f, Color.white, 10);
                    break;
                case "森": Emit(Brush.LeafTip, at, v, size, .46f, Color.white, 2, 7, i); break;
                case "光": Emit(Brush.Glint, at, v, size, .40f, Color.white, spin: 2); break;
                case "暗": Emit(Brush.WispTip, at, v, size * 1.22f, .48f, Color.white, spin: -2); break;
                default: Emit(Brush.Breeze, at, v, size, .39f, Color.white, spin: 3); break;
            }
        }
    }
}
