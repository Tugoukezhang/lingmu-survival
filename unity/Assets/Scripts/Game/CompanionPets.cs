using System.Collections.Generic;
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    // Feet, pose pivot and imported rig are separate. Procedural posing never accumulates on the clip or moves the feet.
    // 12-12 (QR, review round 9): Sample the yard and order-40 follower steps before the Animator and coroutine cameras. 建议
    [DefaultExecutionOrder(50)]
    public class CompanionActor : MonoBehaviour
    {
        public string Uid { get; private set; }
        public PetInstance Pet { get; private set; }
        public float Speed { get; private set; }
        // 12-12 (QR, review round 9): Measure the standing coat once, before gestures or a turn change its bounds.
        internal Vector2 BodySize { get; private set; }
        GameSession session;
        // 12-12 (QR, review round 9): One shared bone layer per skin, independent of the feet and clip controller.
        Transform pose;
        PetLife life;
        CharacterLife carer;
        Vector3 crown;
        internal PetLife Coat => life && life.HeadJoint && crown != Vector3.zero ? life : null;
        internal bool SoftCrown => rig is "fox" or "pup" || (!evolved && rig == "shadecat");
        internal Vector3 Crown => life.HeadJoint.TransformPoint(crown);
        GameObject skin;
        WorldTag bubble;
        Animator anim;
        Blink eyes;
        // 12-12 (QR, review round 9): Keep instantaneous travel separate from the smoothed Speed used by dock avoidance.
        bool speedParam, asleep, evolved, human, clip, close, hurry;
        string species, rig, gesture;
        float height, phase, gestureAge, gestureTime, interest, roll, pitch, hop, breathing, bubbleUntil;
        bool ran, checkingBack, quietCare;
        internal bool Caring => gesture is "stroke" or "feed";
        internal float CareProgress => Caring ? gestureAge / gestureTime : 0;
        float lookAhead;
        float lastYaw, lastSpeed, turnLean, surge, travel, idleIn, greetAfter;
        // 12-13 (QW, owner feedback): Keep a world target while the actor turns or the player moves.
        Vector3 lookAt;
        Vector3 velocity, damp;
        Player.PlayerMover mover;

        public static CompanionActor Make(GameSession s, Transform owner, PetInstance pet, Vector3 p)
        {
            var t = new GameObject("companion " + pet.uid).transform;
            t.SetParent(owner, true); t.position = p;
            var a = t.gameObject.AddComponent<CompanionActor>();
            a.session = s; a.mover = s.player ? s.player.GetComponent<Player.PlayerMover>() : null;
            a.pose = PropFx.Child(t, "pose", Vector3.zero);
            a.phase = Random.Range(0, 6.28f); a.Bind(pet);
            return a;
        }

        // Some content packs only ship the base mesh. Never substitute an unrelated species.
        static string SkinKey(string sp, bool evo, bool person)
        {
            string k = "pet_" + sp;
            var lib = ModelLibrary.Get;
            if (lib)
            {
                bool Has(string id) { var e = lib.Find(id); return e != null && e.model; }
                if (person && Has(k + "_human")) return k + "_human";
                if (person && Has(sp + "_human")) return sp + "_human";
                if (evo && Has(k + "_evolved")) return k + "_evolved";
                if (evo && Has(k + "_evo")) return k + "_evo";
                if (evo && Has(k + "2")) return k + "2";
            }
            return k;
        }

        // Optional appearance fields in older save/rig versions. Daily care below does NOT infer flags from field names.
        static readonly System.Type PetType = typeof(PetInstance);
        static readonly System.Reflection.FieldInfo Evo = PetType.GetField("evolved"), Stage = PetType.GetField("stage"), Form = PetType.GetField("form");
        static readonly System.Reflection.PropertyInfo EvoProp = PetType.GetProperty("evolved"), StageProp = PetType.GetProperty("stage"), FormProp = PetType.GetProperty("form");
        public void Bind(PetInstance p)
        {
            object ev = Evo?.GetValue(p) ?? EvoProp?.GetValue(p);
            object stage = Stage?.GetValue(p) ?? StageProp?.GetValue(p);
            bool e = ev is true || (stage is int n && n >= 2) || stage as string == "evolved";
            bool h = (Form?.GetValue(p) ?? FormProp?.GetValue(p)) as string == "human";
            Pet = p;
            if (skin && Uid == p.uid && species == p.species && evolved == e && human == h) return;
            // 12-12 (QR, review round 9): Disabling the old skin restores its bones before deferred destruction.
            if (skin) { skin.SetActive(false); Destroy(skin); }
            Uid = p.uid; species = p.species; evolved = e; human = h;
            // 12-13 (QW, owner feedback): Per-species evolved display height from the approved design (evo_design.md). 建议
            float growth = species switch { "pup" or "shadecat" => 1.25f, "acorn" => 1.20f, "shark" => 1.30f, "starbear" => 1.28f, _ => 1.22f };
            height = h ? 1.04f : (species is "starbear" or "shark" ? .71f : .59f) * (e ? growth : 1);
            pose.localPosition = Vector3.zero; pose.localRotation = Quaternion.identity; pose.localScale = Vector3.one;
            // 12-12 (QR, review round 9): Use the rig actually placed, even when a human skin falls back to the animal. Preserve facing on a swap.
            string key = SkinKey(species, e, h);
            rig = key.EndsWith("_human", System.StringComparison.Ordinal) ? "human" : species;
            skin = ModelLibrary.Place(key, pose, transform.position, height, true, transform.eulerAngles.y);
            // 12-12 (QR, review round 9): Size the idle step to the pet, excluding the contact shadow and mood tag.
            var body = skin.GetComponentInChildren<SkinnedMeshRenderer>();
            var size = body ? body.bounds.size : Vector3.one * height;
            BodySize = new Vector2(Mathf.Max(size.x, size.z), height);
            foreach (var c in skin.GetComponentsInChildren<Collider>()) c.enabled = false;
            // Companions steer around the player; unlike wild encounters they must never displace the player from a spot.
            foreach (var solid in skin.GetComponentsInChildren<SolidBody>()) solid.enabled = false;
            anim = skin.GetComponentInChildren<Animator>();
            speedParam = false;
            if (anim)
            {
                anim.applyRootMotion = false;
                if (anim.runtimeAnimatorController) foreach (var par in anim.parameters)
                    if (par.name == "Speed" && par.type == AnimatorControllerParameterType.Float) speedParam = true;
            }
            eyes = skin.GetComponentInChildren<Blink>();
            // 12-12 (QR, review round 9): Stagger idle actions across the yard and clear the previous skin's reaction. 建议
            // 12-13 (QW, owner feedback): Scale the gaze and pivot arcs to the actual placed skin, including an evolved companion.
            life = PetLife.Add(skin, rig, transform, height);
            // Points on the forehead in the imported head joint's local units.
            bool upgraded = e && key != "pet_" + species;
            crown = rig switch
            {
                "fox" => upgraded ? new(-0.0000681f, 0.0027487f, 0.0018052f) : new(.000381f, .0027918f, .000101f),
                "shadecat" => upgraded ? new(-.0012011f, .0056361f, -.0012528f) : new(-.0004529f, .0027045f, -.0004691f),
                "pup" => upgraded ? new(0.0004485f, 0.0049759f, 0.0016746f) : new(.0019216f, .0046866f, -.0004177f),
                "acorn" => upgraded ? new(-0.1047722f, 0.5265640f, 0.0402928f) : new(-0.1427526f, 0.3685142f, 0.0984763f),
                "starbear" => upgraded ? new(-0.0004368f, 0.0042984f, -0.0037206f) : new(-0.0012170f, 0.0028388f, -0.0026111f),
                "shark" => upgraded ? new(-0.0014317f, 0.0061476f, -0.0013097f) : new(-0.0011862f, 0.0044928f, -0.0016667f),
                _ => default
            };
            idleIn = life.Range(3.2f, 6.1f);
            clip = close = hurry = false;
            greetAfter = travel = turnLean = surge = lastSpeed = 0;
            ran = checkingBack = false;
            lastYaw = transform.eulerAngles.y;
            if (!bubble) bubble = WorldTag.Bubble(transform, height + .22f);
            bubble.transform.localPosition = Vector3.up * (height + .22f);
            asleep = false; gesture = null; interest = hop = pitch = roll = breathing = 0;
        }

        public bool Fits(Vector3 p) => (!mover || !mover.map || mover.map.FootFits(p)) && session.Area.CanStand(p) && !SolidBody.InProp(p, .14f);
        public Vector3 SafeNear(Vector3 p, Vector3 otherwise)
        {
            if (Fits(p)) return p;
            for (int ring = 1; ring <= 6; ring++)
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4;
                    var q = p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (.33f * ring);
                    if (Fits(q)) return q;
                }
            return otherwise;
        }

        public void Face(Vector3 at, float dt, float rate = 8)
        {
            var f = at - transform.position; f.y = 0;
            if (f.sqrMagnitude > .0004f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(f), 1 - Mathf.Exp(-rate * dt));
        }

        public void Warp(Vector3 p)
        {
            // 12-12 (QR, review round 9): A warp contributes no stride or launch to the new position.
            travel = 0; hurry = ran = checkingBack = false;
            transform.position = p; Speed = 0; velocity = damp = Vector3.zero;
        }

        public void Walk(Vector3 goal, float top, float dt)
        {
            var here = transform.position;
            var to = goal - here; to.y = 0;
            float dist = to.magnitude;
            var desired = dist <= .035f ? Vector3.zero : to.normalized * Mathf.Min(top, dist * 4.5f);
            velocity = Vector3.SmoothDamp(velocity, desired, ref damp, .13f, 32, dt);
            var step = Vector3.ClampMagnitude(velocity * dt, dist);
            if (step.sqrMagnitude > .00000001f && !Fits(here + step))
            {
                bool found = false;
                for (int i = 1; i <= 4 && !found; i++)
                    for (int sign = -1; sign <= 1 && !found; sign += 2)
                    {
                        var side = Quaternion.Euler(0, sign * i * 22.5f, 0) * step;
                        if (Fits(here + side)) { step = side; found = true; }
                    }
                if (!found) step = Vector3.zero;
            }
            transform.position = here + step;
            // 12-12 (QR, review round 9): Match the accepted step over the Animator's real frame, cue compression while velocity still ramps. 建议
            float distance = step.magnitude;
            // The nose can find the next bend while the accepted step still carries the old momentum.
            lookAhead = 16 * Vector3.Dot(transform.right, to) / Mathf.Max(.38f, dist);
            travel = distance / Mathf.Max(.001f, Time.deltaTime);
            hurry = travel > 0 && desired.sqrMagnitude > 1.2f * 1.2f;
            Speed = Mathf.Lerp(Speed, distance / Mathf.Max(.001f, dt), 1 - Mathf.Exp(-14 * dt));
            // A damped goal can overshoot by millimetres. Do not spin to face that last backwards correction.
            if (travel > .16f) Face(here + step.normalized, dt, 12);
            if (step.sqrMagnitude > .00001f && asleep) Sleep(false);
        }

        public void Stop(float dt) => Walk(transform.position, 0, dt);

        public bool Asleep => asleep;
        public void Sleep(bool on)
        {
            if (asleep == on) return;
            asleep = on;
            if (eyes) eyes.Hold = on;
            // 12-12 (QR, review round 9): Sleep owns the entire pose, including both eyes, until the regular wake path.
            gesture = null; clip = false;
            // 12-13 (QW, owner feedback): Ease onto the cushion with the same short blend as other care poses. 建议
            if (on) { PetClips.Play(anim, "sleep", .15f); Mark("zZ", new Color(.83f, .88f, 1), 10000); }
            else { MoveClip(); Mark(null, Color.white, 0); }
        }
        // 12-12 (QR, review round 9): Allow a quicker return to planted feet when travel interrupts a seated or sniffing pose. 建议
        // 12-13 (QW, owner feedback): Resume a travelling pose before the next stride. 建议
        void MoveClip(float fade = .12f)
        {
            if (anim && anim.runtimeAnimatorController && anim.HasState(0, Animator.StringToHash("Move")))
                anim.CrossFadeInFixedTime("Move", fade, 0);
        }
        public void Mark(string s, Color c, float seconds)
        {
            bubble.SetMood(s, c); bubbleUntil = Time.time + seconds;
        }
        public void Look(Vector3 target, float dt)
        {
            // 12-12 (QR, review round 9): Let the head find the signal before the slower body turn finishes. 建议
            // 12-13 (QW, owner feedback): Keep the real point even when only the head should turn. 建议
            Attend(target); Face(target, dt, 5);
        }
        // 12-13 (QW, owner feedback): A loot landing can catch the companion's eye without redirecting its feet. 建议
        internal void Attend(Vector3 target) { checkingBack = false; interest = 1; lookAt = target; }

        public void Gesture(string act, float seconds = 1.1f)
        {
            if ((gesture == "love" || Caring) && act is not ("love" or "stroke" or "feed")) return;
            // 12-12 (QR, review round 9): Coalesce yard greetings and proximity. Direct care always wins. Defer clip choice until after Walk. 建议
            if (act == "hop" && Time.time < greetAfter) return;
            if (act is "love" or "hop" or "stroke" or "feed") greetAfter = Time.time + 6;
            if (clip) MoveClip();
            clip = false;
            Sleep(false); gesture = act; gestureAge = 0; gestureTime = seconds;
        }
        public void Love()
        {
            Gesture("love", 1.12f);
            Celebrate();
        }

        // Scripted affection still uses Love. Only a successful care action invites the player to look back.
        public void RespondToCare(bool feeding)
        {
            if (!session || session.Battle != null || !session.player) return;
            quietCare = GaleFx.MotionReduced();
            carer = null;
            Gesture(feeding ? "feed" : "stroke", feeding ? 1.42f : 1.44f);
            ran = checkingBack = false;
            interest = 0;
            if (mover && (session.player.position - transform.position).sqrMagnitude <= 1.65f * 1.65f)
            {
                carer = mover.GetComponentInChildren<CharacterLife>();
                if (carer) carer.WatchPet(this, feeding);
            }
            Celebrate();
        }

        internal void CareStep(Vector3 hero, float dt)
        {
            // Both the lead and yard companions use the ordinary collision-checked stride.
            if (gesture == "stroke" && carer && carer.Stroking(this) && Coat && CareProgress < .55f)
            {
                var away = Vector3.ProjectOnPlane(transform.position - hero, Vector3.up);
                // The hat grows upwards on evolution. Use the planted footprint
                // and the forward offset of the brow rather than scaling by height.
                float gap = rig switch
                {
                    "fox" => evolved ? .475f : .45f,
                    "shadecat" => evolved ? .515f : .528f,
                    "acorn" or "pup" => evolved ? .389f : .36f,
                    "starbear" => .32f,
                    _ => evolved ? .374f : .35f
                };
                if (away.magnitude > gap + .015f)
                {
                    Walk(hero + away.normalized * gap, 2.8f, dt);
                    return;
                }
            }
            Stop(dt);
        }

        void Celebrate()
        {
            Mark("♪", new Color(1, .62f, .71f), 1.25f);
            if (Caring && quietCare) return;
            GameplayFx.PetJoy(transform.position, height, GameData.Species(species).element);
            // Fan the painted hearts across the view instead of stacking them on a single spot.
            var hearts = PropFx.Emitter(null, "heart", -.025f);
            var eye = Camera.main;
            var right = eye ? eye.transform.right : Vector3.right;
            var origin = transform.position + Vector3.up * height;
            // At island distance the hearts need to clear the low branches just above the ears.
            float wide = eye ? Mathf.InverseLerp(3, 7, Vector3.Distance(eye.transform.position, origin)) : 0;
            if (wide > 0) origin = Vector3.Lerp(origin, eye.transform.position, .19f * wide);
            hearts.transform.position = origin;
            int count = DeviceTier.ReduceParticles ? 3 : 5;
            for (int i = 0; i < count; i++)
            {
                float side = i * 2f / (count - 1) - 1;
                bool small = i % 2 == 1;
                float lift = Mathf.Sin(1.3f + 2.17f * i);
                var start = origin + right * ((.16f + .07f * wide) * side) + Vector3.up * (.067f * lift);
                float rise = (small ? .53f : .78f) + .16f * lift;
                PropFx.Emit(hearts, start, right * (.39f * side + .066f * lift) + Vector3.up * (rise * (1 - .25f * wide)),
                    Color.white, (small ? .106f : .162f) * (1 + .65f * wide + .13f * lift),
                    (small ? .75f : .96f) - .125f * lift, side * 14 + 8 * lift);
            }
            Destroy(hearts.gameObject, 1.2f);
        }

        // 12-12 (QR, review round 9): Greet on entry, rearm outside the normal follow slot, and count quiet time only while planted. 建议
        void Idle(Vector3 hero, float dt, bool still)
        {
            if (asleep || !session.player || session.Clock.Paused) return;
            float distanceSq = hero.sqrMagnitude;
            if (distanceSq > 1.8f * 1.8f) close = false;
            if (!close && distanceSq < 1.32f * 1.32f)
            {
                close = true;
                if (gesture != "work") Gesture("hop");
            }
            // 12-13 (QW, owner feedback): Let PetLife schedule all short gestures. A restful sit or sniff only occupies a longer pause. 建议
            if (!still || gesture != null || interest > 0 || life.Occupied || (idleIn -= dt) > 0) return;
            idleIn = life.Range(5.5f, 10f);
            if (rig is "shark" or "starbear") Gesture("sit", 2.8f);
            else Gesture("sniff", 1.5f);
        }

        // 12-12 (QR, review round 9): Keep strides during a moving greeting. The stationary happy/cheer clips already contain two hops. 建议
        void AnimateGesture(float dt, bool still, out float joy, out float stretch)
        {
            joy = stretch = 0;
            float lean = 0, tilt = 0, lift = 0;
            bool happy = Caring || gesture is "hop" or "love";
            if (!still && clip) { MoveClip(.08f); clip = false; }
            if (!still && !happy) gesture = null;
            if (gesture != null)
            {
                if (still && gestureAge == 0 && dt > 0)
                {
                    // 12-12 (QR, review round 9): Keep the landing interruptible for the length of the authored cheer or happy clip. 建议
                    if (happy)
                    {
                        // 12-13 (QW, owner feedback): Stay on the ground for stroking. Let the greeting keep the hop. 建议
                        if (gesture == "hop") clip = PetClips.Play(anim, "happy", .12f);
                        if (clip) gestureTime = Mathf.Max(gestureTime, rig is "shark" or "starbear" ? 1.4f : 1.2f);
                    }
                    // 12-13 (QW, owner feedback): Sitting no longer shares the feeding take on the two upright pets. 建议
                    else if (gesture is "sniff" or "work" or "sit")
                        clip = PetClips.Play(anim, gesture == "sit" ? "sit" : "eat", .15f);
                }
                gestureAge += dt;
                float u = Mathf.Clamp01(gestureAge / gestureTime);
                float bell = Mathf.Sin(Mathf.PI * u);
                // 12-12 (QR, review round 9): A short spring over moving paws, a full-body reach, or a nose dip if no clip is available. 建议
                if (happy)
                {
                    joy = bell;
                    // 12-13 (QW, owner feedback): Lean into the petting hand and settle back onto the same footprints. 建议
                    if (Caring)
                    {
                        // Follow the hand first. A bite dips further and finishes with a small swallow.
                        bool bite = gesture == "feed";
                        float weight = quietCare ? .24f : 1;
                        float dip = Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - .09f) / (bite ? .43f : .24f)));
                        float liftChin = Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - (bite ? .44f : .2f)) / (bite ? .48f : .72f)));
                        float swallow = bite ? Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - .59f) / .19f)) : 0;
                        joy = weight * Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - (bite ? .32f : .15f)) / (bite ? .68f : .85f)));
                        lean = weight * ((bite ? 17 : 9) * dip - 5 * liftChin + 7 * swallow);
                        tilt = weight * (bite ? -4 * dip : 6 * liftChin - 4 * dip);
                        stretch = weight * (.012f * liftChin - .014f * dip);
                    }
                    else if (gesture == "love")
                    {
                        // Nose dips at contact, chin follows the stroke, ears settle after the cheek.
                        float dip = Mathf.Sin(Mathf.PI * Mathf.Clamp01(u / .23f));
                        float reach = Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - .12f) / .82f));
                        lean = 10 * dip - 8 * reach;
                        tilt = reach * (3 + 8 * Mathf.Sin(2 * Mathf.PI * (u - .08f)));
                        stretch = .010f * reach;
                    }
                    else if (!clip)
                    {
                        float flight = Mathf.Clamp01((u - .08f) / .42f);
                        lift = height * .12f * 4 * flight * (1 - flight);
                    }
                }
                else if (gesture == "stretch") { stretch = .034f * bell; lean = -12 * bell; }
                else if (gesture == "tilt") tilt = bell * 11;
                else if (!clip) lean = bell * (10 + 3 * Mathf.Sin(u * 13));
                if (u >= 1)
                {
                    // 12-12 (QR, review round 9): Happy and cheer exit on their own. Let the last landing finish.
                    if (clip && !happy) MoveClip();
                    gesture = null; clip = false;
                }
            }
            // 12-12 (QR, review round 9): Ease the head independently, keeping the pivot flat under the planted paws. 建议
            float k = 1 - Mathf.Exp(-11 * dt);
            pitch = Mathf.Lerp(pitch, lean, k);
            roll = Mathf.Lerp(roll, tilt, k);
            hop = Mathf.Lerp(hop, lift, k);
        }

        // 12-12 (QR, review round 9): Body and playback must be current before coroutine captures. Never write a battle pose. 建议
        void Update()
        {
            float v = travel; bool run = hurry;
            travel = 0; hurry = false;
            if (!session || !life || session.Battle != null) return;
            float dt = Mathf.Min(Time.deltaTime, .05f);
            if (bubbleUntil > 0 && Time.time >= bubbleUntil) { bubble.SetMood(null, Color.white); bubbleUntil = 0; }
            var hero = session.player ? session.player.position - transform.position : Vector3.zero;
            bool still = v <= PetClips.Stopped;
            Idle(hero, dt, still);
            AnimateGesture(dt, still, out float joy, out float stretch);
            if (speedParam) PetClips.Travel(anim, rig, v, height, clip || asleep);

            // 12-12 (QR, review round 9): Keep the travel lean, damp the turn at low speed and leave sleeping paws in the authored pose. 建议
            float k = 1 - Mathf.Exp(-11 * dt);
            breathing = Mathf.Lerp(breathing, asleep ? 1 : 0, k * .65f);
            float yawNow = transform.eulerAngles.y, moving01 = Mathf.Clamp01(Speed / 1.2f);
            float yawRate = Mathf.DeltaAngle(lastYaw, yawNow) / Mathf.Max(dt, 1e-4f); lastYaw = yawNow;
            float accel = (Speed - lastSpeed) / Mathf.Max(dt, 1e-4f); lastSpeed = Speed;
            turnLean = Mathf.Lerp(turnLean, Mathf.Clamp(-yawRate * .035f, -9, 9) * moving01, k);
            surge = Mathf.Lerp(surge, asleep ? 0 : Mathf.Clamp(accel * .9f, -7, 7), 1 - Mathf.Exp(-8 * dt));
            interest = Mathf.MoveTowards(interest, 0, dt * 1.4f);
            // 12-13 (QW, owner feedback): Follow a real working tool when present. Aim at the player's chest during a quiet glance. 建议
            bool free = !asleep && !clip && gesture == null;
            if (run && v > 1.2f) ran = true;
            if (v <= .12f && ran)
            {
                ran = false;
                if (free && interest <= 0 && session.player && !session.Clock.Paused && hero.sqrMagnitude < 16)
                {
                    Attend(session.player.position + Vector3.up * (.66f * GameSession.HeroHeight));
                    checkingBack = session.S.party.Count > 0 && session.S.party[0] == Uid;
                }
            }
            if (free && mover && mover.Acting && hero.sqrMagnitude < 9 && mover.TryWorkingTip(out var tip)) Attend(tip);
            // After catching up, look first, then take short turning steps until the neck can finish the glance.
            if (v > .16f || !free || interest <= 0 || session.Clock.Paused) checkingBack = false;
            if (checkingBack && hero.x * hero.x + hero.z * hero.z > .01f)
            {
                lookAt = session.player.position + Vector3.up * (.66f * GameSession.HeroHeight);
                var direction = Quaternion.LookRotation(new Vector3(hero.x, 0, hero.z));
                float gap = Mathf.Max(0, Quaternion.Angle(transform.rotation, direction) - 18);
                float rate = Mathf.Min(240, gap * 7) * Mathf.SmoothStep(0, 1, (.92f - interest) / .25f);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, direction, rate * dt);
            }
            var toward = interest > 0 ? lookAt - transform.position : hero + Vector3.up * (GameSession.HeroHeight * .7f);
            float alert = free ? interest : 0;
            bool pivotToHero = false;
            float progress = CareProgress;
            bool bite = gesture == "feed";
            life.EnjoyingCare = progress >= (bite ? .45f : .24f) && progress < (bite ? .73f : .64f);
            if (Caring && session.player && hero.sqrMagnitude <= 1.95f * 1.95f && progress < .84f)
            {
                alert = quietCare ? .25f : 1;
                float targetY = bite && progress < .43f ? .54f * height : .84f * height;
                if (!bite && carer && carer.Stroking(this))
                    targetY -= .28f * height * Mathf.SmoothStep(0, 1, (progress - .18f) / .21f);
                toward = hero + Vector3.up * targetY;
                if (quietCare) toward = Vector3.Lerp(transform.forward + Vector3.up * (.7f * height), toward, .25f);
                // Let the head lead. Turn the planted paws only if the player is beyond the neck arc.
                var flat = new Vector3(hero.x, 0, hero.z);
                if (still && !quietCare && !session.Clock.Paused && flat.sqrMagnitude > .01f)
                {
                    var goal = Quaternion.LookRotation(flat);
                    float gap = Mathf.Max(0, Quaternion.Angle(transform.rotation, goal) - 14);
                    float rate = Mathf.Min(215, gap * 7) * Mathf.SmoothStep(0, 1, (progress - .04f) / .16f);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, goal, rate * dt);
                    pivotToHero = gap > .1f;
                }
            }
            life.Aim(dt, still && (free || pivotToHero) && !session.Clock.Paused, toward, alert, joy, pitch, roll,
                asleep || clip, free && !still ? lookAhead : 0);

            // 12-12 (QR, review round 9): Apply absolute offsets at the feet. Use body tilt only when the rig has no head. 建议
            phase += dt * (7 + Speed * 2);
            pose.localPosition = Vector3.up * (hop + (anim ? 0 : .035f * Mathf.Abs(Mathf.Sin(phase)) * Mathf.Min(1, Speed)));
            pose.localScale = life.Body(dt, v, breathing * .15f, run, stretch);
            // 12-13 (QW, owner feedback): Keep a gentle bank on a planted turn even when linear speed is zero. 建议
            pose.localRotation = Quaternion.Euler(surge * .6f + (life.HasHead ? 0 : pitch), 0, turnLean + life.Bank + (life.HasHead ? 0 : roll));
        }
    }

    [DefaultExecutionOrder(40)]
    public class LeadPetFollower : MonoBehaviour
    {
        public CompanionActor Actor { get; private set; }
        GameSession session;
        Player.PlayerMover mover;
        Vector3 lastHero, interestAt;
        // 12-12 (QR, review round 9): The actor now owns one idle schedule shared with yard pets.
        float nextBind, nextScan, stuck, lookUntil, signalAt, heroSpeed;
        // 12-12 (QR, review round 9): Keep one clear stop through camera drift, idle turns and the pet's own sidestep.
        List<(Vector3 foot, Vector3 top, float radius)> posts;
        Vector3 idleAnchor, idleSpot, lastCameraRight;
        bool pickedSpot;
        float nextPostCheck;
        bool dirty = true;
        public Spot RestingAt { get; private set; }
        Animator sitAnimator;
        string signal;
        public void Init(GameSession g)
        {
            session = g; mover = g.player.GetComponent<Player.PlayerMover>(); lastHero = g.player.position;
            session.Changed += Dirty;
            // 12-13 (QW, owner feedback): Listen to an existing landing event instead of polling interactables or changing the action.
            session.ItemGained += NoticePickup;
            Sync();
        }
        // 12-13 (QW, owner feedback): Only a nearby pickup is relevant. Bed rest and combat own their poses. 建议
        void NoticePickup(string item, Vector3 point, int count)
        {
            if (Actor && !Actor.Asleep && session.Battle == null && (point - Actor.transform.position).sqrMagnitude < 12.25f)
                Actor.Attend(point);
        }
        void Dirty() => dirty = true;
        void Sync()
        {
            var s = session.S;
            var p = s.party.Count > 0 ? s.Pet(s.party[0]) : null;
            // 12-12 (QR, review round 9): A new lead may have a different body width.
            if (!Actor || Actor.Uid != p?.uid) pickedSpot = false;
            dirty = false; nextBind = Time.time + .55f;
            if (p == null)
            {
                if (Actor) Destroy(Actor.gameObject);
                Actor = null; return;
            }
            if (!Actor)
            {
                // 12-12 (QR, review round 9): Bind starts the actor's idle timer, including after a lead swap.
                // Deliberately not a child of the hero's hand/model or its animated scale.
                Actor = CompanionActor.Make(session, session.Area.transform, p, session.player.position);
                Actor.Warp(Actor.SafeNear(Slot(), session.player.position));
            }
            else Actor.Bind(p);
        }
        const float PetBedCushion = .26f;   // 12-05 (polish): measured cushion top at the furniture model's fitted size.
        const float SeatGap = .72f;         // 12-05 review: where the hero sits, measured from the bed centre
        public void ToggleRest(Spot bed)
        {
            if (RestingAt != null) { EndRest(); return; }
            if (!Actor || !mover || !mover.model) return;
            sitAnimator = mover.model.GetComponentInChildren<Animator>();
            if (!sitAnimator || !mover.PlayAction("Move", 0, float.PositiveInfinity)) return;
            RestingAt = bed; bed.verb = "起身"; bed.label = "宠物窝 · 一起休息中";
            mover.FaceTowards(bed.pos); sitAnimator.SetFloat("Speed", .72f);
        }

        public void EndRest()
        {
            if (RestingAt == null) return;
            RestingAt.verb = "陪它休息"; RestingAt.label = "宠物窝 · 陪它休息"; RestingAt = null;
            if (mover) mover.PlayAction("Move", 0, 0);
            if (Actor && Actor.Asleep)
            {
                Actor.Sleep(false);
                Actor.Warp(Actor.SafeNear(Slot(), session.player.position));
            }
        }

        void RestAtBed(Vector3 hero, float dt)
        {
            var to = RestingAt.pos; to.y = hero.y;
            if (!Actor.Asleep)
            {
                // 12-05 (polish): approach from the player's side and stop at the first blocked footstep.
                // 12-05 review: the bed does not block walking, so the hero used to sit down inside it on top of the
                // pet - aim for a seat SeatGap from its centre on the player's side (bed radius ~.4 m + knees ~.3 m).
                var side = hero - to; side.y = 0;
                var seat = to + (side.sqrMagnitude > .0001f ? side.normalized : Vector3.back) * SeatGap;
                var next = Vector3.MoveTowards(hero, seat, mover.speed * dt);
                if (next != hero && session.Area.CanStand(next)) { session.player.position = next; mover.FaceTowards(to); return; }
                if (!mover.PlayAction("sit_idle", 0, float.PositiveInfinity) && !mover.PlayAction("sit", 0, float.PositiveInfinity)) { EndRest(); return; }
                Actor.Warp(to + Vector3.up * PetBedCushion); Actor.Sleep(true);
            }
            // 12-05 (polish): the sit clip stands back up at its exit; hold the seated part until input.
            var pose = sitAnimator.GetCurrentAnimatorStateInfo(0);
            if (pose.IsName("sit") && pose.normalizedTime >= .45f) sitAnimator.speed = 0;
        }
        Vector3 Slot()
        {
            var f = mover ? mover.Facing : session.player.forward;
            return session.player.position - 1.26f * f + .88f * Vector3.Cross(Vector3.up, f);
        }

        // 12-12 (QR, review round 9): Read fixed scenery once after OutdoorWeather attaches the home dock. Use the narrow C14 stem 建议
        void CachePosts()
        {
            posts = new List<(Vector3, Vector3, float)>();
            foreach (var f in FindObjectsByType<OutdoorFixture>(FindObjectsSortMode.None))
            {
                if (f.gameObject.scene != gameObject.scene) continue;
                if (f.surface == OutdoorFixture.Surface.Dock) AirshipMooring.DockPosts(f.gameObject, posts);
                else if (f.surface == OutdoorFixture.Surface.Lamp)
                {
                    var lamp = f.GetComponentInChildren<MeshRenderer>();
                    if (!lamp) continue;
                    var b = lamp.bounds;
                    var half = Vector3.up * b.extents.y;
                    posts.Add((b.center - half, b.center + half, .08f));
                    if (f.Deck.size.z <= 0 || !f.transform.parent) continue;
                    foreach (Transform t in f.transform.parent)
                        if (t.name == "mooring post" && t.TryGetComponent<Renderer>(out var post))
                        {
                            var span = Vector3.up * post.bounds.extents.y;
                            posts.Add((post.bounds.center - span, post.bounds.center + span, post.bounds.extents.x));
                        }
                }
            }
        }

        // 12-12 (QR, review round 9): Keep the face clear of the pier posts and hanging lanterns within five metres.
        bool BehindPost(Camera cam, Vector3 feet)
        {
            var mid = cam.WorldToScreenPoint(feet + Vector3.up * (Actor.BodySize.y * .65f));
            if (mid.z <= 0) return false;
            float pixels = cam.pixelHeight * .5f * cam.projectionMatrix.m11;
            float middle = Actor.BodySize.x * .38f / (cam.orthographic ? 1 : mid.z);
            foreach (var (foot, top, radius) in posts)
            {
                if ((feet - foot).sqrMagnitude > 25f) continue;
                var a = cam.WorldToScreenPoint(foot); var b = cam.WorldToScreenPoint(top);
                if (a.z <= 0 || b.z <= 0) continue;
                Vector2 line = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(mid - a, line) / Mathf.Max(1, line.sqrMagnitude));
                var at = Vector3.Lerp(a, b, t);
                if (at.z > mid.z + radius) continue;
                float clearance = pixels * (middle + radius / (cam.orthographic ? 1 : at.z));
                if (((Vector2)(mid - at)).sqrMagnitude < clearance * clearance) return true;
            }
            return false;
        }

        // 12-12 (QR, review round 9): Enter below .20 m/s, release above .45 or a .25 m slot move. Let the camera settle while stopped 建议
        Vector3 IdleGoal(Vector3 goal)
        {
            if (session.indoor) return goal;
            if (pickedSpot && (heroSpeed > .45f || (goal - idleAnchor).sqrMagnitude > .25f * .25f || !Actor.Fits(idleSpot)))
                pickedSpot = false;
            if (Time.time < nextPostCheck) return pickedSpot ? idleSpot : goal;
            if (!pickedSpot && (heroSpeed > .20f || Actor.Speed > .20f ||
                (Actor.transform.position - goal).sqrMagnitude > .25f * .25f)) return goal;
            // 12-12 (QR, review round 9): Sample at 10 Hz and defer seaward fallback if the dock camera is still swinging by over 2.6° 建议
            nextPostCheck = Time.time + .10f;
            if (posts == null) CachePosts();
            if (posts.Count == 0) return goal;
            var cam = Camera.main;
            if (!cam) return goal;
            var side = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
            bool steady = Vector3.Dot(side, lastCameraRight) > .999f;
            lastCameraRight = side;
            if (pickedSpot && !BehindPost(cam, idleSpot)) return idleSpot;
            pickedSpot = false;
            if (!BehindPost(cam, goal)) return goal;

            // 12-12 (QR, review round 9): Both piers run south. Try inland first, allowing another half width to clear a hanging lamp 建议
            if (side.z < 0) side = -side;
            float width = Mathf.Max(Actor.BodySize.x, Actor.BodySize.y);
            for (int i = 0; i < (steady ? 4 : 2); i++)
            {
                var spot = goal + (i < 2 ? side : -side) * (width * (i % 2 == 0 ? 1 : 1.5f));
                // 12-12 (QR, review round 9): Leave the hero 30 cm plus the pet's half-width, then check the adjusted feet 建议
                var away = spot - session.player.position;
                float space = .30f + Actor.BodySize.x * .5f;
                if (away == Vector3.zero) continue;
                if (away.sqrMagnitude < space * space) spot = session.player.position + away.normalized * space;
                if (!Actor.Fits(spot) || BehindPost(cam, spot)) continue;
                idleAnchor = goal; idleSpot = spot; pickedSpot = true;
                return idleSpot;
            }
            return goal;
        }

        void Update()
        {
            if (!session || !session.player) return;
            var party = session.S.party;
            if (dirty || Time.time >= nextBind || (party.Count > 0 && (!Actor || Actor.Uid != party[0])) ||
                (Actor && party.Count == 0)) Sync();
            if (!Actor) { EndRest(); return; }
            var hero = session.player.position;
            float dt = Mathf.Min(.06f, Time.deltaTime);
            // TownArea supplies the accepted walking speed while the rest of the world is paused.
            if (session.Area is TownArea town && town.DirectingLead) { lastHero = hero; return; }
            if (session.Clock.Paused || session.Battle != null || dt <= 0) { lastHero = hero; Actor.Stop(dt); return; }
            if (Actor.Caring && (hero - Actor.transform.position).sqrMagnitude <= 1.75f * 1.75f)
            {
                lastHero = hero; Actor.CareStep(hero, dt); return;
            }
            float displacement = Vector3.Distance(hero, lastHero);
            heroSpeed = Mathf.Lerp(heroSpeed, Mathf.Min(5, displacement / dt), 1 - Mathf.Exp(-12 * dt));
            if (RestingAt != null)
            {
                var pad = UnityEngine.InputSystem.Gamepad.current;
                if (!mover.Acting || Player.PlayerMover.Stick != Vector2.zero || (pad != null && pad.leftStick.ReadValue() != Vector2.zero)) EndRest();
                else { RestAtBed(hero, dt); lastHero = session.player.position; return; }
            }
            // 12-12 (QR, review round 9): Resolve the standing spot before walking, preserving SafeNear for ordinary travel.
            var goal = IdleGoal(Actor.SafeNear(Slot(), hero));
            float gap = Vector3.Distance(Actor.transform.position, goal);
            if (gap > 8 || displacement > 5 || stuck > 1.9f) { Actor.Warp(goal); stuck = 0; }
            else
            {
                // 12-12 (QR, review round 9): Clear the upright at up to 2.8 m/s with the existing damped feet and collision checks 建议
                Actor.Walk(goal, Mathf.Clamp(.48f + heroSpeed * 1.13f + gap * .92f, pickedSpot ? 2.8f : .6f, 4.4f), dt);
                stuck = gap > 1.45f && Actor.Speed < .24f ? stuck + dt : 0;
            }
            lastHero = hero;
            if (session.Area is ExpeditionArea ex && Time.time >= nextScan)
            {
                nextScan = Time.time + .23f;
                var mark = ex.CompanionInterest(hero, 4.5f, out interestAt);
                if (mark != null && (mark != signal || Time.time >= signalAt))
                {
                    Actor.Mark(mark, mark == "!" ? PropFx.Gold : PropFx.Cream, 1.3f);
                    signalAt = Time.time + 4.2f;
                }
                if (mark != null) lookUntil = Time.time + .28f;
                signal = mark;
            }
            // 12-12 (QR, review round 9): Let the actor schedule quiet gestures around expedition signals.
            if (lookUntil > Time.time && signal != null)
            {
                // 12-13 (QW, owner feedback): Keep looking at the expedition signal during travel. 建议
                if (Actor.Speed < .8f) Actor.Look(interestAt, dt); else Actor.Attend(interestAt);
            }
        }
        void OnDestroy()
        {
            // 12-13 (QW, owner feedback): Release the action listener with the follower.
            if (session) session.ItemGained -= NoticePickup;
            if (session) session.Changed -= Dirty;
            if (Actor) Destroy(Actor.gameObject);
        }
    }

    public class HomePetRoamer : MonoBehaviour
    {
        sealed class Resident
        {
            public CompanionActor actor;
            public Vector3 den, seat, work, field, goal;
            public float choose, greetAt, nextFx;
            public int mode = -1;
        }

        // Use precisely the same daily/favourite-food rules as the panel without ever probing the live save.
        // Encode lazily only when someone is in reach; at most one decode per candidate per Changed revision.
        sealed class MemoryStorage : ISaveStorage
        {
            readonly Dictionary<string, string> data = new Dictionary<string, string>();
            public string Get(string k) => data.TryGetValue(k, out var s) ? s : null;
            public void Set(string k, string v) => data[k] = v;
            public void Remove(string k) => data.Remove(k);
        }
        static HomePetRoamer active;
        readonly Dictionary<string, Resident> residents = new Dictionary<string, Resident>();
        readonly Dictionary<string, (string verb, string food)> care = new Dictionary<string, (string, string)>();
        readonly List<string> remove = new List<string>();
        readonly SaveStore probe = new SaveStore(new MemoryStorage());
        GameSession session;
        HomeArea home;
        LeadPetFollower lead;
        bool dirty, encoded;
        int day;
        float syncAt;

        public void Init(HomeArea area, GameSession g)
        {
            active = this; home = area; session = g; lead = g.GetComponent<LeadPetFollower>();
            session.Changed += Invalidate; Invalidate(); Sync();
        }
        void Invalidate() { dirty = true; encoded = false; care.Clear(); }
        void OnDestroy()
        {
            if (active == this) active = null;
            if (session) session.Changed -= Invalidate;
        }
        static Vector3 W(float x, float y) => HomeIslandLayout.TileToWorld(x, y);
        Resident Spawn(PetInstance pet, int index)
        {
            float a = index * 2.39996f + .6f;
            var layout = home.Layout; var field = layout.FarmRect;
            var fire = W(layout.Campfire.x, layout.Campfire.y);
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var work = W(field.x + index % Mathf.Max(1, field.w), field.y + field.h);
            var start = session.player.position;
            var actor = CompanionActor.Make(session, home.transform, pet, start);
            var r = new Resident { actor = actor };
            r.den = actor.SafeNear(fire + dir * (2.9f + index % 3 * .48f), start);
            r.seat = actor.SafeNear(fire + dir * (1.23f + index / 8 * .54f), r.den);
            r.work = actor.SafeNear(work, r.den);
            r.field = W(field.x + index % Mathf.Max(1, field.w), field.y + field.h - 1);
            int clock = session.S.clock % 1440;
            actor.Warp(clock >= 1140 || clock < 330 ? r.seat : pet.job == true ? r.work : r.den);
            return r;
        }
        void Sync()
        {
            dirty = false; day = session.S.day; syncAt = Time.time + .6f;
            remove.Clear();
            foreach (var kv in residents)
                if (session.S.Pet(kv.Key) == null || session.S.party.Contains(kv.Key)) remove.Add(kv.Key);
            foreach (var id in remove)
            {
                residents[id].actor.gameObject.SetActive(false); Destroy(residents[id].actor.gameObject); residents.Remove(id);
            }
            int i = 0;
            foreach (var p in session.S.pets)
            {
                if (!session.S.party.Contains(p.uid))
                {
                    if (!residents.TryGetValue(p.uid, out var r)) residents[p.uid] = Spawn(p, i);
                    else r.actor.Bind(p);
                }
                i++;
            }
        }
        void Update()
        {
            if (!session || !session.player) return;
            if (day != session.S.day) Invalidate();
            if (dirty || Time.time >= syncAt) Sync();
            if (session.Battle != null || session.Clock.Paused) return;
            float dt = Mathf.Min(.06f, Time.deltaTime);
            var hero = session.player.position; int clock = session.S.clock % 1440;
            bool night = clock >= 19 * 60 || clock < 330;
            foreach (var r in residents.Values)
            {
                var a = r.actor;
                float dist = Vector3.Distance(hero, a.transform.position);
                if (a.Caring && dist <= 1.75f) { a.CareStep(hero, dt); continue; }
                int mode = night ? 2 : a.Pet.job == true ? 1 : 0;
                if (mode != r.mode)
                {
                    a.Sleep(false); r.choose = r.nextFx = 0; r.mode = mode;
                    r.goal = mode == 2 ? r.seat : mode == 1 ? r.work : r.den;
                }
                if (mode == 0)
                {
                    if (a.Pet.affection >= 40 && dist < 3.6f && Time.time >= r.greetAt)
                    {
                        var away = Vector3.ProjectOnPlane(a.transform.position - hero, Vector3.up).normalized;
                        r.goal = a.SafeNear(hero + away * .81f, r.den);
                        r.choose = Time.time + 2.4f;
                        if (dist < 1.32f) { a.Gesture("hop"); a.Mark("♪", PropFx.Cream, 1.2f); r.greetAt = Time.time + 13; }
                    }
                    else if (Time.time >= r.choose)
                    {
                        var d = Random.insideUnitCircle * 2.55f;
                        r.goal = a.SafeNear(r.den + new Vector3(d.x, 0, d.y), r.den);
                        r.choose = Time.time + Random.Range(3.0f, 6.2f);
                    }
                    a.Walk(r.goal, a.Pet.affection >= 40 && dist < 3.6f ? 1.6f : .68f, dt);
                    if (a.Speed < .16f && dist < 1.6f) a.Face(hero, dt);
                }
                else
                {
                    a.Walk(r.goal, .84f, dt);
                    if ((r.goal - a.transform.position).sqrMagnitude > .16f) continue;
                    if (mode == 2) { a.Face(W(home.Layout.Campfire.x, home.Layout.Campfire.y), dt, 3); if (Time.time > r.nextFx) a.Sleep(true); }
                    else
                    {
                        a.Face(r.field, dt, 5);
                        // Check the crop just before working. A nearby tool still wins the gaze.
                        if (Time.time < r.nextFx)
                        {
                            if (r.nextFx - Time.time < .45f) a.Attend(r.field + Vector3.up * .16f);
                            continue;
                        }
                        a.Gesture(Random.value < .72f ? "work" : "hop", 1.35f);
                        bool wet = Random.value < .5f;
                        PropFx.Bits(a.transform.position + a.transform.forward * .31f + Vector3.up * .24f,
                            wet ? "drop" : "leaf", wet ? PropFx.Blue : PropFx.Green, PropFx.Cream, 6, .57f, .32f, .06f, .72f);
                        r.nextFx = Time.time + Random.Range(3.2f, 5.5f);
                    }
                }
            }
        }

        (string verb, string food) Offer(string uid)
        {
            if (day != session.S.day) { Invalidate(); day = session.S.day; }
            if (care.TryGetValue(uid, out var v)) return v;
            v = default;
            if (!encoded) encoded = probe.Save(session.S);
            var copy = encoded ? probe.Load(() => null).state : null;
            if (copy != null && copy.Pet(uid) != null)
            {
                if (PetCare.PetPet(copy, uid).ok) v = ("摸摸", null);
                else
                {
                    // Iterate the LIVE bag read-only: the dry run can remove a stack from the COPY.
                    foreach (var stack in session.S.inventory)
                        if (stack.count > 0 && GameData.Item(stack.id)?.food != null && PetCare.Feed(copy, uid, stack.id).ok)
                        { v = ("喂食", stack.id); break; }
                }
            }
            care[uid] = v; return v;
        }

        public static Spot NearestInteractable(Vector3 heroPos, float range)
        {
            var r = active;
            if (!r || GameSession.I != r.session || r.session.Area != r.home || r.session.Battle != null) return null;
            CompanionActor best = null; float bd = range * range; string verb = null, food = null;
            void Test(CompanionActor a)
            {
                if (!a || r.session.S.Pet(a.Uid) == null) return;
                var d = a.transform.position - heroPos; float ds = d.x * d.x + d.z * d.z;
                if (ds > bd) return;
                var offer = r.Offer(a.Uid); if (offer.verb == null) return;
                best = a; bd = ds; verb = offer.verb; food = offer.food;
            }
            foreach (var kv in r.residents) if (!r.session.S.party.Contains(kv.Key)) Test(kv.Value.actor);
            if (r.lead && r.lead.Actor && r.session.S.party.Count > 0 && r.lead.Actor.Uid == r.session.S.party[0]) Test(r.lead.Actor);
            return best ? new Spot { kind = "companion", key = best.Uid, verb = verb,
                label = PetMath.DisplayName(best.Pet) + " · " + verb, pos = best.transform.position, data = food } : null;
        }

        public static bool Interact(Spot s)
        {
            var r = active; if (!r || !r.session.player) return false;
            var now = NearestInteractable(r.session.player.position, 1.52f);
            if (now == null || now.key != s.key || now.verb != s.verb) return false;
            return now.verb == "摸摸" ? r.session.PetPet(now.key) : r.session.Feed(now.key, (string)now.data);
        }
        public static void Celebrate(string uid, bool feeding = false)
        {
            var r = active; if (!r || r.session != GameSession.I) return;
            if (r.home && r.home.TracksCare) return;
            if (r.residents.TryGetValue(uid, out var a)) { a.actor.RespondToCare(feeding); a.nextFx = Time.time + 1.5f; }
            else if (r.lead && r.lead.Actor && r.lead.Actor.Uid == uid) r.lead.Actor.RespondToCare(feeding);
        }
    }
}
