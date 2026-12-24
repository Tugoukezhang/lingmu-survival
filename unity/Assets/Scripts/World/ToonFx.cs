// 2026-12-23 (Claude): the drawn effects put together. Every blow has the same grammar, in this order: the star on the point of contact (its
// largest frame stands still while the bodies do), the arc of the blow, the ring on the ground, dust thrown outwards, and only then the
// element. Strong beats are large and short; what follows is slower and leaves the pets' faces free.
using UnityEngine;

namespace Lingmu.World
{
    public static class ToonFx
    {
        static readonly System.Random dice = new System.Random(20261223);                      // its own dice: the match and the scenes keep theirs
        static float R(float a, float b) => Mathf.Lerp(a, b, (float)dice.NextDouble());
        static bool Coin => dice.Next(2) == 0;
        static readonly Vector3 Up = Vector3.up;
        static Vector3 Way(float a) => new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));

        // The battle's schools: 0 fire, 1 water, 2 light, 3 dark, 4 forest, 5 ice.
        public static (Flip kind, FlipInk ink) School(int school) => school switch
        {
            0 => (Flip.Fire, FlipInk.Fire), 1 => (Flip.Water, FlipInk.Water), 2 => (Flip.Light, FlipInk.Glow), 3 => (Flip.Dark, FlipInk.Night), 4 => (Flip.Forest, FlipInk.Wood), _ => (Flip.Ice, FlipInk.Frost)
        };

        // grade 0 a touch, 1 a blow, 2 a heavy one. scale: about the height of a body. way: where the blow goes. angle: the same on the screen, degrees.
        public static void Impact(ToonFlip f, float now, Vector3 at, Vector3 ground, float angle, int grade, float scale, FlipInk ink = FlipInk.Blow, int detail = 2)
        {
            float big = scale * (grade == 0 ? 1.35f : grade == 1 ? 1.85f : 2.35f);                // short and never wider than two bodies: the pets must stay in sight
            f.Play(Flip.Hit, ink, at, big, grade == 0 ? .30f : .36f, now, turn: R(0, 360), hold: grade == 0 ? 0 : grade == 1 ? .025f : .045f, lift: scale * .55f);
            if (grade > 0) f.Play(Flip.Slash, FlipInk.Air, at, big * 1.02f, .36f, now, .015f, angle - 90 + R(-14, 14), mirror: Coin, lift: scale * .50f);
            f.Play(Flip.Ring, FlipInk.Smoke, ground, scale * (grade == 0 ? 1.7f : grade == 1 ? 2.7f : 3.7f), .44f + .06f * grade, now, .02f, R(0, 360), flat: true);
            int n = 3 + grade + Mathf.Min(detail, grade); float a0 = R(0, 6.28f);
            for (int i = 0; i < n; i++)
            {
                var o = Way(a0 + 6.283f * (i + R(-.25f, .25f)) / n);
                f.Play(Flip.Puff, FlipInk.Smoke, ground + o * (.30f * scale) + Up * (.15f * scale), scale * R(.58f, .84f) * (1 + .12f * grade), R(.46f, .62f), now, .02f + R(0, .05f), R(-30, 30), mirror: Coin,
                    drift: o * (scale * R(1.7f, 2.9f)) + Up * (.35f * scale), drag: 4.2f, lift: .1f);
            }
            if (grade == 2) f.Play(Flip.Puff, FlipInk.Smoke, ground + Up * (.42f * scale), scale * 1.9f, .60f, now, .045f, R(-20, 20), mirror: Coin, lift: 0);
        }

        // One element at the point where it strikes; width: metres.
        public static void Element(ToonFlip f, float now, int school, Vector3 ground, float width, float delay = 0, bool ring = true)
        {
            var (kind, ink) = School(school); bool rooted = kind is Flip.Fire or Flip.Water or Flip.Ice; var at = rooted ? ground : ground + Up * (.34f * width);
            f.Play(kind, ink, at, width, kind == Flip.Ice ? .78f : .66f, now, delay, rooted ? 0 : R(0, 360), mirror: Coin, lift: width * .16f);
            if (ring) f.Play(Flip.Ring, ink, ground, width * 1.12f, .52f, now, delay + .03f, R(0, 360), flat: true);
        }

        // A friend's skill over a whole circle: the element large in the middle, smaller ones running outwards, two rings, dust at the rim.
        public static void Field(ToonFlip f, float now, int school, Vector3 ground, float radius, int detail = 2)
        {
            var (kind, ink) = School(school);
            Element(f, now, school, ground, radius * 2.15f, 0, false);
            f.Play(Flip.Ring, ink, ground, radius * 2.35f, .50f, now, 0, R(0, 360), flat: true);
            f.Play(Flip.Ring, FlipInk.Smoke, ground, radius * 2.05f, .60f, now, .10f, R(0, 360), flat: true, alpha: .8f);
            int n = 4 + detail; float a0 = R(0, 6.28f);
            for (int i = 0; i < n; i++)
            {
                var o = Way(a0 + 6.283f * (i + R(-.2f, .2f)) / n); float late = .07f + .035f * i;
                if (kind is Flip.Dark or Flip.Light) f.Play(Flip.Hit, ink, ground + o * (radius * .78f) + Up * R(.3f, .7f), radius * R(.42f, .60f), .40f, now, late, R(0, 360), lift: .2f);
                else Element(f, now, school, ground + o * (radius * .72f), radius * R(.72f, .96f), late, false);
                f.Play(Flip.Puff, FlipInk.Smoke, ground + o * (radius * .86f) + Up * .12f, radius * R(.32f, .46f), .58f, now, late + .03f, R(-30, 30), mirror: Coin, drift: o * 1.5f + Up * .3f, drag: 4, lift: 0);
            }
        }

        // ---- on the islands ------------------------------------------------------------------------------------------------------------
        static float Now => ToonFlip.Now;
        static ToonFlip W => ToonFlip.World;

        // Smoke that jumps out of the ground: something appears, vanishes, lands.
        public static void Poof(Vector3 at, float width, FlipInk ink = FlipInk.Smoke, float delay = 0) => W.Play(Flip.Puff, ink, at + Up * (.22f * width), width, .62f, Now, delay, R(-25, 25), mirror: Coin);

        // Earth or dust thrown up round a tool or a foot.
        public static void Kick(Vector3 at, float width, FlipInk ink, int count = 4)
        {
            float a0 = R(0, 6.28f);
            for (int i = 0; i < count; i++) { var o = Way(a0 + 6.283f * i / count); W.Play(Flip.Puff, ink, at + o * (.16f * width) + Up * (.12f * width), width * R(.38f, .58f), R(.42f, .58f), Now, R(0, .05f), R(-30, 30), mirror: Coin, drift: o * width * R(.9f, 1.6f) + Up * (.5f * width), drag: 4, lift: .05f); }
        }
        // A tool meets wood or stone: a small star on the spot. What flies off is told by Clods.
        public static void Tap(Vector3 at, float width, FlipInk ink) => W.Play(Flip.Hit, ink, at, width, .24f, Now, 0, R(0, 360));
        // Crumbs on their arcs: earth, chips, grit. fall: metres they drop below the spot they came from.
        public static void Clods(Vector3 at, float width, FlipInk ink, float fall = 0, float delay = 0) => W.Play(Flip.Clods, ink, at, width, .64f, Now, delay, mirror: Coin, drift: Vector3.down * (fall / .64f), drag: 0, lift: .12f);
        // Splinters out of a notch, which hangs somewhere above the ground: no dust, they simply drop out of sight.
        public static void Splinters(Vector3 at, float width, float fall = 0) => W.Play(Flip.Chips, FlipInk.Chip, at, width, .62f, Now, .01f, R(-10, 10), mirror: Coin, drift: Vector3.down * (fall / .62f), drag: 0, lift: .20f);
        // Cut grass that leaps up in front of the scythe and rains down.
        public static void Mown(Vector3 at, float width, float delay = 0) => W.Play(Flip.Mown, FlipInk.Leaf, at, width, .72f, Now, delay, R(-5, 5), mirror: Coin, lift: .15f);
        // Leaves shaken loose that rock down again. loose: they are already in the air (a crown was shaken), nothing throws them up.
        public static void Shed(Vector3 at, float width, float fall = 0, FlipInk ink = FlipInk.Leaf, float delay = 0, bool loose = false) =>
            W.Play(Flip.Leafpop, ink, at, width, loose ? .86f : 1.05f, Now, delay, R(-7, 7), mirror: Coin, drift: Vector3.down * fall, drag: 0, from: loose ? 4 : 0);
        // Something good: a few twinkles that answer each other.
        public static void Glint(Vector3 at, float width, FlipInk ink = FlipInk.Glow, float delay = 0) => W.Play(Flip.Glint, ink, at, width, .74f, Now, delay, R(-9, 9), mirror: Coin);
        public static void Splash(Vector3 at, float width, float delay = 0)
        {
            W.Play(Flip.Water, FlipInk.Water, at, width, .56f, Now, delay, mirror: Coin, lift: .08f); W.Play(Flip.Ring, FlipInk.Water, at + Up * .03f, width * .95f, .46f, Now, delay + .02f, R(0, 360), flat: true, alpha: .85f);
        }
        // A ring that runs over the ground.
        public static void Ground(Vector3 at, float width, FlipInk ink, float delay = 0) => W.Play(Flip.Ring, ink, at + Up * .03f, width, .50f, Now, delay, R(0, 360), flat: true);
        // The scythe: an arc that lies flat over the grass, round the one who swings it. at: where the blade meets the grass; way: from the mower to there.
        public static void Sweep(Vector3 at, Vector3 way, float width)
        {
            way.y = 0; way = way.sqrMagnitude > 1e-4f ? way.normalized : Vector3.forward;
            W.Play(Flip.Slash, FlipInk.Air, at - way * (.26f * width), width, .30f, Now, 0, Mathf.Atan2(-way.x, way.z) * Mathf.Rad2Deg, flat: true, mirror: Coin, lift: .06f, alpha: .92f);
        }
        // Light behind somebody who has reason to be proud: the figure stays in front of it.
        // behind: how far past `at` it stands, seen from the lens; less than nothing puts it in front (an opened chest: before its lid).
        public static void Glory(Vector3 at, float width, float behind = .55f)
        {
            var cam = Camera.main; var back = cam ? Vector3.ProjectOnPlane(cam.transform.forward, Up).normalized : Vector3.forward;
            W.Play(Flip.Light, FlipInk.Gold, at + back * behind, width, .85f, Now, .02f, R(-15, 15), lift: 0, alpha: .96f);
        }
        // One small cloud behind a running foot.
        public static void Step(Vector3 at, Vector3 back, float width) => W.Play(Flip.Puff, FlipInk.Smoke, at + Up * (.30f * width), width * R(.85f, 1.2f), .50f, Now, 0, R(-30, 30), mirror: Coin, drift: back * .5f + Up * .22f, drag: 3, lift: .05f, alpha: .9f);
        // 12-24 (Claude): a quiet thank-you. Small hearts rise one after another beside a head and are gone; never one in front of a face, never as large as the
        // pet. (The sheet's burst, one great heart that flies apart, belongs to the battle.) size: how wide a heart is, metres. 建议
        public static void Fond(Vector3 head, float size, int count = 3)
        {
            var cam = Camera.main; var side = cam ? Vector3.ProjectOnPlane(cam.transform.right, Up).normalized : Vector3.right; float first = Coin ? 1 : -1;
            for (int i = 0; i < count; i++)
            {
                float s = first * (i % 2 == 0 ? 1 : -1), z = size * (i % 3 == 0 ? 1 : i % 3 == 1 ? .70f : .84f);
                W.Play(Flip.Hearts, FlipInk.Love, head + side * (s * size * R(.55f, 1.05f)) + Up * (size * R(.1f, .5f)), z * 1.45f, R(1.05f, 1.3f), Now, .19f * i, -s * R(5, 13),
                    drift: Up * (size * R(2.6f, 3.4f)) + side * (s * size * R(.3f, .8f)), drag: 1.5f, lift: .10f, from: 3, to: 4, breathe: true);
            }
        }
    }
}
