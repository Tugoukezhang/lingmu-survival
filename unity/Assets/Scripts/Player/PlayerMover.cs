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
        public float walkRef = .66f, runRef = 1.8f, maxPlayback = 2.1f;
        public Vector3 Facing => Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        public bool Acting => Time.time < actionUntil;
        public string HeldTool => held ? heldKey : null;

        FootDust dust;
        float walk, bob, yaw, bank, spring, springV, previousPush, idleFor, nextFidget = 6.5f;
        bool fidgeting;
        Animator animator;
        float actionUntil = -1, nextFrom, nextHold, turnTo = float.NaN, frozenUntil;
        string nextAction;
        Vector3 stepFrom, stepTo, bindPos, bindScale;
        float stepStart = -1, stepTime;
        Quaternion baseRotation = Quaternion.identity;
        GameObject held;
        string heldKey;
        Quaternion heldAlign;
        Vector3 heldScale, tipLocal;
        float appear;
        Transform hand, handMid, handIndex, handLittle, forearm;
        ToolTrail trail;
        // 12-06 (QB-11, owner: "主角动作"): the head turns toward whatever the hero could use next (the prompt's spot)
        Transform headBone, neckBone;
        Quaternion headLook = Quaternion.identity;
        Vector3 lookAt; bool hasLook;
        float lookWeight, nextLookScan;
        static readonly Dictionary<string, float> Length = new Dictionary<string, float> {
            // docs/28 #5: axe and pick ~25% bigger, hoe ~15% (Luma Island's chunky tools read at phone size)
            {"tool_axe",.55f}, {"tool_pickaxe",.57f}, {"tool_hoe",.9f}, {"tool_net",.66f}, {"tool_can",.34f}
        };

        void Start()
        {
            if (!model) return;
            animator = model.GetComponentInChildren<Animator>();
            baseRotation = model.localRotation; bindPos = model.localPosition; bindScale = model.localScale;
        }
        public bool PlayAction(string clip, float from, float hold, string then = null, float thenFrom = 0,
            float thenHold = 0, string tool = null)
        {
            if (!animator || !animator.runtimeAnimatorController || string.IsNullOrEmpty(clip) ||
                !animator.HasState(0, Animator.StringToHash(clip))) return false;
            frozenUntil = 0; animator.speed = 1; animator.CrossFadeInFixedTime(clip, .15f, 0, from);
            actionUntil = Time.time + hold; nextAction = then; nextFrom = thenFrom; nextHold = thenHold;
            if (tool != null) Hold(tool); else Drop();
            if (held && (tool is "tool_axe" or "tool_pickaxe" or "tool_hoe" or "tool_net") &&
                (clip is "axe_chop" or "pick_strike" or "hoe_dig" or "net_throw"))
            {
                if (!trail) trail = PropFx.Child(transform, "tool afterimage", Vector3.zero).gameObject.AddComponent<ToolTrail>();
                float strike = clip == "axe_chop" ? 1.45f : clip == "pick_strike" ? 1.6f : 2.55f;
                // docs/28 #5: the arc only draws the downswing, from 0.16 s before the strike to just after it
                float delay = clip == "net_throw" ? .10f : Mathf.Max(.02f, strike - from - .16f);
                trail.Arm(held.transform, tipLocal, delay, clip == "net_throw" ? Mathf.Max(.2f, hold - delay - .08f) : .22f);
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
            var e = ModelLibrary.Get ? ModelLibrary.Get.Find(key) : null;
            if (e == null || !e.model || !animator || !animator.isHuman) return;
            hand = animator.GetBoneTransform(HumanBodyBones.RightHand); if (!hand) return;
            handMid = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            handIndex = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            handLittle = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
            // 12-13 (QV, review round 11): H01 retains these finger roots outside the Humanoid map. Use their roll instead of world up.
            if (!handIndex) handIndex = hand.Find("Right_IndexProximal");
            if (!handLittle) handLittle = hand.Find("Right_PinkyProximal");
            forearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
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
            if (key == "tool_can") heldAlign = Quaternion.AngleAxis(46f, Vector3.up) * heldAlign;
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
            held = null; heldKey = null;
        }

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
            held.transform.position = h + f * len * .55f + palm * len * .28f;
            float age = Time.time - appear;
            float pop = age < .105f ? 1.12f * (1 - Mathf.Pow(1 - Mathf.Clamp01(age / .105f), 2)) :
                Mathf.SmoothStep(1.12f, 1, (age - .105f) / .095f);
            held.transform.localScale = heldScale * pop;
        }
        void LateUpdate() { LookAround(Mathf.Min(Time.deltaTime, .05f)); PositionTool(); }

        // After the Animator has posed the body: neck and head share a turn toward the spot the hero can act on, within
        // what a neck can do (55 degrees aside, 25 up / 30 down), eased in and out. Nothing to look at, or busy with a tool:
        // the head goes back to the clip's own pose.
        void LookAround(float dt)
        {
            if (!animator || !animator.isHuman || !model) return;
            if (!headBone)
            {
                headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                neckBone = animator.GetBoneTransform(HumanBodyBones.Neck);
                if (!headBone) return;
            }
            if (Time.time >= nextLookScan)
            {
                nextLookScan = Time.time + .2f;
                var spot = Lingmu.Game.GameSession.I ? Lingmu.Game.GameSession.I.CurrentSpot() : null;
                hasLook = false;
                if (spot != null)
                {
                    var flat = spot.pos - transform.position; flat.y = 0;
                    if (flat.sqrMagnitude > .35f * .35f) { lookAt = spot.pos + Vector3.up * .45f; hasLook = true; }   // 建议
                }
            }
            var face = Quaternion.Euler(0, yaw, 0);
            var target = Quaternion.identity;
            if (hasLook)
            {
                var local = Quaternion.Inverse(face) * (lookAt - headBone.position);
                float side = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -55, 55);
                float down = Mathf.Clamp(Mathf.Atan2(-local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg, -25, 30);
                target = Quaternion.Euler(down, side, 0);
            }
            lookWeight = Mathf.MoveTowards(lookWeight, hasLook && actionUntil < 0 ? 1 : 0, dt * 2.5f);
            headLook = Quaternion.Slerp(headLook, Quaternion.Slerp(Quaternion.identity, target, lookWeight), 1 - Mathf.Exp(-dt * 7));
            if (Quaternion.Angle(headLook, Quaternion.identity) < .2f) return;
            var turn = face * headLook * Quaternion.Inverse(face);
            if (neckBone) neckBone.rotation = Quaternion.Slerp(Quaternion.identity, turn, .4f) * neckBone.rotation;
            headBone.rotation = Quaternion.Slerp(Quaternion.identity, turn, neckBone ? .6f : 1f) * headBone.rotation;
        }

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
            if (animator) { animator.speed = 1; animator.CrossFadeInFixedTime("Move", .2f); }
        }
        // grass parts around the hero's feet (Shaders/LingmuGrass.shader, docs/28)
        static readonly int PusherId = Shader.PropertyToID("_LingmuPusher");
        const float GrassPushRadius = .75f;
        void OnDisable() => Shader.SetGlobalVector(PusherId, Vector4.zero);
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
            var move = (fwd * input.y + Vector3.Cross(Vector3.up, fwd) * input.x) * (groundSpeed * dt);
            var p = transform.position;
            if (map)
            {
                var nx = p + Vector3.right * move.x; if (map.FootFits(nx)) p = nx;
                var nz = p + Vector3.forward * move.z; if (map.FootFits(nz)) p = nz;
            }
            else p += move;
            transform.position = SolidBody.PushOut(p, .25f, map ? (System.Func<Vector3, bool>)map.FootFits : null);

            float push = LastPush = Mathf.Clamp01(input.magnitude), oldYaw = yaw;
            walk = Mathf.Lerp(walk, push, 1 - Mathf.Exp(-dt * 10));
            if (push > .1f && move.sqrMagnitude > 0)
            { yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(move.x, move.z) * Mathf.Rad2Deg, 1 - Mathf.Exp(-dt * 12)); turnTo = float.NaN; }
            else if (!float.IsNaN(turnTo)) yaw = Mathf.LerpAngle(yaw, turnTo, 1 - Mathf.Exp(-dt * 14));
            float roll = Mathf.Clamp(-Mathf.DeltaAngle(oldYaw, yaw) / Mathf.Max(.001f, dt) * .025f, -5.5f, 5.5f) * walk;
            bank = Mathf.Lerp(bank, roll, 1 - Mathf.Exp(-dt * 10));
            // Underdamped start/stop impulse, entirely visual: never move a character off an interaction tile.
            springV += (push - previousPush) * 3.0f; previousPush = push;
            float h = Mathf.Min(dt, .05f) * .5f;
            for (int i = 0; i < 2; i++) { springV += (-150 * spring - 14 * springV) * h; spring += springV * h; }
            if (!dust) { dust = FootDust.Add(transform); FootSteps.Add(this); }
            // 12-12 (QT, F5 wiring): run dust only kicks up from dirt, gated by distance inside GameplayFx (the old FootDust stays idle)
            if (walk * groundSpeed > 2 && actionUntil < 0 && move.sqrMagnitude > 0) GameplayFx.Dust(transform.position, move);
            if (!model) return;
            bob += dt * 11 * walk;
            float squash = Mathf.Clamp(spring * .18f, -.033f, .033f);
            model.localScale = Vector3.Scale(bindScale, new Vector3(1 + squash * .5f, 1 - squash, 1 + squash * .5f));
            model.localPosition = bindPos + Vector3.up * (animator ? 0 : Mathf.Abs(Mathf.Sin(bob)) * .07f * walk);
            float runLean = Mathf.Clamp01((walk * groundSpeed - 2f) / 1.5f) * 4f;   // 12-06 (QB-11) 建议: leans into a run, degrees
            model.localRotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(spring * 15 + runLean + (animator ? 0 : 6 * walk), 0, bank) * baseRotation;
            if (!animator || actionUntil >= 0) { idleFor = 0; fidgeting = false; return; }
            float v = walk * groundSpeed;
            if (push > .06f || v > .08f)
            {
                idleFor = 0;
                if (fidgeting) { fidgeting = false; animator.CrossFadeInFixedTime("Move", .12f); }
            }
            else
            {
                idleFor += dt;
                if (!fidgeting && idleFor >= nextFidget && animator.HasState(0, Animator.StringToHash("look_around")))
                {
                    fidgeting = true; animator.speed = 1; animator.CrossFadeInFixedTime("look_around", .32f);
                    nextFidget = idleFor + Random.Range(8.5f, 13f);
                }
                else if (fidgeting && idleFor >= nextFidget - 5.2f)
                {
                    fidgeting = false; animator.CrossFadeInFixedTime("Move", .35f);
                }
            }
            float param = v < 1 ? v : 1 + Mathf.Clamp01((v - 1) / 1.2f);
            animator.SetFloat("Speed", param, .08f, dt);
            float refSpeed = param <= 1 ? walkRef : Mathf.Lerp(walkRef, runRef, param - 1);
            animator.speed = v > .05f ? Mathf.Clamp(v / Mathf.Max(.01f, refSpeed), .8f, maxPlayback) : 1;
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
