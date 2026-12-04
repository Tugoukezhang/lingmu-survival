// 风铃小镇 (web scenes/play/town.js): an oval island 34×22 tiles, three houses with their residents in front,
// a fountain and four street lamps on the plaza, the rope bridge home on the east edge, the broken bridge north.
// 11-29 (WP-2A): the scenery that was only to look at now does something - Granny's produce crates buy one crop a day
// at 1.3x, the fountain takes one wish a day, Ali's workbench shows the town works, Lumi's telescope opens the dex.
using System.Collections.Generic;
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    public class TownArea : Area
    {
        public override string Id => "town";
        public const int W = 34, H = 22;
        const float InteractRange = 70f / GameSession.PxPerMeter;

        public struct House { public string npc, model, sign; public int x, y, w, h, sx, sy; public float yaw; }
        public static readonly House[] Houses =
        {
            new House { npc = "granny", model = "bld_shop_granny", sign = "铃奶奶杂货铺", x = 7, y = 4, w = 5, h = 3, sx = 9, sy = 8, yaw = 90 },
            new House { npc = "ali", model = "bld_workshop", sign = "阿栗木工坊", x = 21, y = 4, w = 5, h = 3, sx = 23, sy = 8, yaw = 90 },
            new House { npc = "lumi", model = "bld_lab", sign = "露米宠物研究所", x = 14, y = 15, w = 5, h = 3, sx = 16, sy = 13, yaw = 270 },
        };

        public IslandWalkMap walk;
        readonly List<Spot> spots = new List<Spot>();
        Vector2Int bridgeTile, northTile;

        public static bool Land(int x, int y) { float cx = W / 2f, cy = H / 2f; return x >= 0 && y >= 0 && x < W && y < H && Mathf.Pow((x + 0.5f - cx) / 15.6f, 2) + Mathf.Pow((y + 0.5f - cy) / 9.6f, 2) < 1; }

        // the town's ground: an oval meadow, a paved plaza, paths to the bridges and to each house's door
        public static IslandShape Shape()
        {
            var (east, north) = Bridges();
            var plaza = new Vector2(W / 2f, H / 2f);
            var shape = new IslandShape { cols = W, rows = H, seed = 777, land = Land, meadow = plaza - new Vector2(0.5f, 0.5f) };
            shape.curves.Add((new Vector2(east.x + 0.5f, east.y + 0.5f), plaza, 0.04f, 1.0f));
            shape.curves.Add((plaza + new Vector2(-2.2f, 0), plaza + new Vector2(2.2f, 0), 0, -3.6f));
            shape.curves.Add((plaza, new Vector2(north.x + 0.5f, north.y + 0.5f), 0, 0.9f));
            foreach (var h in Houses) shape.curves.Add((plaza, new Vector2(h.sx + 0.5f, h.sy + 0.5f), 0.1f, 0.9f));
            return shape;
        }

        public static (Vector2Int east, Vector2Int north) Bridges()
        {
            int row = H / 2, ex = W - 1; while (!Land(ex, row)) ex--;
            int bx = W / 2, by = 0; while (!Land(bx, by)) by++;
            return (new Vector2Int(ex, row), new Vector2Int(bx, by));
        }

        void Awake()
        {
            (bridgeTile, northTile) = Bridges();
            spots.Add(new Spot { kind = "home", verb = "回家", label = "吊桥 · 过桥回家", pos = HomeIslandLayout.TileToWorld(bridgeTile.x + 0.55f, bridgeTile.y) });
            foreach (var h in Houses)
            {
                var n = GameData.Npcs[h.npc];
                spots.Add(new Spot { kind = "npc", key = h.npc, verb = "聊天", label = $"{n.name} · {n.role}", pos = HomeIslandLayout.TileToWorld(h.sx, h.sy) });
            }
            spots.Add(new Spot { kind = "north", verb = "修桥", label = "断桥 · 需要修理", pos = HomeIslandLayout.TileToWorld(northTile.x, northTile.y) });
            // the crates right of Granny's door, the workbench right of Ali's, the telescope on Lumi's porch (models' own props)
            var g = Houses[0]; var a = Houses[1]; var l = Houses[2];
            spots.Add(new Spot { kind = "basket", verb = "卖菜", label = "果蔬筐", pos = HomeIslandLayout.TileToWorld(g.sx + 1.4f, g.sy - .6f) });
            spots.Add(new Spot { kind = "fountain", verb = "许愿", label = "喷泉 · 每天许一个愿", pos = HomeIslandLayout.TileToWorld(W / 2f - .5f, H / 2f - .5f) });
            spots.Add(new Spot { kind = "works", verb = "看工程", label = "阿栗的工作台 · 小镇工程和工具升级", pos = HomeIslandLayout.TileToWorld(a.sx + 1.4f, a.sy - .6f) });
            spots.Add(new Spot { kind = "telescope", verb = "观察", label = "露米的望远镜 · 宠物图鉴", pos = HomeIslandLayout.TileToWorld(l.sx - 1f, l.sy + .8f) });
        }

        public override bool CanStand(Vector3 p) => !walk || walk.FootFits(p);
        public override Vector3 ArrivePoint(GameState s) => HomeIslandLayout.TileToWorld(bridgeTile.x - 1.35f, bridgeTile.y);

        public override IEnumerable<Spot> MapSpots() => spots;

        public override Spot CurrentSpot(Vector3 p)
        {
            Spot best = null; float bestD = InteractRange;
            foreach (var s in spots)
            {
                // the fountain's basin keeps the hero ~1.2 m from its centre, and Lumi stands just south of it
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(s.pos.x, s.pos.z)) - (s.kind == "npc" ? 0.25f : s.kind == "fountain" ? 0.5f : 0);
                if (s.kind == "home" && d > 1.12f) continue;
                if (d < bestD) { bestD = d; best = s; }
            }
            if (best?.kind == "north" && (S.world?.bridge ?? false)) { best.verb = "祈愿"; best.label = "星光之桥 · 每天一次祈愿"; }
            if (best?.kind == "basket")
            {
                string crop = Errands.BasketCrop(S); int left = Errands.BasketLeft(S);
                best.label = crop == null ? "果蔬筐" : left <= 0 ? "果蔬筐 · 今天收满了，明天再来"
                    : $"果蔬筐 · 今天收{GameData.Item(crop).name} {Errands.BasketPrice(S)}/个（还收 {left} 个）";
            }
            if (best?.kind == "fountain") best.label = Errands.WishedToday(S) ? "喷泉 · 今天许过愿了" : "喷泉 · 每天许一个愿";
            return best;
        }

        public override string Act(Spot s)
        {
            switch (s.kind)
            {
                case "home": Session.GoTo("home"); return null;
                case "npc": return "talk:" + s.key;
                case "north":
                    if (!(S.world?.bridge ?? false)) return "repair";
                    var gift = Progress.ClaimBridgeGift(S);
                    Session.Say(gift == null ? "今天已经许过愿啦，明天再来吧" : $"星光祈愿：四叶草 +{gift.clover}" + (gift.seed != null ? $"，{GameData.Item(gift.seed).name} ×1" : ""));
                    return null;
                case "basket":
                {
                    var r = Errands.SellToBasket(S);
                    string name = r.crop != null ? GameData.Item(r.crop).name : "作物";
                    if (r.ok) { Session.Say("铃奶奶：" + TownLines.Fill(TownLines.Pick(S, "basket.sold", "收下 {n}{unit}{item}：四叶草 +{clover}"), r.crop, r.n, r.clover)); UI.GameAudio.Play("coin"); Session.Save(); }
                    else Session.Say(r.reason == "full" ? TownLines.Pick(S, "basket.full", "今天的果蔬筐收满啦，明天再来")
                        : TownLines.Fill(TownLines.Pick(S, "basket.none", "今天收{item}，背包里还没有哦"), r.crop));
                    return null;
                }
                case "fountain":
                {
                    var w = Errands.MakeWish(S);
                    if (w == null) { Session.Say("今天已经许过愿了，明天再来吧"); return null; }
                    UI.GameAudio.Play("sparkle"); Impact.Puff(s.pos + Vector3.up * .9f, "crystal", .35f);
                    Session.Say(w.item != null ? TownLines.Fill(TownLines.Pick(S, "wish.item", "你许了个愿……{item} ×{n}"), w.item, w.n)
                        : TownLines.Fill(TownLines.Pick(S, "wish.clover", "你许了个愿……四叶草 +{n}"), null, w.clover));
                    Session.Save();
                    return null;
                }
                case "works": return "works";
                case "telescope": return "dex";
            }
            return null;
        }
    }
}
