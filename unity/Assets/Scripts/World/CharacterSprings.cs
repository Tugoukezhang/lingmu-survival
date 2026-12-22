// 12-13 (QX-H, characters): Inertial overlay on the keyed secondary joints, independent of the render frame rate.
using Lingmu.Player;
using UnityEngine;

namespace Lingmu.World
{
    // 12-13 (QX-H, characters): Apply inertia after head aim. 建议
    [DefaultExecutionOrder(210)]
    public sealed class CharacterSprings : MonoBehaviour
    {
        // 12-13 (QX-H, characters): Rest poses are animated, so remove the last offset only if animation was culled. 建议
        struct Node
        {
            public Transform bone;
            public Quaternion sample, applied;
            public bool written, shifted;
            public Vector3 origin, displaced;
            public float value, velocity;
            public void Restore()
            {
                if (written && bone && bone.localRotation.Equals(applied)) bone.localRotation = sample;
                if (shifted && bone && bone.localPosition.Equals(displaced)) bone.localPosition = origin;
                written = shifted = false;
            }
        }
        readonly Node[] chain = new Node[9];
        Vector2 torso, torsoRate, hem, hemRate;
        Transform root;
        PlayerMover hero;
        CharacterLife life;
        internal JointVolume volume;
        SkinnedMeshRenderer fringe;
        int liftIndex = -1;
        float lift;
        static readonly int Speed = Animator.StringToHash("Speed");
        static readonly int Move = Animator.StringToHash("Move");
        Animator anim;
        Camera cam;
        Vector3 lastPos, previousVelocity;
        float lastAngle, stride;
        bool ready;

        // 12-13 (QX-H, characters): H01's brim and curls share Head. Use the existing weighted torso and neck, never rotate Hips after IK. 建议
        internal void Bind(Transform[] joints, Transform actor, PlayerMover mover, Animator animator, CharacterLife life)
        {
            root = actor; hero = mover; cam = Camera.main; anim = animator;
            this.life = life;
            if (hero)
            {
                if (!anim.isHuman) return;
                fringe = anim.GetComponentInChildren<SkinnedMeshRenderer>();
                if (fringe && fringe.sharedMesh) liftIndex = fringe.sharedMesh.GetBlendShapeIndex("FringeLift");
                chain[0].bone = anim.GetBoneTransform(HumanBodyBones.Spine);
                chain[1].bone = anim.GetBoneTransform(HumanBodyBones.Chest);
                chain[2].bone = anim.GetBoneTransform(HumanBodyBones.UpperChest);
                chain[3].bone = anim.GetBoneTransform(HumanBodyBones.Neck);
                chain[4].bone = anim.GetBoneTransform(HumanBodyBones.Head);
                chain[7].bone = anim.GetBoneTransform(HumanBodyBones.LeftShoulder);
                chain[8].bone = anim.GetBoneTransform(HumanBodyBones.RightShoulder);
                // 12-13 (QX-H, characters): These existing weighted waist helpers are siblings of the legs, not their parents. 建议
                foreach (var joint in joints)
                {
                    if (joint.name == "hip_vol.L") chain[5].bone = joint;
                    if (joint.name == "hip_vol.R") chain[6].bone = joint;
                }
                return;
            }
            foreach (var joint in joints)
            {
                int i = joint.name switch { "QXHair" => 0, "QXTuft" => 1, "QXBrim" => 2, "QXHem" => 3, "QXStrap" => 4, _ => -1 };
                if (i >= 0) chain[i].bone = joint;
            }
        }

        // 12-13 (QX-H, characters): CharacterLife unwinds these before touching the same head in LateUpdate. 建议
        internal void Restore()
        {
            for (int i = chain.Length - 1; i >= 0; --i) chain[i].Restore();
        }
        void OnDisable() { Restore(); ready = false; Lift(0, 1); }

