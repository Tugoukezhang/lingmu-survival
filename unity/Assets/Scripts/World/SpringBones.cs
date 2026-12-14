// Ears, tails, manes and long fur swing after the body (owner 11-22: "宠物毛发是固定死的"). After the animation each frame,
// every secondary bone's tip is a small mass on a spring: it lags behind when the pet runs or turns, overshoots a little
// and settles back to where the clip put it, so the motion authored in Blender (tools/blender/pet_motions.py) still shows.
// 12-12 (QR, review round 9): Tripo also numbers some paws and faces. Pick soft joints by the skin weights of each rig.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    // 12-13 (QW, owner feedback): Unwind PetLife's saved pose before restoring the spring's underlying bones. 建议
    [DefaultExecutionOrder(61)]
    public class SpringBones : MonoBehaviour
    {
        public float stiffness = 0.16f;     // pull back towards the animated pose each step (0..1)
        public float damping = 0.22f;       // velocity lost each step
        public float gravity = 0.6f;        // m/s² of droop, scaled by the model's size
        public float inertia = 0.55f;       // how much of the body's own movement the tips ignore (more = more lag)

        class Node { public Transform bone, child; public Vector3 tipLocal; public float length; public Vector3 p, prev; public bool started; }
        readonly List<Node> nodes = new List<Node>();
        Vector3 lastRoot; float scale = 1;
        const float Step = 1 / 60f;
        float acc;
        // 12-13 (QW, owner feedback): Sample visual impulses on the animated skeleton. The replay alone moves the holder. 建议
        // 12-13 (QW, owner feedback): Only arena models need lower-leg anchors. Restore their local translations before the next sample.
        GaleArena.PetView arena;
        Transform[] braces;
        Vector3[] beforeBrace;
        bool braced;
        internal PetLife life;
        Animator animator;
        float limit = 18;
        Transform skull, brush, earL, earR, foreL, foreR;
        // 12-13 (QX-C, pet motion): Reserve space at spawn for the pup's two ear chains, tail, braking pose and four braces. 建议
        readonly List<(Transform bone, Quaternion local)> restore = new List<(Transform, Quaternion)>(24);
        void Turn(Transform bone, Quaternion delta)
        {
            if (!bone) return;
            restore.Add((bone, bone.localRotation));
            bone.rotation = delta * bone.rotation;
        }
        void Undo()
        {
            // 12-13 (QW, owner feedback): Unwind even when a clip is culled or a held pose is sampled twice. 建议
            if (braced)
            {
                for (int i = 0; i < braces.Length; i++)
                    if (braces[i]) braces[i].localPosition = beforeBrace[i];
                braced = false;
            }
            for (int i = restore.Count - 1; i >= 0; --i)
            {
                var entry = restore[i];
                if (entry.bone) entry.bone.localRotation = entry.local;
            }
            restore.Clear();
        }
        void OnDisable()
        {
            Undo();
            foreach (var n in nodes) n.started = false;
        }

        public static SpringBones Add(GameObject model)
        {
            var s = model.GetComponent<SpringBones>() ?? model.AddComponent<SpringBones>();
            s.Build();
            return s.nodes.Count > 0 ? s : null;
        }

        static bool IsBody(Transform t) => t.name.Contains("Limb") || t.name.Contains("Spine") || t.name.Contains("Head") || t.name.Contains("Root");
        static bool LeadsToLeg(Transform t)
        {
            foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c != t && c.name.Contains("Limb")) return true;
            return false;
        }

        void Build()
        {
            nodes.Clear();
            var all = GetComponentsInChildren<Transform>(true);
            var picked = new List<Transform>();
            // 12-12 (QR, review round 9): ModelLibrary sets the same key before Add in every scene, including GaleArena.
            string key = gameObject.name;
            string species = key.StartsWith("pet_", System.StringComparison.Ordinal) ? key.Substring("pet_".Length) : key;
            // 12-13 (QW, owner feedback): Evolved skins inherit the same weighted ears and tail instead of the generic numbered-bone fallback.
            species = PetLife.BaseRig(species);
            // 12-13 (QW, owner feedback): Damp the long heavy plumes and allow the pup a lighter, shorter rebound. 建议
            // 12-13 (QW, owner feedback): Match PetLife even when an evolved mesh wraps the Animator in a child object.
            animator = GetComponentInChildren<Animator>();
            (stiffness, damping, inertia, limit) = species switch
            {
                "fox" => (.19f, .30f, .34f, 17f),
                "pup" => (.22f, .27f, .39f, 19f),
                "acorn" => (.26f, .36f, .22f, 12f),
                "shadecat" => (.17f, .35f, .26f, 14f),
                _ => (stiffness, damping, inertia, limit)
            };
            var (head, left, right, tail) = PetLife.Joints(species);
            var (frontL, frontR) = PetClips.Forelegs(species);
            foreach (var t in all)
            {
                // 12-12 (QR, review round 9): Keep weighted tips and ornaments beyond the shared roots. Skip empty leaves. 建议
                string id = t.name;
                // 12-13 (QW, owner feedback): Cache the actual weighted contact joints, including the fox's unusual right leg.
                if (id.EndsWith(head, System.StringComparison.Ordinal)) skull = t;
                if (id == left) earL = t;
                if (id == right) earR = t;
                if (id == tail) brush = t;
                if (frontL != null && id.EndsWith(frontL, System.StringComparison.Ordinal)) foreL = t;
                if (frontR != null && id.EndsWith(frontR, System.StringComparison.Ordinal)) foreR = t;
                bool secondary = id == left || id == right || id == tail || (species switch
                {
                    // 12-12 (QR, review round 9): Fox 24–26 carry a forepaw, pup 15 the nose and cat 6–7 the neck and skull. 建议
                    // 12-13 (QW, owner feedback): PetLife now supplies both ear roots. The bell follows separately. 建议
                    // 12-13 (QX-C, pet motion): Only the weighted extra joint follows the plume or fin. Keep the original root names.
                    "fox" => id is "bone_22" or "CloudTip",
                    "pup" => id is "bone_19" or "bone_20" or "bone_30" or "bone_34" or "bone_35" ||
                             id.EndsWith("Tail_0", System.StringComparison.Ordinal),
                    "shadecat" => id is "bone_42" or "bone_43" or "CloudTip",
                    "acorn" => id is "Ear2.L" or "Ear2.R" or "Tail2" or "Tail3",
                    "shark" => id == "CloudFin",
                    "starbear" => id is "CloudEar0" or "CloudEar1",
                    // 12-12 (QR, review round 9): Preserve the previous selection for other rigs.
                    _ => (id.StartsWith("bone_") && !IsBody(t) && !LeadsToLeg(t)) ||
                         id.StartsWith("Tail") || id.StartsWith("Ear") || id.StartsWith("Cap")
                });
                if (!secondary) continue;
                if (t.GetComponentInParent<SkinnedMeshRenderer>() == null && t.parent == null) continue;
                picked.Add(t);
            }
            // parents before children, so a tail swings from its root out
            picked.Sort((a, b) => Depth(a).CompareTo(Depth(b)));
            foreach (var t in picked)
            {
                Transform child = null;
                foreach (Transform c in t) if (picked.Contains(c)) { child = c; break; }
                var n = new Node { bone = t, child = child };
                if (child) n.tipLocal = child.localPosition;
                else
                {
                    // the last bone of a chain: as long as its parent bone, pointing the same way
                    var parentLen = t.parent ? t.localPosition : Vector3.up * 0.05f;
                    n.tipLocal = Quaternion.Inverse(t.localRotation) * parentLen * 0.8f;
                }
                n.length = Vector3.Scale(n.tipLocal, t.lossyScale).magnitude;
                if (n.length > 1e-5f) nodes.Add(n);
            }
            var r = GetComponentInChildren<Renderer>();
            scale = r ? Mathf.Max(0.1f, r.bounds.size.y) : 1;
            lastRoot = transform.position;
        }

        static int Depth(Transform t) { int d = 0; while (t.parent) { d++; t = t.parent; } return d; }

        // 12-13 (QW, owner feedback): Use the first joint carrying sole weights. Some Tripo legs begin with a numbered bone. 建议
        internal void BindArena(GaleArena.PetView pet)
        {
            arena = pet;
            animator = pet.anim;
            // 12-13 (QX-C, pet motion): Parented battle models bypass Blink's standalone PetLife hook. Bind faces without field AI.
            if (!pet.boss) life = PetLife.BindFace(gameObject, animator);
            if (!pet.skin) return;
            braces = new Transform[4];
            beforeBrace = new Vector3[braces.Length];
            int count = 0;
            foreach (var bone in pet.skin.bones)
            {
                if (!bone) continue;
                string id = bone.name;
                if (pet.boss)
                {
                    if (id == "Head") skull = bone;
                    if (id == "Ear1.L") earL = bone;
                    if (id == "Ear1.R") earR = bone;
                    if (id == "Tail1") brush = bone;
                    continue;
                }
                if (pet.species == "fox" && id == "bone_20") earR = bone;
                bool Ends(string suffix) => id.EndsWith(suffix, System.StringComparison.Ordinal);
                bool support = pet.species switch
                {
                    "fox" => id == "bone_24" || Ends("0_Right_Limb_1") || Ends("0_Left_Limb_1") || Ends("1_Right_Limb_0"),
                    "shadecat" => Ends("1_Right_Limb_1") || Ends("1_Left_Limb_1") || Ends("0_Right_Limb_0") || Ends("0_Left_Limb_1"),
                    "pup" => Ends("_Limb_1"),
                    "acorn" => id is "LowerArm.L" or "LowerArm.R" or "Shin.L" or "Shin.R",
                    "shark" or "starbear" => Ends("_LowerLeg"),
                    _ => false
                };
                if (support && count < braces.Length) braces[count++] = bone;
            }
        }

        // 12-13 (QW, owner feedback): Undo the visual push and tilt below each knee, leaving the replay and the ring at the planted feet. 建议
        void Brace(GaleArena.PetView p)
        {
            if (p.boss || braces == null || p.recoil == 0 || p.hop > 0) return;
            var back = p.holder.rotation * Quaternion.Inverse(p.jelly.rotation);
            var pivot = p.jelly.position + p.push;
            var feet = p.jelly.position;
            feet.y = p.holder.position.y;
            for (int i = 0; i < braces.Length; i++)
            {
                var leg = braces[i];
                if (!leg) continue;
                beforeBrace[i] = leg.localPosition;
                var planted = feet + back * (leg.position - pivot);
                Turn(leg, back);
                leg.position = planted;
            }
            braced = true;
        }

        // 12-13 (QW, owner feedback): Clear additive offsets before sampling. A locked model holds its exact offsets without integrating again. 建议
        void Update()
        {
            Undo();
            // 12-13 (QW, owner feedback): Arena joints are always a late pass, including a temporarily missing Animator.
            if (!animator && arena == null) Animate();
        }

        // 12-13 (QW, owner feedback): The Animator writes bone transforms after OnAnimatorMove, so animated rigs add their offsets in LateUpdate. Defining OnAnimatorMove would also take over root motion.
        void LateUpdate()
        {
            // 12-13 (QW, owner feedback): Sample the final animated pose for both the winged guardian and the ordinary pets.
            if (animator || arena != null) Animate();
        }

        void Animate()
        {
            var p = arena;
            if (p != null)
            {
                // 12-13 (QX-C, pet motion): A planted wrist must not receive another dash, brake or ground brace over a rim take.
                if (p.tin != null && life && life.OnRim)
                {
                    if (nodes.Count > 0) Integrate();
                    return;
                }
                var axes = p.holder.rotation;
                var right = axes * Vector3.right;
                var forward = axes * Vector3.forward;
                float dash = Mathf.SmoothStep(0, 1, (p.drive - 3) / 6);
                float brake = p.brake, bow = p.crouch;
                // 12-13 (QW, owner feedback): Look with the skull, never the feet. The impact is already directed by the visual root. 建议
                float nod = 2.5f * p.idle * Mathf.Sin(p.phase) - 6 * dash + 4 * bow + 5 * brake - 5 * p.flinch;
                Turn(skull, Quaternion.AngleAxis(p.glance * p.idle, Vector3.up) * Quaternion.AngleAxis(nod, right));
                var stream = Quaternion.AngleAxis(-12 * dash - 6 * bow + 8 * brake, right);
                Turn(earL, stream);
                Turn(earR, stream);
                Turn(brush, Quaternion.AngleAxis(-11 * dash + 12 * brake, right)
                    * Quaternion.AngleAxis(-.7f * p.bank + 9 * brake, forward));
                Turn(foreL, Quaternion.AngleAxis(12 * dash - 9 * brake + 5 * bow, right));
                Turn(foreR, Quaternion.AngleAxis(8 * dash - 12 * brake + 5 * bow, right));
                // 12-13 (QW, owner feedback): Do not let a stored spring tip cancel the keyed follow-through during impact. 建议
                if (p.hitAge < 10)
                {
                    foreach (var n in nodes) n.started = false;
                    lastRoot = transform.position;
                    acc = 0;
                }
                else if (nodes.Count > 0) Integrate();
                float ears = p.idle * Mathf.Sin(p.phase - GaleArena.BreathRate * (4f / 30)) - p.flinch;
                float tail = p.idle * Mathf.Sin(p.phase - GaleArena.BreathRate * (6f / 30));
                // 12-13 (QW, owner feedback): The idle pose has no hit normal. Always supply a valid rotation axis.
                var axis = p.knock == Vector3.zero ? right : Vector3.Cross(Vector3.up, p.knock);
                float first = GaleFx.Kick(p.hitAge - 1), second = GaleFx.Kick(p.hitAge - 2);
                var flick = Quaternion.AngleAxis(12 * first, axis) * Quaternion.AngleAxis(8 * ears, right);
                Turn(earL, flick);
                Turn(earR, flick);
                Turn(brush, Quaternion.AngleAxis(-11 * second, axis) * Quaternion.AngleAxis(9 * tail, Vector3.up));
                // 12-13 (QW, owner feedback): The two upright rigs have no separate ear or tail bones. Let the arms trail instead. 建议
                if (!earL && !brush)
                {
                    Turn(foreL, Quaternion.AngleAxis(7 * ears + 10 * first, right));
                    Turn(foreR, Quaternion.AngleAxis(-6 * tail + 8 * second, right));
                }
                Brace(p);
                return;
            }
            // 12-13 (QW, owner feedback): Write the field gesture last, then restore it first on the next Update.
            if (nodes.Count > 0) Integrate();
            if (life && life.isActiveAndEnabled) life.ApplyPose();
        }

        void Integrate()
        {
            // the body's own movement this frame, partly kept by the tips (they lag)
            var move = transform.position - lastRoot; lastRoot = transform.position;
            // 12-13 (QW, owner feedback): Freeze on the actual hold and re-seed world tips on teleports. 建议
            bool held = arena != null && arena.locked;
            if (move.sqrMagnitude > 4)
            {
                move = Vector3.zero;
                foreach (var node in nodes) node.started = false;
            }
            // 12-13 (QW, owner feedback): Never accumulate a second spring step during hit-stop. 建议
            acc = held ? 0 : Mathf.Min(acc + Time.deltaTime, Step * 4);
            int steps = 0;
            while (acc >= Step) { acc -= Step; steps++; }
            foreach (var n in nodes)
            {
                var b = n.bone;
                var animTip = b.TransformPoint(n.tipLocal);
                n.length = (animTip - b.position).magnitude;
                if (!n.started) { n.p = n.prev = animTip; n.started = true; continue; }
                n.p += move * (1 - inertia); n.prev += move * (1 - inertia);   // the rest of the move is left behind: the tip trails
                for (int i = 0; i < steps; i++)
                {
                    var v = (n.p - n.prev) * (1 - damping);
                    n.prev = n.p;
                    n.p += v + Vector3.down * gravity * scale * Step * Step;
                    n.p += (animTip - n.p) * stiffness;
                    var d = n.p - b.position;
                    if (d.sqrMagnitude > 1e-10f) n.p = b.position + d.normalized * n.length;
                }
                var from = animTip - b.position; var to = n.p - b.position;
                if (from.sqrMagnitude > 1e-10f && to.sqrMagnitude > 1e-10f)
                {
                    var delta = Quaternion.FromToRotation(from, to);
                    delta.ToAngleAxis(out float ang, out var ax);
                    if (ang > 180f) ang -= 360f;
                    // 12-13 (QW, owner feedback): Limit over-swing per rig and restore the keyed pose on culling or disable.
                    if (Mathf.Abs(ang) > limit) delta = Quaternion.AngleAxis(Mathf.Sign(ang) * limit, ax);
                    // 12-13 (QW, owner feedback): Preserve the keyed ear and bell lead on field pets. The solver only supplies residual inertia. 建议
                    // 12-13 (QX-C, pet motion): Keep the authored follow-through visible in battle as well as on the island. 建议
                    Turn(b, life ? Quaternion.Slerp(Quaternion.identity, delta, .47f) : delta);
                }
            }
        }
    }
}
