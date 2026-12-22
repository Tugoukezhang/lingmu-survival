// 12-13 (QX-H, characters): Attach to the Animator itself so Unity dispatches the humanoid IK pass.
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using UnityEngine;

namespace Lingmu.World
{
    // 12-13 (QX-H, characters): Read locomotion, terrain and UI intent after their Update calls. 建议
    [DefaultExecutionOrder(195)]
    public sealed class CharacterLife : MonoBehaviour
    {
        // 12-13 (QX-H, characters): Keep state on the actor, never on shared materials, clips or a pet. 建议
        static readonly int Speed = Animator.StringToHash("Speed");
        static readonly int Move = Animator.StringToHash("Move");
        Animator anim;
        Transform root, head, left, right;
        Transform upperL, upperR, lipNeck, lipChest;
        float armReach;
        PlayerMover hero;
        NpcIdle resident;
        LeadPetFollower pet;
        CompanionActor partner;
        bool feeding, rightSide;
        internal bool Stroking(CompanionActor actor) => partner == actor && !feeding && isActiveAndEnabled;
        internal bool Caring => partner;
        float stroke;
        Vector3 crouch, creep;               // hips forward and down so that the stroking hand reaches; what the arm still lacked
        internal float Bow { get; private set; }      // degrees the trunk bends over the pet; CharacterSprings applies it
        internal float PalmGap { get; private set; } = 1;   // metres between the palm and the coat on the last stroke frame
        Vector3 faceAxis;
        GameSession session;
        Camera cam;
        SkinnedMeshRenderer face;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        Material neutral, smile, surprise, storyFace;
        Blink blink;
        public enum Reaction { Neutral, Smile, Surprise }
        CharacterSprings springs;
        float happyEnd, ahaEnd, greetEnd, giveStart = -10, support;
        public float LookWeight => gazeWeight;
        public int LastGroundedFrame { get; private set; } = -1;
        float gazeWeight, yaw, pitch, talk, angle, turn, lastHeading, pivotTime, lead;
        Vector3? storyTarget;
        bool storySpeaking, phraseBlink;
        float emphasisAt = -10;
        float serving, afterSip;
        Vector3 wristReach, sipReach;
        Transform handL, handR, soupBowl, shell, broth;
        Quaternion shellRest;
        // Residents use generic clips, so OnAnimatorIK never reaches their hands.
        // Unwind only our own last pose when Unity skipped sampling this frame.
        struct Accent
        {
            public Transform bone;
            Quaternion sample, result;
            bool written;

            Vector3 wanted, pose, rate;
            public void Aim(float bend, float twist, float lean) => wanted = new Vector3(bend, twist, lean);
            public void Inhale(float degrees) => wanted.x -= degrees;
            public void Clear() => wanted = pose = rate = default;

            // Blend offsets only. A new clip or page still owns the underlying skeleton.
            public void Settle(Quaternion basis, float ease, float dt)
            {
                if (!bone) return;
                if (ease <= 0) { pose = wanted; rate = default; }
                else if (dt > 0) pose = Vector3.SmoothDamp(pose, wanted, ref rate, ease, 450, dt);
                wanted = default;
                if (pose.sqrMagnitude < .0001f && rate.sqrMagnitude < .01f) { Clear(); return; }
                sample = bone.localRotation;
                bone.rotation = basis * Quaternion.Euler(pose) * Quaternion.Inverse(basis) * bone.rotation;
                result = bone.localRotation;
                written = true;
            }

            public void Restore()
            {
                if (written && bone && bone.localRotation.Equals(result)) bone.localRotation = sample;
                written = false;
            }
        }
        // The old mitten clips drive only Middle. Other tracks can have unrelated
        // offsets (especially Lumi). Start the phalanges in the skin's wrist space
        // and let the clip keep the wrist, sleeve and arm.
        Accent[] knuckles;
        (Transform bone, Vector3 position, Quaternion rotation)[] fingerRest;
        void BindHands(SkinnedMeshRenderer skin)
        {
            var bones = skin.bones;
            var bind = skin.sharedMesh.bindposes;
            if (bones.Length != bind.Length) return;
            var rest = new System.Collections.Generic.List<(Transform, Vector3, Quaternion)>(30);
            var roots = new Accent[8];
            string[] digits = { "Index", "Middle", "Ring", "Pinky", "Thumb" };
            for (int hand = 0; hand < 2; ++hand)
                for (int d = 0; d < digits.Length; ++d)
                {
                    string name = (hand == 0 ? "Left_" : "Right_") + digits[d];
                    foreach (string joint in new[] { "Proximal", "Intermediate", "Distal" })
                    {
                        string id = name + joint;
                        int i = System.Array.FindIndex(bones, t => t && t.name == id);
                        if (i < 0) continue;
                        int parent = System.Array.IndexOf(bones, bones[i].parent);
                        if (parent < 0) continue;
                        Matrix4x4 local = bind[parent] * bind[i].inverse;
                        rest.Add((bones[i], local.GetColumn(3), local.rotation));
                        if (d < 4 && joint == "Proximal") roots[hand * 4 + d].bone = bones[i];
                    }
                }
            foreach (var joint in roots) if (!joint.bone) return;
            fingerRest = rest.ToArray();
            knuckles = roots;
        }

        void GestureHands()
        {
            if (knuckles == null || !anim.isActiveAndEnabled) return;
            foreach (var joint in fingerRest)
                joint.bone.SetLocalPositionAndRotation(joint.position, joint.rotation);
            if (!nearby || reduced) return;
            float beat = talk * Pulse(Time.time - lineStart, .21f, .44f, 1.26f);
            float offer = Mathf.Max(serving, Exchange);
            float response = Pulse(Time.time - reactionStart, .24f, .36f, .94f);
            float ease = tone == Mood.Joy || tone == Mood.Wonder ? -1 : 1;
            for (int k = 0; k <= 4; k += 4)
            {
                var mid = knuckles[k + 1].bone;
                var outwards = mid.position - mid.parent.position;
                var across = knuckles[k].bone.position - knuckles[k + 3].bone.position;
                var up = Vector3.Cross(outwards, across);
                if (up.sqrMagnitude < 1e-10f) continue;
                var frame = Quaternion.LookRotation(outwards, up);
                float sign = k == 0 ? 1 : -1;
                for (int j = 0; j < 4; j++)
                {
                    float fold = 2 + j + beat * ease * (2 + .4f * j) + 2 * response;
                    fold = Mathf.Lerp(fold, 1 + .54f * j, offer);
                    if (habit == Habit.Lumi) fold *= .32f;
                    ref var finger = ref knuckles[k + j];
                    finger.Aim(sign * fold, 0, 0);
                    finger.Settle(frame, .075f + .014f * j, Mathf.Min(Time.deltaTime, .1f));
                }
            }
        }

        Accent spine, chest, sleeve, forearm, otherSleeve, otherForearm;
        enum Habit { None, Granny, Ali, Lumi }
        Habit habit;
        enum Mood { Plain, Wonder, Joy, Thanks, Quiet, Rest }
        Mood tone;
        float storyCueStart;
        Quaternion neck = Quaternion.identity;
        float resting;
        float quietFor, adjust, reactionStart = -5, reactionDelay;
        bool questioning, emphatic, reduced;
        internal float AdjustingStrap => adjust;
        float lineStart, listenStart = -2;
        bool listening;
        Quaternion gaze = Quaternion.identity;
        bool nearby, pending, handIn, human, wroteHead;
        int lastIK = -1;
        Quaternion headSample, headResult;
        struct Foot
        {
            public bool planted, onBall;     // onBall: the weight has rolled off the heel
            public float heading, turn;      // where the boot points in the world, and how far that is from the clip
            public float settle, lean;       // time left of a step on the spot; share of the slope the sole follows
            public Vector3 spot, shift;      // the point that must not slide; how far it moves the ankle off the clip
            public Vector3 goal;
            public Quaternion slope;
            public bool placed;
            public float print, floor;       // height of the ground under the boot, and the same eased
            public Transform thigh, knee;
            public void Clear()
            {
                planted = onBall = placed = false;
                turn = settle = lean = 0;
                shift = default;
                slope = Quaternion.identity;
            }
        }
        Foot l, r;
        float scale = 1;                     // against the 1.35 m the boot was measured at
        float bodyHeight;                    // the model's own offset above the ground it stands on

