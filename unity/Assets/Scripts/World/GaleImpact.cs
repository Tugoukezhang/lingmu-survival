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
            // 12-13 (QX, battle 2.0): Collect only the initial actors for measuring the intro landing and caching the fitted bowls. 建议
            if (rimRadius <= 0) opening.Add(pet);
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

        // 12-13 (QX, battle 2.0): Old ink still owns the relay thread and the little grounded blossoms.
        void DrawImpact(in Fleck f, float time, float k)
        {
            if (f.brush == Brush.GoldSilk) Silk(f.from, f.to, k);
            else Shard(f, time);
        }

        // 12-13 (QX, battle 2.0): Speed selects physical scale independently of progression, damage multipliers and audio. 建议
        // 12-13 (QX, battle 2.0): Carry the drawn radius through without changing speed tiers or the physics radius.
        void Contact(Vector3 at, Vector3 core, Vector3 direction, float speed, Color tint, float heat, float lip)
        {
            int grade = speed < 3.5f ? 0 : speed < 8 ? 1 : 2;
            // 12-13 (QX, battle 2.0): Match the timed push to the two larger contact stars, independently of elemental bonuses. 建议
            if (grade > 0) PushIn(at);
            float power = .76f + .23f * grade;
            float radius = (.94f + .32f * grade) * Framing(at);
            var warm = Color.Lerp(Honey, tint, .24f);
            // 12-13 (QX, battle 2.0): Enlarge only the two harder keys. Sweep a four-frame arc across the projected contact normal. 建议
            float diameter = grade == 0 ? .38f : grade == 1 ? .59f : .72f;
            Flash(core, diameter * Framing(core), (.49f + .18f * grade) * (1 + .16f * heat), grade > 0);
            if (!reduced)
            {
                var axis = Vector3.ProjectOnPlane(direction, front).normalized;
                Emit(Brush.Slash, core, axis.sqrMagnitude < .01f ? right : axis, radius * .79f,
                    grade == 0 ? .105f : .17f, Color.Lerp(warm, Milk, .36f));
            }
            // 12-13 (QX, battle 2.0): Clear the bowl on the first contact frame, preserving the final wave radius. 建议
            Shock(at, radius, Color.Lerp(warm, Milk, heat * .46f), .26f + .048f * grade, inner: lip);
            Emit(Brush.Scuff, Ground(at), default, radius * .47f, .54f, Alpha(Apricot, .34f),
                angle: R(0, Tau), end: radius * .66f, delay: .052f);
            // 12-13 (QX, battle 2.0): A big hit gets half again as many streaks, bounded by the shared emitter. 建议
            int streaks = grade == 2 ? 12 + (Detail * 9 + 1) / 2 : Mathf.Min(6 + grade * 4, 8 + 3 * Detail);
            Sparks(core, direction, streaks, power, warm);
            Puffs(Ground(at), -direction * .41f, 2 + Mathf.Min(Detail, grade), .64f * power, Milk);
            for (int i = 0; i < 2 + Mathf.Min(Detail, grade); i++)
            {
                var axis = Radial(R(0, Tau));
                var start = Ground(at) + axis * (.46f * power) + Up * .11f;
                Emit(Brush.Gravel, start, axis * R(1.5f, 3.1f) + Up * R(1.3f, 2.52f),
                    R(.11f, .19f), .33f, Milk, 13, R(-11, 11), R(0, Tau));
                var side = (i % 2 == 0 ? -1 : 1) * right;
                Emit(Brush.Wish, core, (side * R(1.8f, 3.3f) + up * R(-1.65f, 2.81f)) * power,
                    R(.18f, .32f) * power, .36f, Milk, spin: R(-2, 2), delay: .032f + .014f * i);
            }
        }

        // 12-13 (QX, battle 2.0): The wolf shares the water rule with the shark but carries ice shards in the visual language. 建议
        static int School(Pet pet)
        {
            if (pet.species == "pup" || pet.element == "冰") return 5;
            // 12-13 (QX, battle 2.0): A neutral tackle keeps the species pigment instead of falsely granting a frost effect.
            return pet.tail.moveElement == Rules.Elements.Normal ? ElementSlot(pet.element) : ElementIndex(pet);
        }
        static Color PigmentFor(int school) => school switch
        {
            0 => Apricot, 1 => new Color(.41f, .85f, 1), 2 => new Color(1, .88f, .48f), 3 => Lilac,
            4 => new Color(.71f, .91f, .45f), _ => new Color(.75f, .88f, 1)
        };

        // 12-13 (QX, battle 2.0): A skill hit is a short spray. The relay has its own sustained, area-sized sequence. 建议
        void ElementBurst(int school, Vector3 at, float radius)
        {
            var tint = PigmentFor(school);
            // An impact rises from the contact point. Only a teammate relay paints a radius.
            Emit((Brush)((int)Brush.FlameArc + school), at, default, radius * .59f, .34f, Color.white, delay: .02f);
            var brush = (Brush)((int)Brush.Tongue + school);
            int count = 3 + Detail;
            float phase = R(0, Tau);
            const float span = .37f;
            if (school == 1) Shock(at, radius * .77f, tint, span, .08f);
            if (school == 3) Emit(Brush.Scuff, Ground(at), default, .41f, span, new Color(.39f, .27f, .57f, .79f), end: radius);
            for (int i = 0; i < count; i++)
            {
                var dir = Radial(phase + Tau * (i + R(-.14f, .14f)) / count);
                var side = Vector3.Cross(Up, dir);
                // 12-13 (QX, battle 2.0): Leave the fast airborne pieces on the skill's original trajectory. 建议
                var start = at + dir * (radius * .14f);
                var speed = dir * (radius * 1.91f);
                float size = .37f * R(.75f, 1.18f);
                float gravity = 0, spin = R(-2, 2), tilt = 0;
                var shape = brush;
                // 12-13 (QX, battle 2.0): Distinguish rising curls, ballistic drops, glints, orbiting crescents, leaves and a radial frost front. 建议
                switch (brush)
                {
                    case Brush.Tongue:
                        speed += Up * R(1.3f, 2.5f) + side * .56f; tilt = -.38f * Vector3.Dot(dir, right); break;
                    case Brush.Splash:
                        speed += Up * R(1.3f, 3.1f); gravity = 13; size *= .81f; break;
                    case Brush.Wish:
                        start += Up * R(.05f, .54f); speed += Up * R(.06f, .98f);
                        if ((i & 1) != 0) shape = Brush.Twinkle;
                        break;
                    case Brush.Crescent:
                        speed = speed * .62f + side * 1.78f + Up * .98f; spin = -4; tilt = i * 1.17f; break;
                    // 12-13 (QX, battle 2.0): A chip spins freely here. The relay rotates the entire leaf path. 建议
                    case Brush.Blade:
                        speed += side * .73f + Up * 1.62f; spin = R(4, 9); gravity = 6; break;
                    case Brush.Ice:
                        speed += Up * R(.63f, 1.98f); spin = 0; size *= 1.23f;
                        tilt = Mathf.Atan2(Vector3.Dot(speed, up), Vector3.Dot(speed, right)) - 1.04f;
                        break;
                }
                Emit(shape, start, speed, size, span, Color.white, gravity, spin, tilt, size * .24f,
                    delay: .026f + (i % 3) * .027f);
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
