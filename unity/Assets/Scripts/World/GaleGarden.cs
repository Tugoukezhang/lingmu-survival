// 12-12 (QR, review round 9): Combine the island fringe into a stationary watercolour layer and a single moving cloth mesh. 建议
using System.Collections.Generic;
using Lingmu.Rules;
using UnityEngine;

namespace Lingmu.World
{
    internal sealed class GaleGarden
    {
        // 12-12 (QS, review round 10): Rope and lantern supports only need their cedar caps in the moving batch. 建议
        sealed class Flag
        {
            public Vector3 root, outward;
            public Color tint;
            public float kick, size;
        }
        readonly List<Flag> flags = new List<Flag>();
        // 12-12 (QS, review round 10): One stationary batch, one pennant batch and one small stamp per active pet share the existing atlas. 建议
        readonly GaleBrush bed, cloth, paws;
        // 12-12 (QS, review round 10): Share the shore sample count and camera-facing width between placement and ground checks. 建议
        readonly Vector3 right, front;
        readonly float sun;
        const int Samples = 96;
        static readonly Vector3 Across = new Vector3(.62f, 0, .78f).normalized;
        static readonly Vector3 Soil = Vector3.up * .017f;
        readonly Transform root;
        readonly Color daylight;
        readonly float radius;

        // 12-12 (QS, review round 10): Aim the layered clumps across the battle camera, including the rotated lighthouse island. 建议
        internal GaleGarden(Transform arena, float rim, Material ink, List<Object> owned, int petCount)
        {
            root = arena; radius = rim;
            right = root.TransformDirection(Across);
            front = Vector3.Cross(Vector3.up, right);
            sun = Mathf.InverseLerp(.42f, .84f, RenderSettings.fogColor.grayscale);
            daylight = Color.Lerp(new Color(.61f, .68f, .81f), Color.white, sun);
            // 12-12 (QS, review round 10): Allow for every shore sample, both garlands and the rock feet in the same static draw. 建议
            bed = new GaleBrush(root, "painted verge", ink, owned, 896, -2);
            cloth = new GaleBrush(root, "wind pennants", ink, owned, 60, 0);
            paws = new GaleBrush(root, "paw shade", ink, owned, petCount, -1);
        }

        // 12-12 (QS, review round 10): A narrow oval touches the paws inside GaleFx's wide shadow. Lose the core early during a hop. 建议
        internal void Contact(List<GaleArena.PetView> pets)
        {
            foreach (var p in pets)
            {
                if (!p.jelly || !p.holder.gameObject.activeInHierarchy) continue;
                var at = p.jelly.position;
                float weight = 1 - Mathf.InverseLerp(0, p.DisplayHeight * .39f, at.y - root.position.y);
                float size = p.DisplayHeight * p.holder.localScale.x;
                if (weight <= 0 || size <= 0) continue;
                at.y = root.position.y + .024f;
                paws.Stamp(Brush.Haze, at, p.holder.right * (.56f * size), p.holder.forward * (.73f * size),
                    new Color(.16f, .14f, .12f, .36f * weight));
            }
            paws.Flush();
        }

        // 12-12 (QR, review round 9): Rim contacts have no post index. Use the nearest existing pennant in the horizontal plane. 建议
        internal void Flap(Vector3 hit, float strength)
        {
            Flag best = null; float min = float.MaxValue;
            foreach (var f in flags)
            {
                // 12-12 (QS, review round 10): A rope support has no cloth to kick. 建议
                if (f.size <= 0) continue;
                var d = f.root - hit; d.y = 0;
                if (d.sqrMagnitude < min) { min = d.sqrMagnitude; best = f; }
            }
            if (best != null) best.kick = .5f + strength;
        }

