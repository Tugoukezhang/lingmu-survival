using System.Collections.Generic;
using Lingmu.Rules;
using UnityEngine;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    // 12-13 (QX, battle 2.0): The holder follows physics, jelly owns recoil, and only the seat shrinks with the lid. 建议
    internal sealed class GaleTin
    {
        internal const float HopTime = .18f;
        internal const float TuckedDepth = .79f;
        const float OpenAngle = 70f;
        readonly Pet pet;
        readonly GaleFx fx;
        readonly Transform pivot, lid, paws, seat;
        readonly Quaternion rest;
        readonly float fit;
        readonly Vector3 seated;
        float open = 1, peekUntil, spin, lift, wobble;
        bool rolling, hopping, shut, peek = true;
        int stopFrame;
        internal bool StoppedAt(int frame) => rolling && frame >= stopFrame;
        internal float Height => Gale.PetR * Mathf.Lerp(1.58f, 2.58f, open);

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
            model.localScale *= Gale.PetR * .902f / back.magnitude;
            rest = lid.localRotation;
            seat = PropFx.Child(pivot, "tin seat", Vector3.zero);
            pet.model.SetParent(seat, false);
            // 12-13 (QX, battle 2.0): Measure the actual seated mesh and reserve rim clearance for fur and the idle pose. 建议
            fit = Mathf.Min(.56f, Gale.PetR * .755f / Mathf.Max(.01f, pet.seatedRadius));
            // 12-13 (QX, battle 2.0): Upright pets tuck their standing arms below the rim. Keep short faces visible and long tails inside. 建议
            float height = view.species is "acorn" or "shadecat" ? .212f : view.species is "fox" or "pup" ? .167f : .114f;
            float forward = Mathf.Min(.165f, Gale.PetR * .82f - fit * pet.seatedRadius);
            seated = new Vector3(0, height, forward);
            pet.surfaces = pivot.GetComponentsInChildren<Renderer>(true);
            Pose();
        }

        // 12-13 (QX, battle 2.0): The pet springs up, tucks below the rim, then the lid closes before the first path sample. 建议
        internal void Hop(float t, bool keepOpen)
        {
            hopping = true;
            lift = Mathf.Sin(Mathf.PI * t) * .21f;
            open = keepOpen ? 1 : 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.32f, 1, t));
            Pose();
        }

        // 12-13 (QX, battle 2.0): Relay tins enter motion on contact, not when the active pet launches.
        internal void Launch(bool keepOpen, List<GV> path)
        {
            // 12-13 (QX, battle 2.0): Each tin stops on its own last moving sample, even when another pet keeps sliding. 建议
            stopFrame = path.Count - 1;
            while (stopFrame > 0 && (path[stopFrame] - path[stopFrame - 1]).Len2 == 0) stopFrame--;
            hopping = false;
            rolling = true;
            shut = !keepOpen;
            lift = peekUntil = 0;
            open = keepOpen ? 1 : 0;
            SetPeek(keepOpen);
            Pose();
        }

        // 12-13 (QX, battle 2.0): A short peek is cosmetic. It never changes the shot mode. 建议
        internal void Contact(bool foe)
        {
            wobble = 1;
            if (!foe) return;
            peekUntil = fx.Clock + .28f;
            SetPeek(true);
            if (pet.dizzy <= 0) GaleArena.Act(pet, "happy");
        }

        // 12-13 (QX, battle 2.0): Keep the open, seated idle between turns.
        internal void Stop()
        {
            if (!rolling) return;
            rolling = false;
            SetPeek(true);
            if (pet.dizzy <= 0) GaleArena.Act(pet, "happy");
        }

        // 12-13 (QX, battle 2.0): One puff per transition, including a peek that flows directly into rest.
        void SetPeek(bool value)
        {
            if (value == peek) return;
            peek = value;
            fx.TinPop(pet, value);
        }

        // 12-13 (QX, battle 2.0): Travel drives spin. Turn the open tin toward the camera without taking over the jelly spring. 建议
        internal void Tick(float dt)
        {
            // 12-13 (QX, battle 2.0): The hop coroutine alone owns the closing angle until launch.
            if (hopping) return;
            SetPeek(!rolling || !shut || fx.Clock < peekUntil);
            open = Mathf.MoveTowards(open, peek ? 1 : 0, dt * 10);
            if (rolling && !peek) spin = Mathf.Repeat(spin + pet.gait * 61 * dt, 360);
            else spin = Mathf.MoveTowardsAngle(spin, 0, dt * 1150);
            wobble = Mathf.MoveTowards(wobble, 0, dt * 3.8f);
        }

        // 12-13 (QX, battle 2.0): Animate a parent of the complete rig, including fur and blink meshes. No bone writes. 建议
        internal void Pose()
        {
            float yaw = 180 - pet.holder.localEulerAngles.y;
            float lean = Mathf.Sin(wobble * Mathf.PI * 2) * 8 * wobble;
            pivot.localRotation = Quaternion.Euler(0, yaw + spin, lean);
            var hinge = lid.parent.InverseTransformDirection(pivot.right);
            lid.localRotation = Quaternion.AngleAxis(-OpenAngle * open, hinge) * rest;
            float show = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.47f, 1, open));
            // 12-13 (QX, battle 2.0): Use the same depth and seat height as the FBX review. 建议
            seat.localScale = new Vector3(1, 1, TuckedDepth) * Mathf.Lerp(.115f, fit, show);
            seat.localPosition = Vector3.Lerp(Vector3.up * .095f, seated, show) + Vector3.up * (lift * show);
            bool visible = show > .8f && lift < .06f;
            if (paws.gameObject.activeSelf != visible) paws.gameObject.SetActive(visible);
        }
    }
}
