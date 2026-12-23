// 2026-12-23 (Claude, owner: "贴图质量……各个模型的精细度", "场景"): the pier and the airship of both islands come from the prop kit
// (tools/kit/harbour.py). The ship is the one of the title painting. Every point that a rope, a light, a ring or a shadow needs is known
// here; before, they were measured as fractions of the imported models' boxes.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public static class HarbourKit
    {
        // The pier runs along z: the shore at +z, the open sky at -z, west at -x, the top of its boards at y = 0.
        internal const float Long = 3.30f, Wide = 1.33f, Step = .045f;                        // the boards lie a step above the lawn
        internal static readonly Vector3 PierLamp = new(-1.035f, 1.255f, 1.26f);              // the glass of its lantern
        internal static readonly Vector3 GangFoot = new(.60f, .014f, -.98f);                  // the gangplank starts here
        static readonly (Vector3 foot, float high, float radius)[] posts =
        {
            (new(-.70f, 0, 1.26f), 1.78f, .085f), (new(-1.035f, 1.02f, 1.26f), .56f, .16f), (new(-.70f, 0, -.10f), 2.02f, .07f),
            (new(.70f, 0, 1.26f), .52f, .075f), (new(.70f, 0, -.10f), .52f, .13f), (new(-.70f, 0, -1.44f), .38f, .14f), (new(.70f, 0, -1.44f), .38f, .14f)
        };
        // The ship looks along +x, its keel at y = 0. It lies at the pier's east side, the bow to the open sky, a little below the boards.
        internal const float Size = 1.15f, Heading = 80;
        static readonly Vector3 berth = new(1.95f, -.34f, -.70f);
        internal static readonly Vector3 BowLamp = new(1.235f, .405f, 0), Hub = new(-1.235f, .355f, 0), Rail = new(.24f, .518f, -.352f);
        // Its two lines: made fast on the pier, made fast on the ship, how far they sag.
        internal static readonly (Vector3 pier, Vector3 ship, float sag)[] Lines =
        {
            (new(.80f, .19f, -1.50f), new(1.085f, .60f, -.03f), .62f), (new(.755f, .355f, -.10f), new(-.93f, .545f, -.255f), .26f)
        };

        // `at` is a point of the ground under the middle of the pier.
        internal static GameObject Pier(Transform parent, string name, Vector3 at)
        {
            var g = KitMesh.Place("pier_0", parent, at + Vector3.up * Step, 0, 1, name); Lantern(g.transform, PierLamp, 1.12f); return g;
        }

        internal static GameObject Ship(Transform parent, string name, Transform pier)
        {
            var root = new GameObject(name).transform;                                        // dressed at the origin, then brought to its berth
            KitMesh.Place("ship_bag", root, Vector3.zero, 0, 1, "envelope"); KitMesh.Place("ship_boat", root, Vector3.zero, 0, 1, "boat");
            KitMesh.Place("ship_glass", root, Vector3.zero, 0, 1, "portholes").GetComponent<MeshRenderer>().sharedMaterial = KitMesh.Glass;
            KitMesh.Place("ship_prop", root, Hub, 0, 1, "propeller").AddComponent<Propeller>(); Lantern(root, BowLamp, .70f);
            root.SetParent(parent, false); root.SetPositionAndRotation(pier.TransformPoint(berth), pier.rotation * Quaternion.Euler(0, Heading, 0)); root.localScale = Vector3.one * Size;
            return root.gameObject;
        }

        static void Lantern(Transform root, Vector3 at, float size)
        {
            var r = KitMesh.Place("lamp_glass", root, root.TransformPoint(at), 0, size, "lantern glass").GetComponent<MeshRenderer>();
            r.sharedMaterial = KitMesh.Lit; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // What can stand between the lens and a face on the pier (CompanionPets).
        internal static void Posts(Transform pier, List<(Vector3 foot, Vector3 top, float radius)> into)
        {
            foreach (var (foot, high, radius) in posts) into.Add((pier.TransformPoint(foot), pier.TransformPoint(foot + Vector3.up * high), radius));
        }
    }

    // Idles in the breeze.
    public sealed class Propeller : MonoBehaviour
    {
        public float speed = 46;                                                              // degrees a second
        void Update() => transform.Rotate(speed * (1 + .35f * Mathf.Sin(Time.time * .7f)) * Time.deltaTime, 0, 0, Space.Self);
    }
}
