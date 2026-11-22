// What each pet rig calls its motions. Four-legged pets (tools/blender/pet_motions.py): attack / hit / faint / happy / sleep /
// eat. The shark and the star bear (humanoid rig, Tripo website presets): box_01 / cast_a_spell / hit_to_body_01 /
// defeat_02 / cheer / laugh_01 / sit. Play(an, "attack") finds the right state; false when the rig has none.
using UnityEngine;

namespace Lingmu.World
{
    public static class PetClips
    {
        static readonly (string act, string[] states)[] Names =
        {
            ("attack", new[] { "attack", "box_01" }),
            ("skill", new[] { "cast_a_spell", "attack" }),
            ("hit", new[] { "hit", "hit_to_body_01" }),
            ("faint", new[] { "faint", "defeat_02" }),
            ("happy", new[] { "happy", "cheer", "laugh_01" }),
            ("sleep", new[] { "sleep", "sit" }),
            ("eat", new[] { "eat", "sit" }),
        };

        public static string State(Animator an, string act)
        {
            if (!an || !an.runtimeAnimatorController) return null;
            foreach (var (a, states) in Names)
                if (a == act) foreach (var s in states) if (an.HasState(0, Animator.StringToHash(s))) return s;
            return null;
        }

        public static bool Play(Animator an, string act, float fade = 0.08f)
        {
            var s = State(an, act);
            if (s == null) return false;
            an.speed = 1;
            an.CrossFadeInFixedTime(s, fade, 0, 0);
            return true;
        }
    }
}
