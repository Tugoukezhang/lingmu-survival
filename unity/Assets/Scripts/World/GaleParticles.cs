// 12-13 (QX, battle 2.0): All emitters, materials and dynamic geometry belong to this arena and die with it.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        ParticleSystem sparks, dust;
        GaleBrush streams, petals;
        Material flowInk, shellInk;
        Mesh dome;
        Volume glow;
        static readonly int FlowClock = Shader.PropertyToID("_Clock");
        static readonly int ShellData = Shader.PropertyToID("_ShellData");
        static readonly Color Apricot = new Color(1, .66f, .31f);
        static readonly Color Lilac = new Color(.86f, .74f, 1);
        static readonly Color Zephyr = new Color(.58f, .95f, .91f);

        // 12-13 (QX, battle 2.0): Shaders live inside a Resources folder so GLES player stripping cannot omit a runtime-only pass.
        Material Pigment(string shader, Texture texture, bool grain = false)
        {
            var mat = new Material(Resources.Load<Shader>(shader)) { name = shader };
            mat.SetTexture(grain ? "_Grain" : "_MainTex", texture);
            if (!grain) mat.SetFloat("_GroundY", centre.y);
            owned.Add(mat);
            return mat;
        }

        // 12-13 (QX, battle 2.0): Separate hard caps for sparks, flipbooks and mesh marks keep a relay from evicting the core. 建议
        void PrepareParticles(Transform root)
        {
            var atlas = Resources.Load<Texture2D>("Vfx/GalePetals");
            var grain = Resources.Load<Texture2D>("Vfx/GaleGrain");
            flowInk = Pigment("GaleFlow", grain, true);
            shellInk = Pigment("GaleShell", grain, true);
            // 12-13 (QX, battle 2.0): Share the painted purple curls between the surface and its fragments without another draw batch.
            var flourish = Resources.Load<Texture2D>("Vfx/GaleFlourish");
            shellInk.SetTexture("_Flourish", flourish);
            var flecks = Pigment("GalePaint", atlas);
            flecks.SetTexture("_Flourish", flourish);
            dome = MakeDome();
            owned.Add(dome);
            glow = DeviceTier.CoreBloom(root);
            streams = new GaleBrush(root, "gale streams", flowInk, owned, Detail == 0 ? 480 : 896, 2);
            // 12-13 (QX, battle 2.0): The extra core star uses the existing paired-quad reserve. 建议
            petals = new GaleBrush(root, "gale flecks", flecks, owned, ComboLimit * 2, 6);
            sparks = Emitter(root, atlas, true, Detail == 0 ? 18 : Detail == 1 ? 36 : 56);
            dust = Emitter(root, Resources.Load<Texture2D>("Vfx/GaleDust"), false, Detail == 0 ? 6 : Detail == 1 ? 12 : 18);
            PrepareBreak();
        }

        // 12-13 (QX, battle 2.0): Advance stopped-clock Shuriken systems explicitly, once per replay step, including offline captures. 建议
        ParticleSystem Emitter(Transform root, Texture texture, bool streak, int cap)
        {
            var node = PropFx.Child(root, streak ? "gale sparks" : "gale dust", default);
            var ps = node.gameObject.AddComponent<ParticleSystem>();
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed = false;
            ps.randomSeed = streak ? 17u : 31u;
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = cap;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.gravityModifier = streak ? .57f : 0;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, streak ? 1 : .76f, 1, streak ? .08f : 1.16f));
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(streak ? Apricot : Milk, 1) },
                new[] { new GradientAlphaKey(streak ? 1 : .42f, 0), new GradientAlphaKey(1, .22f), new GradientAlphaKey(0, 1) });
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;

            // 12-13 (QX, battle 2.0): The widening cloud plays all sixteen painted phases. Soft depth is optional on phones. 建议
            var mat = Pigment("GalePaint", texture);
            mat.SetFloat("_Mode", streak ? 2 : 1);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = mat;
            renderer.sortingOrder = streak ? 5 : 3;
            if (streak)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = .034f;
                renderer.lengthScale = 1.65f;
            }
            else
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset rp && rp.supportsCameraDepthTexture)
                    mat.SetFloat("_DepthFade", 1);
                var sheet = ps.textureSheetAnimation;
                sheet.enabled = true;
                sheet.mode = ParticleSystemAnimationMode.Grid;
                sheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
                sheet.numTilesX = sheet.numTilesY = 4;
                sheet.animation = ParticleSystemAnimationType.WholeSheet;
                sheet.startFrame = 0;
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0, 1, .999f));
                sheet.cycleCount = 1;
            }
            ps.Play(false);
            ps.Pause(false);
            return ps;
        }

        // 12-13 (QX, battle 2.0): Emission is manual. A same-frame PlacePets repaint must never age or respawn a streak. 建议
        void StepParticles()
        {
            if (Delta <= 0) return;
            if (sparks.particleCount != 0) sparks.Simulate(Delta, false, false, false);
            if (dust.particleCount != 0) dust.Simulate(Delta, false, false, false);
        }

        // 12-13 (QX, battle 2.0): Distribute streaks in the contact plane, with irregular lengths and a little forward momentum. 建议
        void Sparks(Vector3 at, Vector3 direction, int count, float power, Color tint)
        {
            count = Mathf.Min(count, sparks.main.maxParticles - sparks.particleCount);
            if (count <= 0) return;
            var bias = Vector3.ProjectOnPlane(direction, front).normalized;
            float start = R(0, Tau);
            for (int i = 0; i < count; i++)
            {
                float angle = start + (i + R(-.24f, .24f)) * Tau / count;
                var axis = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                var v = (axis + bias * .33f) * (R(3.3f, 6.4f) * power);
                sparks.Emit(new ParticleSystem.EmitParams {
                    position = at + axis * R(.035f, .16f), velocity = v,
                    startLifetime = R(.14f, .29f), startSize = R(.108f, .184f) * power,
                    startColor = Color.Lerp(tint, Milk, R(.25f, .82f))
                }, 1);
            }
        }

        // 12-13 (QX, battle 2.0): Give each puff a distinct launch azimuth and lifetime so they never step in unison. 建议
        void Puffs(Vector3 at, Vector3 drift, int count, float size, Color tint)
        {
            count = Mathf.Min(count, dust.main.maxParticles - dust.particleCount);
            if (count <= 0) return;
            float start = R(0, Tau);
            for (int i = 0; i < count; i++)
            {
                var dir = Radial(start + (i + R(-.16f, .16f)) * Tau / count);
                dust.Emit(new ParticleSystem.EmitParams {
                    position = at + dir * size * .39f + Up * size * .13f,
                    velocity = drift + dir * R(.61f, 1.24f) + Up * R(.32f, .61f),
                    startLifetime = R(.46f, .62f), startSize = size * R(.78f, 1.14f),
                    // 12-13 (QX, battle 2.0): Per-particle rotation is in degrees, unlike the main module. 建议
                    rotation = R(-15, 15), startColor = tint
                }, 1);
            }
        }

        // 12-13 (QX, battle 2.0): Guttered cells are single ingredients. Energy travels separately from the LDR vertex colour. 建议
        void Chip(Brush brush, Vector3 at, Vector3 x, Vector3 y, Color color, float energy = 0)
        {
            // 12-13 (QX, battle 2.0): The green mask picks a second painted sheet without changing any old UVs. 建议
            bool extra = (int)brush >= (int)Brush.CloudBall;
            int index = (int)brush - (int)(extra ? Brush.CloudBall : Brush.Tongue);
            float u = (index % 4) * .25f, v = (3 - index / 4) * .25f;
            x *= .5f; y *= .5f;
            petals.Layer(at - x - y, at - x + y, at + x + y, at + x - y, color, color,
                u, u + .25f, new Color32((byte)(255 * Mathf.Clamp01(energy)), (byte)(extra ? 255 : 0), 0, 0), v, v + .25f);
        }

        // 12-13 (QX, battle 2.0): Build only the thin visible band. Reuse the same ends for a seamless join. 建议
        // 12-13 (QX, battle 2.0): The mushroom can squeeze one axis of the same complete strip. 建议
        void Band(Vector3 at, float radius, float width, Color tint, float erosion, float turn = 0, float slope = 0, float squash = 1)
        {
            if (tint.a <= .005f || radius <= .01f) return;
            int count = Detail == 0 ? 24 : radius > 1.6f ? 44 : 32;
            if (!streams.CanFit(count)) return;
            float delta = Tau / count;
            float x = Mathf.Cos(turn), z = Mathf.Sin(turn), dx = Mathf.Cos(delta), dz = Mathf.Sin(delta);
            // 12-13 (QX, battle 2.0): Keep the trigonometric recurrence circular, then deform both ends equally.
            var radial = new Vector3(x, slope * x, z * squash);
            float inside = Mathf.Max(0, radius - width), outside = radius + width;
            var mask = new Color32(0, (byte)(255 * Mathf.Clamp01(erosion)), (byte)(255 * Mathf.Repeat(turn, 1)), 0);
            for (int i = 1; i <= count; i++)
            {
                var next = new Vector3(x * dx - z * dz, 0, z * dx + x * dz);
                x = next.x; z = next.z; next.y = slope * x;
                // 12-13 (QX, battle 2.0): Squash only the submitted position.
                next.z *= squash;
                streams.Layer(at + radial * inside, at + radial * outside, at + next * outside, at + next * inside,
                    tint, tint, (i - 1f) / count, i / (float)count, mask);
                radial = next;
            }
        }

        // 12-13 (QX, battle 2.0): Erode the warm front before a slower dry imprint. A capture spirals inwards instead. 建议
        // 12-13 (QX, battle 2.0): The first wave must clear the fitted tin. Other ripples retain their authored start. 建议
        void Shock(Vector3 at, float radius, Color tint, float life, float delay = 0, float inner = 0)
        {
            Emit(Brush.Shock, Ground(at), default, Mathf.Clamp(inner, radius * .22f, radius * .79f), life, tint,
                angle: R(0, Tau), end: radius, delay: delay);
        }

        // 12-13 (QX, battle 2.0): A solid contact has two 30 Hz exposures. Small taps and pickups keep one. 建议
        void Flash(Vector3 at, float diameter, float energy, bool strong = false)
        {
            Emit(Brush.Flare, at, default, diameter, strong && !reduced ? .065f : .032f, Milk, angle: reduced ? .18f : energy);
        }

        // 12-13 (QX, battle 2.0): Bend the stroke around the common tangent, taper both ends and sweep towards the exit. 建议
        void DrawSlash(in Fleck f, float k)
        {
            const int steps = 10;
            if (!streams.CanFit(steps)) return;
            var axis = f.velocity;
            var tangent = Vector3.Cross(axis, front);
            float extent = f.size * (.67f + .45f * k);
            var last = Vector3.zero;
            var edge = Vector3.zero;
            Color ink = default;
            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps, s = 2 * u - 1, arc = 1 - s * s;
                var next = f.start + (tangent * (s + .38f * k - .16f) + axis * (.16f + .37f * k - .52f * s * s)) * extent;
                var wide = axis * (arc * (.19f - .11f * k) * extent);
                var tint = Alpha(f.tint, Mathf.Clamp01(arc * 2) * (1 - k * k));
                if (i > 0) streams.Layer(last - edge, last + edge, next + wide, next - wide, ink, tint,
                    u - 1f / steps, u, new Color32(255, (byte)(k * 126), 92, 0));
                last = next; edge = wide; ink = tint;
            }
        }

        // 12-13 (QX, battle 2.0): Mesh effects have independent physical trajectories and clocks. Glints thin while shards tumble. 建议
        void DrawLayer(in Fleck f, float t, float k)
        {
            float open = 1 - (1 - k) * (1 - k);
            // 12-13 (QX, battle 2.0): Broad translucent halo, long painted points and a much smaller hot centre. 建议
            if (f.brush == Brush.Flare)
            {
                float span = f.size * (1 - .31f * k);
                Chip(Brush.Glow, f.start, right * span * 1.4f, up * span * 1.4f, Alpha(Apricot, .56f - .24f * k));
                // 12-13 (QX, battle 2.0): Keep the long painted gold points below bloom. Only the smaller heart burns white. 建议
                Chip(Brush.GoldTip, f.start, right * span * 1.42f, up * span * 1.56f, Milk);
                Chip(Brush.Wish, f.start, right * span * .68f, up * span * .78f, Milk, f.angle);
                if (glow && !reduced) glow.weight = 1;
                return;
            }
            // 12-13 (QX, battle 2.0): Short accents move on the beat, independent of slow motion. Keep rays outside the facial disc. 建议
            if (f.brush == Brush.Slash) { DrawSlash(f, k); return; }
            if (f.brush == Brush.Ray)
            {
                var axis = f.velocity;
                float span = f.size * (.54f + .64f * Mathf.Sin(k * Mathf.PI));
                var center = f.start + axis * (f.end + .86f * open + span * .5f);
                // 12-13 (QX, battle 2.0): Slide low rays towards the lens along their sightline. Keep the projected fan intact above the grass. 建议
                float tip = center.y - .5f * span * Mathf.Abs(axis.y);
                float depth = Mathf.Clamp01((lastEye.y - centre.y - .21f) / Mathf.Max(.01f, lastEye.y - tip));
                center = lastEye + (center - lastEye) * depth;
                Chip(Brush.Glimmer, center, axis * (span * depth), Vector3.Cross(front, axis) * ((.19f + .14f * (1 - k)) * depth),
                    Alpha(f.tint, 1 - k * k));
                return;
            }
            // 12-13 (QX, battle 2.0): The pink cap compresses then springs back past round, unlike a regular impact. 建议
            if (f.brush == Brush.Boing)
            {
                float press = reduced ? 1 : 1 - .54f * Mathf.Cos(k * 10) * (1 - k) * (1 - k);
                Band(f.start, f.size * (.28f + .72f * open), .25f - .16f * k, Alpha(f.tint, 1 - k * k),
                    k * .77f, squash: press);
                return;
            }
            // 12-13 (QX, battle 2.0): Build pressure before releasing the outer curls. 建议
            if (f.brush == Brush.WispBud)
            {
                float swell = f.size * (.52f + .63f * Mathf.Sin(k * Mathf.PI));
                Chip(Brush.CloudBall, f.start + Up * (.21f * k), right * swell, up * swell, Alpha(Milk, 1 - k * k));
                return;
            }
            // 12-13 (QX, battle 2.0): Keep floor paintings horizontal and the outer relay wave anchored to the actual hit area.
            if (f.flat) { DrawRelayMark(f, k); return; }
            // 12-13 (QX, battle 2.0): A separate upright star rises above the painted ground star, including across stones.
            if (f.brush == Brush.Sunburst) { DrawSun(f, k); return; }
            if (f.brush is Brush.Seedling or Brush.Crown or Brush.FireTongue or Brush.Crystal or Brush.WindLeaf or Brush.Wavelet or Brush.HalfMoon)
            {
                DrawRelayRim(f, k);
                return;
            }
            if (f.brush is Brush.Shock or Brush.Scuff or Brush.Closing)
            {
                bool close = f.brush == Brush.Closing, mark = f.brush == Brush.Scuff;
                float r = Mathf.Lerp(f.size, f.end, close ? k * k : open);
                // 12-13 (QX, battle 2.0): Leave a legible strip even at the foreshortened far edge on a phone. 建议
                float width = close ? .065f : mark ? .16f : Mathf.Lerp(.205f, .048f, open);
                float fade = close ? Mathf.Clamp01((1 - k) * 7) : 1 - k * k;
                Band(f.start + (close ? Up * (.54f * k) : default), r, width, Alpha(f.tint, fade),
                    close ? .08f : mark ? .49f + .47f * k : k, f.angle + (close ? 3 * k : .31f * k));
                if (close)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var at = f.start + Radial(7 * k + i * Tau / 3) * r + Up * (.55f * k + .08f);
                        Chip(Brush.Wish, at, right * .28f, up * .34f, Alpha(Milk, fade));
                    }
                }
                return;
            }
            var pos = f.start + f.velocity * t - Up * (.5f * f.gravity * t * t);
            float angle = f.angle + f.spin * t;
            float size = Mathf.Lerp(f.size, f.end, k * k);
            var x = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * size;
            var y = (up * Mathf.Cos(angle) - right * Mathf.Sin(angle)) * size;
            if (f.brush is Brush.Porcelain or Brush.Sliver or Brush.Gravel or Brush.Blade)
                x *= .34f + .66f * Mathf.Abs(Mathf.Cos(angle * 1.27f));
            if (f.brush == Brush.Tongue) y *= .8f + .56f * Mathf.Sin(Mathf.PI * k);
            // 12-13 (QX, battle 2.0): Cloud chunks breathe as they roll downward instead of turning edge-on like paper. 建议
            if (f.brush is Brush.CloudBall or Brush.CloudWave or Brush.CloudTail or Brush.CloudTuft)
            {
                float curl = Mathf.Sin(k * Mathf.PI);
                x *= .81f + .43f * curl;
                y *= 1.02f - .19f * curl;
            }
            if (f.brush is Brush.Wish or Brush.Twinkle or Brush.GoldTip) x *= .84f + .16f * Mathf.Cos(15 * k);
            Chip(f.brush, pos, x, y, Alpha(f.tint, 1 - Mathf.SmoothStep(0, 1, (k - .52f) / .48f)));
        }
    }
}
