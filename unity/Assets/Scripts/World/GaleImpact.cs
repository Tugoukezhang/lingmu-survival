// 12-13 (QW, owner feedback): Pooled accents follow the separated contact and replay clock.
using System.Collections.Generic;
using UnityEngine;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        // 12-13 (QW, owner feedback): Light the existing coat instead of prewarming a duplicate mesh for a white overlay.
        readonly MaterialPropertyBlock flashBlock = new MaterialPropertyBlock();

        // 12-13 (QU, review round 10): A tail or a wing can dominate the bounds. Sample the actual head joint, with a fitted fallback. 建议
        readonly Dictionary<Pet, Transform> heads = new Dictionary<Pet, Transform>();
        Transform chest, pendant;
        internal Vector3 HeadPoint(Pet pet) => heads.TryGetValue(pet, out var joint) && joint
            ? joint.position : pet.jelly.TransformPoint(Up * (.64f * pet.DisplayHeight));

        // 12-13 (QU, review round 10): Use the arena's half-height head estimate at each pet's own depth. 建议
        static float HeadSpan(Pet p, float depth) => .5f * p.DisplayHeight / Mathf.Max(.01f, depth);

        // 12-13 (QW, owner feedback): Project the torso, leaning halfway toward the live head across the lane.
        // A tail or the extra clearance of a resting ring must not define where two moving bodies meet. 建议
        internal Vector3 BodyPixel(Camera cam, Pet pet, out float height)
        {
            var pixel = cam.WorldToScreenPoint(pet.Torso);
            pixel.x = Mathf.Lerp(pixel.x, cam.WorldToScreenPoint(HeadPoint(pet)).x, .5f);
            height = .5f * cam.pixelHeight * cam.projectionMatrix.m11 * pet.DisplayHeight / Mathf.Max(.01f, pixel.z);
            return pixel;
        }

        // 12-13 (QW, owner feedback): Cache all original surfaces once. Split materials share the same coat signal.
        internal void PrepareFlash(Pet pet)
        {
            // 12-13 (QU, review round 10): Cache rig anchors once at spawn, including the guardian's hanging lantern.
            if (pet.skin)
                foreach (var bone in pet.skin.bones)
                {
                    if (!bone) continue;
                    if (bone.name == "Head") heads[pet] = bone;
                    if (pet.boss && bone.name == "Chest") chest = bone;
                    if (pet.boss && bone.name == "Lantern") pendant = bone;
                }
            pet.surfaces = pet.model.GetComponentsInChildren<Renderer>(true);
        }

        // 12-13 (QW, owner feedback): Peak on contact, keep one more pose, then cross neutral once in a seven-frame return. 建议
        internal static float Kick(float age)
        {
            if (age < 0 || age >= 8) return 0;
            return age < 6 ? Mathf.SmoothStep(1, -.16f, (age - 1) / 5) : Mathf.SmoothStep(-.16f, 0, (age - 6) / 2);
        }

        // 12-13 (QW, owner feedback): Rebuild the struck pose from the baseline, including on a second redraw during the pair hold. 建议
        internal void ContactPose(Pet p)
        {
            // 12-13 (QW, owner feedback): The shared beat expires the tint once in Advance.
            if (p.struckBy == null || !p.jelly) return;
            // 12-13 (QW, owner feedback): Tilt around the axis perpendicular to the actual contact normal, without introducing any yaw. 建议
            if (p.struckBy.foe != p.foe)
            {
                p.recoil = Kick(p.hitAge);
                p.push = p.knock * (p.DisplayHeight * (p.boss ? .014f : .032f) * p.recoil);
                var tilt = Quaternion.AngleAxis((p.boss ? 8 : 11) * p.recoil, Vector3.Cross(Vector3.up, p.knock));
                p.jelly.rotation = tilt * p.holder.rotation * p.unpressed;
                float height = 1 - .35f * p.press * p.recoil;
                p.jelly.localScale = Vector3.Scale(p.springScale, new Vector3(1, height, 1));
                p.model.localPosition = p.fitted + p.jelly.InverseTransformVector(p.push);
                if (p.hitAge >= 8) p.struckBy = null;
                return;
            }
            // 12-13 (QW, owner feedback): Start the partner's rebound on the same beat as its animator. 建议
            // 12-13 (QW, owner feedback): Unwind the hand-off pose with the press. 建议
            float u = Mathf.Clamp01((Beat - p.holdUntil) / GaleArena.ContactEase);
            float squash = u < .5f ? Mathf.SmoothStep(1, -.40f, u * 2) : Mathf.SmoothStep(-.40f, 0, u * 2 - 1);
            float y = 1 - p.press * squash, width = 1 / Mathf.Sqrt(y);
            p.jelly.localScale = Vector3.Scale(p.springScale, new Vector3(width, y, width));
            // 12-13 (QW, owner feedback): Passing the turn to a teammate keeps its own squash, never a second body recoil. 建议
            if (u >= 1) p.struckBy = null;
        }

        // 12-12 (QT, precision round): Thicken and open the imprint before its broken ends dry. Only the two core frames stay opaque. 建议
        void DrawImpact(in Fleck f, float time, float k)
        {
            float open = 1 - (1 - k) * (1 - k);
            // 12-13 (QW, owner feedback): Re-evaluate on draw as the team lens can open during a single fan. 建议
            float span = Mathf.Lerp(f.size, f.end, open) * Framing(f.start);
            switch (f.brush)
            {
                case Brush.Pearl:
                    // 12-13 (QW, owner feedback): The small core fades from the element tint, with no white frame at double speed. 建议
                    bool peak = time < 2f / 30;
                    // 12-13 (QW, owner feedback): Keep the coloured point legible at the same distance as its sweep. 建议
                    float size = f.size * Framing(f.start) * (peak ? 1 : 1 - .42f * k);
                    impact.Stamp(f.brush, f.start, right * size, up * size, peak ? f.tint : Alpha(f.tint, 1 - k), true);
                    break;
                case Brush.Violet:
                    // 12-13 (QU, review round 10): Fade the violet underpaint without enlarging it over the face.
                    impact.Stamp(f.brush, f.start, right * f.size, up * f.size, Alpha(f.tint, 1 - k), true);
                    break;
                case Brush.DryRing:
                    // 12-13 (QV, review round 11): Pet hits kick up dust on the turf. Rock rebounds keep their face-on brush mark. 建议
                    float roll = f.angle + f.spin * open;
                    float x = Mathf.Cos(roll), y = Mathf.Sin(roll);
                    var vertical = f.flat ? alongTurf : up * .78f;
                    impact.Stamp(f.brush, f.start, (right * x + vertical * y) * span,
                        (vertical * x - right * y) * span, Alpha(f.tint, 1 - k * k), !f.flat);
                    break;
                case Brush.MilkCloud:
                    var pos = f.start + f.velocity * time;
                    float opacity = Mathf.SmoothStep(0, 1, k * 5) * (1 - Mathf.SmoothStep(0, 1, k));
                    impact.Stamp(f.brush, pos, right * span, up * span, Alpha(f.tint, opacity), true);
                    break;
                case Brush.Sweep:
                    // 12-13 (QU, review round 10): Turn the open crescent back towards the runner. Launch sweeps stay on the turf. 建议
                    if (!f.flat)
                    {
                        var axis = f.velocity;
                        var tip = f.start + axis * (span * (.16f * open - .18f));
                        impact.Stamp(f.brush, tip, Vector3.Cross(front, axis) * span, -axis * (span * .68f),
                            Alpha(f.tint, 1 - k * k), true);
                        break;
                    }
                    var forward = Vector3.ProjectOnPlane(-f.velocity, Up).normalized;
                    var across = Vector3.Cross(Up, forward) * f.angle;
                    impact.Stamp(f.brush, f.start + f.velocity * time, forward * span, across * (span * .56f),
                        Alpha(f.tint, 1 - k * k));
                    break;
                case Brush.GoldSilk: Silk(f.from, f.to, k); break;
                default: Shard(f, time); break;
            }
        }

        // 12-12 (QT, precision round): Roll around the view axis and turn the face in depth, then flatten once instead of sliding underground. 建议
        const float LandTime = .074f;
        void Shard(in Fleck f, float time)
        {
            float flight = f.life - LandTime;
            float t = Mathf.Min(time, flight);
            float land = Mathf.Clamp01((time - flight) / LandTime);
            var at = f.start + f.velocity * t - Up * (.5f * f.gravity * t * t);
            float a = f.angle + f.spin * t;
            float turn = Mathf.Sin(a * 1.37f) * 1.17f;
            float tip = Mathf.SmoothStep(0, 1, (t / flight - .81f) / .19f);
            float press = Mathf.Sin(Mathf.PI * land);
            var vertical = Vector3.Lerp(up, alongTurf, tip);
            var axis = right * Mathf.Cos(a) + vertical * Mathf.Sin(a);
            var cross = vertical * Mathf.Cos(a) - right * Mathf.Sin(a);
            var face = Vector3.Lerp(axis * Mathf.Cos(turn) + front * Mathf.Sin(turn), axis, tip);
            float light = Mathf.Lerp(.82f + .18f * Mathf.Cos(turn), 1, tip);
            var tint = new Color(1, light, light, 1 - land * land);
            // 12-12 (QT, precision round): Ramp individual flecks into the fan rather than exposing the whole cluster at birth. 建议
            // 12-13 (QW, owner feedback): Keep the star tips visible in a wide relay without spawning extra shards. 建议
            float size = f.size * Framing(f.start) * Mathf.SmoothStep(.31f, 1, t / .05f);
            impact.Stamp(f.brush, at, face * (size * (1 + .27f * press)),
                cross * (size * (1 - .56f * press)), tint);
        }

        // 12-12 (QT, precision round): Reuse a live hand-off when its runner connects. The opponent is never a ribbon endpoint. 建议
        void Link(Pet a, Pet b)
        {
            if (a == b || a.foe || b.foe) return;
            // 12-12 (QT, precision round): Search only the compact live prefix for an existing partner link.
            for (int i = 0; i < live; i++)
            {
                ref var f = ref pool[i];
                if (f.brush != Brush.GoldSilk) continue;
                if ((f.from == a && f.to == b) || (f.from == b && f.to == a))
                {
                    // 12-13 (QW, owner feedback): Slow capture readback must not consume the partner link.
                    f.born = clock;
                    return;
                }
            }
            Emit(Brush.GoldSilk, default, default, 1, .42f, Color.white, from: a, to: b);
        }

        // 12-12 (QT, precision round): Bend one painted silk stroke in screen space so even a near-vertical pass has a visible bow. 建议
        void Silk(Pet a, Pet b, float k)
        {
            if (!a.jelly || !b.jelly || !a.holder.gameObject.activeInHierarchy || !b.holder.gameObject.activeInHierarchy) return;
            var start = a.jelly.position + Up * (a.DisplayHeight * .37f);
            var end = b.jelly.position + Up * (b.DisplayHeight * .37f);
            var arc = Vector3.Cross(end - start, front).normalized;
            if (Vector3.Dot(arc, up) < 0) arc = -arc;
            // 12-13 (QW, owner feedback): Lift the ribbon over both heads even while the pair is pressed together. 建议
            float gain = Framing((start + end) * .5f);
            float bend = Mathf.Clamp(.28f * (end - start).magnitude, .72f, .90f) * gain * (1 + .26f * Mathf.Sin(k * Mathf.PI));
            Color tint = Alpha(Color.white, 1 - Mathf.SmoothStep(0, 1, (k - .58f) / .42f));
            var prev = start;
            var edge = Vector3.zero;
            for (int i = 1; i <= 8; i++)
            {
                float u = i / 8f, wave = 4 * u * (1 - u);
                var point = Vector3.Lerp(start, end, u) + arc * (wave * bend);
                // 12-13 (QW, owner feedback): Share the arc's distance correction with its width. 建议
                var next = arc * (.16f * gain * wave);
                impact.Strip(Brush.GoldSilk, prev - edge, prev + edge, point + next, point - next,
                    tint, tint, u - .125f, u, true);
                prev = point;
                edge = next;
            }
        }
    }
}
