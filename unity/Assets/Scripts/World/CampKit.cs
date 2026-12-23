// 2026-12-23 (Claude, owner: "贴图质量……各个模型的精细度"): the hero's camp comes from the prop kit (tools/kit/camp.py): tent, chests, shipping bin,
// seed stall, letter box, hearth, plot sign, fence, feeding bowl. An imported model stays in the scene as the root with its name, its size and
// everything that hangs on it (labels, footprints, contact shadows and flames look it up by name); only its picture is replaced.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public static class CampKit
    {
        // Pieces look towards -z, which is where the player stands: yaw 0 for everything that faced him before.
        internal static GameObject Put(Transform root, string piece, float size, float yaw = 0)
        {
            if (!root || root.Find("kit") || !KitMesh.Has(piece)) return null;
            var box = Hide(root); if (box.size.y <= 0) return null;
            var g = KitMesh.Place(piece, root, new Vector3(box.center.x, box.min.y, box.center.z), yaw, size, "kit");
            Fit(g.transform, root, size); return g;
        }
        internal static void Fit(Transform piece, Transform root, float size) => piece.localScale = Vector3.one * (size / Mathf.Max(1e-4f, Mathf.Abs(root.lossyScale.x)));

        // The imported picture goes, and with it its texture; flames, ground shadows and light pools stay. Returns the space it took.
        // A length of fence keeps its renderers unseen: the contact shadow of each post is measured from them.
        internal static Bounds Hide(Transform root, bool measured = false)
        {
            var box = new Bounds(); bool any = false;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name.EndsWith("shadow") || r.name.EndsWith("pool") || r.GetComponentInParent<FxEmitter>()) continue;
                if (any) box.Encapsulate(r.bounds); else { box = r.bounds; any = true; }
                if (measured) { r.enabled = false; r.forceRenderingOff = true; continue; }
                var filter = r.GetComponent<MeshFilter>(); Object.DestroyImmediate(r); if (filter) Object.DestroyImmediate(filter);
            }
            return box;
        }

        // The camp in the home scene. Called before footprints are laid and before any Start() measures the props.
        internal static void Home()
        {
            var props = GameObject.Find("Props"); if (!props) return; var p = props.transform;
            Put(p.Find("C07_tent"), "tent_0", 1.02f);
            Put(p.Find("C11_shipbox"), "shipbox_0", .94f);
            Put(p.Find("C12_seedstand"), "seedstand_0", .98f);
            Put(p.Find("C15_campfire_lit"), "hearth_0", 1.10f);
            var store = p.Find("C10_storage");
            if (store && !store.Find("kit") && KitMesh.Has("chest_0_base"))
            {
                var box = Hide(store); var kit = new GameObject("kit").transform; kit.SetParent(store, false);
                kit.SetPositionAndRotation(new Vector3(box.center.x, box.min.y, box.center.z), Quaternion.identity); Fit(kit, store, .86f);
                store.gameObject.AddComponent<LidSwing>().lid = Chest(kit, 0);
            }
            Fence(p.Find("expansion fence")); Lot(p.Find("expansion props"));
        }

        // Box and lid of a chest under one root; returns the lid, which turns about the hinge at the back.
        internal const float ChestHigh = .36f, ChestTall = .62f, ChestDeep = .58f, ChestWide = .86f, LidOpen = 104;
        internal static Transform Chest(Transform root, int kind)
        {
            KitMesh.Dress(PropFx.Child(root, "base", Vector3.zero).gameObject, $"chest_{kind}_base");
            var lid = PropFx.Child(root, "lid", new Vector3(0, ChestHigh - .002f, ChestDeep / 2)); KitMesh.Dress(lid.gameObject, $"chest_{kind}_lid"); return lid;
        }

        // A treasure chest on an expedition island.
        internal static ChestProp Treasure(Transform parent, Vector3 at, float size)
        {
            var g = new GameObject("chest"); g.transform.SetParent(parent, false); g.transform.SetPositionAndRotation(at, Quaternion.identity); g.transform.localScale = Vector3.one * size;
            Chest(g.transform, 1); ContactShadow.AddStatic(g, .85f); return g.AddComponent<ChestProp>();
        }

        // Each imported length starts at its post. The rails of the kit are welded into one mesh; the gate keeps its own, it goes when the plot is bought.
        static void Fence(Transform fence)
        {
            if (!fence || fence.Find("kit") || !KitMesh.Has("rail_0")) return;
            var parts = new List<(string, Matrix4x4)>(); int n = 0;
            foreach (Transform length in fence)
            {
                var box = Hide(length, measured: true); if (box.size.y <= 0) continue;
                var foot = length.position; foot.y = box.min.y; var way = Vector3.ProjectOnPlane(box.center - foot, Vector3.up); float run = Mathf.Max(box.size.x, box.size.z);
                if (way.sqrMagnitude < .01f) continue;
                var turn = Quaternion.FromToRotation(Vector3.right, way.normalized); var at = foot + way.normalized * .5f; string piece = "rail_" + n++ % 3; float scale = Mathf.Clamp(run - .03f, .9f, 1.1f);
                if (length.name == "expansion gate") { var g = KitMesh.Place(piece, length, at, 0, 1, "kit"); g.transform.rotation = turn; Fit(g.transform, length, scale); }
                else parts.Add((piece, Matrix4x4.TRS(at, turn, Vector3.one * scale)));
            }
            var frame = new GameObject("kit"); frame.transform.SetParent(fence, false); frame.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            KitMesh.Weld(frame, parts.ToArray());
        }

        // The plot for sale: the board with its little roof, and stones that are stones.
        static void Lot(Transform lot)
        {
            if (!lot || lot.Find("kit") || !KitMesh.Has("plotsign_0")) return;
            var face = lot.Find("sign face"); int n = 0;
            foreach (Transform t in lot)
            {
                bool stone = t.name == "lot stone"; if (!stone && !t.name.StartsWith("sign ")) continue;
                var box = Hide(t); if (!stone || box.size.y <= 0) continue;
                var g = KitMesh.Place("cobble_" + n % 4, t, new Vector3(box.center.x, box.min.y + .02f, box.center.z), n++ * 77, 1, "kit"); var s = t.lossyScale; float k = .62f * Mathf.Max(box.size.x, box.size.z);
                g.transform.localScale = new Vector3(k / Mathf.Max(1e-4f, Mathf.Abs(s.x)), k / Mathf.Max(1e-4f, Mathf.Abs(s.y)), k / Mathf.Max(1e-4f, Mathf.Abs(s.z)));
            }
            if (face) KitMesh.Place("plotsign_0", lot, new Vector3(face.position.x, face.position.y - .76f, face.position.z + .024f), 0, 1, "kit");
        }

        // The letter box: a small house on a post. Its flag stands up while a letter waits.
        internal static MailFlag LetterBox(Transform root)
        {
            const float size = .90f;
            var house = KitMesh.Place("mailbox_0", root, root.position, 0, size, "house"); var flag = KitMesh.Place("mailbox_flag", house.transform, house.transform.TransformPoint(new Vector3(.168f, .765f, .045f)), 0, 1, "flag");
            var post = root.gameObject.AddComponent<MailFlag>(); post.flag = flag.transform; return post;
        }
    }

    // The lid of the store chest: it stands open while the hero looks into it.
    public sealed class LidSwing : MonoBehaviour
    {
        public Transform lid; public bool open; float t;
        void Update()
        {
            float to = open ? 1 : 0; if (t == to || !lid) return;
            t = Mathf.MoveTowards(t, to, Time.unscaledDeltaTime / (open ? .36f : .30f)); float x = t - 1;
            lid.localRotation = Quaternion.Euler(CampKit.LidOpen * (open ? 1 + 2.4f * x * x * x + 1.4f * x * x : t * t * (3 - 2 * t)), 0, 0);      // it swings a little past its stop
        }
    }

    public sealed class MailFlag : MonoBehaviour
    {
        public Transform flag; public System.Func<bool> waiting; float t = -1, look;
        void Update()
        {
            if (Time.unscaledTime < look && (t == 0 || t == 1)) return;
            bool up = waiting == null || waiting(); look = Time.unscaledTime + .5f;
            t = t < 0 ? up ? 1 : 0 : Mathf.MoveTowards(t, up ? 1 : 0, Time.unscaledDeltaTime / .32f); float e = t * t * (3 - 2 * t);
            flag.localRotation = Quaternion.Euler(-100 * (1 - e) - 9 * Mathf.Sin(t * Mathf.PI * 2) * (1 - t), 0, 0);
        }
    }
}
