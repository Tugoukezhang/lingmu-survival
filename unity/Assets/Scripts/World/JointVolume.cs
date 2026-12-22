// 12-22 (Claude): keeps a bent joint full. H01's skin hands up to a third of the weight around the knees, hips, elbows and
// shoulders to helper bones ("knee_vol.L" beside "Left_LowerLeg"), but a humanoid clip never reaches those, so they stayed
// with the parent and the joint creased like a bent straw. Each helper takes half the turn of the joint it sits beside.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    [DefaultExecutionOrder(205)]   // after the pose, the IK and the head aim; CharacterSprings (210) adds the cloth to hip_vol
    public sealed class JointVolume : MonoBehaviour
    {
        struct Pair
        {
            public Transform joint, helper;
            public Quaternion jointRest, helperRest;
        }
        Pair[] pairs;

        static readonly (string helper, string joint)[] Names = {
            ("knee_vol.L", "Left_LowerLeg"), ("knee_vol.R", "Right_LowerLeg"), ("hip_vol.L", "Left_UpperLeg"), ("hip_vol.R", "Right_UpperLeg"),
            ("elbow_vol.L", "Left_LowerArm"), ("elbow_vol.R", "Right_LowerArm"), ("shoulder_vol.L", "Left_UpperArm"), ("shoulder_vol.R", "Right_UpperArm")
        };

        public static void Add(Animator actor)
        {
            if (actor.GetComponent<JointVolume>()) return;
            foreach (var skin in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin.sharedMesh || skin.name == "far") continue;
                var bones = skin.bones; var bind = skin.sharedMesh.bindposes;
                if (bones.Length != bind.Length) continue;
                int Find(string n) => System.Array.FindIndex(bones, b => b && b.name == n);
                var found = new List<Pair>();
                foreach (var (helper, joint) in Names)
                {
                    int h = Find(helper), j = Find(joint);
                    if (h < 0 || j < 0 || bones[h].parent != bones[j].parent) continue;
                    int p = System.Array.IndexOf(bones, bones[j].parent);
                    if (p < 0) continue;
                    // the skin's own rest pose: the model file may stand in another one
                    found.Add(new Pair { joint = bones[j], helper = bones[h],
                        jointRest = (bind[p] * bind[j].inverse).rotation, helperRest = (bind[p] * bind[h].inverse).rotation });
                }
                if (found.Count == 0) continue;
                actor.gameObject.AddComponent<JointVolume>().pairs = found.ToArray();
                return;
            }
        }

        void LateUpdate()
        {
            if (pairs == null) return;
            foreach (var p in pairs)
                p.helper.localRotation = Quaternion.Slerp(Quaternion.identity, p.joint.localRotation * Quaternion.Inverse(p.jointRest), .5f) * p.helperRest;
        }
    }
}
