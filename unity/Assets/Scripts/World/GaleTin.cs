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
        // 12-13 (QX-A r3): Keep the lid clear of the authored tails at full extension. 建议
        const float OpenAngle = 78f;
        const float PopTime = .45f;
        readonly Pet pet;
        internal Pet LookAt;
        readonly GaleFx fx;
        // 12-13 (QX-A r3): Fit the actual skinned rig before moving it under the seat.
        readonly Transform pivot, lid, seat;
        readonly MeshRenderer lidView;
        readonly Material porcelain, translucent;
        bool clearLid;
        float clearUntil;
        readonly Quaternion rest;
        readonly Vector3 hingeBase, seated, tucked, centre;
        readonly float scale, closedScale, rim, back70, back78;
        // 12-14 (QX-A r4): Only the open upright rigs need an extra lean.
        readonly float pitch;
        readonly bool lounge;
        float unfold = 1, tuckLeft;
        float open = 1, pop, spin, lift, wobble, yaw = 180, cheer;
        bool rolling, hopping, shut, peek = true;
        int stopFrame;
        internal bool StoppedAt(int frame) => rolling && frame >= stopFrame;
        internal float Height => Gale.PetR * Mathf.Lerp(1.69f, rim + 1.73f, open);

        // QX-C tin_fit.json defines the folded pose and hinge clearance, in units of PetR.
        // Open poses are fitted separately so evolved plumes don't bury the chin under the lip.
        static (float rim, float height, Vector3 at, float folded, Vector3 inside, float back70, float back78) Fit(string species, bool evolved) =>
            (species, evolved) switch
            {
                ("fox", false) => (0.86f, 1.794521f, new Vector3(0.16848f, 0.147702f, 0.090157f),
                    0.770146f, new Vector3(0.011224f, 0.221147f, 0.03205f), 0.11397f, 0.057707f),
                ("fox", true) => (0.89f, 1.934f, new Vector3(.269f, .365f, .179f),
                    0.812412f, new Vector3(0.013787f, 0.228445f, 0.045502f), 0.090822f, 0.043338f),
                ("pup", false) => (0.84f, 1.77027f, new Vector3(0.103739f, 0.089713f, 0.122203f),
                    0.925391f, new Vector3(0.023213f, 0.178426f, 0.041231f), 0.121767f, 0.067885f),
                ("pup", true) => (0.88f, 1.97f, new Vector3(.218f, .365f, .226f),
                    0.919165f, new Vector3(0.021865f, 0.178354f, 0.037595f), 0.129018f, 0.081289f),
                ("acorn", false) => (0.82f, 1.654737f, new Vector3(-0.004625f, 0.224305f, 0.214205f),
                    0.659331f, new Vector3(-0.001168f, 0.198045f, 0.062254f), 0f, 0f),
                ("acorn", true) => (0.85f, 1.79f, new Vector3(-.008f, .347f, .29f),
                    0.693783f, new Vector3(-0.000728f, 0.203844f, 0.076284f), 0f, 0f),
                // 12-14 (QX-A r4): Rest the forefins over the gold roll and bring the muzzle down with the chest. 建议
                ("shark", false) => (0.89f, 1.90f, new Vector3(0f, 0.44f, 0.084f),
                    0.827995f, new Vector3(-0.002425f, 0.246725f, 0.04097f), 0.266081f, 0.0203f),
                ("shark", true) => (0.91f, 2.00f, new Vector3(-0.060938f, 0.59f, 0.112f),
                    0.872098f, new Vector3(-0.012622f, 0.255063f, -0.001964f), 0.182769f, 0.030454f),
                ("starbear", false) => (0.89f, 1.98433f, new Vector3(0f, 0.08f, 0.354665f),
                    0.839412f, new Vector3(-0.002707f, 0.248649f, 0.036844f), 0f, 0f),
                // 12-14 (QX-A r4): Raise the evolved bear's wrists to the rim under its shared base controller. 建议
                ("starbear", true) => (0.92f, 2.147f, new Vector3(.014f, .365f, .429f),
                    0.874763f, new Vector3(-0.000756f, 0.255341f, 0.037463f), 0f, 0f),
                ("shadecat", false) => (0.84f, 1.731278f, new Vector3(.020f, .214f, .183f),
                    0.702403f, new Vector3(0.006618f, 0.189558f, 0.027277f), 0.094529f, 0f),
                ("shadecat", true) => (0.87f, 1.85f, new Vector3(.019f, .31f, .168f),
                    0.722052f, new Vector3(0.005145f, 0.192503f, -0.00492f), 0.227028f, 0.149189f),
                _ => Fit("fox", false)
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
            porcelain = Paint(view.species + (evolved ? "_evolved" : ""), owned);
            // Keep the original texels visible through a foreground lid. The opaque bowl is never swapped.
            translucent = new Material(Resources.Load<Material>("Materials/TransparentUnlit"));
            translucent.SetTexture("_BaseMap", porcelain.GetTexture("_BaseMap"));
            translucent.SetColor("_BaseColor", new Color(.91f, .85f, .76f, .26f));
            owned.Add(translucent);
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                r.sharedMaterial = porcelain;
                if (r.name == "Lid") { lid = r.transform; lidView = r; }
                // 12-13 (QX-A r3): The lounge clips supply real forepaws for every species.
                if (r.name == "Paws") r.gameObject.SetActive(false);
            }
            var back = pivot.InverseTransformPoint(lid.position);
            back.y = 0;
            model.localRotation = Quaternion.Inverse(Quaternion.LookRotation(-back)) * model.localRotation;
            // 12-13 (QX, battle 2.0): Keep the widest part on PetR. A separate sleeve adjusts rim height even on a rotated FBX root. 建议
            model.localScale *= Gale.PetR * .843f / back.magnitude;
            rest = lid.localRotation;
            // 12-13 (QX-A r3): The translation is relative to the closed hinge in the FBX parent.
            hingeBase = lid.localPosition;
            var fit = Fit(view.species, evolved);
            // 12-14 (QX-A r4): Positive local X tips the chin toward the near lip. Other open seats keep their authored pose. 建议
            pitch = view.species switch
            {
                "shark" => evolved ? 19f : 21f,
                "shadecat" => -5f,
                "fox" or "pup" when evolved => -4f,
                "starbear" when evolved => 8f,
                _ => 0f
            };
            back70 = fit.back70;
            back78 = fit.back78;
            rim = fit.rim;
            var sleeve = PropFx.Child(pivot, "bowl fit", Vector3.zero);
            model.SetParent(sleeve, false);
            sleeve.localScale = new Vector3(1, rim / .86f, 1);
            seat = PropFx.Child(pivot, "tin seat", Vector3.zero);
            // 12-13 (QX-A r3): Use one uniform bind-height ratio, including inherited import scale. No extra seated offset. 建议
            var bounds = pet.tinBounds;
            float height = bounds.size.y > 0 ? bounds.size.y : pet.height;
            centre = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            scale = fit.height * Gale.PetR / height;
            closedScale = fit.folded * Gale.PetR / height;
            seated = fit.at * Gale.PetR;
            tucked = fit.inside * Gale.PetR;
            pet.model.SetParent(seat, false);
            lounge = PetClips.Play(pet.anim, "tin_lounge", 0);
            pet.surfaces = pivot.GetComponentsInChildren<Renderer>(true);
            Pose();
        }

        // 12-13 (QX, battle 2.0): Fold the ears below the lip before the lid sweeps forward. A soft launch keeps the lounge. 建议
        internal void Hop(float t, bool keepOpen)
        {
            if (!hopping)
            {
                // 12-13 (QX-A r3): New launches take precedence over the end of the previous wobble.
                tuckLeft = pop = cheer = 0;
                pet.dazedPose = -1;
                pet.dizzy = 0;
                if (!keepOpen) PetClips.Play(pet.anim, "tin_tuck");
                else if (lounge) PetClips.Play(pet.anim, "tin_lounge");
                GaleArena.Sigh(pet, -.14f);
            }
            hopping = true;
            lift = Mathf.Sin(Mathf.PI * Mathf.Min(1, t * 1.48f)) * .103f;
            // 12-13 (QX-A r3): The launch and contact latch use the same measured endpoints. 建议
            Fold(keepOpen ? 0 : t, true);
            Pose();
        }

        // 12-13 (QX-A r3): Shrink the rider before the lid crosses the ears. A preview leaves the hinge open. 建议
        void Fold(float t, bool latch)
        {
            unfold = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.32f, 1, t));
            open = latch ? 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.65f, 1, t)) : 1;
        }

        // 12-13 (QX-A r3): Also fit the preview take, which otherwise drops the hips through the bowl floor. 建议
        internal void Tuck()
        {
            pop = 0;
            tuckLeft = HopTime;
            PetClips.Play(pet.anim, "tin_tuck");
        }

        // 12-13 (QX, battle 2.0): Relay tins enter motion on contact, not when the active pet launches.
        internal void Launch(bool keepOpen, List<GV> path)
        {
            stopFrame = path.Count - 1;
            while (stopFrame > 0 && (path[stopFrame] - path[stopFrame - 1]).Len2 == 0) stopFrame--;
            hopping = false;
            rolling = true;
            shut = !keepOpen;
            // 12-13 (QX-A r3): A delayed preview cannot interrupt a new launch. 建议
            tuckLeft = lift = pop = 0;
            // 12-13 (QX-A r3): The relay may launch without the hop. Set both endpoints immediately. 建议
            open = unfold = keepOpen ? 1 : 0;
            SetPeek(keepOpen);
            Pose();
        }

        // 12-13 (QX, battle 2.0): Even a bank answers with a bounce. Only a body hit unlatches a closed tin. 建议
        internal void Contact(bool foe)
        {
            wobble = 1;
            if (foe) SetPeek(true);
            // 12-13 (QX-A r3): A fresh body contact cancels a pending latch and owns the new pose. 建议
            if (foe || !shut || !rolling)
            {
                tuckLeft = 0;
                pop = PopTime;
            }
            // 12-13 (QX-A r3): A closed bank only wobbles the bowl. Reactivate the rig before requesting its take.
            if (peek && pet.dazedPose < 0)
            {
                // 12-13 (QX-A r3): Reactivating a culled animator starts on Move, so enter the first pop without blending from it. 建议
                bool folded = !seat.gameObject.activeSelf;
                seat.gameObject.SetActive(true);
                PetClips.Play(pet.anim, "tin_pop", folded ? 0 : .033f, pet.locked);
            }
        }

        // 12-13 (QX, battle 2.0): A break or a new friend gets a second nod after the initial recoil. 建议
        internal void Cheer()
        {
            // 12-13 (QX, battle 2.0): A wisp or a mask can earn a cheer without a preceding body hit. Keep the usual re-latch time. 建议
            if (!peek) Contact(true);
            // 12-13 (QX-A r3): Keep the paws on the lip during a cheer. 建议
            pet.life?.Expression("happy", .62f);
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

        // 12-13 (QX-A r3): Interrupt the old generated exit to Move before 0.95, even when a pop window is still open. 建议
        internal void Lounge()
        {
            var anim = pet.anim;
            if (!lounge || !peek || hopping || tuckLeft > 0 || !anim || !anim.isActiveAndEnabled) return;
            // 12-13 (QX-A r3): The pending cross-fade may not be visible to GetCurrentAnimatorStateInfo until Animator updates. 建议
            if (pop > PopTime - .05f && pet.dazedPose < 0) return;
            var state = anim.IsInTransition(0) ? anim.GetNextAnimatorStateInfo(0) : anim.GetCurrentAnimatorStateInfo(0);
            string idle = pet.dazedPose >= 0 ? "tin_wobble" : "tin_lounge";
            if (state.shortNameHash == Animator.StringToHash(idle)) return;
            if (state.shortNameHash == Animator.StringToHash("tin_pop") && state.normalizedTime < .70f ||
                state.shortNameHash == Animator.StringToHash("tin_tuck") && state.normalizedTime < .60f) return;
            PetClips.Play(anim, idle, .09f, pet.locked);
        }

        // 12-13 (QX, battle 2.0): Keep the painted face on the near side of the camera while leaning the chin toward the target. 建议
        internal void Tick(float dt, Camera cam, Pet focus)
        {
            // 12-13 (QX-A r3): Guard the final tuck sample in controllers imported before the SceneKit change. 建议
            if ((hopping || tuckLeft > 0) && pet.anim && pet.anim.isActiveAndEnabled)
            {
                var state = pet.anim.GetCurrentAnimatorStateInfo(0);
                if (state.IsName("tin_tuck") && state.normalizedTime >= .68f) pet.anim.speed = 0;
            }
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
            // 12-13 (QX-A r3): A rolling peek plays the full tuck before hiding again. Let the lid lead on the way out. 建议
            if (rolling && shut && peek && pop <= 0)
            {
                SetPeek(false);
                Tuck();
            }
            if (tuckLeft > 0)
            {
                tuckLeft = Mathf.Max(0, tuckLeft - dt);
                Fold(1 - tuckLeft / HopTime, rolling);
                if (tuckLeft == 0 && !rolling) Contact(false);
            }
            else if (peek)
            {
                open = Mathf.MoveTowards(open, 1, dt * 10);
                if (unfold < 1) unfold = Mathf.Max(unfold, Mathf.SmoothStep(0, 1, (PopTime - pop) / (PopTime * .54f)));
            }
            if (rolling && !peek) spin = Mathf.Repeat(spin + pet.gait * 61 * dt, 360);
            else spin = Mathf.MoveTowardsAngle(spin, 0, dt * 1250);
            wobble = Mathf.MoveTowards(wobble, 0, dt * 3.8f);
            Lounge();
        }

        // Test the finite sightline against the rendered lid, after both seats and the camera have settled.
        // Hold through small ear and head movements. Restore the opaque silhouette on launch.
        internal void ClearFaces(Camera cam, List<Pet> pets)
        {
            bool resting = cam && !hopping && !rolling && !pet.locked && open > .92f;
            if (resting)
            {
                var bounds = lidView.bounds;
                var eye = cam.transform.position;
                foreach (var other in pets)
                {
                    if (other == pet || !other.jelly || !other.holder.gameObject.activeInHierarchy || other.tail.live) continue;
                    var line = fx.HeadPoint(other) - eye;
                    if (!bounds.IntersectRay(new Ray(eye, line), out float depth) || depth * depth >= line.sqrMagnitude) continue;
                    clearUntil = fx.Clock + .20f;
                    break;
                }
            }
            else clearUntil = 0;
            bool needed = resting && fx.Clock < clearUntil;
            if (clearLid == needed) return;
            clearLid = needed;
            lidView.sharedMaterial = needed ? translucent : porcelain;
        }

        // 12-13 (QX, battle 2.0): Animate the complete rig and fur inside the base spring. Never add body recoil a second time inside the seat. 建议
        internal void Pose()
        {
            float lean = Mathf.Sin(wobble * Mathf.PI * 2) * 8 * wobble;
            pivot.localRotation = Quaternion.Euler(0, yaw - pet.holder.eulerAngles.y + spin, lean);
            var hinge = lid.parent.InverseTransformDirection(pivot.right);
            lid.localRotation = Quaternion.AngleAxis(-OpenAngle * open, hinge) * rest;
            // 12-13 (QX-A r3): Translate along the bowl's back, independent of FBX axes and the nonuniform sleeve. 建议
            float retreat = Mathf.Lerp(back70, back78, Mathf.InverseLerp(70, OpenAngle, open * OpenAngle)) * Mathf.Clamp01(open * 2);
            lid.localPosition = hingeBase + lid.parent.InverseTransformVector(pivot.TransformVector(Vector3.back * (Gale.PetR * retreat)));
            float joy = Mathf.Max(0, Mathf.Sin(cheer * 14));
            float up = lift + .025f * joy + (lounge ? 0 : .008f * Mathf.Sin(pet.phase));
            float size = Mathf.Lerp(closedScale, scale, unfold);
            seat.localScale = Vector3.one * size;
            // 12-14 (QX-A r4): Rotate about the measured base, unwinding to the original tuck before the lid latches. 建议
            var offset = centre * size;
            if (pitch != 0)
            {
                var tilt = Quaternion.AngleAxis(pitch * unfold, Vector3.right);
                seat.localRotation = tilt;
                offset = tilt * offset;
            }
            seat.localPosition = Vector3.Lerp(tucked, seated, unfold) + Vector3.up * up - offset;
            // 12-13 (QX-A r3): Keep a fresh pop active through the contact hold before the hinge can advance. 建议
            bool visible = open > 0 || peek && !hopping;
            if (seat.gameObject.activeSelf != visible) seat.gameObject.SetActive(visible);
        }
    }
}
