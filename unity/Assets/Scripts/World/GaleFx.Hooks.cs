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
            state.total = Mathf.Max(0, max);
            state.left = Mathf.Clamp(left, 0, state.total);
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
            Fragments(at, away, (2 + Detail) * Mathf.Min(3, pieces), false);
            UI.GameAudio.Layer("Sfx/gale_rock", .31f, ReplaySpeed * 1.38f);
        }

        // 12-13 (QX, battle 2.0): Separate fragments for every target, one shared major cue per replay beat. 建议
        internal void ShellBreak(Pet foe)
        {
            if (foe == null || !foe.jelly || foe.boss) return;
            ShellShow(foe, 0, foe.tail.total);
            var at = ShellCentre(foe);
            comboUntil = clock + .65f;
            Fragments(at, default, 9 + 4 * Detail, true);
            Flash(at + front * (.59f * foe.DisplayHeight), 1.44f, 1);
            Sparks(at, Up, 8 + Detail * 3, 1.21f, Honey);
            Shock(at, 2.18f, Honey, .44f);
            Shock(at, 1.70f, Lilac, .42f, .064f);
            if (Beat == breakAt) return;
            breakAt = Beat;
            Shake(.17f, Up, .036f, .29f, at);
            Game.Haptics.Pulse(38, 222, ReplaySpeed, true);
            UI.GameAudio.Layer("Sfx/gale_thump", .48f, .79f * ReplaySpeed);
            UI.GameAudio.Layer("Sfx/gale_light", .62f, 1.16f * ReplaySpeed);
            DrawBreak();
        }

        // 12-13 (QX, battle 2.0): Bias spore spray towards the outgoing bounce. 建议
        internal void Bumper(Vector3 at, Vector3 normal, float speed)
        {
            float k = Mathf.Clamp01(speed / Rules.Gale.MaxLaunch);
            at.y = Mathf.Max(at.y, centre.y + .19f);
            var peach = Color.Lerp(new Color(1, .69f, .54f), Milk, comboHeat * .36f);
            Shock(at, .72f + .51f * k, peach, .29f);
            Sparks(at, normal, 6, .71f + .21f * k, peach);
            Puffs(at, normal * .72f, 2, .43f, Milk);
            for (int i = 0; i <= Detail; i++)
                Emit(Brush.Rose, at, normal * 1.2f + Up * R(1.7f, 3.2f) + Radial(Tau * i / 3), .24f, .46f, Milk, 11, R(-6, 6));
            Shake(.04f + .027f * k, normal, .009f, .15f, at);
        }

        // 12-13 (QX, battle 2.0): Lilac breath unravels quietly so a small pickup cannot be mistaken for BREAK. 建议
        internal void WispPop(Vector3 at)
        {
            var spot = at + Up * Mathf.Max(0, centre.y + .36f - at.y);
            Puffs(spot, wind * .19f, 2, .64f, new Color(.79f, .75f, 1, .81f));
            Emit(Brush.Swirl, spot, Up * .76f, .58f, .38f, Lilac, spin: 3);
            Emit(Brush.Twinkle, spot, Up * 1.4f, .27f, .28f, Milk);
        }

        // 12-13 (QX, battle 2.0): One glint and one short pitched tick, even when several contacts share a frame. 建议
        internal void ComboTick(int combo, Vector3 at)
        {
            comboHeat = Mathf.Clamp01((combo - 1) / 7f);
            if (combo <= 0) return;
            if (combo > 1) comboUntil = clock + .46f;
            var spot = at + Up * Mathf.Max(.18f, centre.y + .49f - at.y);
            Emit(Brush.Wish, spot, Up * .94f, .16f + .08f * comboHeat, .22f, Milk, spin: 1.8f);
            UI.GameAudio.Layer("Sfx/gale_tick", .16f, ReplaySpeed * (.88f + .057f * Mathf.Min(combo, 12)));
        }

        // 12-13 (QX, battle 2.0): A persistent count follows the displayed tin, including a frozen hit. 建议
        internal void BankGlow(Pet pet, int banks)
        {
            if (pet != null) pet.tail.banks = Mathf.Clamp(banks, 0, 3);
        }

        // 12-13 (QX, battle 2.0): Let the lid clear the pet's face. Closing produces only a little pressure ring. 建议
        internal void TinPop(Pet pet, bool open)
        {
            if (pet == null || !pet.jelly) return;
            if (!open) { Shock(pet.jelly.position, .81f, Honey, .18f); return; }
            var lid = pet.jelly.position + Up * (.56f * pet.DisplayHeight);
            Puffs(lid, Up * .42f, 2, .48f, Milk);
            for (int i = 0; i < 2 + Detail; i++)
            {
                var side = right * ((i % 2 == 0 ? -1 : 1) * pet.Footprint);
                Emit(Brush.Wish, lid + side, side + Up * R(1.25f, 2.31f), R(.18f, .34f), .41f, Milk, 4, 2, delay: i * .026f);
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
            comboUntil = clock + .58f;
            var spot = at + Up * Mathf.Max(0, centre.y + .35f - at.y);
            ElementBurst(school, spot, Mathf.Max(.01f, radius), true);
        }
    }
}
