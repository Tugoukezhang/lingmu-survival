// 12-12 (QR, review round 9): Combine the island fringe into a stationary watercolour layer and a single moving cloth mesh. 建议
using System.Collections.Generic;
using Lingmu.Rules;
using UnityEngine;

namespace Lingmu.World
{
    internal sealed class GaleGarden
    {
        // 12-12 (QR, review round 9): Existing post anchors stay fixed. Only the sleeve and cloth above each one move. 建议
        sealed class Flag
        {
            public Vector3 root, outward;
            public Color tint;
            public float kick;
        }
        readonly List<Flag> flags = new List<Flag>();
        readonly GaleBrush cloth;
        readonly Transform root;
        readonly Color daylight;
        readonly float radius;

        // 12-12 (QR, review round 9): Tint unlit cut-paper details into the same dusk as the cloud floor, keeping the woven pattern readable. 建议
        internal GaleGarden(Transform arena, float rim, Material ink, List<Object> owned)
        {
            root = arena; radius = rim;
            cloth = new GaleBrush(root, "wind pennants", ink, owned, 96, 0);
            float sun = Mathf.InverseLerp(.21f, .77f, RenderSettings.fogColor.grayscale);
            daylight = Color.Lerp(new Color(.66f, .69f, .81f), Color.white, sun);
        }

        // 12-12 (QR, review round 9): The wooden button caps a short upright pole and the forked tail streams from just below it. 建议
        internal void Post(Vector3 tip, Color tint)
        {
            var dir = tip - root.position; dir.y = 0;
            flags.Add(new Flag { root = tip, outward = dir.normalized, tint = tint });
        }

        // 12-12 (QR, review round 9): Rim contacts have no post index. Use the nearest existing pennant in the horizontal plane. 建议
        internal void Flap(Vector3 hit, float strength)
        {
            Flag best = null; float min = float.MaxValue;
            foreach (var f in flags)
            {
                var d = f.root - hit; d.y = 0;
                if (d.sqrMagnitude < min) { min = d.sqrMagnitude; best = f; }
            }
            if (best != null) best.kick = .5f + strength;
        }

        // 12-12 (QR, review round 9): Ripple five cloth panels per flag. Turn inward cloth along the rim and lift edge-on fabric to show its colour. 建议
        internal void Flutter(Camera cam, Vector3 wind, float time, float dt)
        {
            var flow = wind.normalized;
            var across = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
            for (int j = 0; j < flags.Count; j++)
            {
                var f = flags[j];
                f.kick = Mathf.MoveTowards(f.kick, 0, dt * 3.5f);
                float phase = time * (5.3f + wind.magnitude) + j * 1.64f;
                var tangent = Vector3.Cross(Vector3.up, f.outward);
                if (Vector3.Dot(flow, tangent) < 0) tangent = -tangent;
                var dir = flow + tangent * .27f;
                dir -= f.outward * Mathf.Min(0, Vector3.Dot(dir, f.outward));
                dir.Normalize();
                float visible = Vector3.Dot(dir, across);
                dir = (dir + across * (Mathf.Sign(visible) * Mathf.Max(0, .67f - Mathf.Abs(visible)))).normalized;
                var cross = Vector3.Cross(Vector3.up, dir);
                var low = f.root - Vector3.up * .31f;
                var high = f.root - Vector3.up * .025f;
                for (int i = 1; i <= 5; i++)
                {
                    float u = i * .2f;
                    float wave = Mathf.Sin(phase - u * 4.3f);
                    float lift = .05f * wave + .14f * f.kick * Mathf.Sin(time * 34 - u * 3);
                    var step = dir * (.61f * u) + (cross * (.078f * wave) + Vector3.up * lift) * u;
                    // 12-12 (QR, review round 9): Keep the trailing edge beyond the playable ring even when the wind blows directly inward. 建议
                    step -= f.outward * Mathf.Min(0, Vector3.Dot(step, f.outward) + .12f);
                    var top = f.root - Vector3.up * .025f + step;
                    var bottom = top - Vector3.up * .285f;
                    var color = f.tint * daylight;
                    cloth.Strip(Brush.Flag, low, high, top, bottom, color, Color.Lerp(color, daylight, .13f * (1 + wave)), u - .2f, u);
                    low = bottom; high = top;
                }
                cloth.Stamp(Brush.Cedar, f.root, cam.transform.right * .24f, cam.transform.up * .21f, daylight);
            }
            cloth.Flush();
        }

