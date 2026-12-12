// 12-12 (QR, review round 9): A match owns the effects. Only the replay asks for beats, never the precomputed final state. 建议
using System.Collections.Generic;
using Lingmu.Rules;
using UnityEngine;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        // 12-12 (QR, review round 9): Leave room under 300 for wind, affection and guardian motes. Recycle the oldest transient under load. 建议
        const int Limit = 208;
        const float Tau = 2 * Mathf.PI;
        static readonly Vector3 Up = Vector3.up;
        static readonly Color Milk = new Color(1, .975f, .88f);
        static readonly Color Honey = new Color(1, .82f, .53f);
        static readonly Color Peach = new Color(1, .72f, .72f);
        static readonly Color Mist = new Color(.69f, .61f, .85f);
        readonly GaleBrush paint;
        // 12-12 (QS, review round 10): Bind the prewarmed arena renderers once and release their materials with the existing mesh list.
        readonly Material ink;
        readonly List<Object> owned;
        Material contact;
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
        readonly Fleck[] pool = new Fleck[Limit];
        int cursor;
        float kick, kickTime, kickStart;
        Vector3 offset, lastEye;

        // 12-12 (QR, review round 9): Ballistic sprites, expanding washes and flat circles all use the same bounded store. 建议
        struct Fleck
        {
            public Brush brush;
            public Vector3 start, velocity;
            public Color tint;
            public float born, life, size, end, angle, spin, gravity;
            public bool flat;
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
        }

        // 12-12 (QS, review round 10): Retain the original contact, progress, pull and break animations. No hierarchy searches during replay. 建议
        internal void Bind(GaleArena arena, Camera cam, Pet leadFoe)
        {
            var root = arena.transform;
            shooterRing = root.Find("shooter ring");
            power = shooterRing.Find("power ring");
            PropFx.Tint(power.GetComponent<Renderer>(), new Color(.66f, .46f, .27f, .88f));
            PropFx.Tint(power.Find("warm band").GetComponent<Renderer>(), new Color(1, .87f, .58f));
            contact = new Material(ink) { name = "Gale contact" };
            contact.EnableKeyword("GALE_GLOW");
            owned.Add(contact);
            var glow = root.Find("wind hit glow");
            glow.GetComponent<Renderer>().sharedMaterial = contact;
            glow.Find("wind hit core").GetComponent<Renderer>().sharedMaterial = contact;

            // 12-12 (QS, review round 10): All three wreaths share the real beam sector in world space even during their entrance. 建议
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
                    var dir = arena.Dir(Gale.BeamDir);
                    veil.SetVector("_Lamp", arena.W(Gale.BeamApex, arena.LampHeight));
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

        // 12-12 (QS, review round 10): Start both contact layers together. A hit stop cannot stretch the visible core past 150 ms. 建议
        const float FlashTime = .15f;
        internal void WindHit(GaleArena arena, Pet hitter, Pet target)
        {
            arena.WindHit(hitter, target);
            contact.SetFloat("_FlashEnd", Time.time + FlashTime);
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

        // 12-12 (QS, review round 10): Compare ages on the correct clock even when a bank and a contact share a sample.
        float Now(Brush brush) => brush is Brush.Flash or Brush.Burst ? Time.time : clock;
        float Age(in Fleck f) => Now(f.brush) - f.born;

        // 12-12 (QS, review round 10): Delayed flecks reserve their normal slot. Only the flash ages through hit-stop. 建议
        void Emit(Brush brush, Vector3 start, Vector3 velocity, float size, float life, Color tint,
            float gravity = 0, float spin = 0, float angle = 0, float end = 0, bool flat = false, float delay = 0)
        {
            int slot = cursor;
            for (int i = 0; i < Limit; i++)
            {
                int j = (cursor + i) % Limit;
                if (pool[j].life <= 0) { slot = j; break; }
                // 12-12 (QS, review round 10): Recycle the oldest live effect, including through hit-stop.
                if (Age(pool[j]) > Age(pool[slot])) slot = j;
            }
            cursor = (slot + 1) % Limit;
            // 12-12 (QS, review round 10): Keep the short flash on the same time base as the existing contact quads.
            float now = Now(brush);
            pool[slot] = new Fleck { brush = brush, start = start, velocity = velocity, size = size,
                life = life, tint = tint, born = now + delay, gravity = gravity, spin = spin, angle = angle, end = end, flat = flat };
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

        // 12-12 (QR, review round 9): Freeze the local motion clock for 75 ms even at double speed. The replay keeps its original holds. 建议
        internal void Stop() => thaw = Time.unscaledTime + .075f;

        // 12-12 (QR, review round 9): Kicks only start on the next Update, after Fire's camera invariant. No camera component survives teardown. 建议
        internal void Shake(float amp, float duration)
        {
            if (kickTime > 0 && amp < kick * (1 - (Time.unscaledTime - kickStart) / kickTime)) return;
            kick = amp; kickTime = duration; kickStart = Time.unscaledTime;
        }

        // 12-12 (QR, review round 9): Age once per frame even if a coroutine repaints the just-resolved pose later this frame. 建议
        internal void Advance(Camera cam)
        {
            clock += Mathf.Max(0, Time.deltaTime - Mathf.Max(0, thaw - (Time.unscaledTime - Time.unscaledDeltaTime)));
            if (!cam) return;
            var eye = cam.transform;
            right = eye.right; up = eye.up; front = -eye.forward;
            if (offset != Vector3.zero && eye.position == lastEye) eye.position -= offset;
            offset = Vector3.zero;
            float age = Time.unscaledTime - kickStart;
            if (age >= kickTime) return;
            float k = 1 - age / kickTime;
            offset = (right * Mathf.Cos(age * 81) + up * (.58f * Mathf.Sin(age * 65))) * (kick * k * k);
            eye.position += offset;
            lastEye = eye.position;
        }

        // 12-12 (QS, review round 10): Tilt low cards toward the turf. Bound both rolled axes and ease out a returning fleck instead of pinning it. 建议
        void Card(Brush b, Vector3 at, float size, Color tint, float roll = 0)
        {
            float height = at.y - centre.y;
            if (height <= 0) return;
            float x = Mathf.Cos(roll) * size, y = Mathf.Sin(roll) * size;
            float reach = GaleBrush.HalfSpan(b) * (Mathf.Abs(x) + Mathf.Abs(y));
            var vertical = Vector3.Lerp(alongTurf, up, height / Mathf.Max(.01f, reach));
            at.y = Mathf.Max(at.y, centre.y + .11f + reach * vertical.y);
            paint.Stamp(b, at, right * x + vertical * y, vertical * x - right * y, Alpha(tint, height / .09f), air: true);
        }

        // 12-12 (QR, review round 9): Transparent brush order is fixed within one draw. Ground first, then ribbons, then the foreground eruption. 建议
        internal void Draw(List<Pet> pets, Camera cam)
        {
            right = cam.transform.right; up = cam.transform.up; front = -cam.transform.forward;
            // 12-12 (QS, review round 10): Resolve the camera and active ring once for this pose, including coroutine repaints.
            alongTurf = Vector3.ProjectOnPlane(-front, Up).normalized;
            var shooter = shooterRing && shooterRing.gameObject.activeSelf ? shooterRing.parent : null;
            // 12-12 (QR, review round 9): Mask the wind at the current visible paws, including the post-Update replay pose. 建议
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
                if (p.foe) Affection(p);
                Ribbon(p);
                if (p.snackUntil > 0) SnackArc(p);
            }
            // 12-12 (QR, review round 9): A fast sample can carry more than one contact, but each burst is submitted only once. 建议
            for (int i = 0; i < pending; i++)
            {
                var b = bonks[i];
                Burst(cam, b.hitter, b.target, b.mine, b.hard);
            }
            pending = 0;
            if (vineEnd > clock) Vines();
            for (int i = 0; i < Limit; i++)
            {
                ref var f = ref pool[i];
                if (f.life <= 0) continue;
                // 12-12 (QS, review round 10): Wait in place until the outer beat, then hold a solid heart until its release. 建议
                float t = Age(f);
                if (t < 0) continue;
                float k = t / f.life;
                if (k >= 1) { f.life = 0; continue; }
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
            paint.Flush();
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
                // 12-12 (QS, review round 10): Feather bent trail edges that sweep the turf.
                paint.Strip(Brush.Ribbon, last - edge, last + edge, point + next, point - next, prev, ink, air: true);
                // 12-12 (QR, review round 9): Two short tapered slashes persist between individual element emissions and during hit-stop. 建议
                if (i == tail.count - 1 && f > .69f && p.stretch > .07f)
                {
                    var d = (point - last).normalized;
                    // 12-12 (QS, review round 10): A bank can point either tapered end down into the grass. 建议
                    paint.Stamp(Brush.Streak, point - d * .95f + normal * .52f, d * 1.74f, normal * .087f, Alpha(Milk, f), air: true);
                    paint.Stamp(Brush.Streak, point - d * .69f - normal * .46f, d * 1.17f, normal * .066f, Alpha(Milk, f), air: true);
                }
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
