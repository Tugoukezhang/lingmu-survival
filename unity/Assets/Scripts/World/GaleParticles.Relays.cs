// 12-13 (QX, battle 2.0): Teammates paint the actual effect radius. Both the floor and every moving piece use the existing pool.
using UnityEngine;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        // 12-13 (QX, battle 2.0): Open quickly enough to show the motif by the sixth frame and let it settle before the next relay. 建议
        void Relay(int school, Vector3 at, float radius)
        {
            // 12-23 (Claude): about forty stamps drew this circle before. Now the element is drawn large in the middle, smaller ones run to the rim,
            // and two rings show the real radius (ToonFx.Field).
            ToonFx.Field(drawn, clock, school, Ground(at) + Up * .02f, radius, reduced ? 0 : Detail);
            Sparks(Ground(at) + Up * .36f, Up, 5 + Detail * 2, .94f, PigmentFor(school));
        }

        // Both inks share the dynamic mesh and age channel used for the mist.
        void ElementStroke(int school, bool ground, Vector3 pos, Vector3 x, Vector3 y, float alpha, float age, float phase = 0, Vector3 outward = default)
        {
            if (alpha <= .01f) return;
            float u = (school % 3) / 3f;
            // The painted rings meet at row 486. Stay in the gutter, including the ice points.
            float v = ground ? .039f : .004f;
            float h = ground ? .466f : .492f;
            if (school < 3) v = ground ? .529f : .504f;
            // The first column is the source of a three-phase fire/water sheet. Floor masks and
            // reduced motion retain the single, fully readable emblem.
            bool fluid = !ground && !reduced && school <= 1;
            if (fluid) { u = 0; v = school == 0 ? .504f : .004f; }
            var mask = new Color32(0, (byte)(ground ? 255 : fluid ? 64 : 128), 255, (byte)(255 * Mathf.Clamp01(age)));
            var ink = new Color(1, 1, 1, alpha);
            x *= .5f; y *= .5f;
            // Bend the airborne paint through depth. Keep ice, light, the contact flare
            // and the radius mark rigid. Share the same edges and UVs across the strip.
            int steps = Detail == 0 ? 3 : 5;
            if (ground || reduced || school is 2 or 5 || !petals.CanFit(steps + 4))
            {
                petals.Layer(pos - x - y, pos - x + y, pos + x + y, pos + x - y, ink, ink,
                    u + .003f, u + 1f/3 - .003f, mask, v, v + h);
                return;
            }
            if (fluid && outward.sqrMagnitude > .001f && petals.CanFit(steps * 2 + 10))
            {
                // Wrap two wings around the pressure front. The centre of the crest travels
                // farther than either edge. Its lower edge stays planted until the plume breaks.
                bool fire = school == 0;
                float half = y.magnitude;
                float wave = 4 * age * (1 - age);
                float detach = Mathf.SmoothStep(0, 1, (age - .36f) / .54f);
                var foot = Vector3.Lerp(Ground(pos), pos - y, detach);
                var rise = y + Up * (half * (fire ? 1.26f : 1.06f));
                var crest = outward.normalized * (half * wave);
                var wrap = crest * (fire ? .24f : .52f) + alongTurf * (.22f * half);
                var left = foot - x;
                var rightEdge = foot + x;
                var mid = foot;
                float seam = u + 1f / 6;
                for (int i = 1; i <= steps; ++i)
                {
                    float t = i / (float)steps;
                    float billow = Mathf.Sin(phase - t * 4 + age * (fire ? 14 : 6));
                    var spine = foot + rise * t;
                    if (fire)
                        spine += (wind * (.10f * half * age) + x * (.42f * billow) + .31f * crest) * (t * t);
                    else
                    {
                        // The lip rolls over, then falls past its own root before the mist clears.
                        spine += crest * (t * (1.63f * t - .72f)) - Up * (half * age * t * t * .75f);
                    }
                    var side = x * (1 + t * (fire ? .17f * billow - .20f : .24f * wave));
                    var back = spine - wrap * t;
                    float low = v + h * ((i - 1f) / steps), high = v + h * t;
                    petals.Layer(left, back - side, spine, mid, ink, ink, u + .003f, seam, mask, low, high);
                    petals.Layer(mid, spine, back + side, rightEdge, ink, ink, seam, u + 1f/3 - .003f, mask, low, high);
                    left = back - side;
                    mid = spine;
                    rightEdge = back + side;
                }
                return;
            }
            float lift = age * (2 - age);
            float sway = school == 0 ? .36f : .24f;
            float length = y.magnitude;
            var tip = wind * (length * lift * (school == 1 ? .046f : .12f));
            var bow = alongTurf * (length * .32f * Mathf.Sin(phase + 5 * age));
            var last = pos - y;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                float drift = sway * Mathf.Sin(phase + age * (school == 0 ? 12 : 8) - t * 4);
                var next = pos + y * (2 * t - 1) + bow * (4 * t * (1 - t))
                    + (tip + x * drift) * (t * t);
                petals.Layer(last - x, next - x, next + x, last + x, ink, ink,
                    u + .003f, u + 1f/3 - .003f, mask, v + h * ((i - 1f) / steps), v + h * t);
                last = next;
            }
        }

        void DrawElement(in Fleck f, float k)
        {
            int school = (int)f.brush - (int)Brush.FlameArc;
            float r = f.size;
            if (!f.flat)
            {
                // Lift a single stroke along the seam. A wide pair would pass over both faces.
                float rise = k * (2 - k);
                float angle = .72f - .36f * rise;
                float span = r * Mathf.SmoothStep(.44f, 1, k * 4);
                var pos = f.start + Up * (r * (.18f + .61f * rise));
                var x = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * span;
                var y = (up * Mathf.Cos(angle) - right * Mathf.Sin(angle)) * span;
                ElementStroke(school, false, pos, x, y, .94f * Mathf.Clamp01(k * 10), k);
                return;
            }
            {
                float turn = reduced || school is 5 or 1 or 2 ? 0 : k * (school == 3 ? -1.4f : .91f);
                float diameter = r * 2.20f * Mathf.SmoothStep(.42f, 1, k * 4);
                var x = (right * Mathf.Cos(turn) + alongTurf * Mathf.Sin(turn)) * diameter;
                var y = (alongTurf * Mathf.Cos(turn) - right * Mathf.Sin(turn)) * diameter;
                ElementStroke(school, true, f.start, x, y, .96f * Mathf.Clamp01(k * 10), k);
            }
            // Two painted plumes per school. The floor above always marks the true gameplay radius.
            // Lead from the upwind side, then carry the opposite stroke into the distance.
            // Keep large marks off the centreline at head height even on lower particle budgets.
            for (int side = -1; side <= 1; side += 2)
            {
                float lag = side == f.spin ? 0 : school switch { 1 => .13f, 2 => .10f, 3 => .18f, 5 => .21f, _ => .06f };
                float t = Mathf.Clamp01((k - lag) / (1 - lag));
                if (t <= 0 || t >= 1) continue;
                float open = 1 - (1 - t) * (1 - t);
                float swell = Mathf.SmoothStep(0, 1, t * 4);
                float wave = 4 * t * (1 - t);
                float offset, height, angle, width, stretch;
                switch (school)
                {
                    case 1: // A long wave lifts, curls over, then sinks back onto the turf.
                        offset = .30f + .58f * open;
                        height = .08f + .25f * wave;
                        angle = reduced ? -.12f : .16f - .5f * t;
                        width = 1.27f + .20f * t;
                        stretch = .33f + .52f * wave;
                        break;
                    case 2: // Short star trails descend into the existing ground burst.
                        offset = 1.02f - .37f * open;
                        height = .96f - .81f * open;
                        angle = .37f;
                        width = .68f;
                        stretch = .90f - .48f * open;
                        break;
                    case 3: // Two offset crescents sweep inward from opposite corners.
                        offset = 1.05f - .44f * open;
                        height = .24f + .37f * wave;
                        angle = reduced ? -.42f : .47f - 1.93f * open;
                        width = 1;
                        stretch = .73f;
                        break;
                    case 4: // Leaves spiral up over the rooted sprouts.
                        offset = .60f + .25f * wave;
                        height = .12f + .74f * t;
                        angle = reduced ? .12f : -.53f + 1.62f * t;
                        width = .83f;
                        stretch = .84f;
                        break;
                    case 5: // Root the crystal fans before growing the tips, then hold their peak.
                        offset = .72f;
                        height = .11f + .36f * swell;
                        angle = .22f;
                        width = .61f;
                        stretch = 1.14f * swell;
                        break;
                    default: // A base at the edge of the burn, then a flickering tip.
                        offset = .48f + .27f * open;
                        height = .13f + (side > 0 ? .55f : .38f) * open;
                        angle = reduced ? .34f : -.06f + .11f * Mathf.Sin(f.angle + 10 * t + side);
                        width = reduced ? .60f : .86f + .21f * wave;
                        stretch = (side > 0 ? 1.29f : .93f) * (1 - .33f * t);
                        break;
                }
                var axis = right * side;
                var pos = f.start + (axis * offset + Up * height) * r;
                float span = r * (.32f + .68f * swell);
                var x = (axis * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * (span * width);
                var y = (up * Mathf.Cos(angle) - axis * Mathf.Sin(angle)) * (span * stretch);
                if (!reduced && school != 5)
                    pos += alongTurf * (side * r * wave * (school == 1 ? .21f : .13f));
                ElementStroke(school, false, pos, x, y, Mathf.SmoothStep(0, 1, t * 7), t, f.angle + side, pos - f.start - Up * (height * r));
            }
        }

        // 12-13 (QX, battle 2.0): Separate the slowly turning rays from the shrinking glint. Leave bloom to contact flashes. 建议
        void DrawSun(in Fleck f, float k)
        {
            float swell = Mathf.SmoothStep(.32f, 1, k * 4);
            float size = f.size * swell * (1 - .54f * k * k);
            float angle = reduced ? 0 : .56f * k;
            float fade = 1 - Mathf.SmoothStep(0, 1, (k - .38f) / .62f);
            var x = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * size;
            var y = (up * Mathf.Cos(angle) - right * Mathf.Sin(angle)) * size;
            var at = f.start + Up * (.27f * k);
            Chip(Brush.Glow, at, x * 1.16f, y * 1.16f, Alpha(Honey, .53f * fade));
            Chip(Brush.Sunburst, at, x, y, Alpha(f.tint, fade));
            Chip(Brush.GoldTip, at, right * (.68f * size), up * (.91f * size), Alpha(Milk, fade));
        }

        // 12-13 (QX, battle 2.0): A grounded decal grows in the field plane and recedes via alpha, never a square opaque card. 建议
        void DrawRelayMark(in Fleck f, float k)
        {
            float angle = f.angle + f.spin * k;
            float size = f.size * Mathf.SmoothStep(.34f, 1, k / .34f);
            var x = (right * Mathf.Cos(angle) + alongTurf * Mathf.Sin(angle)) * size;
            var y = (alongTurf * Mathf.Cos(angle) - right * Mathf.Sin(angle)) * size;
            Chip(f.brush, f.start, x, y, Alpha(f.tint, (1 - k * k) * Mathf.Clamp01(k * 11)));
        }

        // 12-13 (QX, battle 2.0): Velocity holds the outer radial vector here. Travel follows a curved path around the fixed landing point. 建议
        void DrawRelayRim(in Fleck f, float k)
        {
            float open = 1 - Mathf.Pow(1 - k, 6);
            float rise = Mathf.Sin(k * Mathf.PI);
            bool leaf = f.brush == Brush.WindLeaf, moon = f.brush == Brush.HalfMoon;
            float turn = !reduced && (leaf || moon) ? k * f.spin : 0;
            var offset = f.velocity * Mathf.Cos(turn) + Vector3.Cross(Up, f.velocity) * Mathf.Sin(turn);
            float angle = 0, height = .16f + .32f * rise, width = 1, stretch = 1;
            switch (f.brush)
            {
                // 12-13 (QX, battle 2.0): Keep sprout roots planted and vary the moving canopy above them. 建议
                case Brush.Seedling: open = 1; height = .32f * f.size * Mathf.Clamp01(k * 5); break;
                case Brush.WindLeaf: angle = f.angle + turn * 1.74f; height = .18f + rise * .86f; break;
                case Brush.HalfMoon: angle = -.53f + .38f * Mathf.Sin(f.angle + turn); height = .27f + rise * .56f; break;
                case Brush.FireTongue:
                    angle = f.spin + .15f * Mathf.Sin(k * 11 + f.angle);
                    stretch = 1.11f + .24f * Mathf.Sin(k * 12 + f.angle);
                    height = .32f * f.size + .24f * k; break;
                // 12-13 (QX, battle 2.0): Tilt ice outwards and make the crown peak and settle with its droplets. 建议
                case Brush.Crystal:
                    angle = Mathf.Atan2(Vector3.Dot(offset, up) + .74f, Vector3.Dot(offset, right)) - .84f;
                    open = 1; stretch = Mathf.SmoothStep(.1f, 1.15f, k * 4);
                    height = .11f + .38f * stretch; break;
                case Brush.Crown: width = 1.32f; stretch = .48f + .27f * rise; height = .10f + .22f * rise; break;
                case Brush.Wavelet: angle = -.23f * Vector3.Dot(offset, right); height = .11f + .18f * rise; break;
            }
            float span = f.size * Mathf.SmoothStep(.24f, 1, k * 5) * (1 - .47f * k * k);
            var x = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * (span * width);
            var y = (up * Mathf.Cos(angle) - right * Mathf.Sin(angle)) * (span * stretch);
            var pos = f.start + offset * (.22f + .78f * open) + Up * height;
            // In the front row let the small pieces fade before they cross the pet's face.
            float clear = Mathf.SmoothStep(.12f, 1, Mathf.Abs(Vector3.Dot(offset, right)) / (.71f * f.size));
            if (!reduced && (f.brush is Brush.FireTongue or Brush.Crown or Brush.Wavelet))
            {
                // Lift small curls away from the impact and let the spray fall separately from the big crest.
                bool flame = f.brush == Brush.FireTongue;
                if (!flame && Vector3.Dot(offset, right) < 0) x = -x;
                ElementStroke(flame ? 0 : 1, false, pos, x * 1.16f, y,
                    clear * .84f * Mathf.Clamp01(k * 10), k + .11f * Mathf.Sin(f.angle) * rise, f.angle, offset);
            }
            else Chip(f.brush, pos, x, y, Alpha(f.tint, clear * (1 - Mathf.SmoothStep(0, 1, (k - .39f) / .61f))));
        }
    }
}
