// 12-25 (Claude, owner: "所有人物和人物动作……还是僵硬死板"): measured on film (tools/acting/motion_report.py), a forearm could swing round at 2,600 degrees a second for two or
// three frames when somebody turned, stopped, or went from one clip into the next. The eye reads that as the jerk of a puppet; a quick human arm makes about 900. This has
// the last word on shoulders, elbows and wrists: each may turn that fast and no faster, and catches up in the next frames. Not while somebody works or holds a thing: there
// the clip is timed to the blow, and the hand has to be where the tool is. 建议
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    internal sealed class ArmPace
    {
        const float Fastest = 900;                                      // degrees a second
        static readonly string[] Names = { "Left_UpperArm", "Left_LowerArm", "Left_Hand", "Right_UpperArm", "Right_LowerArm", "Right_Hand" };
        readonly Transform[] bones; readonly Quaternion[] last, sample, result; readonly bool[] written; int frame = -9;

        ArmPace(Transform[] b) { bones = b; last = new Quaternion[b.Length]; sample = new Quaternion[b.Length]; result = new Quaternion[b.Length]; written = new bool[b.Length]; }

        public static ArmPace Bind(SkinnedMeshRenderer skin)
        {
            var found = new List<Transform>(); var all = skin.bones;
            foreach (var name in Names) { var b = System.Array.Find(all, t => t && t.name == name); if (b) found.Add(b); }
            return found.Count > 0 ? new ArmPace(found.ToArray()) : null;
        }

        // Before anything else is unwound: this was written last. The Animator writes a new pose each frame, but not while it is culled or the clock stands.
        public void Restore()
        {
            for (int i = 0; i < bones.Length; i++)
            {
                if (written[i] && bones[i] && bones[i].localRotation.Equals(result[i])) bones[i].localRotation = sample[i];
                written[i] = false;
            }
        }

        public void Forget() => frame = -9;                             // the next pose is taken as it comes

        public void Apply(bool on, float dt)
        {
            on &= frame == Time.frameCount - 1; frame = Time.frameCount;
            for (int i = 0; i < bones.Length; i++)
            {
                var b = bones[i]; if (!b) continue;
                var now = b.localRotation;
                if (on && Quaternion.Angle(last[i], now) > Fastest * dt)
                {
                    sample[i] = now; b.localRotation = Quaternion.RotateTowards(last[i], now, Fastest * dt);
                    now = result[i] = b.localRotation; written[i] = true;
                }
                last[i] = now;
            }
        }
    }
}