        // Follow the stride after contact. Keep a brief overshoot on a hard stop,
        // then release the curl even if a gesture or tool takes over the arm pose.
        void Lift(float target, float dt)
        {
            if (liftIndex < 0 || !fringe || (target == 0 && lift == 0)) return;
            lift = Mathf.Lerp(lift, target, 1 - Mathf.Exp(-16 * dt));
            if (lift < .001f) lift = 0;
            fringe.SetBlendShapeWeight(liftIndex, 100 * lift);
        }

        // H01's shirt is tucked in. hip_vol.L/R deform the shorts only, independently of the legs.
        // The body follows the turn, with the outer sleeve and fabric trailing the planted foot.
        // 12-22 (Claude): the gait clips bring their own lean, shoulder turn and arm swing. The code that swung both arms and
        // straightened the trunk here only covered for a motion file retargeted through the wrong T-pose (LingmuModelImport).
        void DressStride(int i, ref Node node, Quaternion basis, float push, float breath)
        {
            float adjust = life.AdjustingStrap;
            float twist = 8f * torso.x - 4 * adjust;
            float pitch = 4f * torso.y - 2f * breath + life.Bow;
            float side = i is 5 or 7 ? -1 : 1;
            Vector3 turn;
            if (i == 5 || i == 6)
            {
                float swing = side * hem.x;
                node.origin = node.bone.localPosition;
                node.bone.position += basis * new Vector3(side * .008f * push, .008f * Mathf.Abs(swing),
                    .020f * swing + .018f * hem.y);
                node.displaced = node.bone.localPosition;
                node.shifted = true;
                turn = new Vector3(6 * swing, 0, side * 3 * hem.y);
            }
            else if (i >= 7)
                turn = new Vector3(0, -2f * torso.x, side * (3f * torso.y + 2.5f * breath) + (i == 8 ? 5 * adjust : 0));
            else if (i <= 2)
                // Support both the full rig and a two-joint spine.
                turn = new Vector3(pitch, twist, -3f * torso.x - 3 * adjust) * (chain[2].bone ? 1f / 3f : .5f);
            else
                // Let the cap dip once at a stop but keep the previous look target through a sharp turn.
                turn = new Vector3(-.29f * pitch - .45f * life.Bow + 1.6f * hem.y, -.42f * twist, .6f * torso.x);
            node.bone.rotation = basis * Quaternion.Euler(turn) * Quaternion.Inverse(basis) * node.bone.rotation;
        }

