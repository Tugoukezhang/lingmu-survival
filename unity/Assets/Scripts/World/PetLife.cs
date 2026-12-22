// 12-12 (QR, review round 9): Shared visual offsets for free pets. Leave controller states, feet and movement to their owners.
using UnityEngine;
using Lingmu.Game;

namespace Lingmu.World
{
    // 12-12 (QR, review round 9): Read the pose after SpringBones, before GroundContact and ContactShadow. 建议
    [DefaultExecutionOrder(60)]
    public sealed class PetLife : MonoBehaviour
    {
        // 12-13 (QW, owner feedback): Restore only joints touched by a gaze, step or flick.
        struct Bone
        {
            public Transform joint;
            Quaternion original;
            bool applied;
            // 12-13 (QW, owner feedback): Cache the animated joint origin too, so the next frame cannot accumulate a turning step.
            Vector3 origin;

            public void Turn(Quaternion delta)
            {
                original = joint.localRotation;
                origin = joint.localPosition;
                joint.rotation = delta * joint.rotation;
                applied = true;
            }

            // 12-13 (QW, owner feedback): Lift the whole weighted limb without changing its knee flexion or saving a pivot twice.
            public void Lift(float up)
            {
                if (!joint || up <= 0) return;
                if (!applied)
                {
                    original = joint.localRotation;
                    origin = joint.localPosition;
                    applied = true;
                }
                joint.position += Vector3.up * up;
            }

            public void Restore()
            {
                // 12-13 (QW, owner feedback): Restore before the next Animator sample, including culled and disabled poses.
                if (applied && joint)
                {
                    joint.localPosition = origin;
                    joint.localRotation = original;
                }
                applied = false;
            }
        }

        // 12-12 (QR, review round 9): Separate visual randomness from wild AI, encounters and the yard's travel choices.
        Core.Mulberry32 random;
        Transform facing;
        Bone head, left, right, tail;
        Animator preview;
        Vector3 previewScale;
        bool shortTail, watch, flickLeft, moving, running;
        float phase, tempo, swing, calm, attention, yaw, nod, tilt, wag, flick;
        // 12-13 (QW, owner feedback): One visual choice at a time, independent of game randomness.
        float glance, nextLook, lookTime, pulse = float.PositiveInfinity;
        float swish, swivel, lastYaw, turnPhase;
        bool onTwo;
        Bone stepL, stepR;
        // 12-13 (QW, owner feedback): Only living field pets are potential glance targets. Search on a gesture, never every frame. 建议
        static readonly System.Collections.Generic.List<PetLife> nearby = new(8);
        PetLife friend;
        Bone backL, backR, armL, armR;
        float height, gazePitch, lead, trail, settle, cock, brakeNod;
        // 12-13 (QW, owner feedback): The shark has a shorter support phase. The other five rigs share the same centre.
        float midStep, runContact;
        int previous = -1;
        bool ambient;
        static readonly int listenId = Animator.StringToHash("listen"), stretchId = Animator.StringToHash("stretch");
        internal float Bank => -4 * swivel;
        internal bool Occupied => ambient || lookTime > 0 || swish > 0;
        // 12-13 (QW, owner feedback): A skin swap keeps the P rig. Never infer secondary joints from the evolved model's suffix. 建议
        internal static string BaseRig(string species)
        {
            if (species.EndsWith("_evolved", System.StringComparison.Ordinal)) return species.Substring(0, species.Length - "_evolved".Length);
            if (species.EndsWith("_evo", System.StringComparison.Ordinal)) return species.Substring(0, species.Length - "_evo".Length);
            return species.EndsWith("2", System.StringComparison.Ordinal) ? species.Substring(0, species.Length - 1) : species;
        }
        Animator animator;
        SpringBones springs;
        int sampled;
        static readonly int MoveId = Animator.StringToHash("Move");
        internal bool HasHead => head.joint;
        internal Transform HeadJoint => head.joint;
        internal float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.Next());

