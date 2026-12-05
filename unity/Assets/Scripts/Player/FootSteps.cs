// 12-05 P14: footsteps. A step sounds when a foot comes down (the lowest point of its swing, measured against the body),
// so it keeps time with whichever walk or run clip and playback speed is on. The area says what the ground is made of
// (Area.Ground: grass, dirt, stone, wood). Without footfalls to follow (no foot bones, an animator culled off screen, a
// clip that keeps the feet low) it counts one step per stride of ground covered instead: the feet are trusted only while
// a footfall is due, i.e. until 1.6 measured strides of ground have gone by without one.
// Cost: two transform reads a frame, no allocations.
using Lingmu.Game;
using Lingmu.UI;
using UnityEngine;

namespace Lingmu.Player
{
    public class FootSteps : MonoBehaviour
    {
        public const float Stride = .6f;     // 建议：跟不了脚时每 0.6 米一步（主角实测每步约 0.64 米）
        public const float SwingMin = .03f;  // 建议：脚上下摆动不到 3 厘米就算“没在迈步”，改数步长
        const float MinGap = .14f;           // 建议：两步至少隔 0.14 秒（快跑时也不会连成一片）
        const float Overdue = 1.6f;          // 建议：走过 1.6 个实测步长还没落脚，就改数步长

        PlayerMover mover;
        readonly Transform[] feet = new Transform[2];
        readonly float[] last = new float[2], low = new float[2], high = new float[2];
        readonly bool[] sinking = new bool[2];
        Vector3 lastPos;
        float travelled, sinceFoot, footStride = Stride, lastStep;
        bool hadFootfall;
        public int Steps { get; private set; }   // for tests
        public string LastGround { get; private set; }

        public static FootSteps Add(PlayerMover mover)
        {
            var f = mover.GetComponent<FootSteps>() ?? mover.gameObject.AddComponent<FootSteps>();
            f.mover = mover; f.FindFeet(); return f;
        }

        void FindFeet()
        {
            feet[0] = feet[1] = null;
            if (!mover || !mover.model) return;
            foreach (var t in mover.model.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (!n.EndsWith("foot")) continue;
                if (n.StartsWith("left") || n.EndsWith(".l") || n.Contains("_l_")) feet[0] = t;
                else if (n.StartsWith("right") || n.EndsWith(".r") || n.Contains("_r_")) feet[1] = t;
            }
            for (int i = 0; i < 2; i++) { last[i] = Height(i); low[i] = high[i] = last[i]; sinking[i] = false; }
            lastPos = transform.position;
        }

        float Height(int i) => feet[i] ? transform.InverseTransformPoint(feet[i].position).y : 0;

        void LateUpdate()
        {
            if (!mover) return;
            var p = transform.position; var d = p - lastPos; d.y = 0; lastPos = p;
            bool walking = PlayerMover.LastPush > .1f && !mover.Acting && d.sqrMagnitude > 1e-8f;
            if (!walking) { travelled = sinceFoot = 0; hadFootfall = false; return; }
            float dist = d.magnitude; travelled += dist; sinceFoot += dist;
            bool landed = false, swinging = false;
            if (feet[0] && feet[1])
                for (int i = 0; i < 2; i++)
                {
                    float h = Height(i);
                    // the swing's range, slowly forgotten, so a change of clip or scale settles within a few steps
                    low[i] = Mathf.Min(Mathf.Lerp(low[i], h, Time.deltaTime * .8f), h);
                    high[i] = Mathf.Max(Mathf.Lerp(high[i], h, Time.deltaTime * .8f), h);
                    swinging |= high[i] - low[i] >= SwingMin;
                    bool down = h < last[i] - 1e-5f;
                    // the foot stopped sinking near the bottom of its swing: it is on the ground
                    landed |= sinking[i] && !down && last[i] <= low[i] + .3f * (high[i] - low[i]);
                    sinking[i] = down; last[i] = h;
                }
            if (swinging && landed)
            {
                // the ground covered between footfalls: how long a step is at this clip and speed
                if (hadFootfall) footStride = Mathf.Clamp(Mathf.Lerp(footStride, sinceFoot, .3f), .3f, 2f);
                hadFootfall = true; sinceFoot = travelled = 0; Step(); return;
            }
            if (swinging && sinceFoot < Overdue * footStride) return;   // a footfall is due
            if (travelled >= Stride) { travelled = Mathf.Min(travelled - Stride, Stride); Step(); }
        }

        void Step()
        {
            if (Time.time - lastStep < MinGap) return;
            lastStep = Time.time; Steps++;
            var area = GameSession.I ? GameSession.I.Area : null;
            LastGround = area ? area.Ground(transform.position) : "grass";
            GameAudio.Step(LastGround);
        }
    }
}
