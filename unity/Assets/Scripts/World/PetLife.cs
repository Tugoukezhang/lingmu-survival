// 12-12 (QR, review round 9): Shared visual offsets for free pets. Leave controller states, feet and movement to their owners.
using UnityEngine;
using Lingmu.Game;

namespace Lingmu.World
{
    // 12-12 (QR, review round 9): Read the pose after SpringBones, before GroundContact and ContactShadow. 建议
    [DefaultExecutionOrder(60)]
    public sealed class PetLife : MonoBehaviour
    {
        // 12-12 (QR, review round 9): Save only written rotations so an unkeyed bone never accumulates our offset.
        struct Bone
        {
            public Transform joint;
            Quaternion original;
            bool applied;

            public void Turn(Quaternion delta)
            {
                original = joint.localRotation;
                joint.rotation = delta * joint.rotation;
                applied = true;
            }

            public void Restore()
            {
                if (applied && joint) joint.localRotation = original;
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
        Animator animator;
        SpringBones springs;
        int sampled;
        static readonly int MoveId = Animator.StringToHash("Move");
        internal bool HasHead => head.joint;
        internal float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.Next());

        // 12-12 (QR, review round 9): Share the skinned roots with SpringBones without adding idle animation to arena pets. 建议
        internal static (string skull, string l, string r, string brush) Joints(string species) => species switch
        {
            "fox" => ("Head_1", "bone_19", null, "bone_1"),
            "pup" => ("Head_1", "bone_18", "bone_21", "bone_29"),
            "shadecat" => ("bone_7", "bone_12", "bone_17", "bone_34"),
            "acorn" => ("Head", "Ear1.L", "Ear1.R", "Tail1"),
            _ => ("Head", null, null, null)
        };

        // 12-12 (QR, review round 9): Bind the same head, ears and tail as before, once per skin.
        internal static PetLife Add(GameObject model, string species, Transform owner)
        {
            var life = model.AddComponent<PetLife>();
            life.facing = owner ? owner : model.transform;
            life.random = new Core.Mulberry32(model.GetInstanceID());
            // 12-13 (QW, owner feedback): Cache turning paws at spawn. The two upright pets step with their hind legs.
            life.lastYaw = life.facing.eulerAngles.y;
            life.animator = model.GetComponent<Animator>();
            life.springs = model.GetComponent<SpringBones>();
            if (life.springs) life.springs.life = life;
            life.onTwo = species is "shark" or "starbear";
            var (frontL, frontR) = life.onTwo ? ("Left_UpperLeg", "Right_UpperLeg") : PetClips.Forelegs(species);
            var (skull, l, r, brush) = Joints(species);
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                var name = t.name;
                if (name.EndsWith(skull, System.StringComparison.Ordinal)) life.head.joint = t;
                else if (name == l) life.left.joint = t;
                else if (name == r) life.right.joint = t;
                else if (name == brush) life.tail.joint = t;
                // 12-13 (QW, owner feedback): Some importers strip the Tripo prefix.
                else if (frontL != null && name.EndsWith(frontL, System.StringComparison.Ordinal)) life.stepL.joint = t;
                else if (frontR != null && name.EndsWith(frontR, System.StringComparison.Ordinal)) life.stepR.joint = t;
            }
            // 12-12 (QR, review round 9): A slow heavy brush for the cat, a quicker wave for the pup. Stagger the first idle. 建议
            life.shortTail = species == "acorn";
            // 12-13 (QW, owner feedback): Match one breath to the body take and retain the randomized first phase. 建议
            float seconds = species switch { "pup" => 2.7f, "acorn" => 3.25f, "shark" => 2.8f,
                "starbear" => 3.4f, "shadecat" => 3.1f, _ => 3f };
            life.tempo = 2 * Mathf.PI / seconds;
            life.swing = species switch { "pup" => 7f, "acorn" => 6f, "shadecat" => 3.5f, _ => 5f };
            life.phase = life.Range(0, 2 * Mathf.PI);
            // 12-13 (QW, owner feedback): Choose just one idle gesture after the first breath. 建议
            life.nextLook = life.Range(1.5f, 4f);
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
            if (step != moving || (hurry && !running)) pulse = 0;
            moving = step; running = hurry;
            pulse += dt;
            float u = pulse / (moving ? .24f : .34f);
            float squash = u < 1 ? .045f * Mathf.Sin(u * 2 * Mathf.PI) * (1 - u) : 0;
            phase += dt * Mathf.Lerp(tempo, 2f, curl * 10);
            // 12-13 (QW, owner feedback): The chest already carries the large inhale. Keep the outer scale restrained. 建议
            float breath = Mathf.Sin(phase) * Mathf.Lerp(.008f, .003f, speed);
            float width = 1 + .5f * squash - .35f * breath;
            return new Vector3(width, 1 + breath - curl - squash + stretch, width);
        }