        // 12-13 (QX-C, pet motion): Resolve hashes once. Read the incoming state during crossfades so a flinch does not miss its peak.
        static readonly int Lounge = Animator.StringToHash("tin_lounge"), Tuck = Animator.StringToHash("tin_tuck"),
            Pop = Animator.StringToHash("tin_pop"), Wobble = Animator.StringToHash("tin_wobble"),
            Light = Animator.StringToHash("hit_light"), Heavy = Animator.StringToHash("hit_heavy"),
            Hit = Animator.StringToHash("hit"), Strike = Animator.StringToHash("hit_to_body_01"),
            Surprise = Animator.StringToHash("startle"), Joy = Animator.StringToHash("idle_happy");
        internal bool OnRim { get; private set; }
        Blink blink;
        Texture2D closedEyes;
        Renderer[] surfaces;
        Material[][] normal;
        readonly System.Collections.Generic.Dictionary<string, Material[][]> faces = new();
        string shown, requested;
        float release;
        bool resumeBlink;
        internal bool EnjoyingCare;

        static readonly int FurPress = Shader.PropertyToID("_FurPress");
        Renderer coat;
        MaterialPropertyBlock pressBlock;
        Vector3 pressLocal;
        float pressure, pressedAt;
        bool ownsBlock;

        // CharacterLife resolves the palm after this pet's late bone pass.
        // Apply contact immediately and leave the relaxing print on the moving head.
        internal void PressFur(Vector3 palmWorld, float force)
        {
            if (!isActiveAndEnabled || !head.joint || force <= 0) return;
            if (pressBlock == null)
            {
                pressBlock = new MaterialPropertyBlock();
                // ModelLibrary appends far after near. The smooth shark has no shell slots.
                var near = GetComponentInChildren<SkinnedMeshRenderer>(true);
                var slots = near ? near.sharedMaterials : null;
                if (slots != null && slots.Length > 1 && slots[1] && slots[1].HasProperty(FurPress)) coat = near;
            }
            if (!coat) return;
            pressLocal = head.joint.InverseTransformPoint(palmWorld);
            pressedAt = Time.time;
            if (pressure <= 0)
            {
                coat.GetPropertyBlock(pressBlock);
                ownsBlock = pressBlock.isEmpty;
            }
            pressure = Mathf.Clamp01(force);
            WritePress(palmWorld, pressure);
        }

        void WritePress(Vector3 point, float amount)
        {
            if (amount <= 0) pressure = 0;
            pressBlock.SetVector(FurPress, new Vector4(point.x, point.y, point.z, amount));
            coat.SetPropertyBlock(amount <= 0 && ownsBlock ? null : pressBlock);
        }

        // 12-13 (QX-C, pet motion): Use the same component for battle eyes without enrolling a parented pet in field gaze or breathing.
        internal static PetLife BindFace(GameObject model, Animator an)
        {
            var life = model.GetComponent<PetLife>() ?? model.AddComponent<PetLife>();
            life.animator = an;
            life.blink = model.GetComponent<Blink>();
            life.springs = model.GetComponent<SpringBones>();
            if (life.springs) life.springs.life = life;
            if (!life.closedEyes && ModelLibrary.Get) life.closedEyes = ModelLibrary.Get.Find(model.name)?.eyesClosed;
            return life;
        }

        // 12-13 (QX-C, pet motion): An explicit cue wins over the automatic state beat. A zero duration releases it immediately.
        public void Expression(string name, float seconds)
        {
            requested = seconds > 0 && (name is "squint" or "happy" or "startled") ? name : null;
            release = Time.time + seconds;
            ShowFace(requested);
        }

        // 12-13 (QX-C, pet motion): Allocate per expression on first use only. Keep fur layers and renderer property blocks intact.
        Material[][] Face(string key)
        {
            if (faces.TryGetValue(key, out var cached)) return cached;
            var tex = key == "blink" ? closedEyes : Resources.Load<Texture2D>("PetEyes/" + closedEyes.name.Replace("_eyes_closed", "") + "_" + key);
            if (!tex) return faces[key] = null;
            var set = new Material[normal.Length][];
            for (int i = 0; i < normal.Length; ++i)
            {
                if (normal[i] == null) continue;
                set[i] = new Material[normal[i].Length];
                for (int j = 0; j < set[i].Length; ++j)
                {
                    var m = normal[i][j];
                    if (!m || !m.HasProperty("_BaseMap")) { set[i][j] = m; continue; }
                    var copy = new Material(m);
                    copy.SetTexture("_BaseMap", tex);
                    // Custom expressions paint their own eyelids and catchlights, away from the resting iris.
                    if (key != "blink" && copy.HasProperty("_PaintedFace")) copy.SetFloat("_PaintedFace", 1);
                    set[i][j] = copy;
                }
            }
            return faces[key] = set;
        }