        // 12-12 (QR, review round 9): The ground is level. A feathered annulus adds edge shade without a camera pass or sampling screen pixels. 建议
        internal void Plant(IslandTerrain terrain, int seed, bool boss, Material ink, List<Object> owned,
            List<(Vector3 at, float reach)> reserved)
        {
            var bed = new GaleBrush(root, "painted verge", ink, owned, 384, -2);
            Vector3 World(Vector3 local) => root.TransformPoint(local);
            Vector3 Ray(float a) => new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            Vector3 soil = Vector3.up * .017f;
            var clear = new Color(.26f, .33f, .31f, 0);
            var shade = new Color(.26f, .33f, .31f, .24f);
            for (int i = 0; i < 64; i++)
            {
                var a = Ray(i * Mathf.PI / 32); var b = Ray((i + 1) * Mathf.PI / 32);
                float inner = radius * .51f, dark = radius * .945f, outer = radius + .20f;
                bed.Strip(Brush.Solid, World(soil + a * inner), World(soil + b * inner),
                    World(soil + b * dark), World(soil + a * dark), clear, shade);
                bed.Strip(Brush.Solid, World(soil + a * dark), World(soil + b * dark),
                    World(soil + b * outer), World(soil + a * outer), shade, clear);
            }

            // 12-12 (QR, review round 9): Probe the baked turf beyond the bounce ring. Reject occupied and narrow shelves before planting. 建议
            var rng = new System.Random(seed ^ 0x91b);
            float R() => (float)rng.NextDouble();
            bool Grass(Vector3 local) => terrain.GrassAt(terrain.Cols * .5f + local.x, terrain.Rows * .5f - local.z) > .34f;
            bool Clear(Vector3 pos)
            {
                if (boss && new Vector2(pos.x - Gale.BeamApex.x, pos.z - Gale.BeamApex.y).sqrMagnitude < 1.61f) return false;
                foreach (var spot in reserved) if ((spot.at - pos).sqrMagnitude < (spot.reach + .14f) * (spot.reach + .14f)) return false;
                foreach (var flag in flags)
                {
                    var delta = flag.root - World(pos); delta.y = 0;
                    if (delta.sqrMagnitude < .16f) return false;
                }
                return true;
            }
            for (int i = 0; i < 38; i++)
            {
                var dir = Ray((i + R() * .47f) * (2 * Mathf.PI / 38));
                float r = radius + .27f;
                for (int k = 0; k < 7 && Grass(dir * (r + .25f)); k++) r += .13f;
                var p = dir * r;
                if (!Grass(p) || !Clear(p)) continue;
                var tangent = root.TransformDirection(Vector3.Cross(dir, Vector3.up));
                var outward = root.TransformDirection(dir);
                var at = World(p);
                float size = Mathf.Min(.64f + .21f * R(), (r - radius) * 1.8f);
                bed.Stamp(Brush.Haze, at + soil, tangent * size * 1.52f, outward * size, new Color(.18f, .26f, .22f, .52f));
                bed.Stamp(Brush.Clover, at + soil * 2, tangent * size, outward * size, daylight);
                // 12-12 (QR, review round 9): Alternate two clumps with breathing space. Bias upright cards toward the fixed battle camera. 建议
                var width = root.TransformDirection(new Vector3(.68f, 0, .73f)).normalized;
                var kind = (i % 8) switch
                {
                    0 => Brush.Caps, 1 or 5 => Brush.Daisies, 2 => Brush.Bush,
                    3 or 6 => Brush.Grass, 4 => Brush.Poppies, _ => Brush.Sprig
                };
                float height = size * (kind == Brush.Bush ? .87f : kind == Brush.Caps ? .63f : .74f);
                bed.Stamp(kind, at + Vector3.up * (.37f * height), width * size, Vector3.up * height, daylight);
                if (i % 3 == 0 || !Grass(p + Vector3.Cross(dir, Vector3.up) * .33f)) continue;
                bed.Stamp(Brush.Sprig, at + tangent * .33f + Vector3.up * (size * .16f),
                    width * (size * .64f), Vector3.up * (size * .43f), daylight);
            }
            bed.Flush();
        }
    }
}
