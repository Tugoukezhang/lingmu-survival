// 12-12 (QT, precision round): Short, visual-only responses. Call from the successful contact beat, never from the button press.
// 12-23 (Claude, owner: "特别敷衍的场景特效"): every contact now leads with a drawn effect (ToonFx: sixteen frames of cel animation); the marks of this file are its loose chips and drops.
using UnityEngine;
using Cell = Lingmu.World.AmbientFxPool.Cell;

namespace Lingmu.World
{
    // 12-12 (QT, precision round): Submit after weather, before screenshot coroutines. One fixed batch per active scene. 建议
    [DefaultExecutionOrder(280), DisallowMultipleComponent]
    public sealed class GameplayFx : MonoBehaviour
    {
        // 12-12 (QT, merge): the mobile counts on low and mid phones (World.DeviceTier, F6); high phones and PC get the full counts. 建议
        internal static bool Mobile => DeviceTier.Current != DeviceTier.Level.High;
        public enum Fishing { Cast, Bite, Catch }
        const float Tau = 2 * Mathf.PI;
        static readonly Color Honey = new(1, .82f, .46f), WaterTint = new(.80f, .95f, 1), Soil = new(.72f, .48f, .30f);
        internal static Texture2D Atlas => Resources.Load<Texture2D>("Textures/Fx/GameplayFx");

        // 12-12 (QT, precision round): Durations include the emission delay. A dense live prefix avoids particle objects and callback allocations.
        struct Mark
        {
            public Cell cell;
            public Vector3 from, travel;
            public float age, life, size, lift, roll, spin, pourHit;
            public Color tint;
            public bool flat;
        }
        readonly Mark[] marks = new Mark[AmbientFxPool.Capacity];
        AmbientFxPool batch;
        static GameplayFx current;
        int count;
        Player.PlayerMover pourer;
        Vector3 lastStep;
        float nextStep;

        // 12-12 (QT, precision round): Local cosmetic sequence never advances gameplay or environment random state. 建议
        uint seed = 531;
        float Next() { seed = unchecked(seed * 1664525u + 1013904223u); return (seed >> 8) / 16777216f; }
        static Vector3 Around(float a) => new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
        static Vector3 Horizontal(Vector3 v) { v.y = 0; return v.sqrMagnitude > .000001f ? v.normalized : Vector3.forward; }

        // 12-12 (QT, precision round): The session owns the renderer. World coordinates include elevated piers and the indoor tea room. 建议
        internal static GameplayFx Get()
        {
            var game = Game.GameSession.I;
            if (!game) return null;
            if (current && current.gameObject == game.gameObject) return current;
            var shader = Resources.Load<Shader>("Shaders/LingmuAmbientFx");
            var atlas = Atlas;
            if (!shader || !shader.isSupported || !atlas) return null;
            current = game.gameObject.AddComponent<GameplayFx>();
            current.batch = new AmbientFxPool(game.transform, shader, atlas, new Bounds(Vector3.zero, Vector3.one * 512), true);
            return current;
        }

        // 12-12 (QT, precision round): All particles of a trigger, including delayed splashes, finish within six tenths of a second. 建议
        void Put(Cell cell, Vector3 at, Vector3 travel, float lift, float size, float life, Color tint,
            float delay = 0, float spin = 0, bool flat = false, float pourHit = 0)
        {
            if (count == marks.Length) return;
            marks[count++] = new Mark { cell = cell, from = at, travel = travel, lift = lift, size = size,
                life = Mathf.Min(life, .60f - delay), age = -delay, tint = tint, flat = flat, pourHit = pourHit,
                roll = spin == 0 ? 0 : (Next() - .5f) * 1.4f, spin = spin };
        }

        // 12-12 (QT, precision round): Scatter away from the cut with a low returning arc. Soil reuses the rock's facets with an earth wash. 建议
        void Chips(Cell cell, Vector3 at, Vector3 dir, int n, float radius, float high, float size, Color tint)
        {
            var axis = Horizontal(dir);
            var side = Vector3.Cross(Vector3.up, axis);
            for (int i = 0; i < n; ++i)
            {
                float u = Next(), v = Next();
                Vector3 d = (axis * (.16f + .66f * u) + side * (2 * v - 1)) * radius;
                d.y = -high * .34f;
                var paint = Color.Lerp(tint, tint * .71f, Next()); paint.a = tint.a;
                Put(cell, at, d, high * (.48f + .52f * v), size * (.68f + .44f * u), .29f + .16f * u,
                    paint, Next() * .045f, (Next() - .5f) * 8);
            }
        }

