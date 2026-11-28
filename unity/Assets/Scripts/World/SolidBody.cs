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
        static readonly List<SolidBody> all = new List<SolidBody>();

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
