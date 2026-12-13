using System.Collections.Generic;
using Lingmu.Rules;
using UnityEngine;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    // 12-13 (QX, battle 2.0): The bowl, seat, hinge and rig all ride the same spring at the bowl's foot. 建议
    internal sealed class GaleTin
    {
        internal const float HopTime = .25f;
        const float OpenAngle = 96f;
        const float PopTime = .45f;
        readonly Pet pet;
        internal Pet LookAt;
        readonly GaleFx fx;
        readonly Transform pivot, lid, paws, seat;
        readonly Quaternion rest;
        readonly Vector3 seated, scale, centre;
        readonly bool lounge;
        readonly float rim;
        float open = 1, pop, spin, lift, wobble, yaw = 180, cheer;
        bool rolling, hopping, shut, peek = true;
        int stopFrame;
        internal bool StoppedAt(int frame) => rolling && frame >= stopFrame;
        internal float Height => Gale.PetR * Mathf.Lerp(1.69f, rim + 1.73f, open);

        // 12-13 (QX, battle 2.0): In bowl radii, the seat base is rim minus depth. Measure rest height and length before any clip. 建议
        internal static (float rim, float depth, float forward, float height, float length) Fit(string species, bool evolved) =>
            (species, evolved) switch
            {
                ("fox", false)      => (.86f, .59f, .056f, 1.91f, 1.46f),
                ("fox", true)       => (.89f, .503f, .045f, 1.84f, 1.26f),
                ("pup", false)      => (.84f, .58f, .096f, 1.87f, 1.51f),
                ("pup", true)       => (.88f, .60f, .045f, 1.81f, 1.28f),
                ("acorn", false)    => (.82f, .41f, .095f, 1.51f, 1.42f),
                ("acorn", true)     => (.85f, .295f, .073f, 1.50f, 1.26f),
                ("shark", false)    => (.89f, .73f, .183f, 1.63f, 1.04f),
                ("shark", true)     => (.91f, .74f, .157f, 1.65f, 1.05f),
                ("starbear", false) => (.89f, .76f, .26f, 1.77f, .92f),
                ("starbear", true)  => (.92f, .78f, .25f, 1.81f, .94f),
                ("shadecat", false) => (.84f, .46f, .12f, 1.89f, 1.60f),
                ("shadecat", true)  => (.87f, .48f, .092f, 1.86f, 1.53f),
                _ => (.86f, .60f, .12f, 1.68f, 1.40f)
            };

        // 12-13 (QX, battle 2.0): Use the project's matte toon template. Only one battle-owned material per skin, no outline pass. 建议
        internal static Material Paint(string variant, List<Object> owned)
        {
            string name = "Cloud tin " + variant;
            foreach (var obj in owned) if (obj is Material old && old.name == name) return old;
            var mat = new Material(Resources.Load<Material>("Materials/Toon")) { name = name };
            mat.SetTexture("_BaseMap", Resources.Load<Texture2D>("Tins/" + variant));
            mat.SetFloat("_OutlineWidth", 0);
            mat.SetFloat("_LitRim", .13f);
            mat.SetFloat("_Rim", .16f);
            mat.SetFloat("_Soft", .13f);
            mat.SetFloat("_Ambient", .46f);
            owned.Add(mat);
            return mat;
        }

        // 12-13 (QX, battle 2.0): Resolve the FBX's front from its hinge so axis conversion cannot reverse the opening. 建议
        internal GaleTin(Pet view, bool evolved, GaleFx effects, List<Object> owned)
        {
            pet = view;
            fx = effects;
            pivot = PropFx.Child(pet.jelly, "cloud tin", Vector3.zero);
            var asset = Resources.Load<GameObject>("Tins/tin_" + view.species);
            var model = Object.Instantiate(asset, pivot, false).transform;
            var mat = Paint(view.species + (evolved ? "_evolved" : ""), owned);
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                r.sharedMaterial = mat;
                if (r.name == "Lid") lid = r.transform;
                if (r.name == "Paws") paws = r.transform;
            }
            var back = pivot.InverseTransformPoint(lid.position);
            back.y = 0;
            model.localRotation = Quaternion.Inverse(Quaternion.LookRotation(-back)) * model.localRotation;
            // 12-13 (QX, battle 2.0): Keep the widest part on PetR. A separate sleeve adjusts rim height even on a rotated FBX root. 建议
            model.localScale *= Gale.PetR * .843f / back.magnitude;
            rest = lid.localRotation;
            var fit = Fit(view.species, evolved);
            rim = fit.rim;
            var sleeve = PropFx.Child(pivot, "bowl fit", Vector3.zero);
            model.SetParent(sleeve, false);
            sleeve.localScale = new Vector3(1, rim / .86f, 1);
            seat = PropFx.Child(pivot, "tin seat", Vector3.zero);
            pet.model.SetParent(seat, false);
            // 12-13 (QX, battle 2.0): Keep the hip inside the bowl without letting a long tail shrink the face. 建议
            var bounds = pet.tinBounds;
            if (bounds.size.y <= 0 || bounds.size.z <= 0)
                bounds = new Bounds(Vector3.up * (pet.height * .5f), Vector3.one * pet.height);
            centre = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            scale = new Vector3(fit.height / bounds.size.y, fit.height / bounds.size.y, fit.length / bounds.size.z) * Gale.PetR;
            seated = new Vector3(0, rim - fit.depth, fit.forward) * Gale.PetR;
            lounge = PetClips.State(pet.anim, "tin_lounge") != null;
            if (lounge) PetClips.Play(pet.anim, "tin_lounge");
            pet.surfaces = pivot.GetComponentsInChildren<Renderer>(true);
            Pose();
        }

        // 12-13 (QX, battle 2.0): Fold the ears below the lip before the lid sweeps forward. A soft launch keeps the lounge. 建议
        internal void Hop(float t, bool keepOpen)
        {
            if (!hopping)
            {
                pop = cheer = 0;
                if (!keepOpen) PetClips.Play(pet.anim, "tin_tuck");
                GaleArena.Sigh(pet, -.14f);
            }
            hopping = true;
            lift = Mathf.Sin(Mathf.PI * Mathf.Min(1, t * 1.48f)) * .103f;
            open = keepOpen ? 1 : 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.32f, 1, t));
            Pose();
        }

        // 12-13 (QX, battle 2.0): Relay tins enter motion on contact, not when the active pet launches.
        internal void Launch(bool keepOpen, List<GV> path)
        {
            stopFrame = path.Count - 1;
            while (stopFrame > 0 && (path[stopFrame] - path[stopFrame - 1]).Len2 == 0) stopFrame--;
            hopping = false;
            rolling = true;
            shut = !keepOpen;
            lift = pop = 0;
            open = keepOpen ? 1 : 0;
            SetPeek(keepOpen);
            Pose();
        }

        // 12-13 (QX, battle 2.0): Even a bank answers with a bounce. Only a body hit unlatches a closed tin. 建议
        internal void Contact(bool foe)
        {
            wobble = 1;
            if (foe) SetPeek(true);
            if (foe || !shut || !rolling) pop = PopTime;
            // 12-13 (QX, battle 2.0): On an incoming charge PlayMode marks the daze before placement. Finish the first pop before the sway.
            if (pet.dazedPose < 0) PetClips.Play(pet.anim, "tin_pop", held: pet.locked);
        }

        // 12-13 (QX, battle 2.0): A break or a new friend gets a second nod after the initial recoil. 建议
        internal void Cheer()
        {
            // 12-13 (QX, battle 2.0): A wisp or a mask can earn a cheer without a preceding body hit. Keep the usual re-latch time. 建议
            if (!peek) Contact(true);
            cheer = .62f;
            GaleArena.Bump(pet, Vector3.zero, -.11f, .13f);
        }

        // 12-13 (QX, battle 2.0): Reopen from rest without restarting an unfinished contact take.
        internal void Stop()
        {
            if (!rolling) return;
            rolling = false;
            if (!peek) Contact(true);
            SetPeek(true);
        }

        // 12-13 (QX, battle 2.0): One puff per transition, including a peek that flows directly into rest.
        void SetPeek(bool value)
        {
            if (value == peek) return;
            peek = value;
            fx.TinPop(pet, value);
        }

        // 12-13 (QX, battle 2.0): Return to the looping pose only after one-shots, including the existing fallback dizzy take. 建议
        void Lounge()
        {
            if (!lounge || pet.dizzy > 0 || pet.reaction > 0 || !peek || pop > 0 || !pet.anim) return;
            var anim = pet.anim;
            var state = anim.IsInTransition(0) ? anim.GetNextAnimatorStateInfo(0) : anim.GetCurrentAnimatorStateInfo(0);
            var idle = PetClips.State(anim, "tin_lounge");
            if (idle == null || state.shortNameHash == Animator.StringToHash(idle)) return;
            if (state.shortNameHash == PetClips.MoveId || state.normalizedTime >= .95f || state.loop)
                anim.CrossFadeInFixedTime(idle, .25f, 0, 0);
        }

        // 12-13 (QX, battle 2.0): Keep the painted face on the near side of the camera while leaning the chin toward the target. 建议
        internal void Tick(float dt, Camera cam, Pet focus)
        {
            if (hopping) return;
            if (cam)
            {
                Vector3 front = Vector3.ProjectOnPlane(-cam.transform.forward, Vector3.up).normalized;
                var watch = pet.charging ? LookAt : focus;
                Vector3 target = watch != null && watch.foe && watch.holder ? watch.holder.position - pivot.position :
                    pet.holder.parent.rotation * pet.facing * Vector3.forward;
                float side = Vector3.Dot(Vector3.ProjectOnPlane(target, Vector3.up).normalized, cam.transform.right);
                float toward = Mathf.Atan2(front.x, front.z) * Mathf.Rad2Deg - 27 * side;
                yaw = Mathf.LerpAngle(yaw, toward, 1 - Mathf.Exp(-12 * dt));
                // 12-13 (QX, battle 2.0): SpringBones consumes glance with idle weight, including a held aim. 建议
                if (pet.charging) pet.idle = 1;
                pet.glance = -17 * side;
            }
            pop = Mathf.Max(0, pop - dt);
            cheer = Mathf.Max(0, cheer - dt);
            // 12-13 (QX, battle 2.0): The second nod never extends the peek on a rolling, closed-mode shot.
            SetPeek(!rolling || !shut || pop > 0);
            open = Mathf.MoveTowards(open, peek ? 1 : 0, dt * 10);
            if (rolling && !peek) spin = Mathf.Repeat(spin + pet.gait * 61 * dt, 360);
            else spin = Mathf.MoveTowardsAngle(spin, 0, dt * 1250);
            wobble = Mathf.MoveTowards(wobble, 0, dt * 3.8f);
            Lounge();
        }

        // 12-13 (QX, battle 2.0): Animate the complete rig and fur inside the base spring. Never add body recoil a second time inside the seat. 建议
        internal void Pose()
        {
            float lean = Mathf.Sin(wobble * Mathf.PI * 2) * 8 * wobble;
            pivot.localRotation = Quaternion.Euler(0, yaw - pet.holder.eulerAngles.y + spin, lean);
            var hinge = lid.parent.InverseTransformDirection(pivot.right);
            lid.localRotation = Quaternion.AngleAxis(-OpenAngle * open, hinge) * rest;
            float show = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.47f, .94f, open));
            float rise = Mathf.Sin(Mathf.PI * Mathf.Clamp01((PopTime - pop) / .29f));
            float joy = Mathf.Max(0, Mathf.Sin(cheer * 14));
            float breath = lounge ? 0 : .008f * Mathf.Sin(pet.phase);
            float up = lift + (lounge ? .035f : .095f) * rise + .047f * joy + breath;
            seat.localScale = scale * Mathf.Lerp(.26f, 1, show);
            seat.localPosition = Vector3.Lerp(Vector3.up * .078f, seated + Vector3.up * up, show) - Vector3.Scale(centre, seat.localScale);
            bool visible = !lounge && show > .86f && lift < .08f;
            if (paws.gameObject.activeSelf != visible) paws.gameObject.SetActive(visible);
        }
    }
}
