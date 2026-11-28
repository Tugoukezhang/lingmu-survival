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

        // How fast each rig's walk / run clip carries the body over the ground at playback speed 1, in body heights per second
        // (how fast a planted paw slides back in the in-place clip: tools/blender/pet_qa.py "ground"). Stride() plays the Move
        // state faster or slower with it, so the feet keep pace with the ground instead of skating. Measure again whenever a
        // pet's walk or run is remade; unmeasured rigs use the fallback.
        static readonly System.Collections.Generic.Dictionary<string, (float walk, float run)> Ground = new()
        {
            // 11-28, Antigravity's walk / run redone to the gate (walk >= 0.55, run >= 2.3), measured every frame by Claude
            ["fox"] = (.646f, 2.326f),
            ["pup"] = (.636f, 2.361f),
            ["acorn"] = (.724f, 2.568f),
            ["shadecat"] = (.791f, 2.978f),
            ["shark"] = (.903f, 2.086f),       // two-legged, re-weighted and walk / run redone by Antigravity
            ["starbear"] = (.704f, 2.361f),
            ["human"] = (.49f, 1.33f),     // the human forms use the same kind of clips as the hero (PlayerMover walkRef / runRef)
        };
        // 11-28 owner: pets "步频过快，像开了 2 倍速". Following the hero (2.4 m/s) the short-stride runs played at up to 2.2x;
        // cap them like the hero (GameSession.SwapHero: 1.35x) and accept a little foot slide until the long-stride runs
        // (Antigravity, ground >= 4.5 H/s) are in.
        public const float MaxPlayback = 1.35f;

        // Speed parameter (Move blend tree: idle 0, walk 1, run 2) and playback rate for a pet h metres tall moving at v m/s.
        public static (float param, float rate) Stride(string rig, float v, float h)
        {
            var (gw, gr) = Ground.TryGetValue(rig ?? "", out var g) ? g : (.3f, .9f);
            float walk = gw * h, run = Mathf.Max(gr, gw * 1.5f) * h;
            float walkTop = Mathf.Min(walk * 1.6f, run * .8f), runFrom = run * 1.15f;
            float param = v < walk ? v / walk : v <= walkTop ? 1 : 1 + Mathf.Clamp01((v - walkTop) / Mathf.Max(.01f, runFrom - walkTop));
            float reference = param <= 1 ? walk : Mathf.Lerp(walk, run, param - 1);
            return (param, v > .05f ? Mathf.Clamp(v / reference, .8f, MaxPlayback) : 1);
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
