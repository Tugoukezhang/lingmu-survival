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
            {"chest",("act_chest","宝箱",false)}, {"thorn",("act_thorn","荆棘",false)}, {"npc",("act_talk","居民",false)},
            {"crystal",("act_pickaxe","稀有雾晶",false)},
            {"door",("act_door","门",true)}, {"bridge",("act_build","吊桥",true)}, {"home",("act_door","回家园",true)},
            {"north",("lock","断桥",true)}, {"bed",("act_sleep","床",true)}, {"storage",("act_chest","仓库",true)},
            {"ship",("act_ship","出货箱",true)}, {"seeds",("act_seed","种子摊",true)}, {"expand",("act_build","扩建用地",true)},
            // 12-13 (QW, owner feedback): Keep the bridge pin, but name the completed landmark correctly.
            {"decorate",("act_build","布置板",true)}, {"lighthouse",("act_build","灯塔",true)}
        };
        // 12-13 (QW, owner feedback): Preserve GameUI's release hooks. Only mapPainted needs storage, shared by both views. 建议
        RenderTexture mapPhoto, mapPainted;
        MapPaintLayer chart;
        RawImage miniSea, miniPaper, miniFog;
        Vector2 mapPan, lastMiniCenter;
        float lastMiniSpan;
        float mapZoom = 1f;
        Texture2D cloudMask;
        Material mapCloudInk;
        byte[] cloudOpacity;
        int cloudRevision = -1, miniRevision = -1;
        bool cloudsFading;

        // 12-13 (QW, owner feedback): Build adds the modal directly to this canvas after the HUD, before BuildGuide's first RenderMinimap.
        void OnTransformChildrenChanged()
        {
            if (miniRt && miniMe && miniRoot && !chart) BindMapHud();
        }

        // 12-13 (QW, owner feedback): Detach both unused targets so even the first legacy capture returns at its !miniRt guard.
        void BindMapHud()
        {
            var raw = miniRoot.GetComponentInChildren<RawImage>(true);
            if (!raw) return;
            ReleasePhoto(ref miniRt); ReleasePhoto(ref miniPaintRt);
            nextMini = float.PositiveInfinity;
            raw.texture = null;
            chart = miniRoot.gameObject.AddComponent<MapPaintLayer>();
            if (session.Area is HouseArea) return;
            miniSea = raw;
            miniPaper = MapImage(raw.transform.parent, "mini chart");
            chart.Follow = FollowMap;
            FollowMap();
        }

        // 12-13 (QW, owner feedback): A north-up view uses world x and -z, with no camera height or perspective correction. 建议
        static Vector2 MapPoint(Vector3 p) => new Vector2(p.x, -p.z) / HomeIslandLayout.TileSize;
        static RawImage MapImage(Transform parent, string name)
        {
            var image = Rect(name, parent).Fill().gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            return image;
        }

        // 12-13 (QW, owner feedback): An old save without coverage gets the entire island. Do not call IsCharted on incomplete data. 建议
        bool HasChart(ExpeditionArea ex) => ex && ex.Island != null &&
            (session.S.expedition?.chartedCells?.Length ?? 0) * 8 >= ex.Island.cols * ex.Island.rows;

        // 12-13 (QW, owner feedback): Reuse the full map's texture, not its discovery timer. Only upload when the chart changes. 建议
        void FollowMap()
        {
            if (!session.player || !mover || !mover.map || !mapPaint || !session.Area || mover.map.Cols == 0 || mover.map.Rows == 0) return;
            if (chart.NeedsPaint || !mapPainted || !mapPainted.IsCreated())
                chart.Paint(session, mover.map, mapPaint, ref mapPainted);
            var ex = session.Area as ExpeditionArea;
            // 12-13 (QW, owner feedback): Keep the uncovered fallback valid if chart data becomes available after the first frame. 建议
            bool hasFog = HasChart(ex);
            if (miniFog && miniFog.enabled != hasFog)
            {
                miniFog.enabled = hasFog; miniRevision = -1;
            }
            if (hasFog)
            {
                if (!miniFog) { miniFog = CloudLayer(miniPaper.transform.parent, ex, "mini clouds"); lastMiniSpan = 0; }
                if (miniRevision != ex.ChartRevision)
                {
                    var bits = session.S.expedition.chartedCells;
                    for (int i = 0; i < cloudOpacity.Length; i++)
                        cloudOpacity[i] = (bits[i >> 3] & (1 << (i & 7))) == 0 ? byte.MaxValue : (byte)0;
                    cloudMask.SetPixelData(cloudOpacity, 0); cloudMask.Apply(false, false);
                    miniRevision = ex.ChartRevision; cloudRevision = -1;
                }
            }
            // 12-13 (QW, owner feedback): Match UpdateMinimapPins' 72 UI units per 11 metres and the actual mask diameter. 建议
            float span = miniPaper.rectTransform.rect.width * (11f / 72f) / HomeIslandLayout.TileSize;
            var center = MapPoint(session.player.position);
            if (span <= 0 || center == lastMiniCenter && span == lastMiniSpan) return;
            lastMiniSpan = span; lastMiniCenter = center;
            Window(miniSea, miniPaper, miniFog, center, Vector2.one * span);
        }

        // 12-13 (QW, owner feedback): Extend the cloud sea past the paper in the same world coordinates as the paint shader. 建议
        void Window(RawImage sea, RawImage paper, RawImage fog, Vector2 center, Vector2 size)
        {
            var b = chart.Bounds;
            float left = center.x - size.x * .5f, bottom = center.y + size.y * .5f;
            if (sea)
            {
                // 12-13 (QW, owner feedback): Keep cloud puffs aligned through zoom and pan on both map windows.
                var sky = chart.SkyBounds;
                sea.texture = chart.Sea;
                sea.uvRect = new UnityEngine.Rect((left - sky.x) / sky.width, (sky.yMax - bottom) / sky.height,
                    size.x / sky.width, size.y / sky.height);
            }
            paper.texture = mapPainted;
            paper.uvRect = new UnityEngine.Rect((left - b.x) / b.width, (b.yMax - bottom) / b.height, size.x / b.width, size.y / b.height);
            if (fog) fog.uvRect = new UnityEngine.Rect(left / cloudMask.width, bottom / cloudMask.height,
                size.x / cloudMask.width, -size.y / cloudMask.height);
            if (sea && session.Area is ExpeditionArea)
            {
                // 12-24 (Claude): the clouds of the expedition chart are cut out of one painted sea. The same sea lies under the paper, corner on corner, so that no
                // edge of a picture shows; the round one takes a calm piece of it. 建议
                var part = sea == miniSea ? new UnityEngine.Rect(.30f, .36f, .18f, .32f) : new UnityEngine.Rect(0, 0, 1, 1);
                sea.texture = Resources.Load<Texture2D>("UI/Frame/expedition_cloud_sea"); sea.uvRect = part;
                if (fog && fog.TryGetComponent<SheetUv>(out var page) && page.part != part) { page.part = part; fog.SetVerticesDirty(); }
            }
        }

        // 12-13 (QW, owner feedback): Both views can share this small mask because SetHud hides the circle while a panel is open. 建议
        RawImage CloudLayer(Transform parent, ExpeditionArea ex, string name)
        {
            int w = ex.Island.cols, h = ex.Island.rows;
            if (!cloudMask)
            {
                cloudMask = new Texture2D(w, h, TextureFormat.Alpha8, false, true)
                    { name = "expedition map coverage", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                cloudOpacity = new byte[w * h];
                mapCloudInk = new Material(Resources.Load<Shader>("Shaders/ExpeditionMapClouds"));
                mapCloudInk.SetTexture("_Puff", MapWash.texture);
                mapCloudInk.SetTexture("_Sea", Resources.Load<Texture2D>("UI/Frame/expedition_cloud_sea"));
                mapCloudInk.SetVector("_Grid", new Vector4(w, h, 0, 0));
            }
            var layer = MapImage(parent, name);
            layer.texture = cloudMask; layer.material = mapCloudInk; layer.gameObject.AddComponent<SheetUv>();
            return layer;
        }

        // 12-13 (QW, owner feedback): Let only a full chart opening consume pending fades. Re-sync the circle on return. 建议
        void UpdateMapClouds(ExpeditionArea ex)
        {
            if (!cloudMask || !HasChart(ex) || !cloudsFading && cloudRevision == ex.ChartRevision) return;
            cloudsFading = ex.SampleMapClouds(cloudOpacity, Time.unscaledTime);
            cloudRevision = ex.ChartRevision; miniRevision = -1;
            cloudMask.SetPixelData(cloudOpacity, 0); cloudMask.Apply(false, false);
        }

        Vector3? ChartGoal(ExpeditionArea ex)
        {
            if (!goalAt.HasValue || !ex || ex.IsCharted(goalAt.Value) ||
                ExpeditionArea.SensesMark(Explore.TreasureSense(session.S), goal?.place)) return goalAt;
            // Keep guidance at the edge of explored ground. The pin mustn't identify a hidden landmark.
            // Check each crossed tile. Fixed distance samples can skip a sliver of fog
            // at a diagonal corner and put the arrow on a different explored patch.
            var from = session.player.position;
            var a = MapPoint(from);
            var delta = MapPoint(goalAt.Value) - a;
            float FirstEdge(float start, float d) => d == 0 ? float.PositiveInfinity :
                (Mathf.Floor(start) + (d > 0 ? 1 : 0) - start) / d;
            float x = FirstEdge(a.x, delta.x), y = FirstEdge(a.y, delta.y);
            float t = 0;
            while (t < 1)
            {
                float end = Mathf.Min(1, Mathf.Min(x, y));
                if (end > t && !ex.IsCharted(Vector3.Lerp(from, goalAt.Value, (t + end) * .5f))) break;
                t = end;
                if (x == end) x += 1 / Mathf.Abs(delta.x);
                if (y == end) y += 1 / Mathf.Abs(delta.y);
            }
            // Stay on the known side even when the target is exactly at a tile edge.
            return Vector3.Lerp(from, goalAt.Value, t - .01f / Mathf.Max(1, delta.magnitude));
        }

        void FillMap()
        {
            var id = session.Area?.Id;
            bool isHouse = id == "house";
            var (title, about) = id switch
            {
                "home" => ("家园岛", "你的云上小家。种地、出货、照顾伙伴，坐飞艇去远征。"),
                "town" => ("风铃小镇", "居民们住在这里。聊天、送礼、接委托，杂货铺每天上新技能书。"),
                "house" => ("我的小屋", "摆上亲手做的家具，把小屋布置成喜欢的样子。"),
                _ => ("雾林浮岛", Night.IsFoggy(session.S.clock) ? "已起雾，尽快返航或扎营" : "20 点起雾，天黑前返航或扎营")
            };
            // 12-13 (QW, owner feedback): Match uncovered safe-area margins to the new pale sky paper. 建议
            var scr = NewScreen();
            dim.color = isHouse ? Hex("EDE4D0") : Hex("CFEBF9");
            Canvas.ForceUpdateCanvases();
            var walk = mover ? mover.map : null;
            if (!walk || walk.Cols == 0 || walk.Rows == 0 || session.Area == null || !mapPaint)
            {
                // 12-13 (QW, owner feedback): 无地图时仅提示条占用中央区域，文字框避开关闭键。 建议
                var empty = Panel(scr, "empty chart", Color.white, TipCard, false).Middle(0, 0, 36 * GridStep, 9 * GridStep);
                Single(Label(empty, "这里没有地图", FsBody, Ivory, true)).Pad(2 * GridStep, 4, 2 * GridStep, 4);
                CloseButton(scr, Close).TopR(20, 14, 96, 96); return;
            }
            if (!chart) chart = miniRoot.gameObject.AddComponent<MapPaintLayer>();
            chart.Paint(session, walk, mapPaint, ref mapPainted);

            // 12-13 (QW, owner feedback): Fit a metre-square grid and allow for the town tower and southern moorings. Keep player-biased zoom. 建议
            float w = scr.rect.width > 64 ? scr.rect.width : 1920, h = scr.rect.height > 64 ? scr.rect.height : 1080;
            float zoom = Mathf.Clamp(mapZoom, .85f, 1.65f);
            bool town = id == "town";
            float scale = Mathf.Min(w * .8f / (walk.Cols + 5), h * .92f / (walk.Rows + (town ? 10 : 2)));
            var middle = new Vector2(walk.Cols * .5f, walk.Rows * .5f);
            var focus = middle + new Vector2(w * (town ? .02f : -.05f) / scale, town ? -4.48f : isHouse ? -.5f : .85f);
            // 登岛初期将已走过的区域放到任务卡旁，探索范围变大后自然回到全岛。
            var ex = session.Area as ExpeditionArea;
            bool charted = HasChart(ex);
            if (charted)
            {
                var bits = session.S.expedition.chartedCells;
                int cols = ex.Island.cols, rows = ex.Island.rows;
                var lo = new Vector2(cols, rows);
                var hi = Vector2.zero;
                for (int i = 0; i < cols * rows; i++)
                {
                    if ((bits[i >> 3] & (1 << (i & 7))) == 0) continue;
                    var cell = new Vector2(i % cols, i / cols);
                    lo = Vector2.Min(lo, cell);
                    hi = Vector2.Max(hi, cell + Vector2.one);
                }
                if (hi.x > lo.x)
                {
                    var extent = hi - lo;
                    float fit = Mathf.Min(w * .60f / (extent.x + 5), h * .72f / (extent.y + 4));
                    float amount = Mathf.InverseLerp(scale, scale * 1.55f, fit);
                    scale *= 1 + .55f * amount;
                    focus = Vector2.Lerp(focus, (lo + hi) * .5f - Vector2.right * (.07f * w / scale), amount);
                }
            }
            // Keep the point under the mouse fixed on wheel zoom, and the panned centre fixed on the rail.
            var fitted = focus;
            Vector2 FocusAt(float z) => session.player && z > 1.05f
                ? Vector2.Lerp(fitted, MapPoint(session.player.position), Mathf.Clamp01((z - 1) * .75f)) : fitted;
            focus = FocusAt(zoom);
            var span = new Vector2(w, h) / (scale * zoom);
            if (poppedFor != "map") mapPan = Vector2.zero;
            var limit = new Vector2(walk.Cols, walk.Rows) * .5f;
            Vector2 ClampPan(Vector2 p) => Vector2.Min(limit, Vector2.Max(-limit, p));
            mapPan = ClampPan(mapPan);
            var center = focus + mapPan;
            Vector2 Uv(Vector3 p)
            {
                var delta = MapPoint(p) - center;
                return new Vector2(.5f + delta.x / span.x, .5f - delta.y / span.y);
            }

            // 12-13 (QW, owner feedback): Keep existing pins and treasure sense above the clouds. Never retain the vacant-lot sign after purchase. 建议
            RefreshGoal();
            var mapGoal = ChartGoal(charted ? ex : null);
            bool frontier = mapGoal.HasValue && mapGoal != goalAt;
            var townArea = session.Area as TownArea;
            var mapPin = townArea && goal?.place == "lighthouse" && mapGoal.HasValue ? townArea.TowerFoot : mapGoal;
            Vector2? destination = mapPin.HasValue ? Uv(mapPin.Value) : (Vector2?)null;
            var meUv = session.player ? Uv(session.player.position) : new Vector2(.5f, .5f);
            // 12-13 (QW, owner feedback): 目标落在可见地名上就共用一张签，屏外和迷雾边界仍走原指引。 建议
            bool Visible(Vector2 p) => p.x >= .03f && p.x <= .97f && p.y >= .04f && p.y <= .95f;
            Spot goalSign = null;
            var spotsProjected = new List<(Spot sp, Vector2 uv)>();
            foreach (var sp in charted ? ex.ChartSpots() : session.Area.MapSpots())
            {
                if (sp.kind == "expand" && session.S.world?.expanded == true) continue;
                // 12-13 (QW, owner feedback): 只匹配实际目标，不揭示雾里未探索的地点。
                var uv = Uv(townArea && sp.kind == "lighthouse" ? townArea.TowerFoot : sp.pos);
                if (Visible(uv) && mapGoal.HasValue && mapGoal == goalAt && sp.pos == mapGoal.Value
                    && MapKinds.TryGetValue(sp.kind, out var mark) && mark.sign) goalSign = sp;
                spotsProjected.Add((sp, uv));
            }
            var ocean = isHouse ? null : MapImage(scr, "map sea");
            var paper = MapImage(scr, "island chart");
            var fog = charted ? CloudLayer(scr, ex, "map clouds") : null;
            if (fog) UpdateMapClouds(ex);
            Window(ocean, paper, fog, center, span);
            if (!isHouse)
            {
                for (int i = 0; i < 4; i++)
                {
                    // 12-13 (QW, owner feedback): 仅四角云框允许出血，不影响地图标记和按钮。 建议
                    var cl = KitGlyph(scr, DecorationPrefix + "cloud", Resources.Load<Sprite>("UI/Title/title_cloud_" + (i + 1)));
                    cl.Dock(i % 2, i / 2, .5f, .5f, i % 2 == 0 ? 64 : -54, i / 2 == 0 ? 68 : -72, 390, 220);
                    cl.color = new Color(1, 1, 1, .28f);
                }
            }
            var leaves = Resources.Load<Sprite>("UI/Title/title_leaves");
            if (leaves)
            {
                var lf = KitGlyph(scr, "leaves", leaves); lf.preserveAspect = false; lf.rectTransform.Fill();
                lf.color = new Color(1, 1, 1, .52f);
            }

            var marks = Rect("marks", scr).Fill();
            // 12-13 (QW, owner feedback): Drag texture windows and their marks together. Only reflow signs after release, never repaint on drag. 建议
            paper.raycastTarget = true;
            var drag = paper.gameObject.AddComponent<MapPaintDrag>();
            var start = mapPan;
            drag.Move = delta =>
            {
                float pixels = scale * zoom;
                mapPan = ClampPan(mapPan + new Vector2(-delta.x, delta.y) / (canvas.scaleFactor * pixels));
                Window(ocean, paper, fog, focus + mapPan, span);
                var offset = (mapPan - start) * pixels;
                marks.anchoredPosition = new Vector2(-offset.x, offset.y);
            };
            void Settle()
            {
                if (openPanel == "map" && box == scr && (mapPan != start || mapZoom != zoom)) Fill("map");
            }
            drag.Settle = Settle;
            void Zoom(float value, Vector2 anchor)
            {
                if (box != scr || openPanel != "map") return;
                mapZoom = Mathf.Clamp(value, .85f, 1.65f);
                var point = new Vector2(anchor.x, -anchor.y) / scale;
                mapPan = ClampPan(focus + mapPan + point * (1 / zoom - 1 / mapZoom) - FocusAt(mapZoom));
                Settle();
            }
            drag.Wheel = e =>
            {
                if (e.scrollDelta.y != 0 && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    scr, e.position, e.enterEventCamera, out var cursor))
                    Zoom(zoom + Mathf.Sign(e.scrollDelta.y) * .10f, cursor - scr.rect.center);
            };

            // 12-13 (QW, owner feedback): Preserve the room's live furniture on the floor plan using the existing inventory illustrations. 建议
            if (isHouse && session.S.house?.items != null)
                foreach (var item in session.S.house.items)
                {
                    if (!House.IsFurniture(item.id)) continue;
                    var (fw, fh) = House.Footprint(item.id, item.rot);
                    var anchor = Uv(HouseArea.Cell(item.x + (fw - 1) * .5f, item.y + (fh - 1) * .5f));
                    var furniture = KitGlyph(marks, item.id, Icon(item.id));
                    furniture.Dock(anchor.x, anchor.y, .5f, .5f, 0, 0, fw * scale * zoom, fh * scale * zoom);
                    if (House.Furniture[item.id].floor) furniture.transform.SetAsFirstSibling();
                }
            var legend = new List<(string icon, string label)>();
            var signed = new HashSet<string>(); var taken = new List<UnityEngine.Rect>(); var pins = new List<(Vector2 uv, string icon)>();
            // 12-12 (QR, review round 9): Reserve the whole inset paper including its legend when placing map labels. 建议
            // 12-12 (QT, precision round): Reserve space for the journal edge and the actual legend footprint. 建议
            // Keep both the legend and the map pins clear of the zoom and reset controls.
            float tap = ControlSize, rightMargin = tap + 72;
            float railHeight = Mathf.Clamp(h - 4*tap - 92, 116, 260);
            float barHeight = 2*tap + railHeight + 16;
            float barTop = Mathf.Clamp((h - barHeight)*.5f + 16, tap + 40, h - barHeight - tap - 24);
            float goalOffset = 0;
            // Keep the player's pin clear of the journal after a drag unless the destination needs that side.
            bool goalLeft = destination.HasValue && destination.Value.x * w < 632 && destination.Value.y * h < 450;
            bool goalRight = destination.HasValue && destination.Value.x * w > w - rightMargin - 610 && destination.Value.y * h < 450;
            bool cardRight = goalLeft || (!goalRight && Visible(meUv) && meUv.x * w < 668 && meUv.y * h < 448);
            taken.Add(new UnityEngine.Rect(cardRight ? w - rightMargin - 556 : 24, 18, 580, 410));
            // 12-13 (QW, owner feedback): 合并后的目标签参与地名避让，不再额外占用飞艇旁的一块区域。
            if (destination.HasValue && goalSign == null)
            {
                var uv = destination.Value;
                destination = new Vector2(Mathf.Clamp(uv.x, 68 / w, 1 - (rightMargin + 52) / w),
                    Mathf.Clamp(uv.y, 64 / h, 1 - (uv.x * w < 650 ? 246 : 100) / h));
                var p = destination.Value;
                // 12-12 (QT, precision round): Leave a wider berth for the offset pin when the goal and player coincide. 建议
                if (session.player && Vector2.Scale(p - meUv, new Vector2(w, h)).sqrMagnitude < 124 * 124)
                    goalOffset = p.x * w > w - rightMargin - 176 || p.x < meUv.x && p.x * w > 176 ? -124 : 124;
                taken.Add(new UnityEngine.Rect(p.x * w + Mathf.Min(0, goalOffset) - 46, p.y * h - 22, 92 + Mathf.Abs(goalOffset), 116));
            }
            if (session.player) taken.Add(new UnityEngine.Rect(meUv.x * w - 82, meUv.y * h - 18, 164, 116));
            // 12-12 (QR, review round 9): Reserve the enlarged zoom and heading targets. 建议
            // 12-12 (QT, precision round): Protect the cloud thumb and wider title scroll during sign placement. 建议
            taken.Add(new UnityEngine.Rect(w - rightMargin, h - barTop - barHeight - tap - 16, rightMargin, barHeight + tap + 24));
            taken.Add(new UnityEngine.Rect(24, h - 150, 568, 144));
            taken.Add(new UnityEngine.Rect(w - rightMargin, h - tap - 40, rightMargin, tap + 40));
            // 12-13 (QW, owner feedback): Reserve real sticker areas as well as the points at their doors.
            chart.ReserveLandmarks(taken, center, new Vector2(w, h), scale * zoom);
            // 12-13 (QW, owner feedback): 按家园道路交汇点留白，缩放和拖动后仍以同一地块为准。 建议
            var home = session.Area as HomeArea;
            if (home)
            {
                var spawn = home.Layout.Spawn;
                var junction = Vector2.Scale(Uv(HomeIslandLayout.TileToWorld(spawn.x, spawn.y)), new Vector2(w, h));
                var clearance = new Vector2(5.5f, 4) * (scale * zoom);
                taken.Add(new UnityEngine.Rect(junction - clearance * .5f, clearance));
            }
            var islandCenter = spotsProjected.Count > 0
                ? new Vector2(spotsProjected.Average(x => x.uv.x) * w, spotsProjected.Average(x => x.uv.y) * h)
                : new Vector2(w * .52f, h * .50f);
            foreach (var (sp, uv) in spotsProjected)
                if (MapKinds.TryGetValue(sp.kind, out var mk) && mk.sign)
                    taken.Add(new UnityEngine.Rect(uv.x * w - 16, uv.y * h - 16, 32, 32));
            // 12-13 (QW, owner feedback): 后续地名和引线一起参与避让，引线仍能从自身地标内出发。
            int firstSign = taken.Count;
            foreach (var (sp, uv) in spotsProjected)
            {
                // 12-13 (QW, owner feedback): 家园入口沿用交互提示中的小屋名称，室内出口仍显示门。
                if (!Visible(uv)) continue;
                if (!MapKinds.TryGetValue(sp.kind, out var kind)) continue;
                if (home && sp.kind == "door" && !string.IsNullOrEmpty(sp.label))
                {
                    int split = sp.label.IndexOf(" ·", StringComparison.Ordinal);
                    kind.label = split > 0 ? sp.label.Substring(0, split) : sp.label;
                }
                // 12-13 (QW, owner feedback): A rebuilt crossing must not read as a broken one.
                if (sp.kind == "north" && session.S.world?.bridge == true) kind = ("act_build", "星光之桥", true);
                if (!legend.Any(l => l.label == kind.label)) legend.Add((kind.icon, kind.label));
                // 12-13 (QW, owner feedback): 任务徽记和标签共用碰撞框与引线。
                if (kind.sign && signed.Add(kind.label))
                    Sign(marks, uv, kind.icon, kind.label, taken, firstSign, islandCenter,
                        home ? sp.kind : null, scale * zoom, sp == goalSign);
                else if (!pins.Any(p => p.icon == kind.icon && Vector2.Scale(p.uv - uv, new Vector2(w, h)).sqrMagnitude < 42 * 42))
                { pins.Add((uv, kind.icon)); Pin(marks, uv, kind.icon); }
            }
            if (session.player && meUv.x > .02f && meUv.x < .98f && meUv.y > .02f && meUv.y < .96f)
            {
                // 12-12 (QT, precision round): Give the heading arrow a cream sticker edge and a readable caption. 建议
                Medal(marks, "location", 56, SeaTint).Dock(meUv.x, meUv.y, .5f, .5f, 0, 18, 56, 56);
                var you = Panel(marks, "you", Hex("17677F"), UiKit.Pointer, false).Dock(meUv.x, meUv.y, .5f, .5f, 0, 18, 50, 50);
                // 12-13 (QW, owner feedback): North is up on both maps. 建议
                you.localEulerAngles = new Vector3(0, 0, mover ? Mathf.Atan2(mover.Facing.z, mover.Facing.x) * Mathf.Rad2Deg : 90);
                // 12-13 (QW, owner feedback): 位置签使用浅蓝衬底，暖黄留给任务地点。
                var here = Panel(marks, "chip here", SeaTint, Capsule, false, true).Dock(meUv.x, meUv.y, .5f, 0, 0, 48, 156, 48);
                Single(Label(here, "你在这里", FsMin, Ink, true)).Pad(8, 0, 8, 0);
            }

            float exploreAngle = 0;
            // 12-13 (QW, owner feedback): 无地名的目标保留独立指针。
            if (destination.HasValue && goalSign == null)
            {
                var uv = destination.Value;
                // 12-12 (QT, precision round): The same offset reserves space and positions the connector. 建议
                float dx = goalOffset;
                // 12-12 (QT, precision round): Use the original destination anchor and displace the illustrated badge only. 建议
                var dot = Panel(marks, "map goal", WoodDark, FlatCircle, false).Dock(uv.x, uv.y, .5f, .5f, 0, 0, 18, 18);
                if (dx != 0) Panel(dot, "connector", WoodMid, Capsule, false).Middle(dx * .5f, 0, Mathf.Abs(dx), 3);
                if (frontier)
                {
                    var bearing = Vector2.Scale(Uv(goalAt.Value) - Uv(mapGoal.Value), new Vector2(w, h));
                    // The painted cloud arrow points left in the source sprite.
                    var arrow = KitGlyph(dot, "explore further", Kit5("btn_back")).Middle(dx, 44, 80, 70);
                    exploreAngle = Mathf.Atan2(bearing.y, bearing.x) * Mathf.Rad2Deg + 180;
                    arrow.localEulerAngles = Vector3.forward * exploreAngle;
                }
                else KitGlyph(dot, "goal pin", Kit6("map_pin_goal") ?? Kit("badge_exclaim_circle")).Middle(dx, 42, 78, 92);
            }

            bool hint = id == "expedition" && Explore.TreasureSense(session.S) == 0;
            // 12-12 (QT, precision round): Fold the navigation note over an oat backing, with a protruding quest seal. 建议
            float cardH = id == "expedition" ? 350 : 392;
            var card = Framed(scr, "card", false).rectTransform;
            if (cardRight) card.LowR(rightMargin, 32, 530, cardH); else card.LowL(48, 32, 530, cardH);
            Panel(card, "binding", Red, Capsule, false).TopL(10, 20, 14, cardH - 42);
            var body = card;
            // 12-13 (QW, owner feedback): 任务提示移入卡内，不让圆底压到下一行。 建议
            if (frontier) KitGlyph(body, "explore key", Kit5("btn_back")).Dock(0, 1, .5f, .5f, 66, -32, 40, 40).localEulerAngles = Vector3.forward * exploreAngle;
            else KitImage(body, "badge_exclaim_circle", 52).TopL(40, 6, 52, 52);
            Label(body, frontier ? "沿箭头探索" : "下一步", FsSub, WoodMid, true, TextAlignmentOptions.Left).TopL(108, 10, 242, 48);
            KitGlyph(body, "fold", Kit5("deco_corner_fold")).TopR(3, 3, 54, 54);
            var next = Label(body, goal != null ? goalText.text : "在岛上自由探索", FsBody, WoodDark, true, TextAlignmentOptions.Left);
            // 12-12 (QT, precision round): Separate wrapped guidance, area text and legend above the lower rim. 建议
            next.TopL(44, 62, 462, 84); next.enableAutoSizing = true; next.fontSizeMin = FsMin; next.fontSizeMax = FsBody * TextScale;
            if ((id is "home" or "town") && (goal?.id is "main:bridge" or "main:lighthouse") &&
                session.S.world?.lighthouseLit != true)
            {
                var s = session.S;
                var needed = new List<string>();
                var stored = new List<string>();
                if (goal.id == "main:bridge" && s.clover < Progress.BridgeCost.clover)
                    needed.Add($"四叶草{Progress.BridgeCost.clover - s.clover}");
                foreach (var item in Goals.ProjectMaterials(s))
                {
                    var gap = Goals.SupplyGap(s, item.id, item.have, item.need);
                    if (gap.stored > 0) stored.Add(item.name + gap.stored);
                    if (gap.missing > 0) needed.Add(item.name + gap.missing);
                }
                var lines = new List<string>();
                if (stored.Count > 0) lines.Add("仓库可补 · " + string.Join(" ", stored));
                if (needed.Count > 0) lines.Add("还需备 · " + string.Join(" ", needed));
                about = lines.Count == 0 ? "本次用料已齐，可以交付" : string.Join("\n", lines);
            }
            var ab = Label(body, about, FsMin, Ink, false, TextAlignmentOptions.Left);
            float rule = cardH - 126;
            ab.TopL(44, 146, 462, rule - 148);
            ab.enableAutoSizing = true; ab.fontSizeMin = FsMin; ab.fontSizeMax = FsSub * TextScale;
            if (id == "expedition") Single(ab);
            DashedLine(body, -rule, 466);
            int count = Mathf.Min(hint ? 2 : 4, legend.Count);
            for (int i = 0; i < count; i++)
            {
                // 12-13 (QW, owner feedback): 图例直接落在纸卡上，地图中的地标保留识别底色。 建议
                float x = 42 + i % 2 * 234, y = rule + 14 + i / 2 * 48;
                KitImage(body, legend[i].icon, 36).TopL(x + 4, y + 4, 36, 36);
                Single(Label(body, legend[i].label, FsMin, Ink, false, TextAlignmentOptions.Left)).TopL(x + 50, y, 176, 44);
            }
            if (hint) Single(Label(body, "寻宝伙伴能标出云下的宝箱", FsMin, Muted, false, TextAlignmentOptions.Left)).LowL(42, 18, 466, 40);

            // 12-12 (QT, precision round): Use full-size zoom buttons with the unchanged limits and a single raised cloud thumb. 建议
            var zoomBar = Rect("zoom bar", scr).TopR(48, barTop, tap, barHeight);
            Panel(zoomBar, "track", Milk, Capsule, false, true).Middle(0, 0, 42, railHeight + 16);
            Panel(zoomBar, "track groove", Color.white, BarTrack, false).Middle(0, 0, 24, railHeight + 6);
            float travel = railHeight * .5f - 20;
            float kt = Mathf.InverseLerp(.85f, 1.65f, zoom);
            var rail = Panel(zoomBar, "zoom rail", Color.clear, FlatSmall).Middle(0, 0, tap, railHeight);
            var thumb = KitGlyph(rail, "knob", Kit("orn_cloud"));
            thumb.Middle(0, Mathf.Lerp(-travel, travel, kt), 106, 72);
            var handle = rail.gameObject.AddComponent<MapPaintDrag>();
            handle.Slide = e =>
            {
                if (box != scr || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rail, e.position, e.pressEventCamera, out var point)) return;
                float t = Mathf.InverseLerp(-travel, travel, point.y);
                thumb.rectTransform.anchoredPosition = new Vector2(0, Mathf.Lerp(-travel, travel, t));
                mapZoom = Mathf.Lerp(.85f, 1.65f, t);
                // One continuous preview. Rebuild the labels just once when the finger lifts.
                mapPan = ClampPan(center - FocusAt(mapZoom));
                var preview = FocusAt(mapZoom) + mapPan;
                Window(ocean, paper, fog, preview, span * (zoom / mapZoom));
                marks.localScale = Vector3.one * (mapZoom / zoom);
                var shift = (center - preview) * (scale * mapZoom);
                marks.anchoredPosition = new Vector2(shift.x, -shift.y);
            };
            handle.Settle = Settle;
            var plusBtn = StepKey(zoomBar, "+", () => Zoom(zoom + .20f, Vector2.zero));      // 12-24: the same + and − as in the shop
            plusBtn.name = "zoom in"; plusBtn.TopL(0, 0, tap, tap); plusBtn.interactable = zoom < 1.65f;
            var minusBtn = StepKey(zoomBar, "−", () => Zoom(zoom - .20f, Vector2.zero));
            minusBtn.name = "zoom out"; minusBtn.LowL(0, 0, tap, tap); minusBtn.interactable = zoom > .85f;
            var homeView = Button(zoomBar, "归位", Milk, Ink, FsBody, () =>
            {
                mapZoom = 1; mapPan = Vector2.zero; Settle();
            });
            homeView.name = "map reset";
            homeView.TopL(0, barHeight + 8, tap, tap);
            homeView.interactable = start != Vector2.zero || !Mathf.Approximately(zoom, 1);
            var heading = Ribbon(scr, "地图 · " + title, "hud_map", 548, false);
            heading.name = "map heading"; heading.TopL(36, 16, 548, 132);
            CloseButton(scr, Close, tap).TopR(48, 30, tap, tap);
            if (poppedFor != openPanel) UiMotion.PopIn(card);
            poppedFor = openPanel;
        }

        // 12-13 (QW, owner feedback): 普通地点用小纸签，任务地点在签内放感叹号，避开地标本体。 建议
        void Sign(RectTransform parent, Vector2 uv, string icon, string label, List<UnityEngine.Rect> taken,
            int firstSign, Vector2 islandCenter, string homeKind, float tile, bool target)
        {
            float w = parent.rect.width, h = parent.rect.height;
            var chip = Panel(parent, "sign " + label, target ? Picked : Color.white, target ? FlatRound : SignTag, false).rectTransform;
            float right = target ? 52 : 12;
            var t = Single(Label(chip, label, FsMin, Ink, true, TextAlignmentOptions.Left));
            t.Pad(44, 0, right, 0);
            float width = Mathf.Max(96, GridCeil(t.GetPreferredValues(label).x + 44 + right));
            const float signH = 48, pad = 12;
            if (target) KitGlyph(chip, "map goal", Kit6("map_pin_goal") ?? Kit("badge_exclaim_circle")).TopR(6, 2, 40, 44);
            var at = new Vector2(uv.x * w, uv.y * h);
            var outDir = (at - islandCenter).sqrMagnitude > 4f ? (at - islandCenter).normalized : Vector2.up;
            float outAngle = Mathf.Atan2(outDir.y, outDir.x);

            // 12-13 (QW, owner feedback): 签边内缩到圆角以内，用同一段引线做避让和显示。 建议
            Vector2 End(UnityEngine.Rect r) => new Vector2(Mathf.Clamp(at.x, r.xMin + 8, r.xMax - 8),
                Mathf.Clamp(at.y, r.yMin + 8, r.yMax - 8));
            UnityEngine.Rect Stem(Vector2 p) => new UnityEngine.Rect(Vector2.Min(at, p), Vector2.Max(at, p) - Vector2.Min(at, p));
            UnityEngine.Rect best = default; float score = float.MaxValue;
            bool clear = false;
            void TryCandidate(Vector2 center, float extraCost)
            {
                float x = Mathf.Clamp(center.x - width * .5f, 20f, w - width - 20f);
                // 12-13 (QW, owner feedback): 码头等南岸标注远离屏幕下缘。 建议
                float y = Mathf.Clamp(center.y - signH * .5f, 5 * GridStep, h - signH - 20f);
                var r = new UnityEngine.Rect(x, y, width, signH);
                var padded = new UnityEngine.Rect(x - pad, y - pad, width + pad * 2f, signH + pad * 2f);
                // 12-13 (QW, owner feedback): 避开已排好的签和引线，先保住地名可读，再选短引线。 建议
                var stem = Stem(End(r));
                int overlaps = 0;
                bool crossing = false;
                for (int i = 0; i < taken.Count; i++)
                {
                    if (taken[i].Overlaps(padded)) overlaps++;
                    if (i >= firstSign && taken[i].Overlaps(stem)) crossing = true;
                }
                float dist = Vector2.Distance(r.center, at);
                float cost = overlaps * 5000f + (crossing ? 1800 : 0) + dist + extraCost;
                if (cost < score) { best = r; score = cost; clear = overlaps == 0 && !crossing; }
            }

            // 12-13 (QW, owner feedback): 小屋和营火向西、仓库向东，码头向西南让开船与玩家，受阻再径向找空位。 建议
            float side = width * .5f + pad;
            Vector2 preferred = homeKind switch
            {
                "door" => new Vector2(-side - 2.4f * tile, .5f * tile),
                "campfire" => new Vector2(-side - 1.35f * tile, 0),
                "storage" => new Vector2(side + 1.2f * tile, .25f * tile),
                // 12-13 (QW, owner feedback): 田边两处签向外错开，给仓库留出右侧草地。 建议
                "ship" => new Vector2(side + 1.55f * tile, .4f * tile),
                "seeds" => new Vector2(side + 1.55f * tile, -.4f * tile),
                "dock" => new Vector2(-side - Mathf.Max(96, 2.5f * tile), -1.6f * tile),
                _ => Vector2.zero
            };
            if (preferred != Vector2.zero) TryCandidate(at + preferred, -240);
            foreach (float lift in new[] { 34f, -34f, 74f, -74f })
                TryCandidate(at + new Vector2(0f, lift), 0f);
            foreach (float radius in new[] { 68f, 118f, 170f, 224f, 280f, 340f })
            {
                for (int step = 0; step < 12; step++)
                {
                    float offsetDeg = (step % 2 == 0 ? 1f : -1f) * ((step + 1) / 2) * 30f;
                    float ang = outAngle + offsetDeg * Mathf.Deg2Rad;
                    var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    float inwardPenalty = Mathf.Clamp01(0.5f - Vector2.Dot(dir, outDir) * 0.5f) * 90f;
                    TryCandidate(at + new Vector2(dir.x * (radius + width * 0.25f), dir.y * radius), inwardPenalty);
                }
            }

            // 12-13 (QW, owner feedback): 拖到边缘无空位时只留原地标，不留下孤点或引线，任务签始终保留。
            if (!clear && !target) { chip.gameObject.SetActive(false); return; }
            taken.Add(best);
            var delta = best.center - at;
            chip.Dock(uv.x, uv.y, .5f, .5f, delta.x, delta.y, width, signH);
            // 12-13 (QW, owner feedback): 图标收进签内，去掉木牌和重复的图标底。 建议
            KitGlyph(chip, "landmark", icon == "act_airship" ? Kit6("map_pin_dock") ?? Kit(icon) : Kit(icon))
                .Dock(0, .5f, 0, .5f, 5, 0, 36, 36);
            // 12-13 (QW, owner feedback): 保留已使用的引线路径，下一张签不能压住它。
            var end = End(best);
            taken.Add(Stem(end));
            var d = end - at;
            if (d.magnitude > 20f)
            {
                var spotPin = Panel(parent, "spot dot", Hex("6b4e3d"), Circle, false).Dock(uv.x, uv.y, .5f, .5f, 0, 0, 12, 12);
                Panel(spotPin, "core", Yellow, Circle, false).Middle(0, 0, 7, 7);
                var leader = Panel(parent, "leader", Hex("6b4e3d", .62f), FlatSmall, false).Dock(uv.x, uv.y, 0, .5f, 0, 0, d.magnitude, 2.5f);
                leader.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg); leader.SetAsFirstSibling();
            }
        }
        void Pin(RectTransform parent, Vector2 uv, string icon)
        {
            // 12-12 (QT, precision round): Use a sticker disc on minor landmarks. 建议
            var p = Medal(parent, "pin", 42, SeaTint).Dock(uv.x, uv.y, .5f, .5f, 0, 0, 42, 42);
            KitImage(p, icon, 34).rectTransform.Fill(4);
        }

        string decoTab = "bag", selectedFurn;
        int selectedPlaced = -1;
        RectTransform NewDrawer(string title, float width)
        {
            RetireBox(); dim.color = new Color(.1f, .08f, .06f, .11f);
            // 12-12 (QT, precision round): Bleed the drawer off the safe edge while keeping the controls inset. 建议
            box = Rect("decorate screen", modalSafe).Fill();
            var d = Framed(box, "drawer").Pad(0, 8, -48, 8);
            d.anchorMin = new Vector2(1, 0); d.offsetMin = new Vector2(-width, 8);
            Ribbon(d, title, "act_build", 44 * GridStep, false).TopL(GridStep, -GridStep, 44 * GridStep, 132); CloseButton(d, Close, Target).TopR(92, 0, Target, Target);      // 12-24: the band of every page
            if (poppedFor != openPanel) { UiMotion.PopIn(d); poppedFor = openPanel; }
            return d;
        }
        void FillDecorate()
        {
            var s = session.S; var room = session.Area as HouseArea;
            // 12-12 (QR, review round 9): Make space for four padded furniture columns and a separate bonus column. 建议
            var b = NewDrawer("布置小屋", 668); var scr = (RectTransform)b.parent;
            var bag = s.inventory.Where(st => House.IsFurniture(st.id)).ToList();
            var placed = House.Of(s).items;
            if (selectedPlaced >= placed.Count) selectedPlaced = -1;
            // 12-12 (QT, precision round): Use a connected pair of tab keys for inventory and placed furniture. 建议
            Panel(b, "tab well", Color.white, SlotFilled, false).TopL(36, 110, 330, 112);
            void Tab(string key, string label, string icon, int i)
            {
                Segment(b, "button " + label, key == "bag" ? "背包里" : "已摆好", decoTab == key,
                    () => { decoTab = key; selectedFurn = null; selectedPlaced = -1; Fill("decorate"); }, 36 + i * 165, 110, 165, 112, Kit(icon));
            }
            Tab("bag", $"背包里  {bag.Sum(x => x.count)}", "hud_bag", 0);
            Tab("placed", $"已摆好  {placed.Count}", "act_build", 1);
            // 12-05 (polish): show what this room will give on waking while there is still time to rearrange it.
            int comfort = Comfort.Of(s); var (cosy, bonus) = Comfort.Level(comfort);
            // 12-12 (QT, precision round): Keep the real comfort description above the four-column furniture shelf. 建议
            Panel(b, "comfort", CreamDark, FlatSmall, false).TopL(378, 110, 254, 112);
            var reward = Label(b, $"舒适度 {comfort} · {cosy}\n{Comfort.RewardText(bonus)}", FsMin, Muted,
                false, TextAlignmentOptions.Center);
            reward.TopL(384, 112, 242, 108);
            reward.enableAutoSizing = true; reward.fontSizeMin = FsMin; reward.fontSizeMax = FsMin * TextScale;
            // 12-12 (QR, review round 9): Keep the original four columns at the reference density and centre them within the drawer. 建议
            var grid = SlotGrid(b, "deco " + decoTab, new Vector2(36, -246), new Vector2(596, 568), Vector2.one * 132, 12, 4);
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
            // 12-12 (QR, review round 9): Use a dedicated footer band with a gap below the last row. 建议
            var info = SubPanel(b, "info").LowL(36, 28, 596, 174);
            string pick = decoTab == "bag" ? selectedFurn : selectedPlaced >= 0 ? placed[selectedPlaced].id : null;
            if (pick == null)
            {
                Hint(info, decoTab == "bag" ? "出门到家园打开「制作」，或去小镇杂货铺买家具。可在「已摆好」里调整位置。" : "还没有摆家具",
                    // 12-12 (QR, review round 9): Let the empty-state tip wrap inside the footer. 建议
                    Vector2.one * .5f, Vector2.zero, new Vector2(532, 146)); return;
            }
            // 12-12 (QR, review round 9): Centre the illustration vertically alongside the furniture description. 建议
            // 12-12 (QT, precision round): Give the selected piece its own sky seal. 建议
            // 12-13 (QW, owner feedback): 家具图标直接落在纸上，标题与舒适度收进首行，给下方放置按钮让位。 建议
            int moving = decoTab == "bag" ? -1 : selectedPlaced;
            var (fw, fh) = House.Footprint(pick, moving < 0 ? 0 : placed[moving].rot);
            bool fits = room && room.PreviewFront(pick, moving);
            KitGlyph(info, "art", Icon(pick)).TopL(20, 44, 84, 84);
            Single(Label(info, Name(pick), FsBody, Ink, true, TextAlignmentOptions.Left)).TopL(124, 8, 266, 42);
            if (decoTab != "bag" && selectedPlaced >= 0 && placed[selectedPlaced].smallWelcome)
                Single(Label(info, "奶奶的旧物", FsMin, Hex("9e5f14"), true, TextAlignmentOptions.Right)).TopR(16, 8, 160, 42);
            else if (Comfort.Points.TryGetValue(pick, out var pts))
                Single(Label(info, $"舒适 +{pts}", FsMin, Hex("9e5f14"), true, TextAlignmentOptions.Right)).TopR(16, 8, 120, 42);
            if (decoTab == "bag")
            {
                // 12-12 (QR, review round 9): Keep the place button beside the instructions so it never covers the last line. Space edit tools by thumb pitch. 建议
                // 12-12 (QT, precision round): Put the placement hint over the room instead of squeezing the main action against the instructions. 建议
                // 12-13 (QW, owner feedback): 布置提示使用同款深色纸签，左云不越界。 建议
                // 12-24 (Claude): the light slip of every other notice. The brown plate with its cloud in the corner was left over. 建议
                var bubble = Panel(scr, "placement hint", Hex("FFFCF4", .97f), Capsule, false).LowR(702, 86, 576, 76);
                KitImage(bubble, fits ? "act_build" : "badge_exclaim_circle", 50).Dock(0, .5f, 0, .5f, 16, 0, 50, 50);
                string tip = !room ? "进小屋后才能摆放" : fits ? $"占地 {fw} × {fh} · 将放在绿色区域" : $"占地 {fw} × {fh} · 空间不够，换个位置";
                Single(Label(bubble, tip, FsSub, WoodDark, true)).Pad(72, 2, 22, 2);
                var put = Button(info, "放在面前", Yellow, WoodDark, FsTitle, () => room?.PlaceInFront(pick));
                put.SetLabel("放置"); put.LowR(22, 12, 300, Target).Slim(); put.interactable = fits; return;
            }
            int index = selectedPlaced; var it = placed[index];
            Label(info, $"第 {it.x + 1} 列 · 第 {it.y + 1} 行 · {fw} × {fh}\n{(fits ? "可移至绿色区域" : "面前空间不够，换个位置")}", FsMin, Muted, false, TextAlignmentOptions.Left).TopL(124, 62, 438, 94);
            var strip = Framed(scr, "tool strip").Dock(0, .5f, 0, .5f, 30, 0, 166, 486);
            var tools = new (string label, string icon, Action act)[]
            {
                ("移到面前","act_build",() => room?.MoveInFront(index)), ("旋转","sparkle",() => room?.Rotate(index)),
                ("收回","act_chest",() => { selectedPlaced = -1; room?.PickUp(index); })
            };
            for (int i = 0; i < tools.Length; i++)
            {
                var (label, icon, act) = tools[i];
                // 12-12 (QT, precision round): Keep the tool strip on the same four-state family as the tabs. 建议
                var bt = Button(strip, label, CreamDark, Ink, FsMin, act);
                if (i == 0) bt.interactable = fits;
                bt.TopL(10, 16 + i * 152, 146, 132);
                KitImage(bt.transform, icon, 52).Middle(0, 24, 52, 52);
                // 12-13 (QW, owner feedback): 布置按钮的图标结束后才显示说明。 建议
                bt.GetComponentInChildren<TextMeshProUGUI>().Pad(6, 8, 6, 72);
                bt.interactable = room != null;
            }
        }
    }
}
