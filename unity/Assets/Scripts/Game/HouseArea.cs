// Inside the cottage (web scenes/play/house.js): a 12×8 room with the bed top left and the door at the bottom middle.
// Furniture from the save is shown standing on its cells (TEMPORARY: the item art on a stand-up card, until the
// furniture models arrive); 布置 places, moves, turns and puts away pieces in front of the player.
using System.Collections.Generic;
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    public class HouseArea : Area
    {
        public override string Id => "house";
        public const int OX = 1, OY = 1;                         // room cell (0,0) = tile (1,1)
        public static int Cols => House.RoomW + 2;
        public static int Rows => House.RoomH + 3;
        const float InteractRange = 80f / GameSession.PxPerMeter;

        public IslandWalkMap walk;
        Transform furn;
        GameObject selTile;
        readonly List<Spot> spots = new List<Spot>();

        public static Vector3 Cell(float x, float y) => HomeIslandLayout.TileToWorld(OX + x, OY + y);

        void Awake()
        {
            // audit #16: walking, action steps and save restoration must all respect the cottage walls.
            if (walk) walk.withinBounds = InsideWalls;
            spots.Add(new Spot { kind = "bed", verb = "睡觉", label = "床 · 睡觉开始新的一天", pos = Cell(0.75f, 1.8f) });
            spots.Add(new Spot { kind = "door", verb = "出门", label = "门 · 回到家园", pos = Cell(5.5f, House.RoomH - 1.25f) });
            spots.Add(new Spot { kind = "decorate", verb = "布置", label = "布置板 · 摆放家具", pos = Cell(7.5f, 0.2f) });
            furn = new GameObject("Furniture").transform;
            WallShade();
            // Audit #03: restore the saved furniture blockers before GameSession.Start checks the hero's feet.
            Refresh();
        }

        // soft darkening where the floor meets the west, north and east walls (11-27 review: the floor ran flat right into
        // the skirting, the room looked unlit); the south wall is the low cutaway the camera looks over
        void WallShade()
        {
            const int n = 64;
            var tex = new Texture2D(4, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "wall shade", hideFlags = HideFlags.DontSave };
            var px = new Color32[4 * n];
            for (int y = 0; y < n; y++) { float t = (y + .5f) / n; byte a = (byte)(255 * t * t * t); for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color32(255, 255, 255, a); }
            tex.SetPixels32(px); tex.Apply();
            var tpl = Resources.Load<Material>("Materials/TransparentUnlit");
            var mat = tpl ? new Material(tpl) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.name = "Wall shade"; mat.hideFlags = HideFlags.DontSave;
            mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", new Color(.24f, .16f, .09f, .34f));
            float T = HomeIslandLayout.TileSize, depth = .7f, x0 = OX * T, x1 = (OX + House.RoomW) * T, z0 = -OY * T, z1 = -(OY + House.RoomH) * T;
            void Strip(string label, Vector3 centre, float length, float yaw)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = label;
                var col = q.GetComponent<Collider>(); if (col) Destroy(col);
                q.transform.SetParent(transform, false);
                q.transform.SetPositionAndRotation(centre, Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(90, 0, 0));
                q.transform.localScale = new Vector3(length, depth, 1);
                var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Strip("wall shade north", new Vector3((x0 + x1) / 2, .008f, z0 - depth / 2), x1 - x0, 0);
            Strip("wall shade west", new Vector3(x0 + depth / 2, .008f, (z0 + z1) / 2), z0 - z1, -90);
            Strip("wall shade east", new Vector3(x1 - depth / 2, .008f, (z0 + z1) / 2), z0 - z1, 90);
        }

        // Save rounds to whole pixels. Round the .46 m inset inward so the saved foot position still fits.
        const float WallInset = 23f / GameSession.PxPerMeter;
        static bool InsideWalls(Vector3 p) =>
            p.x >= OX + WallInset && p.x <= OX + House.RoomW - WallInset &&
            p.z <= -(OY + WallInset) && p.z >= -(OY + House.RoomH - 0.58f);
        public override bool CanStand(Vector3 p) => walk ? walk.FootFits(p) : InsideWalls(p);
        public override Vector3 ArrivePoint(GameState s) => Cell(5.5f, House.RoomH - 1.2f);

        public override IEnumerable<Spot> MapSpots() => spots;

        public override Spot CurrentSpot(Vector3 p)
        {
            Spot best = null; float bestD = InteractRange;
            foreach (var s in spots)
            {
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(s.pos.x, s.pos.z));
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        public override string Act(Spot s)
        {
            switch (s.kind)
            {
                case "bed": Session.EndDay(true); return null;
                case "door": Session.GoTo("home"); return null;
                case "decorate": return "decorate";
            }
            return null;
        }

        // ---------- furniture ----------
        (int x, int y) FrontCell()
        {
            var p = Session.player.position;
            var f = Session.player.GetComponent<Player.PlayerMover>()?.Facing ?? Vector3.back;
            var c = p + new Vector3(f.x, 0, f.z).normalized * 1.0f;
            return (Mathf.FloorToInt(c.x) - OX, Mathf.FloorToInt(-c.z) - OY);
        }

        static readonly (int dx, int dy)[] Near = { (0, 0), (1, 0), (-1, 0), (0, -1), (0, 1), (1, -1), (-1, -1), (2, 0), (-2, 0) };

        bool Underfoot((int x, int y) cell)
        {
            var pos = Session.player.position;
            var foot = IslandWalkMap.Foot;
            var corner = new Vector3(foot.x, 0, -foot.y);
            var min = IslandWalkMap.TileAt(pos - corner);
            var max = IslandWalkMap.TileAt(pos + corner);
            int x = OX + cell.x, y = OY + cell.y;
            return x >= min.x && x <= max.x && y >= min.y && y <= max.y;
        }

        public void PlaceInFront(string id)
        {
            var (fx, fy) = FrontCell();
            foreach (var (dx, dy) in Near)
            {
                var r = House.Place(S, id, fx + dx, fy + dy, underfoot: Underfoot);
                if (r.ok) { Session.Say($"摆好了{GameData.Item(id).name}"); Refresh(); Session.Save(); Session.AfterAction(); return; }
            }
            Session.Say("面前放不下，换个空一点的地方再试");
        }

        public void MoveInFront(int index)
        {
            var (fx, fy) = FrontCell();
            foreach (var (dx, dy) in Near)
                if (House.Move(S, index, fx + dx, fy + dy, Underfoot).ok) { Refresh(); Session.Save(); Session.AfterAction(); return; }
            Session.Say("面前放不下");
        }

        public void Rotate(int index)
        {
            var r = House.Rotate(S, index, Underfoot);
            if (!r.ok) { Session.Say(r.reason == "underfoot" ? "请先站开，再转动家具" : "转过来会碰到别的东西"); return; }
            Refresh(); HighlightPlaced(index); Session.Save(); Session.AfterAction();
        }
        public void PickUp(int index) { var r = House.PickUp(S, index); if (!r.ok) Session.Say("背包满了"); Refresh(); HighlightPlaced(-1); Session.Save(); Session.AfterAction(); }

        public void HighlightPlaced(int index)
        {
            if (selTile) Destroy(selTile);
            if (S == null) return;
            var items = House.Of(S).items;
            if (index < 0 || index >= items.Count) return;
            var it = items[index];
            var (w, h) = House.Footprint(it.id, it.rot);
            var centre = Cell(it.x + w / 2f - 0.5f, it.y + h / 2f - 0.5f);
            selTile = new GameObject("selected tile");
            selTile.transform.SetParent(furn, false);
            selTile.transform.position = centre + Vector3.up * 0.025f;
            selTile.transform.rotation = Quaternion.Euler(90, 0, 0);
            var sr = selTile.AddComponent<SpriteRenderer>();
            sr.sprite = UI.UiKit.Round;
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = new Vector2(w * 0.96f, h * 0.96f);
            sr.color = new Color(1f, 0.88f, 0.42f, 0.68f);
            sr.sortingOrder = 2;
        }

        // 11-28 review: share the soft radial wash across lamps and furniture refreshes.
        static Material lampPool;
        static void AddLampPool(Transform lamp)
        {
            if (!lampPool)
            {
                var tpl = Resources.Load<Material>("Materials/TransparentUnlit");
                if (!tpl) return;
                lampPool = new Material(tpl) { name = "Lamp pool", hideFlags = HideFlags.DontSave };
                lampPool.SetTexture("_BaseMap", UI.UiKit.SoftBlob.texture);
                lampPool.SetColor("_BaseColor", new Color(1f, .84f, .52f, .22f));
            }
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "lamp pool";
            var col = q.GetComponent<Collider>(); col.enabled = false; Destroy(col);
            q.transform.SetParent(lamp, false); q.transform.localPosition = Vector3.up * .01f;
            q.transform.localRotation = Quaternion.Euler(90, 0, 0); q.transform.localScale = new Vector3(2.2f, 2.2f, 1);
            var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = lampPool;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        }

        public void Refresh()
        {
            foreach (Transform c in furn) Destroy(c.gameObject);
            if (walk) { for (int y = 0; y < House.RoomH; y++) for (int x = 0; x < House.RoomW; x++) walk.Unblock(OX + x, OY + y); walk.Block(OX, OY); walk.Block(OX + 1, OY); walk.Block(OX, OY + 1); walk.Block(OX + 1, OY + 1); }
            foreach (var it in House.Of(S).items)
            {
                var (w, h) = House.Footprint(it.id, it.rot);
                var def = House.Furniture[it.id];
                var centre = Cell(it.x + w / 2f - 0.5f, it.y + h / 2f - 0.5f);
                var go = FurnitureKit.Build(furn, it.id, centre, it.rot);
                if (!def.floor && walk) foreach (var c in Cells(it, w, h)) walk.Block(OX + c.x, OY + c.y);
                if (def.light)
                {
                    var l = new GameObject("lamp light").AddComponent<Light>(); l.transform.SetParent(go.transform, false); l.transform.position = centre + Vector3.up * 1.25f; l.type = LightType.Point; l.color = new Color(1f, 0.86f, 0.62f); l.range = 5.2f; l.intensity = 1.65f; l.shadows = LightShadows.None;
                    // 11-28 review: attach the floor glow to the lamp so it follows placement and pickup.
                    AddLampPool(go.transform);
                }
            }
        }

        static IEnumerable<Vector2Int> Cells(HouseItem it, int w, int h) { for (int dy = 0; dy < h; dy++) for (int dx = 0; dx < w; dx++) yield return new Vector2Int(it.x + dx, it.y + dy); }
    }

    // a flat picture standing up and turning towards the camera (around the vertical axis only)
    public class Billboard : MonoBehaviour
    {
        public float lift;
        Vector3 basePos; bool init;
        void LateUpdate()
        {
            if (!init) { basePos = transform.position; init = true; }
            var cam = Camera.main; if (!cam) return;
            var d = cam.transform.position - basePos; d.y = 0;
            if (d.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(-d);
            transform.position = basePos + Vector3.up * lift;
        }
    }
}