        // 12-13 (QX-H, characters): Cache all bones and meshes before stepping. The built-in eye swap keeps its own base map. 建议
        public static CharacterLife Bind(Animator animator, Transform actor, PlayerMover player, NpcIdle npc)
        {
            if (!animator || !animator.runtimeAnimatorController) return null;
            if (animator.TryGetComponent(out CharacterLife existing)) return existing;
            var a = animator.gameObject.AddComponent<CharacterLife>();
            a.anim = animator; a.root = actor; a.hero = player; a.resident = npc;
            a.cam = Camera.main; a.session = GameSession.I;
            a.human = animator.isHuman && animator.avatar && animator.avatar.isValid;
            var joints = animator.GetComponentsInChildren<Transform>(true);
            if (a.human)
            {
                a.head = animator.GetBoneTransform(HumanBodyBones.Head);
                if (player)
                {
                    a.lipNeck = animator.GetBoneTransform(HumanBodyBones.Neck);
                    a.lipChest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
                    a.upperL = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                    a.upperR = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                    var elbow = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                    a.handL = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                    var wrist = a.handR = animator.GetBoneTransform(HumanBodyBones.RightHand);
                    if (a.upperR && elbow && wrist)
                        a.armReach = Vector3.Distance(a.upperR.position, elbow.position) + Vector3.Distance(elbow.position, wrist.position);
                }
                a.left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                a.right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                a.l.thigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                a.l.knee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                a.r.thigh = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                a.r.knee = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                a.ClearFeet();
                a.bodyHeight = animator.transform.position.y - actor.position.y;
                if (a.left && a.l.thigh && a.l.knee)
                    a.scale = (Vector3.Distance(a.l.thigh.position, a.l.knee.position) + Vector3.Distance(a.l.knee.position, a.left.position)) / .408f;
            }
            else foreach (var joint in joints)
            {
                switch (joint.name)
                {
                    case "Head": a.head = joint; break;
                    case "Spine": a.spine.bone = joint; break;
                    case "Chest": a.chest.bone = joint; break;
                    case "Left_UpperArm": a.sleeve.bone = joint; break;
                    case "Left_LowerArm": a.forearm.bone = joint; break;
                    case "Right_UpperArm": a.otherSleeve.bone = joint; break;
                    case "Right_LowerArm": a.otherForearm.bone = joint; break;
                }
            }
            // Same resident suffixes as TownArea. Resolve once, before the patrol starts.
            if (npc)
            {
                var id = actor.name;
                if (id.EndsWith("_granny", System.StringComparison.Ordinal)) a.habit = Habit.Granny;
                else if (id.EndsWith("_ali", System.StringComparison.Ordinal)) a.habit = Habit.Ali;
                else if (id.EndsWith("_lumi", System.StringComparison.Ordinal)) a.habit = Habit.Lumi;
            }
            a.reduced = GaleFx.MotionReduced();
            a.reactionDelay = .14f + Mathf.Repeat(actor.position.x * .41f + actor.position.z * .19f, .29f);
            a.blink = actor.GetComponentInChildren<Blink>();
            a.lastHeading = a.ForwardAngle();
            var props = new MaterialPropertyBlock();
            foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin.sharedMesh || skin.name == "far") continue;
                skin.GetPropertyBlock(props);
                props.SetFloat("_Volume", .68f); props.SetFloat("_Soft", .13f);
                props.SetFloat("_Ambient", .46f); props.SetFloat("_Rim", .38f);
                props.SetFloat("_SkyRim", .095f); props.SetFloat("_OutlineWidth", 0);
                skin.SetPropertyBlock(props);
                // 12-13 (QX-H, characters): Only the original big atlas has these UV islands. Keep fallback meshes and far LOD untouched.
                var mat = skin.sharedMaterial;
                if (!a.lips && mat && mat.HasProperty("_Mouth") && mat.GetVector("_Mouth").z > 0)
                {
                    a.lips = skin;
                    if (a.habit != Habit.None) a.BindHands(skin);
                    if ((a.habit == Habit.Ali || a.habit == Habit.Lumi) && a.head)
                    {
                        int bone = System.Array.IndexOf(skin.bones, a.head);
                        if (bone >= 0) a.faceAxis = skin.sharedMesh.bindposes[bone].MultiplyVector(Vector3.down).normalized;
                    }
                    a.speechSurface = skin.sharedMesh.GetBlendShapeIndex("SpeechSurface");
                    a.lidAccent = skin.sharedMesh.GetBlendShapeIndex("LidAccent");
                    a.browLift = skin.sharedMesh.GetBlendShapeIndex("BrowLift");
                    a.browKnit = skin.sharedMesh.GetBlendShapeIndex("BrowKnit");
                    a.cheekLift = skin.sharedMesh.GetBlendShapeIndex("CheekLift");
                    a.jawOpen = skin.sharedMesh.GetBlendShapeIndex("JawOpen");
                    a.expression = props;
                }
                if (!player || a.face || !mat || !mat.HasProperty(BaseMap)) continue;
                var map = mat.GetTexture(BaseMap);
                if (!map || map.name != "H01_hero_big") continue;
                a.face = skin; a.neutral = mat;
                a.smile = a.Expression("H01_hero_big_smile");
                a.surprise = a.Expression("H01_hero_big_surprise");
            }
            if (player && a.session)
            {
                a.pet = a.session.GetComponent<LeadPetFollower>();
                a.session.BattleFinished += a.Victory;
                a.session.ItemGained += a.Picked;
            }
            a.springs = animator.gameObject.AddComponent<CharacterSprings>();
            a.springs.Bind(joints, actor, player, animator, a);
            if (a.human) a.springs.volume = JointVolume.Add(animator);
            return a;
        }

        // 12-13 (QX-H, characters): Allocate once, preserve the actor's toon settings. A Blink material has priority.
        Material Expression(string path)
        {
            var tex = Resources.Load<Texture2D>(path);
            if (!tex) return null;
            var mat = new Material(neutral) { name = path };
            mat.SetTexture(BaseMap, tex);
            mat.SetFloat("_HeroPose", path.EndsWith("_smile", System.StringComparison.Ordinal) ? 3 : 4);
            // Both atlases have open eyes. Keep the same moving irises through the expression change.
            return mat;
        }
        void Display(Material want)
        {
            if (!face || !neutral) return;
            var current = face.sharedMaterial;
            if (!want) want = neutral;
            bool shut = blink && blink.Closed;
            if (shut && (blink.Hold || want == neutral)) return;
            if (!shut && current != neutral && current != smile && current != surprise) return;
            if (current == want) return;
            // The two emotion materials belong to this actor. Keep the mouth through a blink.
            if (want != neutral) want.SetFloat("_Blink", shut ? 1 : 0);
            face.sharedMaterial = want;
        }
        void OnDestroy()
        {
            if (session)
            {
                session.BattleFinished -= Victory;
                session.ItemGained -= Picked;
            }
            if (smile) Destroy(smile);
            if (surprise) Destroy(surprise);
        }

        // 12-13 (QX-H, characters): ApplyChanges removes collected entities but retains the original list of rare tiles. 建议
        void Picked(string item, Vector3 at, int count)
        {
            if (count <= 0 || !(session.Area is ExpeditionArea area)) return;
            var rare = area.Island?.rare;
            if (rare == null) return;
            foreach (var tile in rare)
                if ((HomeIslandLayout.TileToWorld(tile.tx, tile.ty) - at).sqrMagnitude < .0001f)
                { Surprise(); return; }
        }

        // 12-13 (QX-H, characters): Wait for the battle overlay to release the player before starting the smile clock. 建议
        void Victory(BattleSummary result) => pending = result.result is "win" or "caught";
        // 12-13 (QX-H, characters): If a request card covers the pair, start the smile when the actors are visible again.
        internal void HandedIn()
        {
            if (!hero || !hero.Speaker) { handIn = true; return; }
            Smile();
            giveStart = Time.time;
            var receiver = hero.Speaker.GetComponentInChildren<CharacterLife>();
            if (receiver) receiver.giveStart = giveStart + .12f;
        }
        public void Action(string clip)
        {
            greetEnd = 0;
            if (clip == "greet_01") { Smile(); greetEnd = happyEnd; }
            else if (clip == "cheer") Smile();
        }
        // 12-13 (QX-H, characters): A new expression wins over an unfinished one, on the scaled animation clock. 建议
        // Let the hero follow the lens instead of looking down at the pet in the front row.
        public void LookAtLens(float seconds) => greetEnd = Time.time + seconds;

        // A skip can reach the shutter before the first gaze update.
        public void PhotoPose()
        {
            // A skipped ceremony may capture before LateUpdate can select the expression.
            Display(smile);
            if (!head || !root || !anim || !anim.isActiveAndEnabled || !anim.runtimeAnimatorController) return;
            angle = ForwardAngle();
            listening = false;
            gazeWeight = 1;
            yaw = 0;
            pitch = -16;
            gaze = Quaternion.Euler(pitch, 0, 0);
            anim.Update(0);
            if (!human) ApplyHeadPose();
        }

        // Let the second thought arrive after the first punctuation, even for consecutive lines
        // from the same resident. A brief eye closure leads the new shoulder and hand accent.
        // This chapter has captions without a recorded voice track. Keep short closed
        // beats at punctuation and vary the opening within each phrase.
        SkinnedMeshRenderer lips;
        int speechSurface = -1, lidAccent = -1, cheekLift = -1, jawOpen = -1;
        int browLift = -1, browKnit = -1;
        Vector2 relief, brows;
        MaterialPropertyBlock expression;
        string words;
        Vector4 priorSpeech;
        Vector2 gazeShift;
        Vector3 feeling; // Lid squeeze, smile and cheek flush.
        Vector4 priorShift;
        static readonly int IrisAim = Shader.PropertyToID("_IrisAim");
        static readonly int Speech = Shader.PropertyToID("_Speech");

        void React(bool talking)
        {
            if (!nearby || !isActiveAndEnabled || reduced || (hero && serving > 0))
            {
                feeling = Vector3.zero;
                return;
            }
            Vector3 next = default;
            if (talking && !string.IsNullOrEmpty(words))
            {
                float t = Time.time - lineStart;
                // The initial look changes as the listener comes back into focus.
                // Relax a question, soften a laugh, or let concern sink in.
                float second = Pulse(Time.time - emphasisAt + .12f, .32f, .54f, .95f);
                next = tone switch
                {
                    Mood.Wonder => new Vector3(-.75f + .47f * second, -.24f, .11f),
                    Mood.Joy => new Vector3(.96f - .42f * second, .95f - .19f * second, 1),
                    Mood.Thanks => new Vector3(.49f + .22f * second, .54f, .72f),
                    Mood.Quiet => new Vector3(.43f - .52f * second, -.78f - .14f * second, 0),
                    _ => new Vector3(.12f - .19f * second, .10f, .16f)
                };
                float hold = Mathf.Max(.68f, SpeechDuration - .18f);
                next *= Pulse(t, .20f, hold, hold + .56f);
            }
            else if (hero)
            {
                var cue = storyFace ? storyFace : Time.time < ahaEnd ? surprise : Time.time < happyEnd ? smile : null;
                if (cue)
                {
                    float t = storyFace ? Time.time - storyCueStart
                        : cue == smile ? Time.time - happyEnd + 1.55f : Time.time - ahaEnd + .95f;
                    next = cue == smile ? new Vector3(.72f, 0, .84f) * Pulse(t, .32f, .68f, 1.54f)
                        : new Vector3(-.93f, 0, 0) * Pulse(t, .14f, .3f, .84f);
                }
                else if (partner)
                {
                    float t = partner.CareProgress;
                    // Wait for the bite or the raised chin before answering.
                    float reply = Pulse(t - (feeding ? .28f : .10f), .21f, .41f, feeding ? .70f : .86f);
                    next = new Vector3(.82f * reply - .38f * Pulse(t, .09f, .13f, .27f), reply, .86f * reply);
                }
            }
            else if (storyTarget.HasValue && habit != Habit.None && serving == 0)
            {
                float answer = Pulse(Time.time - reactionStart, .24f, .39f, .84f);
                next = (habit == Habit.Granny ? new Vector3(.34f, .37f, .39f)
                    : habit == Habit.Ali ? new Vector3(-.39f, .11f, .08f)
                    : new Vector3(-.28f, .18f, .16f)) * answer;
            }
            if (feeling == next) return;
            float dt = Time.deltaTime;
            feeling.x = Mathf.Lerp(feeling.x, next.x, 1 - Mathf.Exp(-dt * 18));
            feeling.y = Mathf.Lerp(feeling.y, next.y, 1 - Mathf.Exp(-dt * 12));
            feeling.z = Mathf.Lerp(feeling.z, next.z, 1 - Mathf.Exp(-dt * 6));
            if (feeling.sqrMagnitude < .00001f) feeling = Vector3.zero;
        }

        void ShapeFace(Vector4 cue)
        {
            if (cheekLift < 0 || jawOpen < 0) return;
            bool on = nearby && isActiveAndEnabled && !reduced && serving == 0;
            if (browLift >= 0 && browKnit >= 0)
            {
                // Eyes lead the warmer, slower cheek. A question raises the arch,
                // a warning pulls the inner ends together, a smile settles early.
                float wonder = Mathf.Max(0, -feeling.x);
                float worry = Mathf.Clamp01(-1.4f * feeling.y - .65f * wonder);
                float brighten = Mathf.Max(0, feeling.x - .76f * feeling.z);
                float rise = 1.2f * wonder + .45f * worry + .82f * brighten + .92f * gazeShift.y;
                var arch = on ? new Vector2(Mathf.Clamp(rise, -.23f, 1), worry) : default;
                if (arch.x != brows.x) lips.SetBlendShapeWeight(browLift, 100 * arch.x);
                if (arch.y != brows.y) lips.SetBlendShapeWeight(browKnit, 100 * arch.y);
                brows = arch;
            }
            // The chin trails fast syllable changes. A closed syllable can still be smiling.
            float smile = hero ? .92f * feeling.z : Mathf.Clamp(.80f * feeling.y + .19f * feeling.z, -.32f, .90f);
            float open = hero ? Mathf.Max(.29f * cue.y * cue.z, -.88f * feeling.x) : cue.y * cue.z * .86f;
            var next = on ? new Vector2(smile, Mathf.Lerp(relief.y, open, 1 - Mathf.Exp(-21 * Time.deltaTime))) : default;
            if (afterSip > 0 && nearby && isActiveAndEnabled && !reduced)
            {
                // The chin starts back before the cheeks lift. Both settle before the pet interrupts.
                next.x = .37f * Pulse(afterSip, .39f, .45f, .68f);
                next.y = .10f * Pulse(afterSip, .08f, .11f, .27f);
            }
            if (Mathf.Abs(next.y) < .001f) next.y = 0;
            if (next.x != relief.x) lips.SetBlendShapeWeight(cheekLift, 100 * next.x);
            if (next.y != relief.y) lips.SetBlendShapeWeight(jawOpen, 100 * next.y);
            relief = next;
        }

        static readonly int LidOpening = Shader.PropertyToID("_LidOpening");
        static readonly int Curtain = Shader.PropertyToID("_Curtain");
        float lidOpening, curtain;

        internal void OpenForPortrait()
        {
            if (!lips || curtain == 0) return;
            curtain = 0;
            lips.GetPropertyBlock(expression);
            expression.SetFloat(Curtain, 0);
            lips.SetPropertyBlock(expression);
        }

        // Her original crescent lashes remain the top edge of the eye. She opens
        // them to listen and smiles with her eyes shut on a welcome or a bow.
        float GrannyLids(bool talking, bool looking)
        {
            if (!nearby || !isActiveAndEnabled || reduced) return 0;
            float target = looking || talking ? .72f : 0;
            if (talking)
            {
                if (tone == Mood.Wonder) target = 1;
                if (tone == Mood.Quiet) target = .61f;
                if (tone == Mood.Joy || tone == Mood.Thanks) target = 0;
            }
            // Rest the lids at the first pause, then return to the listener.
            float beat = talking ? Time.time - emphasisAt + .1f : Mathf.Repeat(Time.time, 4.65f);
            float close = Pulse(beat, .08f, .125f, .25f);
            return Mathf.MoveTowards(lidOpening, target * (1 - close), Time.deltaTime * (close > 0 ? 12f : 4.8f));
        }

        float SpeechDuration => Mathf.Clamp(words.Length * .17f, .75f, 2.38f);
        static bool Pause(char c) => char.IsPunctuation(c) || char.IsWhiteSpace(c);

        // A single clock owns both the painted contour and its opening. Group fast
        // syllables within a phrase, and keep punctuation clear for a closed mouth.
        Vector4 Syllable(float elapsed)
        {
            float step = SpeechDuration / words.Length;
            float cursor = elapsed / step;
            int index = Mathf.Min((int)cursor, words.Length - 1);
            bool quiet = tone == Mood.Quiet;
            var rest = new Vector4(quiet ? 5 : 1, 0, 1, feeling.y);
            if (Pause(words[index])) return rest;
            int first = index, end = index + 1;
            while (first > 0 && !Pause(words[first - 1])) --first;
            while (end < words.Length && !Pause(words[end])) ++end;
            int count = end - first;
            int beats = Mathf.Clamp(Mathf.RoundToInt(count * step * (questioning ? 4.3f : quiet ? 3.4f : 3.9f)), 1, count);
            float beat = (cursor - first) * beats / count;
            int slot = (int)beat;
            float pulse = Pulse(beat - slot, .42f, .51f, 1);
            if (pulse < .17f) return rest;
            char c = words[first + (int)((slot + .5f) * count / beats)];
            bool round = "我么哦好过多说要做风路走有呜喔咦吗呢".IndexOf(c) >= 0;
            bool warm = tone == Mood.Joy || tone == Mood.Thanks;
            int shape = quiet ? 6 : round ? 4 : warm ? 3 : 2;
            float strength = quiet ? .62f : tone == Mood.Joy ? .98f : tone == Mood.Thanks ? .67f : .80f;
            if (habit == Habit.Granny) strength *= .83f;
            if (slot > 0 && slot + 1 < beats) strength *= .77f;
            return new Vector4(shape, strength * pulse, 1, feeling.y);
        }

        void Articulate(bool talking, bool looking = false)
        {
            if (!lips) return;
            React(talking);
            var cue = Vector4.zero;
            if (talking && !string.IsNullOrEmpty(words))
            {
                float elapsed = Time.time - lineStart;
                if (elapsed >= 0 && elapsed < SpeechDuration) cue = Syllable(elapsed);
            }
            else if (hero && storyTarget.HasValue && (serving > .65f || afterSip > 0))
            {
                // Keep a single painted lip through the blink. A round vowel at zero is still
                // nearly half open, so compress it to a line before relaxing the corners.
                if (afterSip < .18f)
                {
                    float round = .241f * Mathf.SmoothStep(0, 1, (serving - .65f) * 4);
                    cue = new Vector4(4, Mathf.SmoothStep(round, -.79f, afterSip / .18f), 1, 0);
                }
                else
                {
                    float release = Mathf.SmoothStep(0, 1, (afterSip - .18f) / .39f);
                    float lift = reduced ? 0 : .44f * Pulse(afterSip - .2f, .22f, .26f, .47f);
                    cue = new Vector4(1, Mathf.Lerp(-.89f, 0, release), 1, lift - .95f * (1 - release));
                }
            }
            else if (partner && feeling.y > .01f)
                cue = new Vector4(2, feeling.y, Mathf.SmoothStep(0, 1, feeling.y * 1.9f), 0);
            if (!nearby || !isActiveAndEnabled) gazeShift = Vector2.zero;
            // Do not crossfade back to Ali's recessed smile between syllables or speakers.
            if (resident && cue.x == 0 && nearby && isActiveAndEnabled && (talk > 0 || storyTarget.HasValue || habit == Habit.Ali))
                cue = new Vector4(feeling.y < -.3f ? 5 : 1, 0, 1, feeling.y);
            ShapeFace(cue);
            float squeeze = feeling.x;
            if (browLift >= 0 && serving == 0 && !reduced)
                squeeze = Mathf.Clamp(squeeze - 1.3f * gazeShift.y, -1, 1);
            var eyes = new Vector4(gazeShift.x, gazeShift.y, squeeze, feeling.z);
            float lid = habit == Habit.Granny ? GrannyLids(talking, looking) : 0;
            float closing = blink && blink.isActiveAndEnabled && nearby && isActiveAndEnabled ? blink.Curtain : 0;
            if (cue == priorSpeech && eyes == priorShift && lid == lidOpening && curtain == closing) return;
            if (lidAccent >= 0 && priorShift.z != eyes.z)
                lips.SetBlendShapeWeight(lidAccent, 100 * eyes.z);
            if (speechSurface >= 0 && cue.z != priorSpeech.z)
                lips.SetBlendShapeWeight(speechSurface, 100 * cue.z);
            lips.GetPropertyBlock(expression);
            expression.SetVector(Speech, cue);
            expression.SetVector(IrisAim, eyes);
            expression.SetFloat(Curtain, closing);
            curtain = closing;
            if (habit == Habit.Granny) expression.SetFloat(LidOpening, lid);
            lidOpening = lid;
            priorShift = eyes;
            lips.SetPropertyBlock(expression);
            priorSpeech = cue;
        }


        // A passing greeting moves the face only. Patrol, wave and talk focus keep their own clocks.
        float greetingUntil;
        internal void Greet(string line, float until)
        {
            if (reduced || !resident || resident.Speaking || storyTarget.HasValue || string.IsNullOrEmpty(line)) return;
            SpeakLine(line);
            greetingUntil = until;
        }

        void EndLine()
        {
            greetingUntil = 0;
            words = null;
            phraseBlink = questioning = emphatic = false;
            emphasisAt = -10;
        }

        internal void SpeakLine(string line)
        {
            greetingUntil = 0;
            words = line;
            lineStart = Time.time;
            questioning = line.Contains('？') || line.Contains('?');
            emphatic = line.Contains('！') || line.Contains('!');
            // A thank-you or a warning can end with an exclamation too.
            tone = line.Contains("谢") || line.Contains("辛苦") || line.Contains("帮了") ? Mood.Thanks
                : line.Contains("嘘") || line.Contains("小心") || line.Contains("担心") || line.Contains("熄了")
                    || line.Contains("路滑") || line.Contains("着凉") || line.Contains("别淋") ? Mood.Quiet
                : questioning ? Mood.Wonder : emphatic ? Mood.Joy : Mood.Plain;
            float split = SpeechDuration * .5f;
            for (int i = 1; i + 1 < line.Length; ++i)
                if (Pause(line[i]) && (i + .5f) * SpeechDuration / line.Length >= .40f)
                {
                    split = (i + .5f) * SpeechDuration / line.Length;
                    break;
                }
            emphasisAt = lineStart + Mathf.Clamp(split, .40f, 1.75f);
            phraseBlink = true;
            // Reserve the first glance and its phrase break for the actor.
            if (blink && !reduced) blink.DeferUntil(emphasisAt + .32f);
        }

        // Film actors can still listen while their patrol or movement script is paused.
        public void StoryLook(Vector3? point, bool speak, float offer = 0, Reaction faceCue = Reaction.Neutral, float sipRelease = 0)
        {
            var previous = storyFace;
            storyFace = faceCue == Reaction.Smile ? smile : faceCue == Reaction.Surprise ? surprise : null;
            if (previous != storyFace) storyCueStart = Time.time;
            if (!speak || greetingUntil > 0) EndLine();
            // A listener answers a change of speaker just once, not every time the lens pans.
            if (resident && !speak && !reduced && point.HasValue && storyTarget.HasValue
                && (storySpeaking || (point.Value - storyTarget.Value).sqrMagnitude > .49f)
                && Time.time - reactionStart > .85f)
                reactionStart = Time.time + reactionDelay;
            if (!point.HasValue || speak) reactionStart = -5;
            if (hero && blink && serving < .9f && offer >= .9f) blink.CloseForBeat(.21f);
            serving = point.HasValue ? offer : 0;
            afterSip = hero && serving > 0 ? sipRelease : 0;
            if (hero && serving > 0 && !soupBowl && handL && handR && !hero.Acting && hero.HeldTool == null)
            {
                soupBowl = Instantiate(Resources.Load<GameObject>("Vfx/SoupBowl"), root).transform;
                shell = soupBowl.Find("Bowl");
                broth = soupBowl.Find("Broth");
                if (shell) shellRest = shell.localRotation;
            }
            if (soupBowl && serving <= 0)
            {
                Destroy(soupBowl.gameObject);
                soupBowl = shell = broth = null;
                wristReach = sipReach = default;
            }
            // The camera supplies the target every frame. React once when attention changes hands.
            if (hero && point.HasValue && storyTarget.HasValue && (point.Value - storyTarget.Value).sqrMagnitude > .49f)
                listenStart = Time.time;
            storyTarget = point;
            bool next = point.HasValue && speak;
            if (next && !storySpeaking) lineStart = Time.time;
            storySpeaking = next;
        }

        // Follow the pet that was actually touched, even when another one is closer.
        internal void WatchPet(CompanionActor actor, bool bite)
        {
            if (!hero || reduced || !hero.isActiveAndEnabled || hero.Acting || hero.Speaker || hero.HeldTool != null
                || storyTarget.HasValue || Time.time < greetEnd || PlayerMover.LastPush > .1f) return;
            partner = actor;
            feeding = bite;
            PalmGap = 1; creep = default;
            var toPet = partner.transform.position - root.position;
            rightSide = Vector3.Dot(toPet, Vector3.Cross(Vector3.up, hero.VisualForward)) >= 0;
            float gap = Vector3.Angle(hero.VisualForward, toPet);
            if (!bite && actor.Coat && (gap > 40 || gap < 17))
                hero.FaceTowards(root.position + Quaternion.AngleAxis(rightSide ? -27 : 27, Vector3.up) * toPet);
            else if (gap > 52) hero.FaceTowards(partner.transform.position);
        }

        public void Smile() { ahaEnd = 0; happyEnd = Time.time + 1.55f; }
        public void Surprise() { happyEnd = 0; ahaEnd = Time.time + .95f; }
        float ForwardAngle()
        {
            Vector3 f = hero ? hero.VisualForward : root.forward;
            return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        }

        // 12-13 (QX-H, characters): Read the existing prompt, follow the lead companion and let conversation take priority. 建议
        void Update()
        {
            if (!anim || !root) return;
            if (!cam) cam = Camera.main;
            if (hero && !pet && session) session.TryGetComponent<LeadPetFollower>(out pet);
            float dt = Mathf.Min(.05f, Time.deltaTime);
            angle = ForwardAngle();
            float delta = Mathf.DeltaAngle(lastHeading, angle);
            lastHeading = angle;
            bool staged = hero && storyTarget.HasValue;
            bool attend = staged || (hero && hero.Speaker);
            if (attend && !listening) listenStart = Time.time;
            listening = attend;
            float rate = Mathf.Abs(delta) / Mathf.Max(.001f, dt);
            turn = Mathf.MoveTowards(turn, Mathf.InverseLerp(staged ? 90 : 170, staged ? 225 : 420, rate), dt * 12);
            pivotTime += staged ? Mathf.Min(Mathf.Abs(delta), 18) / 145 : dt * 4 * turn;
            if (handIn && hero && (hero.Speaker || hero.isActiveAndEnabled))
            { Smile(); handIn = false; }
            if (pending && hero && hero.isActiveAndEnabled && session && !session.BattleResultOpen && !session.Clock.Paused)
            { Smile(); pending = false; }
            nearby = cam && (cam.transform.position - root.position).sqrMagnitude <= 900 && session && session.Battle == null;
            if (greetingUntil > 0 && (!nearby || Time.time >= greetingUntil || !resident || !resident.isActiveAndEnabled
                || resident.Speaking || session.Clock.Paused)) EndLine();
            if (partner && (!nearby || attend || !partner.Caring || !partner.isActiveAndEnabled || !hero.isActiveAndEnabled
                || hero.Acting || hero.HeldTool != null || PlayerMover.LastPush > .1f || session.Clock.Paused
                || Time.time < greetEnd || (partner.transform.position - root.position).sqrMagnitude > 4))
                partner = null;
            if (!nearby || !head) { Articulate(false); ClearFeet(); gazeWeight = talk = quietFor = adjust = resting = 0; return; }
            if (hero && (!hero.isActiveAndEnabled || hero.Acting || hero.HeldTool != null || attend))
                quietFor = adjust = 0;
            Vector3 target = default;
            bool looking = false;
            bool speaking = false;
            if (storyTarget.HasValue)
            {
                target = storyTarget.Value;
                looking = true;
                speaking = storySpeaking;
            }
            else if (hero)
            {
                var spot = hero.Prompt;
                // 12-13 (QX-H, characters): TalkFocus places the visual pair independently of the gameplay prompt. 建议
                if (hero.Speaker)
                {
                    target = hero.Speaker.position + Vector3.up * .98f;
                    looking = speaking = true;
                }
                else if (partner)
                {
                    float bite = feeding ? Pulse(partner.CareProgress, .20f, .31f, .54f) : 0;
                    target = partner.transform.position + Vector3.up * (partner.BodySize.y * (.75f - .24f * bite));
                    looking = true;
                }
                else if (spot != null)
                {
                    target = spot.pos + Vector3.up * (spot.kind == "npc" ? 1f : .48f);
                    looking = (spot.pos - root.position).sqrMagnitude < 9;
                }
                if (!speaking && !partner && pet && pet.Actor)
                {
                    var p = pet.Actor.transform.position + Vector3.up * .42f;
                    if ((p - root.position).sqrMagnitude < 5 && (!looking || (p-head.position).sqrMagnitude < (target-head.position).sqrMagnitude))
                    { target = p; looking = true; }
                }
                if (hero.Acting && !speaking)
                {
                    if (hero.WorkTarget is Vector3 contact) { target = contact; looking = true; }
                    else looking = false;
                }
                if (Time.time < greetEnd && !speaking) { target = cam.transform.position; looking = true; }
            }
            else if (resident && resident.isActiveAndEnabled && session.player)
            {
                var listener = resident.Listener;
                target = (listener ? listener : session.player).position + Vector3.up * (.73f * GameSession.HeroHeight);
                looking = (session.player.position-root.position).sqrMagnitude <= 9;
                speaking = looking && resident.Speaking;
            }
            float blinkAt = !reduced && tone == Mood.Thanks ? lineStart + (habit == Habit.Ali ? .49f : .60f)
                : !reduced && tone == Mood.Joy ? lineStart + .51f : emphasisAt - .08f;
            if ((storySpeaking || (speaking && !reduced && (tone == Mood.Thanks || tone == Mood.Joy))) && phraseBlink && Time.time >= blinkAt)
            {
                phraseBlink = false;
                if (blink) blink.CloseForBeat(!reduced && tone == Mood.Thanks ? .32f
                    : !reduced && tone == Mood.Joy ? .24f : .115f);
            }
            if (serving > 0) target.y -= serving * .45f;
            else if (speaking && !storyTarget.HasValue) target.y -= Exchange * .41f;
            if (speaking && resident && !storyTarget.HasValue && talk == 0) lineStart = Time.time;
            talk = Mathf.MoveTowards(talk, speaking && (!hero || storySpeaking) ? 1 : 0, dt*5);
            var d = Quaternion.Euler(0, -angle, 0) * (target - head.position);
            float side = Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
            float down = -Mathf.Atan2(d.y, new Vector2(d.x,d.z).magnitude)*Mathf.Rad2Deg;
            looking &= d.sqrMagnitude > .04f && Mathf.Abs(side) < 105;
            // Look into a turn before the stride catches up. Interactions keep their own target.
            bool turning = !storyTarget.HasValue && hero && hero.isActiveAndEnabled && !hero.Acting && !speaking && PlayerMover.LastPush > .1f;
            float ahead = turning ? Mathf.Clamp(delta / Mathf.Max(dt, .001f) * .051f, -25, 25) : 0;
            lead = Mathf.Lerp(lead, ahead, 1 - Mathf.Exp(-dt * (turning ? 18 : 10)));
            float intent = Mathf.SmoothStep(0, 1, Mathf.Abs(lead) / 15f);
            // The eyes find a new speaker before the slower neck turn catches up.
            if (!reduced && (hero || habit != Habit.None))
            {
                Vector2 aim = Vector2.zero;
                if (looking || turning)
                {
                    float dx = (looking ? side : ahead) - yaw * .67f;
                    float dy = looking ? down - pitch * .65f : 0;
                    aim = new Vector2(-Mathf.Clamp(dx * .009f, -.20f, .20f),
                        -Mathf.Clamp(dy * .007f, -.14f, .13f));
                }
                // Follow the carpenter's hands across the span and Lumi's raised cuff.
                if (!looking && resting > 0 && habit != Habit.Granny)
                {
                    float t = resting - (habit == Habit.Ali ? 2.34f : 2.84f);
                    float study = Mathf.SmoothStep(0, 1, t / .35f) * Mathf.SmoothStep(1, 0, (t - 1.05f) / .44f);
                    float across = habit == Habit.Ali ? Mathf.SmoothStep(-.16f, .16f, (t - .43f) / .25f) : .13f;
                    aim = new Vector2(across, -.135f) * study;
                }
                // A single glance per thought. Reacquire the listener before the head settles.
                if (speaking && resident && !string.IsNullOrEmpty(words))
                {
                    float t = Time.time - lineStart;
                    var glance = tone switch
                    {
                        Mood.Wonder => new Vector2(habit == Habit.Lumi ? -.15f : .17f, .09f),
                        Mood.Thanks => new Vector2(0, -.125f),
                        Mood.Joy => new Vector2(0, .055f),
                        Mood.Quiet => new Vector2(-.15f, -.14f),
                        _ => Vector2.zero
                    };
                    if (glance != Vector2.zero)
                    {
                        float delay = tone == Mood.Thanks ? .24f : 0;
                        float turnBack = Mathf.Clamp(emphasisAt - lineStart - delay, .34f, .88f);
                        aim = Vector2.Lerp(aim, glance, Pulse(t - delay, .16f, turnBack, turnBack + .26f));
                    }
                }
                if (adjust > 0) aim = Vector2.Lerp(aim, new Vector2(-.15f, -.14f), adjust);
                if (serving > 0) aim = Vector2.Lerp(aim, new Vector2(0, -.14f), serving);
                if (hero && looking && serving == 0)
                {
                    // Find the eyes first, then glance briefly down as the other person speaks.
                    float listen = listening ? Pulse(Time.time - listenStart - .28f, .16f, .22f, .52f) : 0;
                    aim.y -= .085f * listen;
                    if (partner) aim.y -= .12f * Pulse(partner.CareProgress, .12f, .23f, .54f);
                    aim.y = Mathf.Max(-.22f, aim.y);
                }
                if (habit == Habit.Ali) aim *= .75f;
                if (habit == Habit.Granny) aim *= .85f;
                gazeShift = Vector2.Lerp(gazeShift, aim, 1 - Mathf.Exp(-dt * 19));
            }
            Articulate((speaking && resident) || greetingUntil > 0, looking);
            float fade = 1 - Mathf.Exp(-dt * (9 + 10 * intent));
            yaw = Mathf.Lerp(yaw, Mathf.Lerp(looking ? Mathf.Clamp(side,-46,46) : 0, lead, intent), fade);
            float dip = turning ? Mathf.Lerp(22, 8, Mathf.Clamp01(anim.GetFloat(Speed))) : 22;
            pitch = Mathf.Lerp(pitch, looking ? Mathf.Clamp(down,-20,dip) * (1 - intent) : 0, fade);
            gazeWeight = Mathf.MoveTowards(gazeWeight, looking ? 1 : intent, dt * (4 + 5 * intent));
            // A listening dip follows the eye shift and settles before the next line.
            float beat = Mathf.Clamp01((Time.time - listenStart - .12f) / .67f);
            float nod = listening ? Mathf.Sin(beat * Mathf.PI) : 0;
            // Briefly glance at the strap, keeping conversations and tools in control.
            float lean = partner ? Pulse(partner.CareProgress, .31f, .40f, .84f) : 0;
            gaze = Quaternion.Euler(pitch + 7 * nod * nod + 6 * lean, yaw, (rightSide ? -5 : 5) * lean);
            if (adjust > 0 && !listening && hero && !hero.Acting)
                gaze = Quaternion.Slerp(gaze, Quaternion.Euler(22, 15, -4), adjust * .78f);
        }

        // 12-13 (QX-H, characters): Use the same terrain and dock heights as the existing root correction, plus physical steps. 建议
        internal float Floor(Vector3 p)
        {
            float h = GroundContact.GroundAt(p, out var surface) ? surface : root.position.y;
            if (Physics.Raycast(new Vector3(p.x,h+.25f,p.z),Vector3.down,out var hit,.42f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                && hit.normal.y > .72f && !hit.transform.IsChildOf(root) && Mathf.Abs(hit.point.y-h)<.17f)
                h = Mathf.Max(h,hit.point.y);
            return h;
        }

        void ClearFeet()
        {
            l.Clear();
            r.Clear();
        }

        static Vector3 Level(Vector3 v) => new Vector3(v.x, 0, v.z);

        // 12-22 (Claude, owner: "踮着脚尖跑"): The gait clips (tools/blender/hero_gait.py) roll each boot from heel to toe and carry
        // it back at the pace he moves. Pitch and height therefore always come from the clip. This only keeps the spot that
        // bears the weight still on the ground, first the heel, then the ball, because turns, blends and walls would make
        // it slide. The earlier pin froze the angle a boot landed with for the whole step.
        void Ground(AvatarIKGoal leg, ref Foot foot, bool otherDown, float phase, float duty, float speed, float lift, float ground)
        {
            float dt = Mathf.Min(.05f, Time.deltaTime);
            // The whole body tips into a turn, a start and a stop. The boots do not.
            var upright = Quaternion.FromToRotation(transform.up, Vector3.up);
            Vector3 p = transform.position + upright * (anim.GetIKPosition(leg) - transform.position);
            Quaternion q = upright * anim.GetIKRotation(leg);
            bool still = speed < .04f;
            // Come to rest: a boot left far from its place under the hip takes one small step there, never both at once.
            if (still && turn < .05f && foot.settle <= 0 && foot.planted && otherDown
                && (foot.shift.sqrMagnitude > .055f * .055f || Mathf.Abs(foot.turn) > 30))
                foot.settle = StepTime;
            if (foot.settle > 0)
            {
                foot.settle = still ? Mathf.Max(0, foot.settle - dt) : 0;
                lift = Mathf.Max(lift, .7f * Mathf.Sin(foot.settle * Mathf.PI / StepTime));
            }
            bool planted = (still || Mathf.Abs(phase) <= duty * .5f) && lift < .05f;
            var turned = Quaternion.AngleAxis(foot.turn, Vector3.up) * q;
            float pitch = Mathf.Asin(Mathf.Clamp((q * Vector3.forward).y, -1, 1)) * Mathf.Rad2Deg;
            if (planted)
            {
                if (!foot.planted)
                {
                    foot.heading = angle + foot.turn;
                    foot.onBall = pitch < 2;
                    foot.spot = p + foot.shift + Level(turned * Sole(foot.onBall));
                    foot.print = Print(p + foot.shift, Level(turned * Vector3.forward).normalized, out foot.slope);
                }
                foot.turn = Mathf.Clamp(Mathf.DeltaAngle(angle, foot.heading), -34, 34);
                foot.heading = angle + foot.turn;
                turned = Quaternion.AngleAxis(foot.turn, Vector3.up) * q;
                if (!foot.onBall && pitch < 2)
                {
                    foot.spot += Level(turned * (Sole(true) - Sole(false)));
                    foot.onBall = true;
                }
                var bear = Level(turned * Sole(foot.onBall));
                foot.shift = Vector3.ClampMagnitude(Level(foot.spot - p) - bear, .17f);
                foot.spot = p + foot.shift + bear;
            }
            else
            {
                // Swing back to the clip's own path well before the next contact.
                float keep = Mathf.Exp(-dt * 14);
                foot.shift *= keep;
                foot.turn *= keep;
                turned = Quaternion.AngleAxis(foot.turn, Vector3.up) * q;
            }
            var goal = p + foot.shift;
            if (!planted) foot.print = Mathf.Max(Floor(goal), Floor(goal + Level(turned * Sole(true))));
            // Climb onto the edge of a slab over a few frames instead of popping up by its height.
            foot.floor = foot.placed ? Mathf.Lerp(foot.floor, foot.print, 1 - Mathf.Exp(-dt * 30)) : foot.print;
            foot.placed = true;
            foot.planted = planted;
            foot.lean = Mathf.MoveTowards(foot.lean, planted ? 1 : 0, dt * 11);
            goal.y = foot.floor + p.y - ground + .05f * lift;
            anim.SetIKPositionWeight(leg, 1);
            anim.SetIKPosition(leg, goal);
            anim.SetIKRotationWeight(leg, 1);
            anim.SetIKRotation(leg, Quaternion.Slerp(Quaternion.identity, foot.slope, foot.lean) * turned);
            foot.goal = goal;
        }

        const float StepTime = .2f;
        // Below the ankle, in the frame of the foot goal (z along the boot, y up): the back edge of the heel, and the toe
        // joint the boot rolls over.
        const float Heel = -.061f, Ball = .095f;
        Vector3 Sole(bool ball) => (ball ? new Vector3(0, -.069f, Ball) : new Vector3(0, -.103f, Heel)) * scale;

        // The ground under a whole boot. The sole tilts with a slope. Across the edge of a slab it stays level on the higher side.
        float Print(Vector3 ankle, Vector3 along, out Quaternion slope)
        {
            var across = Vector3.Cross(Vector3.up, along);
            float run = (Ball - Heel) * scale, wide = .08f * scale;
            var centre = ankle + along * ((Ball + Heel) * .5f * scale);
            float m = Floor(centre), h = Floor(centre - along * (run * .5f)), b = Floor(centre + along * (run * .5f)),
                a = Floor(centre - across * (wide * .5f)), c = Floor(centre + across * (wide * .5f));
            slope = Quaternion.identity;
            bool Edge(float near, float far) => Mathf.Abs(m - (near + far) * .5f) > .3f * Mathf.Abs(far - near) + .002f;
            if (Edge(h, b) || Edge(a, c)) return Mathf.Max(m, h, b, a, c);
            float rise = (b - h) / run;
            var normal = (Vector3.up - along * rise - across * ((c - a) / wide)).normalized;
            slope = Quaternion.FromToRotation(Vector3.up, Vector3.RotateTowards(Vector3.up, normal, .3f, 0));
            return m - rise * (Ball + Heel) * .5f * scale;
        }

        // 12-13 (QX-H, characters): Let the pelvis yield on the downhill leg so an extended knee cannot drag a pinned boot. 建议
        float Yield(in Foot foot, Transform ankle)
        {
            if (!foot.planted || !foot.thigh || !foot.knee) return 0;
            var hip = foot.thigh.position;
            var knee = foot.knee.position;
            float length = (hip - knee).magnitude + (knee - ankle.position).magnitude - .003f;
            var d = hip - foot.goal;
            float reach = Mathf.Sqrt(Mathf.Max(0, length * length - d.x * d.x - d.z * d.z));
            return Mathf.Clamp(d.y - reach, 0, .07f);
        }

        // The visible exchange is local to this conversation. Follow the hands down, then
        // return to eye contact without touching prompts, camera framing or item counts.
        float Exchange
        {
            get
            {
                float t = Time.time - giveStart;
                return Mathf.SmoothStep(0, 1, t / .27f) * Mathf.SmoothStep(1, 0, (t - .39f) / .45f);
            }
        }

        // Two strides per clip, phase 0 = the left boot under the hip. +1: the right wrist is in front.
        internal static float Swing(float cycle, float lead = 0) => -Mathf.Sin(cycle * Mathf.PI * 2 + .35f + lead);

        // Share of a stride one boot is on the ground: walk, jog, run (hero_gait.py GAITS "duty").
        static float Duty(float speed) => speed < 1.5f ? Mathf.Lerp(.61f, .46f, (speed - 1) * 2) : Mathf.Lerp(.46f, .34f, (speed - 1.5f) * 2);

        void OffsetHand(AvatarIKGoal hand, Vector3 offset)
        {
            anim.SetIKPositionWeight(hand, 1);
            anim.SetIKPosition(hand, anim.GetIKPosition(hand) + offset);
        }

        // Apply hand recoil only during a confirmed tool contact. Feet remain controlled by locomotion.
        void OnAnimatorIK(int layer)
        {
            if (layer != 0 || !human || !nearby || !head) return;
            if (lastIK != Time.frameCount - 1)
            {
                ClearFeet();
                support = 0;
            }
            lastIK = Time.frameCount;
            stroke = Bow = 0;
            var forward = Quaternion.Euler(0, angle, 0) * Vector3.forward;
            var side = Vector3.Cross(Vector3.up, forward);
            float lift = hero ? hero.WorkLift : 0;
            float elbow = hero ? hero.WorkElbow : 0;
            var balance = hero ? hero.WorkBalance : Vector3.zero;
            if (balance.sqrMagnitude > 0)
                OffsetHand(AvatarIKGoal.LeftHand, side * balance.x + Vector3.up * balance.y + forward * balance.z);
            if (lift > 0 || elbow > 0)
                OffsetHand(AvatarIKGoal.RightHand, Vector3.up * lift + side * elbow);
            else if (soupBowl && armReach > 0 && upperR && upperL)
            {
                var liftReach = (forward * (.79f + .17f * serving)
                    + Vector3.up * (-.39f + .307f * serving)) * armReach;
                float sip = Mathf.SmoothStep(0, 1, (serving - .72f) / .28f);
                wristReach = sipReach == Vector3.zero ? liftReach : Vector3.Lerp(liftReach, sipReach, sip);
                // Move both wrists around the near rim before solving the elbows.
                // Keep the feedback in the level pose so the last frame's pitch never leaks in.
                var rim = RimOffset(forward, .082f + .005f * serving);
                var centre = (upperR.position + upperL.position) * .5f + wristReach
                    + (rim - BowlPitch(forward) * rim);
                anim.SetIKPositionWeight(AvatarIKGoal.RightHand, 1);
                anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, 1);
                // Relax the thumbs onto the outside of the broad rim when lowering the bowl.
                var grip = side * Mathf.Lerp(.130f, .124f, Mathf.SmoothStep(0, 1, serving / .65f));
                anim.SetIKPosition(AvatarIKGoal.RightHand, centre + grip);
                anim.SetIKPosition(AvatarIKGoal.LeftHand, centre - grip);
            }
            else if (!storyTarget.HasValue && Exchange > 0 && (hero ? hero.Speaker != null : resident && resident.Speaking))
            {
                OffsetHand(hero ? AvatarIKGoal.RightHand : AvatarIKGoal.LeftHand,
                    (forward * .17f + Vector3.up * .10f) * Exchange);
            }
            // Keep the work wrist on its clip. A listener can turn chest and neck together.
            float body = hero && hero.HeldTool != null ? 0 : listening ? .23f : .08f;
            anim.SetLookAtWeight(Mathf.Max(gazeWeight, adjust),body,.78f,.65f,.52f);
            anim.SetLookAtPosition(head.position + Quaternion.Euler(0, angle, 0)*gaze*Vector3.forward*2);
            var state = anim.GetCurrentAnimatorStateInfo(0);
            // StoryLook drives an in-place turn while input is disabled. Keep the support leg active.
            if (!left || !right || state.shortNameHash != Move || anim.IsInTransition(0)
                || (hero && (hero.Acting || (!hero.enabled && !storyTarget.HasValue))))
            { ClearFeet(); support = quietFor = adjust = 0; return; }
            float cycle = state.normalizedTime * 2;
            float speed = anim.GetFloat(Speed);
            // the level the clip's soles stand on: the model itself, with the lift GroundContact has given it so far
            float ground = transform.position.y - bodyHeight, duty = Duty(speed);
            float Phase(float shift) => Mathf.Repeat(cycle + shift + .5f, 1) - .5f;
            // Turning on the spot has no clip of its own: pick the boots up in turn.
            float Pick(float shift) => Mathf.Max(0, Mathf.Sin((pivotTime + shift) * Mathf.PI * 2)) * turn * (1 - Mathf.Clamp01(speed));
            Ground(AvatarIKGoal.LeftFoot, ref l, r.planted && r.settle <= 0, Phase(0), duty, speed, Pick(0), ground);
            Ground(AvatarIKGoal.RightFoot, ref r, l.planted && l.settle <= 0, Phase(.5f), duty, speed, Pick(.5f), ground);
            var pelvis = anim.bodyPosition - Vector3.up * Mathf.Max(Yield(l, left), Yield(r, right));
            if (hero)
            {
                // The gait clips carry their own weight shift. Reversing in place has none, and the lifted boot
                // still needs a support leg.
                float stride = Mathf.Clamp01(speed);
                float stance = l.planted == r.planted ? 0 : l.planted ? -1 : 1;
                float pivot = turn * (1 - stride);
                support = Mathf.Lerp(support, stance * .85f * Mathf.Max(pivot, l.settle + r.settle > 0 ? .5f : 0), 1 - Mathf.Exp(-Time.deltaTime * 23));
                float idle = 1 - Mathf.Max(stride, turn);
                // Take a breath, hitch the right strap once, then leave room for look_around.
                bool free = !reduced && !storyTarget.HasValue && !hero.Speaker && hero.HeldTool == null
                    && upperL && upperR && armReach > 0 && Time.time >= greetEnd;
                quietFor = free && speed < .03f && turn < .05f ? quietFor + Time.deltaTime : 0;
                if (partner) quietFor = Mathf.Min(quietFor, .6f);
                float t = quietFor - 1.76f;
                float reach = Mathf.SmoothStep(0, 1, t / .61f) * Mathf.SmoothStep(1, 0, (t - 1.06f) / .72f);
                adjust = free ? Mathf.MoveTowards(adjust, reach, Time.deltaTime * 5) : 0;
                float settle = Mathf.Sin(state.normalizedTime * 2 * Mathf.PI);
                float rest = Mathf.Lerp(.75f * settle + .25f * Mathf.Sin(3 * settle), .88f, adjust);
                // H01's idle holds the pelvis at one height for 368 frames. Settle onto
                // each foot in turn, keeping both world-space pins.
                pelvis += side * (.021f * support - .034f * idle * rest)
                    - Vector3.up * (.032f * hero.Braking + .017f * pivot + .014f * idle * rest * rest);
                // React once to a discovery or good news. The ceremony supplies its own
                // expression clock. Never add movement over work, a hand-off or the bowl.
                bool staged = storyTarget.HasValue && storyFace && serving == 0;
                float startle = 0, cheer = 0;
                if ((free || staged) && !reduced && speed < .03f && hero.HeldTool == null && adjust == 0)
                {
                    float elapsed = Time.time - storyCueStart;
                    if (staged ? storyFace == surprise : Time.time < ahaEnd)
                        startle = Pulse(staged ? elapsed : Time.time - ahaEnd + .95f, .22f, .35f, .86f);
                    if (staged ? storyFace == smile : Time.time < happyEnd)
                        cheer = Pulse(staged ? elapsed : Time.time - happyEnd + 1.55f, .4f, .66f, 1.4f);
                    pelvis += Vector3.up * (.014f * cheer - .012f * startle);
                    if (staged)
                        pelvis += idle * (forward * (.012f * cheer - .014f * startle)
                            + side * (.016f * Mathf.Clamp(yaw / 25, -1, 1) * (cheer + startle)));
                }
                // Let the arms settle at rest. The gait clips swing them on the move.
                if (startle > 0 || cheer > 0 || (stride < 1 && !hero.Speaker && !hero.Acting && hero.HeldTool == null && !storyTarget.HasValue))
                {
                    float brake = hero.Braking;
                    var carry = (forward * .032f + Vector3.up * .026f) * brake;
                    var spread = side * (.024f * pivot + .012f * brake) + forward * (idle * .022f * rest);
                    // Rest the wrist below its shoulder. Let the authored idle take
                    // over before looking around, and leave gestures and tools alone.
                    var rightHand = carry + spread;
                    if (free)
                    {
                        var wrist = anim.GetIKPosition(AvatarIKGoal.RightHand);
                        float settleArm = Mathf.SmoothStep(0, .86f, quietFor / .54f)
                            * Mathf.SmoothStep(1, 0, (quietFor - 5.74f) / .68f);
                        var restHand = upperR.position + armReach *
                            (side * .16f + forward * (.115f + .05f * rest) - Vector3.up * .925f);
                        rightHand = Vector3.Lerp(rightHand, restHand - wrist, settleArm);
                        if (adjust > 0)
                        {
                            var shoulder = (upperR.position + upperL.position) * .5f;
                            float tug = Mathf.SmoothStep(0, 1, (t - .61f) / .2f) * Mathf.SmoothStep(1, 0, (t - .86f) / .34f);
                            var strap = shoulder + armReach * (forward * .45f + side * .37f + Vector3.up * (-.32f + .11f * tug));
                            rightHand = Vector3.Lerp(rightHand, strap - wrist, adjust);
                        }
                        anim.SetIKHintPositionWeight(AvatarIKHint.RightElbow, .75f * Mathf.Max(adjust, settleArm));
                        anim.SetIKHintPosition(AvatarIKHint.RightElbow, upperR.position + armReach *
                            (side * (.29f + .18f * adjust) - Vector3.up - .28f * forward));
                    }
                    var open = side * (.078f * startle + .033f * cheer);
                    var raise = forward * (.065f * startle + .12f * cheer) + Vector3.up * (.061f * startle + .14f * cheer);
                    var leftHand = carry - spread + raise * (.94f - .56f * cheer) - open;
                    if (partner && free && startle == 0 && cheer == 0 && !feeding && partner.Coat)
                    {
                        // Lower the centre of gravity first, while both boots keep their ground pins.
                        float phase = partner.CareProgress;
                        var toward = Vector3.ProjectOnPlane(partner.transform.position - root.position, Vector3.up).normalized;
                        float close = Mathf.SmoothStep(1, 0, (Vector3.ProjectOnPlane(partner.Crown - root.position, Vector3.up).magnitude - .47f) / .24f);
                        float bend = Pulse(phase, .37f, .67f, .98f) * close;
                        // He folds at the hips and gives a little in the knees, instead of tipping over from the ankles.
                        Bow = 19 * bend;
                        anim.bodyRotation = Quaternion.AngleAxis(13 * bend, Vector3.Cross(Vector3.up, toward)) * anim.bodyRotation;
                        crouch = Vector3.Lerp(crouch, Crouch((rightSide ? upperR : upperL).position, toward), bend > .01f ? 1 - Mathf.Exp(-Time.deltaTime * 14) : 1);
                        pelvis += bend * (crouch + creep);
                        stroke = Pulse(phase - .07f, .325f, .585f, .88f) * close;
                        var balanceArm = (rightSide ? upperL : upperR).position + armReach *
                            (side * (rightSide ? -.27f : .27f) - Vector3.up * .91f + forward * .08f);
                        if (rightSide) leftHand = Vector3.Lerp(leftHand, balanceArm - anim.GetIKPosition(AvatarIKGoal.LeftHand), bend);
                        else rightHand = Vector3.Lerp(rightHand, balanceArm - anim.GetIKPosition(AvatarIKGoal.RightHand), bend);
                    }
                    else if (partner && free && startle == 0 && cheer == 0)
                    {
                        // Offer one hand, with the weight over the near boot. Keep the feet planted.
                        float reachPet = Pulse(partner.CareProgress, .32f, .46f, .91f);
                        var toward = Vector3.ProjectOnPlane(partner.transform.position - root.position, Vector3.up).normalized;
                        var dip = toward * .022f - Vector3.up * .032f;
                        pelvis += dip * reachPet;
                        var shoulder = rightSide ? upperR : upperL;
                        var hand = rightSide ? AvatarIKGoal.RightHand : AvatarIKGoal.LeftHand;
                        var goal = shoulder.position + dip + armReach * (toward * .66f - Vector3.up * (feeding ? .56f : .68f));
                        var offer = goal - anim.GetIKPosition(hand);
                        if (rightSide) rightHand = Vector3.Lerp(rightHand, offer, reachPet);
                        else leftHand = Vector3.Lerp(leftHand, offer, reachPet);
                    }
                    OffsetHand(AvatarIKGoal.RightHand, rightHand + raise + open);
                    OffsetHand(AvatarIKGoal.LeftHand, leftHand);
                }
            }
            anim.bodyPosition = pelvis;
            LastGroundedFrame = Time.frameCount;
        }

        // How far the hips go forward and down before this hand can lie on the coat. Worked out from the shoulder he really
        // has: fixed numbers fitted one idle pose, and left the palm 3.5 cm short once his boots stood properly.
        Vector3 Crouch(Vector3 shoulder, Vector3 toward)
        {
            const float ahead = .025f, bow = .13f;               // the bent trunk brings the shoulder this much further
            var wrist = partner.Crown - toward * .035f + Vector3.up * .02f;
            var d = shoulder + toward * (ahead + bow) - wrist;
            float level = Level(d).magnitude, arm = armReach * .965f;
            float more = Mathf.Clamp(level - .86f * arm, 0, .09f);
            level -= more;
            float down = d.y - Mathf.Sqrt(Mathf.Max(0, arm * arm - level * level));
            return toward * (ahead + more) - Vector3.up * Mathf.Clamp(down, .045f, .22f);
        }

        // 12-13 (QX-H, characters): Unwind the accessory offsets first, also when animation is culled.
        void Restore()
        {
            if (springs) springs.Restore();
            otherForearm.Restore(); otherSleeve.Restore();
            forearm.Restore(); sleeve.Restore(); chest.Restore(); spine.Restore();
            if (wroteHead && head && head.localRotation.Equals(headResult)) head.localRotation = headSample;
            wroteHead = false;
        }
        void OnDisable()
        {
            Restore();
            partner = null;
            Display(neutral);
            ClearFeet();
            gazeWeight = talk = turn = lead = support = quietFor = adjust = resting = 0;
            giveStart = -10;
            ClearAccents();
            listening = false;
            StoryLook(null, false);
            words = null;
            Articulate(false);
        }

        // Tilt only the wood and hands. The broth keeps its separate horizontal plane.
        float SipPitch => shell && broth ? Mathf.SmoothStep(0, 1, (serving - .72f) / .28f) : 0;
        Quaternion BowlPitch(Vector3 carry) => Quaternion.AngleAxis(8f * SipPitch, Vector3.Cross(carry, Vector3.up));
        static Vector3 RimOffset(Vector3 carry, float reach) =>
            carry * (reach - .1415f) + Vector3.up * .0769f;

        void LateUpdate()
        {
            Display(storyFace ? storyFace : Time.time < ahaEnd ? surprise : Time.time < happyEnd ? smile : neutral);
            ApplyHeadPose();
            GestureHands();
            // Use the actual line between the wrists. During a quick turn the
            // shoulders can rotate again after the IK targets have been set.
            Vector3 carry = soupBowl ? Vector3.Cross(handR.position - handL.position, Vector3.up).normalized : Vector3.zero;
            var tilt = soupBowl ? BowlPitch(carry) : Quaternion.identity;
            if (soupBowl)
            {
                var wrists = (handL.position + handR.position) * .5f;
                float reach = .082f + .005f * serving;
                if (serving > .55f && lastIK == Time.frameCount && lipChest && lipNeck && upperR && upperL)
                {
                    // H01: barycentric sample of the lower edge of the round vowel on the
                    // skinned cheek. All three bones move relative to the wrists during a nod.
                    var lip = head.TransformPoint(.071999f, .063062f, .050621f) * .722198f
                        + lipNeck.TransformPoint(.107778f, .054540f, .007034f) * .216471f
                        + lipChest.TransformPoint(.116311f, .101548f, -.035546f) * .061331f;
                    // Contact the outside of the rounded rim between the shoulder and the crown.
                    var rim = wrists + tilt * RimOffset(carry, reach);
                    var error = lip - rim;
                    var nominal = (carry * .905f - Vector3.up * .068f) * armReach;
                    sipReach = nominal + Vector3.ClampMagnitude(wristReach + error - nominal, .055f);

                    // The look-at pass finishes after hand IK. Take up its small vertical
                    // residual on both arms now, leaving the larger reach to the IK goals.
                    float contact = Mathf.SmoothStep(0, 1, (serving - .92f) / .08f);
                    float rise = Mathf.Clamp(error.y, -.004f, .004f) * contact;
                    if (Mathf.Abs(rise) > .00001f)
                    {
                        FollowRim(upperL, handL, rise);
                        FollowRim(upperR, handR, rise);
                        wrists = (handL.position + handR.position) * .5f;
                        carry = Vector3.Cross(handR.position - handL.position, Vector3.up).normalized;
                    }
                    // Re-seat the rim after the shoulder adjustment. Limit the slide
                    // in either direction so a nod cannot drive the bowl through the lip.
                    tilt = BowlPitch(carry);
                    float depth = Vector3.Dot(lip - wrists - tilt * RimOffset(carry, reach), carry);
                    reach += Mathf.Clamp(depth, -.0012f, .0012f) * contact;
                }
                soupBowl.position = wrists + tilt * (carry * reach + Vector3.up * .005f);
                if (shell && broth)
                {
                    shell.rotation = tilt * soupBowl.rotation * shellRest;
                    // The food and broth share a horizontal surface 42 mm above the origin.
                    // Shift its centre toward the deep side of the inclined inner wall.
                    broth.position = soupBowl.position + (tilt * Vector3.up - Vector3.up) * .042f
                        - carry * (.005f * SipPitch);
                }
            }
            if (hero && nearby) hero.PoseHands(carry, adjust, !storyTarget.HasValue);
            if (soupBowl && SipPitch > 0 && lastIK == Time.frameCount)
            {
                handL.rotation = tilt * handL.rotation;
                handR.rotation = tilt * handR.rotation;
            }
        }

        // The pet's animated head and the hero's finger pose are both final here.
        // Sample H01 at the pad between wrist and middle knuckle, not the wrist pivot.
        internal void StrokeCoat()
        {
            if (!partner || feeding || !partner.Coat || stroke <= 0 || lastIK != Time.frameCount) return;
            var wrist = rightSide ? handR : handL;
            var upper = rightSide ? upperR : upperL;
            var lower = anim.GetBoneTransform(rightSide ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
            if (!lower || !wrist) return;
            var pad = rightSide ? new Vector3(-.00325f, .03727f, -.01723f) : new Vector3(.00102f, .0343f, .01441f);
            var palm = rightSide
                ? Quaternion.LookRotation(new Vector3(-.021f, .993f, -.119f), new Vector3(-.347f, -.119f, -.930f))
                : Quaternion.LookRotation(new Vector3(.011f, .998f, .061f), new Vector3(0, -.061f, .998f));
            float phase = partner.CareProgress;
            float brush = Mathf.SmoothStep(-1, 1, (phase - .36f) / .33f);
            var crown = partner.Crown;
            float weight = Pulse(phase - .32f, .135f, .24f, .39f);
            var toward = Vector3.ProjectOnPlane(crown - root.position, Vector3.up).normalized;
            var along = Vector3.ProjectOnPlane(crown - upper.position, Vector3.up).normalized;
            var hand = Quaternion.LookRotation(along - Vector3.up * (.10f + .10f * brush), Vector3.down) * Quaternion.Inverse(palm);
            var surface = crown + toward * (.012f * brush);
            var goal = surface + Vector3.up * (.005f - .004f * weight + .064f * (1 - stroke))
                - hand * Vector3.Scale(wrist.lossyScale, pad);

            // Solve the two rigid links with an outward elbow pole. A blocked approach
            // may end short of the coat, but it must never stretch the arm or press air.
            var arm = goal - upper.position;
            float a = Vector3.Distance(lower.position, upper.position);
            float b = Vector3.Distance(wrist.position, lower.position);
            float reach = Mathf.Clamp(arm.magnitude, Mathf.Abs(a - b) + .002f, a + b - .002f);
            var axis = arm.normalized;
            // The idle sways and the pet ducks under the hand. What the arm lacks now, the hips make up on the next frame.
            creep = Vector3.ClampMagnitude(creep + axis * (.6f * stroke * Mathf.Max(0, arm.magnitude - (a + b) * .985f)), .09f);
            var outside = Vector3.Cross(Vector3.up, toward) * (rightSide ? 1 : -1);
            var bend = Vector3.ProjectOnPlane(outside * .67f + Vector3.down - toward * .55f, axis).normalized;
            float mid = (a * a - b * b + reach * reach) / (2 * reach);
            var elbow = axis * mid + bend * Mathf.Sqrt(Mathf.Max(0, a * a - mid * mid));
            var rest = wrist.rotation;
            var first = Quaternion.FromToRotation(lower.position - upper.position, elbow);
            var second = Quaternion.FromToRotation(first * (wrist.position - lower.position), axis * reach - elbow);
            upper.rotation = Quaternion.Slerp(Quaternion.identity, first, stroke) * upper.rotation;
            lower.rotation = Quaternion.Slerp(Quaternion.identity, second, stroke) * lower.rotation;
            wrist.rotation = Quaternion.Slerp(rest, hand, stroke);
            var contact = wrist.TransformPoint(pad);
            PalmGap = Vector3.Distance(contact, goal + hand * Vector3.Scale(wrist.lossyScale, pad));
            float force = weight * Mathf.SmoothStep(1, 0, (Vector3.Distance(contact, surface) - .003f) / .005f);
            if (force > 0 && partner.SoftCrown) partner.Coat.PressFur(contact, force);
        }

        static void FollowRim(Transform shoulder, Transform hand, float rise)
        {
            var arm = hand.position - shoulder.position;
            var grip = hand.rotation;
            shoulder.rotation = Quaternion.FromToRotation(arm, arm + Vector3.up * rise) * shoulder.rotation;
            hand.rotation = grip;
        }

        static float Pulse(float t, float peak, float hold, float end) =>
            Mathf.SmoothStep(0, 1, t / peak) * Mathf.SmoothStep(1, 0, (t - hold) / (end - hold));

        // Lead with the eyes and spine. The second arm follows the first, then settles last.
        void Express(Mood mood, float t, ref Quaternion offset)
        {
            bool granny = habit == Habit.Granny, ali = habit == Habit.Ali;
            float pace = granny ? .86f : ali ? 1.12f : 1;
            t *= pace;
            float lead = Pulse(t, .38f, .72f, 1.52f);
            float follow = Pulse(t - .16f, .45f, .74f, 1.62f);
            Vector3 spine = default, neck = default, l = default, r = default;
            switch (mood)
            {
                case Mood.Wonder:
                    // Offer one hand, pause with the head over the opposite shoulder.
                    spine = new Vector3(6, ali ? -9 : 6, -4) * lead;
                    neck = new Vector3(-7, 0, granny ? 9 : ali ? -10 : 14) * follow;
                    r = new Vector3(ali ? 34 : 22, granny ? 32 : 49, ali ? 18 : 5) * lead;
                    l = new Vector3(8, ali ? 27 : 10, 4) * follow;
                    break;
                case Mood.Joy:
                    // Granny welcomes with both hands, Ali throws one high, Lumi draws hers in.
                    spine = new Vector3(-4, 5, ali ? -6 : 3) * lead;
                    neck = new Vector3(6, -6, granny ? 2 : 6) * follow;
                    l = new Vector3(granny ? 26 : ali ? 49 : 18, ali ? 56 : 37, granny ? 22 : ali ? 18 : -7) * lead;
                    r = new Vector3(ali ? 14 : 22, granny ? 30 : 42, granny ? 21 : ali ? 9 : -8) * follow;
                    break;
                case Mood.Thanks:
                    // Hands draw together before the bow. Ali's is short, Granny's deeper.
                    spine = new Vector3(granny ? 11 : 7, 0, ali ? 4 : 0) * follow;
                    // The bow starts in the chest. Keep the face visible above the hands.
                    neck = new Vector3(granny ? 4 : ali ? -1 : 1, 0, granny ? -3 : 3) * follow;
                    l = new Vector3(13, ali ? 42 : 32, -15) * lead;
                    r = new Vector3(10, ali ? 16 : 35, -13) * lead;
                    break;
                case Mood.Quiet:
                    spine = new Vector3(5, -6, 2) * lead;
                    // Ali's idle clip already drops his chin. Let the eyes lead a quiet aside.
                    neck = new Vector3(ali ? -10 : 1, 6, -4) * follow;
                    // Lumi's fingertips should clear her mouth even from the side.
                    r = (habit == Habit.Lumi ? new Vector3(5, 24, -6) : new Vector3(12, ali ? 21 : 46, -8)) * follow;
                    break;
                case Mood.Rest:
                    // After a longer pause: loosen the shoulders, bask or peer into the distance.
                    if (ali)
                    {
                        spine = new Vector3(-6, 12, -6) * lead;
                        l = new Vector3(-9, 8, 24) * lead;
                        r = new Vector3(8, 18, 19) * follow;
                    }
                    else if (granny)
                    {
                        neck = new Vector3(-10, 12, -7) * lead;
                        r = new Vector3(12, 33, -9) * follow;
                    }
                    else
                    {
                        spine = new Vector3(5, -14, -4) * lead;
                        neck = new Vector3(-13, -6, 2) * follow;
                        r = new Vector3(28, 39, 8) * follow;
                    }
                    break;
            }
            // Lumi's wide cuffs already sit high. Clear her glasses and lips.
            if (habit == Habit.Lumi)
            {
                l.x *= .68f; l.y *= .69f;
                r.x *= .6f; r.y *= .64f;
            }
            chest.Aim(spine.x, spine.y, spine.z);
            offset *= Quaternion.Euler(neck);
            sleeve.Aim(-l.x, 0, -l.z);
            forearm.Aim(-l.y, 0, 0);
            otherSleeve.Aim(-r.x, 0, r.z);
            otherForearm.Aim(-r.y, 0, 0);
        }

        // The spine pivots above the pelvis. Both feet and the navigation root keep
        // their authored positions. Move over the loaded side before the arm reaches.
        void ShiftWeight(float t, float listen, bool talking)
        {
            float direction = Mathf.Clamp(yaw / 26, -1, 1);
            if (talking)
            {
                float press = Pulse(t, .24f, .58f, 1.32f);
                float release = Pulse(t - .67f, .48f, .62f, 1.45f);
                bool joy = tone == Mood.Joy, thanks = tone == Mood.Thanks;
                float side = joy ? -1 : tone == Mood.Wonder ? 1 : habit == Habit.Lumi ? -.62f : .54f;
                float tilt = (thanks ? .25f : 1) * side * (4.6f * press - 1.8f * release);
                spine.Aim((joy ? -1.6f : 2.6f) * press, 3 * direction * press, -tilt);
            }
            else if (listen > 0)
            {
                // Follow the new voice, then a small reply after the initial glance.
                spine.Aim(3.7f * listen, 6 * direction * listen, -4 * direction * listen);
                if (habit == Habit.Granny)
                    forearm.Aim(-17 * listen, 0, -4 * listen);
                else if (habit == Habit.Ali)
                    otherForearm.Aim(-24 * listen, 0, 5 * listen);
                else
                {
                    sleeve.Aim(-9 * listen, 0, 6 * listen);
                    forearm.Aim(-23 * listen, 0, 0);
                }
            }
        }

        void ClearAccents()
        {
            neck = Quaternion.identity;
            if (knuckles != null) for (int i = 0; i < knuckles.Length; ++i) knuckles[i].Clear();
            spine.Clear(); chest.Clear(); sleeve.Clear(); forearm.Clear(); otherSleeve.Clear(); otherForearm.Clear();
        }

        void ApplyHeadPose()
        {
            Restore();
            if (!head || !nearby || !anim || !anim.isActiveAndEnabled) { ClearAccents(); return; }
            if (lastIK == Time.frameCount && talk <= 0) return;
            headSample = head.localRotation;
            Quaternion offset = lastIK == Time.frameCount ? Quaternion.identity : Quaternion.Slerp(Quaternion.identity,gaze,gazeWeight*.7f);
            // Weight shift, then forearm, then a release. Use the speech clock, not a looping idle.
            float phrase = storySpeaking || (resident && !reduced && talk > 0 && !string.IsNullOrEmpty(words))
                ? Time.time - emphasisAt : -1;
            float accent = Mathf.SmoothStep(0, 1, phrase / .32f) * Mathf.SmoothStep(1, 0, (phrase - .38f) / .52f);
            float reply = Time.time - reactionStart;
            float listen = Mathf.SmoothStep(0, 1, reply / .23f) * Mathf.SmoothStep(1, 0, (reply - .25f) / .44f);
            if (listen > 0) offset *= Quaternion.Euler(7 * listen, 0, -3 * listen);
            if (talk > 0)
            {
                // A short nod at the start of the line, then let the authored gesture speak.
                float t = Time.time - lineStart;
                float nod = (storyTarget.HasValue ? 7f : 5f) * Mathf.Sin(9 * t) * Mathf.Exp(-3 * t);
                float tilt = 3f * Mathf.SmoothStep(0, 1, t / .38f) * Mathf.SmoothStep(1, 0, (t - .62f) / .8f);
                // Lift the chin on a question. A call gets a short downbeat instead.
                float inflection = !reduced && tone != Mood.Plain ? .4f * accent : accent;
                offset *= Quaternion.Euler(talk * nod + (emphatic ? 4 : -6) * inflection, 0,
                    talk * tilt + (questioning ? 8 : -5) * inflection);
            }
            var facing = Quaternion.Euler(0,angle,0);
            if (!human && resident)
            {
                // Let a sentence open the elbow once. Do not add a second wave over the happy clip.
                float t = Time.time - lineStart;
                float beat = talk * Mathf.SmoothStep(0, 1, t / .34f) * Mathf.SmoothStep(1, 0, (t - .51f) / .65f);
                float give = storyTarget.HasValue ? serving : resident.Speaking ? Exchange : 0;
                bool movingArms = anim.GetCurrentAnimatorStateInfo(0).shortNameHash == Move && !anim.IsInTransition(0);
                bool personal = habit != Habit.None && !reduced && movingArms && anim.GetFloat(Speed) < .03f;
                // A longer pause allows a second pose. Walking, greetings and hand-offs take priority.
                bool free = personal && !storyTarget.HasValue && resident.isActiveAndEnabled && !session.Clock.Paused
                    && talk == 0 && give == 0 && turn < .05f;
                resting = free ? resting + Time.deltaTime : 0;
                float wait = resting - (habit == Habit.Granny ? 2 : habit == Habit.Ali ? 2.5f : 3);
                float idle = Mathf.SmoothStep(0, 1, wait / .58f) * Mathf.SmoothStep(1, 0, (wait - .86f) / .74f);
                float lift = Mathf.Max(give, beat * .44f + (emphatic ? .94f : .72f) * accent);
                bool talking = storyTarget.HasValue ? storySpeaking : resident.Speaking;
                bool express = talking && tone != Mood.Plain && !string.IsNullOrEmpty(words);
                bool linger = free && wait > 3.38f && wait < 5.8f;
                if (personal && give == 0 && (express || linger))
                {
                    Express(linger ? Mood.Rest : tone, linger ? wait - 3.38f : t, ref offset);
                }
                else if (idle > 0 || lift > 0 || listen > 0)
                {
                    bool reverse = questioning && otherSleeve.bone && otherForearm.bone && give == 0;
                    float hand = reverse ? -1 : 1;
                    float bend = 6 * lift + 2.5f * listen, twist = hand * (-5 * lift - 5 * accent), lean = hand * 3 * lift;
                    float follow = Mathf.SmoothStep(0, 1, (phrase - .08f) / .28f);
                    float armLift = 28 * lift, elbow = 38 * lift + 17 * follow * accent, spread = -5 * lift;
                    float second = 0, open = 0;
                    if (personal)
                    {
                        // Keep the other hand behind the first. The bowl and exchange still use their own reach.
                        float show = (1 - Mathf.SmoothStep(0, 1, give * 3)) * Mathf.Max(beat, accent);
                        float late = idle * Mathf.SmoothStep(0, 1, (wait - .18f) / .51f)
                            + show * Mathf.SmoothStep(0, 1, (t - .12f) / .37f);
                        if (habit == Habit.Granny)
                        {
                            // Check the apron, then open the other palm to welcome a visitor.
                            bend += 7 * idle; twist += 5 * idle;
                            offset *= Quaternion.Euler(9 * idle, -8 * idle, 5 * (show + listen));
                            armLift += 16 * idle; elbow += 27 * idle; spread -= 14 * idle;
                            second = .70f * late; open = 8 * show - 13 * idle;
                        }
                        else if (habit == Habit.Ali)
                        {
                            // A carpenter judging a span. Set one end, then mark the width with the other hand.
                            twist -= 9 * idle; lean -= 4 * idle;
                            offset *= Quaternion.Euler(-7 * show - 4 * listen, 12 * idle - 19 * late, -5 * idle);
                            armLift += 25 * idle; elbow += 44 * idle; spread += 13 * idle + 14 * show;
                            second = late; open = 16 * late;
                        }
                        else
                        {
                            // Study a small detail with a tipped head and one forearm drawn in under the bow.
                            bend += 8 * idle; lean += 6 * idle;
                            offset *= Quaternion.Euler(5 * idle, 9 * idle, 12 * idle + 9 * listen + 5 * show);
                            armLift += 8 * idle; elbow += 31 * late; spread -= 6 * idle;
                        }
                    }
                    chest.Aim(bend, twist, lean);
                    if ((lift > 0 || idle > 0) && movingArms)
                    {
                        ref var arm = ref (reverse ? ref otherSleeve : ref sleeve);
                        ref var lower = ref (reverse ? ref otherForearm : ref forearm);
                        arm.Aim(-armLift, 0, -hand * spread);
                        lower.Aim(-elbow, 0, hand * 11 * lift);
                        if (second > 0)
                        {
                            ref var upper = ref (reverse ? ref sleeve : ref otherSleeve);
                            ref var lowerOther = ref (reverse ? ref forearm : ref otherForearm);
                            upper.Aim(-23 * second, 0, hand * open);
                            lowerOther.Aim(-42 * second, 0, -hand * 6 * second);
                        }
                    }
                }
                // Keep momentum on a cut, even between a personal gesture and a plain reply.
                // The neck catches the gaze, then the chest, then the hands come to rest.
                float dt = Mathf.Min(Time.deltaTime, .1f);
                bool ease = !reduced && habit != Habit.None && give == 0;
                if (ease && talking && movingArms) chest.Inhale(2.8f * Pulse(t, .13f, .17f, .5f));
                neck = ease ? Quaternion.Slerp(neck, offset, 1 - Mathf.Exp(-23 * dt)) : offset;
                offset = neck;
                if (personal && give == 0 && storyTarget.HasValue) ShiftWeight(t, listen, talking && !string.IsNullOrEmpty(words));
                spine.Settle(facing, ease ? .12f : 0, dt);
                chest.Settle(facing, ease ? .072f : 0, dt);
                sleeve.Settle(facing, ease ? .09f : 0, dt);
                forearm.Settle(facing, ease ? .108f : 0, dt);
                otherSleeve.Settle(facing, ease ? .09f : 0, dt);
                otherForearm.Settle(facing, ease ? .108f : 0, dt);
            }
            head.rotation = facing * offset * Quaternion.Inverse(facing) * head.rotation;
            // The idle clip can already be looking down when a speaking bow starts.
            // Limit the combined pitch, retaining the original roll and the direction of his glance.
            if (talk > 0 && !reduced && faceAxis != Vector3.zero)
            {
                var front = head.TransformDirection(faceAxis);
                float down = Vector3.Angle(Vector3.up, front) - 90;
                float excess = down - (habit == Habit.Ali ? 15 : 18);
                if (excess > 0)
                    head.rotation = Quaternion.AngleAxis(excess * .81f * talk, Vector3.Cross(front, Vector3.up)) * head.rotation;
            }
            headResult = head.localRotation; wroteHead = true;
        }
    }
}