        // 12-12 (QS, review round 10): Populate flags on the initial camera pose, then ripple only once even if a coroutine repaints that frame. 建议
        int clothFrame = -1;
        internal void Flutter(Camera cam, Vector3 wind)
        {
            if (clothFrame == Time.frameCount) return;
            clothFrame = Time.frameCount;
            float time = Time.time, dt = Mathf.Min(Time.deltaTime, .05f);
            // 12-12 (QT, precision round): When a turn is still, let the flags rest too. A rim hit can still lift the nearest one.
            float speed = wind.magnitude, flutter = Mathf.Clamp01(speed / Gale.WindMin);
            var flow = wind.normalized;
            var across = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
            for (int j = 0; j < flags.Count; j++)
            {
                var f = flags[j];
                if (f.size <= 0) continue;
                f.kick = Mathf.MoveTowards(f.kick, 0, dt * 3.5f);
                // 12-12 (QT, precision round): Reuse the field speed for the whole row of flags. 建议
                float phase = time * (5.3f + speed) + j * 1.64f;
                var tangent = Vector3.Cross(Vector3.up, f.outward);
                if (Vector3.Dot(flow, tangent) < 0) tangent = -tangent;
                var dir = flow + tangent * .27f;
                dir -= f.outward * Mathf.Min(0, Vector3.Dot(dir, f.outward));
                dir.Normalize();
                float visible = Vector3.Dot(dir, across);
                dir = (dir + across * (Mathf.Sign(visible) * Mathf.Max(0, .67f - Mathf.Abs(visible)))).normalized;
                var cross = Vector3.Cross(Vector3.up, dir);
                // 12-12 (QS, review round 10): Keep shorter flags clear of the grass in a gust. 建议
                var high = f.root - Vector3.up * .025f;
                var drop = Vector3.up * (.285f * f.size);
                var low = high - drop;
                for (int i = 1; i <= 5; i++)
                {
                    float u = i * .2f;
                    // 12-12 (QT, precision round): Fade the ambient ripple with the ribbons, independently of a local kick. 建议
                    float wave = flutter * Mathf.Sin(phase - u * 4.3f);
                    float lift = .05f * wave + .14f * f.kick * Mathf.Sin(time * 34 - u * 3);
                    // 12-12 (QS, review round 10): Vary reach with sleeve length and keep the old wind response. 建议
                    var step = (dir * .61f + cross * (.078f * wave) + Vector3.up * lift) * (u * f.size);
                    // 12-12 (QR, review round 9): Keep the trailing edge beyond the playable ring even when the wind blows directly inward. 建议
                    step -= f.outward * Mathf.Min(0, Vector3.Dot(step, f.outward) + .12f);
                    var top = f.root - Vector3.up * .025f + step;
                    // 12-12 (QS, review round 10): Match the height of the anchored edge across the whole flag.
                    var bottom = top - drop;
                    var color = f.tint * daylight;
                    cloth.Strip(Brush.Flag, low, high, top, bottom, color, Color.Lerp(color, daylight, .13f * (1 + wave)), u - .2f, u);
                    low = bottom; high = top;
                }
            }
            cloth.Flush();
        }

        // 12-12 (QS, review round 10): Match the terrain's negative local Z and reject the partly clipped edge of the grass. 建议
        static bool Turf(IslandTerrain terrain, Vector3 p) =>
            terrain.GrassAt(terrain.Cols * .5f + p.x, terrain.Rows * .5f - p.z) > .34f;

        // 12-23 (Claude, owner: "场景……特别敷衍"): what grows and stands round the ring is modelled (Resources/Kit: tools/kit/arena.py, plants.py, stones.py)
        // instead of painted see-through cards: bushes, tall grass, flowers, mushrooms and stones, roped posts, garlands, a real lantern.
        // All of it is one mesh of two draws. It grows outside the disc of the rules; the side towards the lens stays low.
        readonly List<(string piece, Matrix4x4 at)> kit = new List<(string, Matrix4x4)>(192);
        void Set(string piece, Vector3 at, float yaw, float size, float tall = 1, Vector3 lean = default)
        {
            var q = Quaternion.Euler(0, yaw, 0); if (lean != default) q = Quaternion.FromToRotation(Vector3.up, (Vector3.up + lean).normalized) * q;
            kit.Add((piece, Matrix4x4.TRS(at, q, new Vector3(size, size * tall, size))));
        }
        void Shade(Vector3 at, float wide, float alpha = .46f) => bed.Stamp(Brush.Haze, root.TransformPoint(at) + Soil, right * wide, front * (.82f * wide), new Color(.10f, .19f, .16f, alpha));

