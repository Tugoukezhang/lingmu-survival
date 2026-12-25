// Third-person camera behind and above the player (the web version's "B" camera, game/src/view3d/World3D.js ORBIT):
// drag on the right part of the screen (mouse or finger) to turn it and tilt it, Z / C on a keyboard to turn it;
// pinch with two fingers on the right part (or the mouse wheel) to come closer or step back (owner 11-21: 视角).
// Comes closer when the ground rises between it and the player.
using UnityEngine;
using UnityEngine.InputSystem;
using Lingmu.World;

namespace Lingmu.Player
{
    // 12-12 (QS, review round 10): Follow the companion pose (50) before the HUD (100) and coroutine captures. 建议
    [DefaultExecutionOrder(80)]
    public class OrbitCamera : MonoBehaviour
    {
        public Transform target;
        public float distance = 330f / 48f;     // web ORBIT.dist 330 px → m
        public float lookHeight = 52f / 48f;    // web ORBIT.look
        [Range(0.2f, 0.95f)] public float pitch = 0.34f;   // low enough that the sky and the far islands show at the top
        public float minPitch = 0.2f, maxPitch = 0.95f;
        public float minDistance = 3.6f, maxDistance = 11f;   // pinch / wheel range
        public float yaw;                       // radians; 0 = looking north
        public LayerMask groundMask = ~0;
        [Range(0, 1)] public float dragZone = 0.45f;   // the left part of the screen belongs to the joystick

        // close-up while talking to a resident (GameUI.FillNpc → Close = true, panel closed → false): the camera eases in to
        // 60 %, a little lower, aimed between the hero and what the hero faces, so faces and blinking read (docs/22)
        public static bool Close;
        float near;
        // 12-25 (Claude): half a step closer while something is held up for the lens (World/CatchShow), and back by itself. 建议
        static float leanUntil; float lean;
        internal static void LeanIn(float seconds) => leanUntil = Time.time + seconds;
        // While a line is out the lens looks at both, him and the float, from a little closer and higher. Called every frame. 建议
        static float watchUntil; static Vector3 watchPoint; float watching;
        internal static void Watch(Vector3 point) { watchPoint = point; watchUntil = Time.time + .2f; }
        Vector3 dockAim;
        internal Transform Placement { get; set; }
        float drawerShift;
        bool atDock;
        float dockWeight, framedYaw;
        ExplorationOcclusion occlusion;
        // 12-13 (QU, review round 10): Share a clock for ground, props and hull. Measure risk on the untouched orbit to avoid camera hunting. 建议
        PropOcclusion props;
        Game.LeadPetFollower follower;
        Vector3 originalEye;
        double nextSample;
        float nudge, groundLimit = 1;
        Vector3 focus; bool hasFocus; float k = 1; int dragTouch = -1, pinchTouch = -1; bool mouseDrag; float pinchFrom = -1;
        Vector2 dragAt;
        readonly System.Collections.Generic.HashSet<int> held = new System.Collections.Generic.HashSet<int>(), claimed = new System.Collections.Generic.HashSet<int>();   // fingers down now; those of them that belong to a control
        // set by the UI: true when a screen point is over a button or panel (a drag starting there doesn't turn the camera)
        public static System.Func<Vector2, bool> OverUi;
        static bool Free(Vector2 p) => OverUi == null || !OverUi(p);

        // 12-13 (QU merge review): A cut (scene entry, teleport, shot) settles the occlusion on its first frame instead of after two samples.
        public void Snap() { glideStart = -10; if (target) { focus = target.position; hasFocus = true; Place(); settle = true; } }
        bool settle;

        // Both authored piers moor the ship on the east side. Look across the deck from the water on the west.
        public void FrameDock(Vector3? point)
        {
            atDock = point.HasValue;
            if (atDock) dockAim = point.Value;
        }

        // 12-13 (QU, review round 10): Show the whole planted scene to both map cameras, then reapply only the active cuts.
        public void MapCapture(bool takingPhoto)
        {
            props?.MapCapture(takingPhoto);
            occlusion?.UseFadedShip(!takingPhoto);
        }

        public bool HidesAnchor(Vector3 anchor) => occlusion != null && occlusion.Blocks(transform.position, anchor);

