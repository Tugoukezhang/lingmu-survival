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
        SkinnedMeshRenderer coat;
        Transform tuft;
        int sweep, lift, trail;
        float tipBend, tipSpeed;
        Vector3 probe, lastTip;
        Vector2 bend, bendSpeed;
        bool tracking;
        // 12-13 (QW, owner feedback): Sample visual impulses on the animated skeleton. The replay alone moves the holder. 建议
        // 12-13 (QW, owner feedback): Only arena models need lower-leg anchors. Restore their local translations before the next sample.
        GaleArena.PetView arena;
        Transform[] braces;
        Vector3[] beforeBrace;
        (Vector3 point, Quaternion rotation)[] stance;
        int pawL = -1, pawR = -1;
        bool braced;
        internal PetLife life;
        // Use the visible countdown and mood. A hidden combat result cannot change the face early.
        // Smile on each pet's own hop instead of closing the entire row's eyes at once.
        internal bool HappyEyes(float t) => arena != null && arena.Wild
            ? arena.leap > .34f : Mathf.Repeat(t, 1) < .65f;

        internal string WildExpression
        {
            get
            {
                var p = arena;
                if (p == null || !p.foe || p.boss || p.tin != null || p.revealedDaze ||
                    p.idle < .95f || p.hitAge < 10 || p.charging || p.reaction > 0) return null;
                if (p.Mood == 0 && p.gather > 0)
                {
                    // A quick squeeze on the paw press leaves the target visible during the wind-up.
                    float press = p.species switch
                    {
                        "fox" or "shadecat" => .72f, "shark" or "starbear" => .36f, _ => .54f
                    };
                    if (Mathf.Abs(p.gather - press) < .13f) return p.shy ? "startled" : "squint";
                }
                if (p.Mood == 1 && p.listen > .94f) return "happy";
                return null;
            }
        }
        Animator animator;
        float limit = 18;
        Transform skull, brush, earL, earR, foreL, foreR, chest, wingL, wingR;
        Transform elbowL, elbowR, wristL, wristR, tip;
        // 12-13 (QX-C, pet motion): Reserve space at spawn for the pup's two ear chains, tail, braking pose and four braces. 建议
        readonly List<(Transform bone, Quaternion local)> restore = new List<(Transform, Quaternion)>(32);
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
            if (coat)
            {
                coat.SetBlendShapeWeight(sweep, 0);
                coat.SetBlendShapeWeight(lift, 0);
                if (trail >= 0) coat.SetBlendShapeWeight(trail, 0);
            }
            tracking = false;
            bend = bendSpeed = Vector2.zero;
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
                if (id is "CloudTip" or "Tail3" || id.EndsWith("Tail_0", System.StringComparison.Ordinal)) tuft = t;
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

            if (!tuft) tuft = brush;
            if (!tuft || GaleFx.MotionReduced()) return;
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skin.sharedMesh;
                if (skin.name == "far" || !mesh || mesh.blendShapeCount == 0) continue;
                sweep = mesh.GetBlendShapeIndex("CoatSweep");
                lift = mesh.GetBlendShapeIndex("CoatLift");
                if (sweep < 0 || lift < 0) continue;
                trail = mesh.GetBlendShapeIndex("CoatTrail");
                coat = skin;
                // Track a point on the end of the brush, not its nearly stationary pivot.
                var box = mesh.bounds;
                var sample = box.center + Vector3.Scale(box.size,
                    new Vector3(0, -.35f, species == "acorn" ? .27f : -.19f));
                probe = tuft.InverseTransformPoint(skin.transform.TransformPoint(sample));
                break;
            }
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
            if (!pet.boss) stance = new (Vector3, Quaternion)[braces.Length];
            int count = 0;
            // Include control joints omitted from the renderer's weighted bone list.
            foreach (var bone in pet.boss ? pet.skin.bones : GetComponentsInChildren<Transform>(true))
            {
                if (!bone) continue;
                string id = bone.name;
                if (pet.boss)
                {
                    if (id == "WingShoulder.L") foreL = bone;
                    if (id == "WingShoulder.R") foreR = bone;
                    if (id == "WingForearm.L") elbowL = bone;
                    if (id == "WingForearm.R") elbowR = bone;
                    if (id == "WingTip.L") wingL = bone;
                    if (id == "WingTip.R") wingR = bone;
                    if (id == "Head") skull = bone;
                    if (id == "Ear1.L") earL = bone;
                    if (id == "Ear1.R") earR = bone;
                    if (id == "Tail1") brush = bone;
                    continue;
                }
                if (pet.species == "fox" && id == "bone_20") earR = bone;
                bool Ends(string suffix) => id.EndsWith(suffix, System.StringComparison.Ordinal);
                if (Ends(pet.species switch
                    {
                        "fox" => "Spine_1", "pup" or "shadecat" => "Spine_2",
                        "acorn" => "Chest", _ => "UpperChest"
                    })) chest = bone;
                if (id == "CloudTip" || Ends("Tail_0")) tip = bone;
                if (pet.species is "shark" or "starbear")
                {
                    if (Ends("Left_LowerArm")) elbowL = bone;
                    if (Ends("Right_LowerArm")) elbowR = bone;
                    if (Ends("Left_Hand")) wristL = bone;
                    if (Ends("Right_Hand")) wristR = bone;
                }
                bool support = pet.species switch
                {
                    "fox" => id == "bone_24" || Ends("0_Right_Limb_1") || Ends("0_Left_Limb_1") || Ends("1_Right_Limb_0"),
                    "shadecat" => Ends("1_Right_Limb_1") || Ends("1_Left_Limb_1") || Ends("0_Right_Limb_0") || Ends("0_Left_Limb_1"),
                    "pup" => Ends("_Limb_1"),
                    "acorn" => id is "LowerArm.L" or "LowerArm.R" or "Shin.L" or "Shin.R",
                    "shark" or "starbear" => Ends("_LowerLeg"),
                    _ => false
                };
                if (!support || count >= braces.Length) continue;
                if (foreL && bone.IsChildOf(foreL)) pawL = count;
                if (foreR && bone.IsChildOf(foreR)) pawR = count;
                braces[count++] = bone;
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
            if (coat)
            {
                if (coat.isVisible) BrushTips();
                else tracking = false;
            }
        }

        // Read the final animated tail, including its spring bones and late gestures.
        // A travelling wave sweeps across the locks before the lighter ends lift.
        void BrushTips()
        {
            var point = tuft.TransformPoint(probe);
            float dt = Time.deltaTime;
            if (dt <= 0 || (arena != null && arena.locked)) { lastTip = point; return; }
            Vector3 travel = (point - lastTip) / scale;
            lastTip = point;
            if (!tracking || travel.sqrMagnitude > .64f || dt > .2f)
            {
                tracking = true;
                bend = bendSpeed = Vector2.zero;
                tipBend = tipSpeed = 0;
            }
            else
            {
                var local = coat.transform.InverseTransformDirection(travel) / dt;
                // X follows a sideways flick, -Z is up. Forward speed streams
                // the ends back. Lock length limits deflection even on impact.
                var target = Vector2.ClampMagnitude(new Vector2(-local.x,
                    local.z + .38f * local.y + .18f * local.x), 1);
                int steps = Mathf.CeilToInt(Mathf.Min(dt, .1f) * 120);
                float h = Mathf.Min(dt, .1f) / steps;
                for (int i = 0; i < steps; i++)
                {
                    bendSpeed.x += ((target.x - bend.x) * 529 - 24 * bendSpeed.x) * h;
                    bendSpeed.y += ((target.y - bend.y) * 289 - 19 * bendSpeed.y) * h;
                    bend += bendSpeed * h;
                    // Follow the undercoat rather than the holder. Keep the same
                    // substeps through frame-rate changes and pause on hit-stop.
                    tipSpeed += ((Mathf.Clamp(bend.x, -1, 1) - tipBend) * 484 - 30 * tipSpeed) * h;
                    tipBend += tipSpeed * h;
                }
            }
            var weight = Vector2.ClampMagnitude(bend, 1) * 100;
            coat.SetBlendShapeWeight(sweep, weight.x);
            coat.SetBlendShapeWeight(lift, weight.y);
            if (trail >= 0) coat.SetBlendShapeWeight(trail, 100 * Mathf.Clamp(tipBend, -1, 1));
        }

        // Guide the weighted upper arm, then bend the elbow toward the actual wrist.
        // These two rigs start with different arm spreads and bone roll.
        void Reach(Transform shoulder, Transform elbow, Transform wrist, Vector3 direction, float weight)
        {
            if (!shoulder || weight <= 0) return;
            var end = wrist ? wrist : elbow;
            if (!end) return;
            var arm = end.position - shoulder.position;
            if (arm.sqrMagnitude < .00001f) return;
            var lift = Quaternion.FromToRotation(arm, direction);
            // Limit the reach before blending. A small target angle must not snap to full reach at half weight.
            var reach = Quaternion.RotateTowards(Quaternion.identity, lift, 76);
            Turn(shoulder, Quaternion.Slerp(Quaternion.identity, reach, weight));
            if (!elbow || !wrist) return;
            var palm = wrist.position - elbow.position;
            if (palm.sqrMagnitude > .00001f)
            {
                var bend = Quaternion.FromToRotation(palm, direction + Vector3.up * .68f);
                Turn(elbow, Quaternion.Slerp(Quaternion.identity,
                    Quaternion.RotateTowards(Quaternion.identity, bend, 46), weight));
            }
        }

        // Preserve the clip's planted paws and intentional lifts. Remove only the added lean
        // and weight shift from each supporting joint, never the arena's collision separation.
        void SaveStance(GaleArena.PetView p)
        {
            var level = p.holder.rotation * Quaternion.Inverse(p.jelly.rotation);
            var origin = p.jelly.position;
            var basePoint = origin - p.step;
            basePoint.y = p.holder.position.y + p.step.y;
            for (int i = 0; i < braces.Length; ++i)
            {
                var leg = braces[i];
                if (leg) stance[i] = (basePoint + level * (leg.position - origin), level * leg.rotation);
            }
        }

        void SetPaws(GaleArena.PetView p, Vector3 forward, Vector3 right, float left, float rightPaw)
        {
            float weight = p.idle;
            for (int i = 0; i < braces.Length; ++i)
            {
                var leg = braces[i];
                if (!leg) continue;
                beforeBrace[i] = leg.localPosition;
                float step = i == pawL ? left : i == pawR ? rightPaw : 0;
                // Separate planted correction from the free paw's arc. A large chest turn
                // used to consume the whole correction budget, cancelling the actual step.
                var plant = Vector3.ClampMagnitude(stance[i].point - leg.position, .068f * p.DisplayHeight);
                var arc = (Vector3.up + .45f * forward) * (step * .095f * p.DisplayHeight);
                var rotation = Quaternion.AngleAxis(-24 * step, right) * stance[i].rotation;
                var delta = rotation * Quaternion.Inverse(leg.rotation);
                Turn(leg, Quaternion.RotateTowards(Quaternion.identity, delta, (17 + 18 * step) * weight));
                leg.position += Vector3.ClampMagnitude(plant + arc, .115f * p.DisplayHeight) * weight;
            }
            braced = true;
        }

        // Only unseated wild pets use these beats. Read the arena clock so impact holds,
        // pauses and replays never advance a secondary gesture on their own.
        void WildPose(GaleArena.PetView p, Vector3 right, Vector3 forward)
        {
            // A pull interrupts the free look. Shy pets draw their chin in, bold ones lean
            // into a paw. The existing stance solver anchors the other three feet.
            float w = p.idle, load = w * p.poise, guard = w * p.watchPull;
            float tilt = w * p.tilt, beat = w * Mathf.Sin(p.phase - .55f);
            // Brace as tension rises, then ease the shoulders and breathe against a sustained pull.
            // Both signals use the arena clock, and drawLean is zero in reduced-motion mode.
            float rising = Mathf.Max(0, p.watchPull - p.drawLean);
            float lean = w * Mathf.Min(1, p.drawLean * (.70f + .08f * beat + 4.4f * rising));
            float listen = w * p.listen * (1 - p.watchPull + .32f * p.drawLean);
            float gather = w * Mathf.Sin(Mathf.PI * p.gather);
            float joy = w * p.happy * p.leap;
            float flex = w * p.happy * p.coil;
            float bend = 5 * load - 2 * listen + 4 * flex - 3 * joy + (p.shy ? -6 : 5) * guard;
            float nod = -8 * load - 5 * listen + 2 * beat - 3 * flex + 6 * joy
                + w * p.watchPitch + (p.shy ? 11 : -2) * guard;
            float turn = w * p.shoulderYaw * .30f;
            float balance = 0;
            float pivot = Mathf.Clamp((p.glance - p.hipYaw) / 18, -1, 1) * (1 - p.poise);
            float sweep = w * Mathf.Sin(p.phase * 1.65f - .8f);
            float tailYaw = 10 * sweep;
            bool planted = stance != null && !p.locked && p.hitAge >= 12 && p.hop <= 0 &&
                p.recoil == 0 && p.gait <= PetClips.Stopped && !p.charging && p.twirl <= 0 && p.dizzy <= 0;
            if (planted) SaveStance(p);
            float left = 0, rightPaw = 0;
            float first = Mathf.Sin(Mathf.Clamp01((1 - p.gather) * 1.8f) * Mathf.PI);
            float second = Mathf.Sin(Mathf.Clamp01((.60f - p.gather) * 1.8f) * Mathf.PI);
            switch (p.species)
            {
                case "fox":
                    // Weight forward, plume up, then let the heavy tip trail the turn.
                    left = Mathf.Max(first, .84f * listen);
                    balance = -6 * w * left;
                    turn -= 8 * listen + 9 * lean;
                    nod -= 9 * lean;
                    tilt -= 5 * lean;
                    bend += 4 * gather;
                    nod -= 5 * gather + 4 * w * first;
                    Turn(earL, Quaternion.AngleAxis(19 * listen - 12 * load, right));
                    Turn(earR, Quaternion.AngleAxis(-tilt - 14 * load, right));
                    Turn(brush, Quaternion.AngleAxis(14 * load + 9 * joy + 15 * lean, right));
                    tailYaw += 12 * listen - 8 * gather;
                    Turn(tip, Quaternion.AngleAxis(15 * w * Mathf.Sin(p.phase * 1.65f - 1.52f), Vector3.up));
                    break;
                case "acorn":
                    // Tuck under the quills, flatten the ears and peek out again.
                    bend += 4 * gather;
                    rightPaw = .75f * second;
                    balance = 6 * w * second;
                    nod += 8 * load - 9 * listen - 5 * joy - 11 * w * second;
                    // Peek out from one side of the quills once the initial tuck has settled.
                    tilt += 8 * w * second + 10 * lean;
                    turn += 6 * lean;
                    nod -= 10 * lean;
                    Turn(earL, Quaternion.AngleAxis(24 * load - 13 * listen, forward));
                    Turn(earR, Quaternion.AngleAxis(-24 * load + 7 * listen, forward));
                    break;
                case "pup":
                    // Low play bow with a smaller, faster wag when the player gets closer.
                    left = first;
                    rightPaw = second;
                    balance = 6 * w * (second - first);
                    tilt += 7 * w * (first - second);
                    bend += 5 * load + 5 * lean;
                    nod -= 5 * load + 13 * lean;
                    tilt -= 9 * lean;
                    float wag = p.phase * 2.45f;
                    tailYaw = (15 + 7 * p.soft + 12 * p.drawLean) * w * Mathf.Sin(wag);
                    Turn(tip, Quaternion.AngleAxis(18 * w * Mathf.Sin(wag - .72f), Vector3.up));
                    Turn(earL, Quaternion.AngleAxis(19 * gather - 7 * beat, right));
                    Turn(earR, Quaternion.AngleAxis(18 * listen + 6 * beat, right));
                    break;
                case "shadecat":
                    // Listen with one ear before the head turns. Counterbalance with the long tail.
                    Turn(earL, Quaternion.AngleAxis(27 * listen - 16 * load, right));
                    Turn(earR, Quaternion.AngleAxis(-1.65f * tilt - 18 * gather, right));
                    rightPaw = Mathf.Max(gather, .88f * listen);
                    balance = 5 * w * rightPaw;
                    tilt *= 1.35f;
                    turn += 7 * load - 10 * lean;
                    tilt += 11 * lean;
                    nod -= 8 * lean;
                    tailYaw = -w * .64f * p.glance + 6 * beat;
                    Turn(tip, Quaternion.AngleAxis(-16 * listen + 11 * sweep, forward));
                    break;
                case "shark":
                    // A sailor's single broad wave. The tail fin shifts against the raised arm.
                    turn += 10 * load - 6 * listen + 8 * lean;
                    nod -= 8 * lean;
                    float wave = Mathf.Max(Mathf.Max(listen, gather), Mathf.Max(joy, .64f * guard));
                    wave = Mathf.Max(wave, lean);
                    balance = -7 * wave;
                    Reach(foreL, elbowL, wristL, forward - right * (1 + .5f * beat) + Vector3.up * (1 + .5f * beat), wave);
                    Reach(foreR, elbowR, wristR, forward + right, Mathf.Max(Mathf.Max(.55f * load, joy), .76f * lean));
                    Turn(wristL, Quaternion.AngleAxis(24 * wave * Mathf.Sin(4 * p.phase), forward));
                    tailYaw = -1.3f * turn + 10 * beat;
                    break;
                case "starbear":
                    // Both soft paws come to the chest, then open on the happy bounce.
                    float hug = Mathf.Max(gather, Mathf.Max(.88f * listen, .76f * guard));
                    hug = Mathf.Max(hug, lean);
                    var reach = forward + Vector3.up * (.5f * hug + joy + .34f * lean);
                    Reach(foreL, elbowL, wristL, reach + right * (.22f - 1.5f * joy), Mathf.Max(hug, joy));
                    Reach(foreR, elbowR, wristR, reach - right * (.22f - 1.5f * joy), Mathf.Max(hug, joy * .85f));
                    balance = 6 * w * (first - second);
                    tilt -= .8f * balance + 10 * lean;
                    nod -= 8 * lean;
                    Turn(earL, Quaternion.AngleAxis(19 * joy - 10 * load, forward));
                    Turn(earR, Quaternion.AngleAxis(-17 * joy + 9 * load, forward));
                    nod += 8 * load - 6 * joy;
                    break;
            }
            // The ear nearer the movement opens first. The opposite one follows the
            // shoulders, so neither a turn nor a stop reads as one rigid rotation.
            float lead = w * Mathf.Clamp((p.glance - p.shoulderYaw) / 7, -1, 1);
            float fold = (p.shy ? -18 : 11) * guard;
            if (Mathf.Abs(lead) + guard > .01f)
            {
                Turn(earL, Quaternion.AngleAxis(fold - 16 * Mathf.Min(lead, 0), right));
                Turn(earR, Quaternion.AngleAxis(.72f * fold + 16 * Mathf.Max(lead, 0), right));
            }
            tailYaw += (p.shy ? -14 : 12) * guard;
            Turn(chest, Quaternion.AngleAxis(balance, forward) * Quaternion.AngleAxis(bend, right)
                * Quaternion.AngleAxis(turn, Vector3.up));
            Turn(skull, Quaternion.AngleAxis(tilt, forward) * Quaternion.AngleAxis(nod, right));
            Turn(brush, Quaternion.AngleAxis(tailYaw - 11 * pivot * w, Vector3.up));
            if (p.species is not ("shark" or "starbear"))
            {
                // Unweight the inside paw during a direction change, then plant it as the hips catch up.
                // Tuck the free paw briefly on the way in and relax the wrist on release.
                if (p.shy) rightPaw = Mathf.Max(rightPaw, .82f * p.pawLift);
                else left = Mathf.Max(left, .73f * p.pawLift);
                left = Mathf.Max(left, Mathf.Max(-.85f * pivot, .85f * joy));
                rightPaw = Mathf.Max(rightPaw, Mathf.Max(.85f * pivot, .72f * joy));
                // Cancel the shoulder pitch instead of sliding the front paws backwards.
                Turn(foreL, Quaternion.AngleAxis(-bend - 4 * listen, right));
                Turn(foreR, Quaternion.AngleAxis(-bend + 3 * listen, right));
                Turn(foreL, Quaternion.AngleAxis(-21 * left * w, right));
                Turn(foreR, Quaternion.AngleAxis(-21 * rightPaw * w, right));
            }
            if (planted) SetPaws(p, forward, right, left, rightPaw);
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
                // The chest and hips add yaw below the skull. Give that angle back as they arrive.
                float gaze = p.Wild ? 1.22f * p.glance - .30f * p.shoulderYaw - .22f * p.hipYaw : p.glance;
                Turn(skull, Quaternion.AngleAxis(gaze * p.idle, Vector3.up) * Quaternion.AngleAxis(nod, right));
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
                if (p.foe && p.tin == null && p.idle > 0 && !p.revealedDaze)
                {
                    if (p.boss)
                    {
                        // Add a small shoulder-first lift to the authored beat, with a lag at each wing joint.
                        float root = p.idle * (3 + 2 * Mathf.Sin(p.phase));
                        float middle = 3 * p.idle * Mathf.Sin(p.phase - .42f);
                        float sweep = 6 * p.idle * Mathf.Sin(p.phase - .92f);
                        Turn(foreL, Quaternion.AngleAxis(-root, forward));
                        Turn(foreR, Quaternion.AngleAxis(root, forward));
                        Turn(elbowL, Quaternion.AngleAxis(-middle, forward));
                        Turn(elbowR, Quaternion.AngleAxis(middle, forward));
                        Turn(wingL, Quaternion.AngleAxis(-sweep, forward));
                        Turn(wingR, Quaternion.AngleAxis(sweep, forward));
                    }
                    else WildPose(p, right, forward);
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
