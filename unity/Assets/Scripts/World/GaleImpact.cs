// 12-12 (QT, precision round): Pooled contact paint uses the separated pose and wall time even during the short visual hold.
using System.Collections.Generic;
using UnityEngine;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        // 12-12 (QT, precision round): Preserve the inexpensive spare slot for single-submesh coats only. 建议
        readonly List<Material> slots = new List<Material>(12);
        readonly MaterialPropertyBlock flashBlock = new MaterialPropertyBlock();
        static readonly int HitFlash = Shader.PropertyToID("_HitFlash");

        // 12-13 (QU, review round 10): A tail or a wing can dominate the bounds. Sample the actual head joint, with a fitted fallback. 建议
        readonly Dictionary<Pet, Transform> heads = new Dictionary<Pet, Transform>();
        Transform chest, pendant;
        internal Vector3 HeadPoint(Pet pet) => heads.TryGetValue(pet, out var joint) && joint
            ? joint.position : pet.jelly.TransformPoint(Up * (.64f * pet.DisplayHeight));

        // 12-13 (QU, review round 10): Use the arena's half-height head estimate at each pet's own depth. 建议
        static float HeadSpan(Pet p, float depth) => .5f * p.DisplayHeight / Mathf.Max(.01f, depth);

        // 12-13 (QU, review round 10): Leave one smaller head between faces. Feed only lateral recoil to the existing rim/rock solver. 建议
        internal void SpaceContact(Camera cam, Pet a, Pet b)
        {
            if (!cam || !a.jelly || !b.jelly) return;
            var first = cam.WorldToScreenPoint(HeadPoint(a));
            var second = cam.WorldToScreenPoint(HeadPoint(b));
            if (first.z <= 0 || second.z <= 0) return;
            float focal = cam.pixelHeight * .5f * cam.projectionMatrix.m11;
            float required = 2 * focal * Mathf.Min(HeadSpan(a, first.z), HeadSpan(b, second.z));
            Vector2 gap = first - second;
            if (gap.sqrMagnitude >= required * required) return;
            // 12-13 (QW, owner feedback): Keep the receiver planted. Only a relay shares the lateral correction when the hitter can move.
            bool moveA = !a.locked && !a.boss, moveB = !b.locked && !b.boss && (!moveA || a.foe == b.foe);
            float pixels = Mathf.Sqrt(required * required - gap.y * gap.y) - Mathf.Abs(gap.x);
            var side = cam.transform.right * (Mathf.Sign(gap.x) * pixels / focal * (moveA && moveB ? .5f : 1));
            // 12-13 (QU, review round 10): The heart and a second contact can read the pose before PlacePets rebuilds it from setback.
            if (moveA) Shift(a, side * first.z);
            if (moveB) Shift(b, -side * second.z);

            static void Shift(Pet pet, Vector3 step)
            {
                pet.setback += step;
                pet.jelly.position += step;
            }
        }

        // 12-12 (QT, precision round): Unity draws extra material slots on the last submesh only. Prewarm an aligned pass for split meshes. 建议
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
            for (int i = 0; i < pet.surfaces.Length; i++)
            {
                var r = pet.surfaces[i];
                var mesh = r is SkinnedMeshRenderer skin ? skin.sharedMesh :
                    r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                if (!mesh) continue;
                if (mesh.subMeshCount > 1)
                {
                    pet.flashLayers ??= new Renderer[pet.surfaces.Length];
                    pet.flashLayers[i] = SplitFlash(r, mesh);
                    continue;
                }
                r.GetSharedMaterials(slots);
                if (slots.Count == slots.Capacity) slots.Capacity = slots.Count + 1;
            }
        }

        // 12-12 (QT, precision round): Share the live skeleton or rigid mesh, with one slot per submesh and no cloned materials. 建议
        Renderer SplitFlash(Renderer source, Mesh mesh)
        {
            var layer = new GameObject("gale contact light") { layer = source.gameObject.layer };
            layer.transform.SetParent(source.transform, false);
            Renderer overlay;
            if (source is SkinnedMeshRenderer skin)
            {
                var coat = layer.AddComponent<SkinnedMeshRenderer>();
                coat.sharedMesh = mesh;
                coat.bones = skin.bones;
                coat.rootBone = skin.rootBone;
                coat.quality = skin.quality;
                coat.localBounds = skin.localBounds;
                overlay = coat;
            }
            else
            {
                layer.AddComponent<MeshFilter>().sharedMesh = mesh;
                overlay = layer.AddComponent<MeshRenderer>();
            }
            overlay.enabled = false;
            overlay.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            overlay.receiveShadows = false;
            overlay.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            overlay.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            slots.Clear();
            for (int i = 0; i < mesh.subMeshCount; i++) slots.Add(white);
            overlay.SetSharedMaterials(slots);
            return overlay;
        }

        // 12-13 (QV, review round 11): Keep the depth-matched overlay on the struck coat for both displayed frames. 建议
        void Flash(Pet pet, float strength)
        {
            pet.flashFrame = strength > 0 ? Time.frameCount : -1;
            flashBlock.SetFloat(HitFlash, Mathf.Min(.35f, strength));
            // 12-12 (QT, precision round): A renderer-wide block reaches every matching slot. Sync facial blend shapes before exposure. 建议
            for (int i = 0; i < pet.surfaces.Length; i++)
            {
                var r = pet.surfaces[i];
                if (!r || !(r is SkinnedMeshRenderer || r is MeshRenderer)) continue;
                var overlay = pet.flashLayers?[i];
                if (overlay)
                {
                    overlay.enabled = strength > 0 && r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy;
                    if (!overlay.enabled) continue;
                    if (overlay is SkinnedMeshRenderer coat && r is SkinnedMeshRenderer skin)
                        for (int j = 0; j < coat.sharedMesh.blendShapeCount; j++)
                            coat.SetBlendShapeWeight(j, skin.GetBlendShapeWeight(j));
                    overlay.SetPropertyBlock(flashBlock);
                    continue;
                }
                r.GetSharedMaterials(slots);
                int last = slots.Count - 1;
                if (last < 0) continue;
                if (strength > 0)
                {
                    if (slots[last] != white)
                    {
                        slots.Add(white);
                        r.SetSharedMaterials(slots);
                        last++;
                    }
                    r.SetPropertyBlock(flashBlock, last);
                }
                else if (slots[last] == white)
                {
                    r.SetPropertyBlock(null, last);
                    slots.RemoveAt(last);
                    r.SetSharedMaterials(slots);
                }
            }
        }

        // 12-13 (QW, owner feedback): Read the view's live replay speed directly (no reflection, IL2CPP-safe).
        internal System.Func<float> BindPoseSpeed() => battle ? () => battle.Speed : null;

        // 12-13 (QW, owner feedback): Peak on contact, keep one more pose, then cross neutral once in a seven-frame return. 建议
        internal static float Kick(float age)
        {
            if (age < 0 || age >= 8) return 0;
            return age < 6 ? Mathf.SmoothStep(1, -.16f, (age - 1) / 5) : Mathf.SmoothStep(-.16f, 0, (age - 6) / 2);
        }

        // 12-13 (QW, owner feedback): Rebuild the struck pose from the baseline, including on a second redraw during the pair hold. 建议
        internal void ContactPose(Pet p)
        {
            // 12-13 (QV, review round 11): Repeated PlacePets calls in a capture frame must not consume another frame. 建议
            if (p.flashFrame >= 0 && Time.frameCount - p.flashFrame >= 2) Flash(p, 0);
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
            // 12-13 (QV, review round 11): Release the compression with the pair, then keep the existing rebound curve.
            // 12-13 (QW, owner feedback): Match both hold lengths. A settled tap keeps the unheld pulse. 建议
            float release = Mathf.Max(p.hitAt + ContactTime, p.holdUntil);
            float u = Mathf.Clamp01((Time.unscaledTime - release) / .10f);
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
            float span = Mathf.Lerp(f.size, f.end, open);
            switch (f.brush)
            {
                case Brush.Pearl:
                    // 12-13 (QU, review round 10): Two peak frames even on a same-frame redraw, then a shrinking honey afterglow. 建议
                    bool peak = Time.frameCount - f.frame < 2;
                    float size = f.size * (peak ? 1 : 1 - .42f * k);
                    impact.Stamp(f.brush, f.start, right * size, up * size, peak ? Color.white : Alpha(Honey, 1 - k), true);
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
            float size = f.size * Mathf.SmoothStep(.31f, 1, t / .05f);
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
                    f.born = Time.unscaledTime;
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
            float bend = Mathf.Min(.9f, .28f * (end - start).magnitude) * (1 + .26f * Mathf.Sin(k * Mathf.PI));
            Color tint = Alpha(Color.white, 1 - Mathf.SmoothStep(0, 1, (k - .58f) / .42f));
            var prev = start;
            var edge = Vector3.zero;
            for (int i = 1; i <= 8; i++)
            {
                float u = i / 8f, wave = 4 * u * (1 - u);
                var point = Vector3.Lerp(start, end, u) + arc * (wave * bend);
                var next = arc * (.16f * wave);
                impact.Strip(Brush.GoldSilk, prev - edge, prev + edge, point + next, point - next,
                    tint, tint, u - .125f, u, true);
                prev = point;
                edge = next;
            }
        }
    }
}
