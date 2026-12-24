// 2026-12-24 (Claude, owner: "动画剧情人物手臂僵硬怪异，并且带着弯曲，动作僵硬，主要体现在所有人物……得精修了"): what people do with their arms.
//
// The clips know one way to stand and one way to wave, drawn for a mitten without fingers: a hooked elbow, a wrist bent by seventy degrees, ten straight
// fingers. Here everybody has a stand of their own and some twenty gestures, worked out on their own body (ActingHolds.cs): a place for the wrist, a way for
// the fingers, a side for the palm. Two bones reach for it. The hand sets off after the arm and the fingers after the hand, each joint hangs on a spring of
// its own, so a movement has a beginning, an arc and an end. While somebody speaks the hand marks the words that count.
//
//   HandAct   the gestures                       Perform   whoever directs asks for one every frame; without a word the arms go back to rest
//   Hold      one arm of a gesture               Apply     after the clip, the head and the IK; before the joint helpers (205) and the cloth (210)
//   Footing   boots that step when the body turns, instead of sliding round with it
//
// All directions are (outwards, up, ahead) for either side. "The body" means the axes x = their right, y = up, z = ahead, measured on the skin's rest pose.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public enum HandAct
    {
        Rest, Offer, Give, Show, Welcome, Heart, Clasp, Cheek, Think, Scratch, Hush, Finger, Point, Wave, Fist, Big, Shrug, Giggle, Hips, Peace, Cheer, Behind, Startle, Straps
    }

    internal struct Hold
    {
        public Vector3 wrist, fingers, palm, pole;                 // the wrist from the shoulder joint in arm lengths; pole = where the elbow points
        public float thumb, index, middle, ring, little;           // 0 straight, 1 closed
        public float shrug, ahead, spread;                         // degrees: collar bone up and ahead, fan of the fingers
        public float face;                                         // 1 = the place is on the head and moves with it

        public static Hold Mix(in Hold a, in Hold b, float arm, float hand, float finger) => new Hold
        {
            wrist = Vector3.LerpUnclamped(a.wrist, b.wrist, arm), pole = Vector3.Lerp(a.pole, b.pole, arm), face = Mathf.Lerp(a.face, b.face, arm),
            shrug = Mathf.LerpUnclamped(a.shrug, b.shrug, arm), ahead = Mathf.LerpUnclamped(a.ahead, b.ahead, arm),
            fingers = Vector3.Slerp(a.fingers.normalized, b.fingers.normalized, hand), palm = Vector3.Slerp(a.palm.normalized, b.palm.normalized, hand),
            thumb = Mathf.Lerp(a.thumb, b.thumb, finger), index = Mathf.Lerp(a.index, b.index, finger), middle = Mathf.Lerp(a.middle, b.middle, finger),
            ring = Mathf.Lerp(a.ring, b.ring, finger), little = Mathf.Lerp(a.little, b.little, finger), spread = Mathf.Lerp(a.spread, b.spread, finger)
        };
    }

    // A gesture: either arm may stay at rest. The trunk and the head go along: (nod ahead, turn to their right, tip to their right) in degrees.
    internal struct Gesture
    {
        public Hold? left, right; public Vector3 body, head;
        public Gesture(Hold? l, Hold? r, Vector3 b, Vector3 h) { left = l; right = r; body = b; head = h; }
    }

    internal sealed class Acting
    {
        // ---------------------------------------------------------------- the skeleton
        // local rotation = pre * turn * post. A turn is the way from the rest pose, in the axes of the body and against the bone's parent.
        sealed class Joint
        {
            public Transform bone; public Quaternion pre, post;
            Quaternion sample, result; bool written;
            public Quaternion Turn => Quaternion.Inverse(pre) * bone.localRotation * Quaternion.Inverse(post);
            public void Put(in Quaternion turn, float weight)
            {
                sample = bone.localRotation; var want = pre * turn * post;
                bone.localRotation = weight >= 1 ? want : Quaternion.Slerp(sample, want, weight);
                result = bone.localRotation; written = true;
            }
            // The Animator writes a new pose each frame, but not while it is culled or the clock stands.
            public void Restore() { if (written && bone && bone.localRotation.Equals(result)) bone.localRotation = sample; written = false; }
        }

        struct Spring
        {
            public Quaternion turn; Vector3 rate;
            public void Rest(in Quaternion at) { turn = at; rate = default; }
            public void Carry(in Quaternion by) => turn = by * turn;
            public void Follow(in Quaternion goal, float beats, float damping, float dt)
            {
                var d = goal * Quaternion.Inverse(turn); if (d.w < 0) d = new Quaternion(-d.x, -d.y, -d.z, -d.w);
                var way = new Vector3(d.x, d.y, d.z); float s = way.magnitude; way *= s < 1e-5f ? 2 : 2 * Mathf.Atan2(s, d.w) / s;
                float w = 2 * Mathf.PI * beats; rate += (way * (w * w) - rate * (2 * damping * w)) * dt; s = rate.magnitude * dt;
                if (s > 1e-6f) turn = (Quaternion.AngleAxis(s * Mathf.Rad2Deg, rate) * turn).normalized;
            }
        }

        sealed class Arm
        {
            public float sign;                                      // -1 left, 1 right
            public Joint collar, upper, fore, hand; public readonly Joint[] digits = new Joint[15];
            public Vector3 pCollar, pUpper, pFore, pHand; public float a, b;
            public Spring sCollar, sUpper, sFore, sHand; public readonly float[] fold = new float[6], rate = new float[6];
            public Hold from, now; public bool busy;                // busy: this arm does something
            public Quaternion oCollar, oUpper, oFore, oHand;        // where it was when the gesture changed
            public void Keep() { oCollar = sCollar.turn; oUpper = sUpper.turn; oFore = sFore.turn; oHand = sHand.turn; }
            public Vector3 size;
        }

        static readonly string[] Digits = { "Thumb", "Index", "Middle", "Ring", "Pinky" }, Phalanges = { "Proximal", "Intermediate", "Distal" };
        static readonly float[] ThumbFold = { 16, 34, 38 }, FingerFold = { 62, 82, 52 };

        readonly Arm[] arms = { new Arm { sign = -1 }, new Arm { sign = 1 } };
        Transform chest, head; Quaternion chestRest, headRest; Vector3 headAt, chestAt;
        Dictionary<HandAct, Gesture> table; float seed, palm = 1;

        public static Acting Bind(SkinnedMeshRenderer skin, string who)
        {
            var table = ActingHolds.For(who); if (table == null || !skin || !skin.sharedMesh) return null;
            var bones = skin.bones; var bind = skin.sharedMesh.bindposes; if (bones.Length != bind.Length) return null;
            var at = new Dictionary<string, int>(bones.Length); for (int i = 0; i < bones.Length; i++) if (bones[i]) at[bones[i].name] = i;
            foreach (var n in new[] { "Hips", "Head", "Left_UpperArm", "Right_UpperArm" }) if (!at.ContainsKey(n)) return null;
            Vector3 Raw(string n) => bind[at[n]].inverse.GetColumn(3);
            var left = (Raw("Left_UpperArm") - Raw("Right_UpperArm")).normalized; var up = Raw("Head") - Raw("Hips"); up = (up - left * Vector3.Dot(up, left)).normalized;
            var body = Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(up, left), up));
            Quaternion Rest(int i) => body * bind[i].inverse.rotation;
            Vector3 Place(string n) => body * Raw(n);
            var a = new Acting { table = table, seed = who.Length * 1.7f, palm = ActingHolds.HandSize(who) };
            Joint Bone(string n)
            {
                if (!at.TryGetValue(n, out int i) || !bones[i].parent || !at.TryGetValue(bones[i].parent.name, out int p)) return null;
                return new Joint { bone = bones[i], pre = Quaternion.Inverse(Rest(p)), post = Rest(i) };
            }
            foreach (var arm in a.arms)
            {
                string side = arm.sign < 0 ? "Left_" : "Right_";
                arm.collar = Bone(side + "Shoulder"); arm.upper = Bone(side + "UpperArm"); arm.fore = Bone(side + "LowerArm"); arm.hand = Bone(side + "Hand");
                if (arm.collar == null || arm.upper == null || arm.fore == null || arm.hand == null) return null;
                for (int d = 0; d < 5; d++) for (int j = 0; j < 3; j++) if ((arm.digits[d * 3 + j] = Bone(side + Digits[d] + Phalanges[j])) == null) return null;
                arm.pCollar = Place(side + "Shoulder"); arm.pUpper = Place(side + "UpperArm"); arm.pFore = Place(side + "LowerArm"); arm.pHand = Place(side + "Hand");
                arm.a = Vector3.Distance(arm.pUpper, arm.pFore); arm.b = Vector3.Distance(arm.pFore, arm.pHand); arm.size = arm.hand.bone.localScale;
            }
            a.chest = a.arms[0].collar.bone.parent; int c = at[a.chest.name]; a.chestRest = Rest(c); a.chestAt = Place(a.chest.name);
            a.head = bones[at["Head"]]; a.headRest = Rest(at["Head"]); a.headAt = Place("Head");
            return a;
        }

        // ---------------------------------------------------------------- what is asked for
        HandAct act; Vector3? aim; bool mirrored; float since = 9, weight; int last = -9; Quaternion facing = Quaternion.identity; Vector3 trunk, trunkRate, nod, nodRate;
        public HandAct Now => act;
        public float Since => since;
        public bool Playing => weight > 0;
        public bool Lefty => mirrored;
        public Vector3 Body => trunk;                               // for whoever moves the chest and the head
        public Vector3 Head => nod;

        // First thing of the frame: the clock of the gesture, and how far the trunk and the head go along with it.
        public void Lean(bool on, float dt, bool snap = false)
        {
            dt = Mathf.Min(dt, .1f); since += dt; float k = snap ? 1 : Smooth(since / .34f); var g = table[act];
            Vector3 Side(Vector3 v) => mirrored ? new Vector3(v.x, -v.y, -v.z) : v;
            // 12-24 (Claude): twice as far as the table was first drawn: from the game's distance a gesture has to come out of the back, not the elbow
            Vector3 b = on ? Side(g.body) * (2 * k) : Vector3.zero, h = on ? Side(g.head) * (1.3f * k) : Vector3.zero;
            if (snap) { trunk = b; nod = h; trunkRate = nodRate = default; return; }
            if (dt <= 0) return;
            trunk = Vector3.SmoothDamp(trunk, b, ref trunkRate, .13f, 400, dt); nod = Vector3.SmoothDamp(nod, h, ref nodRate, .10f, 400, dt);
        }

        public void Perform(HandAct next, Vector3? at, bool leftHand)
        {
            aim = at; if (!table.ContainsKey(next)) next = HandAct.Rest;
            if ((next is HandAct.Point or HandAct.Show) && at.HasValue)
            {
                // the near hand points; the other one takes over only when the thing is clearly on its side
                var d = Quaternion.Inverse(Frame) * (at.Value - chest.position); float side = d.x / Mathf.Max(.01f, new Vector2(d.x, d.z).magnitude);
                leftHand = next == act ? (mirrored ? side < .30f : side < -.30f) : side < 0;
            }
            if (next == act && leftHand == mirrored) return;
            foreach (var arm in arms) { arm.from = arm.now; arm.Keep(); }
            act = next; mirrored = leftHand; since = 0;
        }

        // The words that count: the first one of every phrase.
        readonly float[] beats = new float[8]; int count;
        public void Listen(string line, float start, float duration)
        {
            count = 0; if (string.IsNullOrEmpty(line)) return;
            float step = duration / line.Length, before = -1;
            for (int i = 0; i < line.Length && count < beats.Length; i++)
            {
                bool first = i == 0 || char.IsPunctuation(line[i - 1]) || char.IsWhiteSpace(line[i - 1]);
                if (!first || char.IsPunctuation(line[i]) || i * step - before < .42f && i > 0) continue;
                before = i * step; beats[count++] = start + .16f + before;
            }
        }
        float Beat(float late)
        {
            float best = 0; for (int i = 0; i < count; i++) best = Mathf.Max(best, Pulse(Time.time - late - beats[i], .11f, .15f, .46f));
            return best;
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }
        static float Pulse(float t, float peak, float hold, float end) => Smooth(t / peak) * Smooth((end - t) / (end - hold));
        // A hand draws back a little before it goes.
        static float Set(float x) => Smooth(x) - .075f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(x / .30f)) * (1 - Mathf.Clamp01(x));

        Quaternion Frame => chest.rotation * Quaternion.Inverse(chestRest);     // the body's axes in the world, carried by the chest

        // ---------------------------------------------------------------- a gesture at this moment
        Hold Moment(Arm arm)
        {
            var g = table[act]; bool lefty = arm.sign < 0 != mirrored; var own = lefty ? g.left : g.right; var rest = table[HandAct.Rest]; float t = since;
            arm.busy = own.HasValue; var h = own ?? (arm.sign < 0 ? rest.left : rest.right).Value;
            float time = Time.time + seed + (arm.sign < 0 ? 1.3f : 0), wave = 2 * Mathf.PI;
            switch (act)
            {
                case HandAct.Wave when arm.busy:
                    float go = Smooth((t - .20f) / .16f); h.wrist.x += .15f * go * Mathf.Sin(wave * 1.75f * (t - .2f)); h.fingers.x += .46f * go * Mathf.Sin(wave * 1.75f * (t - .2f) - .75f); h.wrist.y -= .03f * go * Mathf.Abs(Mathf.Sin(wave * 1.75f * (t - .2f)));
                    break;
                case HandAct.Fist when arm.busy:
                    h.wrist.y += -.26f * Pulse(t - .20f, .12f, .14f, .30f) + .10f * Pulse(t - .34f, .12f, .2f, .5f) - .16f * Pulse(t - .72f, .11f, .13f, .30f);
                    break;
                case HandAct.Scratch when arm.busy:
                    float rub = Pulse(t - .42f, .15f, 1.05f, 1.35f); h.wrist.y += .045f * rub * Mathf.Sin(wave * 3.1f * t); h.fingers.y += .10f * rub * Mathf.Sin(wave * 3.1f * t - .6f); h.index += .10f * rub * Mathf.Sin(wave * 3.1f * t);
                    break;
                case HandAct.Big:
                    // both hands meet low, rise together and draw a great round thing in the air
                    float round = Smooth((t - .30f) / 1.05f), raise = Smooth((t - .02f) / .40f); float a = Mathf.Lerp(82, 6, round) * Mathf.Deg2Rad;
                    var wide = new Vector3(.10f + .80f * Mathf.Cos(a), .02f + .78f * Mathf.Sin(a), .46f - .20f * round);
                    h.wrist = Vector3.Lerp(new Vector3(.06f, -.34f, .66f), wide, raise); h.fingers = Vector3.Lerp(new Vector3(-.2f, 1, .3f), new Vector3(.55f, .9f, .25f), round);
                    h.wrist.y += .03f * Smooth((t - 1.4f) / .2f) * Mathf.Sin(wave * 1.6f * t);
                    break;
                case HandAct.Giggle: h.shrug += 5 * Pulse(t - .25f, .15f, .9f, 1.3f) * Mathf.Abs(Mathf.Sin(wave * 1.9f * t)); break;
                case HandAct.Cheer: h.wrist.y += .07f * Mathf.Abs(Mathf.Sin(wave * 1.15f * t)) * Smooth((2.4f - t) / .8f) - .035f; h.wrist.x += .03f * arm.sign * Mathf.Sin(wave * 1.15f * t); break;
                case HandAct.Shrug: h.shrug -= 7 * Smooth((t - .75f) / .5f); h.wrist.y -= .10f * Smooth((t - .75f) / .5f); break;
                case HandAct.Startle: float settle = Smooth((t - .55f) / .8f); h.wrist = Vector3.Lerp(h.wrist, new Vector3(.34f, -.36f, .62f), .55f * settle); h.shrug *= 1 - .7f * settle; h.spread *= 1 - settle; break;
                case HandAct.Think when arm.busy: h.index += .10f * Mathf.Max(0, Mathf.Sin(wave * .9f * t)); break;
                case HandAct.Hush when arm.busy: h.wrist.z += .05f * Smooth((t - 1.1f) / .3f); break;
                case HandAct.Point or HandAct.Show when arm.busy && aim.HasValue: Reach(arm, ref h); break;
            }
            // they breathe, and nobody holds a hand quite still
            float breath = Mathf.Sin(wave * .23f * time), loose = arm.busy ? 1 : .6f;
            h.shrug += .9f * breath; h.wrist.y += .010f * breath;
            h.wrist += loose * new Vector3(.012f * Mathf.Sin(.83f * time + 2), .009f * Mathf.Sin(1.07f * time), .012f * Mathf.Sin(.71f * time + 4));
            float beat = count > 0 ? Beat(arm.busy ? 0 : .05f) * (arm.busy ? 1 : .22f) : 0;
            if (beat > 0 && h.face < .5f)
            {
                h.wrist += beat * new Vector3(.015f, -.075f, .045f); h.fingers = h.fingers.normalized + new Vector3(0, -.30f * beat, .04f * beat);
            }
            return h;
        }

        // The arm goes where the thing is, a little bent; what lies behind the shoulder is for the feet to solve.
        void Reach(Arm arm, ref Hold h)
        {
            var d = Quaternion.Inverse(Frame) * (aim.Value - arm.upper.bone.position); d.x *= arm.sign; d.Normalize();
            // (behind them it is reached round their own side, never across the body)
            float round = d.z < 0 && d.x < 0 ? 88 : Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, lift = Mathf.Asin(Mathf.Clamp(d.y, -1, 1)) * Mathf.Rad2Deg;
            round = Mathf.Clamp(round, -28, 88) * Mathf.Deg2Rad; lift = Mathf.Clamp(lift + 3, -40, 62) * Mathf.Deg2Rad;
            d = new Vector3(Mathf.Sin(round) * Mathf.Cos(lift), Mathf.Sin(lift), Mathf.Cos(round) * Mathf.Cos(lift));
            bool open = act == HandAct.Show;
            h.wrist = d * (open ? .84f : .94f) + new Vector3(0, open ? -.10f : 0, 0); h.fingers = open ? d + new Vector3(.10f, .06f, 0) : d;
            h.palm = open ? new Vector3(-.28f, 1, -.1f) : new Vector3(-.62f, -.80f, 0); h.pole = new Vector3(.75f, -1, -.25f);
        }

        // ---------------------------------------------------------------- two bones, and a wrist that does not wring
        static Quaternion Look(Vector3 way, Vector3 up) => Quaternion.LookRotation(way, up);
        void Solve(Arm s, in Hold h, in Quaternion headTurn, Vector3 headNow, out Quaternion collar, out Quaternion upper, out Quaternion fore, out Quaternion hand)
        {
            var m = new Vector3(s.sign, 1, 1);
            collar = Quaternion.AngleAxis(s.sign * h.shrug, Vector3.forward) * Quaternion.AngleAxis(-s.sign * h.ahead, Vector3.up);
            var start = s.pCollar + collar * (s.pUpper - s.pCollar);
            Vector3 goal = s.pUpper + Vector3.Scale(h.wrist, m) * (s.a + s.b), f = Vector3.Scale(h.fingers, m), p = Vector3.Scale(h.palm, m), pole = Vector3.Scale(h.pole, m);
            var stay = goal + (start - s.pUpper) * .35f;
            if (h.face > 0)
            {
                var turn = Quaternion.Slerp(Quaternion.identity, headTurn, h.face); f = turn * f; p = turn * p;
                goal = Vector3.Lerp(stay, headNow + headTurn * (goal - headAt), h.face);
            }
            else goal = stay;
            var d = goal - start; float far = Mathf.Max(d.magnitude, 1e-5f), reach = Mathf.Clamp(far, Mathf.Abs(s.a - s.b) * 1.05f + .01f * s.a, (s.a + s.b) * .998f); var way = d / far;
            pole = (pole - way * Vector3.Dot(pole, way)).normalized; float c = Mathf.Clamp((s.a * s.a + reach * reach - s.b * s.b) / (2 * s.a * reach), -1, 1);
            var elbow = start + way * (s.a * c) + pole * (s.a * Mathf.Sqrt(1 - c * c)); var end = start + way * reach;
            Vector3 hinge = Vector3.Cross(way, -pole), one = (elbow - start).normalized, two = (end - elbow).normalized;
            upper = Look(one, Vector3.Cross(hinge, one)) * Quaternion.Inverse(Look(s.pFore - s.pUpper, Vector3.forward));
            fore = Look(two, Vector3.Cross(hinge, two)) * Quaternion.Inverse(Look(s.pHand - s.pFore, Vector3.forward));
            hand = Look(f, p) * Quaternion.Inverse(Look(new Vector3(s.sign, 0, 0), Vector3.down));
            // the forearm takes the greater part of the hand's roll, or the cuff wrings
            var q = Quaternion.Inverse(fore) * hand; if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            float roll = Mathf.DeltaAngle(0, 2 * Mathf.Atan2(q.x, q.w) * Mathf.Rad2Deg);
            fore *= Quaternion.AngleAxis(Mathf.Clamp(roll, -120, 120) * .6f, Vector3.right);
            hand = Quaternion.Inverse(fore) * hand; fore = Quaternion.Inverse(upper) * fore; upper = Quaternion.Inverse(collar) * upper;
        }

        // ---------------------------------------------------------------- every frame
        public void Restore() { foreach (var arm in arms) { arm.hand.Restore(); arm.fore.Restore(); arm.upper.Restore(); arm.collar.Restore(); foreach (var d in arm.digits) d.Restore(); } }

        // on: the arms are free for acting. fingers: how much of the finger pose is ours even while the clip moves the arms (residents have mitten clips).
        public void Apply(bool on, float fingers, float dt, bool still, bool snap = false)
        {
            bool gap = last < Time.frameCount - 1; last = Time.frameCount; var frame = Frame; dt = Mathf.Min(dt, .1f);
            if (gap || snap) { weight = 0; facing = frame; }
            bool home = act == HandAct.Rest && !snap;                         // back to the clip: the springs carry the arms there, then let go
            if (home && (weight <= 0 || since > 1.1f)) on = false;
            if (on && weight is > 0 and < 1)
                foreach (var arm in arms)
                {
                    // called back while they were letting go: start from what is seen
                    float seen = Smooth(weight);
                    arm.sCollar.Rest(Quaternion.Slerp(arm.collar.Turn, arm.sCollar.turn, seen)); arm.sUpper.Rest(Quaternion.Slerp(arm.upper.Turn, arm.sUpper.turn, seen));
                    arm.sFore.Rest(Quaternion.Slerp(arm.fore.Turn, arm.sFore.turn, seen)); arm.sHand.Rest(Quaternion.Slerp(arm.hand.Turn, arm.sHand.turn, seen)); arm.Keep();
                }
            if (on && weight <= 0)
            {
                // set off from the pose the clip has now
                foreach (var arm in arms)
                {
                    arm.sCollar.Rest(arm.collar.Turn); arm.sUpper.Rest(arm.upper.Turn); arm.sFore.Rest(arm.fore.Turn); arm.sHand.Rest(arm.hand.Turn); arm.Keep();
                    if (gap || snap) { arm.from = arm.now = Moment(arm); Curl(arm, 0, true); }
                }
                if (gap) since = 9;
            }
            weight = on ? 1 : Mathf.MoveTowards(weight, 0, dt * 5); float share = Smooth(weight);
            // 12-25 (Claude): on film the hands left a gesture at full speed in the first frame. An arm has weight: it gathers way. 建议
            float under = snap || still || since > 1 ? 1 : Smooth(since / (home ? .36f : act == HandAct.Startle ? .07f : .16f));
            // arms stay behind for a moment when the body turns under them
            var swing = Quaternion.Inverse(frame) * facing; facing = frame; float turned = Quaternion.Angle(Quaternion.identity, swing);
            if (turned > 40 || still) swing = Quaternion.identity; else swing = Quaternion.Slerp(Quaternion.identity, swing, .5f);
            var headTurn = Quaternion.Inverse(frame) * head.rotation * Quaternion.Inverse(headRest);
            foreach (var arm in arms)
            {
                var want = Moment(arm); float unit = Vector3.Distance(arm.upper.bone.position, arm.fore.bone.position) / arm.a;
                var headNow = chestAt + Quaternion.Inverse(frame) * (head.position - chest.position) / Mathf.Max(unit, 1e-6f);
                float far = Mathf.Clamp01((want.wrist - arm.from.wrist).magnitude), pace = act == HandAct.Startle ? .20f : Mathf.Lerp(.26f, .40f, far);
                bool done = snap || still || since > 1.2f; arm.now = done ? want : Hold.Mix(arm.from, want, Set(since / pace), Smooth((since - .05f) / pace), Smooth((since - .10f) / pace));
                // a hand on its way swings outwards, clear of the belly and the sleeve
                if (!done) arm.now.wrist += new Vector3(.13f, 0, .15f) * (far * Mathf.Sin(Mathf.PI * Smooth(since / pace)));
                Solve(arm, arm.now, headTurn, headNow, out var collar, out var upper, out var fore, out var hand);
                if (home) { collar = arm.collar.Turn; upper = arm.upper.Turn; fore = arm.fore.Turn; hand = arm.hand.Turn; }
                if (under < 1) { collar = Quaternion.Slerp(arm.oCollar, collar, under); upper = Quaternion.Slerp(arm.oUpper, upper, under); fore = Quaternion.Slerp(arm.oFore, fore, under); hand = Quaternion.Slerp(arm.oHand, hand, under); }
                if (snap || still) { arm.sCollar.Rest(collar); arm.sUpper.Rest(upper); arm.sFore.Rest(fore); arm.sHand.Rest(hand); }
                else
                {
                    if (turned > .01f) arm.sUpper.Carry(Quaternion.Inverse(arm.sCollar.turn) * swing * arm.sCollar.turn);
                    int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 90)); float h = dt / steps;
                    for (int i = 0; i < steps; i++)
                    {
                        arm.sCollar.Follow(collar, 3.2f, 1, h); arm.sUpper.Follow(upper, 2.6f, .84f, h); arm.sFore.Follow(fore, 3.1f, .74f, h); arm.sHand.Follow(hand, 3.6f, .62f, h);
                    }
                }
                if (weight > 0) { arm.collar.Put(arm.sCollar.turn, share); arm.upper.Put(arm.sUpper.turn, share); arm.fore.Put(arm.sFore.turn, share); arm.hand.Put(arm.sHand.turn, share); }
                Curl(arm, dt, snap || still); float grip = Mathf.Max(share, fingers); if (grip > 0) Close(arm, grip);
                if (palm != 1) arm.hand.bone.localScale = arm.size * palm;
            }
        }

        // The fingers: five folds and a fan, each a little later than the one before.
        void Curl(Arm arm, float dt, bool at)
        {
            var h = arm.now;
            for (int i = 0; i < 6; i++)
            {
                float goal = i switch { 0 => h.thumb, 1 => h.index, 2 => h.middle, 3 => h.ring, 4 => h.little, _ => h.spread * .1f };
                if (at) { arm.fold[i] = goal; arm.rate[i] = 0; continue; }
                float w = 2 * Mathf.PI * (4.6f - .28f * i); int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 90)); float s = dt / steps;
                for (int n = 0; n < steps; n++) { arm.rate[i] += ((goal - arm.fold[i]) * w * w - 1.5f * w * arm.rate[i]) * s; arm.fold[i] += arm.rate[i] * s; }
            }
        }
        void Close(Arm arm, float weight)
        {
            var across = new Vector3(0, 0, -arm.sign); float thumb = arm.fold[0], fan = arm.fold[5] * 10;
            for (int d = 0; d < 5; d++)
                for (int j = 0; j < 3; j++)
                {
                    float deg = d == 0 ? ThumbFold[j] * thumb : FingerFold[j] * Mathf.Clamp(arm.fold[d], -.05f, 1.05f); Quaternion turn;
                    if (d == 0) turn = Quaternion.AngleAxis(arm.sign * deg * .55f, Vector3.down) * Quaternion.AngleAxis(deg * .8f, across);
                    else turn = j == 0 ? Quaternion.AngleAxis((1.5f - (d - 1)) * fan * arm.sign, Vector3.down) * Quaternion.AngleAxis(deg, across) : Quaternion.AngleAxis(deg, across);
                    arm.digits[d * 3 + j].Put(turn, weight);
                }
        }
    }

    // The boots of the residents. Their clips keep both feet in one place of the body, so they slid round with it like a figure on a plate.
    // While somebody stands each boot keeps its spot on the ground; when the body has turned or shifted too far, one after the other takes a small step.
    internal sealed class Footing
    {
        sealed class Leg
        {
            public Transform thigh, shin, foot, toes; public Quaternion a, b, c, ra, rb, rc; public bool written, raised; public float low = 9;      // low: how high the ball of the foot is on the ground
            public Vector3 spot, from; public float yaw, fromYaw, step = -1;
            public void Restore()
            {
                if (written && thigh && thigh.localRotation.Equals(ra) && shin.localRotation.Equals(rb) && foot.localRotation.Equals(rc)) { thigh.localRotation = a; shin.localRotation = b; foot.localRotation = c; }
                written = false;
            }
        }
        readonly Leg[] legs = { new Leg(), new Leg() }; Transform root; float weight, tall; int last = -9;
        const float StepTime = .25f;

        public static Footing Bind(Transform root, Transform[] joints)
        {
            var f = new Footing { root = root };
            foreach (var j in joints)
                switch (j.name)
                {
                    case "Left_UpperLeg": f.legs[0].thigh = j; break; case "Left_LowerLeg": f.legs[0].shin = j; break; case "Left_Foot": f.legs[0].foot = j; break; case "Left_Toes": f.legs[0].toes = j; break;
                    case "Right_UpperLeg": f.legs[1].thigh = j; break; case "Right_LowerLeg": f.legs[1].shin = j; break; case "Right_Foot": f.legs[1].foot = j; break; case "Right_Toes": f.legs[1].toes = j; break;
                }
            foreach (var l in f.legs) if (!l.thigh || !l.shin || !l.foot) return null;
            f.tall = Vector3.Distance(f.legs[0].thigh.position, f.legs[0].shin.position) + Vector3.Distance(f.legs[0].shin.position, f.legs[0].foot.position);
            return f;
        }

        public void Restore() { foreach (var l in legs) l.Restore(); }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }

        public void Apply(bool standing, float dt)
        {
            bool gap = last < Time.frameCount - 1; last = Time.frameCount; float yaw = root.eulerAngles.y;
            if (gap || !standing && weight <= 0) { weight = 0; foreach (var l in legs) { l.spot = l.foot.position; l.yaw = yaw; l.step = -1; } if (!standing) return; }
            if (standing && weight <= 0) foreach (var l in legs) { l.spot = l.foot.position; l.yaw = yaw; l.step = -1; }
            weight = Mathf.MoveTowards(weight, standing ? 1 : 0, dt * 7);
            foreach (var l in legs)
            {
                if (!l.toes) continue;
                float up = l.toes.position.y - root.position.y; l.low = Mathf.Min(Mathf.Lerp(l.low, up, .1f * dt), up); l.raised = standing && up - l.low > .030f * tall;
                if (l.raised) { l.step = -1; float k = 1 - Mathf.Exp(-14 * dt); l.spot = Vector3.Lerp(l.spot, l.foot.position, k); l.yaw = Mathf.LerpAngle(l.yaw, yaw, k); }
            }
            bool moving = legs[0].step >= 0 || legs[1].step >= 0 || legs[0].raised || legs[1].raised;
            if (!moving && standing)
            {
                // the foot on the side they turn to goes first
                float d0 = Mathf.DeltaAngle(legs[0].yaw, yaw), d1 = Mathf.DeltaAngle(legs[1].yaw, yaw); int first = (Mathf.Abs(d0) > Mathf.Abs(d1) ? d0 : d1) < 0 ? 0 : 1;
                for (int n = 0; n < 2; n++)
                {
                    var l = legs[n == 0 ? first : 1 - first]; var off = l.foot.position - l.spot; off.y = 0; float turned = Mathf.Abs(Mathf.DeltaAngle(l.yaw, yaw));
                    if (off.magnitude > 1.1f * tall) { foreach (var o in legs) { o.spot = o.foot.position; o.yaw = yaw; } break; }      // a cut, not a step
                    if (off.magnitude < .085f * tall && turned < 15) continue;
                    l.step = 0; l.from = l.spot; l.fromYaw = l.yaw; break;
                }
            }
            foreach (var l in legs)
            {
                var home = l.foot.position; var spot = l.spot; spot.y = home.y; float toe = l.yaw;
                if (l.step >= 0)
                {
                    float far = Mathf.Abs(Mathf.DeltaAngle(l.fromYaw, yaw)); l.step += dt / Mathf.Lerp(StepTime, StepTime * .72f, far / 70); float k = Smooth(l.step);
                    var from = l.from; from.y = home.y; spot = Vector3.Lerp(from, home, k); toe = Mathf.LerpAngle(l.fromYaw, yaw, k); spot.y += Mathf.Sin(Mathf.PI * Mathf.Clamp01(l.step)) * .11f * tall;
                    if (l.step >= 1) { l.step = -1; }
                    l.spot = spot; l.yaw = toe;
                }
                l.a = l.thigh.localRotation; l.b = l.shin.localRotation; l.c = l.foot.localRotation;
                var goal = Vector3.Lerp(home, spot, weight); var sole = Quaternion.AngleAxis(Mathf.DeltaAngle(yaw, toe) * weight, Vector3.up) * l.foot.rotation;
                if ((goal - home).sqrMagnitude > 1e-9f || Mathf.Abs(Mathf.DeltaAngle(yaw, toe)) > .05f) Bend(l, goal, sole, Mathf.DeltaAngle(yaw, toe) * weight);
                l.ra = l.thigh.localRotation; l.rb = l.shin.localRotation; l.rc = l.foot.localRotation; l.written = true;
            }
        }

        static void Bend(Leg l, Vector3 goal, Quaternion sole, float turn)
        {
            Vector3 h = l.thigh.position, k = l.shin.position, f = l.foot.position; float a = Vector3.Distance(h, k), b = Vector3.Distance(k, f); var d = goal - h;
            float reach = Mathf.Clamp(d.magnitude, Mathf.Abs(a - b) + .001f, (a + b) * .9985f); var way = d.normalized;
            var pole = Quaternion.AngleAxis(turn * .6f, Vector3.up) * (k - (h + f) * .5f); pole = pole - way * Vector3.Dot(pole, way);
            if (pole.sqrMagnitude < 1e-9f) return; pole.Normalize();
            float c = Mathf.Clamp((a * a + reach * reach - b * b) / (2 * a * reach), -1, 1); var knee = h + way * (a * c) + pole * (a * Mathf.Sqrt(1 - c * c));
            l.thigh.rotation = Quaternion.FromToRotation(k - h, knee - h) * l.thigh.rotation;
            l.shin.rotation = Quaternion.FromToRotation(l.foot.position - l.shin.position, h + way * reach - l.shin.position) * l.shin.rotation;
            l.foot.rotation = sole;
        }
    }
}
