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
        Vector3 dockAim;
        bool atDock;
        float dockWeight, framedYaw;
        ExplorationOcclusion occlusion;
        // 12-12 (QS, review round 10): Static scenery has walk footprints but usually no physics colliders.
        PropOcclusion props;
        Game.LeadPetFollower follower;
        static readonly int FocusDist = Shader.PropertyToID("_LingmuFocusDist");
        Vector3 focus; bool hasFocus; float k = 1; int dragTouch = -1; bool mouseDrag; float pinchFrom = -1;
        // set by the UI: true when a screen point is over a button or panel (a drag starting there doesn't turn the camera)
        public static System.Func<Vector2, bool> OverUi;
        static bool Free(Vector2 p) => OverUi == null || !OverUi(p);

        public void Snap() { if (target) { focus = target.position; hasFocus = true; Place(); } }

        // Both authored piers moor the ship on the east side. Look across the deck from the water on the west.
        public void FrameDock(Vector3? point)
        {
            atDock = point.HasValue;
            if (atDock) dockAim = point.Value;
        }

        public void MapCapture(bool takingPhoto) => occlusion?.UseFadedShip(!takingPhoto);

        public bool HidesAnchor(Vector3 anchor) => occlusion != null && occlusion.Blocks(transform.position, anchor);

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
            Place();
            if (occlusion == null) occlusion = new ExplorationOcclusion(gameObject.scene);
            occlusion.Update(transform.position, target.position + Vector3.up * .99f, Time.unscaledDeltaTime);
            // 12-12 (QS, review round 10): Reuse the trunk shader's focus fade and follow lead swaps via the actor slot.
            if (props == null)
            {
                props = new PropOcclusion(gameObject.scene);
                if (Game.GameSession.I) follower = Game.GameSession.I.GetComponent<Game.LeadPetFollower>();
            }
            Shader.SetGlobalFloat(FocusDist, Vector3.Distance(transform.position, target.position + Vector3.up * lookHeight));
            props.Update(transform.position, target.position, follower ? follower.Actor : null, Time.unscaledDeltaTime);
        }
        // 12-12 (QS, review round 10): Restore solid scenery during cutaways and on target loss.
        void ClearSight()
        {
            occlusion?.Dispose(); occlusion = null;
            props?.Dispose(); props = null;
            Shader.SetGlobalFloat(FocusDist, 0);
        }
        void OnDisable()
        {
            ClearSight();
            atDock = false; dockWeight = 0;
        }

        void Place()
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
                dist = Mathf.Lerp(dist, Mathf.Clamp(distance, 6.8f, 8.5f), dockWeight);
                var towards = Vector3.ProjectOnPlane(dockAim - focus, Vector3.up);
                eye += Vector3.ClampMagnitude(towards, 1.6f) * (.48f * dockWeight);
            }
            float cp = Mathf.Cos(pt), sp = Mathf.Sin(pt);
            var back = new Vector3(Mathf.Sin(useYaw) * cp, sp, -Mathf.Cos(useYaw) * cp);
            float want = dist;
            if (Physics.SphereCast(eye, 0.25f, back, out var hit, dist, groundMask, QueryTriggerInteraction.Ignore)) want = Mathf.Max(dist * 0.28f, hit.distance - 0.2f);
            k = Mathf.Lerp(k, want / dist, 1 - Mathf.Exp(-Time.deltaTime * (want / dist < k ? 12 : 3)));
            transform.position = eye + back * dist * k;
            transform.rotation = Quaternion.LookRotation(eye - transform.position, Vector3.up);
            if (kick > 0.0005f)
            {
                transform.position += transform.up * kick * Mathf.Sin(Time.time * 70f) + transform.right * kick * 0.6f * Mathf.Cos(Time.time * 53f);
                kick = Mathf.MoveTowards(kick, 0, Time.deltaTime * 0.3f);
            }
        }

        void ReadDrag()
        {
            Vector2 delta = Vector2.zero;
            var ts = Touchscreen.current;
            if (ts != null)
            {
                // two fingers on the camera side: pinch to zoom (and no turning while pinching)
                Vector2 a = default, b = default; int n = 0;
                foreach (var t in ts.touches)
                    if (t.press.isPressed && t.startPosition.ReadValue().x > Screen.width * dragZone) { if (n == 0) a = t.position.ReadValue(); else if (n == 1) b = t.position.ReadValue(); n++; }
                if (n >= 2)
                {
                    float gap = Vector2.Distance(a, b);
                    if (pinchFrom > 0) distance = Mathf.Clamp(distance * pinchFrom / Mathf.Max(gap, 1), minDistance, maxDistance);
                    pinchFrom = gap; dragTouch = -1;
                    return;
                }
                pinchFrom = -1;
                foreach (var t in ts.touches)
                {
                    if (!t.press.isPressed) { if (t.touchId.ReadValue() == dragTouch) dragTouch = -1; continue; }
                    int id = t.touchId.ReadValue();
                    if (dragTouch == -1 && t.press.wasPressedThisFrame && t.startPosition.ReadValue().x > Screen.width * dragZone && Free(t.startPosition.ReadValue())) dragTouch = id;
                    if (id == dragTouch) delta += t.delta.ReadValue();
                }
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
