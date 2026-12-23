// 2026-12-23 (Claude, owner: "各个模型的精细度", "场景"): the inside of the cottage from the prop kit (tools/kit/rooms.py). The walls, windows and
// panelling of the scene stay; the bed, the night table and everything on the walls are replaced, a hearth, curtains, pictures and the great
// braided rug come in, and the brown void in front of the cut-away wall becomes the front garden. Nothing here takes a tile from the player.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public static class RoomKit
    {
        // id: piece and how wide its contact shadow is
        static readonly Dictionary<string, (string piece, float shade)> furniture = new()
        {
            ["item_furn_chair"] = ("furn_chair", .72f), ["item_furn_table"] = ("furn_table", .95f), ["item_furn_plant"] = ("furn_plant", .70f),
            ["item_furn_shelf"] = ("furn_shelf", .94f), ["item_furn_lamp"] = ("furn_lamp", .72f), ["item_furn_chime"] = ("furn_chime", .70f),
            ["item_furn_horse"] = ("furn_horse", .80f), ["item_furn_petbed"] = ("furn_petbed", .92f), ["item_furn_rug"] = ("furn_rug", 0),
        };

        // What the player set down. The pieces look towards -z, which is where the camera is.
        internal static bool Furnish(GameObject root, string id)
        {
            if (!furniture.TryGetValue(id, out var it) || !KitMesh.Has(it.piece)) return false;
            bool rug = id == "item_furn_rug";
            var g = Hang(root.transform, it.piece, rug ? Vector3.up * .008f : Vector3.zero);
            if (rug) g.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off; else ContactShadow.AddStatic(root, it.shade);
            if (id == "item_furn_lamp") Hang(root.transform, "furn_shade", Vector3.zero, "shade");
            return true;
        }
        // Granny Bell's small welcome: a stool, and a shelf on the wall (or a low one when it stands in the room).
        internal static bool Welcome(GameObject root, string id, bool wall)
        {
            if (!KitMesh.Has("furn_stool")) return false;
            if (id == "item_furn_chair") { Hang(root.transform, "furn_stool", Vector3.zero); ContactShadow.AddStatic(root, .65f); }
            else if (wall) Hang(root.transform, "room_wallshelf", new Vector3(0, 1.30f, .47f));
            else { Hang(root.transform, "furn_shelf", Vector3.zero).transform.localScale = Vector3.one * .72f; ContactShadow.AddStatic(root, .80f); }
            return true;
        }
        static GameObject Hang(Transform root, string piece, Vector3 at, string name = null)
        {
            var g = KitMesh.Place(piece, root, root.position, 0, 1, name ?? "kit"); g.transform.localPosition = at; g.transform.localRotation = Quaternion.identity; return g;
        }

        // The room itself; west, east, north and south are its inner faces.
        internal static void Dress(Transform room, float west, float east, float north, float south)
        {
            if (!room || room.Find("kit") || !KitMesh.Has("room_bed")) return;
            var kit = new GameObject("kit").transform; kit.SetParent(room, false); kit.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            GameObject Put(string piece, float x, float y, float z, float yaw = 0, string name = null) => KitMesh.Place(piece, kit, new Vector3(x, y, z), yaw, 1, name);
            foreach (Transform old in room)
            {
                if (old == kit) continue;
                bool bed = old.name.StartsWith("C20_bed");
                if (!bed && !old.name.StartsWith("nightstand") && !old.name.StartsWith("wall shelf") && !old.name.StartsWith("bedside rug") && old.name != "backdrop floor") continue;
                foreach (var r in old.GetComponentsInChildren<Renderer>()) r.enabled = false;               // the steam and the prompts look the mug up by name
            }
            ContactShadow.AddStatic(Put("room_bed", west + .98f, 0, north - .62f), .95f);
            ContactShadow.AddStatic(Put("room_night", west + .34f, 0, north - 1.68f), .80f);
            Put("furn_rug", west + 1.55f, .001f, north - 1.95f, 0, "bedside rug").GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            Put("room_rug", (west + east) / 2, 0, (north + south) / 2 - .2f).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            // the hearth in the east wall, with its embers, its fire and the light of it
            float hz = north - 2.05f; Put("room_hearth", east, 0, hz, 90);
            var embers = Put("room_embers", east, 0, hz, 90).GetComponent<MeshRenderer>(); var coal = new Material(KitMesh.Lit) { name = "embers", hideFlags = HideFlags.DontSave }; coal.SetColor("_BaseColor", new Color(1, .42f, .13f)); coal.SetColor("_EmissionColor", new Color(1.5f, .42f, .07f)); embers.sharedMaterial = coal; embers.shadowCastingMode = ShadowCastingMode.Off;
            var fire = new GameObject("hearth fire"); fire.transform.SetParent(kit, false); fire.transform.position = new Vector3(east - .29f, .15f, hz);
            var light = new GameObject("firelight").AddComponent<Light>(); light.transform.SetParent(fire.transform, false); light.transform.position = new Vector3(east - .85f, .55f, hz);
            light.type = LightType.Point; light.range = 4.2f; light.intensity = 2.0f; light.color = new Color(1, .62f, .30f); light.shadows = LightShadows.None;
            var fx = fire.AddComponent<FxEmitter>(); fx.kind = "hearth"; fx.size = .36f; fx.addLight = true;

            // curtains for the three windows; a shelf over the bed, pictures between window and board and on the west wall
            foreach (float x in new[] { west + 4.3f, west + 10.6f }) Put("room_curtains", x, .92f, north - .10f);
            Put("room_curtains", west + .10f, .92f, south + 3.3f, -90);
            Put("room_wallshelf", west + 1.12f, 1.92f, north);
            Put("room_art_0", west + 6.03f, 1.36f, north - .02f);
            Put("room_art_1", west + .02f, 1.36f, north - 2.95f, -90);
            Garden(kit, west, east, south); room.gameObject.AddComponent<RoomLight>();
        }

        // Before the low front wall: lawn, a stone path to the door, a flower bed on either side, tufts and bushes.
        const float Down = -.2f;
        static void Garden(Transform kit, float west, float east, float south)
        {
            float door = (west + east) / 2, foot = south - .26f;
            var own = Resources.Load<Material>("Materials/IslandTop");
            if (own)
            {
                var plain = new Texture2D(1, 1, TextureFormat.RGBA32, false) { name = "garden ground", hideFlags = HideFlags.DontSave }; plain.SetPixel(0, 0, new Color(.50f, .64f, .30f, 1)); plain.Apply(false, true);
                var paint = new Material(own) { name = "garden lawn", hideFlags = HideFlags.DontSave }; paint.SetTexture("_BaseMap", plain); paint.SetTexture("_SplatMap", Texture2D.blackTexture);
                const int cols = 22, rows = 18; var v = new List<Vector3>(); var t = new List<int>();
                for (int y = 0; y <= rows; y++) for (int x = 0; x <= cols; x++) v.Add(new Vector3(door + (x - cols / 2) * 2, Down, south + 22 - y * 2));
                for (int y = 0; y < rows; y++) for (int x = 0; x < cols; x++) { int a = y * (cols + 1) + x, b = a + cols + 1; t.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b }); }
                var n = new Vector3[v.Count]; var along = new Vector4[v.Count]; var uv = new Vector2[v.Count];
                for (int i = 0; i < n.Length; i++) { n[i] = Vector3.up; along[i] = new Vector4(1, 0, 0, 1); uv[i] = Vector2.one * .5f; }
                var mesh = new Mesh { name = "garden lawn", hideFlags = HideFlags.DontSave }; mesh.SetVertices(v); mesh.normals = n; mesh.tangents = along; mesh.uv = uv; mesh.uv2 = new Vector2[n.Length]; mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
                var g = new GameObject("lawn"); g.transform.SetParent(kit, false); g.AddComponent<MeshFilter>().sharedMesh = mesh; g.AddComponent<MeshRenderer>().sharedMaterial = paint;
                g.AddComponent<KitMesh.OwnMesh>().mesh = mesh;
            }
            foreach (float x in new[] { (west + door - 1) / 2, (east + door + 1) / 2 }) KitMesh.Place("room_border", kit, new Vector3(x, Down, foot), x < door ? 0 : 0, 1);
            var rng = new System.Random(77); float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            for (int i = 0; i < 5; i++) KitMesh.Place("cobble_" + i % 4, kit, new Vector3(door + R(-.14f, .14f), Down, foot - .72f - .92f * i), R(0, 360), .86f);
            for (int i = 0; i < 46; i++)
            {
                float x = R(west - 6, east + 6), z = foot - R(1.0f, 6.5f); if (Mathf.Abs(x - door) < .9f) continue;
                KitMesh.Place(i % 6 == 0 ? "glade_" + i % 3 : "tuft_" + i % 6, kit, new Vector3(x, Down, z), R(0, 360), R(.85f, 1.15f));
            }
            for (int i = 0; i < 4; i++) KitMesh.Place("bush_" + i % 3, kit, new Vector3(i < 2 ? west - 1.4f - 1.5f * i : east + 1.4f + 1.5f * (i - 2), Down, foot - R(.2f, 1.6f)), R(0, 360), 1);
        }
    }

    // Shade inside the cottage is warm, not the blue of the open sky, and the sun leaves the windows in the evening.
    public sealed class RoomLight : MonoBehaviour
    {
        static readonly int Shape = Shader.PropertyToID("_LingmuLightShape"), Cast = Shader.PropertyToID("_LingmuCastTone"), Base = Shader.PropertyToID("_BaseColor"), Emission = Shader.PropertyToID("_EmissionColor");
        readonly List<Renderer> beams = new(), panes = new(); MaterialPropertyBlock block; float shown = -1;

        void Start()
        {
            block = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
                if (r.name.StartsWith("window sunbeam") || r.name.StartsWith("sun patch")) beams.Add(r); else if (r.name is "window north" or "window west") panes.Add(r);
        }
        // 1 by day, 0 from 20:00 to 5:00
        internal static float Day(int clock) { float h = Mathf.Repeat(clock / 60f, 24); return Mathf.Clamp01(Mathf.Min((h - 5) / 1.5f, (20 - h) / 2)); }
        void LateUpdate()
        {
            Shader.SetGlobalVector(Shape, new Vector4(1, 0, 0, 0)); Shader.SetGlobalVector(Cast, new Vector4(.93f, .83f, .74f, 0));
            var s = Game.GameSession.I; if (s == null || s.S == null) return;
            float day = Day(s.S.clock); if (Mathf.Abs(day - shown) < .01f) return; shown = day;
            foreach (var r in beams) { r.enabled = day > .02f; var c = r.sharedMaterial.GetColor(Base); c.a *= day; block.Clear(); block.SetColor(Base, c); r.SetPropertyBlock(block); }
            foreach (var r in panes)
            {
                block.Clear(); block.SetColor(Base, Color.Lerp(new Color(.15f, .20f, .40f), r.sharedMaterial.GetColor(Base), day));
                block.SetColor(Emission, Color.Lerp(new Color(.05f, .08f, .19f), r.sharedMaterial.GetColor(Emission), day)); r.SetPropertyBlock(block);
            }
        }
        void OnDestroy() { Shader.SetGlobalVector(Shape, Vector4.zero); Shader.SetGlobalVector(Cast, Vector4.zero); }
    }
}
