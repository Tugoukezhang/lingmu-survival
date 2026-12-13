// 12-13 (QX, battle 2.0): Teammates paint the actual effect radius. Both the floor and every moving piece use the existing pool.
using UnityEngine;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        // 12-13 (QX, battle 2.0): Open quickly enough to show the motif by the sixth frame and let it settle before the next relay. 建议
        void Relay(int school, Vector3 at, float radius)
        {
            var floor = Ground(at) + Up * .025f;
            var tint = PigmentFor(school);
            float phase = R(0, Tau);
            float scale = Mathf.Clamp(radius / 1.4f, .72f, 1.26f);
            int count = 10 + Detail * 2;
            Shock(at, radius, tint, .46f);
            Sparks(floor + Up * .34f, Up, 5 + Detail, .94f, tint);

            // 12-13 (QX, battle 2.0): Keep the turf visible through a softly tinted wash, with a cut-out motif above it. 建议
            var paint = school switch
            {
                0 => Brush.Scorch, 2 => Brush.Sunburst, 3 => Brush.HalfMoon,
                5 => Brush.FrostFlower, _ => Brush.Glow
            };
            var wash = school == 3 ? new Color(.48f, .32f, .69f) : tint;
            Emit(Brush.Glow, floor, default, radius * 2.45f, .71f, Alpha(wash, school == 2 ? .72f : .49f), flat: true);
            if (paint != Brush.Glow)
                Emit(paint, floor, default, radius * 2.26f, .70f, Alpha(Color.white, .80f),
                    spin: school == 0 ? 1.6f : -.34f, angle: school == 3 ? -.66f : 0, flat: true);
            if (school == 1)
            {
                Shock(at, radius * .88f, Zephyr, .46f, .10f);
                Shock(at, radius * .76f, Milk, .43f, .23f);
            }
            if (school == 3 || school == 5)
                Puffs(floor, wind * .06f, 2 + Detail, 1.10f * scale,
                    school == 3 ? new Color(.66f, .51f, 1, .74f) : new Color(.63f, .90f, 1, .77f));

            // 12-13 (QX, battle 2.0): Stagger the heights and radii. The inner row fills gaps without hiding the central actor. 建议
            for (int i = 0; i < count; i++)
            {
                float a = phase + (i + R(-.11f, .11f)) * Tau / count;
                var dir = Radial(a);
                float size = R(.86f, 1.13f) * scale;
                float delay = (i % 3) * .023f;
                bool outer = (i & 1) == 0;
                var foot = floor + dir * (radius * (outer ? .83f : .58f));
                var start = foot + Up * .21f;
                var radial = dir * (radius * (outer ? .94f : .68f));
                switch (school)
                {
                    // 12-13 (QX, battle 2.0): Rising flames in alternating rows and a scatter of hot ember tips. 建议
                    case 0:
                        Emit(Brush.FireTongue, floor, radial, size * (outer ? .91f : .68f), .62f, Milk,
                            angle: a, spin: R(-.26f, .26f), delay: delay);
                        if (outer) Emit(Brush.GoldTip, start, dir * .44f + Up * R(1.8f, 2.75f),
                            .23f * size, .56f, Honey, 2, 3, delay: .07f + delay);
                        break;
                    // 12-13 (QX, battle 2.0): A rolling splash crown supports a second flight of ballistic drops. 建议
                    case 1:
                        Emit(outer ? Brush.Crown : Brush.Wavelet, floor, radial, size * .86f, .57f, Color.white,
                            angle: a, delay: delay);
                        Emit(Brush.Splash, start, dir * R(.28f, .93f) + Up * R(2.55f, 3.48f),
                            size * .32f, .59f, Color.white, 12, .84f, -.36f * Vector3.Dot(dir, right), delay: .05f + delay);
                        break;
                    // 12-13 (QX, battle 2.0): Bright stars rain in front of the sunburst with a fine trailing glint. 建议
                    case 2:
                        Emit(outer ? Brush.GoldTip : Brush.Wish, foot + Up * R(.91f, 1.56f),
                            dir * .21f - Up * .19f, size * (outer ? .58f : .36f), .63f, Milk, 5.7f, 1.36f, delay: delay);
                        if (outer) Emit(Brush.Glimmer, foot + Up * 1.20f, -Up * .83f,
                            size * .47f, .51f, Honey, 4, angle: Mathf.PI * .5f, delay: .09f + delay);
                        break;
                    // 12-13 (QX, battle 2.0): Negative-space crescents revolve between muted violet banks. 建议
                    case 3:
                        if (outer) Emit(Brush.HalfMoon, floor, radial, size * .69f, .66f, Color.white,
                            angle: a, spin: 2.34f, delay: delay);
                        else Emit(Brush.CloudTail, start, dir * .36f + Up * .68f, size * 1.02f, .66f,
                            new Color(.85f, .74f, 1, .86f), spin: 2.6f, angle: a, end: .53f, delay: delay);
                        break;
                    // 12-13 (QX, battle 2.0): The rooted sprouts stay put under a separate moving whirl of leaves. 建议
                    case 4:
                        Emit(Brush.WindLeaf, floor, radial, size * .56f, .67f, Color.white, angle: a, spin: 3.67f, delay: delay);
                        if (outer) Emit(Brush.Seedling, floor, dir * radius * .86f, size * .58f, .64f, Milk,
                            angle: a, delay: delay);
                        break;
                    // 12-13 (QX, battle 2.0): Project the shard point along its launch direction. Small chips escape after the frost flower. 建议
                    default:
                        Emit(Brush.Crystal, floor, radial, size * (outer ? .95f : .66f), .60f, Color.white,
                            angle: a, delay: delay);
                        if (outer) Emit(Brush.Ice, start, dir * 1.18f + Up * R(1.5f, 2.4f),
                            size * .31f, .55f, Color.white, 6, 5, a, delay: .063f + delay);
                        break;
                }
            }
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
                    height = .12f + .48f * rise; break;
                case Brush.Crown: width = 1.13f; stretch = .69f + .49f * rise; break;
                case Brush.Wavelet: angle = -.69f * Vector3.Dot(offset, right); height += .22f * rise; break;
            }
            float span = f.size * Mathf.SmoothStep(.24f, 1, k * 5) * (1 - .47f * k * k);
            var x = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * (span * width);
            var y = (up * Mathf.Cos(angle) - right * Mathf.Sin(angle)) * (span * stretch);
            var pos = f.start + offset * (.22f + .78f * open) + Up * height;
            Chip(f.brush, pos, x, y, Alpha(f.tint, 1 - Mathf.SmoothStep(0, 1, (k - .49f) / .51f)));
        }
    }
}
