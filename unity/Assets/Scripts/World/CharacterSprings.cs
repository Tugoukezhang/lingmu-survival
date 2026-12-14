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
            public bool written;
            public float value, velocity;
            public void Restore()
            {
                if (written && bone && bone.localRotation.Equals(applied)) bone.localRotation = sample;
                written = false;
            }
        }
        readonly Node[] chain = new Node[7];
        Transform root;
        PlayerMover hero;
        static readonly int Speed = Animator.StringToHash("Speed");
        static readonly int Move = Animator.StringToHash("Move");
        Animator anim;
        Camera cam;
        Vector3 lastPos, previousVelocity;
        float lastAngle;
        bool ready;

        // 12-13 (QX-H, characters): H01's brim and curls share Head. Use the existing weighted torso and neck, never rotate Hips after IK. 建议
        internal void Bind(Transform[] joints, Transform actor, PlayerMover mover, Animator animator)
        {
            root = actor; hero = mover; cam = Camera.main; anim = animator;
            if (hero)
            {
                if (!anim.isHuman) return;
                chain[0].bone = anim.GetBoneTransform(HumanBodyBones.Spine);
                chain[1].bone = anim.GetBoneTransform(HumanBodyBones.Chest);
                chain[2].bone = anim.GetBoneTransform(HumanBodyBones.UpperChest);
                chain[3].bone = anim.GetBoneTransform(HumanBodyBones.Neck);
                chain[4].bone = anim.GetBoneTransform(HumanBodyBones.Head);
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
        void OnDisable() { Restore(); ready = false; }

        // 12-13 (QX-H, characters): Keyed idle stays intact. A short moving turn or braking impulse travels to the tips a beat later. 建议
        void LateUpdate()
        {
            Restore();
            if (!cam) cam = Camera.main;
            float dt = Mathf.Min(.05f,Time.deltaTime);
            if (!root || !cam || !anim || !anim.isActiveAndEnabled || dt <= 0 || (hero && (hero.Acting || hero.HeldTool != null))
                || (cam.transform.position - root.position).sqrMagnitude > 900)
            { ready = false; return; }
            Vector3 forward = hero ? hero.VisualForward : root.forward;
            float angle = Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
            Vector3 delta = root.position-lastPos;
            Vector3 v = delta/dt;
            if (!ready || delta.sqrMagnitude>.25f)
            {
                v = previousVelocity = Vector3.zero; lastAngle = angle; ready = true;
                for (int i = 0; i < chain.Length; i++) chain[i].velocity = chain[i].value = 0;
            }
            float input = Mathf.Clamp(-Vector3.Dot(v-previousVelocity,forward)*.09f/dt
                + Mathf.DeltaAngle(angle,lastAngle)*.004f/dt,-3,3);
            // 12-13 (QX-H, characters): Use the actual stride phase for steady motion, keep the additive spine rotation small. 建议
            var state = anim.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash == Move)
                input += Mathf.Min(1.25f, anim.GetFloat(Speed)) * Mathf.Sin(state.normalizedTime * 8 * Mathf.PI);
            lastPos = root.position; previousVelocity = v; lastAngle = angle;
            for (int i = 0; i < chain.Length; ++i)
            {
                ref Node n = ref chain[i];
                if (!n.bone) continue;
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
                n.sample = n.bone.localRotation;
                n.bone.localRotation = n.sample * Quaternion.Euler(amount, amount * .38f, 0);
                n.applied = n.bone.localRotation;
                n.written = true;
            }
        }
    }
}
