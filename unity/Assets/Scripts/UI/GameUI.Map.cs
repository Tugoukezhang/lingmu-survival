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
            {"airship",("act_airship","飞艇",true)}, {"dock",("act_airship","飞艇码头",true)}, {"fire",("act_fire","营火",false)},
            {"campfire",("act_fire","营火",true)}, {"tent",("act_sleep","帐篷",true)}, {"lostbag",("act_chest","失物包",true)},
            {"chest",("act_chest","宝箱",false)}, {"thorn",("act_build","荆棘",false)}, {"npc",("act_talk","居民",false)},
            {"door",("act_door","门",true)}, {"bridge",("act_build","吊桥",true)}, {"home",("act_door","回家园",true)},
            {"north",("lock","断桥",true)}, {"bed",("act_sleep","床",true)}, {"storage",("act_chest","仓库",true)},
            {"ship",("act_ship","出货箱",true)}, {"seeds",("act_seed","种子摊",true)}, {"expand",("act_build","扩建用地",true)},
            {"decorate",("act_build","布置板",true)}
        };
        RenderTexture mapPhoto, mapPainted;

        static void SizePhoto(ref RenderTexture texture, int w, int h, int depth, string name)
        {
            if (texture && (texture.width != w || texture.height != h)) ReleasePhoto(ref texture);
            if (!texture) texture = new RenderTexture(w, h, depth, RenderTextureFormat.ARGB32)
                { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        }

        void FillMap()
        {
            var id = session.Area?.Id;
            var (title, about) = id switch
            {
                "home" => ("家园岛", "你的云上小家。种地、出货、照顾伙伴，坐飞艇去远征。"),
                "town" => ("风铃小镇", "居民们住在这里。聊天、送礼、接委托，杂货铺每天上新技能书。"),
                "house" => ("我的小屋", "摆上亲手做的家具，把小屋布置成喜欢的样子。"),
                _ => ("雾林浮岛", "采集、开宝箱、抓野生宠物。20 点起雾，记得天黑前回飞艇。")
            };
            var scr = NewScreen(); Color sea = Hex("92cdd2"); dim.color = sea;
            Canvas.ForceUpdateCanvases();
            var bg = Rect("map sea", scr).Fill().gameObject.AddComponent<Image>(); bg.color = sea;
            var walk = mover ? mover.map : null;
            if (!walk || walk.Cols == 0 || walk.Rows == 0 || session.Area == null)
            {
                Label(scr, "这里没有地图", FsBody, Ink, true).rectTransform.Fill();
                CloseButton(scr, Close).TopR(20, 14, 96, 96); return;
            }

            // Reference 16:9 canvas coordinates for overlap solver, anchored by normalized viewport UV so aspect changes never shift pins!
            const float RefW = 1920f, RefH = 1080f;
            float w = scr.rect.width > 64 ? scr.rect.width : RefW, h = scr.rect.height > 64 ? scr.rect.height : RefH;
            float aspect = w / h;
            float tile = HomeIslandLayout.TileSize;
            float worldW = walk.Cols * tile, worldH = walk.Rows * tile;
            float unit = Mathf.Max(worldW / (w * .75f), worldH / (h * .83f));
            float cx = worldW * .5f - w * unit * .062f, cz = -worldH * .5f;
            int pw = 1600, ph = Mathf.Clamp(Mathf.RoundToInt(1600 / aspect), 800, 1200);
            SizePhoto(ref mapPhoto, pw, ph, 24, "map photo");
            if (mapPaint) SizePhoto(ref mapPainted, pw, ph, 0, "map painted");
            var cam = new GameObject("map camera").AddComponent<Camera>();
            cam.enabled = false; cam.orthographic = true; cam.orthographicSize = h * unit / 2; cam.aspect = aspect;
            cam.transform.SetPositionAndRotation(new Vector3(cx, 80, cz), Quaternion.Euler(90, 0, 0));
            cam.nearClipPlane = 1; cam.farClipPlane = 300; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = sea;
            cam.cullingMask = ~(1 << 5) & ~(1 << PetStage.Layer);
            Vector2 Uv(Vector3 p)
            {
                float u = .5f + (p.x - cx) / (h * unit * aspect);
                float v = .5f + (p.z - cz) / (h * unit);
                return new Vector2(u, v);
            }
            var meUv = session.player ? Uv(session.player.position) : new Vector2(.5f, .5f);
            var spotsProjected = new List<(Spot sp, Vector2 uv)>();
            foreach (var sp in session.Area.MapSpots()) spotsProjected.Add((sp, Uv(sp.pos)));
            try { CaptureMapCamera(cam, mapPhoto, mapPainted); } finally { Destroy(cam.gameObject); }
            Texture picture = mapPaint && mapPainted ? mapPainted : mapPhoto;
            var photo = Rect("photo", scr).Fill().gameObject.AddComponent<RawImage>(); photo.texture = picture; photo.raycastTarget = false;
            for (int i = 0; i < 4; i++)
            {
                var cl = KitGlyph(scr, "cloud", Resources.Load<Sprite>("UI/Title/title_cloud_" + (i + 1)));
                cl.Dock(i % 2, i / 2, .5f, .5f, i % 2 == 0 ? 74 : -60, i / 2 == 0 ? 80 : -82, 436, 248);
                cl.color = new Color(1, 1, 1, .36f);
            }
            var leaves = Resources.Load<Sprite>("UI/Title/title_leaves");
            if (leaves)
            {
                var lf = KitGlyph(scr, "leaves", leaves); lf.preserveAspect = false; lf.rectTransform.Fill();
                lf.color = new Color(1, 1, 1, .42f);
            }
            else Panel(scr, "sea vignette", Hex("375e63", .26f), Vignette, false).rectTransform.Fill();

            var marks = Rect("marks", scr).Fill();
            var legend = new List<(string icon, string label)>();
            var signed = new HashSet<string>(); var taken = new List<UnityEngine.Rect>(); var pins = new List<(Vector2 uv, string icon)>();
            if (session.player) taken.Add(new UnityEngine.Rect(meUv.x * RefW - 74, meUv.y * RefH - 8, 148, 96));
            taken.Add(new UnityEngine.Rect(16, 16, 438, 430));
            foreach (var (sp, uv) in spotsProjected)
            {
                if (!MapKinds.TryGetValue(sp.kind, out var kind)) continue;
                if (!legend.Any(l => l.label == kind.label)) legend.Add((kind.icon, kind.label));
                if (kind.sign && signed.Add(kind.label)) Sign(marks, uv, kind.icon, kind.label, taken, RefW, RefH);
                else if (!pins.Any(p => p.icon == kind.icon && ((p.uv.x - uv.x) * RefW) * ((p.uv.x - uv.x) * RefW) + ((p.uv.y - uv.y) * RefH) * ((p.uv.y - uv.y) * RefH) < 42 * 42))
                { pins.Add((uv, kind.icon)); Pin(marks, uv, kind.icon); }
            }
            if (session.player)
            {
                var you = Panel(marks, "you", Yellow, UiKit.Pointer, false).Dock(meUv.x, meUv.y, .5f, .5f, 0, 18, 46, 46);
                you.localEulerAngles = new Vector3(0, 0, -90);
                var here = Panel(marks, "chip here", Hex("fff3d6"), Capsule, false, true).Dock(meUv.x, meUv.y, .5f, 0, 0, 42, 134, 40);
                Single(Label(here, "你在这里", FsMin, WoodDark, true)).Pad(8, 0, 8, 0);
            }

            // White border belongs to the small print, never to the island.
            var card = Panel(scr, "card", Hex("fffcf5"), FlatSmall, false, true).LowL(42, 34, 396, 392);
            card.localEulerAngles = new Vector3(0, 0, 2);
            var snap = Rect("print", card).TopL(12, 12, 372, 104).gameObject.AddComponent<RawImage>();
            snap.texture = mapPhoto ? mapPhoto : picture; snap.raycastTarget = false;
            float uvW = .44f, uvH = uvW * (w / h) / (372f / 104);
            snap.uvRect = new UnityEngine.Rect(.56f - uvW / 2, .52f - uvH / 2, uvW, uvH);
            var body = Rect("card text", card).Pad(0, 0, 0, 0);
            body.localEulerAngles = new Vector3(0, 0, -2);
            Label(body, title, FsTitle, WoodDark, true, TextAlignmentOptions.Left).TopL(22, 122, 352, 56);
            var ab = Label(body, about, FsMin, Ink, false, TextAlignmentOptions.TopLeft); ab.TopL(22, 180, 352, 104); ab.lineSpacing = -2;
            DashedLine(body, -292, 352);
            bool hint = id == "expedition" && Explore.TreasureSense(session.S) == 0;
            int count = Mathf.Min(hint ? 2 : 4, legend.Count);
            for (int i = 0; i < count; i++)
            {
                float x = 22 + i % 2 * 178, y = 300 + i / 2 * 38;
                KitImage(body, legend[i].icon, 30).TopL(x, y + 4, 30, 30);
                Single(Label(body, legend[i].label, FsMin, Ink, false, TextAlignmentOptions.Left)).TopL(x + 38, y, 133, 38);
            }
            if (hint) Single(Label(body, "带上寻宝伙伴可标出宝箱", FsMin, Muted)).LowL(14, 10, 364, 40);
            var topPill = Panel(scr, "map heading", Color.white, DarkGlass, false).TopL(32, 24, 290, 54);
            Single(Label(topPill, "地图 · " + title, FsBody, Milk, true)).Pad(16, 0, 16, 0);
            CloseButton(scr, Close, 92).TopR(20, 12, 92, 92);
            poppedFor = openPanel;
        }

        void Sign(RectTransform parent, Vector2 uv, string icon, string label, List<UnityEngine.Rect> taken, float w, float h)
        {
            var chip = Panel(parent, "sign " + label, Color.white, SignTag, false).rectTransform;
            var t = Single(Label(chip, label, FsMin, Milk, true, TextAlignmentOptions.Left)); t.Pad(28, 0, 10, 0);
            float width = Mathf.Max(92, t.GetPreferredValues(label).x + 46);
            var at = new Vector2(uv.x * w, uv.y * h);
            UnityEngine.Rect best = default; float score = float.MaxValue;
            foreach (float lift in new[] { 12f, 54f, -48f, 96f, -92f, 138f, -134f })
            {
                float x = Mathf.Clamp(at.x - width / 2, 16, w - width - 16);
                float y = Mathf.Clamp(at.y + lift, 16, h - 72);
                var r = new UnityEngine.Rect(x, y, width, 42);
                float cost = taken.Count(o => o.Overlaps(r)) * 1000 + Mathf.Abs(lift);
                if (cost < score) { best = r; score = cost; }
                if (cost < 1000) break;
            }
            taken.Add(best);
            var delta = best.position + new Vector2(width * .5f, 21f) - at;
            chip.Dock(uv.x, uv.y, .5f, .5f, delta.x, delta.y, width, 42);
            Panel(chip, "dot", Yellow, Circle, false).Dock(0, .5f, .5f, .5f, 15, 0, 9, 9);
            var end = new Vector2(best.center.x, best.center.y > at.y ? best.yMin : best.yMax);
            var d = end - at;
            if (d.magnitude > 24)
            {
                var leader = Panel(parent, "leader", Hex("544440", .52f), FlatSmall, false).Dock(uv.x, uv.y, 0, .5f, 0, 0, d.magnitude, 2);
                leader.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg); leader.SetAsFirstSibling();
            }
        }
        void Pin(RectTransform parent, Vector2 uv, string icon)
        {
            var p = Panel(parent, "pin", Hex("fffcf4", .86f), FlatCircle, false).Dock(uv.x, uv.y, .5f, .5f, 0, 0, 36, 36);
            KitImage(p, icon, 26).Middle(0, 0, 26, 26);
        }

        string decoTab = "bag", selectedFurn;
        int selectedPlaced = -1;
        RectTransform NewDrawer(string title, float width)
        {
            RetireBox(); dim.color = new Color(.1f, .08f, .06f, .11f);
            box = Rect("decorate screen", modal).Fill();
            var d = Framed(box, "drawer").Dock(1, .5f, 1, .5f, -24, 0, width, 884);
            KitHeading(d, title, width); CloseButton(d, Close, 84).TopR(14, 6, 84, 84);
            if (poppedFor != openPanel) { UiMotion.PopIn(d); poppedFor = openPanel; }
            return d;
        }
        void FillDecorate()
        {
            var s = session.S; var room = session.Area as HouseArea;
            var b = NewDrawer("布置小屋", 550); var scr = (RectTransform)b.parent;
            var bag = s.inventory.Where(st => House.IsFurniture(st.id)).ToList();
            var placed = House.Of(s).items;
            if (selectedPlaced >= placed.Count) selectedPlaced = -1;
            void Tab(string key, string label, string icon, int i)
            {
                var hit = Panel(b, "button " + label, Color.clear, FlatSmall); hit.TopL(34 + i * 88, 87, 88, 88);
                KitClick(hit, () => { decoTab = key; selectedFurn = null; selectedPlaced = -1; Fill("decorate"); });
                var face = Panel(hit.transform, "face", decoTab == key ? Yellow : Hex("e5dcc9"), FlatSmall, false).Middle(0, 0, 68, 68);
                KitImage(face, icon, 44).Middle(0, 0, 44, 44);
            }
            Tab("bag", $"背包里  {bag.Sum(x => x.count)}", "hud_bag", 0);
            Tab("placed", $"已摆好  {placed.Count}", "act_build", 1);
            Label(b, decoTab == "bag" ? $"背包里 · {bag.Sum(x => x.count)}" : $"已摆好 · {placed.Count}", FsMin, Muted,
                false, TextAlignmentOptions.Right).TopR(36, 105, 225, 50);
            var grid = SlotGrid(b, "deco " + decoTab, new Vector2(38, -185), new Vector2(474, 438), Vector2.one * 110, 10, 4);
            if (decoTab == "bag")
            {
                if (!bag.Any(st => st.id == selectedFurn)) selectedFurn = bag.FirstOrDefault()?.id;
                foreach (var st in bag)
                {
                    var id = st.id; Slot(grid, id, st.count, id == selectedFurn, () => { selectedFurn = id; Fill("decorate"); });
                }
            }
            else
            {
                if (selectedPlaced < 0 && placed.Count > 0) selectedPlaced = 0;
                for (int i = 0; i < placed.Count; i++)
                { int idx = i; Slot(grid, placed[i].id, 1, idx == selectedPlaced, () => { selectedPlaced = idx; Fill("decorate"); }); }
            }
            for (int i = grid.childCount; i < 16; i++) Slot(grid, null, 0, false, null);
            if (room != null) room.HighlightPlaced(decoTab == "placed" ? selectedPlaced : -1);
            var info = SubPanel(b, "info").LowL(32, 32, 486, 214);
            string pick = decoTab == "bag" ? selectedFurn : selectedPlaced >= 0 ? placed[selectedPlaced].id : null;
            if (pick == null)
            {
                Hint(info, decoTab == "bag" ? "还没有家具：在工作台制作，或去小镇杂货铺买" : "还没有摆家具",
                    Vector2.one * .5f, Vector2.zero, new Vector2(428, 112)); return;
            }
            KitGlyph(info, "art", Icon(pick)).TopL(14, 17, 84, 84);
            Single(Label(info, Name(pick), FsBody, Ink, true, TextAlignmentOptions.Left)).TopL(111, 16, 356, 50);
            if (decoTab == "bag")
            {
                Label(info, room != null ? "放在面前的格子上；放不下时换个位置再试。" : "进小屋后才能摆放",
                    FsMin, Muted, false, TextAlignmentOptions.Left).TopL(111, 66, 356, 70);
                var put = Button(info, "放在面前", Yellow, WoodDark, FsBody, () => room?.PlaceInFront(pick));
                put.SetLabel("放置"); put.LowR(16, 12, 208, 67); put.interactable = room != null; return;
            }
            int index = selectedPlaced; var it = placed[index];
            Label(info, $"第 {it.x + 1} 列 · 第 {it.y + 1} 行\n用左侧工具调整位置", FsMin, Muted, false, TextAlignmentOptions.Left).TopL(111, 72, 356, 95);
            var strip = Panel(scr, "tool strip", Hex("fffcf4"), FlatRound, true, true).Dock(0, .5f, 0, .5f, 30, 0, 138, 352);
            var tools = new (string label, string icon, Action act)[]
            {
                ("移到面前","act_build",() => room?.MoveInFront(index)), ("旋转","sparkle",() => room?.Rotate(index)),
                ("收回","act_chest",() => { selectedPlaced = -1; room?.PickUp(index); })
            };
            for (int i = 0; i < tools.Length; i++)
            {
                var (label, icon, act) = tools[i];
                var hit = Panel(strip, "button " + label, Color.clear, FlatSmall); hit.TopL(5, 9 + i * 112, 128, 110);
                var bt = KitClick(hit, act); bt.interactable = room != null;
                KitImage(hit.transform, icon, 46).TopL(41, 9, 46, 46);
                Single(Label(hit.transform, label, FsMin, WoodDark)).LowL(2, 10, 124, 40);
                if (i < 2) Panel(strip, "rule", Rule, FlatSmall, false).TopL(20, 120 + i * 112, 98, 1.5f);
            }
        }
    }
}
