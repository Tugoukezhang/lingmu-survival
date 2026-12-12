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
        const float BaseSag = .30f, LengthSag = .18f;  // .30 m 建议, .18 建议
        static readonly Color Hemp = new Color32(223, 161, 85, 255); // median sRGB of the four C13 rope coils

        // 12-12 (QQ, review round 8): Use the dock's existing light signal and the shared soft additive stamp.
        static readonly int Lamplight = Shader.PropertyToID("_LingmuLamplight");
        static readonly int Wetness = Shader.PropertyToID("_LingmuWetness");
        static readonly Color LanternColor = new Color32(0xff, 0xc9, 0x79, 255); // #ffc979 建议
        MeshRenderer halo;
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

        bool Init(GameObject dock)
        {
            // 12-12 (QQ, review round 8): Reattaching a ship must not duplicate its rope or enlarge its measured bounds.
            if (tube) return true;
            var pier = Body(dock);
            var ship = Body(gameObject);
            if (!pier || !ship) return false;
            rest = transform.position;
            phase = (rest.x * .37f + rest.z * .21f) % 6.28f;

            // 12-12 (QQ, review round 8): The two upper wraps sit over the tip plank. Use its measured top and the ship-facing side.
            const float BoardAtPosts = .29167f; // measured Blender Z fraction at the outer plank
            var a = At(pier, .85384f, .13453f, BoardAtPosts);
            var b = At(pier, .86642f, .86738f, BoardAtPosts);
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
            side = outward == Vector3.zero ? Vector3.right : Vector3.Cross(Vector3.up, outward);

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
            var c = end * ControlAlong + Vector3.down * (BaseSag + LengthSag * end.magnitude);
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
            bounds.Encapsulate(low * ControlAlong + Vector3.down * (BaseSag + LengthSag * low.magnitude));
            bounds.Encapsulate(Control(low)); bounds.Encapsulate(Control(high));
            bounds.Expand(Diameter);
            tube.bounds = bounds;
            line.GetComponent<MeshFilter>().sharedMesh = tube;
        }

        // 12-12 (QQ, review round 8): The line bends in one vertical plane. Its tangent and fixed side give smooth radial normals without mesh readback.
        void WriteTube(Vector3 end)
        {
            var c = Control(end);
            for (int i = 0; i <= Segments; i++)
            {
                float t = (float)i / Segments, u = 1 - t;
                var middle = 2 * u * t * c + t * t * end;
                var tangent = u * c + t * (end - c);
                var across = Vector3.Cross(tangent, side).normalized;
                for (int j = 0; j < Sides; j++)
                {
                    int index = i * Sides + j;
                    var normal = side * circle[j].x + across * circle[j].y;
                    normals[index] = normal;
                    vertices[index] = middle + normal * (Diameter * .5f);
                }
            }
            tube.SetVertices(vertices, 0, vertices.Length, MeshUpdateFlags.DontRecalculateBounds);
            tube.SetNormals(normals, 0, normals.Length, MeshUpdateFlags.DontRecalculateBounds);
        }

        // 12-12 (QQ, review round 8): The box beneath the bow hook has a separate roof and foot. Use their combined bounds, excluding the hook.
        void MakeLantern(MeshFilter ship)
        {
            var mat = Resources.Load<Material>("Materials/FxAdd");
            if (!mat) return;
            lanternFrame = ship.transform;
            var center = ShipAt(ship, .492474f, .049341f, .275872f);
            lanternLocal = lanternFrame.InverseTransformPoint(center);
            var size = Vector3.Scale(ship.sharedMesh.bounds.size, new Vector3(.192850f, .098681f, .156089f));
            lanternHalfSize = new Vector3(lanternFrame.TransformVector(Vector3.right * size.x).magnitude,
                lanternFrame.TransformVector(Vector3.up * size.y).magnitude, lanternFrame.TransformVector(Vector3.forward * size.z).magnitude) * .5f;
            float width = 2 * lanternHalfSize.x * 2.4f; // 2.4 × measured box width 建议
            halo = FogSmoke.Quad(null, "gondola lantern glow", mat);
            halo.transform.position = center;
            halo.transform.localScale = new Vector3(width, width, 1);
            halo.transform.SetParent(lanternFrame, true);
            halo.enabled = false;
        }

        // 12-12 (QQ, review round 8): Recover GameSession's dock-lamp time curve from its wet-day floor, so rain alone cannot light this lantern.
        void UpdateLantern()
        {
            if (!halo) return;
            float wetFloor = .34f * Shader.GetGlobalFloat(Wetness); // mirrored from GameSession.OutdoorLight
            float night = Mathf.InverseLerp(wetFloor, 1, Shader.GetGlobalFloat(Lamplight));
            if (night > 0 && (!eye || !eye.isActiveAndEnabled)) eye = Camera.main;
            halo.enabled = night > 0 && eye && eye.isActiveAndEnabled;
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
                tint.a = night;
                PropFx.Tint(halo, tint);
                lastLamplight = night;
            }
        }

        // 12-12 (QQ, review round 8): Keep the original heave and update only the existing tube streams and lantern.
        void LateUpdate()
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
