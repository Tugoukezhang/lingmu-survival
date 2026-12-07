// 12-07 night (GPT review 4: "the deck leads past the basket into open sky; neither wrapped bollard connects to the ship. It
// reads as passing rather than berthed"; Antigravity surveyed the placement): the berthed airship rides a slow, small swell
// and one short hemp line runs from the gondola's near end, sagging a little, to the dock bollard nearest the ship. The
// line is re-laid every frame so both ends follow the swell. Cubes, not cylinders: 7 thin pieces, 84 triangles.
using UnityEngine;

namespace Lingmu.World
{
    public sealed class AirshipMooring : MonoBehaviour
    {
        const int Segments = 7;
        // 12-08 (QL, Antigravity round 6 #7: "the mooring line reads as a straight grey iron rod"): under the pale sky fill the
        // light hemp went grey, and the steep run hid its sag. A deeper, warmer hemp, a little thicker, sagging about twice as far 建议
        // QM (both round-7 reviews: "still almost straight rather than slack"): the line falls steeply, so sag hardly bends it on
        // screen; it hangs a good deal slacker, and thicker 建议
        const float Swell = .045f, SwellHz = .32f, Thick = .06f, Sag = .55f;    // 建议 (first render: .032 read as a hair)
        static readonly Color Hemp = new Color(.62f, .45f, .27f);              // 建议: between the balloon's netting and the bollard rope

        Vector3 rest, shipEnd, bollard;
        Transform[] pieces;
        float phase;

        // ship: the airship root; dock: a C13 dock root (its largest mesh keeps Blender's axes: along = x from the shore,
        // across = y, up = -z; see OutdoorFixture.LanternBracket)
        public static AirshipMooring Attach(GameObject ship, GameObject dock)
        {
            if (!ship || !dock) return null;
            var m = ship.GetComponent<AirshipMooring>();
            if (!m) m = ship.AddComponent<AirshipMooring>();
            return m.Init(dock) ? m : null;
        }

        bool Init(GameObject dock)
        {
            MeshFilter body = null;
            foreach (var mf in dock.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh && (!body || mf.sharedMesh.vertexCount > body.sharedMesh.vertexCount)) body = mf;
            var rs = GetComponentsInChildren<Renderer>();
            if (!body || rs.Length == 0) return false;
            var mb = body.sharedMesh.bounds;
            Vector3 At(float along, float across, float up) => body.transform.TransformPoint(new Vector3(
                Mathf.Lerp(mb.min.x, mb.max.x, along), Mathf.Lerp(mb.min.y, mb.max.y, across), Mathf.Lerp(mb.max.z, mb.min.z, up)));
            var sb = rs[0].bounds; foreach (var r in rs) sb.Encapsulate(r.bounds);
            Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
            // the two wrapped bollards stand at the outer end, one each side: the one nearer the ship takes the line 建议
            Vector3 a = At(.86f, .1f, 0), b = At(.86f, .9f, 0);
            bollard = (Flat(a) - Flat(sb.center)).sqrMagnitude < (Flat(b) - Flat(sb.center)).sqrMagnitude ? a : b;
            // the boards lie .58–.64 m above the pilings' foot (HomeArea.OpenPier); the wrapped rope a hand above them 建议
            bollard.y += .61f + .15f;
            // the gondola hangs under the middle of the balloon: its near end, at rail height 建议
            var toward = Flat(bollard) - Flat(sb.center);
            var dir = toward.sqrMagnitude > 1e-4f ? toward.normalized : Vector2.left;
            float reach = .27f * Mathf.Max(sb.size.x, sb.size.z);
            var end = new Vector3(sb.center.x + dir.x * reach, sb.min.y + .24f * sb.size.y, sb.center.z + dir.y * reach);
            rest = transform.position; shipEnd = transform.InverseTransformPoint(end);
            phase = (rest.x * .37f + rest.z * .21f) % 6.28f;
            var root = new GameObject("mooring line").transform; root.SetParent(transform.parent, true);
            pieces = new Transform[Segments];
            for (int i = 0; i < Segments; i++)
            {
                var g = PropFx.Piece(root, "mooring line", Vector3.zero, Vector3.one, Hemp);
                g.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pieces[i] = g.transform;
            }
            LateUpdate();
            return true;
        }

        void LateUpdate()
        {
            if (pieces == null) return;
            transform.position = rest + Vector3.up * (Swell * Mathf.Sin(Time.time * 6.2832f * SwellHz + phase));
            var a = transform.TransformPoint(shipEnd);
            Vector3 P(float t) => Vector3.Lerp(a, bollard, t) + Vector3.down * (Sag * 4 * t * (1 - t));
            for (int i = 0; i < Segments; i++)
            {
                Vector3 p0 = P(i / (float)Segments), p1 = P((i + 1) / (float)Segments), d = p1 - p0;
                if (d.sqrMagnitude < 1e-6f) continue;
                pieces[i].SetPositionAndRotation((p0 + p1) * .5f, Quaternion.LookRotation(d, Vector3.up));
                pieces[i].localScale = new Vector3(Thick, Thick, d.magnitude + Thick * .6f);
            }
        }

        void OnDestroy()
        {
            if (pieces != null && pieces.Length > 0 && pieces[0]) Destroy(pieces[0].parent.gameObject);
        }
    }
}