        // 12-23 (Claude): After a conversation the lens travels back instead of jumping. 建议
        Vector3 glideEye; Quaternion glideView; float glideStart = -10, glideFor, glideFov, playFov;
        // `angle`: the lens the conversation was seen through. It widens to the lens of the game on the way back.
        internal void GlideFrom(Vector3 eye, Quaternion view, float seconds, float angle = 0)
        { glideEye = eye; glideView = view; glideStart = Time.unscaledTime; glideFor = seconds; glideFov = angle; }
        Camera Glass => glass ? glass : glass = GetComponent<Camera>();
        Camera glass;
        internal float PlayFov => playFov > 0 ? playFov : playFov = Glass ? Glass.fieldOfView : 50;

        // a tool landing on wood or stone (World/Impact): a short jolt that dies away in ~0.2 s
        static float kick;
        public static void Kick(float metres) => kick = Mathf.Max(kick, metres);

        // 12-12 (QS, review round 10): Cast from the final camera pose in the same frame as the shot.
        void Update()
        {
            if (!target) { ClearSight(); return; }
            ReadDrag();
            var kb = Keyboard.current;
            if (kb != null) yaw += ((kb.zKey.isPressed ? 1 : 0) - (kb.cKey.isPressed ? 1 : 0)) * Time.deltaTime * 1.8f;
            if (!hasFocus || (focus - target.position).sqrMagnitude > 25) { focus = target.position; hasFocus = true; }
            focus = Vector3.Lerp(focus, target.position, 1 - Mathf.Exp(-Time.deltaTime * 7));
            // 12-13 (QU, review round 10): Never catch up with multiple casts after a slow frame. Update after the lead's pose and before UI. 建议
            double now = Time.unscaledTimeAsDouble;
            bool sample = now >= nextSample || settle;
            if (sample) nextSample = now + PropOcclusion.Interval;
            Place(sample);
            float glide = (Time.unscaledTime - glideStart) / Mathf.Max(.01f, glideFor);
            if (glide < 1 && !Close)
            {
                float u = Mathf.SmoothStep(0, 1, glide);
                transform.SetPositionAndRotation(Vector3.Lerp(glideEye, transform.position, u), Quaternion.Slerp(glideView, transform.rotation, u));
                if (glideFov > 0) Glass.fieldOfView = Mathf.Lerp(glideFov, PlayFov, u);
            }
            else if (glideFov > 0) { if (!Close) Glass.fieldOfView = PlayFov; glideFov = 0; }
            if (props == null)
            {
                // 12-13 (QU, review round 10): Disable legacy random card thinning even if a previous editor session left its global set. 建议
                Shader.SetGlobalFloat("_LingmuFocusDist", 0);
                props = new PropOcclusion(gameObject.scene, GetComponent<Camera>());
                occlusion = new ExplorationOcclusion(gameObject.scene, props);
                if (Game.GameSession.I) follower = Game.GameSession.I.GetComponent<Game.LeadPetFollower>();
            }
            props.Update(target.position, originalEye, follower ? follower.Actor : null, sample, now, settle);
            settle = false;
            occlusion.Update(transform.position, target.position, sample, now, Time.unscaledDeltaTime);
        }

        // 12-13 (QU, review round 10): Restore renderer state and the neutral boom for cutaways. Leave legacy leaf-card thinning off. 建议
        void ClearSight()
        {
            props?.Dispose(); props = null;
            occlusion?.Dispose(); occlusion = null;
            follower = null; nudge = 0; groundLimit = k = 1;
        }
        void OnDisable()
        {
            ClearSight();
            atDock = false; dockWeight = 0;
            dragTouch = pinchTouch = -1; pinchFrom = -1; mouseDrag = false;
        }