        // 12-12 (QR, review round 9): Brief glances return to centre. A nearby player or a live alert takes priority. 建议
        internal void Aim(float dt, bool idle, Vector3 toward, float alert, float joy = 0, float pitch = 0, float roll = 0)
        {
            sampled = Time.frameCount;
            float k = 1 - Mathf.Exp(-9 * dt);
            calm = Mathf.Lerp(calm, idle ? 1 : 0, k);
            attention = Mathf.Lerp(attention, alert, k);
            // 12-13 (QW, owner feedback): Choose quiet breathing, a glance or one ear-and-tail flourish. Notice always wins. 建议
            float now = facing.eulerAngles.y;
            float step = Mathf.DeltaAngle(lastYaw, now);
            lastYaw = now;
            float pivot = idle && dt > 0 ? Mathf.Clamp(step / (dt * 140), -1, 1) : 0;
            swivel = Mathf.Lerp(swivel, pivot, k);
            turnPhase += Mathf.Abs(step) * Mathf.Deg2Rad * 6;
            if (!idle || alert > 0) lookTime = swish = flick = 0;
            else if ((nextLook -= dt) <= 0)
            {
                float pick = Range(0, 1);
                if (pick < .36f)
                {
                    watch = toward.sqrMagnitude > .01f && toward.sqrMagnitude < 9 && random.Next() < .65;
                    glance = Range(-23, 23);
                    lookTime = Range(.75f, 1.65f);
                }
                else if (pick < .67f)
                {
                    swish = flick = 1;
                    flickLeft = !right.joint || (left.joint && random.Next() < .5);
                }
                nextLook = Range(2.8f, 5.6f);
            }
            lookTime -= dt;
            float turn = lookTime > 0 ? glance : 0;
            if (alert > 0 || (lookTime > 0 && watch))
            {
                var d = facing.InverseTransformDirection(toward);
                turn = Mathf.Clamp(Mathf.Atan2(d.x, Mathf.Max(.15f, d.z)) * Mathf.Rad2Deg, -32, 32);
            }
            yaw = Mathf.Lerp(yaw, turn, alert > 0 ? Mathf.Min(1, 18 * dt) : k);
            // 12-13 (QW, owner feedback): Lift the chin into a stroke. On rigs without separate ears, glance sideways instead. 建议
            swish = Mathf.Max(0, swish - dt * 1.3f);
            flick = Mathf.Max(0, flick - dt * 4.5f);
            nod = pitch - 7 * attention - 6 * joy;
            tilt = roll + 3 * attention + 7 * joy + (onTwo ? 6 * Mathf.Sin(swish * Mathf.PI) : 0);
            wag = joy;
        }

        // 12-12 (QR, review round 9): Discard the last overlay before the next Animator pass, even on pause or disable.
        void Restore()
        {
            // 12-13 (QW, owner feedback): Release the last pivot even when a requested gesture is cancelled.
            head.Restore(); left.Restore(); right.Restore(); tail.Restore(); stepL.Restore(); stepR.Restore();
        }

        void OnDisable()
        {
            Restore();
            if (preview) transform.localScale = previewScale;
        }

        // 12-12 (QR, review round 9): Free-standing library models have no mover. Respect manual clips, speed and held eye poses. 建议
        void Update()
        {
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
        }

        internal void ApplyPose()
        {
            if (sampled != Time.frameCount || (GameSession.I && GameSession.I.Battle != null)) return;
            // 12-13 (QW, owner feedback): Take short alternating steps during a pivot without changing the animal's facing or AI. 建议
            var axes = facing.rotation;
            if (Mathf.Abs(swivel) > .02f)
            {
                float lift = 12 * Mathf.Abs(swivel);
                float cycle = Mathf.Sin(turnPhase);
                if (stepL.joint) stepL.Turn(Quaternion.AngleAxis(-lift * Mathf.Max(0, cycle), axes * Vector3.right));
                if (stepR.joint) stepR.Turn(Quaternion.AngleAxis(-lift * Mathf.Max(0, -cycle), axes * Vector3.right));
            }
            if (head.joint && Mathf.Abs(yaw) + Mathf.Abs(nod) + Mathf.Abs(tilt) > .05f)
                head.Turn(axes * Quaternion.Euler(nod, yaw, tilt) * Quaternion.Inverse(axes));

            // 12-12 (QR, review round 9): Prick the ears on notice and flick one outwards, relative to the animated pose. 建议
            if (flick > 0 || attention > .01f)
            {
                float kick = Mathf.Sin(flick * Mathf.PI) * 16;
                var rightAxis = axes * Vector3.right;
                var forward = axes * Vector3.forward;
                if (left.joint) left.Turn(Quaternion.AngleAxis(10 * attention - (flickLeft ? kick : 0), rightAxis)
                    * Quaternion.AngleAxis(-8 * attention, forward));
                if (right.joint) right.Turn(Quaternion.AngleAxis(10 * attention - (flickLeft ? 0 : kick), rightAxis)
                    * Quaternion.AngleAxis(8 * attention, forward));
            }
            // 12-12 (QR, review round 9): Upright plumes sway sideways, the low acorn tail yaws. Keep the clip's own wag visible. 建议
            if (tail.joint && (calm > .01f || wag > 0))
            {
                // 12-13 (QW, owner feedback): Finish the tail's sweep after the ear flick. 建议
                float angle = swing * (calm * Mathf.Sin(phase * .72f) + 2 * wag * Mathf.Sin(phase * 6)
                    + 1.7f * Mathf.Sin(swish * Mathf.PI * 2) * swish);
                tail.Turn(Quaternion.AngleAxis(angle, shortTail ? Vector3.up : axes * Vector3.forward));
            }
        }
    }
}
