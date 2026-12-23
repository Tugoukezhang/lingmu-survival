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
            ("sit", new[] { "sit_idle", "sit" }),   // 12-23 (Claude): four-legged pets sit until they are called, the upright two get up again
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

        // 12-22 (Claude, owner: "动起来很死板"): walk, trot and gallop (the two upright pets: walk, jog, run), authored in
        // tools/blender/pet_gait.py, whose GAITS holds the same numbers; the shadow cat's are divided by its .873 height here.
        // speed: body heights a second at normal playback, where the paws stand still on the ground; frames: 1/30 s, one stride.
        static readonly System.Collections.Generic.Dictionary<string, Gait[]> Gaits = new()
        {
            ["fox"] = Set(102, (.92f, 15), (2.05f, 12), (4.05f, 12)),
            ["pup"] = Set(94, (.92f, 16), (2.05f, 12), (4.05f, 12)),
            ["acorn"] = Set(97, (.60f, 11), (1.60f, 9), (3.30f, 10)),
            ["shadecat"] = Set(118, (.985f, 17), (2.234f, 12), (4.296f, 12)),
            ["shark"] = Set(102, (.60f, 13), (1.65f, 11), (3.30f, 9)),
            ["starbear"] = Set(112, (.70f, 15), (1.75f, 12), (3.20f, 11)),
        };

        // 12-22 (Claude): how big a pet stands outside the arena, in metres for one unit of its model. A young pet is one unit tall,
        // the shadow cat .873. The grown form is the same animal, bigger; growth from the approved design (evo_design.md). 建议
        public static float Body(string species, bool grown) => species switch
        {
            "fox" => .55f, "pup" => .52f, "acorn" => .47f, "shark" => .60f, "starbear" => .63f, "shadecat" => .61f, _ => .55f
        } * (!grown ? 1 : species switch { "pup" or "shadecat" => 1.25f, "acorn" => 1.20f, "shark" => 1.30f, "starbear" => 1.28f, _ => 1.22f });
        public static float Height(string species, bool grown) => Body(species, grown) * (species == "shadecat" ? .873f : 1);

        static Gait[] Set(float idle, (float v, float n) walk, (float v, float n) trot, (float v, float n) run) =>
            new Gait[] { new(0, 0, idle), new(1, walk.v, walk.n), new(1.5f, trot.v, trot.n), new(2, run.v, run.n) };
        // the human forms use the same kind of clips as the old hero
        static readonly Gait[] Human = { new(0, 0, 368), new(1, .49f, 56), new(2, 1.33f, 30) };
        internal static Gait[] GaitsOf(string rig) => rig != null && Gaits.TryGetValue(rig, out var set) ? set : Human;

        // 11-28 owner: pets "步频过快，像开了 2 倍速". Above this the body outruns the paws a little instead.
        public const float MaxPlayback = 1.5f;

        internal static readonly int MoveId = Animator.StringToHash("Move");
        internal static readonly int SpeedId = Animator.StringToHash("Speed");
        internal const float Stopped = .04f;

        // Animals change gait instead of mixing two: halfway between a trot and a gallop the legs of a blend cancel each other
        // out. The change comes a little before midway (as a ratio), so that steps get longer rather than hurried, and later on
        // the way up than on the way down. Below a walk the stride shortens into standing.
        static float Pick(Gait[] set, float speed, float now)
        {
            if (speed <= 0) return 0;
            if (speed < set[1].speed) return Gait.Blend(set, speed);
            int i = 1;
            while (i < set.Length - 1 && speed > Mathf.Sqrt(set[i].speed * set[i + 1].speed) * (now > set[i].at + .01f ? .85f : 1)) i++;
            return set[i].at;
        }

        static float Rate(Gait[] set, float speed, float blend) =>
            speed > 0 && blend > 0 ? Mathf.Clamp(speed / Mathf.Max(.01f, Gait.Pace(set, blend)), .6f, MaxPlayback) : 1;

        // The Move tree (idle 0, walk 1, trot 1.5, run 2) and the playback rate for a pet `height` metres tall doing v m/s.
        internal static void Travel(Animator an, string rig, float v, float height, bool acting)
        {
            var set = GaitsOf(rig);
            float speed = v <= Stopped || height <= 0 ? 0 : v / height, now = an.GetFloat(SpeedId);
            // through a gait change in an eighth of a second; stand still the moment the body does
            float mix = Mathf.MoveTowards(now, Pick(set, speed, now), (speed == 0 || now < 1 ? 12 : 4) * Time.deltaTime);
            an.SetFloat(SpeedId, mix);
            an.speed = acting || an.IsInTransition(0) ? 1 : Rate(set, speed, mix);
        }

        // The same for the slingshot field, which eases the parameter and applies the playback itself.
        internal static (float param, float rate) GroundStride(string rig, float v, float height, float now)
        {
            var set = GaitsOf(rig);
            float speed = v <= Stopped || height <= 0 ? 0 : v / height, param = Pick(set, speed, now);
            return (param, Rate(set, speed, param));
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
            // 12-23 (Claude): lying or sitting down takes a moment, now that the body really goes to the ground
            bool down = act is "sleep" or "sit";
            an.CrossFadeInFixedTime(s, snap ? Mathf.Clamp(fade, 0, .033f) : down ? .34f : Mathf.Clamp(fade, .08f, .15f), 0, 0);
            return true;
        }
    }
}
