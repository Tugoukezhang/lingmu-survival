// Full-screen hand-painted island map (owner ref 07_世界地图.jpg) and cottage decorating UI (owner ref 06_家园布置.jpg):
//   地图 — full-screen painted sea-of-clouds backdrop, large watercolour island map, wood-cap place sign tags, teardrop
//          player pin, and a tilted Polaroid journal card taped in the bottom-left corner.
//   布置 — compact furniture drawer on the right + floating vertical tool strip on the left when an item is placed.
using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Game;
using Lingmu.Rules;
using Lingmu.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public partial class GameUI
    {
        static readonly Dictionary<string, (string icon, string label, bool sign)> MapKinds = new Dictionary<string, (string, string, bool)>
        {
            { "airship", ("act_airship", "飞艇", true) }, { "dock", ("act_airship", "飞艇码头", true) }, { "fire", ("act_fire", "营火", false) }, { "campfire", ("act_fire", "营火", true) },
            { "tent", ("act_sleep", "帐篷", true) }, { "lostbag", ("act_chest", "失物包", true) }, { "chest", ("act_chest", "宝箱", false) }, { "thorn", ("act_build", "荆棘", false) },
            { "npc", ("act_talk", "居民", false) }, { "door", ("act_door", "门", true) }, { "bridge", ("act_build", "吊桥", true) }, { "home", ("act_door", "回家园", true) },
            { "north", ("lock", "断桥", true) }, { "bed", ("act_sleep", "床", true) }, { "storage", ("act_chest", "仓库", true) }, { "ship", ("act_ship", "出货箱", true) },
            { "seeds", ("act_seed", "种子摊", true) }, { "expand", ("act_build", "扩建用地", true) }, { "decorate", ("act_build", "布置板", true) },
        };
        RenderTexture mapPhoto, mapPainted;

        void FillMap()
        {
            var id = session.Area?.Id;
            var (title, about) = id switch
            {
                "home" => ("家园岛", "你的云上小家。种地、出货、照顾伙伴，从码头坐飞艇去远征。"),
                "town" => ("风铃小镇", "居民们住在这里。聊天、送礼、接委托，杂货铺每天上新技能书。"),
                "house" => ("我的小屋", "摆上亲手做的家具，把小屋布置成喜欢的样子。"),
                _ => ("雾林浮岛", "采集、开宝箱、抓野生宠物。20 点起雾，记得天黑前回飞艇。"),
            };
            var scr = NewScreen();
            dim.color = new Color(0.14f, 0.19f, 0.24f, 0.28f);

            // full-screen painted sky-sea canvas behind the island map
            var seaBg = Panel(scr, "map sea", Hex("cbe5f0"), FlatSmall, true).rectTransform.Fill();
            foreach (var (cn, ax, ay, sz) in new[] { ("title_cloud_1", 0.14f, 0.88f, 420f), ("title_cloud_2", 0.88f, 0.84f, 460f), ("title_cloud_3", 0.90f, 0.14f, 440f), ("title_cloud_4", 0.28f, 0.10f, 380f) })
            {
                var cs = Resources.Load<Sprite>("UI/Title/" + cn);
                if (!cs) continue;
                var ci = Rect(cn, seaBg).Place(new Vector2(ax, ay), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(sz, sz * 0.62f)).gameObject.AddComponent<Image>();
                ci.sprite = cs; ci.preserveAspect = true; ci.color = new Color(1, 1, 1, 0.65f); ci.raycastTarget = false;
            }

            var walk = mover ? mover.map : null;
            if (!walk || walk.Cols == 0)
            {
                var t0 = Label(scr, "这里没有地图", 36, WoodDark, true); t0.rectTransform.Fill();
                ((RectTransform)CloseButton(scr, Close, 108).transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-32, -24), new Vector2(108, 108));
                return;
            }

            int cols = walk.Cols, rows = walk.Rows;
            float T = HomeIslandLayout.TileSize;
            float cell = Mathf.Floor(Mathf.Min(1380f / cols, 860f / rows));
            int pw = Mathf.RoundToInt(cols * cell), ph = Mathf.RoundToInt(rows * cell);

            if (mapPhoto && (mapPhoto.width != pw || mapPhoto.height != ph)) { mapPhoto.Release(); mapPhoto = null; }
            if (!mapPhoto) mapPhoto = new RenderTexture(pw, ph, 24) { name = "map photo" };
            var cam = new GameObject("map camera").AddComponent<Camera>();
            cam.enabled = false; cam.orthographic = true; cam.orthographicSize = rows * T / 2f; cam.aspect = cols / (float)rows;
            cam.transform.SetPositionAndRotation(new Vector3(cols * T / 2f, 80, -rows * T / 2f), Quaternion.Euler(90, 0, 0));
            cam.nearClipPlane = 1; cam.farClipPlane = 300; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Hex("bfe0ee");
            cam.cullingMask = ~(1 << 5) & ~(1 << PetStage.Layer);
            bool fog = RenderSettings.fog; RenderSettings.fog = false;
            cam.targetTexture = mapPhoto; cam.Render(); cam.targetTexture = null;
            RenderSettings.fog = fog;
            Destroy(cam.gameObject);

            var paint = Resources.Load<Material>("Materials/MapPaint");
            if (paint)
            {
                if (mapPainted && (mapPainted.width != pw || mapPainted.height != ph)) { mapPainted.Release(); mapPainted = null; }
                if (!mapPainted) mapPainted = new RenderTexture(pw, ph, 0) { name = "map painted" };
                Graphics.Blit(mapPhoto, mapPainted, paint);
            }

            // map sheet shifted slightly right so the bottom-left Polaroid card sits cleanly over open water/margin
            var frame = Framed(scr, "frame", false).rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(110, -14), new Vector2(pw + 52, ph + 52));
            Decorate(frame);
            if (poppedFor != openPanel) { UiMotion.PopIn(frame); poppedFor = openPanel; }
            var mask = Panel(frame, "mask", Color.white, FlatRound, false).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -26), new Vector2(pw, ph));
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var photo = Rect("photo", mask).Fill().gameObject.AddComponent<RawImage>(); photo.texture = paint ? mapPainted : mapPhoto; photo.raycastTarget = false;
            var marks = Rect("marks", frame).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -26), new Vector2(pw, ph));
            Vector2 At(Vector3 p) => new Vector2(p.x / T * cell, p.z / T * cell);

            var legend = new List<(string icon, string label)>();
            var signed = new HashSet<string>();
            var taken = new List<Rect>();
            var pins = new List<(Vector2 at, string icon)>();
            Vector2 me = session.player ? At(session.player.position) : new Vector2(-999, -999);
            if (session.player) taken.Add(new Rect(me.x - 80, me.y - 24, 160, 124));
            foreach (var sp in session.Area.MapSpots())
            {
                if (!MapKinds.TryGetValue(sp.kind, out var k)) continue;
                if (!legend.Any(l => l.label == k.label)) legend.Add((k.icon, k.label));
                var at = At(sp.pos);
                if (k.sign && signed.Add(k.label)) Sign(marks, at, k.icon, k.label, taken);
                else if (!pins.Any(q => q.icon == k.icon && Vector2.Distance(q.at, at) < 44)) { pins.Add((at, k.icon)); Pin(marks, at, k.icon); }
            }
            if (session.player)
            {
                var pin = Rect("you", marks).Place(new Vector2(0, 1), new Vector2(0.5f, 0), me + new Vector2(0, -4), new Vector2(58, 58));
                var pi = pin.gameObject.AddComponent<Image>(); pi.sprite = Pointer; pi.color = Red; pi.raycastTarget = false;
                pin.localEulerAngles = new Vector3(0, 0, -90);   // teardrop tip pointing down onto the hero's tile
                var inner = KitImage(pin, "hud_pets", 28); inner.rectTransform.Place(new Vector2(0.42f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(28, 28));
                inner.rectTransform.localEulerAngles = new Vector3(0, 0, 90);
                UiMotion.Bob(pin, 5, 1.1f);
                Chip(marks, "你在这里", Picked, 128, 38).Place(new Vector2(0, 1), new Vector2(0.5f, 0), me + new Vector2(0, 56), new Vector2(128, 38));
            }

            // top header ribbon + back button top-left & close button top-right
            if (HeaderRibbon is Sprite rib)
            {
                var hb = Rect("map title", scr).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(110, -18), new Vector2(440, 82)).gameObject.AddComponent<Image>();
                hb.sprite = rib; hb.type = Image.Type.Sliced; hb.pixelsPerUnitMultiplier = 1.6f; hb.raycastTarget = false;
                Label(hb.rectTransform, "地图 · " + title, FsTitle - 2, WoodDark, true).rectTransform.Fill();
            }
            ((RectTransform)BackButton(scr, Close, 104).transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(32, -22), new Vector2(104, 104));
            ((RectTransform)CloseButton(scr, Close, 104).transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-32, -22), new Vector2(104, 104));

            // bottom-left tilted Polaroid journal card taped over the map corner (owner ref 07_世界地图.jpg)
            RectTransform card;
            var polaSp = FrameArt("polaroid_card");
            if (polaSp)
            {
                var pi = Rect("card", scr).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(34, 28), new Vector2(436, 512)).gameObject.AddComponent<Image>();
                pi.sprite = polaSp; pi.type = Image.Type.Simple; pi.raycastTarget = false;
                var sh = pi.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0.20f, 0.14f, 0.08f, 0.24f); sh.effectDistance = new Vector2(4, -8);
                card = pi.rectTransform;
            }
            else card = Framed(scr, "card", false).rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(34, 28), new Vector2(436, 500));
            card.localRotation = Quaternion.Euler(0, 0, 2.8f);

            var nm = Label(card, title, FsTitle, WoodDark, true, TextAlignmentOptions.Left); nm.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(38, -72), new Vector2(360, 54));
            var ab = Label(card, about, FsMin, Ink, false, TextAlignmentOptions.TopLeft); ab.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(38, -126), new Vector2(360, 102));
            ab.lineSpacing = -4;
            DashedLine(card, -234, 356);
            var shownLegend = legend.Take(8).ToList();
            for (int i = 0; i < shownLegend.Count; i++)
            {
                var (icon, label) = shownLegend[i];
                float lx = 38 + (i % 2) * 182, ly = -250 - (i / 2) * 50;
                KitImage(card, icon, 36).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(lx, ly - 4), new Vector2(36, 36));
                var lt = Label(card, label, FsMin, WoodDark, true, TextAlignmentOptions.Left);
                lt.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(lx + 42, ly), new Vector2(136, 42));
                lt.textWrappingMode = TextWrappingModes.NoWrap; lt.overflowMode = TextOverflowModes.Ellipsis;
            }
            if (id == "expedition" && Explore.TreasureSense(session.S) == 0)
            {
                KitImage(card, "sparkle", 28).rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(34, 38), new Vector2(28, 28));
                var hint = Label(card, "带上会寻宝的伙伴可标出宝箱", FsMin, Note, false, TextAlignmentOptions.Left);
                hint.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(66, 32), new Vector2(336, 40));
            }
        }

        // hand-drawn wood-capped place sign tag on a wooden post
        void Sign(RectTransform parent, Vector2 at, string icon, string label, List<Rect> taken)
        {
            var dummy = Label(parent, label, FsMin, WoodDark, true); dummy.textWrappingMode = TextWrappingModes.NoWrap;
            float w = Mathf.Max(136, dummy.GetPreferredValues(label).x + 76);
            Destroy(dummy.gameObject);

            float lift = 22;
            foreach (var tryLift in new[] { 22f, 78f, -96f, 134f, -152f, 190f })
            {
                var r = new Rect(at.x - w / 2, at.y + tryLift, w, 52);
                if (!taken.Any(o => o.Overlaps(r))) { lift = tryLift; break; }
            }
            taken.Add(new Rect(at.x - w / 2, at.y + lift, w, 52));
            float postLen = lift >= 0 ? lift + 4 : -lift - 50;
            var post = Panel(parent, "post", WoodDark, FlatSmall, false).rectTransform.Place(new Vector2(0, 1), new Vector2(0.5f, lift >= 0 ? 0 : 1), at, new Vector2(5, Mathf.Max(8, postLen)));
            post.SetAsFirstSibling();
            Panel(parent, "foot", Cream, Circle, false).rectTransform.Place(new Vector2(0, 1), new Vector2(0.5f, 0.5f), at, new Vector2(14, 14)).SetAsFirstSibling();

            RectTransform chip;
            if (SignTag is Sprite st)
            {
                var ci = Rect("sign " + label, parent).Place(new Vector2(0, 1), new Vector2(0.5f, 0), at + new Vector2(0, lift), new Vector2(w, 52)).gameObject.AddComponent<Image>();
                ci.sprite = st; ci.type = Image.Type.Sliced; ci.pixelsPerUnitMultiplier = 2.0f; ci.raycastTarget = false;
                var sh = ci.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0.22f, 0.15f, 0.09f, 0.22f); sh.effectDistance = new Vector2(0, -4);
                chip = ci.rectTransform;
            }
            else chip = Panel(parent, "sign " + label, Cream, RoundSmall, false, true).rectTransform.Place(new Vector2(0, 1), new Vector2(0.5f, 0), at + new Vector2(0, lift), new Vector2(w, 52));

            KitImage(chip, icon, 26).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(16, 0), new Vector2(26, 26));
            var t = Label(chip, label, FsMin, WoodDark, true, TextAlignmentOptions.Left); t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.Fill(); t.rectTransform.offsetMin = new Vector2(38, 2); t.rectTransform.offsetMax = new Vector2(-12, -2);
        }

        void Pin(RectTransform parent, Vector2 at, string icon)
        {
            var p = Panel(parent, "pin", Cream, Circle, false, true).rectTransform.Place(new Vector2(0, 1), new Vector2(0.5f, 0.5f), at, new Vector2(46, 46));
            KitImage(p, icon, 30).rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30, 30));
        }

        // ---------- arranging the room ----------
        string decoTab = "bag"; string selectedFurn; int selectedPlaced = -1;

        RectTransform NewDrawer(string title, float width)
        {
            if (box) Destroy(box.gameObject);
            dim.color = new Color(0.08f, 0.05f, 0.03f, 0.14f);
            var scr = Rect("decorate screen", modal).Fill();
            box = scr;
            var drawer = Framed(scr, "drawer", true).rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-24, -10), new Vector2(width, 940));
            Decorate(drawer);
            if (poppedFor != openPanel) { UiMotion.PopIn(drawer); poppedFor = openPanel; }
            if (HeaderRibbon is Sprite rib)
            {
                var hi = Rect("title", drawer).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, 2), new Vector2(Mathf.Min(400, width - 150), 82)).gameObject.AddComponent<Image>();
                hi.sprite = rib; hi.type = Image.Type.Sliced; hi.pixelsPerUnitMultiplier = 1.6f; hi.raycastTarget = false;
                Label(hi.rectTransform, title, FsTitle - 2, WoodDark, true).rectTransform.Fill();
            }
            else
            {
                var head = Panel(drawer, "title", Yellow, null, false, true).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -6), new Vector2(Mathf.Min(400, width - 150), 76));
                Label(head, title, FsTitle - 2, WoodDark, true).rectTransform.Fill();
            }
            ((RectTransform)CloseButton(drawer, Close).transform).Place(new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-16, -16), new Vector2(104, 104));
            return drawer;
        }

        void FillDecorate()
        {
            var s = session.S;
            var room = session.Area as HouseArea;
            var b = NewDrawer("布置小屋", 680);
            var scr = (RectTransform)b.parent;
            var bag = s.inventory.Where(x => House.IsFurniture(x.id)).ToList();
            var placed = House.Of(s).items;
            if (selectedPlaced >= placed.Count) selectedPlaced = -1;

            void Tab(string key, string label, int i)
            {
                var tb = Button(b, label, decoTab == key ? Picked : Cream, WoodDark, FsSub, () => { decoTab = key; selectedFurn = null; selectedPlaced = -1; Fill("decorate"); });
                ((RectTransform)tb.transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(32 + i * 312, -88), new Vector2(304, TouchMin));
            }
            Tab("bag", $"背包里  {bag.Sum(x => x.count)}", 0); Tab("placed", $"已摆好  {placed.Count}", 1);
            var grid = SlotGrid(b, "deco " + decoTab, new Vector2(32, -194), new Vector2(616, 480), new Vector2(114, 114), 10, 5);
            if (decoTab == "bag")
            {
                if (selectedFurn == null || !bag.Any(x => x.id == selectedFurn)) selectedFurn = bag.FirstOrDefault()?.id;
                foreach (var st in bag) { var fid = st.id; Slot(grid, fid, st.count, fid == selectedFurn, () => { selectedFurn = fid; Fill("decorate"); }); }
            }
            else
            {
                if (selectedPlaced < 0 && placed.Count > 0) selectedPlaced = 0;
                for (int i = 0; i < placed.Count; i++) { int idx = i; Slot(grid, placed[i].id, 1, idx == selectedPlaced, () => { selectedPlaced = idx; Fill("decorate"); }); }
            }
            if (room != null) room.HighlightPlaced(decoTab == "placed" ? selectedPlaced : -1);

            var info = SubPanel(b, "info", Hex("f8f1e2"), false).rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 28), new Vector2(616, 224));
            string pick = decoTab == "bag" ? selectedFurn : selectedPlaced >= 0 ? placed[selectedPlaced].id : null;
            if (pick == null)
            {
                Hint(info, decoTab == "bag" ? "还没有家具：在家园的工作台做，或者去小镇杂货铺买" : "还没有摆家具", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560, 90));
                return;
            }
            var art = Rect("art", info).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -18), new Vector2(96, 96)).gameObject.AddComponent<Image>(); art.sprite = Icon(pick); art.preserveAspect = true; art.raycastTarget = false;
            Label(info, Name(pick), FsTitle - 2, WoodDark, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(128, -18), new Vector2(468, 52));
            if (decoTab == "bag")
            {
                Label(info, "会放在你面前的格子上；放不下时换个位置再试", FsMin, Note, false, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(128, -72), new Vector2(468, 54));
                var put = Button(info, "放在面前", Yellow, WoodDark, FsBody, () => room?.PlaceInFront(pick));
                ((RectTransform)put.transform).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-18, 16), new Vector2(250, 90));
                put.interactable = room != null;
                if (room == null) Label(info, "进小屋后才能摆放", FsMin, Red, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(20, 32), new Vector2(320, 46));
            }
            else
            {
                var it = placed[selectedPlaced]; int idx = selectedPlaced;
                Label(info, $"第 {it.x + 1} 列 · 第 {it.y + 1} 行　（左侧工具栏可快捷调整）", FsMin, Note, false, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(128, -74), new Vector2(468, 52));

                // floating vertical left tool strip over the room view (owner ref 06_家园布置.jpg)
                var strip = Framed(scr, "tool strip", true).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(34, 0), new Vector2(148, 430));
                var tools = new (string label, string icon, Color bg, Action act)[]
                {
                    ("移到面前", "act_build", Yellow, () => room?.MoveInFront(idx)),
                    ("旋转", "sparkle", Cream, () => room?.Rotate(idx)),
                    ("收回", "act_chest", CreamDark, () => { room?.PickUp(idx); selectedPlaced = -1; }),
                };
                for (int i = 0; i < tools.Length; i++)
                {
                    var (label, icon, bg, act) = tools[i];
                    var tb = IconButton(strip, icon, label, act, 88, bg);
                    ((RectTransform)tb.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -24 - i * 132), new Vector2(88, 88));
                    tb.interactable = room != null;
                }
            }
        }
    }
}