        // 12-12 (QS, review round 10): Stop at the first gap moving outward. A second scallop can lie beyond a narrow bite in the grass. 建议
        internal void Plant(IslandTerrain terrain, int seed, bool boss, List<(Vector3 at, float reach)> reserved)
        {
            var dirs = new Vector3[Samples];
            var lip = new float[Samples];
            for (int i = 0; i < Samples; i++)
            {
                float a = i * (2 * Mathf.PI / Samples);
                var d = dirs[i] = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float r = radius - .4f;
                while (r < radius + 2.8f && Turf(terrain, d * (r + .08f))) r += .08f;
                lip[i] = r - radius;
            }
            Lawn(dirs, lip);
            // leave the lighthouse footprint open on the rotated island
            var tower = boss ? new Vector3(Gale.BeamApex.x, 0, Gale.BeamApex.y) : Vector3.zero;
            if (boss) reserved.Add((tower, 1.24f));
            var rng = new System.Random(seed ^ 0x91b);
            float R() => (float)rng.NextDouble();
            float B(float a, float b) => a + (b - a) * R();
            bool Near(int k) => Vector3.Dot(root.TransformDirection(dirs[k]), front) > .30f;
            bool Free(int k) => lip[k] >= .32f && (!boss || (dirs[k] * radius - tower).sqrMagnitude > 1.6f);
            var taken = new float[Samples];                                                   // metres along the shore that something tall already fills

            // posts first: they need the solid shelves
            int Shelf(int k, int pair = 0)
            {
                for (int i = 0; i <= 4; i++) { int j = k + ((i + 1) / 2) * (i % 2 == 0 ? 1 : -1); if (Free(j) && Free(j + pair)) return j; }
                return -1;
            }
            Vector3 Post(int k, float height, Color tint, float lean = 0, string piece = null)
            {
                if (k < 0) return default;
                var d = dirs[k]; bool close = Near(k);
                var foot = d * (radius + Mathf.Max(.26f, Mathf.Min(lip[k] - .12f, .28f + .20f * R())));
                if (close) height *= .52f;                                                     // never in front of a pet's face
                reserved.Add((foot, .20f)); for (int i = -1; i <= 1; i++) taken[(k + i + Samples) % Samples] = 1;
                var axis = (Vector3.up + Vector3.Cross(d, Vector3.up) * lean).normalized; float made = close ? .62f : 1, thick = close ? .86f : 1;
                kit.Add((piece ?? (close ? "post_1" : "post_0"), Matrix4x4.TRS(foot, Quaternion.FromToRotation(Vector3.up, axis) * Quaternion.Euler(0, 360 * R(), 0), new Vector3(thick, height / made, thick))));
                Shade(foot, .62f, .5f); var top = root.TransformPoint(foot + axis * height);
                if (tint.a > 0) flags.Add(new Flag { root = top - root.TransformDirection(axis) * .03f, outward = root.TransformDirection(d), tint = tint, size = close ? .82f : Mathf.Lerp(1.20f, 1.45f, Mathf.InverseLerp(.65f, .98f, height)) });
                return top - root.TransformDirection(axis) * .12f;
            }
            void Garland(int k, string piece, float a, float b)
            {
                if (k < 0) return;
                Vector3 from = root.InverseTransformPoint(Post(k, a, Color.clear)), to = root.InverseTransformPoint(Post(k + 5, b, Color.clear)), way = to - from;
                if (Vector3.Dot(root.TransformDirection(way), right) < 0) { from = to; way = -way; }
                kit.Add((piece, Matrix4x4.TRS(from, Quaternion.LookRotation(Vector3.Cross(way, Vector3.up).normalized, Vector3.Cross(Vector3.Cross(way, Vector3.up), way).normalized), new Vector3(way.magnitude / 2, Near(k) ? .62f : 1, 1))));
            }
            var straw = new Color(1, .86f, .58f); var rose = new Color(.96f, .52f, .45f); var blue = new Color(.55f, .80f, .86f);
            // the far rim runs from 17 to 31 (the lens may turn 25 degrees to either side): one garland there is always seen broadside
            Post(Shelf(10), .98f, rose);
            int lamp = Shelf(17);
            Garland(Shelf(24, 5), "garland_0", 1.06f, 1.16f);
            Post(Shelf(36), 1.02f, straw, -.10f);
            Garland(Shelf(42, 5), "garland_1", 1.10f, 1.02f);
            Post(Shelf(boss ? 65 : 63), .96f, blue, .08f);
            Post(Shelf(69), .98f, straw);
            Garland(Shelf(86, 5), "garland_0", 1.06f, .98f);
            if (lamp >= 0)
            {
                // the lamp post of the town, its arm towards the right of the picture; the soft glow needs no realtime light
                float deep = Mathf.Max(.28f, Mathf.Min(lip[lamp] - .14f, .40f)), yaw = Mathf.Atan2(-Across.z, Across.x) * Mathf.Rad2Deg, size = .86f;
                var foot = dirs[lamp] * (radius + deep); Set("lamp_0", foot, yaw, size); Shade(foot, .66f, .5f); reserved.Add((foot, .20f)); for (int i = -1; i <= 1; i++) taken[(lamp + i + Samples) % Samples] = 1;
                var glass = KitMesh.Place("lamp_glass", root, root.TransformPoint(foot + Quaternion.Euler(0, yaw, 0) * (KitMesh.LampGlass * size)), 0, size, "verge lantern"); glass.GetComponent<MeshRenderer>().sharedMaterial = KitMesh.Lit;
                bed.Stamp(Brush.Haze, glass.transform.position, right * 1.05f, Vector3.up * 1.05f, new Color(1, .83f, .58f, .28f));
            }

            // four corners where the garden gathers
            for (int i = 0; i < 4; i++)
            {
                int start = i * (Samples / 4), best = start + 5; float score = 0;
                for (int k = start + 2; k <= start + 9; k++)
                {
                    if (boss && i == 2 && k > start + 5) continue;                             // room for the shoulder of the bush beside the lighthouse
                    float width = lip[k] + Mathf.Min(lip[k - 1], lip[k + 1]) - .5f * taken[k] + .18f * R();
                    if (width > score) { score = width; best = k; }
                }
                float reach = Mathf.Min(.72f, lip[best] * .56f); bool low = Near(best); int hand = i % 2 == 0 ? 1 : -1;
                reserved.Add((dirs[best] * (radius + reach), reach));
                void Grow(int off, float depth, string piece, float size, float tall = 1, float lean = .08f)
                {
                    int k = (best + off * hand + Samples) % Samples; if (lip[k] < .22f || Vector3.Distance(dirs[k] * radius, tower) < 1.24f) return;
                    var at = dirs[k] * (radius + Mathf.Max(.10f + .34f * size, lip[k] * depth)); Set(piece, at - Vector3.up * .02f, 360 * R(), size, tall, dirs[k] * lean); Shade(at, 1.25f * size); taken[k] = 1;
                }
                if (!low) { Grow(0, .80f, "bush_" + i % 3, 1.12f, 1.10f); Grow(-2, .74f, "berry_" + i % 3, .86f); Grow(2, .78f, "sward_" + i % 3, 1.05f, 1.15f); Grow(-3, .66f, "sward_" + (i + 1) % 3, .85f); }
                else { Grow(0, .82f, "berry_" + i % 3, .60f, .86f); Grow(-2, .72f, "sward_" + i % 3, .62f, .72f); Grow(2, .74f, "bush_" + i % 3, .52f, .86f); }
                Grow(1, low ? .50f : .42f, "caps_" + i % 3, low ? .80f : 1.02f, 1, 0); Grow(-1, .36f, "tuft_" + i % 4, .95f); Grow(3, .50f, "rock_" + (i * 5 + 2) % 12, low ? .30f : .40f, 1, 0); Grow(4, .40f, "cobble_" + i % 4, .28f, 1, 0); Grow(-4, .44f, "tuft_" + (i + 2) % 4, 1.05f);
            }

            // and the loose fringe between them: tall grass far from the lens, low tufts and flowers close to it, bare runs in between
            int gap = rng.Next(4, 9);
            for (int k = 0; k < Samples; k++)
            {
                if (k == gap) { gap += rng.Next(6, 12); if (lip[k] < .9f) continue; }
                if (lip[k] < .16f || Vector3.Distance(dirs[k] * radius, tower) < 1.24f) continue;
                bool low = Near(k), tall = !low && lip[k] > .46f && taken[k] == 0 && R() < .40f; var tangent = Vector3.Cross(dirs[k], Vector3.up);
                float size = tall ? B(.62f, .96f) : low ? B(.62f, .88f) : B(.80f, 1.18f), deep = Mathf.Max(tall ? .34f : .20f, lip[k] * B(.42f, .86f));
                var at = dirs[k] * (radius + deep) + tangent * B(-.14f, .14f); Set((tall ? "sward_" + rng.Next(3) : "tuft_" + rng.Next(6)), at - Vector3.up * .015f, 360 * R(), size, B(.9f, 1.15f), dirs[k] * .12f); Shade(at, .82f * size, .34f);
                if (R() < .55f) { at = dirs[k] * (radius + Mathf.Max(.16f, lip[k] * B(.22f, .60f))) + tangent * B(-.2f, .2f); Set("tuft_" + rng.Next(6), at - Vector3.up * .015f, 360 * R(), B(.55f, .80f), 1, dirs[k] * .1f); }
                if (R() < .10f && lip[k] > .4f) Set("cobble_" + rng.Next(4), dirs[k] * (radius + lip[k] * B(.35f, .7f)) - Vector3.up * .03f, 360 * R(), B(.16f, .28f));
            }
            var verge = new GameObject("verge"); verge.transform.SetParent(root, false); KitMesh.Weld(verge, kit.ToArray()); kit.Clear();
        }

