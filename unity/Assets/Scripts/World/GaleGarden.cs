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
        // 12-12 (QS, review round 10): All stationary posts share one transformed copy of the stock cylinder mesh.
        readonly Mesh cedar = new Mesh { name = "rim posts" };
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
            owned.Add(cedar);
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
                // 12-12 (QS, review round 10): Let the unflagged ends of the rope keep their cedar buttons. 建议
                cloth.Stamp(Brush.Cedar, f.root, cam.transform.right * .24f, cam.transform.up * .21f, daylight);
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

            // 12-12 (QS, review round 10): Lay the low verge first and leave the lighthouse footprint open on the rotated island. 建议
            var tower = boss ? new Vector3(Gale.BeamApex.x, 0, Gale.BeamApex.y) : Vector3.zero;
            if (boss) reserved.Add((tower, 1.24f));
            Fringe(terrain, dirs, lip, seed, tower);

            // 12-12 (QS, review round 10): Keep the corner placement rolls independent of the changing number of small plants. 建议
            var rng = new System.Random(seed ^ 0x91b);
            float R() => (float)rng.NextDouble();
            for (int i = 0; i < 4; i++)
            {
                int start = i * (Samples / 4), best = start + 5;
                float score = 0;
                for (int k = start + 2; k <= start + 9; k++)
                {
                    // 12-12 (QS, review round 10): Leave room for the full shoulder of the bush beside the lighthouse. 建议
                    if (boss && i == 2 && k > start + 5) continue;
                    float width = lip[k] + Mathf.Min(lip[k - 1], lip[k + 1]) + .18f * R();
                    if (width > score) { score = width; best = k; }
                }
                float reach = Mathf.Min(.72f, lip[best] * .56f);
                reserved.Add((dirs[best] * (radius + reach), reach));
                Cluster(terrain, dirs, lip, best, i, .90f + .20f * R());
            }

            // 12-12 (QS, review round 10): Batch the matte cedar into one renderer and keep each flag pivot in world space. 建议
            var post = PropFx.Piece(root, "rim post", Vector3.zero, Vector3.one, new Color(.64f, .47f, .33f), PrimitiveType.Cylinder);
            post.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var filter = post.GetComponent<MeshFilter>();
            // 12-12 (QS, review round 10): The short lantern arm shares the posts' mesh and material. 建议
            var timber = new List<CombineInstance>(10);
            var straw = new Color(.94f, .86f, .64f);
            var rose = new Color(.89f, .55f, .47f);
            var blue = new Color(.65f, .82f, .88f);
            // 12-12 (QT, precision round): Posts have no collider. Find turf beyond the rim, sliding a garland's ends together to keep its chord outside. 建议
            bool Room(int k) => lip[k] >= .32f && (!boss || (dirs[k] * radius - tower).sqrMagnitude > 1.6f);
            int Shelf(int k, int pair = 0)
            {
                for (int i = 0; i <= 4; i++)
                {
                    int j = k + ((i + 1) / 2) * (i % 2 == 0 ? 1 : -1);
                    if (Room(j) && Room(j + pair)) return j;
                }
                return -1;
            }
            Vector3 Post(int k, float height, Color tint, float lean = 0)
            {
                // 12-12 (QT, precision round): Leave a 22 cm margin for caps, flags and the lantern arm. Shorten the near rail below a pet's face. 建议
                float gap = tint.a > 0 ? .22f + .22f * R() : .26f;
                if (k < 0) return default;
                var d = dirs[k];
                var foot = d * (radius + Mathf.Max(.22f, Mathf.Min(lip[k] - .10f, gap)));
                bool foreground = Vector3.Dot(root.TransformDirection(d), front) > .5f;
                if (foreground) height *= .44f;
                reserved.Add((foot, .16f));
                var axis = (Vector3.up + Vector3.Cross(d, Vector3.up) * lean).normalized;
                var pose = Matrix4x4.TRS(foot + axis * ((height - .08f) * .5f), Quaternion.FromToRotation(Vector3.up, axis),
                    new Vector3(.17f, (height + .08f) * .5f, .17f));
                timber.Add(new CombineInstance { mesh = filter.sharedMesh, transform = pose });
                var basePos = root.TransformPoint(foot);
                var top = root.TransformPoint(pose.MultiplyPoint3x4(Vector3.up));
                flags.Add(new Flag { root = top, outward = root.TransformDirection(d), tint = tint,
                    // 12-12 (QT, precision round): Leave the same share of a short pole clear under a drooping flag. 建议
                    size = tint.a * (foreground ? .55f : Mathf.Lerp(.90f, 1.20f, Mathf.InverseLerp(.58f, .98f, height))) });
                bed.Stamp(Brush.Haze, basePos + Soil, right * .46f, front * .35f, new Color(.18f, .19f, .14f, .58f));
                return top - root.TransformDirection(axis) * .10f;
            }
            // 12-12 (QT, precision round): Omit a support only if its entire local shelf is too narrow. Never plant it in the lane. 建议
            Post(Shelf(14), .86f, rose);
            int lanternPost = Shelf(21);
            var hook = Post(lanternPost, 1.24f, Color.clear);
            Post(Shelf(34), .92f, straw, -.32f);
            int rear = Shelf(41, 5), near = Shelf(86, 5);
            if (rear >= 0) Rope(Post(rear, .98f, Color.clear), Post(rear + 5, 1.16f, Color.clear), rose, straw, blue);
            Post(Shelf(boss ? 65 : 63), .84f, blue, .08f);
            Post(Shelf(69), .65f, straw);
            if (near >= 0) Rope(Post(near, 1.10f, Color.clear), Post(near + 5, .99f, Color.clear), blue, rose, straw, .44f);

            // 12-12 (QS, review round 10): Hang the painted lantern from a cedar arm. Its soft glow needs no realtime light. 建议
            var lamp = Resources.Load<Texture2D>("UI/Kit5/icon_lantern");
            // 12-12 (QT, precision round): The arm must have a seated support.
            if (lamp && lanternPost >= 0)
            {
                var arm = Matrix4x4.TRS(root.InverseTransformPoint(hook) + Across * .21f,
                    Quaternion.FromToRotation(Vector3.up, Across), new Vector3(.085f, .28f, .085f));
                timber.Add(new CombineInstance { mesh = filter.sharedMesh, transform = arm });
                var at = hook + right * .36f - Vector3.up * .24f;
                var lantern = PropFx.Piece(root, "verge lantern", Vector3.zero, Vector3.one * .66f,
                    Color.Lerp(daylight, Color.white, .7f), PrimitiveType.Quad);
                lantern.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-front, Vector3.up));
                var glass = lantern.GetComponent<Renderer>();
                glass.sharedMaterial = PropFx.Ink("white");
                glass.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                glass.sortingOrder = -1;
                var block = new MaterialPropertyBlock();
                glass.GetPropertyBlock(block);
                block.SetTexture("_BaseMap", lamp);
                glass.SetPropertyBlock(block);
                bed.Stamp(Brush.Haze, at, right * .92f, Vector3.up * .92f, new Color(1, .83f, .58f, .25f));
            }
            // 12-12 (QT, precision round): An island with no shelf still gets an empty batch, never the original cylinder at centre. 建议
            if (timber.Count > 0) cedar.CombineMeshes(timber.ToArray());
            filter.sharedMesh = cedar;
        }

        // 12-12 (QS, review round 10): Broaden the painted pools beyond the soft part of the brush and keep them below the feet. 建议
        void Lawn(Vector3[] dirs, float[] lip)
        {
            var along = root.TransformDirection(new Vector3(.10f, 0, .995f).normalized);
            var across = Vector3.Cross(along, Vector3.up);
            var centre = root.position + Vector3.up * .032f;
            var warm = Color.Lerp(new Color(.46f, .45f, .38f, .115f), new Color(1, .95f, .76f, .15f), sun);
            var cool = Color.Lerp(new Color(.12f, .19f, .24f, .20f), new Color(.30f, .42f, .415f, .21f), sun);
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

        // 12-12 (QS, review round 10): Use the painted shapes' soil line, leaving the transparent border below the grass. 建议
        void Clump(Brush shape, Vector3 at, float width, float height, Color tint)
        {
            float lift = shape == Brush.Pebble ? .31f : .38f;
            bed.Stamp(shape, at + Vector3.up * (lift * height), right * width, Vector3.up * height, tint * daylight);
        }

        // 12-12 (QS, review round 10): Break the low leafy fringe into uneven runs with scattered, smaller flowers. 建议
        void Fringe(IslandTerrain terrain, Vector3[] dirs, float[] lip, int seed, Vector3 tower)
        {
            var rng = new System.Random(seed ^ 0x73a);
            float R() => (float)rng.NextDouble();
            // 12-12 (QS, review round 10): Space the small breaks apart and avoid widening natural notches in the turf. 建议
            int nextGap = rng.Next(3, 9);
            for (int k = 0; k < Samples; k++)
            {
                if (k == nextGap)
                {
                    nextGap += rng.Next(6, 14);
                    if (lip[k - 1] >= .15f && lip[(k + 1) % Samples] >= .15f) continue;
                }
                if (lip[k] < .15f || Vector3.Distance(dirs[k] * radius, tower) < 1.24f) continue;
                float depth = .50f + .30f * R();
                float width = .57f + .34f * R();
                float height = .30f + .26f * R();
                var leaf = R() < .54f ? Brush.Sprig : Brush.Grass;
                PlantAt(terrain, dirs[k], lip[k], depth, leaf, width, height, Color.Lerp(new Color(.81f, .89f, .90f), Color.white, R()));
                if (R() < .24f)
                    PlantAt(terrain, dirs[k], lip[k], .36f, R() < .64f ? Brush.Daisies : Brush.Poppies,
                        width * .64f, height * .84f, Color.white);
            }
        }

        // 12-12 (QS, review round 10): Fit only the root to the shelf. Let the crown spread over the cliff, never into play. 建议
        void PlantAt(IslandTerrain terrain, Vector3 dir, float shelf, float depth, Brush shape, float width, float height, Color tint)
        {
            var outward = root.TransformDirection(dir);
            var tangent = Vector3.Cross(outward, Vector3.up);
            float gap = shelf * depth;
            var p = dir * (radius + gap);
            var at = root.TransformPoint(p);
            float radial = Mathf.Abs(Vector3.Dot(outward, right));
            float half = width * .5f;
            float foot = Mathf.Min(half, (gap - .015f) / Mathf.Max(.1f, radial));
            while (foot > .04f && (!Turf(terrain, p - Across * foot) || !Turf(terrain, p + Across * foot))) foot *= .78f;

            // 12-12 (QS, review round 10): Nest the roots in a shaded leaf mat and put the transparent margin below ground. 建议
            float seat = Mathf.Min(width, 1.9f * Mathf.Min(gap, shelf - gap));
            bed.Stamp(Brush.Haze, at + Soil, tangent * (width * 1.36f), outward * seat, new Color(.14f, .21f, .17f, .54f));
            if (shape == Brush.Bush || shape == Brush.Sprig)
                bed.Stamp(Brush.Clover, at + Soil, tangent * width, outward * seat, daylight);
            var bottom = at - Vector3.up * (height * (shape == Brush.Pebble ? .19f : .12f));
            var top = bottom + Vector3.up * height + outward * Mathf.Max(0, radial * half - gap + .015f);
            var color = tint * daylight;
            // 12-12 (QS, review round 10): Split sharply tapered crowns across the UVs so one long diagonal cannot shear the painted leaves. 建议
            int spans = shape == Brush.Bush && foot < half * .72f ? 3 : 1;
            for (int i = 0; i < spans; i++)
            {
                float u = (float)i / spans, v = (float)(i + 1) / spans;
                var a = right * (2 * u - 1); var b = right * (2 * v - 1);
                bed.Strip(shape, bottom + a * foot, top + a * half, top + b * half, bottom + b * foot, color, color, u, v);
            }
        }

        // 12-12 (QS, review round 10): Keep a full bush, reeds and a flowering foreground even on the narrower corner shelves. 建议
        void Cluster(IslandTerrain terrain, Vector3[] dirs, float[] lip, int centre, int index, float scale)
        {
            int hand = index % 2 == 0 ? 1 : -1;
            bool near = Vector3.Dot(root.TransformDirection(dirs[centre]), front) > 0;
            float back = near ? .40f : .67f, face = near ? .76f : .35f;
            void Put(int offset, float depth, Brush shape, float width, float height, Color tint)
            {
                int k = centre + offset * hand;
                while (k != centre && lip[k] < .20f) k += k < centre ? 1 : -1;
                PlantAt(terrain, dirs[k], lip[k], depth, shape, width * scale, height * scale * (near ? .78f : 1), tint);
            }
            // 12-12 (QS, review round 10): Step down from cool overlapping crowns to warm blooms, caps and two grounded stones. 建议
            Put(0, back, Brush.Bush, 1.72f, index == 1 ? 1.62f : 1.43f, new Color(.84f, .92f, .99f));
            Put(-2, back, Brush.Grass, .94f, 1.16f, new Color(.89f, .96f, 1));
            Put(-1, back, Brush.Bush, 1.12f, .93f, Color.white);
            Put(1, back, Brush.Grass, 1.07f, 1.23f, Color.white);
            Put(2, back, Brush.Sprig, .83f, .71f, Color.white);
            Put(-2, face, Brush.Sprig, .72f, .50f, Color.white);
            Put(2, face, Brush.Pebble, .76f, .52f, new Color(.78f, .89f, 1));
            Put(3, face, Brush.Pebble, .45f, .30f, Color.white);
            Put(-1, face, Brush.Caps, .73f, .67f, Color.white);
            Put(1, face, Brush.Sprig, .63f, .42f, Color.white);
            Put(0, face, index == 1 ? Brush.Poppies : Brush.Daisies, .70f, .65f, Color.white);
            Put(1, face, index == 1 ? Brush.Daisies : Brush.Poppies, .55f, .49f, Color.white);
        }

        // 12-12 (QS, review round 10): Hang forked pennants by the sewn edge at matching points on the sagging hemp cord. 建议
        // 12-12 (QT, precision round): The low front rope keeps the same clearance under its hems as the rear garland. 建议
        void Rope(Vector3 a, Vector3 b, Color first, Color middle, Color last, float scale = 1)
        {
            Vector3 Knot(float t) => Vector3.Lerp(a, b, t) - Vector3.up * (.78f * scale * t * (1 - t));
            for (int i = 1; i <= 3; i++)
            {
                float t = i * .25f;
                var left = Knot(t - .078f) + Vector3.up * .02f;
                var rightEnd = Knot(t + .078f) + Vector3.up * .02f;
                // 12-12 (QT, precision round): Keep fabric clear of the turf on shortened posts. 建议
                var hem = right * .04f - Vector3.up * (scale * (i == 2 ? .34f : .29f));
                var tint = (i == 1 ? first : i == 2 ? middle : last) * daylight;
                bed.Strip(Brush.Flag, left, rightEnd, rightEnd + hem, left + hem, tint, tint);
            }
            // 12-12 (QS, review round 10): A darker underside and a lit fibre keep the cord legible at the far edge. 建议
            var twine = new Color(.51f, .36f, .24f) * daylight;
            var light = new Color(.96f, .83f, .62f) * daylight;
            var low = Vector3.up * .035f; var high = Vector3.up * .023f;
            var prev = a;
            for (int i = 1; i <= 8; i++)
            {
                var next = Knot(i / 8f);
                bed.Strip(Brush.Solid, prev - low, prev, next, next - low, twine, twine);
                bed.Strip(Brush.Solid, prev, prev + high, next + high, next, light, light);
                prev = next;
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
            Clump(Brush.Grass, tuft, .72f * size, .53f * size, Color.white);
            Clump(Brush.Sprig, tuft + front * (.26f * size), .58f * size, .32f * size, Color.white);
            Clump(Brush.Pebble, stone, .53f * size, .35f * size, new Color(.78f, .89f, 1));
            Clump(Brush.Pebble, stone - side * (.29f * size), .31f * size, .21f * size, new Color(.88f, .95f, 1));
        }

        // 12-12 (QS, review round 10): The stationary batch is complete after the last stone.
        internal void Finish() => bed.Flush();
    }
}
