using System.Collections.Generic;
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    // Feet, pose pivot and imported rig are separate. Procedural posing never accumulates on the clip or moves the feet.
    public class CompanionActor : MonoBehaviour
    {
        public string Uid { get; private set; }
        public PetInstance Pet { get; private set; }
        public float Speed { get; private set; }
        // 12-12 (QR, review round 9): Measure the standing coat once, before gestures or a turn change its bounds.
        internal Vector2 BodySize { get; private set; }
        GameSession session;
        Transform pose, head, earL, earR;
        GameObject skin;
        WorldTag bubble;
        Animator anim;
        Blink eyes;
        bool speedParam, asleep, bonesOffset, evolved, human;
        Quaternion headRot, leftRot, rightRot;
        string species, gesture;
        float height, phase, gestureAge, gestureTime, interest, roll, pitch, hop, breathing, bubbleUntil;
        // 12-06 (质感大修, owner: "宠物动作也很僵硬"): body language on top of the clips
        float lastYaw, lastSpeed, turnLean, surge, spring, springV, wasMoving, glance, glanceTo, nextGlance, twitch, twitchSide, nextTwitch;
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
            RestoreBones();
            if (skin) { skin.SetActive(false); Destroy(skin); }
            Uid = p.uid; species = p.species; evolved = e; human = h;
            height = h ? 1.04f : (species is "starbear" or "shark" ? .71f : .59f) * (e ? 1.22f : 1);
            pose.localPosition = Vector3.zero; pose.localRotation = Quaternion.identity; pose.localScale = Vector3.one;
            skin = ModelLibrary.Place(SkinKey(species, e, h), pose, transform.position, height, true, 0);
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
            head = earL = earR = null;
            if (anim && anim.isHuman) head = anim.GetBoneTransform(HumanBodyBones.Head);
            foreach (var t in skin.GetComponentsInChildren<Transform>())
            {
                var name = t.name.ToLowerInvariant();
                if (!head && (name == "head" || name.EndsWith(":head"))) head = t;
                if (!name.StartsWith("ear") && !name.Contains("_ear")) continue;
                if (!earL && (name.Contains("left") || name.EndsWith("l"))) earL = t;
                if (!earR && (name.Contains("right") || name.EndsWith("r"))) earR = t;
            }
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
            Speed = Mathf.Lerp(Speed, step.magnitude / Mathf.Max(.001f, dt), 1 - Mathf.Exp(-14 * dt));
            if (step.sqrMagnitude > .000003f) Face(here + step.normalized, dt, 12);
            if (step.sqrMagnitude > .00001f && asleep) Sleep(false);
        }

        public void Stop(float dt) => Walk(transform.position, 0, dt);

        public bool Asleep => asleep;
        public void Sleep(bool on)
        {
            if (asleep == on) return;
            asleep = on;
            if (eyes) eyes.Hold = on;
            gesture = null;
            if (on) { PetClips.Play(anim, "sleep", .32f); Mark("zZ", new Color(.83f, .88f, 1), 10000); }
            else { MoveClip(); Mark(null, Color.white, 0); }
        }
        void MoveClip()
        {
            if (anim && anim.runtimeAnimatorController && anim.HasState(0, Animator.StringToHash("Move")))
                anim.CrossFadeInFixedTime("Move", .20f, 0);
        }
        public void Mark(string s, Color c, float seconds)
        {
            bubble.SetMood(s, c); bubbleUntil = Time.time + seconds;
        }
        public void Look(Vector3 target, float dt)
        {
            Interest(); Face(target, dt, 5);
        }
        public void Interest() => interest = 1;

        public void Gesture(string act, float seconds = 1.1f)
        {
            if (gesture == "love" && gestureAge < gestureTime && act != "love") return;
            Sleep(false); gesture = act; gestureAge = 0; gestureTime = seconds;
            if (act is "sniff" or "work") PetClips.Play(anim, "eat", .18f);
            else if (act is "hop" or "love") PetClips.Play(anim, "happy", .15f);
        }
        public void Love()
        {
            Gesture("love", 1.12f); Mark("♪", new Color(1, .62f, .71f), 1.25f);
            PropFx.Bits(transform.position + Vector3.up * height, "heart", new Color(1, .38f, .52f),
                new Color(1, .72f, .77f), 10, .61f, -.025f, .13f, 1.06f, .10f);
        }

        void RestoreBones()
        {
            if (!bonesOffset) return;
            if (head) head.localRotation = headRot;
            if (earL) earL.localRotation = leftRot;
            if (earR) earR.localRotation = rightRot;
            bonesOffset = false;
        }
        void Update() => RestoreBones();
        void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            if (!session || session.Battle != null) { if (anim) anim.speed = 1; return; }
            if (bubbleUntil > 0 && Time.time >= bubbleUntil) { bubble.SetMood(null, Color.white); bubbleUntil = 0; }
            phase += dt * (asleep ? 2.2f : Speed > .12f ? 7 + Speed * 2 : 2.8f);
            interest = Mathf.MoveTowards(interest, 0, dt * 1.4f);
            float k = 1 - Mathf.Exp(-11 * dt);
            float lean = 0, tilt = 0, lift = 0;
            if (gesture != null)
            {
                gestureAge += dt;
                float u = Mathf.Clamp01(gestureAge / gestureTime), bell = Mathf.Sin(Mathf.PI * u);
                if (gesture is "sniff" or "work") lean = bell * (10 + 3 * Mathf.Sin(u * 13));
                else if (gesture == "tilt") tilt = bell * 11;
                else lift = .15f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - .08f) / .52f));
                if (u >= 1) { gesture = null; MoveClip(); }
            }
            if (speedParam)
            {
                var (param, rate) = PetClips.Stride(human ? "human" : species, Speed, height);
                anim.SetFloat("Speed", param, .12f, dt);
                if (gesture == null && !asleep) anim.speed = rate;   // feet keep pace with the ground (gestures play at 1)
            }
            breathing = Mathf.Lerp(breathing, asleep ? 1 : 0, k * .65f);
            // 12-06: lean into turns, tip forward speeding up and back braking, a springy squash on start and stop
            float yawNow = transform.eulerAngles.y, moving01 = Mathf.Clamp01(Speed / 1.2f);
            float yawRate = Mathf.DeltaAngle(lastYaw, yawNow) / Mathf.Max(dt, 1e-4f); lastYaw = yawNow;
            float accel = (Speed - lastSpeed) / Mathf.Max(dt, 1e-4f); lastSpeed = Speed;
            turnLean = Mathf.Lerp(turnLean, Mathf.Clamp(-yawRate * .035f, -9, 9) * moving01, k);   // 建议
            surge = Mathf.Lerp(surge, asleep ? 0 : Mathf.Clamp(accel * .9f, -7, 7), 1 - Mathf.Exp(-8 * dt));   // 建议
            float movingNow = Speed > .25f ? 1 : 0;
            springV += (movingNow - wasMoving) * 2.6f; wasMoving = movingNow;
            float sub = dt * .5f;
            for (int s = 0; s < 2; s++) { springV += (-160 * spring - 13 * springV) * sub; spring += springV * sub; }
            float sq = Mathf.Clamp(spring * .16f, -.05f, .05f);
            // idle: now and then a glance round, often at the hero when near; an ear flicks every few seconds
            bool idle = Speed < .1f && gesture == null && !asleep;
            if (idle && Time.time >= nextGlance)
            {
                glanceTo = Random.Range(-38f, 38f);
                if (session.player && Random.value < .5f)
                {
                    var toHero = session.player.position - transform.position; toHero.y = 0;
                    if (toHero.sqrMagnitude < 9 && toHero.sqrMagnitude > .01f)
                        glanceTo = Mathf.Clamp(Vector3.SignedAngle(transform.forward, toHero, Vector3.up), -45, 45);
                }
                nextGlance = Time.time + Random.Range(2.2f, 5.5f);   // 建议
            }
            if (!idle) { glanceTo = 0; nextGlance = Mathf.Max(nextGlance, Time.time + 1.2f); }
            glance = Mathf.Lerp(glance, glanceTo, 1 - Mathf.Exp(-6 * dt));
            if (!asleep && Time.time >= nextTwitch) { twitch = 1; twitchSide = Random.value < .5f ? -1 : 1; nextTwitch = Time.time + Random.Range(3.5f, 8f); }
            twitch = Mathf.MoveTowards(twitch, 0, dt * 7);
            pitch = Mathf.Lerp(pitch, lean - interest * 5 + breathing * 9 + surge, k);
            roll = Mathf.Lerp(roll, tilt + breathing * 6 + turnLean, k);
            hop = Mathf.Lerp(hop, lift, k);
            float breath = Mathf.Sin(phase) * (.006f + .012f * breathing);
            pose.localPosition = Vector3.up * (hop + (anim ? 0 : .035f * Mathf.Abs(Mathf.Sin(phase)) * Mathf.Min(1, Speed)));
            pose.localScale = new Vector3(1 - breath * .4f + sq * .5f, 1 + breath - breathing * .15f - sq, 1 - breath * .4f + sq * .5f);
            pose.localRotation = Quaternion.Euler(pitch * (head ? .6f : 1), 0, roll);
            if (head)
            {
                headRot = head.localRotation; head.localRotation *= Quaternion.Euler(pitch * .46f, 0, roll * .35f);
                // the glance turns round the world's up axis, whatever way the Tripo rig's head bone is set up
                if (Mathf.Abs(glance) > .05f) head.rotation = Quaternion.AngleAxis(glance, Vector3.up) * head.rotation;
            }
            float flickL = twitchSide < 0 ? twitch : 0, flickR = twitchSide > 0 ? twitch : 0;
            if (earL) { leftRot = earL.localRotation; earL.localRotation *= Quaternion.Euler(-interest * 12 - flickL * 16, 0, -interest * 6 - flickL * 8); }
            if (earR) { rightRot = earR.localRotation; earR.localRotation *= Quaternion.Euler(-interest * 12 - flickR * 16, 0, interest * 6 + flickR * 8); }
            bonesOffset = true;
        }
    }

    [DefaultExecutionOrder(40)]
    public class LeadPetFollower : MonoBehaviour
    {
        public CompanionActor Actor { get; private set; }
        GameSession session;
        Player.PlayerMover mover;
        Vector3 lastHero, interestAt;
        float nextBind, idleAt, nextScan, stuck, lookUntil, signalAt, heroSpeed;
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
            Sync();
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
                // Deliberately not a child of the hero's hand/model or its animated scale.
                Actor = CompanionActor.Make(session, session.Area.transform, p, session.player.position);
                Actor.Warp(Actor.SafeNear(Slot(), session.player.position));
                idleAt = Time.time + 2.4f;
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

        // 12-12 (QR, review round 9): Test the middle 50% of the coat against foreground segments within 5 m in screen pixels 建议
        bool BehindPost(Camera cam, Vector3 feet)
        {
            var mid = cam.WorldToScreenPoint(feet + Vector3.up * (Actor.BodySize.y * .5f));
            if (mid.z <= 0) return false;
            float pixels = cam.pixelHeight * .5f * cam.projectionMatrix.m11;
            float middle = Actor.BodySize.x * .25f / (cam.orthographic ? 1 : mid.z);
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
            if (pickedSpot) return idleSpot;
            if (heroSpeed > .20f || Actor.Speed > .20f || Time.time < nextPostCheck ||
                (Actor.transform.position - goal).sqrMagnitude > .25f * .25f) return goal;
            // 12-12 (QR, review round 9): Sample at 10 Hz and defer seaward fallback if the dock camera is still swinging by over 2.6° 建议
            nextPostCheck = Time.time + .10f;
            if (posts == null) CachePosts();
            if (posts.Count == 0) return goal;
            var cam = Camera.main;
            if (!cam) return goal;
            var side = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
            bool steady = Vector3.Dot(side, lastCameraRight) > .999f;
            lastCameraRight = side;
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
            if (session.Clock.Paused || session.Battle != null || dt <= 0) { lastHero = hero; Actor.Stop(dt); return; }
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
            if (lookUntil > Time.time && signal != null)
            {
                if (Actor.Speed < .8f) Actor.Look(interestAt, dt); else Actor.Interest();
            }
            else if (Actor.Speed < .19f && Time.time > idleAt)
            {
                int i = Random.Range(0, 3);
                Actor.Gesture(i == 0 ? "tilt" : i == 1 ? "sniff" : "hop");
                if (i == 0) { signal = "♪"; interestAt = hero; lookUntil = Time.time + 1.15f; }
                idleAt = Time.time + Random.Range(3.2f, 6.1f);
            }
        }
        void OnDestroy()
        {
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
                        if (Time.time < r.nextFx) continue;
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
        public static void Celebrate(string uid)
        {
            var r = active; if (!r || r.session != GameSession.I) return;
            if (r.residents.TryGetValue(uid, out var a)) { a.actor.Love(); a.nextFx = Time.time + 1.5f; }
            else if (r.lead && r.lead.Actor && r.lead.Actor.Uid == uid) r.lead.Actor.Love();
        }
    }
}