        // 12-13 (QX-H, characters): Keyed idle stays intact. A short moving turn or braking impulse travels to the tips a beat later. 建议
        void LateUpdate()
        {
            Restore();
            if (!cam) cam = Camera.main;
            float dt = Mathf.Min(.05f,Time.deltaTime);
            if (!root || !cam || !anim || !anim.isActiveAndEnabled || dt <= 0 || (hero &&
                (!hero.isActiveAndEnabled || hero.Acting || hero.Speaker || hero.HeldTool != null))
                || (cam.transform.position - root.position).sqrMagnitude > 900)
            { ready = false; Lift(0, dt); return; }
            Vector3 forward = hero ? hero.VisualForward : root.forward;
            float angle = Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
            Vector3 delta = root.position-lastPos;
            Vector3 v = delta / (hero ? Time.deltaTime : dt);
            if (!ready || delta.sqrMagnitude>.25f)
            {
                v = previousVelocity = Vector3.zero; lastAngle = angle; ready = true;
                torso = torsoRate = hem = hemRate = Vector2.zero;
                stride = 0;
                for (int i = 0; i < chain.Length; i++) chain[i].velocity = chain[i].value = 0;
            }
            float input = Mathf.Clamp(-Vector3.Dot(v-previousVelocity,forward)*.09f/dt
                + Mathf.DeltaAngle(angle,lastAngle)*.004f/dt,-3,3);
            // 12-13 (QX-H, characters): Use the actual stride phase for steady motion, keep the additive spine rotation small. 建议
            var state = anim.GetCurrentAnimatorStateInfo(0);
            if (hero && (state.shortNameHash != Move || anim.IsInTransition(0)))
            { ready = false; Lift(0, dt); return; }
            if (state.shortNameHash == Move)
                input += Mathf.Min(1.25f, anim.GetFloat(Speed)) * Mathf.Sin(state.normalizedTime * 8 * Mathf.PI);
            float push = 0, breath = 0;
            var basis = Quaternion.identity;
            if (hero)
            {
                // Advance with the actual foot cycle and the distance accepted by collision, not stick pressure.
                // Let the shoulders and cuffs finish the last swing without carrying the root past a stop.
                float travel = Mathf.Clamp01(new Vector2(v.x, v.z).magnitude / Mathf.Max(.1f, hero.speed));
                stride = Mathf.MoveTowards(stride, travel, dt * (travel > stride ? 14f : 7.5f));
                push = stride;
                float speed = anim.GetFloat(Speed), run = Mathf.Clamp01(speed - 1);
                float cycle = state.normalizedTime * 2;
                float step = push * CharacterLife.Swing(cycle, -.2f);
                // Hold the exhale, then lift the chest before returning to neutral.
                float air = cycle * 3 * Mathf.PI;
                breath = (1 - Mathf.Clamp01(speed)) * (Mathf.Sin(air) + .19f * Mathf.Sin(2 * air));
                float yaw = Mathf.Clamp(Mathf.DeltaAngle(lastAngle, angle) / (Time.deltaTime * 480), -1, 1);
                torso = Vector2.SmoothDamp(torso, new Vector2(yaw, hero.Braking), ref torsoRate, .069f, 16, dt);
                hem = Vector2.SmoothDamp(hem, new Vector2(.75f * step + .55f * yaw, torso.y), ref hemRate, .092f, 16, dt);
                // The curls float over the top of a step and fall as the boot takes the weight.
                float bounce = push * (.33f + .22f * run - .27f * Mathf.Cos(cycle * 4 * Mathf.PI - .7f));
                Lift(Mathf.Clamp01(bounce + .34f * Mathf.Abs(torso.x) + .46f * hem.y), dt);
                basis = Quaternion.Euler(0, angle, 0);
            }
            lastPos = root.position; previousVelocity = v; lastAngle = angle;
            int count = hero ? 9 : 7;
            for (int i = 0; i < count; ++i)
            {
                ref Node n = ref chain[i];
                if (!n.bone) continue;
                n.sample = n.bone.localRotation;
                if (i < 7)
                {
                    float target = input;
                    if (hero && i > 0 && i < 5 && chain[i-1].bone) target = Mathf.Lerp(input, chain[i-1].value, .68f);
                    else if (!hero && i == 1) target = chain[0].value;
                    float rate = hero ? 30 - i * 2 : i == 1 ? 15 : 20;
                    float h = dt*.5f;
                    for (int k = 0; k < 2; k++)
                    {
                        n.velocity += ((target-n.value)*rate*rate - 1.42f*rate*n.velocity)*h;
                        n.value = Mathf.Clamp(n.value+n.velocity*h,-3.6f,3.6f);
                    }
                    float amount = n.value*(i == 2 ? -.58f : i == 4 ? .42f : 1);
                    if (hero) amount = n.value * (i < 3 ? .14f : i == 3 ? -.21f : i == 4 ? -.38f : .85f);
                    n.bone.localRotation = n.sample * Quaternion.Euler(amount, amount * .38f, 0);
                }
                if (hero) DressStride(i, ref n, basis, push, breath);
                n.applied = n.bone.localRotation;
                n.written = true;
            }
            // Pin the palm after breathing and the final shoulder roll.
            if (hero && life && life.Caring)
            {
                life.StrokeCoat();
                if (volume) volume.Arms();
            }
        }
    }
}
