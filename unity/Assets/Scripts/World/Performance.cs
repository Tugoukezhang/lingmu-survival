// 12-24 (Claude, owner: "所有人物和人物动作……还是僵硬死板"): who plays which whole-body clip (tools/acting/people_clips.py), for the hero and the residents alike.
//   Move       the blend tree: a calm stand, walk, jog, run. Whoever stops comes to rest in the calm stand.
//   alive      after a good second: the weight changes legs, a foot is set anew, he looks about, and does the thing only he does.
//   habit_…    now and then in between: a stretch, a hand over the eyes, flour clapped off the hands.
//   talk       while words go to and fro: turned to the other one, leaning in, nodding. The hands belong to World/Acting.cs.
// All of them but Move carry the tag "stand": the boots keep their ground, and are let go only while the clip lifts them (CharacterLife.Ground, Footing). 建议
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    internal sealed class Performance
    {
        public static readonly int Move = Animator.StringToHash("Move"), Stand = Animator.StringToHash("stand");
        static readonly int Alive = Animator.StringToHash("alive"), Talk = Animator.StringToHash("talk");
        const float Settle = 1.15f;                                     // so long the calm stand holds after a stop

        readonly Animator anim; readonly List<(int id, float seconds)> habits = new(); readonly Dictionary<int, float> seconds = new(); readonly bool alive, talk;
        int now = Move, last = -1; float until, standing, nextHabit; bool fresh = true;

        public Performance(Animator animator)
        {
            anim = animator; if (!anim || !anim.runtimeAnimatorController) return;
            foreach (var clip in anim.runtimeAnimatorController.animationClips)
            {
                int id = Animator.StringToHash(clip.name); if (seconds.ContainsKey(id) || !anim.HasState(0, id)) continue;
                seconds[id] = clip.length; if (clip.name.StartsWith("habit_", System.StringComparison.Ordinal)) habits.Add((id, clip.length));
            }
            alive = seconds.ContainsKey(Alive); talk = seconds.ContainsKey(Talk); nextHabit = Random.Range(8f, 15f);
        }

        public static bool Stands(in AnimatorStateInfo s) => s.shortNameHash == Move || s.tagHash == Stand;
        public bool Calm => now == Move;                                // nothing but the blend tree
        public bool Busy => until > 0;                                  // a clip with an end is on

        // Every frame. `going`: he moves, or something else needs the plain stand. `words`: somebody speaks to him or he speaks. `free`: time for a habit.
        public void Drive(bool going, bool words, bool free, float dt)
        {
            if (!anim) return;
            if (going)
            {
                standing = 0; until = 0;
                // 12-25 (Claude): a scene may have left the animator in one of the standing clips: he would glide over the ground
                if (now == Move && !anim.IsInTransition(0) && anim.GetCurrentAnimatorStateInfo(0).tagHash == Stand) now = 0;
                To(Move, .14f); return;
            }
            standing += dt;
            if (until > 0)
            {
                if (Time.time < until && !words) return;
                until = 0; nextHabit = standing + Random.Range(9f, 17f);
            }
            if (words && talk) { To(Talk, .38f); return; }
            if (!alive || standing < Settle) { if (now != Move && standing >= Settle) To(Move, .3f); return; }
            if (free && now == Alive && habits.Count > 0 && standing >= nextHabit)
            {
                int k = Random.Range(0, habits.Count); if (k == last) k = (k + 1) % habits.Count; last = k;
                Play(habits[k].id, habits[k].seconds, .30f); return;
            }
            To(Alive, .55f);
        }

        // One of the clips with an end, by name; false if this person does not have it.
        public bool Once(string clip, float fade = .16f)
        {
            int id = Animator.StringToHash(clip); if (!anim || !seconds.TryGetValue(id, out float s)) return false;
            Play(id, s, fade); return true;
        }

        // Somebody else has moved the animator (a tool, a scene): it is back in the blend tree.
        public void Forget() { now = Move; until = standing = 0; }

        void Play(int id, float length, float fade) { anim.speed = 1; anim.CrossFadeInFixedTime(id, fade, 0, 0); now = id; until = Time.time + length - .34f; }
        void To(int id, float fade)
        {
            if (now == id) return;
            // whoever is already there when we arrive is somewhere in the middle of his day
            float at = id == Alive && fresh ? Random.value * seconds[Alive] : 0; if (id == Alive) fresh = false;
            if (id != Move) anim.speed = 1;
            anim.CrossFadeInFixedTime(id, fade, 0, id == Move ? 0 : at); now = id;
        }
    }
}