        // 12-13 (QU, review round 10): Snap may pose a preview between samples without issuing an extra ground cast.
        void Place(bool sample = false)
        {
            near = Mathf.Lerp(near, Close ? 1 : 0, 1 - Mathf.Exp(-Time.deltaTime * 3.5f));
            float pt = Mathf.Lerp(pitch, Mathf.Max(minPitch, pitch - 0.1f), near), dist = distance * Mathf.Lerp(1, 0.6f, near);
            // talking: swing ~50 degrees off the hero's line of sight so the resident stands beside the hero (on the
            // right, away from the portrait on the left) instead of hidden behind him (11-27 review); eases back after
            float useYaw = yaw;
            if (near > .001f && target)
            {
                var f = target.forward; f.y = 0;
                if (f.sqrMagnitude > .01f)
                {
                    f.Normalize();
                    float face = Mathf.Atan2(-f.x, f.z), a = face + .9f, b = face - .9f;
                    float talkYaw = Mathf.Cos(a) * f.x + Mathf.Sin(a) * f.z > 0 ? a : b;   // camera right = (cos y, 0, sin y)
                    useYaw = Mathf.LerpAngle(yaw * Mathf.Rad2Deg, talkYaw * Mathf.Rad2Deg, near) * Mathf.Deg2Rad;
                }
            }
            var side = target ? Vector3.Cross(Vector3.up, target.forward).normalized * (0.58f * near) : Vector3.zero;
            var eye = focus + Vector3.up * lookHeight * Mathf.Lerp(1, 0.85f, near) + (target ? target.forward * 0.55f * near : Vector3.zero) + side;
            float blend = 1 - Mathf.Exp(-4.5f * Mathf.Min(Time.unscaledDeltaTime, .09f));
            if (dockWeight < .001f) framedYaw = useYaw * Mathf.Rad2Deg;
            dockWeight = Mathf.Lerp(dockWeight, atDock ? 1 : 0, blend);
            if (dockWeight >= .001f)
            {
                framedYaw = Mathf.LerpAngle(framedYaw, atDock ? -53f : useYaw * Mathf.Rad2Deg, blend);
                useYaw = framedYaw * Mathf.Deg2Rad;
                pt = Mathf.Lerp(pt, .47f, dockWeight);
                dist = Mathf.Lerp(dist, Mathf.Clamp(distance, 7.6f, 9.2f), dockWeight);   // 12-23: the whole airship fits
                var towards = Vector3.ProjectOnPlane(dockAim - focus, Vector3.up);
                eye += Vector3.ClampMagnitude(towards, 2.1f) * (.55f * dockWeight);
            }
            watching = Mathf.Lerp(watching, Time.time < watchUntil && !Close ? 1 : 0, 1 - Mathf.Exp(-Time.deltaTime * 4.6f));
            if (watching > .001f)
            {
                dist *= Mathf.Lerp(1, .68f, watching); pt = Mathf.Lerp(pt, Mathf.Clamp(pt + .10f, .44f, .70f), watching);
                eye += (Vector3.ClampMagnitude(Vector3.ProjectOnPlane(watchPoint - focus, Vector3.up), 3) * .48f + Vector3.down * .30f) * watching;
            }
            lean = Mathf.Lerp(lean, Time.time < leanUntil && !Close ? 1 : 0, 1 - Mathf.Exp(-Time.deltaTime * 4.4f));
            if (lean > .001f) { dist *= Mathf.Lerp(1, .56f, lean); pt = Mathf.Lerp(pt, Mathf.Max(minPitch, Mathf.Min(pt, .30f)), lean); eye.y -= .26f * lean; }
            float cp = Mathf.Cos(pt), sp = Mathf.Sin(pt);
            var back = new Vector3(Mathf.Sin(useYaw) * cp, sp, -Mathf.Cos(useYaw) * cp);
            // 12-13 (QU, review round 10): Lift by 0.3 hero heights and pull in near the lab, seed stall and farm trees. 建议
            originalEye = eye + back * dist;
            nudge = Mathf.MoveTowards(nudge, props != null && props.Nudge ? 1 : 0, Time.unscaledDeltaTime * 5);
            if (nudge > 0)
            {
                const float height = Game.GameSession.HeroHeight;
                float pull = Mathf.Clamp(dist - minDistance, 0, height);
                float run = cp * dist - pull * nudge;
                var offset = new Vector3(Mathf.Sin(useYaw) * run, sp * dist + .3f * height * nudge, -Mathf.Cos(useYaw) * run);
                dist = offset.magnitude;
                back = offset.normalized;
            }
            // 12-13 (QU, review round 10): One ground sphere cast per sample, interpolated every frame. Keep the existing collision margin. 建议
            if (sample)
            {
                groundLimit = groundMask.value != 0 && Physics.SphereCast(eye, .25f, back, out var hit, dist, groundMask, QueryTriggerInteraction.Ignore)
                    ? Mathf.Max(.28f, (hit.distance - .2f) / dist) : 1;
            }
            k = Mathf.Lerp(k, groundLimit, 1 - Mathf.Exp(-Time.deltaTime * (groundLimit < k ? 12 : 3)));
            transform.position = eye + back * dist * k;
            transform.rotation = Quaternion.LookRotation(eye - transform.position, Vector3.up);
            // Keep the placement footprint in the open part of the room, clear of the right drawer.
            if (Placement || drawerShift > 0)
            {
                float shift = Placement ? Vector3.Dot(Placement.position - eye, transform.right) + dist * .21f : 0;
                drawerShift = Mathf.MoveTowards(drawerShift, Mathf.Clamp(shift, 0, dist * .55f), 12 * Time.unscaledDeltaTime);
                transform.position += transform.right * drawerShift;
            }
            if (kick > 0.0005f)
            {
                transform.position += transform.up * kick * Mathf.Sin(Time.time * 70f) + transform.right * kick * 0.6f * Mathf.Cos(Time.time * 53f);
                kick = Mathf.MoveTowards(kick, 0, Time.deltaTime * 0.3f);
            }
        }

