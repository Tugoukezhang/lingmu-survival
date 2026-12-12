// 12-12 (QR, review round 9): One method per replay beat. All coordinates are visual, including the clipped hop toward a new friend. 建议
using Lingmu.Rules;
using UnityEngine;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        // 12-12 (QR, review round 9): Gather three small spirals, then pull the outer flecks inward along the winding path. 建议
        void Gather(Pet pet)
        {
            float k = pet.pull;
            var feet = Ground(pet.jelly.position);
            // 12-12 (QS, review round 10): Keep three curls and one follower each so the guide has room. 建议
            for (int i = 0; i < 6; i++)
            {
                float u = Mathf.Repeat(i / 6f + clock * .84f, 1);
                var dir = Radial(i * Tau / 3 + u * 3.7f);
                var at = feet + dir * (1.33f - .62f * u - .13f * k) + Up * (.12f + u * .38f);
                var tint = Alpha(Milk, (.45f + .54f * k) * Mathf.Sin(u * Mathf.PI));
                // 12-12 (QS, review round 10): Alternate the broad and fine marks around the pull. 建议
                bool curl = i % 2 == 0;
                Card(curl ? Brush.Curl : Brush.Streak, at, (.48f + .36f * k) * (curl ? 1 : .26f), tint, u * 3);
            }
            float size = 2.6f - .53f * k;
            var axis = Radial(clock * 2.8f) * size;
            paint.Stamp(Brush.Halo, feet, axis, Vector3.Cross(axis, Up), Alpha(Milk, .52f + .46f * k));
        }

        // 12-12 (QS, review round 10): Let the cream kick lead five curls, without a second outline around the power ring. 建议
        internal void Launch(Pet p, Vector3 forward)
        {
            var feet = Ground(p.jelly.position);
            var tint = Color.Lerp(Milk, Tint(p), .22f);
            for (int i = 0; i < 5; i++)
            {
                var dir = Radial(i * Tau / 5);
                Emit(Brush.Curl, feet + dir * .49f, dir * R(1.8f, 2.8f) + Up * R(.9f, 1.75f),
                    .52f, R(.36f, .49f), tint, .8f, R(1.5f, 3), i, .76f, delay: .065f);
                Emit(Brush.Puff, feet + dir * .35f, dir * 1.57f + Up * .55f, .36f, .33f, Alpha(Milk, .86f), end: .61f);
                Emit(i % 3 == 0 ? Brush.Petal : Brush.Leaf, feet + dir * .6f,
                    dir * 2.1f + Up * R(1.6f, 2.8f), .29f, .7f, Color.white, 7, R(-8, 8), delay: .09f);
            }
            for (int i = 0; i < 4; i++)
                Emit(Brush.Puff, feet - forward * .38f, -forward * R(1, 3.6f) + Up * R(.5f, 1.6f) + Radial(i) * .87f,
                    .33f, .41f, Alpha(Milk, .85f), 2, end: .69f);
            Shake(.035f, .14f);
        }

        // 12-12 (QR, review round 9): Bank on the reported surface normal. Place the six-point accent high enough to clear a moss cap. 建议
        internal void Bank(Vector3 at, Vector3 normal, float hard)
        {
            var spot = Ground(at) + Up * .55f + front * .22f;
            // 12-12 (QS, review round 10): Bank with a single short star, followed by crumbs and a soft ground wave. 建议
            Ring(at, Alpha(Milk, .69f), 1.15f + .9f * hard, .36f, .09f);
            Emit(Brush.Burst, spot, Up * .3f, .71f + .56f * hard, FlashTime, Color.white, spin: 1);
            Scatter(Brush.Puff, Ground(at), 4, .42f, 1.25f, Alpha(Milk, .82f), .07f);
            for (int i = 0; i < 4; i++)
                Emit(i % 2 == 0 ? Brush.Pebble : Brush.Star, spot,
                    normal * (1 + hard) + Radial(i * 2.4f) * 1.45f + Up * R(1, 2.4f),
                    R(.14f, .26f), .62f, Milk, 9, R(-8, 8), delay: .09f);
            Shake(.015f + .03f * hard, .12f);
        }

        // 12-12 (QR, review round 9): Keep a readable silhouette on the very first frame of hit-stop, then open a fan around the visible pair. 建议
        readonly (Pet hitter, Pet target, bool mine, float hard)[] bonks = new (Pet, Pet, bool, float)[9];
        int pending;
        internal void Bonk(Pet hitter, Pet target, bool mine, float hard)
        {
            if (pending < bonks.Length) bonks[pending++] = (hitter, target, mine, hard);
            Shake(.026f + .049f * hard, .19f);
            Stop();
        }

        // 12-12 (QR, review round 9): The core and the hearts start at the same visible gap, even when the two bodies are separated for legibility. 建议
        void Burst(Camera cam, Pet hitter, Pet target, bool mine, float hard)
        {
            var at = (hitter.jelly.position + target.jelly.position) * .5f;
            var flash = GaleArena.Contact(cam, hitter, target, 0);
            // 12-12 (QS, review round 10): One contact core, then eight flecks and one ground ripple. Keep the lower fan above the turf. 建议
            Emit(Brush.Flash, flash, default, .85f + .52f * hard, FlashTime, Milk, spin: 1.2f, end: 1.52f);
            Ring(at, Alpha(mine ? Honey : Tint(hitter), .78f), 2.68f + .55f * hard, .42f, .07f);
            for (int i = 0; i < 8; i++)
            {
                float a = (i + .5f) * Tau / 8;
                var dir = right * Mathf.Cos(a) + up * (.65f * Mathf.Sin(a));
                var b = i % 2 == 0 ? (mine ? Brush.Heart : Brush.Star) : Brush.Leaf;
                var tint = !mine && b == Brush.Star ? Tint(hitter) : Color.white;
                Emit(b, flash + dir * R(.38f, .56f), dir * R(1.48f, 2.15f) + Up * 1.65f,
                    b == Brush.Heart ? .42f : .32f, R(.53f, .76f), tint, 3.3f, b == Brush.Leaf ? 6 : .5f,
                    R(-.32f, .32f), delay: .045f + (i % 2) * .035f);
            }
        }

        // 12-12 (QR, review round 9): Read only replay-visible calm. Keep the central face clear even in the guardian close-up. 建议
        void Affection(Pet p)
        {
            float k = Mathf.Clamp01(p.revealedCalm / (float)Gale.CalmMax);
            var feet = Ground(p.jelly.position);
            float size = p.height * (1.57f + .58f * k);
            // 12-12 (QS, review round 10): Each live wreath now owns its swirl. Drop the giant intersecting backdrop and ten unrelated orbiters. 建议
            if (k <= 0 || p.holder.localScale.x < .98f) return;
            paint.Stamp(Brush.Haze, feet, Vector3.right * size, Vector3.forward * size, Alpha(Honey, k * .57f));
            // 12-12 (QS, review round 10): Hold a full pink centre during the middle of the drift rather than stacking translucent hearts. 建议
            int hearts = Mathf.CeilToInt(2 * k);
            for (int i = 0; i < hearts; i++)
            {
                float t = Mathf.Repeat(clock * .57f + i * .5f, 1);
                float x = (i % 2 == 0 ? 1 : -1) * (.37f + .09f * Mathf.Sin(clock * 2.7f + i));
                var at = p.jelly.position + (Up * (.74f + t * .48f) + right * x) * p.height;
                float opacity = Mathf.SmoothStep(0, 1, Mathf.Min(t, 1 - t) * 5);
                Card(Brush.Heart, at, .18f + .21f * k, Alpha(Color.white, opacity), x * .45f);
            }
            if (k < 1) return;
            // 12-12 (QS, review round 10): Crossfade into the quiet halo as the first sparkle wave clears. 建议
            float remain = p.cheerUntil - clock;
            if (remain > 0) Cheer(p, feet);
            var axis = Radial(clock * 1.4f) * (2.29f * p.circleScale);
            paint.Stamp(Brush.Halo, feet, axis, Vector3.Cross(axis, Up), Alpha(Milk, 1 - remain / .36f));
        }

        // 12-12 (QR, review round 9): Anchor the warm wash and the ground sparkle ring to the actual friend even if it is still sliding. 建议
        const float CheerTime = 1.24f;
        void Cheer(Pet pet, Vector3 feet)
        {
            float t = 1 - (pet.cheerUntil - clock) / CheerTime;
            float fade = 1 - Mathf.SmoothStep(0, 1, (t - .64f) / .36f);
            // 12-12 (QS, review round 10): Soften the backing, then open eight warm accents beyond the moving paws. 建议
            float span = pet.height * (1.4f + .76f * Mathf.SmoothStep(0, 1, t * 5));
            var behind = pet.jelly.position + (Up * .76f - front * .12f) * pet.height;
            paint.Stamp(Brush.Haze, behind, right * span, up * (span * .56f), Alpha(Honey, .65f * fade), air: true);

            // 12-12 (QS, review round 10): Stagger the ground wave behind the initial friendship glow. 建议
            float wave = Mathf.Clamp01((t - .12f) / .88f);
            if (wave <= 0) return;
            float open = 1 - (1 - wave) * (1 - wave);
            fade *= Mathf.SmoothStep(0, 1, wave * 6);
            float radius = (.55f + 1.12f * open) * pet.circleScale;
            paint.Stamp(Brush.Ring, feet, Vector3.right * (radius * 2.5f), Vector3.forward * (radius * 2.5f), Alpha(Peach, .42f * fade));
            for (int i = 0; i < 8; i++)
            {
                var dir = Radial(Tau * i / 8 + .34f * open);
                float size = .39f + .11f * Mathf.Cos(17 * t + 2.4f * i);
                Card(Brush.Star, feet + dir * radius + Up * .17f, size, Alpha(Milk, fade), .36f * Mathf.Sin(t * 6 + i));
            }
        }

        // 12-12 (QR, review round 9): Give the petals enough lift to drift back down over the full beat. Land at the end of each lifetime, never below the turf. 建议
        internal void Celebrate(Pet target, Pet friend)
        {
            target.cheerUntil = clock + CheerTime;
            var feet = Ground(target.jelly.position);
            // 12-12 (QS, review round 10): Keep the landing time but open space around each petal. 建议
            for (int i = 0; i < 9; i++)
            {
                var dir = Radial(Tau * i / 9);
                float lift = R(3.1f, 4.5f), life = R(1.16f, 1.36f);
                float gravity = 2 * (.68f + lift * life) / (life * life);
                Emit(Brush.Petal, feet + dir * .28f + Up * .68f, dir * R(1.22f, 2.13f) + wind * .10f + Up * lift,
                    R(.39f, .49f), life, Color.white, gravity, R(-5, 5), i, .29f);
            }
            GaleArena.Bump(target, default, -.12f, .42f);
            GaleArena.Twirl(target);
            target.greet = Vector3.ProjectOnPlane(friend.holder.position - target.holder.position, Up).normalized;
        }

        // 12-12 (QR, review round 9): Toss a paw biscuit on a parabola. Follow the muzzle if a player fires before it arrives. 建议
        internal void Snack(Pet giver, Pet pet, bool favourite)
        {
            pet.snackFrom = giver.jelly.position + Up * .79f;
            pet.snackUntil = clock + SnackTime;
            pet.favourite = favourite;
            pet.snackPose = pet.pose;
        }

        // 12-12 (QR, review round 9): Let the crumbs coincide with the bite, without blocking any button or changing the rule result. 建议
        internal const float SnackTime = .43f;
        void SnackArc(Pet pet)
        {
            float t = Mathf.Clamp01(1 - (pet.snackUntil - clock) / SnackTime);
            var mouth = pet.jelly.position + Up * (pet.height * .57f) + pet.holder.forward * .32f + front * .54f;
            var at = Vector3.Lerp(pet.snackFrom, mouth, t) + Up * (5.7f * t * (1 - t));
            if (t < 1)
            {
                Card(Brush.Haze, at, .94f, Alpha(Honey, .61f));
                Card(Brush.Biscuit, at, .53f, Color.white, t * Tau);
                return;
            }
            pet.snackUntil = 0;
            // 12-12 (QR, review round 9): Ignore a stale bite pose if a shot or capture has already started. 建议
            if (pet.holder.localScale.x < .99f) return;
            if (pet.pose == pet.snackPose && pet.stretch <= 0 && !pet.tail.live) GaleArena.Act(pet, "eat");
            if (pet.snackFriend != null)
            {
                Celebrate(pet, pet.snackFriend);
                pet.snackFriend = null;
            }
            Scatter(Brush.Pebble, mouth, 7, .14f, 1.37f, Honey);
            Scatter(Brush.Heart, pet.Head, pet.favourite ? 6 : 3, .35f, .92f, Color.white);
        }

        // 12-12 (QR, review round 9): The two stems spiral upward during the existing close gesture. Record the base before the holder shrinks. 建议
        Vector3 vineBase;
        float vineEnd, vineLife;
        internal void Catch(Pet p, float duration, bool vine)
        {
            vineBase = Ground(p.jelly.position); vineLife = duration; vineEnd = vine ? clock + duration : 0;
            Ring(vineBase, Milk, 2.96f, .54f);
            // 12-12 (QS, review round 10): Let the capture silhouette precede the sparkle. 建议
            Scatter(Brush.Star, vineBase + Up * .7f, 9, .34f, 1.55f, Milk, .09f);
        }

        // 12-12 (QR, review round 9): Join short tapered segments with pairs of leaves. Never draw a crosshatch over the face. 建议
        void Vines()
        {
            float t = Mathf.Clamp01(1 - (vineEnd - clock) / vineLife);
            float reach = Mathf.SmoothStep(0, 1, t / .72f);
            float fade = Mathf.Clamp01((1 - t) * 4);
            for (int side = 0; side < 2; side++)
            {
                var last = vineBase + Radial(Mathf.PI * side) * .88f;
                for (int i = 1; i <= 22; i++)
                {
                    float u = i * reach / 22;
                    var dir = Radial(Mathf.PI * side + u * 7.1f);
                    var point = vineBase + dir * (.88f - u * .55f) + Up * (u * 1.21f);
                    var along = point - last;
                    // 12-12 (QS, review round 10): Feather low stems like the other airborne strips and thin the leaves. 建议
                    paint.Stamp(Brush.Solid, (point + last) * .5f, along * 1.16f,
                        Vector3.Cross(front, along).normalized * (.074f - .033f * u), Alpha(new Color(.62f, .79f, .45f), fade), air: true);
                    if (i % 4 == 0)
                        Card(Brush.Leaf, point + dir * .1f, .37f * reach, Alpha(Color.white, fade), i * .8f);
                    last = point;
                }
            }
        }

        // 12-12 (QR, review round 9): Release a final shower as the catch resolves, inside the original outro. 建议
        internal void Dissolve()
        {
            // 12-12 (QR, review round 9): Grass nets shower petals. Only the vine net leaves twining foliage behind. 建议
            var brush = vineEnd > 0 ? Brush.Leaf : Brush.Petal;
            vineEnd = 0;
            Scatter(brush, vineBase + Up * .54f, 14, .36f, 1.82f, Color.white);
            // 12-12 (QS, review round 10): Release hearts just after the leaves so each shape reads. 建议
            Scatter(Brush.Heart, vineBase + Up * .74f, 6, .37f, 1.25f, Color.white, .09f);
        }

        // 12-12 (QR, review round 9): Fog cast has a distinct low violet shock wave and a ring of rising spiral clouds, with no damage cue. 建议
        internal void Cast(Pet p)
        {
            var at = Ground(p.jelly.position);
            Ring(at, Mist, 6.3f, .85f);
            // 12-12 (QS, review round 10): Follow a single pressure wave with eight soft wisps. 建议
            for (int i = 0; i < 8; i++)
            {
                var dir = Radial(Tau * i / 8);
                Emit(Brush.Mist, at + dir * 1.1f, dir * 1.95f + Up * 1.5f, .91f, .96f,
                    Color.Lerp(Mist, Milk, i % 2), 1.7f, 2.5f, i, 1.84f, delay: .11f);
            }
            GaleArena.Bump(p, default, .32f);
            Shake(.061f, .23f);
        }
    }
}
