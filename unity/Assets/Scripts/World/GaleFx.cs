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
        int Limit => Time.unscaledTime < comboUntil ? ComboLimit : NormalLimit;
        const float Tau = 2 * Mathf.PI;
        static readonly Vector3 Up = Vector3.up;
        static readonly Color Milk = new Color(1, .975f, .88f);
        static readonly Color Honey = new Color(1, .82f, .53f);
        // 12-12 (QT, precision round): Keep both ends of the lighthouse wash in world space after rotating the island.
        Vector3 lamp, landing, lampSide;
        static readonly Color Mist = new Color(.69f, .61f, .85f);
        readonly GaleBrush paint;
        // 12-12 (QS, review round 10): Bind the prewarmed arena renderers once and release their materials with the existing mesh list.
        readonly Material ink;
        readonly List<Object> owned;
        // 12-12 (QT, precision round): The pulse and the sheet are shared by every contact in this arena.
        internal readonly Material strokeInk;
        readonly Material white;
        readonly GaleBrush impact;
        // 12-12 (QS, review round 10): Keep the visible band separate from its rule-space anchor during a frozen frame.
        Transform shooterRing, power;
        readonly Vector3 centre;
        readonly System.Random random;
        // 12-12 (QS, review round 10): Share the projected camera basis across all low cards in this draw.
        Vector3 right, up, front, alongTurf;
        float clock, thaw;
        internal bool Frozen => Time.unscaledTime < thaw;
        internal float Clock => clock;
        internal Vector3 wind;
        internal float strength;
        // 12-12 (QT, precision round): Keep a dense chronological prefix and share the cap with directly drawn accents.
        readonly Fleck[] pool = new Fleck[ComboLimit];
        int live, accents;
        float kick, kickStart;
        Vector3 kickDir, offset, lastEye, baseEye;
        bool reduced;

        // 12-12 (QR, review round 9): Ballistic sprites, expanding washes and flat circles all use the same bounded store. 建议
        struct Fleck
        {
            public Brush brush;
            public Vector3 start, velocity;
            public Color tint;
            public float born, life, size, end, angle, spin, gravity;
            public bool flat;
            // 12-12 (QT, precision round): The frame token survives a repeated Draw and the silk follows both moving pets.
            public int frame;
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
            white = new Material(ink) { name = "Gale pet flash" };
            white.EnableKeyword("GALE_FLASH");
            white.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            white.SetFloat("_DepthTest", (float)UnityEngine.Rendering.CompareFunction.Equal);
            owned.Add(white);
            ReadMotion();
        }

        // 12-12 (QS, review round 10): Retain the original contact, progress, pull and break animations. No hierarchy searches during replay. 建议
        internal void Bind(GaleArena arena, Camera cam, Pet leadFoe)
        {
            var root = arena.transform;
            shooterRing = root.Find("shooter ring");
            power = shooterRing.Find("power ring");
            PropFx.Tint(power.GetComponent<Renderer>(), new Color(.66f, .46f, .27f, .88f));
            PropFx.Tint(power.Find("warm band").GetComponent<Renderer>(), new Color(1, .87f, .58f));
            // 12-12 (QT, precision round): Contact light now draws in the pooled batch after silhouette separation.

            // 12-12 (QT, precision round): Project the exact lamp sector once for the wreaths, floating dust and oval on the turf.
            var dir = arena.Dir(Gale.BeamDir);
            if (leadFoe.boss)
            {
                lamp = arena.W(Gale.BeamApex, arena.LampHeight);
                landing = Ground(lamp + dir * Gale.BeamLength);
                lampSide = Vector3.Cross(Up, dir);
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
                // 12-12 (QS, review round 10): Tag the central quad for the spiral, leaving the four drift lobes as a lighter perimeter. 建议
                var mesh = child.GetComponent<MeshFilter>().sharedMesh;
                var core = new Color32[mesh.vertexCount];
                // 12-12 (QS, review round 10): Let the rear spiral peek past the guardian's wing, within its original collision disc. 建议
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
        static Color Tint(Pet p) => p.element switch
        {
            "火" => new Color(1, .68f, .43f), "水" => new Color(.59f, .86f, .97f),
            "森" => new Color(.73f, .88f, .52f), "光" => Honey, "暗" => Mist, _ => Milk
        };

        // 12-12 (QT, precision round): All contact layers expire in wall time, even if the visual pose is held.
        float Now(Brush brush) => (int)brush >= (int)Brush.Pearl ? Time.unscaledTime : clock;
        float Age(in Fleck f) => Now(f.brush) - f.born;

        // 12-12 (QT, precision round): Compact once per Update in paint order. A second Draw in the same frame cannot age the core. 建议
        void Expire()
        {
            int keep = 0;
            for (int i = 0; i < live; i++)
            {
                ref var f = ref pool[i];
                if (Age(f) >= f.life) continue;
                if ((f.brush is Brush.Pearl or Brush.Violet) && Time.frameCount - f.frame >= 2) continue;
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
            // 12-12 (QT, precision round): Append in visual order so violet ink always sits behind the white centre. 建议
            Trim(Limit - 1);
            pool[live++] = new Fleck { brush = brush, start = start, velocity = velocity, size = size,
                life = life, tint = tint, born = Now(brush) + delay, gravity = gravity, spin = spin, angle = angle, end = end,
                flat = flat, frame = Time.frameCount, from = from, to = to };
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

        // 12-12 (QT, precision round): Hold only the model and its local clock. Replay holds and timeScale stay untouched. 建议
        void Stop() => thaw = Time.unscaledTime + .04f;

        // 12-12 (QT, precision round): Read OS preferences at entry and on return from Settings, never in the draw loop. 建议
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
            if (reduced) kick = 0;
        }

        // 12-12 (QT, precision round): Defer a bounded directional impulse to Update, preserving the pose on the Fire call. 建议
        const float KickTime = .12f;
        internal void Shake(float amp, Vector3 direction)
        {
            if (reduced || amp < kick * (1 - (Time.unscaledTime - kickStart) / KickTime)) return;
            kick = Mathf.Min(.06f, amp); kickStart = Time.unscaledTime; kickDir = direction;
        }

        // 12-12 (QR, review round 9): Age once per frame even if a coroutine repaints the just-resolved pose later this frame. 建议
        internal void Advance(Camera cam)
        {
            clock += Mathf.Max(0, Time.deltaTime - Mathf.Max(0, thaw - (Time.unscaledTime - Time.unscaledDeltaTime)));
            // 12-12 (QT, precision round): Return expired slots even if there is no active camera.
            Expire();
            if (!cam) return;
            var eye = cam.transform;
            right = eye.right; up = eye.up; front = -eye.forward;
            // 12-12 (QT, precision round): Restore the exact eye between impulses and project the incoming direction into screen space. 建议
            if (offset != Vector3.zero && eye.position == lastEye) eye.position = baseEye;
            offset = Vector3.zero;
            float t = (Time.unscaledTime - kickStart) / KickTime;
            if (reduced || kick <= 0 || t >= 1) return;
            var axis = Vector3.ProjectOnPlane(kickDir, front).normalized;
            offset = axis * (kick * (1 - t) * (1 - t) * Mathf.Sin(t * Tau));
            baseEye = eye.position;
            eye.position = baseEye + offset;
            lastEye = eye.position;
        }

        // 12-12 (QS, review round 10): Tilt low cards toward the turf. Bound both rolled axes and ease out a returning fleck instead of pinning it. 建议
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

        // 12-12 (QT, precision round): Six slow dust motes sit inside the cone. A single soft footprint follows its centre ray. 建议
        void Lamplight()
        {
            var along = Vector3.Cross(lampSide, Up);
            paint.Stamp(Brush.SunPool, landing, lampSide * 3.52f, along * 2.38f, new Color(1, .96f, .82f, .28f));
            for (int i = 0; i < 6; i++)
            {
                float t = Mathf.Repeat(.105f * clock + i * .618f, 1);
                float u = .17f + .74f * t;
                float sway = Mathf.Sin(1.4f * clock + i * 2.4f);
                var at = Vector3.Lerp(lamp, landing, u) + lampSide * (u * sway * .84f);
                float fade = Mathf.Sin(t * Mathf.PI);
                Card(Brush.Dot, at, .064f + .042f * fade, Alpha(Milk, fade * .85f));
            }
        }

        // 12-12 (QT, precision round): Curve one watercolour bank around the lower coat. Use the replay count, never the precalculated outcome. 建议
        void Shield(Pet pet, int layers)
        {
            if (layers <= 0) return;
            float h = pet.DisplayHeight;
            float width = (GaleArena.GuardianSpan + .18f * layers) * .55f;
            var vertical = up * (h * (.062f + .089f * layers));
            var mid = pet.jelly.position + Up * (h * .205f) + right * (.07f * Mathf.Sin(clock * 1.3f));
            var tint = new Color(.91f, .86f, 1, .14f * layers);
            var prev = Vector3.zero;
            for (int i = 0; i <= 8; i++)
            {
                float u = i / 8f, x = 2 * u - 1;
                var point = mid + right * (x * width) + front * (1.48f - 2.26f * x * x)
                    + up * (.055f * Mathf.Sin(clock * 1.65f + 4 * x));
                if (i > 0) paint.Strip(Brush.FogBank, prev - vertical, prev + vertical, point + vertical, point - vertical,
                    tint, tint, u - .125f, u, true);
                prev = point;
            }
        }

        // 12-12 (QT, precision round): Read the shield state again on same-frame coroutine redraws.
        internal void Draw(List<Pet> pets, Camera cam, int fogCount)
        {
            right = cam.transform.right; up = cam.transform.up; front = -cam.transform.forward;
            // 12-12 (QS, review round 10): Resolve the camera and active ring once for this pose, including coroutine repaints.
            alongTurf = Vector3.ProjectOnPlane(-front, Up).normalized;
            var shooter = shooterRing && shooterRing.gameObject.activeSelf ? shooterRing.parent : null;
            // 12-12 (QT, precision round): Include the independent ambient marks in the budget on each redraw.
            accents = 0;
            // 12-12 (QT, precision round): Keep the light stationary when the wind turns after a break.
            if (lampSide != Vector3.zero) Lamplight();
            Wind(pets);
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
                // 12-12 (QS, review round 10): The arena skips its band placement on a locked pose while the replay holder can keep moving. 建议
                if (shooter == p.holder && Frozen)
                    power.position = new Vector3(feet.x, centre.y + .10f, feet.z);
                if (p.pull > 0) Gather(p);
                // 12-12 (QT, precision round): Follow the guardian through entry, recoil and the final clearing.
                if (p.boss) Shield(p, fogCount);
                if (p.foe) Affection(p);
                Ribbon(p);
                if (p.snackUntil > 0) SnackArc(p);
            }
            // 12-12 (QR, review round 9): A fast sample can carry more than one contact, but each burst is submitted only once. 建议
            for (int i = 0; i < pending; i++)
            {
                var b = bonks[i];
                // 12-12 (QT, precision round): The visible contact, including a relay, is resolved after both models move.
                Burst(cam, b);
            }
            pending = 0;
            if (vineEnd > clock) Vines();
            // 12-12 (QT, precision round): Budget reserved delays as live, leaving room for the accents already submitted.
            Trim(Mathf.Max(0, Limit - accents));
            for (int i = 0; i < live; i++)
            {
                ref var f = ref pool[i];
                float t = Age(f);
                if (t < 0) continue;
                float k = t / f.life;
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
            // 12-12 (QT, precision round): All new stamps use one upload and one shared material. 建议
            paint.Flush();
            impact.Flush();
        }

        // 12-12 (QR, review round 9): Reuse the visible guide samples plus the few live pet positions. Never sample the simulated end state. 建议
        internal readonly List<Vector3> windGaps = new List<Vector3>(64);

        // 12-12 (QR, review round 9): Four to eight long air strokes and four rolling light washes replace the bright pinpoints and comb-like sheen. 建议
        void Wind(List<Pet> pets)
        {
            float speed = wind.magnitude;
            if (speed < .001f) return;
            int guideCount = windGaps.Count;
            foreach (var p in pets)
                if (p.jelly && p.holder.gameObject.activeInHierarchy) windGaps.Add(p.jelly.position);

            var dir = wind / speed; var cross = Vector3.Cross(Up, dir);
            int count = 4 + Mathf.RoundToInt(4 * strength);
            // 12-12 (QT, precision round): Reserve each airborne mark and the four rolling washes even when the guide masks them. 建议
            accents += count + 4;
            for (int i = 0; i < count; i++)
            {
                float u = Mathf.Repeat(clock * speed * (.023f + .002f * (i % 3)) + .18f + i * .38197f, 1);
                float side = (Mathf.Repeat(.08f + i * .724f, 1) - .5f) * 10;
                var at = centre + dir * ((u - .5f) * 14) + cross * side + Up * .32f;
                float fade = Mathf.Clamp01(Mathf.Min(u, 1 - u) * 5);
                WindStroke(at, dir, cross, 2.65f + .28f * (i % 3), .19f, i % 2 == 0 ? .13f : -.13f, Alpha(Milk, .21f * fade));
            }

            // 12-12 (QR, review round 9): Stagger two warm washes per side so the open turf still catches light when the centre is masked. 建议
            for (int i = 0; i < 4; i++)
            {
                float y = (i < 2 ? -1 : 1) * (i % 2 == 0 ? 3.25f : 1.85f);
                float span = Mathf.Sqrt(Gale.Radius * Gale.Radius - y * y);
                float x = Mathf.Repeat(clock * speed * .39f + (1 + i * .60f) * span, 2 * span) - span;
                float fade = Mathf.Clamp01((span - Mathf.Abs(x)) / 1.35f);
                WindStroke(Ground(centre + dir * x + cross * y), cross, dir, 4.1f, .74f, .22f,
                    new Color(1, .96f, .72f, .14f * fade));
            }
            windGaps.RemoveRange(guideCount, windGaps.Count - guideCount);
        }

        // 12-12 (QR, review round 9): Curve the soft radial brush across four joined sections. Its alpha feathers both the sides and the tapered ends. 建议
        void WindStroke(Vector3 at, Vector3 along, Vector3 across, float length, float halfWidth, float bow, Color ink)
        {
            Vector3 low = default, high = default;
            Color previous = default;
            for (int i = 0; i <= 4; i++)
            {
                float u = i * .25f, arc = 4 * u * (1 - u);
                var axis = at + along * ((u - .5f) * length);
                var mid = axis + across * (arc * bow);
                var edge = across * (halfWidth * (.5f + .5f * arc));

                // 12-12 (QR, review round 9): Cover both adjacent sections at each seam. Leave a 1.25 m clear radius and feather back to full opacity by 1.75 m. 建议
                float nearest = float.MaxValue;
                foreach (var spot in windGaps)
                {
                    var d = spot - axis;
                    float a = Mathf.Max(0, Mathf.Abs(Vector3.Dot(d, along)) - length * .25f);
                    float b = Mathf.Max(0, Mathf.Abs(Vector3.Dot(d, across) - bow * .5f) - halfWidth - Mathf.Abs(bow) * .5f);
                    nearest = Mathf.Min(nearest, a * a + b * b);
                }
                var tint = Alpha(ink, (nearest - 1.25f * 1.25f) / 1.5f);
                if (i > 0 && (previous.a > 0 || tint.a > 0))
                    paint.Strip(Brush.Haze, low, high, mid + edge, mid - edge, previous, tint, u - .25f, u);
                low = mid - edge; high = mid + edge; previous = tint;
            }
        }

        // 12-12 (QR, review round 9): A 24-sample circular buffer per pet keeps both taper and stamped element wakes on the rendered bounce path. 建议
        internal sealed class Tail
        {
            internal readonly Vector3[] points = new Vector3[24];
            internal readonly float[] times = new float[24];
            internal int first, count, emitted;
            internal float next;
            internal bool live;

            internal void Start(Vector3 at, float t)
            {
                first = emitted = 0; count = 1; points[0] = at; times[0] = next = t; live = true;
            }
        }

        // 12-12 (QR, review round 9): Join tapered sections edge to edge. Discard short or stationary samples to avoid billboarding a knot at rest. 建议
        void Ribbon(Pet p)
        {
            var tail = p.tail;
            const float life = .37f;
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
                if (tail.count == 0 || delta.sqrMagnitude > .0064f)
                {
                    if (tail.count != 0 && clock >= tail.next && p.stretch > .016f)
                    {
                        Element(p, head, delta.normalized, tail.emitted++);
                        // 12-12 (QS, review round 10): Keep the continuous ribbon, reduce decorative emission rate by 35%. 建议
                        tail.next = clock + .08f;
                    }
                    tail.points[end] = head; tail.times[end] = clock;
                    if (tail.count < n) tail.count++;
                    else tail.first = (tail.first + 1) % n;
                }
            }
            if (tail.count < 2) return;
            var color = Color.Lerp(Tint(p), Milk, .22f);
            var last = tail.points[tail.first];
            var edge = Vector3.zero;
            Color prev = Alpha(color, 0);
            for (int i = 1; i < tail.count; i++)
            {
                int j = (tail.first + i) % n;
                var point = tail.points[j];
                float f = 1 - (clock - tail.times[j]) / life;
                var normal = Vector3.Cross(front, point - last).normalized;
                if (Vector3.Dot(normal, edge) < 0) normal = -normal;
                var next = normal * (p.height * .37f * Mathf.Sqrt(f));
                Color ink = Alpha(color, f * .94f);
                // 12-12 (QT, precision round): Carry one split brush tip through the recorded bends without repeating straight slashes. 建议
                float step = .78f / (tail.count - 1);
                impact.Strip(Brush.Gust, last - edge, last + edge, point + next, point - next, prev, ink,
                    .10f + (i - 1) * step, .10f + i * step, true);
                last = point; edge = next; prev = ink;
            }
        }

        // 12-12 (QR, review round 9): Alternate the large motif and fine accents. No per-element material or emitter. 建议
        void Element(Pet p, Vector3 head, Vector3 forward, int i)
        {
            var side = Vector3.Cross(front, forward).normalized * (i % 2 == 0 ? 1 : -1);
            var at = head + side * R(.13f, .4f);
            var v = side * .58f - forward * .9f + Up * .64f;
            var ink = Tint(p);
            switch (p.element)
            {
                case "火":
                    Emit(Brush.Flame, at, v, .39f, .46f, Color.white, angle: R(-.55f, .55f));
                    Emit(Brush.Dot, at, v * 1.9f, .13f, .58f, Honey);
                    break;
                case "水":
                    Emit(Brush.Drop, at, v * 1.5f, .31f, .52f, Color.white, 6);
                    if (i % 3 == 0) Ring(at, Alpha(ink, .86f), 1.25f, .45f);
                    break;
                case "森": Emit(Brush.Leaf, at, v, .43f, .62f, Color.white, 2, 8, i); break;
                case "光": Emit(Brush.Star, at, v, .41f, .53f, Milk, spin: 2); break;
                case "暗": Emit(Brush.Wisp, at, v, .51f, .54f, Color.white, spin: -2); break;
                default: Emit(Brush.Curl, at, v, .47f, .49f, Milk, spin: 3); break;
            }
        }
    }
}