        // 12-13 (QX-C, pet motion): Suspend only the blink we own. Restoring open materials first prevents a closed frame sticking on expiry.
        void ShowFace(string key)
        {
            if (!closedEyes) return;
            if (blink && blink.Hold) key = null;
            if (key == shown) return;
            if (shown == null)
            {
                resumeBlink = blink && blink.enabled;
                if (resumeBlink) blink.enabled = false;
                if (surfaces == null)
                {
                    surfaces = GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    normal = new Material[surfaces.Length][];
                    for (int i = 0; i < surfaces.Length; ++i)
                        if (surfaces[i].name != "far") normal[i] = surfaces[i].sharedMaterials;
                }
            }
            var set = key == null ? null : Face(key);
            shown = set == null ? null : key;
            for (int i = 0; i < surfaces.Length; ++i)
                if (surfaces[i] && normal[i] != null) surfaces[i].sharedMaterials = (set ?? normal)[i];
            if (shown == null && resumeBlink && blink) blink.enabled = true;
        }

        // 12-13 (QX-C, pet motion): Follow scaled animation time through hit-stop. A sleepy blink lands on the chin dip. 建议
        void UpdateFace()
        {
            string cue = null;
            OnRim = false;
            if (animator && animator.isInitialized && animator.runtimeAnimatorController)
            {
                var state = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
                int id = state.shortNameHash;
                float t = state.normalizedTime;
                OnRim = id == Lounge || id == Tuck || id == Pop || id == Wobble;
                if (id == Lounge && Mathf.Repeat(t, 1) is >= .605f and < .705f) cue = "blink";
                else if ((id == Light || id == Heavy || id == Hit || id == Strike) && t < .49f) cue = "squint";
                else if (id == Surprise && t < .86f) cue = "startled";
                else if ((id == Pop && t > .23f && t < .76f) || (id == Joy && (springs ? springs.HappyEyes(t) : Mathf.Repeat(t, 1) < .65f))) cue = "happy";
                else if (springs) cue = springs.WildExpression;
            }
            if (EnjoyingCare && sampled == Time.frameCount) cue = "happy";
            ShowFace(Time.time < release && requested != null ? requested : cue);
        }

        // 12-13 (QX-C, pet motion): Dispose only the material instances created by this pet, never shared project materials.
        void OnDestroy()
        {
            foreach (var set in faces.Values)
                if (set != null)
                    for (int i = 0; i < set.Length; ++i)
                        if (set[i] != null)
                            for (int j = 0; j < set[i].Length; ++j)
                                if (set[i][j] != normal[i][j]) Destroy(set[i][j]);
        }

        // 12-12 (QR, review round 9): Share the skinned roots with SpringBones without adding idle animation to arena pets. 建议
        internal static (string skull, string l, string r, string brush) Joints(string species) => species switch
        {
            // 12-13 (QW, owner feedback): The second fox tuft has a small but real skin cluster. 建议
            "fox" => ("Head_1", "bone_19", "bone_20", "bone_1"),
            "pup" => ("Head_1", "bone_18", "bone_21", "bone_29"),
            "shadecat" => ("bone_7", "bone_12", "bone_17", "bone_34"),
            "acorn" => ("Head", "Ear1.L", "Ear1.R", "Tail1"),
            "shark" => ("Head", null, null, "CloudFin"),
            "starbear" => ("Head", "CloudEar0", "CloudEar1", null),
            _ => ("Head", null, null, null)
        };

