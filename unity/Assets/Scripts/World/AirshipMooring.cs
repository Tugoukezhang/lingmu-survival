// 12-12 (QQ, review round 8): Let the berthed ship ride the swell against a slack line and carry its own lantern.
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public sealed class AirshipMooring : MonoBehaviour
    {
        // 12-12 (QQ, review round 8): Share each cross-section between adjacent spans so the hemp shades smoothly.
        const int Sides = 8, Segments = 18;
        const float Swell = .045f, SwellHz = .32f;
        const float Diameter = .055f;                  // .055 m 建议
        const float ControlAlong = .42f;               // .42 建议
        // 12-12 (QR, review round 9): Double the downward bow and bring its midpoint 5 cm toward the dock view 建议
        const float BaseSag = .60f, LengthSag = .36f, SideSag = .10f;
        static readonly Color Hemp = new Color32(223, 161, 85, 255); // median sRGB of the four C13 rope coils

        // 12-12 (QQ, review round 8): Use the dock's existing light signal and the shared soft additive stamp.
        static readonly int Lamplight = Shader.PropertyToID("_LingmuLamplight");
        static readonly int Wetness = Shader.PropertyToID("_LingmuWetness");
        // 12-12 (QR, review round 9): Use amber #ffad4e for the soft pool and the smaller glass highlight 建议
        static readonly Color LanternColor = new Color32(0xff, 0xad, 0x4e, 255);
        MeshRenderer halo, core;
        Transform lanternFrame;
        Vector3 lanternLocal, lanternHalfSize;
        Camera eye;
        float lastLamplight;

        // 12-12 (QQ, review round 8): The dock stays still while the ship moves vertically. Cache the tube and deck interval once.
        Mesh tube;
        GameObject line;
        readonly Vector3[] vertices = new Vector3[(Segments + 1) * Sides];
        readonly Vector3[] normals = new Vector3[(Segments + 1) * Sides];
        readonly Vector2[] circle = new Vector2[Sides];
        Vector3 rest, shipEnd, bollard, side;
        float phase, deckEnter, deckExit, deckFloor;

        public static AirshipMooring Attach(GameObject ship, GameObject dock)
        {
            if (!ship || !dock) return null;
            var m = ship.GetComponent<AirshipMooring>();
            if (!m) m = ship.AddComponent<AirshipMooring>();
            return m.Init(dock) ? m : null;
        }

        // 12-12 (QQ, review round 8): Use the original FBX bounds on both berths, excluding contact shadows and runtime trim.
        static MeshFilter Body(GameObject root)
        {
            MeshFilter body = null;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh && (!body || mf.sharedMesh.vertexCount > body.sharedMesh.vertexCount)) body = mf;
            return body;
        }

        // 12-12 (QQ, review round 8): Keep C13's registered shore-to-tip mesh X (OutdoorFixture.LanternBracket), Blender Y across and Blender Z up (-mesh Z).
        static Vector3 At(MeshFilter body, float meshX, float blenderY, float blenderZ)
        {
            var b = body.sharedMesh.bounds;
            return body.transform.TransformPoint(new Vector3(Mathf.Lerp(b.min.x, b.max.x, meshX),
                Mathf.Lerp(b.min.y, b.max.y, blenderY), Mathf.Lerp(b.max.z, b.min.z, blenderZ)));
        }

        // 12-12 (QQ, review round 8): C05 samples are Blender X (side), Y (length), Z (up). The importer mirrors X: frac_unity_x = 1 - frac_blender_x.
        static Vector3 ShipAt(MeshFilter ship, float blenderX, float blenderY, float blenderZ) =>
            At(ship, 1f - blenderX, blenderY, blenderZ);

        // 12-12 (QR, review round 9): Share C13's measured post centres with the follower. They have no separate colliders.
        static Vector3 BollardFoot(MeshFilter pier, bool far) => far
            ? At(pier, .86642f, .86738f, .29167f) : At(pier, .85384f, .13453f, .29167f);

        // 12-12 (QR, review round 9): Cache narrow spans of the baked post, hanging lanterns and wraps. Allow for their painted rims 建议
        internal static void DockPosts(GameObject dock, System.Collections.Generic.List<(Vector3 foot, Vector3 top, float radius)> posts)
        {
            var pier = Body(dock);
            if (!pier) return;
            posts.Add((At(pier, .07f, .645f, .32f), At(pier, .07f, .645f, .90f), .085f));
            posts.Add((At(pier, .04f, .365f, .50f), At(pier, .04f, .365f, .75f), .12f));
            posts.Add((At(pier, .32f, .65f, .70f), At(pier, .32f, .65f, .95f), .12f));
            posts.Add((BollardFoot(pier, false), At(pier, .85384f, .13453f, .478f), .19f));
            posts.Add((BollardFoot(pier, true), At(pier, .86642f, .86738f, .499f), .19f));
        }

        bool Init(GameObject dock)
        {
            // 12-12 (QQ, review round 8): Reattaching a ship must not duplicate its rope or enlarge its measured bounds.
            if (tube) return true;
            var pier = Body(dock);
            var ship = Body(gameObject);
            if (!pier || !ship) return false;
            rest = transform.position;
            phase = (rest.x * .37f + rest.z * .21f) % 6.28f;

            // 12-12 (QR, review round 9): Keep the original tip plank anchors shared with the post visibility test.
            var a = BollardFoot(pier, false);
            var b = BollardFoot(pier, true);
            var center = ShipAt(ship, .5f, .5f, .5f);
            bollard = (a - center).sqrMagnitude < (b - center).sqrMagnitude ? a : b;
            bollard += Vector3.up * .15f; // .15 m above boards 建议

            // 12-12 (QQ, review round 8): Intersect the measured bow and stern with the existing rail height, then bury the tip in the nearer end.
            var bow = ShipAt(ship, .49294f, .13845f, .24f);
            var stern = ShipAt(ship, .49358f, .69236f, .24f);
            var rail = (bow - bollard).sqrMagnitude < (stern - bollard).sqrMagnitude ? bow : stern;
            var end = Vector3.MoveTowards(rail, (bow + stern) * .5f, .06f); // .06 m 建议
            shipEnd = transform.InverseTransformPoint(end);
            var outward = Vector3.ProjectOnPlane(end - bollard, Vector3.up).normalized;
            float across = pier.transform.TransformVector(Vector3.up * pier.sharedMesh.bounds.size.y).magnitude;
            // 12-12 (QQ, review round 8): Assume a round post with the wooden radius measured at wrap height, then enter the outer rope strand.
            bollard += outward * (across * .0963f + .02f); // radius / across .0963 建议, strand offset .02 m 建议
            // 12-12 (QR, review round 9): Both east berths face the southwest dock camera. Keep the bow fixed when the player orbits.
            side = outward == Vector3.zero ? Vector3.back : Vector3.Cross(Vector3.up, outward);

            CacheDeck(pier, end);
            MakeTube(end - bollard);
            MakeLantern(ship);
            return true;
        }

        // 12-12 (QQ, review round 8): Clip the horizontal run to the measured plank rectangle, padded by the tube radius.
        void CacheDeck(MeshFilter pier, Vector3 end)
        {
            const float Left = .00879f, Right = 1f, Near = .17421f, Far = .85088f, Top = .32995f;
            var deck = new Bounds(At(pier, Left, Near, Top), Vector3.zero);
            deck.Encapsulate(At(pier, Right, Far, Top));
            deck.Encapsulate(At(pier, Left, Far, Top));
            deck.Encapsulate(At(pier, Right, Near, Top));
            deck.Expand(Diameter);
            // 12-12 (QR, review round 9): The lateral Bézier term peaks at half SideSag. Pad both sides before clipping the straight run.
            deck.Expand(new Vector3(Mathf.Abs(side.x), 0, Mathf.Abs(side.z)) * SideSag);
            deckFloor = deck.max.y - bollard.y;
            var start = bollard;
            start.y = end.y = deck.center.y;
            float Entry(Vector3 from, Vector3 to)
            {
                if (deck.Contains(from)) return 0;
                var delta = to - from;
                return deck.IntersectRay(new Ray(from, delta), out float distance) && distance < delta.magnitude
                    ? distance / delta.magnitude : 1;
            }
            // Horizontal Bézier progress is u = 2kt + (1-2k)t². Use the positive root without subtracting nearly equal values.
            float Parameter(float u) => u / (ControlAlong + Mathf.Sqrt(ControlAlong * ControlAlong + (1 - 2 * ControlAlong) * u));
            deckEnter = Parameter(Entry(start, end));
            deckExit = Parameter(1 - Entry(end, start));
        }

        // 12-12 (QQ, review round 8): Use the requested slack unless the continuous curve would intersect a plank between rings.
        Vector3 Control(Vector3 end)
        {
            // 12-12 (QR, review round 9): Bend the middle toward the near side, keeping both measured attachments fixed.
            var c = end * ControlAlong + Vector3.down * (BaseSag + LengthSag * end.magnitude) + side * SideSag;
            if (deckEnter > deckExit) return c;
            // B is the local origin above the boards. The strongest lower bound on C occurs at this t or a clipped endpoint.
            float a = Mathf.Sqrt(Mathf.Max(0, -deckFloor));
            float b = Mathf.Sqrt(Mathf.Max(0, end.y - deckFloor));
            float t = b > 0 ? Mathf.Clamp(a / (a + b), deckEnter, deckExit) : deckExit;
            if (t > 0 && t < 1) c.y = Mathf.Max(c.y, (deckFloor - t * t * end.y) / (2 * t * (1 - t)));
            return c;
        }

        // 12-12 (QQ, review round 8): Keep PropFx.Piece's shared matte URP Lit material and tint. Its shader has no vertex-colour input.
        void MakeTube(Vector3 end)
        {
            line = PropFx.Piece(null, "mooring line", bollard, Vector3.one, Hemp);
            // 12-12 (QQ, review round 8): A sibling keeps OutdoorFixture.Start from counting the rope as dock geometry and repainting its hemp.
            line.transform.SetParent(transform.parent, true);
            line.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            tube = new Mesh { name = "mooring hemp" };
            tube.MarkDynamic();
            for (int j = 0; j < Sides; j++)
            {
                float angle = 2 * Mathf.PI * j / Sides;
                circle[j] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            WriteTube(end);
            var indices = new int[Segments * Sides * 6];
            int k = 0;
            for (int i = 0; i < Segments; i++)
                for (int j = 0; j < Sides; j++)
                {
                    int a = i * Sides + j, b = i * Sides + (j + 1) % Sides;
                    indices[k++] = a; indices[k++] = b; indices[k++] = a + Sides;
                    indices[k++] = b; indices[k++] = b + Sides; indices[k++] = a + Sides;
                }
            tube.SetTriangles(indices, 0, false);
            // 12-12 (QQ, review round 8): Bound the full swell once, including any lifted control, so the moving mesh can still be culled.
            var low = end - Vector3.up * Swell;
            var high = end + Vector3.up * Swell;
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            bounds.Encapsulate(low); bounds.Encapsulate(high);
            // 12-12 (QR, review round 9): Include the sideways bow at the lowest point of the ship's swell.
            bounds.Encapsulate(low * ControlAlong + Vector3.down * (BaseSag + LengthSag * low.magnitude) + side * SideSag);
            bounds.Encapsulate(Control(low)); bounds.Encapsulate(Control(high));
            bounds.Expand(Diameter);
            tube.bounds = bounds;
            line.GetComponent<MeshFilter>().sharedMesh = tube;
        }

        void WriteTube(Vector3 end)
        {
            var c = Control(end);
            // 12-12 (QR, review round 9): The curve plane now tilts. Its normal stays perpendicular to every tangent along the tube.
            var radial = Vector3.Cross(end, c).normalized;
            if (radial == Vector3.zero) radial = side;
            for (int i = 0; i <= Segments; i++)
            {
                float t = (float)i / Segments, u = 1 - t;
                var middle = 2 * u * t * c + t * t * end;
                var tangent = u * c + t * (end - c);
                // 12-12 (QR, review round 9): Keep the hemp cross-section round through the dip.
                var across = Vector3.Cross(tangent, radial).normalized;
                for (int j = 0; j < Sides; j++)
                {
                    int index = i * Sides + j;
                    // 12-12 (QR, review round 9): Use the tilted frame for both positions and smooth normals.
                    var normal = radial * circle[j].x + across * circle[j].y;
                    normals[index] = normal;
                    vertices[index] = middle + normal * (Diameter * .5f);
                }
            }
            tube.SetVertices(vertices, 0, vertices.Length, MeshUpdateFlags.DontRecalculateBounds);
            tube.SetNormals(normals, 0, normals.Length, MeshUpdateFlags.DontRecalculateBounds);
        }

        // 12-12 (QR, review round 9): Centre on the measured glass between roof and foot. C05 uses one non-readable mesh and atlas.
        void MakeLantern(MeshFilter ship)
        {
            var mat = Resources.Load<Material>("Materials/FxAdd");
            if (!mat) return;
            lanternFrame = ship.transform;
            // 12-12 (QR, review round 9): Aim at the pane centre while keeping the full box clearance for oblique views.
            var center = ShipAt(ship, .492f, .039f, .2685f);
            lanternLocal = lanternFrame.InverseTransformPoint(center);
            var size = Vector3.Scale(ship.sharedMesh.bounds.size, new Vector3(.192850f, .098681f, .156089f));
            lanternHalfSize = new Vector3(lanternFrame.TransformVector(Vector3.right * size.x).magnitude,
                lanternFrame.TransformVector(Vector3.up * size.y).magnitude, lanternFrame.TransformVector(Vector3.forward * size.z).magnitude) * .5f;
            // 12-12 (QR, review round 9): Halve the halo to 1.2 box widths so the wood remains visible 建议
            float width = 2 * lanternHalfSize.x * 1.2f;
            halo = FogSmoke.Quad(null, "gondola lantern glow", mat);
            halo.transform.position = center;
            halo.transform.localScale = new Vector3(width, width, 1);
            halo.transform.SetParent(lanternFrame, true);
            // 12-12 (QR, review round 9): Share the facing transform and FxAdd falloff, with the core at 55% of the halo width 建议
            core = FogSmoke.Quad(halo.transform, "gondola lantern core", mat);
            core.transform.localScale = new Vector3(.55f, .55f, 1);
            halo.enabled = core.enabled = false;
            UpdateLantern();
        }

        // 12-12 (QQ, review round 8): Recover GameSession's dock-lamp time curve from its wet-day floor, so rain alone cannot light this lantern.
        void UpdateLantern()
        {
            if (!halo) return;
            float wetFloor = .34f * Shader.GetGlobalFloat(Wetness); // mirrored from GameSession.OutdoorLight
            float night = Mathf.InverseLerp(wetFloor, 1, Shader.GetGlobalFloat(Lamplight));
            // 12-12 (QR, review round 9): Bring the glass up gently by dusk (0.36 → 0.648) while keeping wet daylight dark 建议
            night = Mathf.SmoothStep(0, 1, Mathf.Sqrt(night));
            if (night > 0 && (!eye || !eye.isActiveAndEnabled)) eye = Camera.main;
            // 12-12 (QR, review round 9): Both renderers must turn off in daylight.
            halo.enabled = core.enabled = night > 0 && eye && eye.isActiveAndEnabled;
            if (!halo.enabled) return;

            // 12-12 (QQ, review round 8): Project the box centre onto its camera-facing surface so its opaque baked panes cannot hide the glow.
            var center = lanternFrame.TransformPoint(lanternLocal);
            var view = eye.orthographic ? -eye.transform.forward : (eye.transform.position - center).normalized;
            var localView = lanternFrame.InverseTransformDirection(view);
            float depth = Mathf.Abs(localView.x) * lanternHalfSize.x + Mathf.Abs(localView.y) * lanternHalfSize.y +
                Mathf.Abs(localView.z) * lanternHalfSize.z;
            halo.transform.SetPositionAndRotation(center + view * depth, Quaternion.LookRotation(-view, eye.transform.up));
            // 12-12 (QQ, review round 8): Reuse PropFx's property block and submit a tint only when the dock's light level changes.
            if (night != lastLamplight)
            {
                var tint = LanternColor;
                // 12-12 (QR, review round 9): Limit the soft surround to 32% so the wood grain reads 建议
                tint.a = .32f * night;
                PropFx.Tint(halo, tint);
                // 12-12 (QR, review round 9): Add 46% only at the glass for a combined 78% peak 建议
                tint.a = .46f * night;
                PropFx.Tint(core, tint);
                lastLamplight = night;
            }
        }

        // 12-12 (QR, review round 9): Move the ship, line and lantern together before coroutine captures.
        void Update()
        {
            if (!tube) return;
            transform.position = rest + Vector3.up * (Swell * Mathf.Sin(Time.time * 2 * Mathf.PI * SwellHz + phase));
            WriteTube(transform.TransformPoint(shipEnd) - bollard);
            UpdateLantern();
        }

        // 12-12 (QQ, review round 8): Release the sibling line, its owned mesh and the ship's halo on detach.
        void OnDestroy()
        {
            if (line) Destroy(line);
            if (tube) Destroy(tube);
            if (halo) Destroy(halo.gameObject);
        }
    }
}