        // 12-12 (QT, precision round): A softer, later silhouette stays close to the contact instead of chasing the chips. 建议
        void Puff(Vector3 at, Vector3 drift, float size, Color tint)
        {
            tint.a = .48f;
            Put(Cell.Dust, at, drift + Vector3.up * size * .37f, 0, size, .38f, tint, .018f, .45f);
        }

        // A short bright cut at the tool tip leads the slower chips and dust.
        void ToolContact(Vector3 at, Vector3 dir, Color light)
        {
            var side = Vector3.Cross(Vector3.up, Horizontal(dir));
            Put(Cell.Star, at, Vector3.up * .045f, 0, .39f, .19f, light, spin: .48f);
            if (DeviceTier.ReduceParticles) return;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var drift = side * (sign * .31f) + Vector3.up * (sign > 0 ? .12f : .21f);
                Put(Cell.Star, at + drift * .22f, drift, .07f, .173f, .25f, light, .038f, sign * .85f);
            }
        }

        // Keep the centre clear for the expression. Lift the two sides on different beats.
        internal static void PetJoy(Vector3 at, float height, string element)
        {
            var f = Get(); if (!f) return;
            var camera = Camera.main;
            var right = camera ? Horizontal(camera.transform.right) : Vector3.right;
            var tint = Color.Lerp(UI.UiKit.ElementColor(element), Color.white, .28f);
            var brush = element switch { "水" => Cell.Drop, "森" => Cell.Sprig, _ => Cell.Star };
            f.Ring(at, height * 1.66f, .42f, new Color(tint.r, tint.g, tint.b, .36f));
            ToonFx.Fond(at + Vector3.up * (height * 1.04f), Mathf.Clamp(height * .28f, .10f, .22f), DeviceTier.ReduceParticles ? 2 : 3);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var side = right * (sign * height);
                var origin = at + side * .49f + Vector3.up * (.33f * height);
                float delay = sign < 0 ? .015f : .132f;
                var rise = side * (sign < 0 ? .42f : .31f) + Vector3.up * ((sign < 0 ? .60f : .76f) * height);
                float life = sign < 0 ? .54f : .46f;
                f.Put(brush, origin, rise, .10f, height * .29f, life, tint, delay, sign * .96f);
                if (!DeviceTier.ReduceParticles)
                {
                    f.Put(Cell.Haze, origin, rise, .10f, height * .46f, life, new Color(tint.r, tint.g, tint.b, .26f), delay);
                    f.Put(Cell.Star, origin + side * .19f, rise * .62f, .05f, height * .17f, .32f, Honey, delay + .12f);
                }
            }
        }

        // 12-23 (Claude): what a tool does is told by what flies off: chips from wood, grit from stone, leaves from the crown (tools/vfx: clods, leafpop,
        // glint). The stars stay small; the big ones belong to the battle.
        public static void Chop(Vector3 at, Vector3 dir)
        {
            var f = Get(); if (!f) return;
            var cut = at + Horizontal(dir) * .06f;
            ToonFx.Tap(cut, .50f, FlipInk.Glow); ToonFx.Splinters(cut, 1.05f, .18f);
            ToonFx.Shed(at + Vector3.up * 1.10f, 1.45f, .55f, FlipInk.Leaf, .06f, true); if (!Mobile) ToonFx.Shed(at + Vector3.up * 1.45f + Horizontal(dir) * .35f, 1.15f, .70f, FlipInk.Wood, .16f, true);
            f.Puff(at, Horizontal(dir) * .10f, .48f, new Color(.88f, .65f, .42f));
        }

        // 12-12 (QT, precision round): Only crystal receives one cool glint. Ordinary rock is read by facet, weight and grey dust. 建议
        public static void Mine(Vector3 at, Vector3 dir, bool crystal = false)
        {
            var f = Get(); if (!f) return;
            ToonFx.Tap(at, crystal ? .70f : .56f, crystal ? FlipInk.Frost : FlipInk.Glow); ToonFx.Clods(at, .98f, crystal ? FlipInk.Frost : FlipInk.Stone, .26f, .01f);
            if (crystal) ToonFlip.World.Play(Flip.Ice, FlipInk.Frost, at - Vector3.up * .05f, .95f, .62f, ToonFlip.Now, .03f);
            f.Puff(at, Horizontal(dir) * .14f, .52f, new Color(.71f, .74f, .78f));
        }

        // 12-12 (QT, precision round): The scythe sends narrow blades across the contact, below the hands. 建议
        public static void Cut(Vector3 at, Vector3 dir)
        {
            var f = Get(); if (!f) return;
            ToonFx.Sweep(at + Vector3.up * .10f, dir, 1.75f); ToonFx.Mown(at, 1.15f, .03f); ToonFx.Mown(at + Vector3.Cross(Vector3.up, Horizontal(dir)) * .22f, .80f, .09f);
            f.Chips(Cell.Blade, at, dir, Mobile ? 6 : 10, .70f, .33f, .17f, Color.white);
        }

        // 12-12 (QT, precision round): The existing ItemGained drop supplies the actual crop pop. Do not generate a second reward icon. 建议
        public static void Harvest(Vector3 at)
        {
            var f = Get(); if (!f) return;
            ToonFx.Clods(at, .74f, FlipInk.Soil); ToonFx.Shed(at + Vector3.up * .32f, .85f, .05f, FlipInk.Leaf, .03f); ToonFx.Glint(at + Vector3.up * .60f, .62f, FlipInk.Gold, .12f);
            f.Ring(at, 1.04f, .36f, Honey);
            int n = Mobile ? 4 : 7;
            for (int i = 0; i < n; ++i)
            {
                var d = Around(Tau * i / n);
                f.Put(Cell.Star, at + d * .14f + Vector3.up * .12f, d * .33f + Vector3.up * .31f,
                    .06f, .17f, .38f, Honey, i * .018f);
            }
        }

        // 12-12 (QT, precision round): Keep the dirt under the hoe head. No glint on plain soil. 建议
        public static void Hoe(Vector3 at, Vector3 dir)
        {
            var f = Get(); if (!f) return;
            ToonFx.Clods(at, 1.0f, FlipInk.Soil);
            f.Chips(Cell.Rock, at, dir, Mobile ? 3 : 5, .37f, .25f, .13f, Soil);
        }

        // 12-13 (QV, review round 11): Impact supplies the can tip and plot centre at +.025 m. Meet the central furrow above it. 建议
        public static void Water(Vector3 from, Vector3 at)
        {
            var f = Get(); if (!f) return;
            var hero = Game.GameSession.I.player;
            if (!f.pourer && hero) f.pourer = hero.GetComponent<Player.PlayerMover>();
            var soil = at + Vector3.up * .030f;
            const float flight = .24f, life = .39f;
            // The rose casts a small fan from one tip. Keep the first drop and contact wash on the same frame.
            int n = Mobile ? 8 : 11;
            for (int i = 0; i < n; ++i)
            {
                float delay = .19f * i / (n - 1);
                var spread = Around(i * 2.4f) * (i == 0 ? 0 : .035f + .078f * f.Next());
                float hit = (flight + (i == 0 ? 0 : .032f * (f.Next() - .5f))) / life;
                float lift = Mathf.Clamp((from.y - soil.y) * .22f, 0, .16f) / (hit * hit);
                var travel = (soil + spread - from) / hit - Vector3.up * (4 * lift * (1 - hit));
                float size = .031f + .023f * f.Next();
                var tint = i % 3 == 1 ? new Color(.97f, 1, 1, .67f) : new Color(.72f, .94f, 1, .56f);
                f.Put(Cell.Drop, from, travel, lift, size, life, tint, delay, pourHit: hit);
            }
            // 12-13 (QV, review round 11): Keep the wash above the ridges and inside one plot. Use the drop's painted glint and a single splash spark. 建议
            f.Put(Cell.Haze, soil + Vector3.up * .024f, Vector3.zero, 0, .49f, .35f,
                new Color(.014f, .009f, .006f, .29f), flight, flat: true);
            ToonFx.Splash(soil, .38f, flight); ToonFx.Splash(soil + Around(2.1f) * .15f, .26f, flight + .09f);
            for (int i = 0; i < (Mobile ? 3 : 5); ++i)
                f.Put(Cell.Drop, soil, Around(i * 2.4f) * (.10f + .07f * f.Next()), .07f + .06f * f.Next(),
                    .044f + .014f * (i % 3), .23f, new Color(.81f, .97f, 1, .54f), flight + i * .022f);
            f.Put(Cell.Star, soil, Vector3.up * .07f, .05f, .063f, .14f, new Color(1, 1, 1, .60f), flight);
        }

        // 12-12 (QT, precision round): Each neighbouring plot gets one contact. A wide pour still has a single spout and at most 23 marks. 建议
        public static void RowImpact(Vector3 at, string kind)
        {
            var f = Get(); if (!f) return;
            if (kind == "water") ToonFx.Splash(at, .34f);
            else if (kind == "dirt") ToonFx.Clods(at, .66f, FlipInk.Soil);
            else if (kind == "leaf") ToonFx.Mown(at + Vector3.up * .06f, .62f);
        }

        // 12-12 (QT, precision round): Project a thin broken ring just above the receiving plane. 建议
        void Ring(Vector3 at, float width, float life, Color tint, float delay = 0) =>
            Put(Cell.Ripple, at + Vector3.up * .022f, Vector3.zero, 0, width, life, tint, delay, flat: true);

        // 12-12 (QT, precision round): Vary crown height independently of radius so the drops do not form a mechanical fan. 建议
        void Spray(Vector3 at, int n, float width, float height, float delay = 0)
        {
            for (int i = 0; i < n; ++i)
                Put(Cell.Drop, at, Around(i * 2.4f) * (width * (.53f + Next() * .47f)),
                    height * (.55f + Next() * .45f), .08f + .075f * Next(), .29f + .11f * Next(), Color.white, delay + .05f * Next());
        }

        // 12-12 (QT, precision round): Cast reads as rings alone. Bite and catch have distinct spray heights. Pond contact is still owned by E3. 建议
        public static void Splash(Vector3 at, Fishing phase = Fishing.Cast)
        {
            var f = Get(); if (!f) return;
            bool caught = phase == Fishing.Catch;
            ToonFx.Splash(at, caught ? 1.75f : phase == Fishing.Bite ? .78f : .58f); if (caught) ToonFx.Splash(at + Vector3.up * .05f, 1.05f, .10f);
            f.Ring(at, caught ? 1.26f : .78f, .46f, WaterTint);
            f.Ring(at, caught ? .92f : .54f, .39f, WaterTint, .10f);
            if (caught) f.Spray(at, Mobile ? 8 : 13, .54f, .57f);
            else if (phase == Fishing.Bite) f.Spray(at, Mobile ? 4 : 6, .24f, .24f);
        }

        // 12-12 (QT, precision round): Direct pickup and ordinary item drops share the same pooled bag flight.
        public static WorldDrop Pickup(Vector3 from, RectTransform toUI, Sprite item = null) =>
            WorldDrop.Spawn(item ? item : UI.UiKit.Kit("hud_bag"), from, from, null, 0, null, toUI);

        // 12-12 (QT, precision round): A low matte oval and rising motes retain the chest silhouette, with no extra scene light. 建议
        public static void Chest(Vector3 at)
        {
            var f = Get(); if (!f) return;
            f.Put(Cell.Haze, at + Vector3.up * .028f, Vector3.zero, 0, 1.46f, .55f, new Color(1, .68f, .31f, .46f), flat: true);
            ToonFx.Glory(at + Vector3.up * .78f, 1.70f, -.40f); ToonFx.Glint(at + Vector3.up * .92f, .72f, FlipInk.Gold, .10f); ToonFx.Ground(at, 1.7f, FlipInk.Gold); ToonFx.Kick(at, .62f, FlipInk.Smoke, 3);
            f.Burst(at + Vector3.up * .35f, true);
        }

        // 12-12 (QT, precision round): Friends, quests and level-ups share a warm shoulder-height accent. 建议
        public static void Celebrate(Vector3 at)
        {
            var f = Get(); if (!f) return;
            // The lens of a talk stands at the traveller's shoulder: there the great light would fill the picture. A few twinkles say the same.
            var eye = Camera.main; if (eye && (eye.transform.position - at).sqrMagnitude < 3.6f * 3.6f) { ToonFx.Glint(at + Vector3.up * 1.05f, .55f, FlipInk.Gold); return; }
            ToonFx.Glory(at + Vector3.up * .66f, 2.3f); ToonFx.Ground(at, 2.0f, FlipInk.Glow);
            f.Burst(at + Vector3.up * .72f, false);
        }

        // 12-12 (QT, precision round): Modal rewards belong above the panel. Reuse a bag-flight burst at the portrait.
        public static void Celebrate(RectTransform portrait) => WorldDrop.Celebrate(portrait);

        // 12-12 (QT, precision round): Stagger bright accents among smaller round flecks. Avoid a full-screen flash. 建议
        void Burst(Vector3 at, bool chest)
        {
            int n = Mobile ? 8 : 14;
            for (int i = 0; i < n; ++i)
            {
                var d = Around(i * 2.4f);
                bool star = i % 3 == 0;
                Put(star ? Cell.Star : Cell.Haze, at + d * .15f, d * (chest ? .30f : .57f) + Vector3.up * (.24f + Next() * .58f),
                    chest ? .06f : .19f, star ? .20f : .075f, .43f + Next() * .08f, Honey, Next() * .08f);
            }
        }

        // 12-12 (QT, precision round): Distance and time gate repeated running calls. A landing is a separate one-shot radial puff. 建议
        public static void Dust(Vector3 at, Vector3 dir, bool landing = false)
        {
            var f = Get(); if (!f) return;
            var game = Game.GameSession.I;
            if (game.indoor || !game.Area) return;
            if (!landing)
            {
                if (Time.time < f.nextStep || (at - f.lastStep).sqrMagnitude < .36f || game.Area.Ground(at) != "dirt") return;
                f.lastStep = at; f.nextStep = Time.time + .12f;
                var back = -Horizontal(dir);
                ToonFx.Step(at + back * .12f, back, .34f);
                return;
            }
            int n = Mobile ? 3 : 5;
            ToonFx.Ground(at, 1.5f, FlipInk.Smoke); ToonFx.Kick(at, .80f, FlipInk.Smoke, n);
        }

        // 12-12 (QT, precision round): Evaluate by age so a slow frame cannot emit late particles. Swap-remove expired slots in place. 建议
        void Update()
        {
            if (count == 0) return;
            for (int i = count - 1; i >= 0; --i)
            {
                ref Mark m = ref marks[i];
                m.age += Time.deltaTime;
                if (m.age < 0) continue;
                if (m.age >= m.life) { marks[i] = marks[--count]; continue; }
                // Sample the moving rose only when a drop leaves it. Preserve its landing point and instant.
                if (m.pourHit > 0)
                {
                    if (pourer && pourer.HeldTool == "tool_can" && pourer.TryWorkingTip(out var tip)
                        && (tip - m.from).sqrMagnitude < .04f)
                    {
                        m.travel += (m.from - tip) / m.pourHit;
                        m.from = tip;
                    }
                    m.pourHit = 0;
                }
                float t = m.age / m.life, arch = 4 * t * (1 - t);
                var p = m.from + m.travel * t + Vector3.up * (m.lift * arch);
                float size = m.size, width = 1, height = 1;
                var c = m.tint;
                c.a *= 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.42f, 1, t));
                if (m.flat || m.cell == Cell.Dust) size *= .28f + .72f * t * (2 - t);
                else if (m.cell == Cell.Star || m.cell == Cell.Haze) size *= .37f + .63f * arch;
                else if (m.cell == Cell.Sprig) width = .35f + .65f * Mathf.Abs(Mathf.Cos(5 * t));
                else if (m.cell == Cell.Drop) height = 1 + .45f * Mathf.Abs(1 - 2 * t);
                if (m.cell == Cell.Dust) { width = 1.22f; height = 1.08f; }
                if (m.flat) batch.Plane(m.cell, p, Vector3.right * size, Vector3.forward * size, c);
                else batch.Card(m.cell, p, size * width, size * height, c, m.roll + m.spin * t);
            }
            batch.Flush();
        }

        // 12-12 (QT, precision round): The scene owns the buffers. Clear the static reference with domain reload disabled.
        void OnDestroy()
        {
            if (current == this) current = null;
            batch?.Release();
        }
    }
}