        void ReadDrag()
        {
            Vector2 delta = Vector2.zero;
            // Only claim fingers that started on open ground. A HUD press or joystick stays
            // with its control even if the finger later slides into the camera area.
            // 12-23 (Claude): A finger is judged once by its id, at the place where it came down, and followed by its own last place.
            // The "pressed this frame" flag was now and then missed on a slow frame, and that finger did nothing until it was lifted.
            var ts = Touchscreen.current;
            int first = -1, second = -1;
            Vector2 a = default, b = default;
            held.Clear();
            if (ts != null)
            {
                foreach (var t in ts.touches)
                {
                    if (!t.press.isPressed) continue;
                    int id = t.touchId.ReadValue();
                    held.Add(id);
                    if (id != dragTouch && id != pinchTouch)
                    {
                        if (second >= 0 || claimed.Contains(id)) continue;
                        var start = t.startPosition.ReadValue();
                        if (start.x <= Screen.width * dragZone || !Free(start)) { claimed.Add(id); continue; }
                    }
                    if (first < 0) { first = id; a = t.position.ReadValue(); }
                    else if (second < 0) { second = id; b = t.position.ReadValue(); }
                }
            }
            claimed.IntersectWith(held);
            if (first >= 0 && first == dragTouch) delta = a - dragAt;
            dragAt = a;
            // Rebase a new pair without a zoom jump. Either surviving finger can keep turning.
            if (first != dragTouch || second != pinchTouch) pinchFrom = -1;
            dragTouch = first; pinchTouch = second;
            if (second >= 0)
            {
                float gap = Vector2.Distance(a, b);
                if (pinchFrom > 0) distance = Mathf.Clamp(distance * pinchFrom / Mathf.Max(gap, 1), minDistance, maxDistance);
                pinchFrom = gap;
                return;
            }
            var m = Mouse.current;
            if (m != null)
            {
                float wheel = m.scroll.ReadValue().y;
                if (wheel != 0 && Free(m.position.ReadValue())) distance = Mathf.Clamp(distance * Mathf.Pow(0.9f, Mathf.Sign(wheel)), minDistance, maxDistance);
                if (m.leftButton.wasPressedThisFrame) mouseDrag = m.position.ReadValue().x > Screen.width * dragZone && Free(m.position.ReadValue());
                if (!m.leftButton.isPressed) mouseDrag = false;
                if (mouseDrag) delta += m.delta.ReadValue();
            }
            if (delta == Vector2.zero) return;
            float scale = 960f / Mathf.Max(Screen.width, 1);          // same feel as the web version's 960-wide layout
            yaw -= delta.x * 0.0065f * scale;
            pitch = Mathf.Clamp(pitch - delta.y * 0.004f * scale, minPitch, maxPitch);
        }
    }
}
