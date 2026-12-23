using UnityEngine;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    // 12-13 (QX, battle 2.0): Effect entry points shared by the battle-2.0 rules/view (QX-A) and the effects pass (QX-B).
    internal sealed partial class GaleFx
    {
        // 12-13 (QX, battle 2.0): Allocate one shell on spawn. The lighthouse already has its own independent fog banks. 建议
        internal void ShellShow(Pet foe, int left, int max)
        {
            if (foe == null || !foe.holder || foe.boss) return;
            var state = foe.tail;
            // 12-13 (QX, battle 2.0): Keep the just-lost plate for the short split. A duplicate sync must not restart it. 建议
            int before = state.total == max ? state.left : 0;
            state.total = Mathf.Max(0, max);
            state.left = Mathf.Clamp(left, 0, state.total);
            if (state.left != before)
            {
                state.previousPlates = before;
                if (state.left < before) state.cracked = clock;
            }
            if (state.left == 0)
            {
                if (state.shell) state.shell.enabled = false;
                return;
            }
            if (!state.shell) PrepareShell(foe);
            state.shell.enabled = true;
        }

        // 12-13 (QX, battle 2.0): The actual count is authoritative in ShellShow, in either callback order. 建议
        internal void ShellCrack(Pet foe, int pieces, Vector3 from)
        {
            if (foe == null || !foe.jelly || foe.boss || pieces <= 0) return;
            var at = ShellCentre(foe);
            var away = Vector3.ProjectOnPlane(at - from, Up).normalized;
            if (away.sqrMagnitude < .01f) away = Vector3.right;
            foe.tail.cracked = clock;
            // 12-13 (QX, battle 2.0): Release small directed cloud knots, leaving room for the final burst. 建议
            Fragments(at, away, (2 + Detail) * Mathf.Min(2, pieces), false);
            UI.GameAudio.Layer("Sfx/gale_rock", .31f, ReplaySpeed * 1.38f);
        }

        // 12-13 (QX, battle 2.0): Separate fragments for every target, one shared major cue per replay beat. 建议
        internal void ShellBreak(Pet foe)
        {
            if (foe == null || !foe.jelly || foe.boss) return;
            ShellShow(foe, 0, foe.tail.total);
            var at = ShellCentre(foe);
            // 12-13 (QX, battle 2.0): Keep the key on the projected chest rather than lifting it towards the face. 建议
            comboUntil = Mathf.Max(comboUntil, clock + .75f);
            var chest = foe.Torso;
            var key = chest + (lastEye - chest).normalized * (foe.DisplayHeight * .64f);
            Fragments(at, default, 6 + 2 * Detail, true);
            // The contact already flashes between both bodies. Release the shell at its edges,
            // keeping the face and the recoil visible during the following frames.
            if (!reduced)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var side = right * sign;
                    Emit(Brush.GoldTip, key + side * (.41f * foe.DisplayHeight),
                        side * 1.86f + Up * 1.58f, .34f, .31f, Milk, 9, 2 * sign, delay: .036f);
                }
            }
            Sparks(key, Up, 7 + Detail * 3, .97f, Honey, .37f * foe.DisplayHeight);
            // 12-13 (QX, battle 2.0): A five-frame halo of staggered strokes precedes the double ground wave. 建议
            if (!reduced)
            {
                int count = 8 + 3 * Detail;
                float turn = R(0, Tau);
                for (int i = 0; i < count; i++)
                {
                    float a = turn + (i + R(-.18f, .18f)) * Tau / count;
                    var axis = right * Mathf.Cos(a) + up * Mathf.Sin(a);
                    Emit(Brush.Ray, key, axis, R(.67f, 1.32f), .164f, (i & 1) == 0 ? Honey : Milk,
                        end: foe.DisplayHeight * R(.42f, .56f));
                }
            }
            // 12-23 (Claude): the blow has just drawn its star; the breaking shell adds a glory behind the pet, so that its face is what one sees.
            drawn.Play(Flip.Light, FlipInk.Glow, chest - front * (.70f * foe.DisplayHeight), 2.5f * foe.DisplayHeight, .66f, clock, .05f, R(-15, 15), lift: 0);
            drawn.Play(Flip.Ring, FlipInk.Night, Ground(at), 3.6f, .58f, clock, .07f, R(0, 360), flat: true);
            if (Beat == breakAt) return;
            breakAt = Beat;
            // 12-13 (QX, battle 2.0): Sample the outgoing lens before the new stamp can extend an already finished push. 建议
            PushIn(at);
            stampAt = float.PositiveInfinity;
            Shake(.13f, Up, 0, .29f, at);
            Game.Haptics.Pulse(38, 222, ReplaySpeed, true);
            UI.GameAudio.Layer("Sfx/gale_thump", .48f, .79f * ReplaySpeed);
            UI.GameAudio.Layer("Sfx/gale_light", .62f, 1.16f * ReplaySpeed);
        }

        // 12-13 (QX, battle 2.0): Compress a pink ripple, lift a cream puff and kick a fan of petals towards the rebound. 建议
        internal void Bumper(Vector3 at, Vector3 normal, float speed)
        {
            float k = Mathf.Clamp01(speed / Rules.Gale.MaxLaunch);
            at.y = Mathf.Max(at.y, centre.y + .28f);
            var pink = Color.Lerp(new Color(1, .53f, .68f), Milk, comboHeat * .25f);
            Emit(Brush.Boing, Ground(at), default, 1.11f + .43f * k, .43f, pink);
            drawn.Play(Flip.Hit, FlipInk.Rose, at + Up * .35f, BodyScale * (1.35f + .6f * k), .38f, clock, 0, R(0, 360), lift: .5f);
            drawn.Play(Flip.Ring, FlipInk.Rose, Ground(at), 2.0f + .8f * k, .48f, clock, .02f, R(0, 360), flat: true);
            Sparks(at, normal, 6, .88f + .21f * k, pink);
            for (int i = 0; i < 4; i++) { var o = Radial(R(0, Tau)); drawn.Play(Flip.Puff, FlipInk.Rose, at + o * .3f, R(.5f, .75f), R(.45f, .6f), clock, .015f * i, R(-30, 30), mirror: (i & 1) == 0, drift: (o + normal) * 1.6f + Up * .9f, drag: 4, lift: .1f); }
            int count = 6 + Detail;
            for (int i = 0; i < count; i++)
            {
                var side = Radial(Tau * (i + .24f) / count);
                var v = normal * .92f + Up * R(2.2f, 3.81f) + side * R(2.36f, 3.16f);
                Emit((i & 1) == 0 ? Brush.PinkPetal : Brush.Rose, at + side * .16f, v, R(.34f, .52f),
                    .52f, Milk, 12, R(-7, 7), i * 2.4f, .16f);
                if ((i & 1) == 0) Emit(Brush.GoldTip, at, v * 1.22f, .26f, .39f, Milk, 13, delay: .03f);
            }
            Shake(.04f + .027f * k, normal, .009f, .15f, at);
        }

        // 12-13 (QX, battle 2.0): Swell for three beats, then peel off clouds at different heights and leave tiny glints. 建议
        internal void WispPop(Vector3 at)
        {
            // 12-13 (QX, battle 2.0): Retire the exact wisp from camera protection at this beat. 建议
            ForgetWisp(at);
            var spot = at + Up * Mathf.Max(0, centre.y + .46f - at.y);
            Emit(Brush.WispBud, spot, default, 1.13f, .166f, Milk);
            drawn.Play(Flip.Puff, FlipInk.Smoke, spot, 2.3f, .66f, clock, .11f, R(-25, 25), lift: .4f);
            drawn.Play(Flip.Light, FlipInk.Glow, spot, 1.7f, .55f, clock, .14f, R(-20, 20), lift: .6f);
            int count = Detail == 0 ? 3 : 4;
            for (int i = 0; i < count; i++)
            {
                float a = (i + .34f) * Tau / count;
                var side = right * Mathf.Cos(a) + up * (.55f * Mathf.Sin(a));
                var v = side * 2.12f + Up * .91f + wind * .085f;
                Emit((Brush)((int)Brush.CloudBall + i), spot + side * .19f, v, R(.67f, .89f), .51f,
                    Alpha(Color.white, .90f), 1.6f, i % 2 == 0 ? -2 : 2, a * .24f, .32f, delay: .092f);
                Emit(Brush.GoldTip, spot + side * .31f, v * 1.34f, .31f, .41f, Milk, 2, 1.2f, delay: .115f);
            }
        }

        // 12-13 (QX, battle 2.0): One glint and one short pitched tick, even when several contacts share a frame. 建议
        internal void ComboTick(int combo, Vector3 at)
        {
            comboHeat = Mathf.Clamp01((combo - 1) / 7f);
            if (combo <= 0) return;
            // 12-13 (QX, battle 2.0): A tiny tick must not cut the longer area reserve short. 建议
            if (combo > 1) comboUntil = Mathf.Max(comboUntil, clock + .46f);
            var spot = at + Up * Mathf.Max(.18f, centre.y + .49f - at.y);
            Emit(Brush.Wish, spot, Up * .94f, .16f + .08f * comboHeat, .22f, Milk, spin: 1.8f);
            UI.GameAudio.Layer("Sfx/gale_tick", .16f, ReplaySpeed * (.88f + .057f * Mathf.Min(combo, 12)));
        }

        // 12-13 (QX, battle 2.0): A persistent count follows the displayed tin, including a frozen hit. 建议
        internal void BankGlow(Pet pet, int banks)
        {
            if (pet != null) pet.tail.banks = Mathf.Clamp(banks, 0, 3);
        }

        // 12-13 (QX, battle 2.0): SetPeek runs before the final tin pose. Sample the real hinge once the pose has landed. 建议
        internal void TinPop(Pet pet, bool open)
        {
            if (pet != null && pet.jelly) pet.tail.lidCue = open ? 1 : -1;
        }

        // 12-13 (QX, battle 2.0): Use the public pose supplied with the hook. No hierarchy scans, private tin fields or writes to its transforms.
        static float BowlRadius(Pet pet)
        {
            var tail = pet.tail;
            if (pet.tin == null) return pet.Footprint;
            // 12-13 (QX merge): A swapped tin destroys the old renderers. Measure again when the cached bowl is gone.
            if (pet.surfaces != null && (!tail.measured || !tail.bowl))
            {
                tail.bowl = null; tail.hinge = null; tail.rim = 0;
                foreach (var part in pet.surfaces)
                {
                    if (!part || !(part is MeshRenderer)) continue;
                    string name = part.name;
                    if (name == "Lid") tail.hinge = part.transform;
                    if (name == "Bowl")
                    {
                        tail.bowl = part.transform;
                        tail.rim = part.localBounds.extents.x;
                    }
                }
                tail.measured = true;
            }
            return tail.bowl && tail.rim > 0 ? tail.rim * tail.bowl.TransformVector(Vector3.right).magnitude : pet.Footprint;
        }

        // 12-13 (QX, battle 2.0): Separate the two small jets along the hinge axis. Keep the direct, unequipped hook useful in samples. 建议
        void LidCue(Pet pet, float radius)
        {
            var tail = pet.tail;
            bool opening = tail.lidCue > 0;
            tail.lidCue = 0;
            var feet = tail.bowl ? tail.bowl.position : pet.jelly.position;
            if (!opening) { Shock(feet, radius * 1.44f, Honey, .18f, inner: radius); return; }
            var lid = tail.hinge ? tail.hinge.position : feet + Up * (.56f * pet.DisplayHeight) + alongTurf * (.82f * radius);
            var back = Vector3.ProjectOnPlane(lid - feet, Up).normalized;
            var hingeAxis = Vector3.Cross(Up, back);
            Puffs(lid, Up * .74f + back * .37f, 2, radius * .89f, Milk);
            for (int i = 0; i < 2 + Detail; i++)
            {
                var side = hingeAxis * (i % 2 == 0 ? -1 : 1);
                Emit(Brush.Wish, lid + side * (.24f * radius), side * 1.14f + Up * R(1.25f, 2.31f),
                    R(.18f, .34f), .41f, Milk, 4, 2, delay: i * .026f);
            }
        }

        // 12-13 (QX, battle 2.0): Show the actual relay radius, independently of the pet's own element and pose. 建议
        internal void MateBurst(Pet mate, string element, Vector3 at, float radius)
        {
            int school = element switch
            {
                "fire" => 0, "water" => 1, "light" => 2, "dark" => 3, "grass" => 4, "ice" => 5,
                _ => mate == null ? 2 : School(mate)
            };
            // 12-13 (QX, battle 2.0): Hold the relay budget until the last falling glints and fading imprint retire. 建议
            comboUntil = Mathf.Max(comboUntil, clock + .78f);
            Relay(school, at, Mathf.Max(.01f, radius));
        }
    }
}
