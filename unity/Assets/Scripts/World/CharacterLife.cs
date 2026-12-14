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
        PlayerMover hero;
        NpcIdle resident;
        LeadPetFollower pet;
        GameSession session;
        Camera cam;
        SkinnedMeshRenderer face;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        Material neutral, smile, surprise;
        CharacterSprings springs;
        float happyEnd, ahaEnd, greetEnd;
        public float LookWeight => gazeWeight;
        public int LastGroundedFrame { get; private set; } = -1;
        float gazeWeight, yaw, pitch, talk, angle, turn, lastHeading, pivotTime;
        Quaternion gaze = Quaternion.identity;
        bool nearby, pending, handIn, human, wroteHead;
        int lastIK = -1;
        Quaternion headSample, headResult;
        struct Foot
        {
            public bool planted;
            public Vector3 pin;
            public Quaternion rotation;
            public Transform thigh, knee;
        }
        Foot l, r;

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
                a.left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                a.right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                a.l.thigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                a.l.knee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                a.r.thigh = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                a.r.knee = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            }
            else foreach (var joint in joints) if (joint.name == "Head") a.head = joint;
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
            a.springs.Bind(joints, actor, player, animator);
            return a;
        }

        // 12-13 (QX-H, characters): Allocate once, preserve the actor's toon settings. A Blink material has priority.
        Material Expression(string path)
        {
            var tex = Resources.Load<Texture2D>(path);
            if (!tex) return null;
            var mat = new Material(neutral) { name = path };
            mat.SetTexture(BaseMap, tex);
            return mat;
        }
        void Display(Material want)
        {
            if (!face || !neutral) return;
            var current = face.sharedMaterial;
            if (current != neutral && current != smile && current != surprise) return;
            if (!want) want = neutral;
            if (current != want) face.sharedMaterial = want;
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
            if (hero && hero.Speaker) Smile();
            else handIn = true;
        }
        public void Action(string clip)
        {
            greetEnd = 0;
            if (clip == "greet_01") { Smile(); greetEnd = happyEnd; }
            else if (clip == "cheer") Smile();
        }
        // 12-13 (QX-H, characters): A new expression wins over an unfinished one, on the scaled animation clock. 建议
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
            turn = Mathf.MoveTowards(turn, Mathf.Clamp01((Mathf.Abs(delta) / Mathf.Max(.001f, dt) - 170) / 250), dt * 12);
            pivotTime += dt * 4 * turn;
            if (handIn && hero && (hero.Speaker || hero.isActiveAndEnabled))
            { Smile(); handIn = false; }
            if (pending && hero && hero.isActiveAndEnabled && session && !session.BattleResultOpen && !session.Clock.Paused)
            { Smile(); pending = false; }
            nearby = cam && (cam.transform.position - root.position).sqrMagnitude <= 900 && session && session.Battle == null;
            if (!nearby || !head) { l.planted = r.planted = false; gazeWeight = talk = 0; return; }
            Vector3 target = default;
            bool looking = false;
            bool speaking = false;
            if (hero)
            {
                var spot = hero.Prompt;
                // 12-13 (QX-H, characters): TalkFocus places the visual pair independently of the gameplay prompt. 建议
                if (hero.Speaker)
                {
                    target = hero.Speaker.position + Vector3.up * .98f;
                    looking = speaking = true;
                }
                else if (spot != null)
                {
                    target = spot.pos + Vector3.up * (spot.kind == "npc" ? 1f : .48f);
                    looking = (spot.pos - root.position).sqrMagnitude < 9;
                }
                if (!speaking && pet && pet.Actor)
                {
                    var p = pet.Actor.transform.position + Vector3.up * .42f;
                    if ((p - root.position).sqrMagnitude < 5 && (!looking || (p-head.position).sqrMagnitude < (target-head.position).sqrMagnitude))
                    { target = p; looking = true; }
                }
                if (hero.Acting && !speaking) looking = false;
                if (Time.time < greetEnd && !speaking) { target = cam.transform.position; looking = true; }
            }
            else if (resident && resident.isActiveAndEnabled && session.player)
            {
                var listener = resident.Listener;
                target = (listener ? listener : session.player).position + Vector3.up * (.73f * GameSession.HeroHeight);
                looking = (session.player.position-root.position).sqrMagnitude <= 9;
                speaking = looking && resident.Speaking;
            }
            talk = Mathf.MoveTowards(talk, speaking && !hero ? 1 : 0, dt*5);
            var d = Quaternion.Euler(0, -angle, 0) * (target - head.position);
            float side = Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
            float down = -Mathf.Atan2(d.y, new Vector2(d.x,d.z).magnitude)*Mathf.Rad2Deg;
            looking &= d.sqrMagnitude > .04f && Mathf.Abs(side) < 105;
            float fade = 1 - Mathf.Exp(-dt * 9);
            yaw = Mathf.Lerp(yaw, looking ? Mathf.Clamp(side,-46,46) : 0, fade);
            pitch = Mathf.Lerp(pitch, looking ? Mathf.Clamp(down,-20,22) : 0, fade);
            gazeWeight = Mathf.MoveTowards(gazeWeight, looking ? 1 : 0, dt*4);
            gaze = Quaternion.Euler(pitch, yaw, 0);
        }

        // 12-13 (QX-H, characters): Use the same terrain and dock heights as the existing root correction, plus physical steps. 建议
        float Floor(Vector3 p)
        {
            float h = GroundContact.GroundAt(p, out var surface) ? surface : root.position.y;
            if (Physics.Raycast(new Vector3(p.x,h+.25f,p.z),Vector3.down,out var hit,.42f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                && hit.normal.y > .72f && !hit.transform.IsChildOf(root) && Mathf.Abs(hit.point.y-h)<.17f)
                h = Mathf.Max(h,hit.point.y);
            return h;
        }

        // 12-13 (QX-H, characters): Anchor the stance in world space. Swing follows the clip, with an extra lift for a planted pivot. 建议
        float Ground(AvatarIKGoal leg, Transform ankle, ref Foot foot, float cycle, float speed, float shift, float bottom, float ground)
        {
            Vector3 p = anim.GetIKPosition(leg);
            float phase = Mathf.Repeat(cycle + shift + .25f, 1) - .25f;
            float run = Mathf.Clamp01(speed - 1);
            float start = Mathf.Lerp(-.14f, -.074f, run), end = Mathf.Lerp(.31f, .124f, run);
            float lift = Mathf.Max(0, Mathf.Sin((pivotTime + shift) * Mathf.PI * 2)) * turn;
            bool planted = (speed < .04f || (phase >= start && phase <= end)) && lift < .05f;
            if (planted && (!foot.planted || (foot.pin - p).sqrMagnitude > .16f))
            {
                foot.pin = p;
                float y = Floor(p);
                var normal = new Vector3(y - Floor(p + Vector3.right * .1f), .1f, y - Floor(p + Vector3.forward * .1f)).normalized;
                normal = Vector3.RotateTowards(Vector3.up, normal, .38f, 0);
                foot.rotation = Quaternion.FromToRotation(Vector3.up, normal) * anim.GetIKRotation(leg);
                foot.pin.y = y + bottom;
            }
            foot.planted = planted;
            var goal = foot.pin;
            if (!planted)
            {
                goal = p;
                float y = Floor(p);
                goal.y = Mathf.Max(y + bottom, p.y + y - ground) + .045f * lift;
            }
            anim.SetIKPositionWeight(leg, 1);
            anim.SetIKPosition(leg, goal);
            anim.SetIKRotationWeight(leg, planted ? 1 : 0);
            if (!planted) return 0;
            anim.SetIKRotation(leg, foot.rotation);

            // 12-13 (QX-H, characters): Let the pelvis yield on the downhill leg so an extended knee cannot drag a pinned boot. 建议
            if (!foot.thigh || !foot.knee) return 0;
            var hip = foot.thigh.position;
            var knee = foot.knee.position;
            float length = (hip - knee).magnitude + (knee - ankle.position).magnitude - .002f;
            var d = hip - goal;
            float reach = Mathf.Sqrt(Mathf.Max(0, length * length - d.x * d.x - d.z * d.z));
            return Mathf.Clamp(d.y - reach, 0, .065f);
        }

        // 12-13 (QX-H, characters): Only touch Animator goals here. Leave jump, sit, tools and every other action alone. 建议
        void OnAnimatorIK(int layer)
        {
            if (layer != 0 || !human || !nearby || !head) return;
            if (lastIK != Time.frameCount - 1) l.planted = r.planted = false;
            lastIK = Time.frameCount;
            anim.SetLookAtWeight(gazeWeight,.08f,.78f,.65f,.52f);
            anim.SetLookAtPosition(head.position + Quaternion.Euler(0, angle, 0)*gaze*Vector3.forward*2);
            var state = anim.GetCurrentAnimatorStateInfo(0);
            if (!left || !right || state.shortNameHash != Move || anim.IsInTransition(0) || (hero && (!hero.enabled || hero.Acting)))
            { l.planted = r.planted = false; return; }
            float cycle = state.normalizedTime * 2;
            float speed = anim.GetFloat(Speed);
            float ground = Floor(root.position);
            float a = Ground(AvatarIKGoal.LeftFoot, left, ref l, cycle, speed, 0, anim.leftFeetBottomHeight, ground);
            float b = Ground(AvatarIKGoal.RightFoot, right, ref r, cycle, speed, .5f, anim.rightFeetBottomHeight, ground);
            anim.bodyPosition -= Vector3.up * Mathf.Max(a, b);
            LastGroundedFrame = Time.frameCount;
        }

        // 12-13 (QX-H, characters): Unwind the accessory offsets first, also when animation is culled.
        void Restore()
        {
            if (springs) springs.Restore();
            if (wroteHead && head && head.localRotation.Equals(headResult)) head.localRotation = headSample;
            wroteHead = false;
        }
        void OnDisable()
        {
            Restore();
            Display(neutral);
            l.planted = r.planted = false;
            gazeWeight = talk = turn = 0;
        }

        // 12-13 (QX-H, characters): Generic rigs use the same clamped target after their animation is written. Never change a root here. 建议
        void LateUpdate()
        {
            Display(Time.time < ahaEnd ? surprise : Time.time < happyEnd ? smile : neutral);
            Restore();
            if (!head || !nearby || !anim || !anim.isActiveAndEnabled) return;
            if (lastIK == Time.frameCount && talk <= 0) return;
            headSample = head.localRotation;
            Quaternion offset = lastIK == Time.frameCount ? Quaternion.identity : Quaternion.Slerp(Quaternion.identity,gaze,gazeWeight*.7f);
            if (talk > 0) offset *= Quaternion.Euler(4*talk*Mathf.Sin(Time.time*6),0,3*talk*Mathf.Sin(Time.time*3));
            var facing = Quaternion.Euler(0,angle,0);
            head.rotation = facing * offset * Quaternion.Inverse(facing) * head.rotation;
            headResult = head.localRotation; wroteHead = true;
        }
    }
}
