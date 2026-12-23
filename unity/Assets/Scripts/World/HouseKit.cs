// 2026-12-23 (Claude, owner: "贴图质量……各个模型的精细度", "场景"): the houses come from the prop kit (tools/kit/houses.py). The cottage is the one of the
// title painting. As in CampKit the imported model stays in the scene as a root with its name (occlusion, labels and smoke look it up by name);
// its picture goes, and the dark box that once closed the slits between its logs with it.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public static class HouseKit
    {
        // Places in the cottage's own frame (houses.py): the front looks to -z, the doorway is at x = 0.
        static readonly Vector3 lamp = new(-.86f, 1.245f, -1.47f), flue = new(.70f, 4.08f, .42f), hinge = new(.382f, 0, -1.195f), tub = new(-1.24f, 0, -1.44f);
        internal static readonly Vector3 DoorStep = new(0, 0, -1.60f);

        internal static Transform Cottage(HomeIslandLayout layout)
        {
            var root = GameObject.Find("Props")?.transform.Find("C01_bld_cottage"); if (!root || root.Find("kit") || !KitMesh.Has("cottage_0")) return null;
            var box = CampKit.Hide(root); if (box.size.y <= 0) return null;
            var r = layout.CottageRect; var at = HomeIslandLayout.TileToWorld(r.x + r.w / 2f - .5f, r.y + r.h / 2f - .5f); at.y = box.min.y;
            var kit = new GameObject("kit").transform; kit.SetParent(root, false); kit.SetPositionAndRotation(at, Quaternion.identity); CampKit.Fit(kit, root, 1);
            Transform Part(string piece, string name, Transform parent, Vector3 p) => KitMesh.Place(piece, parent, kit.TransformPoint(p), 0, 1, name).transform;
            Part("cottage_0", "house", kit, Vector3.zero); Glaze(Part("cottage_glass", "windows", kit, Vector3.zero)); Part("cottage_tub", "flower barrel", kit, tub);
            Lantern(kit, lamp, 1.05f); var smoke = new GameObject("chimney").transform; smoke.SetParent(kit, false); smoke.localPosition = flue;
            // the door really swings (DoorProp turns the hinge)
            var way = new GameObject("doorway").transform; way.SetParent(kit, false); way.localPosition = DoorStep; way.localRotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            var pivot = new GameObject("hinge").transform; pivot.SetParent(way, false); pivot.SetPositionAndRotation(kit.TransformPoint(hinge), kit.rotation);
            Glaze(Part("cottage_pane", "door window", Part("cottage_door", "door", pivot, hinge), hinge));
            if (Application.isPlaying)
            {
                way.gameObject.AddComponent<DoorProp>().panelHinge = pivot;
                // what stands out of the tiles the house blocks: the lean-to and the barrel
                foreach (var (x, z, wide) in new[] { (1.98f, -.42f, .36f), (1.98f, .25f, .36f), (1.98f, .92f, .36f), (tub.x, tub.z, .33f) })
                {
                    var foot = new GameObject("house footprint").transform; foot.SetParent(kit, false); foot.localPosition = new Vector3(x, 0, z); SolidBody.Add(foot.gameObject, wide).prop = true;
                }
            }
            return kit;
        }

        // ---- the town ----------------------------------------------------------------------------------------------------------------
        // Everything below is said in the frame of the house: its front looks to -z. The lab stands with its back to the camera's side of the
        // plaza, so its frame is turned by half a circle.
        readonly struct Home
        {
            public readonly string root, piece; public readonly float yaw; public readonly Vector3 lamp, flue; public readonly Vector3[] bells; public readonly Vector3[] feet;   // feet: x, z, radius
            public Home(string root, string piece, float yaw, Vector3 lamp, Vector3 flue, Vector3[] bells, Vector3[] feet) { this.root = root; this.piece = piece; this.yaw = yaw; this.lamp = lamp; this.flue = flue; this.bells = bells; this.feet = feet; }
        }
        static readonly Dictionary<string, Home> homes = new()
        {
            ["bld_shop_granny"] = new Home("C02_bld_shop_granny", "shop", 0, new(-1.66f, 1.36f, -1.66f), new(-1.36f, 3.95f, .62f), new Vector3[] { new(-2.04f, 1.83f, -1.70f), new(1.94f, 1.83f, -1.70f) },
                new Vector3[] { new(.55f, -1.60f, .30f), new(1.16f, -1.60f, .30f), new(1.68f, -1.66f, .30f), new(-1.62f, -1.62f, .18f) }),
            ["bld_workshop"] = new Home("C03_bld_workshop", "workshop", 0, new(-1.66f, 1.38f, -1.66f), new(-1.16f, 4.31f, .55f), new Vector3[] { new(-2.20f, 1.76f, -1.52f), new(1.34f, 1.76f, -1.52f) },
                new Vector3[] { new(-1.70f, -1.58f, .30f) }),
            ["bld_lab"] = new Home("C04_bld_lab", "lab", 180, new(-.999f, 1.40f, -1.663f), Vector3.zero, new Vector3[] { new(.86f, 1.97f, -1.47f), new(1.68f, 1.97f, -.30f) },
                new Vector3[] { new(0, -1.80f, .85f), new(1.36f, -1.76f, .22f) }),
        };
        static readonly Dictionary<string, Vector3[]> hooks = new();

        // Called from TownArea.Awake: before footprints, contact shadows, light pools and occlusion measure the props.
        internal static void Town()
        {
            var props = GameObject.Find("Props"); if (!props) return;
            foreach (var h in Game.TownArea.Houses)
            {
                if (!homes.TryGetValue(h.model, out var home) || !KitMesh.Has(home.piece + "_0")) continue;
                var root = props.transform.Find(home.root); if (!root || root.Find("kit")) continue;
                var box = CampKit.Hide(root); if (box.size.y <= 0) continue;
                var at = HomeIslandLayout.TileToWorld(h.x + h.w / 2f - .5f, h.y + h.h / 2f - .5f); at.y = box.min.y;
                var kit = new GameObject("kit").transform; kit.SetParent(root, false); kit.SetPositionAndRotation(at, Quaternion.Euler(0, home.yaw, 0)); CampKit.Fit(kit, root, 1);
                KitMesh.Place(home.piece + "_0", kit, at, home.yaw, 1, "house"); Glaze(KitMesh.Place(home.piece + "_glass", kit, at, home.yaw, 1, "windows").transform);
                Lantern(kit, home.lamp, 1);
                if (home.flue != Vector3.zero) { var smoke = new GameObject("chimney").transform; smoke.SetParent(kit, false); smoke.localPosition = home.flue; }
                if (Application.isPlaying) foreach (var f in home.feet)
                {
                    var foot = new GameObject("house footprint").transform; foot.SetParent(kit, false); foot.localPosition = new Vector3(f.x, 0, f.y); SolidBody.Add(foot.gameObject, f.z).prop = true;
                }
                hooks[h.model] = System.Array.ConvertAll(home.bells, kit.TransformPoint);
            }
            Fountain(props.transform.Find("C06_fountain")); Lamps();
        }

        // Where the wind chimes hang under the eaves of a house, in the world; null while the imported model stands there.
        internal static Vector3[] Hooks(string model) => hooks.TryGetValue(model, out var at) ? at : null;

        static void Fountain(Transform root)
        {
            if (!root || root.Find("kit") || !KitMesh.Has("fountain_0")) return;
            var pool = root.GetComponentInChildren<WaterDisc>(true); if (!pool) return;
            var at = pool.transform.position; bool any = false; float low = at.y;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool inPool = r.transform.IsChildOf(pool.transform); if (inPool && !(r.name.StartsWith("喷口") || r.name == "石座")) continue;     // the water stays
                if (r.name.EndsWith("shadow")) continue;
                if (!inPool) { low = any ? Mathf.Min(low, r.bounds.min.y) : r.bounds.min.y; any = true; }
                var filter = r.GetComponent<MeshFilter>(); Object.DestroyImmediate(r); if (filter) Object.DestroyImmediate(filter);
            }
            at.y = low; var g = KitMesh.Place("fountain_0", root, at, 0, 1, "kit"); Fit(g.transform, root); hasFountain = true;
        }
        // A bridge of the kit over the clouds, 4.325 m long, its near end at `start`; the shapeless stones of the far bank become an island of the kit.
        // `along` is the way over. The imported bridge stays as a root with its name; its picture goes.
        internal const float SpanLong = 4.325f;
        internal static void Span(Transform bridge, Vector3 start, Vector3 along, bool broken)
        {
            string piece = broken ? "bridge_1" : "bridge_0"; if (!bridge || bridge.Find("kit") || !KitMesh.Has(piece) || !KitMesh.Has("bank_0")) return;
            CampKit.Hide(bridge); float yaw = Quaternion.LookRotation(along).eulerAngles.y; start.y = 0;
            Fit(KitMesh.Place(piece, bridge, start, yaw, 1, "kit").transform, bridge);
            // a lantern on a stick at each post of the near end: the way over is easy to find at night
            if (KitMesh.Has("post_lamp")) for (int s = -1; s <= 1; s += 2)
            {
                var turned = Quaternion.Euler(0, yaw, 0);
                var stick = KitMesh.Place("post_lamp", bridge, start + turned * new Vector3(s * .69f, 0, -.115f), yaw + (s < 0 ? 180 : 0), 1, "post lamp");
                if (stick) { Fit(stick.transform, bridge); Lantern(stick.transform, new Vector3(.23f, 1.07f, 0), .9f); }
            }
            // the far bank is a sibling; there may be two of them in one scene, so take the one at this bridge's end
            var end = start + along * SpanLong; Transform bank = null; float near = 9;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name != "bridge bearing stone" || !t.parent) continue;
                float d = Vector3.Distance(t.position, end); if (d < near) { near = d; bank = t.parent; }
            }
            if (!bank || bank.Find("kit")) return;
            foreach (var r in bank.GetComponentsInChildren<MeshRenderer>(true))
            {
                // the trees, bushes and the lamp stay
                bool planted = false; for (var t = r.transform; t && t != bank; t = t.parent) planted |= t.name.StartsWith("C");
                if (planted) continue;
                var filter = r.GetComponent<MeshFilter>(); Object.DestroyImmediate(r); if (filter) Object.DestroyImmediate(filter);
            }
            var land = KitMesh.Place("bank_0", bank, end, yaw, 1, "kit"); if (land) Lawn(land.transform);
            foreach (var lamp in bank.GetComponentsInChildren<OutdoorFixture>(true)) lamp.lampGroundNormal = Vector3.up;
        }

        // The far bank wears the big island's own lawn (Lingmu/IslandTop paints it from world positions) and the same hanging turf along its lip.
        static void Lawn(Transform land)
        {
            if (!KitMesh.Has("bank_top") || !KitMesh.Read("bank_top", out var c, out var t, out _, out var box)) return;
            Material own = null; foreach (var island in Object.FindObjectsByType<IslandTerrain>(FindObjectsSortMode.None)) { var skin = island.transform.Find("Top"); var r = skin ? skin.GetComponent<MeshRenderer>() : null; if (r && r.sharedMaterial) { own = r.sharedMaterial; break; } }
            if (!own) own = Resources.Load<Material>("Materials/IslandTop"); if (!own) { KitMesh.Place("bank_top", land, land.position, land.eulerAngles.y, 1, "lawn"); return; }
            var v = new Vector3[c.Length]; var n = new Vector3[c.Length]; var along = new Vector4[c.Length]; var uv = new Vector2[c.Length]; var index = new int[t.Length];
            for (int i = 0; i < c.Length; i++) { v[i] = c[i].pos; n[i] = new Vector3(c[i].nx, c[i].ny, c[i].nz).normalized; along[i] = new Vector4(1, 0, 0, 1); uv[i] = Vector2.one * .5f; }
            for (int i = 0; i < t.Length; i++) index[i] = t[i];
            var mesh = new Mesh { name = "bank lawn", hideFlags = HideFlags.DontSave, vertices = v, normals = n, tangents = along, uv = uv, uv2 = new Vector2[c.Length], triangles = index, bounds = box };
            // one plain colour in place of the island's painted ground, no paths and no soil
            var plain = new Texture2D(1, 1, TextureFormat.RGBA32, false) { name = "bank ground", hideFlags = HideFlags.DontSave }; plain.SetPixel(0, 0, new Color(.50f, .64f, .30f, 1)); plain.Apply(false, true);
            var paint = new Material(own) { name = "bank lawn", hideFlags = HideFlags.DontSave }; paint.SetTexture("_BaseMap", plain); paint.SetTexture("_SplatMap", Texture2D.blackTexture);
            var g = new GameObject("lawn"); g.transform.SetParent(land, false); g.layer = land.gameObject.layer; g.AddComponent<MeshFilter>().sharedMesh = mesh; g.AddComponent<MeshRenderer>().sharedMaterial = paint;
            // the outline of tools/kit/bridges.py, bank_piece()
            var lip = new List<TurfRim.Edge>(); const int Round = 60;
            for (int i = 0; i < Round; i++)
            {
                float a = -2 * Mathf.PI * i / Round, wob = 1 + .035f * Mathf.Sin(3 * a + 1) + .026f * Mathf.Sin(5 * a);
                Vector3 At(float f, float y) => new(Mathf.Cos(a) * f * wob * 4.25f, y, Mathf.Sin(a) * f * wob * 3.05f + 3.05f);
                var bulge = At(1.015f, -.10f); lip.Add(new TurfRim.Edge { lawn = At(.95f, .005f), bulge = bulge, open = bulge.z < .5f && Mathf.Abs(bulge.x) < .85f ? 0 : 1 });
            }
            var turf = TurfRim.Build(new List<List<TurfRim.Edge>> { lip }, 517, false); if (!turf) return;
            var f = new GameObject("turf rim"); f.transform.SetParent(land, false); f.layer = g.layer; f.AddComponent<MeshFilter>().sharedMesh = turf; f.AddComponent<MeshRenderer>().sharedMaterial = KitMesh.Cards;
        }

        // The restored north bridge.
        internal static GameObject Restored(Transform parent, Vector3 start) => KitMesh.Has("bridge_0") ? KitMesh.Place("bridge_0", parent, start, 0, 1, "北桥 · 已修复") : null;

        // Trees and bushes at the edge of the town's meadows, off every path and every resident's round (tiles).
        static readonly (string kind, float x, float y, float high)[] grove =
        {
            ("tree", 3.4f, 8.6f, 3.1f), ("pine", 2.4f, 12.2f, 3.5f), ("bush", 3.9f, 11.0f, 1.15f), ("tree", 6.3f, 16.2f, 2.9f), ("bush", 8.3f, 17.3f, 1.1f),
            ("pine", 5.6f, 5.2f, 3.4f), ("tree", 27.8f, 6.0f, 3.0f), ("pine", 26.8f, 3.9f, 3.4f), ("bush", 29.4f, 7.6f, 1.1f), ("tree", 27.8f, 16.0f, 2.9f), ("bush", 25.4f, 17.2f, 1.1f), ("pine", 22.2f, 18.3f, 3.2f)
        };
        internal static void Grove(IslandWalkMap walk)
        {
            var props = GameObject.Find("Props"); if (!props || !walk || props.transform.Find("grove")) return;
            var root = new GameObject("grove").transform; root.SetParent(props.transform, false); int i = 0;
            foreach (var (kind, x, y, high) in grove)
            {
                int tx = Mathf.FloorToInt(x + .5f), ty = Mathf.FloorToInt(y + .5f); ++i; if (!walk.IsLand(tx, ty) || !walk.IsFree(tx, ty)) continue;
                ModelLibrary.Place(kind, root, HomeIslandLayout.TileToWorld(x, y), high, kind != "bush", i * 67f); walk.Block(tx, ty);
            }
        }
        static bool hasFountain;
        internal static bool FountainFoot => hasFountain;                       // the kit's fountain brings its own ring of paving

        // The imported street lamps, also the ones on the islets behind the bridges, become the lamp post of the kit. The lantern hangs at +x.
        internal static void Lamps()
        {
            if (!KitMesh.Has("lamp_0")) return;
            foreach (var fixture in Object.FindObjectsByType<OutdoorFixture>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var root = fixture.transform; if (root.name != "C14_lamp" || root.Find("kit")) continue;
                var box = CampKit.Hide(root); if (box.size.y <= 0) continue;
                var foot = new Vector3(box.center.x, box.min.y, box.center.z); float yaw = fixture.streetLamp && foot.x > Game.TownArea.W / 2f - .5f ? 180 : 0;
                var kit = KitMesh.Place("lamp_0", root, foot, yaw, 1, "kit").transform; Fit(kit, root); Lantern(kit, new Vector3(.315f, 1.335f, 0), 1.12f);
            }
        }

        static void Fit(Transform piece, Transform root) => CampKit.Fit(piece, root, 1);

        static void Glaze(Transform pane) { var r = pane.GetComponent<MeshRenderer>(); r.sharedMaterial = KitMesh.Glass; r.shadowCastingMode = ShadowCastingMode.Off; }

        // A place on a round tower: `degrees` from the front (-z) towards +x.
        internal static Vector3 Round(float degrees, float high, float far) => new(far * Mathf.Sin(degrees * Mathf.Deg2Rad), high, -far * Mathf.Cos(degrees * Mathf.Deg2Rad));

        internal static void Lantern(Transform kit, Vector3 at, float size)
        {
            var r = KitMesh.Place("lamp_glass", kit, kit.TransformPoint(at), 0, size, "lantern glass").GetComponent<MeshRenderer>();
            r.sharedMaterial = KitMesh.Lit; r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
