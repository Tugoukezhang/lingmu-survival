// Soft collision between the hero and characters (owner 11-23: "the hero walks through things, as if there were no
// collision"): residents and wild pets register a radius; when the hero's next position would overlap one it is pushed
// out to the edge, so the hero slides round them instead of passing through. Buildings, trees and props block whole tiles
// in the walk map (IslandWalkMap); this covers what moves.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public class SolidBody : MonoBehaviour
    {
        public float radius = 0.3f;
        // 12-06: a prop's footprint (tent, chest, campfire): companions keep out of it too, not only the hero
        public bool prop;
        static readonly List<SolidBody> all = new List<SolidBody>();

        public static bool InProp(Vector3 p, float r)
        {
            foreach (var b in all)
            {
                if (!b || !b.prop) continue;
                var c = b.transform.position; float dx = p.x - c.x, dz = p.z - c.z, min = b.radius + r;
                if (dx * dx + dz * dz < min * min) return true;
            }
            return false;
        }

        // Circles of one radius laid along the long side of a model's ground box (shrunk to `share` of it).
        public static void Footprint(Transform model, float share)
        {
            if (!model) return;
            var rs = System.Array.FindAll(model.GetComponentsInChildren<MeshRenderer>(),
                r => r.name != "contact shadow" && !r.GetComponentInParent<FxEmitter>());
            if (rs.Length == 0) return;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            float hx = b.extents.x * share, hz = b.extents.z * share, rad = Mathf.Min(hx, hz), half = Mathf.Max(hx, hz) - rad;
            int n = Mathf.Max(1, Mathf.CeilToInt(half * 2 / Mathf.Max(.05f, rad)) + 1);
            for (int i = 0; i < n; i++)
            {
                float u = n == 1 ? 0 : Mathf.Lerp(-half, half, i / (n - 1f));
                var at = new Vector3(b.center.x + (hx >= hz ? u : 0), b.min.y, b.center.z + (hx >= hz ? 0 : u));
                var go = new GameObject("footprint"); go.transform.SetParent(model, true); go.transform.position = at;
                Add(go, rad).prop = true;
            }
        }

        public static SolidBody Add(GameObject g, float radius)
        {
            var b = g.GetComponent<SolidBody>() ?? g.AddComponent<SolidBody>();
            b.radius = radius;
            return b;
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        // the hero's wanted position, moved out of any body it would overlap (heroR: the hero's own radius)
        public static Vector3 PushOut(Vector3 p, float heroR, System.Func<Vector3, bool> fits)
        {
            foreach (var b in all)
            {
                if (!b) continue;
                var c = b.transform.position;
                var d = new Vector2(p.x - c.x, p.z - c.z);
                float min = b.radius + heroR, len = d.magnitude;
                if (len >= min) continue;
                var dir = len > 1e-4f ? d / len : Vector2.right;
                var q = new Vector3(c.x + dir.x * min, p.y, c.z + dir.y * min);
                if (fits == null || fits(q)) p = q;
                else
                {
                    // audit #26: a wall can block the radial exit while leaving either side clear.
                    var tangent = new Vector3(-dir.y, 0, dir.x) * min;
                    var center = new Vector3(c.x, p.y, c.z);
                    if (fits(center + tangent)) p = center + tangent;
                    else if (fits(center - tangent)) p = center - tangent;
                }
            }
            return p;
        }
    }
}