        // 12-12 (QR, review round 9): Bind the same head, ears and tail as before, once per skin.
        // 12-13 (QW, owner feedback): Measure pivot lifts and gaze targets in the visible pet's own scale. 建议
        internal static PetLife Add(GameObject model, string species, Transform owner, float height = 1)
        {
            // 12-13 (QX-C, pet motion): Cache Blink for field companions and previews just as for arena models.
            var life = BindFace(model, model.GetComponentInChildren<Animator>());
            // 12-13 (QW, owner feedback): Preview keys can still carry the appearance suffix.
            species = BaseRig(species);
            life.facing = owner ? owner : model.transform;
            life.random = new Core.Mulberry32(model.GetInstanceID());
            // 12-13 (QW, owner feedback): Cache turning paws at spawn. The two upright pets step with their hind legs.
            life.lastYaw = life.facing.eulerAngles.y;
            // 12-13 (QW, owner feedback): Resolve a nested Animator once and keep all procedural offsets in its late pass.
            life.height = height;
            if (owner && life.isActiveAndEnabled) nearby.Add(life);
            life.onTwo = species is "shark" or "starbear";
            // 12-13 (QW, owner feedback): Contact half-widths from the measured stance windows in qwa2_motion.py. 建议
            life.midStep = species == "shark" ? .22f : .255f;
            life.runContact = species switch { "fox" => .095f, "pup" => .091f, "shark" => .09f, _ => .083f };
            var (frontL, frontR) = life.onTwo ? ("Left_UpperLeg", "Right_UpperLeg") : PetClips.Forelegs(species);
            // 12-13 (QW, owner feedback): The fox and shadecat have one numbered hip each. Pair the rear step with the opposite shoulder. 建议
            var (hindL, hindR) = species switch
            {
                "fox" => ("0_Left_Limb_0", "bone_6"),
                "pup" => ("1_Left_Limb_0", "1_Right_Limb_0"),
                "acorn" => ("Thigh.L", "Thigh.R"),
                "shadecat" => ("bone_35", "0_Left_Limb_0"),
                _ => ((string)null, (string)null)
            };
            var (skull, l, r, brush) = Joints(species);
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                var name = t.name;
                if (name.EndsWith(skull, System.StringComparison.Ordinal)) life.head.joint = t;
                else if (name == l) life.left.joint = t;
                else if (name == r) life.right.joint = t;
                else if (name == brush) life.tail.joint = t;
                else if (life.onTwo && name.EndsWith("Left_UpperArm", System.StringComparison.Ordinal)) life.armL.joint = t;
                else if (life.onTwo && name.EndsWith("Right_UpperArm", System.StringComparison.Ordinal)) life.armR.joint = t;
                // 12-13 (QW, owner feedback): Some importers strip the Tripo prefix.
                else if (frontL != null && name.EndsWith(frontL, System.StringComparison.Ordinal)) life.stepL.joint = t;
                else if (frontR != null && name.EndsWith(frontR, System.StringComparison.Ordinal)) life.stepR.joint = t;
                // 12-13 (QW, owner feedback): Only cache the named leg roots, never a tail or head helper.
                else if (hindL != null && name.EndsWith(hindL, System.StringComparison.Ordinal)) life.backL.joint = t;
                else if (hindR != null && name.EndsWith(hindR, System.StringComparison.Ordinal)) life.backR.joint = t;
            }
            // 12-12 (QR, review round 9): A slow heavy brush for the cat, a quicker wave for the pup. Stagger the first idle. 建议
            life.shortTail = species == "acorn";
            // 12-13 (QW, owner feedback): Match one breath to the body take and retain the randomized first phase. 建议
            float seconds = species switch { "pup" => 2.7f, "acorn" => 3.25f, "shark" => 2.8f,
                "starbear" => 3.4f, "shadecat" => 3.1f, _ => 3f };
            life.tempo = 2 * Mathf.PI / seconds;
            life.swing = species switch { "pup" => 7f, "acorn" => 6f, "shadecat" => 3.5f, _ => 5f };
            life.phase = life.Range(0, 2 * Mathf.PI);
            // 12-13 (QW, owner feedback): Stagger the first gesture even on pets spawned together. 建议
            life.nextLook = life.Range(.65f, 1.9f);
            if (!owner)
            {
                life.preview = model.GetComponentInChildren<Animator>();
                life.previewScale = model.transform.localScale;
            }
            return life;
        }

        // 12-12 (QR, review round 9): Shape the body about its feet. Compress on intent, rebound once, settle on a real stop. 建议
        internal Vector3 Body(float dt, float speed, float curl, bool hurry, float stretch = 0)
        {
            bool step = hurry || speed > (moving ? PetClips.Stopped : .12f);
            // 12-13 (QW, owner feedback): Preserve a short stop wobble while suppressing chatter around zero speed. 建议
            if (step != moving || (hurry && !running))
            {
                settle = step ? 1 : Mathf.Clamp01(speed + (running ? 1 : .66f));
                pulse = 0;
            }
            moving = step; running = hurry;
            pulse += dt;
            // 12-13 (QW, owner feedback): Compress first, extend on push-off, then settle over two smaller lobes. 建议
            float u = pulse / (moving ? .26f : .41f);
            float squash = u < 1 ? settle * (moving ? .064f : .079f) * Mathf.Sin(u * 3 * Mathf.PI) * (1-u) * (1-u) : 0;
            phase += dt * Mathf.Lerp(tempo, 2f, curl * 10);
            // 12-13 (QW, owner feedback): The chest already carries the large inhale. Keep the outer scale restrained. 建议
            float breath = Mathf.Sin(phase) * Mathf.Lerp(.008f, .003f, speed);
            float width = 1 + .5f * squash - .35f * breath;
            return new Vector3(width, 1 + breath - curl - squash + stretch, width);
        }

        // 12-13 (QW, owner feedback): Pick another active pet in front of us without a scene query or a per-frame allocation. 建议
        PetLife Neighbour()
        {
            PetLife best = null;
            float distance = 3.2f * 3.2f;
            foreach (var other in nearby)
            {
                if (other == this || !other || !other.isActiveAndEnabled || !other.facing) continue;
                var d = other.facing.position - facing.position;
                if (d.sqrMagnitude >= distance || Vector3.Dot(facing.forward, d) < 0) continue;
                distance = d.sqrMagnitude;
                best = other;
            }
            return best;
        }

        // 12-13 (QW, owner feedback): Let an action or alert interrupt a listen or bow, without cancelling the incoming care clip. 建议
        bool Acting(bool interrupted)
        {
            if (!ambient || !animator || !animator.isInitialized) return false;
            int pose = (animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0)
                : animator.GetCurrentAnimatorStateInfo(0)).shortNameHash;
            ambient = pose == listenId || pose == stretchId;
            if (ambient && interrupted)
            {
                animator.CrossFadeInFixedTime(PetClips.MoveId, .10f, 0, 0);
                ambient = false;
            }
            return ambient;
        }

        // 12-13 (QW, owner feedback): Draw once from the remaining gestures. Keep the preview's manual speed and clip selection intact. 建议
        void ChooseIdle(Vector3 toward)
        {
            int count = preview || !animator ? 2 : 4;
            int pick = (int)(random.Next() * (previous < 0 ? count : count - 1));
            if (previous >= 0 && pick >= previous) pick++;
            previous = pick;
            nextLook = Range(1.35f, 1.95f);
            if (pick >= 2 && PetClips.Play(animator, pick == 2 ? "listen" : "stretch", .15f))
            {
                ambient = true;
                return;
            }
            if (pick == 1)
            {
                swish = flick = 1;
                flickLeft = !right.joint || (left.joint && random.Next() < .5);
                return;
            }
            friend = !preview && random.Next() < .55 ? Neighbour() : null;
            watch = friend || (toward.sqrMagnitude > .01f && toward.sqrMagnitude < 10);
            glance = Range(12, 26) * (random.Next() < .5 ? 1 : -1);
            lookTime = Range(.64f, 1.18f);
        }

        // 12-13 (QW, owner feedback): Smooth both gaze axes while the body catches up. Painted irises cannot be rotated independently. 建议
        internal void Aim(float dt, bool idle, Vector3 toward, float alert, float joy = 0, float pitch = 0, float roll = 0,
            bool authored = false, float lookAhead = 0)
        {
            sampled = Time.frameCount;
            float k = 1 - Mathf.Exp(-9 * dt);
            calm = Mathf.Lerp(calm, idle ? 1 : 0, k);
            attention = Mathf.Lerp(attention, alert, k);
            // 12-13 (QW, owner feedback): Step through pivots in short alternating arcs. Suppress any stored turn when a pet is put to bed. 建议
            float now = facing.eulerAngles.y;
            float step = Mathf.DeltaAngle(lastYaw, now);
            lastYaw = now;
            float pivot = idle && dt > 0 ? Mathf.Clamp(step / (dt * 140), -1, 1) : 0;
            swivel = Mathf.Lerp(swivel, pivot, k);
            turnPhase = Mathf.Repeat(turnPhase + Mathf.Min(Mathf.Abs(step) * .079f, dt * 22), 2 * Mathf.PI);
            // 12-13 (QW, owner feedback): A new care clip can be queued before GetNextAnimatorStateInfo sees it. Never interrupt that crossfade. 建议
            if (authored) ambient = false;
            // Lead a turn by time, not by frame count. The same corner reads at 30 or 60 Hz.
            float anticipation = dt > 0 ? Mathf.Clamp(.054f * step / dt, -15, 15) : 0;
            // The head picks up the intended direction first. Carry a softer echo through the plume.
            float cue = Mathf.Clamp(lookAhead + anticipation, -22, 22);
            lead = Mathf.Lerp(lead, authored ? 0 : cue, 1 - Mathf.Exp(-15 * dt));
            trail = Mathf.Lerp(trail, authored ? 0 : .52f * lead, 1 - Mathf.Exp(-6 * dt));
            bool interrupt = !idle || alert > 0 || Mathf.Abs(swivel) > .2f;
            if (Acting(interrupt) || interrupt) lookTime = swish = flick = 0;
            else if ((nextLook -= dt) <= 0) ChooseIdle(toward);
            lookTime -= dt;
            // 12-13 (QW, owner feedback): Head first on turns, with a limited nod toward the hand, a neighbouring face or a harvest point. 建议
            float turn = lookTime > 0 ? glance : lead, elevation = 0;
            if (alert > 0 || (lookTime > 0 && watch))
            {
                if (alert <= 0 && friend && friend.isActiveAndEnabled && friend.facing)
                    toward = friend.facing.position + Vector3.up * (.7f * friend.height) - facing.position;
                var d = facing.InverseTransformDirection(toward);
                turn = Mathf.Clamp(Mathf.Atan2(d.x, Mathf.Max(.15f, d.z)) * Mathf.Rad2Deg, -32, 32);
                elevation = Mathf.Clamp(Mathf.Atan2(.7f * height - d.y, Mathf.Max(.4f, new Vector2(d.x,d.z).magnitude))
                    * Mathf.Rad2Deg, -13, 16);
            }
            gazePitch = Mathf.Lerp(gazePitch, elevation, k);
            yaw = Mathf.Lerp(yaw, turn, alert > 0 ? Mathf.Min(1, 18 * dt) : k);
            // 12-13 (QW, owner feedback): Lift the chin into a stroke. On rigs without separate ears, glance sideways instead. 建议
            swish = Mathf.Max(0, swish - dt * 1.3f);
            flick = Mathf.Max(0, flick - dt * 4.5f);
            // 12-13 (QW, owner feedback): Bound the overlay independently of the authored neck pitch. 建议
            // Chin follows the last footfall, then rebounds as the animal looks up.
            float stop = pulse / .45f;
            brakeNod = !authored && !moving && stop < 1
                ? settle * Mathf.Sin(stop * 2 * Mathf.PI) * (1 - stop) : 0;
            float listen = idle && !ambient && !authored ? Mathf.Clamp(yaw * .32f, -8, 8) : 0;
            cock = Mathf.Lerp(cock, listen, 1 - Mathf.Exp(-5 * dt));
            nod = Mathf.Clamp(pitch + gazePitch - 3 * attention - 6 * joy + 10 * brakeNod, -19, 17);
            tilt = roll + cock + 3 * attention + 7 * joy + (onTwo ? 6 * Mathf.Sin(swish * Mathf.PI) : 0);
            wag = joy;
        }

        // 12-12 (QR, review round 9): Discard the last overlay before the next Animator pass, even on pause or disable.
        void Restore()
        {
            // 12-13 (QW, owner feedback): Release the last pivot even when a requested gesture is cancelled.
            head.Restore(); left.Restore(); right.Restore(); tail.Restore();
            stepL.Restore(); stepR.Restore(); backL.Restore(); backR.Restore();
            armL.Restore(); armR.Restore();
        }

        // 12-13 (QW, owner feedback): Remove disabled skins immediately. OnEnable precedes Add's field assignment at initial creation.
        void OnEnable()
        {
            if (facing && facing != transform && !nearby.Contains(this)) nearby.Add(this);
        }

        void OnDisable()
        {
            if (pressure > 0 && coat) WritePress(Vector3.zero, 0);
            // 12-13 (QX-C, pet motion): Do not leak a dazed expression into a pooled actor or a later model preview.
            requested = null;
            ShowFace(null);
            // 12-13 (QW, owner feedback): Do not hold a scene or a swapped-out companion through the gaze registry.
            nearby.Remove(this);
            friend = null;
            Restore();
            if (preview) transform.localScale = previewScale;
        }

        // 12-12 (QR, review round 9): Free-standing library models have no mover. Respect manual clips, speed and held eye poses. 建议
        void Update()
        {
            // 12-13 (QX-C, pet motion): Material swaps are visible at the normal Update capture boundary.
            UpdateFace();
            Restore();
            // 12-13 (QW, owner feedback): Non-animated fallbacks still follow the mover in Update.
            if (!animator && (!springs || !springs.isActiveAndEnabled)) ApplyPose();
            if (!preview || !preview.isInitialized) return;
            if ((GameSession.I && GameSession.I.Battle != null) || preview.IsInTransition(0) ||
                preview.GetCurrentAnimatorStateInfo(0).shortNameHash != MoveId || preview.GetFloat(PetClips.SpeedId) > 0)
            {
                transform.localScale = previewScale;
                return;
            }
            float dt = Mathf.Min(Time.deltaTime, .05f);
            transform.localScale = Vector3.Scale(previewScale, Body(dt, 0, 0, false));
            Aim(dt, true, Vector3.zero, 0);
        }

        // 12-12 (QR, review round 9): Use the pet's facing axes, independent of FBX bone roll. Skip frames with no owner sample. 建议
        // 12-13 (QW, owner feedback): Animated rigs only keep bone offsets written after the Animator's transform pass. SpringBones calls ApplyPose itself when present.
        void LateUpdate()
        {
            if (animator && (!springs || !springs.isActiveAndEnabled)) ApplyPose();
            if (pressure > 0 && coat)
            {
                float t = (Time.time - pressedAt) / .22f;
                if (!head.joint || t >= 1) WritePress(Vector3.zero, 0);
                else WritePress(head.joint.TransformPoint(pressLocal), Mathf.SmoothStep(pressure, 0, t));
            }
        }

        // 12-13 (QW, owner feedback): Lift diagonal pairs on a turn. Put the planted leg back before sampling a new stride. 建议
        void Step(ref Bone leg, float lift, float side, Quaternion axes)
        {
            if (!leg.joint || lift <= 0) return;
            float sweep = side * swivel * lift;
            leg.Turn(Quaternion.AngleAxis(9 * sweep, axes * Vector3.right));
            leg.joint.position += Vector3.up * (.041f * height * lift * Mathf.Abs(swivel));
        }

        // 12-13 (QW, owner feedback): Two individually clean arcs can drag when blended. Clear only the outgoing swing and leave the shared plant alone. 建议
        void Swing(ref Bone leg, float phase, float contact, float heightGain)
        {
            float distance = Mathf.Abs(Mathf.Repeat(phase + .5f, 1) - .5f);
            float t = Mathf.Clamp01((distance - contact) / .085f);
            leg.Lift(heightGain * t * t * (3 - 2 * t));
        }

        // 12-13 (QW, owner feedback): Read the actual normalized phase after evaluation. Both end clips already have full clearance. 建议
        void ClearSwing()
        {
            if (!stepL.joint || !animator || !animator.isInitialized || preview || animator.IsInTransition(0)) return;
            var state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash != MoveId) return;
            float speed = animator.GetFloat(PetClips.SpeedId);
            float u = speed <= 1 ? speed : speed - 1;
            if (u <= 0 || u >= 1) return;
            float lift = height * (speed < 1 ? .048f : .037f) * 4 * u * (1 - u);
            float phase = state.normalizedTime - midStep;
            float contact = speed < 1 ? midStep - .021f : runContact;
            // 12-13 (QX-C, pet motion): Broad soles on the upright pets and acorn drag at toe-off. Start clearance earlier, fading to zero on pure gaits. 建议
            if (onTwo || shortTail)
            {
                lift = height * (speed < 1 ? .056f : .049f) * 4 * u * (1 - u);
                contact = speed < 1 ? .17f : .064f;
            }
            Swing(ref stepL, onTwo ? phase - .5f : phase, contact, lift);
            Swing(ref stepR, onTwo ? phase : phase - .5f, contact, lift);
            if (onTwo) return;
            Swing(ref backL, phase - .57f, contact, lift);
            Swing(ref backR, phase - .07f, contact, lift);
        }

        internal void ApplyPose()
        {
            if (sampled != Time.frameCount || (GameSession.I && GameSession.I.Battle != null)) return;
            // 12-13 (QW, owner feedback): Take short alternating steps during a pivot without changing the animal's facing or AI. 建议
            var axes = facing.rotation;
            if (Mathf.Abs(swivel) > .02f)
            {
                // 12-13 (QW, owner feedback): Give the outside and inside feet opposite sweep directions. 建议
                float cycle = Mathf.Sin(turnPhase);
                Step(ref stepL, cycle, -1, axes);
                Step(ref backR, cycle, 1, axes);
                Step(ref stepR, -cycle, 1, axes);
                Step(ref backL, -cycle, -1, axes);
            }
            // 12-13 (QW, owner feedback): The gait correction belongs to the late bone pass, never the mover's root.
            ClearSwing();
            if (head.joint && Mathf.Abs(yaw) + Mathf.Abs(nod) + Mathf.Abs(tilt) > .05f)
                head.Turn(axes * Quaternion.Euler(nod, yaw, tilt) * Quaternion.Inverse(axes));

            // 12-12 (QR, review round 9): Prick the ears on notice and flick one outwards, relative to the animated pose. 建议
            // Catch the onset of a glance before the slower head tilt. On a stop, let the
            // ears return to their authored pose as the shoulders finish settling.
            float earLead = Mathf.Clamp(Mathf.Clamp(.32f * yaw, -8, 8) - cock, -5, 5) * calm;
            if (flick > 0 || attention > .01f || wag > .01f || Mathf.Abs(brakeNod) > .01f || Mathf.Abs(earLead) > .1f)
            {
                float kick = Mathf.Sin(flick * Mathf.PI) * 16;
                var rightAxis = axes * Vector3.right;
                var forward = axes * Vector3.forward;
                if (armL.joint && armR.joint)
                {
                    float raise = 35 * wag + 8 * attention - 17 * brakeNod;
                    armL.Turn(Quaternion.AngleAxis(-raise, rightAxis) * Quaternion.AngleAxis(-14 * wag, forward));
                    armR.Turn(Quaternion.AngleAxis(-.78f * raise, rightAxis) * Quaternion.AngleAxis(12 * wag, forward));
                }
                if (left.joint) left.Turn(Quaternion.AngleAxis(10 * attention - 18 * brakeNod - (flickLeft ? kick : 0), rightAxis)
                    * Quaternion.AngleAxis(-8 * attention - 13 * wag * wag + 2.8f * Mathf.Min(earLead, 0), forward));
                if (right.joint) right.Turn(Quaternion.AngleAxis(10 * attention - 14 * brakeNod - (flickLeft ? 0 : kick), rightAxis)
                    * Quaternion.AngleAxis(8 * attention + 10 * wag + 2.8f * Mathf.Max(earLead, 0), forward));
            }
            // 12-12 (QR, review round 9): Upright plumes sway sideways, the low acorn tail yaws. Keep the clip's own wag visible. 建议
            if (tail.joint && (calm > .01f || wag > 0 || Mathf.Abs(trail) > .1f))
            {
                // 12-13 (QW, owner feedback): Finish the tail's sweep after the ear flick. 建议
                float angle = trail + swing * (calm * Mathf.Sin(phase * .72f) + 2 * wag * Mathf.Sin(phase * 6)
                    + 1.7f * Mathf.Sin(swish * Mathf.PI * 2) * swish);
                if (onTwo) angle -= .34f * yaw * calm;
                tail.Turn(Quaternion.AngleAxis(angle, shortTail || onTwo ? Vector3.up : axes * Vector3.forward));
            }
        }
    }
}
