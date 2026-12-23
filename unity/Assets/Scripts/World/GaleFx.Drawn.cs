// 2026-12-23 (Claude, owner: "特别敷衍的……战斗特效"): the battle's drawn effects. Until now every blow was some dozens of flecks that together were
// allowed 9.6 % of the screen (GaleBrush.ScreenLimit), so nothing ever read as a hit. The main shapes are now sixteen-frame drawings (ToonFlip,
// ToonFx, tools/vfx) on the arena's own clock; the old flecks stay as seasoning.
using UnityEngine;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        const float BodyScale = 1.12f;      // metres: what ToonFx calls the height of a body, a little under a pet's so the star leaves room for the faces
        ToonFlip drawn;
        void PrepareDrawn(Transform root)
        {
            drawn = new ToonFlip(root);
            for (int k = 0; k <= (int)Flip.Hit; k++) drawn.Prewarm((Flip)k);
        }
        // A little ball of fog that has dozed off on the lawn (tools/vfx/bursts.py, wisp). Tins that brush past shoo it away.
        internal int Sprite(Vector3 ground, float size) => drawn.Play(Flip.Wisp, FlipInk.Mist, ground + Up * (.40f * size), size, 1.9f, clock - R(0, 1.9f), loop: true, mirror: R(0, 1) < .5f, lift: .05f);
        internal void Dismiss(int sprite) => drawn.Stop(sprite);

        float ScreenAngle(Vector3 way) => Mathf.Atan2(Vector3.Dot(way, up), Vector3.Dot(way, right)) * Mathf.Rad2Deg;
        static FlipInk StarInk(Pet hitter) => hitter == null ? FlipInk.Blow : hitter.boss ? FlipInk.Night : School(hitter) switch
        {
            0 => FlipInk.Blow, 1 => FlipInk.Water, 2 => FlipInk.Glow, 3 => FlipInk.Night, 4 => FlipInk.Wood, _ => FlipInk.Frost
        };

        // A pull gathers light at the chest: small at first, close and quick when the pull is full.
        void Charge(Pet pet)
        {
            var tail = pet.tail;
            var behind = pet.Torso - front * (.62f * pet.DisplayHeight);                  // the strokes frame the pet, its face and the tin stay free
            if (!drawn.Alive(tail.charge)) tail.charge = drawn.Play(Flip.Charge, StarInk(pet), behind, 1, .62f, clock, loop: true, lift: 0);
            float k = Mathf.Clamp01(pet.charging ? 1 : pet.pull);
            drawn.Move(tail.charge, behind, pet.DisplayHeight * Mathf.Lerp(1.3f, 2.25f, k), Mathf.Clamp01(k * 4));
        }
        void Uncharge(Pet pet) { if (pet.tail.charge != 0) { drawn.Stop(pet.tail.charge); pet.tail.charge = 0; } }

        // The one that is let go kicks off from the ground.
        void Kickoff(Vector3 feet, Vector3 forward, float power, bool rail)
        {
            float s = BodyScale * (.72f + .40f * power);
            drawn.Play(Flip.Ring, rail ? FlipInk.Air : FlipInk.Smoke, feet, 2.5f * s, .42f, clock, 0, R(0, 360), flat: true);
            for (int i = 0; i < 3 + Mathf.Min(1, Detail); i++)
            {
                float a = R(-.75f, .75f); var back = Quaternion.AngleAxis(a * Mathf.Rad2Deg, Up) * -forward;
                drawn.Play(Flip.Puff, FlipInk.Smoke, feet + back * (.25f * s) + Up * (.15f * s), s * R(.78f, 1.12f), R(.46f, .62f), clock, .02f * i, R(-30, 30), mirror: (i & 1) == 0,
                    drift: back * (s * R(1.8f, 3.4f) * (.5f + .6f * power)) + Up * R(.2f, .7f), drag: 4, lift: .08f);
            }
        }
        // The stones of the rim, or a tin that skims the turf.
        void Tap(Vector3 at, Vector3 ground, Vector3 normal, float hard)
        {
            drawn.Play(Flip.Hit, FlipInk.Glow, at, BodyScale * (.85f + .55f * hard), .32f, clock, 0, R(0, 360), lift: .3f);
            for (int i = 0; i < 2 + Mathf.Min(1, Detail); i++)
            {
                var o = Quaternion.AngleAxis(R(-55, 55), Up) * normal;
                drawn.Play(Flip.Puff, FlipInk.Smoke, ground + Up * .16f, BodyScale * R(.40f, .58f), R(.40f, .55f), clock, .02f * i, R(-30, 30), mirror: (i & 1) == 0, drift: o * R(1.2f, 2.2f) + Up * .4f, drag: 4, lift: .08f);
            }
        }
    }
}
