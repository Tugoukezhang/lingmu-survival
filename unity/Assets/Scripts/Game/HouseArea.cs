// Inside the cottage (web scenes/play/house.js): a 12×8 room with the bed top left and the door at the bottom middle.
// 12-05 (polish): the save owns the furniture so Granny's gifts use the same drawer as player-made pieces.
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
        GameObject selTile, frontTile, giftView;
        LeadPetFollower lead;
        readonly List<Spot> spots = new List<Spot>();
        readonly Dictionary<Spot, GameObject> lamps = new Dictionary<Spot, GameObject>();

        public static Vector3 Cell(float x, float y) => HomeIslandLayout.TileToWorld(OX + x, OY + y);

        void Awake()
        {
            // audit #16: walking, action steps and save restoration must all respect the cottage walls.
            if (walk) walk.withinBounds = InsideWalls;
            spots.Add(new Spot { kind = "bed", verb = "睡觉", label = "床 · 睡觉开始新的一天", pos = Cell(0.75f, 1.8f) });
            spots.Add(new Spot { kind = "door", verb = "出门", label = "门 · 回到家园", pos = Cell(5.5f, House.RoomH - 1.25f) });
            spots.Add(new Spot { kind = "decorate", verb = "布置", label = "布置板 · 摆放家具", pos = Cell(7.5f, 0.2f) });
            // 12-05 (polish): the board has room for two prompts. Keep its right edge for decorating.
            spots.Add(new Spot { kind = "journal", verb = "看手记", label = "软木板 · 看手记",
                pos = PropSpot("decorate board", Cell(7, -.4f), .5f) });
            spots.Add(new Spot { kind = "tea", verb = "喝茶", label = "床头茶杯 · 喝茶",
                pos = PropSpot("nightstand mug", Cell(-.2f, 1.12f), .45f) });
            furn = new GameObject("Furniture").transform;
            furn.SetParent(transform, false);
            // 12-05 (polish): picking up the real rug should reveal floor, not the baked copy underneath.
            if (walk && walk.transform.Find("cottage rug") is Transform bakedRug) bakedRug.gameObject.SetActive(false);
            WallShade();
            if (!S.cottageWelcomed) StartCoroutine(WelcomeNotice(Cottage.Welcome(S)));
            if (walk && (House.Of(S).items.Exists(it => it.smallWelcome && it.id == "item_furn_shelf") ||
                         S.storedWelcomeFurniture?.Contains("item_furn_shelf") == true))
                foreach (Transform part in walk.transform)
                    if (part.name.StartsWith("wall shelf ")) part.gameObject.SetActive(false);
            RoomKit.Dress(walk ? walk.transform : null, OX, OX + House.RoomW, -OY, -OY - House.RoomH);      // 12-23 (Claude)
            // Audit #03: restore the saved furniture blockers before GameSession.Start checks the hero's feet.
            Refresh();
        }

        Vector3 PropSpot(string name, Vector3 fallback, float reach)
        {
            var prop = walk ? walk.transform.Find(name) : null;
            var at = prop ? prop.position : fallback;
            return new Vector3(at.x, 0, at.z - reach);
        }

        System.Collections.IEnumerator WelcomeNotice(bool placed)
        {
            // 12-05 (polish): save the restored feet and let the HUD subscribe before the welcome toast.
            yield return null;
            Session.Save();
            if (placed) Session.Say("铃奶奶帮你布置了一点小东西");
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
            if (lead && lead.RestingAt != null) return lead.RestingAt;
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
                case "bed": Session.EndDay(true, cottageBed: true); return null;
                case "door": Session.GoTo("home"); return null;
                case "decorate": return "decorate";
                case "journal": return "goals";
                case "tea":
                    Session.player.GetComponent<Player.PlayerMover>()?.FaceTowards(s.pos);
                    Session.HeroAction("pick_up", .43f, 1.15f);
                    FloatText.Show(Session.player.position + Vector3.up, "♪", UI.UiKit.Cream);
                    int before = S.player.hunger;
                    if (Cottage.DrinkTea(S))
                    {
                        int gained = S.player.hunger - before;
                        Session.Say(gained > 0 ? $"喝了口热茶，饱食 +{gained}" : "喝了口热茶，身上暖暖的"); Session.Save();
                    }
                    return null;
                case "lamp":
                    if (lamps.TryGetValue(s, out var lamp))
                    {
                        var it = (HouseItem)s.data; it.lampOn = !it.lampOn;
                        SetLamp(s, lamp, it.lampOn); Session.Save();
                    }
                    return null;
                case "petbed":
                    lead = Session.GetComponent<LeadPetFollower>();
                    if (lead && lead.Actor) lead.ToggleRest(s); else Session.Say("带一只伙伴来窝边休息吧");
                    return null;
                case "bedsideGift":
                    var gift = Cottage.TakeGift(S);
                    if (gift != null) Session.Gained(gift.id, s.pos, gift.count); else Session.Say("背包满了，放不下这份礼物");
                    RefreshGift(); Session.Save(); return null;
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

        // Preview and confirm use the same nearest legal footprint, including rugs and occupied cells.
        (int x, int y, bool ok) FrontSpace(string id, int rotation, int index)
        {
            var (fx, fy) = FrontCell();
            foreach (var (dx, dy) in Near)
                if (House.CanPlace(S, id, fx + dx, fy + dy, rotation, index, Underfoot).ok)
                    return (fx + dx, fy + dy, true);
            return (Mathf.Clamp(fx, 0, House.RoomW - 1), Mathf.Clamp(fy, 0, House.RoomH - 1), false);
        }

        internal bool PreviewFront(string id, int index = -1)
        {
            int rot = index < 0 ? 0 : House.Of(S).items[index].rot;
            var (x, y, ok) = FrontSpace(id, rot, index);
            var (w, h) = House.Footprint(id, rot);
            if (frontTile) Destroy(frontTile);
            frontTile = FootprintTile("placement preview", x, y, w, h,
                ok ? new Color(.41f, .91f, .66f, .54f) : new Color(.98f, .32f, .24f, .64f));
            var cam = Camera.main;
            if (cam && cam.TryGetComponent<Player.OrbitCamera>(out var orbit)) orbit.Placement = frontTile.transform;
            return ok;
        }

        public void PlaceInFront(string id)
        {
            if (!House.IsFurniture(id)) return;
            var (x, y, fits) = FrontSpace(id, 0, -1);
            if (fits && Cottage.Place(S, id, x, y, Underfoot).ok)
            {
                Session.Say($"摆好了{GameData.Item(id).name}"); Refresh(); Session.Save(); Session.AfterAction();
            }
            else Session.Say("面前放不下，换个空一点的地方再试");
        }

        public void MoveInFront(int index)
        {
            var items = House.Of(S).items;
            if (index < 0 || index >= items.Count) return;
            var it = items[index];
            var (x, y, fits) = FrontSpace(it.id, it.rot, index);
            if (fits && House.Move(S, index, x, y, Underfoot).ok) { Refresh(); Session.Save(); Session.AfterAction(); }
            else Session.Say("面前放不下");
        }

        public void Rotate(int index)
        {
            var r = House.Rotate(S, index, Underfoot);
            if (!r.ok) { Session.Say(r.reason == "underfoot" ? "请先站开，再转动家具" : "转过来会碰到别的东西"); return; }
            Refresh(); HighlightPlaced(index); Session.Save(); Session.AfterAction();
        }
        public void PickUp(int index) { var r = Cottage.PickUp(S, index); if (!r.ok) Session.Say("背包满了"); Refresh(); HighlightPlaced(-1); Session.Save(); Session.AfterAction(); }

        public void HighlightPlaced(int index)
        {
            if (selTile) Destroy(selTile);
            if (frontTile) Destroy(frontTile);
            if (S == null) return;
            var items = House.Of(S).items;
            if (index < 0 || index >= items.Count) return;
            var it = items[index];
            var (w, h) = House.Footprint(it.id, it.rot);
            selTile = FootprintTile("selected tile", it.x, it.y, w, h, new Color(1f, .88f, .42f, .68f));
        }

        GameObject FootprintTile(string label, int x, int y, int w, int h, Color tint)
        {
            var tile = new GameObject(label);
            tile.transform.SetParent(furn, false);
            tile.transform.position = Cell(x + (w - 1) * .5f, y + (h - 1) * .5f) + Vector3.up * .035f;
            tile.transform.rotation = Quaternion.Euler(90, 0, 0);
            var sr = tile.AddComponent<SpriteRenderer>();
            sr.sprite = UI.UiKit.Round;
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = new Vector2(w * .96f, h * .96f);
            sr.color = tint;
            sr.sortingOrder = 2;
            return tile;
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
                lampPool.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            }
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "lamp pool";
            var col = q.GetComponent<Collider>(); col.enabled = false; Destroy(col);
            q.transform.SetParent(lamp, false); q.transform.localPosition = Vector3.up * .032f;
            q.transform.localRotation = Quaternion.Euler(90, 0, 0); q.transform.localScale = new Vector3(2.2f, 2.2f, 1);
            var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = lampPool;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        }

        static void SetLamp(Spot spot, GameObject lamp, bool on)
        {
            spot.verb = on ? "关灯" : "开灯"; spot.label = "台灯 · " + spot.verb;
            var pool = lamp.transform.Find("lamp pool");
            if (pool) pool.gameObject.SetActive(on);
            // 12-05 (polish): tint just this instance, including imported lamps with a shared painted material.
            var block = new MaterialPropertyBlock();
            if (lamp.transform.Find("shade") is Transform shade)               // 12-23 (Claude): the kit's lamp lights its shade alone
            {
                block.SetColor("_Glow", on ? new Color(1.9f, 1.15f, .36f) : Color.black); shade.GetComponent<Renderer>().SetPropertyBlock(block); return;
            }
            foreach (var r in lamp.GetComponentsInChildren<Renderer>())
            {
                if (r.transform == pool || r.name == "contact shadow") continue;
                var materials = r.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var mat = materials[i]; if (!mat) continue;
                    string color = mat.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
                    if (!mat.HasProperty(color)) continue;
                    r.GetPropertyBlock(block, i);
                    block.SetColor(color, mat.GetColor(color) * (on ? new Color(1.5f, 1.28f, .97f) : new Color(.8f, .8f, .8f)));
                    if (mat.HasProperty("_EmissionColor")) block.SetColor("_EmissionColor", on ? new Color(.48f, .28f, .09f) : Color.black);
                    r.SetPropertyBlock(block, i);
                }
            }
        }

        public override void OnDayEnded() { if (lead) lead.EndRest(); }

        public void RefreshGift()
        {
            spots.RemoveAll(s => s.kind == "bedsideGift");
            if (giftView) { giftView.SetActive(false); Destroy(giftView); }
            if (S.dreamDay != S.day || S.bedsideGift == null) return;
            var at = Cell(1.35f, 1.55f);
            spots.Add(new Spot { kind = "bedsideGift", verb = "收下礼物", label = "床边的小礼物", pos = at });
            giftView = new GameObject("bedside gift"); giftView.transform.SetParent(transform, false);
            giftView.transform.position = at + Vector3.up * .52f;
            var icon = giftView.AddComponent<SpriteRenderer>(); icon.sprite = UI.UiKit.Icon(S.bedsideGift.id);
            if (icon.sprite) giftView.transform.localScale = Vector3.one * (.44f / Mathf.Max(.01f, icon.sprite.bounds.size.y));
            giftView.AddComponent<FaceCamera>();
        }

        public void Refresh()
        {
            if (lead) lead.EndRest();
            spots.RemoveAll(s => s.kind is "lamp" or "petbed"); lamps.Clear();
            foreach (Transform c in furn) { c.gameObject.SetActive(false); Destroy(c.gameObject); }
            if (walk) { for (int y = 0; y < House.RoomH; y++) for (int x = 0; x < House.RoomW; x++) walk.Unblock(OX + x, OY + y); walk.Block(OX, OY); walk.Block(OX + 1, OY); walk.Block(OX, OY + 1); walk.Block(OX + 1, OY + 1); }
            foreach (var it in House.Of(S).items)
            {
                var (w, h) = House.Footprint(it.id, it.rot);
                var def = House.Furniture[it.id];
                var centre = Cell(it.x + w / 2f - 0.5f, it.y + h / 2f - 0.5f);
                var go = it.smallWelcome && it.id != "item_furn_table" ? BuildSmallWelcome(it, centre) : FurnitureKit.Build(furn, it.id, centre, it.rot);
                if (!def.floor && walk) foreach (var c in Cells(it, w, h)) walk.Block(OX + c.x, OY + c.y);
                if (def.light)
                {
                    var spot = new Spot { kind = "lamp", pos = centre, data = it };
                    spots.Add(spot); lamps.Add(spot, go);
                    AddLampPool(go.transform); SetLamp(spot, go, it.lampOn);
                }
                if (it.id == "item_furn_petbed")
                    spots.Add(new Spot { kind = "petbed", verb = "陪它休息", label = "宠物窝 · 陪它休息", pos = centre });
            }
            RefreshGift();
        }

        GameObject BuildSmallWelcome(HouseItem it, Vector3 centre)
        {
            var root = PropFx.Child(furn, it.id, Vector3.zero);
            root.position = centre; root.rotation = Quaternion.Euler(0, it.rot * 90, 0);
            var oak = new Color(.68f, .45f, .26f);
            var honey = new Color(.85f, .65f, .40f);
            if (it.id == "item_furn_chair" && RoomKit.Welcome(root.gameObject, it.id, false)) return root.gameObject;
            if (it.id == "item_furn_chair")
            {
                for (int i = 0; i < 3; i++)
                {
                    var leg = PropFx.Piece(root, "stool leg", Vector3.zero, new Vector3(.075f, .40f, .075f), oak).transform;
                    leg.localRotation = Quaternion.Euler(0, 120 * i, 0) * Quaternion.Euler(-10, 0, 0);
                    leg.localPosition = Quaternion.Euler(0, 120 * i, 0) * new Vector3(0, .20f, .16f);
                }
                PropFx.Piece(root, "round seat", Vector3.up * .42f, new Vector3(.54f, .045f, .54f), honey, PrimitiveType.Cylinder);
                ContactShadow.AddStatic(root.gameObject, .65f);
                return root.gameObject;
            }
            // The shelf hangs flush against a parallel wall. Moved into the room it stands on short legs.
            bool wall = it.rot == 0 ? it.y == 0 || it.y == House.RoomH - 1 : it.x == 0 || it.x == House.RoomW - 1;
            if (wall && (it.rot == 0 ? it.y > 0 : it.x == 0)) root.Rotate(0, 180, 0);
            if (RoomKit.Welcome(root.gameObject, it.id, wall)) return root.gameObject;
            var plank = new Vector3(0, wall ? 1.12f : .52f, wall ? .32f : 0);
            PropFx.Piece(root, "shelf plank", plank, new Vector3(1.22f, .065f, .32f), honey);
            foreach (float x in new[] { -.46f, .46f })
            {
                float h = wall ? .23f : plank.y;
                PropFx.Piece(root, "shelf support", plank + new Vector3(x, -h / 2, 0), new Vector3(.075f, h, .24f), oak);
            }
            PropFx.Piece(root, "sage book", plank + new Vector3(-.28f, .17f, 0), new Vector3(.11f, .28f, .19f), new Color(.45f, .61f, .46f));
            PropFx.Piece(root, "rose book", plank + new Vector3(-.15f, .15f, 0), new Vector3(.12f, .24f, .18f), new Color(.73f, .39f, .33f));
            PropFx.Piece(root, "pot", plank + new Vector3(.32f, .11f, 0), new Vector3(.19f, .08f, .19f), oak, PrimitiveType.Cylinder);
            PropFx.Piece(root, "herb", plank + new Vector3(.32f, .23f, 0), new Vector3(.20f, .14f, .18f), new Color(.49f, .64f, .36f), PrimitiveType.Sphere);
            return root.gameObject;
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
