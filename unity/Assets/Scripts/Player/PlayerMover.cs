using System.Collections.Generic;
using Lingmu.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Lingmu.Player
{
    public class PlayerMover : MonoBehaviour
    {
        public IslandWalkMap map;
        public Transform cameraTransform, model;
        public float speed = 170f / 48f;
        public static Vector2 Stick;
        public static float LastPush;
        public static float SpeedMultiplier = 1f;
        public float walkRef = .66f, runRef = 1.8f, maxPlayback = 2.1f;   // walkRef, runRef: only a stand-in model without the hero's gaits
        Gait[] gaits;
        public Vector3 Facing => Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        public bool Acting => Time.time < actionUntil;
        internal bool Gesturing { get; private set; }                      // he stands and waves or cheers (World/Acting.cs); no clip of its own
        public string HeldTool => held ? heldKey : null;

        FootDust dust;
        float walk, bob, yaw, bank, spring, springV, previousPush;
        Lingmu.World.Performance stage;
        Animator animator;
        float actionUntil = -1, nextFrom, nextHold, turnTo = float.NaN, frozenUntil;
        string nextAction;
        Vector3 stepFrom, stepTo, bindPos, bindScale;
        float stepStart = -1, stepTime;
        Quaternion baseRotation = Quaternion.identity;
        GameObject held;
        string heldKey;
        Quaternion heldAlign;
        Vector3 heldScale, tipLocal, canHandle;
        float appear;
        float strikeTime = -1, surfaceY;
        Vector3 workPoint;
        // Cache the contact while the tree or ore still exists. Keep watching through the first recoil.
        internal Vector3? WorkTarget => held && strikeTime >= 0 && Time.time <= strikeTime + .32f ? workPoint : null;
        internal float Braking => Mathf.Clamp01(-8 * spring);
        public void WorkSurface(GameObject target, float delay)
        {
            strikeTime = Time.time + delay;
            surfaceY = transform.position.y + .36f;
            if (heldKey == "tool_pickaxe")
                surfaceY = Mathf.Clamp(ModelLibrary.Bounds(target).max.y - .04f,
                    transform.position.y + .24f, transform.position.y + .65f);
            workPoint = target.transform.position;
            workPoint.y = surfaceY;
        }
        // Lift the hand slightly as the blow stops. The built-in arm solver keeps the elbow connected.
        internal float WorkLift
        {
            get
            {
                if (strikeTime < 0 || !held) return 0;
                float t = Time.time - strikeTime;
                return (heldKey == "tool_pickaxe" ? .115f : .05f)
                    * Mathf.SmoothStep(0, 1, (t + .045f) / .17f) * Mathf.SmoothStep(1, 0, (t - .24f) / .42f);
            }
        }
        // Open the elbow slightly in the approach, then clear the head on recoil.
        // The hand reaches its authored hit position at the instant the gameplay cue lands.
        internal float WorkElbow
        {
            get
            {
                if (!held || strikeTime < 0) return 0;
                float t = Time.time - strikeTime;
                float open = Mathf.SmoothStep(0, 1, (t + .28f) / .14f)
                    * Mathf.SmoothStep(1, 0, (t + .14f) / .12f);
                return .053f * open + .032f * Mathf.SmoothStep(0, 1, (t - .055f) / .12f)
                    * Mathf.SmoothStep(1, 0, (t - .19f) / .24f);
            }
        }
        // H01's off hand is free in both swings. Reach while winding up and
        // draw it clear as the tool falls, without changing the striking wrist.
        internal Vector3 WorkBalance
        {
            get
            {
                if (!held || strikeTime < 0) return Vector3.zero;
                float t = Time.time - strikeTime;
                float wind = Mathf.SmoothStep(0, 1, (t + .30f) / .13f) * Mathf.SmoothStep(1, 0, (t + .17f) / .15f);
                float counter = Mathf.SmoothStep(0, 1, (t + .14f) / .19f) * Mathf.SmoothStep(1, 0, (t - .05f) / .34f);
                return new Vector3(-.068f * counter, .038f * wind + .054f * counter, .044f * wind - .082f * counter);
            }
        }

        Transform hand, handMid, handIndex, handLittle, forearm;
        Fingers leftFingers, rightFingers;
        const float PickGrip = .58f, CanGrip = .22f;
        float grasp, gripWidth, relaxedHands;
        ToolTrail trail;
        // 12-13 (QX-H, characters): Consume the already chosen interaction instead of scanning the scene twice.
        Lingmu.UI.GameUI hud;
        internal Lingmu.Game.Spot Prompt => hud && hud.isActiveAndEnabled ? hud.CharacterPrompt : null;
        // Whom he listens to. The page has taken the input away by then, so the stance changes here.
        Transform speaker;
        internal Transform Speaker { get => speaker; set { if (speaker == value) return; speaker = value; if (!Acting && HeldTool == null) Attend(value); } }
        // Into the stance of a talk or a scene, and out of it.
        internal void Attend(bool on)
        {
            if (!animator || !animator.isActiveAndEnabled) return;
            if (on) Lingmu.Game.NpcIdle.Attend(animator); else animator.CrossFadeInFixedTime(MoveState, .3f, 0);
            stage?.Forget();
        }
        internal Vector3 VisualForward => model ? model.rotation * (Quaternion.Inverse(baseRotation) * Vector3.forward) : Facing;
        CharacterLife life;
        System.Func<Vector3, bool> fits;
        IslandWalkMap fitMap;
        bool pivot;
        float drive;
        static readonly int SpeedParam = Animator.StringToHash("Speed");
        static readonly Dictionary<string, float> Length = new Dictionary<string, float> {
            // docs/28 #5: axe and pick ~25% bigger, hoe ~15% (Luma Island's chunky tools read at phone size)
            {"tool_axe",.55f}, {"tool_pickaxe",.57f}, {"tool_hoe",.9f}, {"tool_net",.66f}, {"tool_can",.34f}
        };

        void Start()
        {
            if (!model) return;
            animator = model.GetComponentInChildren<Animator>();
            baseRotation = model.localRotation; bindPos = model.localPosition; bindScale = model.localScale;
            // 12-13 (QX-H, characters): Awake has already swapped in H01. Use the measured contact velocity of its feet. 建议
            hud = FindAnyObjectByType<Lingmu.UI.GameUI>();
            life = CharacterLife.Bind(animator, transform, this, null);
            stage = animator && animator.isHuman ? new Lingmu.World.Performance(animator) : null;
            gaits = animator && animator.isHuman ? Gait.Hero : new Gait[] { new(0, 0, 368), new(1, walkRef, 56), new(2, runRef, 30) };
            if (animator && animator.isHuman)
            {
                leftFingers = new Fingers(animator, false);
                rightFingers = new Fingers(animator, true);
            }
        }
        public bool PlayAction(string clip, float from, float hold, string then = null, float thenFrom = 0,
            float thenHold = 0, string tool = null)
        {
            if (!animator || !animator.runtimeAnimatorController || string.IsNullOrEmpty(clip) ||
                !animator.HasState(0, Animator.StringToHash(clip))) return false;
            strikeTime = -1;
            // 12-24 (Claude): his old wave hunches and his old cheer crosses the face. He stands, and the acting layer moves the arms.
            Lingmu.World.HandAct? act = clip switch { "greet_01" or "wave_goodbye_01" => Lingmu.World.HandAct.Wave, "cheer" => Lingmu.World.HandAct.Cheer, _ => null };
            Gesturing = act.HasValue && life && life.Play(act.Value, hold);
            frozenUntil = 0; animator.speed = 1;
            if (!Gesturing) animator.CrossFadeInFixedTime(clip, .15f, 0, from);
            else if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash != MoveState) animator.CrossFadeInFixedTime(MoveState, .2f, 0);
            actionUntil = Time.time + hold; nextAction = then; nextFrom = thenFrom; nextHold = thenHold;
            // 12-13 (QX-H, characters): Start expressions only for an action actually accepted by this controller.
            if (life) life.Action(clip);
            if (tool != null) Hold(tool); else Drop();
            if (held && (tool is "tool_axe" or "tool_pickaxe" or "tool_hoe" or "tool_net") &&
                (clip is "axe_chop" or "pick_strike" or "hoe_dig" or "net_throw"))
            {
                if (!trail) trail = PropFx.Child(transform, "tool afterimage", Vector3.zero).gameObject.AddComponent<ToolTrail>();
                float strike = clip == "axe_chop" ? 1.45f : clip == "pick_strike" ? 1.6f : 2.55f;
                // Sample the downswing, including the fast approach just before the head meets the surface.
                float lead = clip == "hoe_dig" ? .16f : .21f;
                float delay = clip == "net_throw" ? .10f : Mathf.Max(.02f, strike - from - lead);
                float duration = clip == "net_throw" ? Mathf.Max(.2f, hold - delay - .08f)
                    : clip == "hoe_dig" ? .22f : lead + .014f;
                trail.Arm(held.transform, tipLocal, delay, duration);
            }
            else if (trail) trail.Release();
            return true;
        }
        public void HitStop(float seconds)
        {
            if (!animator || !Acting || !isActiveAndEnabled) return;
            frozenUntil = Mathf.Max(frozenUntil, Time.unscaledTime + seconds); animator.speed = 0;
        }
        public bool TryWorkingTip(out Vector3 p)
        {
            p = held ? held.transform.TransformPoint(tipLocal) : transform.position;
            return held != null;
        }

        public void Hold(string key)
        {
            if (held && heldKey == key) return;
            Drop();
            var e = ModelLibrary.Get ? ModelLibrary.Get.Find(key) : null; bool rod = key == "tool_rod";
            if (!animator || !animator.isHuman || (!rod && (e == null || !e.model))) return;
            hand = animator.GetBoneTransform(HumanBodyBones.RightHand); if (!hand) return;
            handMid = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            handIndex = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            handLittle = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
            // 12-13 (QV, review round 11): H01 retains these finger roots outside the Humanoid map. Use their roll instead of world up.
            if (!handIndex) handIndex = hand.Find("Right_IndexProximal");
            if (!handLittle) handLittle = hand.Find("Right_PinkyProximal");
            forearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            if (rod)
            {
                // 12-25 (Claude): a piece of our own kit, in metres, the grip at its origin (World/FishingRod.cs)
                held = FishingRod.Make(model); if (!held) return;
                heldKey = key; angler = held.GetComponent<FishingRod>(); heldAlign = Quaternion.identity; tipLocal = angler.TipLocal;
                heldScale = Vector3.one / Mathf.Max(.0001f, Mathf.Abs(model.lossyScale.x)); appear = Time.time; PositionTool(); return;
            }
            held = Instantiate(e.model, model); heldKey = held.name = key;
            foreach (var c in held.GetComponentsInChildren<Collider>()) { c.enabled = false; Destroy(c); }
            var mf = held.GetComponentInChildren<MeshFilter>();
            var b = mf && mf.sharedMesh ? mf.sharedMesh.bounds : new Bounds(Vector3.up * .5f, Vector3.one);
            var m = mf ? held.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix : Matrix4x4.identity;
            Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
            float Ext(int i) => b.size[i] * m.MultiplyVector(Axis(i)).magnitude;
            int[] order = { 0, 1, 2 }; System.Array.Sort(order, (i, j) => Ext(j).CompareTo(Ext(i)));
            int ai = order[0], wi = key == "tool_net" ? order[2] : order[1];
            var along = m.MultiplyVector(Axis(ai)).normalized;
            var work = m.MultiplyVector(Axis(wi)).normalized;
            var centre = m.MultiplyPoint3x4(b.center);
            if (Vector3.Dot(centre, along) < 0) along = -along;
            if (Vector3.Dot(centre, work) < 0) work = -work;
            if (key == "tool_can") work = -work;
            if (along.sqrMagnitude < .01f || Vector3.Cross(work, along).sqrMagnitude < .001f)
            { along = Vector3.up; work = Vector3.forward; }
            heldAlign = Quaternion.Inverse(Quaternion.LookRotation(work, along));
            // 12-13 (QV, review round 11): Turn the wide can away from the thigh around its spout axis, keeping the handle pivot. 建议
            if (key == "tool_can")
            {
                heldAlign = Quaternion.AngleAxis(46f, Vector3.up) * heldAlign;
                // The wooden grip spans the short axis, across the spout and body axes.
                canHandle = Vector3.Cross(along, work).normalized;
            }
            // 12-13 (QV, review round 11): Seat the handle diagonally across the palm without bending the wrist back. The can uses -f. 建议
            float gripSign = key == "tool_can" ? -1f : 1f;
            heldAlign = Quaternion.AngleAxis(-39f * gripSign, Vector3.forward) *
                        Quaternion.AngleAxis(7f * gripSign, Vector3.right) * heldAlign;
            tipLocal = centre + along * Ext(ai) * .5f + work * Ext(wi) * .16f;
            float len = Length.TryGetValue(key, out var l) ? l : .45f;
            float parentScale = Mathf.Max(.0001f, Mathf.Abs(model.lossyScale.x));
            heldScale = Vector3.one * (len / Mathf.Max(.0001f, Ext(ai) * parentScale));
            appear = Time.time;
            PositionTool();
        }
        public void Drop()
        {
            if (trail) trail.Release();
            if (held) { held.SetActive(false); Destroy(held); }
            held = null; heldKey = null; strikeTime = -1;
        }
        FishingRod angler;

        void PositionTool()
        {
            if (!held || !hand) return;
            var h = hand.position;
            var f = handMid ? handMid.position - h : forearm ? h - forearm.position : model.forward * .08f;
            float len = Mathf.Max(.02f, f.magnitude);
            f = f.sqrMagnitude > .000001f ? f.normalized : model.forward;
            var across = handIndex && handLittle ? handIndex.position - handLittle.position : Vector3.Cross(f, model.up);
            across = Vector3.ProjectOnPlane(across, f);
            if (across.sqrMagnitude < .000001f) across = Vector3.Cross(f, Mathf.Abs(f.y) < .9f ? Vector3.up : Vector3.right);
            across.Normalize();
            var palm = Vector3.Cross(f, across);
            held.transform.rotation = Quaternion.LookRotation(heldKey == "tool_can" ? -f : f, across) * heldAlign;
            held.transform.position = h + f * len * (heldKey == "tool_pickaxe" ? .36f : .55f) + palm * len * .28f;
            // Slide the ferrule past the index finger without widening the grip.
            if (heldKey == "tool_can") held.transform.position += held.transform.rotation * canHandle * (.146f * len);
            float age = Time.time - appear;
            float pop = age < .105f ? 1.12f * (1 - Mathf.Pow(1 - Mathf.Clamp01(age / .105f), 2)) :
                Mathf.SmoothStep(1.12f, 1, (age - .105f) / .095f);
            held.transform.localScale = heldScale * pop;
            if (heldKey == "tool_rod") { held.transform.localScale = heldScale; angler.Lean(VisualForward); tipLocal = angler.TipLocal; return; }
            if (strikeTime < 0 || Time.time < strikeTime - .08f) return;
            // Pivot the rigid head around the real grip instead of letting it plunge through the rock.
            float after = Time.time - strikeTime;
            float y = surfaceY + .055f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((after - .045f) / .27f));
            var shaft = held.transform.TransformPoint(tipLocal) - held.transform.position;
            float lift = y - held.transform.position.y;
            if (shaft.y >= lift || shaft.sqrMagnitude < .001f) return;
            lift = Mathf.Min(lift, shaft.magnitude * .78f);
            var level = Vector3.ProjectOnPlane(shaft, Vector3.up).normalized;
            if (level.sqrMagnitude < .1f) level = Facing;
            var stop = level * Mathf.Sqrt(Mathf.Max(0, shaft.sqrMagnitude - lift * lift)) + Vector3.up * lift;
            held.transform.rotation = Quaternion.FromToRotation(shaft, stop) * held.transform.rotation;
        }

        // Only the middle finger and thumb have Humanoid tracks. Use the
        // authored motion as the neighbours' starting pose, never last frame.
        readonly struct Digit
        {
            public readonly Transform root, hinge, tip;
            readonly Quaternion rootOffset, hingeOffset, tipOffset;

            public Digit(Transform wrist, string name, Transform source, Transform joint, Transform end)
            {
                root = wrist.Find(name + "Proximal");
                hinge = root ? root.Find(name + "Intermediate") : null;
                tip = hinge ? hinge.Find(name + "Distal") : null;
                rootOffset = root ? Quaternion.Inverse(source.rotation) * root.rotation : Quaternion.identity;
                hingeOffset = hinge ? Quaternion.Inverse(joint.rotation) * hinge.rotation : Quaternion.identity;
                tipOffset = tip ? Quaternion.Inverse(end.rotation) * tip.rotation : Quaternion.identity;
            }

            public void Follow(Digit middle)
            {
                root.rotation = middle.root.rotation * rootOffset;
                hinge.rotation = middle.hinge.rotation * hingeOffset;
                tip.rotation = middle.tip.rotation * tipOffset;
            }

            public void Pose(float order, Vector3 f, Vector3 a, Vector3 p, bool bowl, float grip, float loose, float width)
            {
                // Index rests nearer the rim. Ring and little finger scoop
                // under the bowl. Keep the webbing between digits continuous.
                if (bowl)
                {
                    Curl(root, f + (.045f * order - .02f) * p - (.06f + .036f * order) * a, 1);
                    Curl(hinge, f + (.5f + .14f * order) * p - .11f * a, 1);
                    Curl(tip, f + (1 + .19f * order) * p, 1);
                    return;
                }
                if (loose > 0)
                {
                    Curl(root, f + (.21f + .067f * order) * p - .04f * order * a, loose);
                    Curl(hinge, f + (.6f + .13f * order) * p, loose);
                    Curl(tip, f + (1.07f + .22f * order) * p, loose);
                }
                if (grip <= 0) return;
                // Middle finger finds the handle first. Delay the two ends
                // of the grip slightly and close the tips after the knuckles.
                float delay = .084f * Mathf.Abs(order);
                float press = Mathf.Clamp01((grip - delay) / (1 - delay));
                float wrap = Mathf.SmoothStep(0, 1, (press - .16f) / .84f);
                // A long handle runs diagonally away from the ring and little
                // fingers. Leave room under those pads before curling the tips.
                float radius = width + (width >= .5f ? .16f : -.078f) * order;
                bool pick = width == PickGrip;
                if (pick) radius += .50f + .36f * order;
                // Leave room under the index pad at the brass collar and roll
                // the little finger in under the narrower part of the handle.
                if (width == CanGrip) radius += .044f - .032f * order;
                var around = width >= .5f ? Quaternion.AngleAxis(pick ? 22f : 23 + 9 * width, f) * p : p;
                Curl(root, around + (.08f + .41f * radius) * f, press);
                Curl(hinge, (.59f + 1.06f * radius) * around - f, press);
                Curl(tip, (.12f + .38f * radius) * around - f, wrap);
            }
        }

        struct Fingers
        {
            Transform wrist, thumb, pad, end;
            Quaternion palmFrame;
            float side;
            Digit[] fingers;

            public Fingers(Animator rig, bool right)
            {
                side = right ? 1 : -1;
                wrist = rig.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                thumb = rig.GetBoneTransform(right ? HumanBodyBones.RightThumbProximal : HumanBodyBones.LeftThumbProximal);
                pad = rig.GetBoneTransform(right ? HumanBodyBones.RightThumbIntermediate : HumanBodyBones.LeftThumbIntermediate);
                end = rig.GetBoneTransform(right ? HumanBodyBones.RightThumbDistal : HumanBodyBones.LeftThumbDistal);
                var baseJoint = rig.GetBoneTransform(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
                var middle = rig.GetBoneTransform(right ? HumanBodyBones.RightMiddleIntermediate : HumanBodyBones.LeftMiddleIntermediate);
                var tip = rig.GetBoneTransform(right ? HumanBodyBones.RightMiddleDistal : HumanBodyBones.LeftMiddleDistal);
                palmFrame = Quaternion.identity;
                fingers = null;
                if (!wrist || !baseJoint || !middle || !tip || !thumb || !pad || !end)
                { wrist = null; return; }
                var names = new[] { "Index", "Middle", "Ring", "Pinky" };
                fingers = new Digit[4];
                for (int i = 0; i < fingers.Length; i++)
                {
                    fingers[i] = new Digit(wrist, (right ? "Right_" : "Left_") + names[i], baseJoint, middle, tip);
                    if (!fingers[i].tip) { wrist = null; return; }
                }
                palmFrame = Quaternion.LookRotation(baseJoint.localPosition, fingers[0].root.localPosition - fingers[3].root.localPosition);
            }

            public void Pose(Vector3 forward, bool bowl, float grip, float loose, float width)
            {
                if (!wrist) return;
                if (bowl)
                {
                    var outward = Vector3.Cross(Vector3.up, forward) * side;
                    wrist.rotation = Quaternion.LookRotation(forward - .16f * Vector3.up,
                        Vector3.up + .60f * outward) * Quaternion.Inverse(palmFrame);
                }
                for (int i = 0; i < fingers.Length; i++)
                    if (i != 1) fingers[i].Follow(fingers[1]);
                if (!bowl && grip <= 0 && loose <= 0) return;
                var frame = wrist.rotation * palmFrame;
                var f = frame * Vector3.forward;
                var a = frame * Vector3.up;
                var p = -side * (frame * Vector3.right);
                for (int i = 0; i < fingers.Length; i++)
                    fingers[i].Pose(i - 1, f, a, p, bowl, grip, loose, width);
                if (bowl)
                {
                    Curl(thumb, .38f * f + a + .12f * p, 1);
                    Curl(pad, .83f * f + a + .28f * p, 1);
                    Curl(end, f + .34f * a + .48f * p, 1);
                    return;
                }
                if (loose > 0)
                {
                    Curl(thumb, f + .62f * a + .35f * p, loose);
                    Curl(pad, f + .24f * a + .52f * p, loose);
                    Curl(end, f - .08f * a + .48f * p, loose);
                }
                if (grip <= 0) return;
                float wrap = Mathf.SmoothStep(0, 1, (grip - .16f) / .84f);
                Curl(thumb, .22f * f + .66f * a + p, grip);
                Curl(pad, f - .08f * a + (.28f + .42f * width) * p, wrap);
                float thumbReach = width == PickGrip ? .58f : .71f;
                Curl(end, thumbReach * f - .76f * a - .15f * p, wrap);
            }
        }


        // Called after arm IK, including story frames where input is disabled.
        internal void PoseHands(Vector3 carry, bool free)
        {
            bool bowl = carry.sqrMagnitude > .5f;
            bool relaxed = free && isActiveAndEnabled && !held && !Acting && !Speaker && (stage == null || stage.Calm) && walk < .05f;
            relaxedHands = Mathf.MoveTowards(relaxedHands, relaxed ? 1 : 0, Time.deltaTime * 6);
            float loose = free && !held && !Acting ? relaxedHands : 0;
            if (held)
            {
                gripWidth = heldKey is "tool_axe" or "tool_hoe" or "tool_rod" ? 1 : heldKey == "tool_pickaxe" ? PickGrip : CanGrip;
                grasp = Mathf.SmoothStep(0, 1, (Time.time - appear) / .12f);
            }
            else grasp = Mathf.MoveTowards(grasp, 0, Time.deltaTime * 7);
            leftFingers.Pose(carry, bowl, 0, loose, 0);
            rightFingers.Pose(carry, bowl, grasp, loose, gripWidth);
        }

        static void Curl(Transform joint, Vector3 toward, float weight)
        {
            var turn = Quaternion.FromToRotation(joint.up, toward);
            joint.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * joint.rotation;
        }
        // 12-13 (QX-H, characters): CharacterLife owns the head. Keep grip placement after animation.
        void LateUpdate() => PositionTool();
        internal void HandedIn() { if (life) life.HandedIn(); }

        public void StepTo(Vector3 at, float seconds = .22f)
        {
            at.y = transform.position.y;
            if ((at - transform.position).sqrMagnitude < .0025f || (map && !map.FootFits(at))) return;
            stepFrom = transform.position; stepTo = at; stepStart = Time.time; stepTime = Mathf.Max(.01f, seconds);
        }
        public void FaceTowards(Vector3 at, bool immediate = false)
        {
            var d = at - transform.position;
            if (d.x * d.x + d.z * d.z <= .01f) return;
            turnTo = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            // Audit #17: the dialogue panel disables Update before it can interpolate the greeting turn.
            if (immediate)
            {
                yaw = turnTo;
                if (model) model.localRotation = Quaternion.Euler(0, yaw, 0) * baseRotation;
            }
        }
        void EndAction()
        {
            var n = nextAction; nextAction = null;
            // 12-06 (GPT review): arms-up emotes put the tool away (a net held through "cheer" sat on top of the cap)
            if (n != null && PlayAction(n, nextFrom, nextHold, tool: n is "cheer" ? null : HeldTool)) return;
            Drop(); actionUntil = -1; frozenUntil = 0;
            if (animator) { animator.speed = 1; if (!Gesturing) animator.CrossFadeInFixedTime("Move", .2f); }
            Gesturing = false;
        }
        static readonly int MoveState = Animator.StringToHash("Move");
        // grass parts around the hero's feet (Shaders/LingmuGrass.shader, docs/28)
        static readonly int PusherId = Shader.PropertyToID("_LingmuPusher");
        const float GrassPushRadius = .75f;
        // 12-13 (QX-H, characters): Do not leave a running pose on the dialogue actor after the UI disables input. 建议
        void OnDisable()
        {
            pivot = false; drive = walk = previousPush = LastPush = bank = spring = springV = 0;
            if (animator && animator.isActiveAndEnabled && animator.runtimeAnimatorController)
            {
                animator.SetFloat(SpeedParam, 0);
                if (!Acting) animator.speed = 1;
            }
            Shader.SetGlobalVector(PusherId, Vector4.zero);
        }
        void Update()
        {
            float dt = Time.deltaTime;
            var feet = transform.position;
            Shader.SetGlobalVector(PusherId, new Vector4(feet.x, feet.y, feet.z, GrassPushRadius));
            var input = ReadInput();
            if (stepStart >= 0)
            {
                float k = Mathf.Clamp01((Time.time - stepStart) / stepTime);
                var n = Vector3.Lerp(stepFrom, stepTo, k * k * (3 - 2 * k));
                if (!map || map.FootFits(n)) transform.position = n;
                if (k >= 1 || input.sqrMagnitude > .09f) stepStart = -1;
            }
            if (frozenUntil > 0 && Time.unscaledTime >= frozenUntil) { frozenUntil = 0; if (animator) animator.speed = 1; }
            if (actionUntil >= 0)
            {
                if (input.sqrMagnitude > .09f) { nextAction = null; EndAction(); }
                else if (Time.time >= actionUntil) EndAction();
                else input = Vector2.zero;
            }
            var fwd = cameraTransform ? Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized : Vector3.forward;
            if (fwd.sqrMagnitude < .0001f) fwd = Vector3.forward;
            // 12-05 (polish): the morning bonus changes ground speed and stride together.
            float groundSpeed = speed * SpeedMultiplier;
            // 12-13 (QX-H, characters): Wind up over 3–4 frames. A large reversal turns on the spot first. 建议
            Vector3 wish = fwd * input.y + Vector3.Cross(Vector3.up, fwd) * input.x;
            float push = LastPush = Mathf.Clamp01(input.magnitude), oldYaw = yaw;
            if (push > .01f)
            {
                float goal = Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg;
                pivot = Mathf.Abs(Mathf.DeltaAngle(yaw, goal)) > (pivot ? 27f : 105f);
                yaw = Mathf.MoveTowardsAngle(yaw, goal, dt * (pivot ? 660f : 480f));
                turnTo = float.NaN;
            }
            else
            {
                pivot = false;
                if (!float.IsNaN(turnTo)) yaw = Mathf.LerpAngle(yaw, turnTo, 1 - Mathf.Exp(-dt * 14));
            }
            drive = pivot || push <= .01f ? 0 : Mathf.MoveTowards(drive, push, dt * 8.5f);
            var move = wish.normalized * (drive * groundSpeed * dt);
            var origin = transform.position;
            var p = origin;
            if (map)
            {
                var nx = p + Vector3.right * move.x; if (map.FootFits(nx)) p = nx;
                var nz = p + Vector3.forward * move.z; if (map.FootFits(nz)) p = nz;
            }
            else p += move;
            // 12-13 (QX-H, characters): Match the distance actually travelled against walls. Cache the footprint delegate. 建议
            if (map != fitMap) { fitMap = map; fits = map ? (System.Func<Vector3, bool>)map.FootFits : null; }
            transform.position = SolidBody.PushOut(p, .25f, map ? fits : null);
            float advance = Vector3.Distance(origin, transform.position);
            walk = drive > 0 && dt > 0 ? Mathf.Min(drive, advance / Mathf.Max(.0001f, groundSpeed * dt)) : 0;
            // 12-24 (Claude): he throws himself into a corner, and it takes him a moment to come up again
            float roll = Mathf.Clamp(-Mathf.DeltaAngle(oldYaw, yaw) / Mathf.Max(.001f, dt) * .042f, -10f, 10f) * walk;
            bank = Mathf.Lerp(bank, roll, 1 - Mathf.Exp(-dt * (Mathf.Abs(roll) > Mathf.Abs(bank) ? 10 : 6)));
            // 12-13 (QX-H, characters): Brake into a pivot and spring forward on actual departure, never move off the interaction tile. 建议
            springV += (walk - previousPush) * 3.0f; previousPush = walk;
            // Keep the same spring step at 30, 60 and 120 Hz, including the instant of release.
            float span = Mathf.Min(dt, .1f);
            int steps = Mathf.Max(1, Mathf.CeilToInt(span * 120));
            float h = span / steps;
            for (int i = 0; i < steps; i++) { springV += (-150 * spring - 14 * springV) * h; spring += springV * h; }
            if (!dust) { dust = FootDust.Add(transform); FootSteps.Add(this); }
            // 12-12 (QT, F5 wiring): run dust only kicks up from dirt, gated by distance inside GameplayFx (the old FootDust stays idle)
            if (walk * groundSpeed > 2 && actionUntil < 0 && move.sqrMagnitude > 0) GameplayFx.Dust(transform.position, move);
            if (!model) return;
            bob += dt * 11 * walk;
            float squash = Mathf.Clamp(spring * .18f, -.033f, .033f);
            model.localScale = Vector3.Scale(bindScale, new Vector3(1 + squash * .5f, 1 - squash, 1 + squash * .5f));
            model.localPosition = bindPos + Vector3.up * (animator ? 0 : Mathf.Abs(Mathf.Sin(bob)) * .07f * walk);
            // The running clip has its own forward lean. Tip the whole body only for the start and the stop.
            model.localRotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(spring * 22 + (animator ? 0 : 6 * walk), 0, bank) * baseRotation;
            if (animator && Gesturing) animator.SetFloat(SpeedParam, Mathf.MoveTowards(animator.GetFloat(SpeedParam), 0, dt * 14));
            if (!animator || actionUntil >= 0) { stage?.Forget(); return; }
            float v = walk * groundSpeed;
            stage?.Drive(push > .06f || v > .08f || (life && life.Caring), Speaker, true, dt);
            // 12-13 (QX-H, characters): Damp release while the root stays put. 建议
            float param = Gait.Blend(gaits, v);
            float prior = animator.GetFloat(SpeedParam);
            // 12-25 (Claude): to turn round he dropped into the stand and out of it again within a quarter of a second, and his arms flew. Now he turns on quick small steps. 建议
            if (pivot) param = Mathf.Max(param, Mathf.Clamp(prior, .8f, 1.15f));
            float blend = Mathf.MoveTowards(prior, param, dt * (param > prior ? 10f : 9f));
            animator.SetFloat(SpeedParam, blend);
            // 12-13 (QX-H, characters): A good-dream speed bonus scales the playback ceiling as well as world speed. 建议
            float limit = maxPlayback * Mathf.Max(1, SpeedMultiplier);
            animator.speed = v > .05f ? Mathf.Clamp(v / Mathf.Max(.01f, Gait.Pace(gaits, blend)), .55f, limit) : pivot ? 1.15f : 1;
        }

        static Vector2 ReadInput()
        {
            var v = Vector2.zero;
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.wKey.isPressed || k.upArrowKey.isPressed) v.y++;
                if (k.sKey.isPressed || k.downArrowKey.isPressed) v.y--;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) v.x++;
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) v.x--;
            }
            if (v == Vector2.zero && Gamepad.current != null) v = Gamepad.current.leftStick.ReadValue();
            if (v == Vector2.zero) v = Stick;
            return Vector2.ClampMagnitude(v, 1);
        }
    }
}
