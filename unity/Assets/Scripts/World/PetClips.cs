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
            // 12-13 (QW, owner feedback): Idle gestures exit on their own. The tired loop needs an explicit release from battle.
            ("listen", new[] { "listen" }),
            ("stretch", new[] { "stretch" }),
            ("sit", new[] { "sit" }),
            ("dizzy", new[] { "dizzy_idle" }),
            ("victory", new[] { "happy", "cheer" }),
        };

        // 12-13 (QW, owner feedback): Share the foreleg map between the bracing pose and the turning steps. 建议
        internal static (string left, string right) Forelegs(string rig) => rig switch
        {
            "fox" => ("0_Right_Limb_0", "Spine_2"),
            "pup" => ("0_Left_Limb_0", "0_Right_Limb_0"),
            "acorn" => ("UpperArm.L", "UpperArm.R"),
            "shadecat" => ("1_Right_Limb_0", "1_Left_Limb_0"),
            "shark" or "starbear" => ("Left_UpperArm", "Right_UpperArm"),
            _ => (null, null)
        };

        public static string State(Animator an, string act)
        {
            if (!an || !an.runtimeAnimatorController) return null;
            // 12-13 (QX-C, pet motion): The new takes use identical names on upright and four-legged rigs.
            if (act is "tin_lounge" or "tin_tuck" or "tin_pop" or "tin_wobble" or "hit_light" or "hit_heavy" or "startle"
                or "idle_tense" or "idle_soft" or "idle_happy" or "idle_bold" or "idle_shy" or "dizzy_idle")
                return an.HasState(0, Animator.StringToHash(act)) ? act : null;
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
            // 11-28 (2nd round, owner: "步频过快，像开了 2 倍速"): Antigravity remade every walk / run with long, slow strides
            // (walk loop 0.8 s, run loop 0.5 s with a flight phase), measured every frame by Claude (tools/blender/pet_qa.py)
            ["fox"] = (.912f, 5.63f),
            // 12-13 (QW, owner feedback): Shorter contact windows reach the existing catch-up speed without exceeding the playback cap. 建议
            ["pup"] = (1.013f, 5.55f),
            ["acorn"] = (.895f, 5.55f),
            ["shadecat"] = (1.077f, 5.55f),
            ["shark"] = (.977f, 5.814f),       // two-legged
            ["starbear"] = (1.392f, 4.62f),
            ["human"] = (.49f, 1.33f),     // the human forms use the same kind of clips as the hero (PlayerMover walkRef / runRef)
        };
        // 11-28 owner: pets "步频过快，像开了 2 倍速". Following the hero (2.4 m/s) the old short-stride runs played at up to
        // 2.2x. With the long-stride runs a pet following the hero plays its run at about 1.2x; never above the hero's cap.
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

        // 12-12 (QR, review round 9): Follow the accepted step. Limit pose jumps on gait changes without filtering speed twice. 建议
        // 12-13 (QW, owner feedback): Compare state hashes during travel without allocating per frame.
        internal static readonly int MoveId = Animator.StringToHash("Move");
        internal static readonly int SpeedId = Animator.StringToHash("Speed");
        internal const float Stopped = .04f;
        // 12-13 (QW, owner feedback): Ratios of the authored cycle lengths. Unity blends normalized phases, not velocities. 建议
        static (float idle, float run) Periods(string rig) => rig switch
        {
            "fox" => (90f / 22, 12f / 22),
            "pup" => (81f / 20, 12f / 20),
            "acorn" => (78f / 18, 10f / 18),
            "shark" => (84f / 18, 10f / 18),
            "starbear" => (102f / 16, 14f / 16),
            _ => (93f / 20, 12f / 20)
        };

        // 12-13 (QW, owner feedback): Ease into and out of contact. Match the distance of the blend actually being played, including slow approaches. 建议
        internal static void Travel(Animator an, string rig, float v, float height, bool acting)
        {
            if (rig == "human" || height <= 0 || !Ground.TryGetValue(rig ?? "", out var g))
            {
                var (param, rate) = GroundStride(rig, v, height);
                an.SetFloat(SpeedId, Mathf.MoveTowards(an.GetFloat(SpeedId), param, 12 * Time.deltaTime));
                an.speed = acting ? 1 : rate;
                return;
            }
            var (idle, run) = Periods(rig);
            float speed = v <= Stopped ? 0 : v / height;
            float wanted = speed < g.walk ? idle * speed / (idle * speed + g.walk - speed)
                : speed >= g.run ? 2 : 1 + (speed - g.walk) / (speed - g.walk + run * (g.run - speed));
            // 12-13 (QX-C, pet motion): The shark's long walk plant skates when a trace of sprint enters. Carry the first 15% with playback rate. 建议
            if (rig == "shark" && speed >= g.walk && speed <= g.walk * 1.15f) wanted = 1;
            float mix = Mathf.MoveTowards(an.GetFloat(SpeedId), wanted, 12 * Time.deltaTime);
            an.SetFloat(SpeedId, mix);
            float support = mix <= 1 ? mix * g.walk / Mathf.Lerp(idle, 1, mix)
                : Mathf.Lerp(g.walk, run * g.run, mix - 1) / Mathf.Lerp(1, run, mix - 1);
            an.speed = acting || speed == 0 || support == 0 || an.IsInTransition(0)
                ? 1 : Mathf.Clamp(speed / support, .75f, MaxPlayback);
        }

        // 12-13 (QW, owner feedback): Gale keeps its existing pose policy while sharing the measured cycle lengths.
        internal static (float param, float rate) GroundStride(string rig, float v, float height)
        {
            if (v <= Stopped || height <= 0) return (0, 1);
            if (rig == "human" || !Ground.TryGetValue(rig ?? "", out var g)) return Stride(rig, v, height);
            float speed = v / height;
            if (speed <= g.walk * MaxPlayback) return (1, speed / g.walk);
            if (speed >= g.run) return (2, Mathf.Min(speed / g.run, MaxPlayback));

            // 12-13 (QW, owner feedback): Blend distance and duration separately. Avoid holding the low weights where the two stances diverge. 建议
            float ratio = Periods(rig).run;
            float mix = Mathf.Max(.65f, (speed - g.walk) / (speed - g.walk + ratio * (g.run - speed)));
            float reference = Mathf.Lerp(g.walk, ratio * g.run, mix) / Mathf.Lerp(1, ratio, mix);
            return (1 + mix, speed / reference);
        }

        // The guardian's controller exposes the eight authored takes directly. The star bear uses its own equivalents.
        // 12-12 (QT, precision round): Blend battle transitions, keeping explicit normalized-time seeks for the town and initial spawn. 建议
        public static void Guardian(Animator an, string pose, float start = 0, float fade = 0, bool held = false)
        {
            if (!an || !an.runtimeAnimatorController) return;
            int state = Animator.StringToHash("Base Layer." + pose);
            if (!an.HasState(0, state))
            {
                string act = pose switch {
                    "fog_cast" => "skill", "hurt" => "hit", "happy" => "happy",
                    "perch" or "sit_tame" or "calm" => "sleep", _ => null
                };
                state = Animator.StringToHash("Base Layer." + (State(an, act) ?? "Move"));
                if (!an.HasState(0, state)) return;
            }
            // 12-12 (QT, precision round): The incoming state must not release a contact hold. 建议
            an.speed = held ? 0 : 1;
            if (fade > 0) an.CrossFadeInFixedTime(state, fade, 0, 0);
            else an.Play(state, 0, start);
        }

        // 12-12 (QT, precision round): Battle can queue an emote during hit-stop. Other actors keep their ordinary playback. 建议
        public static bool Play(Animator an, string act, float fade = 0.08f, bool held = false)
        {
            var s = State(an, act);
            if (s == null) return false;
            // 12-12 (QT, precision round): Never thaw a locked pair when a second contact requests a new clip. 建议
            an.speed = held ? 0 : 1;
            // 12-13 (QW, owner feedback): Keep action entry inside the short pose blend even when called by older field gestures. 建议
            // 12-13 (QX-C, pet motion): Get the incoming reaction on screen before the first contact peak. 建议
            bool snap = act is "hit" or "hit_light" or "hit_heavy" or "startle" or "tin_pop" or "tin_tuck";
            an.CrossFadeInFixedTime(s, snap ? Mathf.Clamp(fade, 0, .033f) : Mathf.Clamp(fade, .08f, .15f), 0, 0);
            return true;
        }
    }
}