        // 12-12 (QS, review round 10): Broaden the painted pools beyond the soft part of the brush and keep them below the feet. 建议
        void Lawn(Vector3[] dirs, float[] lip)
        {
            var along = root.TransformDirection(new Vector3(.10f, 0, .995f).normalized);
            var across = Vector3.Cross(along, Vector3.up);
            var centre = root.position + Vector3.up * .032f;
            var warm = Color.Lerp(new Color(.46f, .45f, .38f, .05f), new Color(1, .95f, .70f, .055f), sun);   // 12-23 (Claude): the full washes greyed the painted meadow
            var cool = Color.Lerp(new Color(.12f, .19f, .24f, .10f), new Color(.26f, .44f, .40f, .06f), sun);
            bed.Stamp(Brush.Haze, centre + across * 1.85f - along * .67f, along * 7.9f, across * 6.4f, warm);
            bed.Stamp(Brush.Haze, centre - across * 2.06f + along * .82f, along * 7.4f, across * 6.2f, cool);

            // 12-12 (QS, review round 10): Start the shade farther in and let it crest just under the irregular bank of plants. 建议
            var shade = Color.Lerp(new Color(.10f, .17f, .19f, .36f), new Color(.20f, .29f, .26f, .36f), sun);
            var clear = shade; clear.a = 0;
            Vector3 At(int i, float r) => centre + root.TransformDirection(dirs[i]) * r;
            Vector3 Inner(int i) => At(i, radius * .40f + lip[i] * .17f);
            Vector3 Dark(int i) => At(i, radius * .92f + lip[i] * .45f);
            Vector3 Edge(int i) => At(i, radius + lip[i] - .05f);
            for (int i = 0; i < Samples; i++)
            {
                int j = (i + 1) % Samples;
                bed.Strip(Brush.Solid, Inner(i), Inner(j), Dark(j), Dark(i), clear, shade);
                bed.Strip(Brush.Solid, Dark(i), Dark(j), Edge(j), Edge(i), shade, clear);
            }
        }

