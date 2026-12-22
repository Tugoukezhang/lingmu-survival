// 12-22 (Claude): one walking clip behind an animator's "Speed" parameter, and the sums that keep boots from skating.
// Two clips in a blend tree share one cycle: its length and the ground it covers both blend evenly.
using UnityEngine;

namespace Lingmu.World
{
    public readonly struct Gait
    {
        public readonly float at, speed, frames;   // blend value; metres a second at normal playback; frames (24 a second) for two strides
        public Gait(float at, float speed, float frames) { this.at = at; this.speed = speed; this.frames = frames; }

        // tools/blender/hero_gait.py GAITS holds the same numbers
        public static readonly Gait[] Hero = { new(0, 0, 368), new(1, .74f, 38), new(1.5f, 1.5f, 26), new(2, 2.4f, 22) };

        // The blend value whose feet cover v metres a second at normal playback.
        public static float Blend(Gait[] set, float v)
        {
            int i = 1;
            while (i < set.Length - 1 && v > set[i].speed) i++;
            var (a, b) = (set[i - 1], set[i]);
            float near = a.speed * a.frames, far = b.speed * b.frames;
            return Mathf.Lerp(a.at, b.at, (v * a.frames - near) / Mathf.Max(.0001f, far - near - v * (b.frames - a.frames)));
        }

        // The metres a second the feet cover at a blend value.
        public static float Pace(Gait[] set, float blend)
        {
            int i = 1;
            while (i < set.Length - 1 && blend > set[i].at) i++;
            var (a, b) = (set[i - 1], set[i]);
            float t = Mathf.InverseLerp(a.at, b.at, blend);
            return Mathf.Lerp(a.speed * a.frames, b.speed * b.frames, t) / Mathf.Lerp(a.frames, b.frames, t);
        }
    }
}
