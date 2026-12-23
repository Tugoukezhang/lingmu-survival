// Trees, bushes and tall grass of the scenes: the imported model keeps its place, size and name; the prop kit (KitMesh.cs, tools/kit)
// draws it. Called by ModelLibrary.Place and once per scene for the prefabs already standing there.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public static class Foliage
    {
        // model names in the scenes (prefab instances) and the ModelLibrary keys
        static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            { "C38-C40_tree_round", "tree" }, { "tree", "tree" }, { "C39_tree_b", "pine" }, { "pine", "pine" },
            { "C41_bush", "bush" }, { "bush", "bush" }, { "C40_shrub_leafy", "shrub" }, { "shrub", "shrub" },
        };

        // 12-05 P14: every tree and pine, for the rustle of leaves near them (Area.Nearby). Felled trees are inactive.
        public static readonly List<Transform> Crowns = new List<Transform>();

        public static string KindOf(string name) => name != null && Names.TryGetValue(name, out var k) ? k : null;

        public static void ApplyScene()
        {
            // Felled home trees can already be inactive when Start runs. They use the same crown when they regrow.
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var kind = KindOf(t.name);
                if (kind != null) Apply(t.gameObject, kind);
            }
        }

        public static void Apply(GameObject root, string kind)
        {
            if (!root || kind == null) return;
            if ((kind == "tree" || kind == "pine") && !Crowns.Contains(root.transform))
            {
                Crowns.RemoveAll(c => !c);
                Crowns.Add(root.transform);
            }
            if (kind is "bush" or "shrub") FromKit(root, kind); else TreeFromKit(root, kind == "pine");
        }

        // 12-23 (Claude, owner: "各个模型的精细度……场景"): bushes come from the prop kit (tools/kit/plants.py). To gather from: berry bushes
        // (library "bush") and patches of tall flowering grass (library "shrub", the grass to mow). Planted in the scenes: hydrangeas, cream roses and
        // daisies. The imported model keeps its place, its size and its name, only its picture is replaced.
        static bool FromKit(GameObject root, string kind)
        {
            if (root.transform.Find("kit")) return true;
            string family = root.name.StartsWith("C4") ? "bush" : kind == "bush" ? "berry" : "glade";
            var box = new Bounds(); bool any = false;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == "contact shadow") continue;
                if (any) box.Encapsulate(r.bounds); else { box = r.bounds; any = true; }
            }
            var at = root.transform.position; int pick = Mathf.Abs(Mathf.FloorToInt(at.x * 7.3f) * 31 + Mathf.FloorToInt(at.z * 5.1f) * 17) % 3;
            if (!any || !KitMesh.Has(family + "_" + pick)) return false;
            if (kind == "bush" && !root.GetComponent<ContactShadow>()) ContactShadow.AddStatic(root, .85f);
            // berry and grass are placed by height, the garden's by width
            float size = family == "bush" ? Mathf.Max(box.size.x, box.size.z) / 1.06f : family == "berry" ? box.size.y / .97f : Mathf.Clamp(box.size.y / .62f, .74f, 1f);   // a patch of grass fills its tile, not the neighbour's
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) if (r.name != "contact shadow") r.enabled = false;
            var g = new GameObject("kit"); g.transform.SetParent(root.transform, false);
            g.transform.SetPositionAndRotation(new Vector3(box.center.x, box.min.y, box.center.z), Quaternion.Euler(0, (at.x * 97 + at.z * 61) % 360, 0));
            g.transform.localScale = Vector3.one * (size / Mathf.Max(1e-4f, Mathf.Abs(root.transform.lossyScale.x)));
            KitMesh.Dress(g, family + "_" + pick);
            return true;
        }

        // 12-23 (Claude, owner: "模型的精细度……场景"): the trees too (tools/kit/trees.py): a trunk on five toes with real boughs, and a crown of leaf
        // umbrellas in tiers. The crown is a child of its own, so that it can sway and so that it steps aside with its trunk (PropOcclusion).
        static bool TreeFromKit(GameObject root, bool pine)
        {
            if (root.transform.Find("kit")) return true;
            var at = root.transform.position; float tall = Mathf.Abs(root.transform.lossyScale.x);      // the imported trees are one unit high
            int pick = Mathf.Abs(Mathf.FloorToInt(at.x * 7.3f) * 31 + Mathf.FloorToInt(at.z * 5.1f) * 17) % (pine ? 2 : 3);
            string wood = (pine ? "pine_" : "tree_") + pick, leaves = (pine ? "crown_pine_" : "crown_") + pick;
            if (!KitMesh.Has(wood) || !KitMesh.Has(leaves)) return false;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) if (r.name != "contact shadow") { r.enabled = false; r.forceRenderingOff = true; }
            var g = new GameObject("kit"); g.transform.SetParent(root.transform, false);
            g.transform.SetPositionAndRotation(at + Vector3.up * (pine ? 0 : .052f * tall), Quaternion.Euler(0, (at.x * 97 + at.z * 61) % 360, 0));
            g.transform.localScale = Vector3.one / (pine ? 3.4f : 3);
            KitMesh.Dress(g, wood);
            var crown = new GameObject("crown"); crown.transform.SetParent(g.transform, false); KitMesh.Dress(crown, leaves);
            return true;
        }
    }
}