        // 12-12 (QS, review round 10): Fit ground shade to each real stone. Only the main boulder gets a broken moss skirt and low accents. 建议
        // 12-12 (QT, precision round): Constrain solid accents by the rule disc, independently of the soft shadow.
        internal void SeatStone(Bounds bounds, bool main, int index, Vector3 origin, float radius)
        {
            var at = bounds.center; at.y = root.position.y;
            var shade = new Color(.15f, .22f, .16f, .63f);
            bed.Stamp(Brush.Haze, at + Soil, Vector3.right * (bounds.size.x * 1.62f), Vector3.forward * (bounds.size.z * 1.62f), shade);
            if (!main) return;
            // 12-12 (QT, precision round): Even the outer chip and grass tips stay inside this radius. 建议
            float r = radius * .62f;
            float size = radius * .64f;
            var side = index % 2 == 0 ? right : -right;
            var tuft = origin + (side * .84f + front * .48f) * r;
            var stone = origin + (front * .76f - side * .67f) * r;
            var moss = new Color(.77f, .86f, .79f) * daylight;
            bed.Stamp(Brush.Clover, tuft + Soil, side * size, front * (.74f * size), moss);
            bed.Stamp(Brush.Clover, stone + Soil, side * (.83f * size), front * (.67f * size), moss);
            bed.Stamp(Brush.Haze, stone + Soil, side * size, front * (.66f * size), shade);
        }

        // 12-12 (QS, review round 10): The stationary batch is complete after the last stone.
        internal void Finish() => bed.Flush();
    }
}
