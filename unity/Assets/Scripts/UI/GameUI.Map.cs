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
            {"decorate",("act_build","布置板",true)}
        };
        RenderTexture mapPhoto, mapPainted;
        float mapZoom = 1f;
        Texture2D cloudMask;
        Material mapCloudInk;
        byte[] cloudOpacity;
        int cloudRevision = -1;
        bool cloudsFading;

        void ShowMapClouds(RectTransform scr, ExpeditionArea ex, Vector2 northWest, Vector2 southEast)
        {
            int w = ex.Island.cols, h = ex.Island.rows;
            if (!cloudMask)
            {
                cloudMask = new Texture2D(w, h, TextureFormat.Alpha8, false, true)
                    { name = "expedition map coverage", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                cloudOpacity = new byte[w * h];
                mapCloudInk = new Material(Resources.Load<Shader>("Shaders/ExpeditionMapClouds"));
                // 12-12 (QT, precision round): Only replace the map pigment. Keep chart opacity and exploration samples intact.
                mapCloudInk.SetTexture("_Puff", MapWash.texture);
                mapCloudInk.SetTexture("_Sea", Resources.Load<Texture2D>("UI/Frame/expedition_cloud_sea"));
                mapCloudInk.SetVector("_Grid", new Vector4(w, h, 0, 0));
            }
            UpdateMapClouds(ex);
            var layer = Rect("map clouds", scr).Fill().gameObject.AddComponent<RawImage>();
            layer.raycastTarget = false; layer.texture = cloudMask; layer.material = mapCloudInk;
            // Invert the same orthographic projection as the photo and pins, including the north/south flip.
            var span = southEast - northWest;
            layer.uvRect = new UnityEngine.Rect(-northWest.x / span.x, -northWest.y / span.y, 1 / span.x, 1 / span.y);
        }

        void UpdateMapClouds(ExpeditionArea ex)
        {
            if (!cloudMask || !cloudsFading && cloudRevision == ex.ChartRevision) return;
            cloudsFading = ex.SampleMapClouds(cloudOpacity, Time.unscaledTime);
            cloudRevision = ex.ChartRevision;
            cloudMask.SetPixelData(cloudOpacity, 0); cloudMask.Apply(false, false);
        }

        Vector3? ChartGoal(ExpeditionArea ex)
        {
            if (!goalAt.HasValue || !ex || ex.IsCharted(goalAt.Value) ||
                ExpeditionArea.SensesMark(Explore.TreasureSense(session.S), goal?.place)) return goalAt;
            // Keep guidance at the edge of explored ground. The pin mustn't identify a hidden landmark.
            var at = session.player.position; var to = goalAt.Value - at;
            float step = HomeIslandLayout.TileSize * .5f; // 建议：沿目标方向每半格找已揭开的边界
            var dir = to.normalized;
            for (float d = step; d < to.magnitude; d += step)
            {
                var next = session.player.position + dir * d;
                if (!ex.IsCharted(next)) break;
                at = next;
            }
            return at;
        }

        static void SizePhoto(ref RenderTexture texture, int w, int h, int depth, string name)
        {
            if (texture && (texture.width != w || texture.height != h)) ReleasePhoto(ref texture);
            if (!texture) texture = new RenderTexture(w, h, depth, RenderTextureFormat.ARGB32)
                { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, antiAliasing = 1 };   // supersampled instead of MSAA (a 4x MSAA 1.5x shot is ~75 MB on a phone)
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
                _ => ("雾林浮岛", "20 点起雾，天黑前返航或扎营")
            };
            // 12-12 (QT, precision round): Frame the map with a low-contrast theme backing. 建议
            var scr = NewScreen(); Color sea = isHouse ? Hex("EDE4D0") : Hex("DDEBF0"); dim.color = sea;
            Canvas.ForceUpdateCanvases();
            // 12-12 (QT, precision round): Keep the watermark behind the rendered photo and every chart marker.
            var bg = Rect("map sea", scr).Fill().gameObject.AddComponent<Image>(); bg.color = sea;
            Paper(bg.transform, true);
            var walk = mover ? mover.map : null;
            if (!walk || walk.Cols == 0 || walk.Rows == 0 || session.Area == null)
            {
                Label(scr, "这里没有地图", FsBody, Ink, true).rectTransform.Fill();
                CloseButton(scr, Close).TopR(20, 14, 96, 96); return;
            }

            // 3/4 Studio Ghibli bird's-eye diorama framing (54° pitch reveals golden cliffs, cottage facades & fluffy canopies, matching 07_世界地图.jpg!)
            const float RefW = 1920f, RefH = 1080f;
            float w = scr.rect.width > 64 ? scr.rect.width : RefW, h = scr.rect.height > 64 ? scr.rect.height : RefH;
            float aspect = w / h;
            float tile = HomeIslandLayout.TileSize;
            float worldW = walk.Cols * tile, worldH = walk.Rows * tile;
            float pitch = isHouse ? 62f : 54f;
            float sinP = Mathf.Sin(pitch * Mathf.Deg2Rad);
            float baseUnit = Mathf.Max((worldW + 6f) / (w * .78f), (worldH * sinP + 6.5f) / (h * .84f));
            float zoom = Mathf.Clamp(mapZoom, 0.85f, 1.65f);
            float unit = baseUnit / zoom;
            var islandMid = new Vector3(worldW * .5f - w * baseUnit * .045f, isHouse ? .4f : -.55f, -worldH * .5f - (isHouse ? 0f : 1.1f));
            var focus = session.player && zoom > 1.05f
                ? Vector3.Lerp(islandMid, new Vector3(session.player.position.x, islandMid.y, session.player.position.z), Mathf.Clamp01((zoom - 1f) * .75f))
                : islandMid;
            int pw = 1920, ph = Mathf.Clamp(Mathf.RoundToInt(1920 / aspect), 960, 1440);
            // shot at 1.5x and painted down to 1x: the cut-out island rim no longer stair-steps (11-27 review)
            SizePhoto(ref mapPhoto, pw * 3 / 2, ph * 3 / 2, 24, "map photo");
            if (mapPaint) SizePhoto(ref mapPainted, pw, ph, 0, "map painted");
            var cam = new GameObject("map camera").AddComponent<Camera>();
            var camRot = Quaternion.Euler(pitch, 0, 0);
            cam.enabled = false; cam.orthographic = true; cam.orthographicSize = h * unit * .5f; cam.aspect = aspect;
            cam.transform.SetPositionAndRotation(focus - (camRot * Vector3.forward) * 120f, camRot);
            cam.nearClipPlane = 5f; cam.farClipPlane = 320f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.24f, .64f, .78f, 0f);
            cam.cullingMask = ~(1 << 5) & ~(1 << PetStage.Layer);
            Vector2 Uv(Vector3 p)
            {
                var vp = cam.WorldToViewportPoint(p);
                return new Vector2(vp.x, vp.y);
            }
            RefreshGoal();
            var ex = session.Area as ExpeditionArea;
            var mapGoal = ChartGoal(ex);
            Vector2? destination = mapGoal.HasValue ? Uv(mapGoal.Value + Vector3.up * .25f) : (Vector2?)null;
            var meUv = session.player ? Uv(session.player.position + Vector3.up * .35f) : new Vector2(.5f, .5f);
            var spotsProjected = new List<(Spot sp, Vector2 uv)>();
            foreach (var sp in ex ? ex.ChartSpots() : session.Area.MapSpots()) spotsProjected.Add((sp, Uv(sp.pos + Vector3.up * .25f)));
            var northWest = Uv(Vector3.zero); var southEast = Uv(new Vector3(worldW, 0, -worldH));
            try { CaptureMapCamera(cam, mapPhoto, mapPainted, isHouse); } finally { Destroy(cam.gameObject); }
            Texture picture = mapPaint && mapPainted ? mapPainted : mapPhoto;
            var photo = Rect("photo", scr).Fill().gameObject.AddComponent<RawImage>(); photo.texture = picture; photo.raycastTarget = false;
            if (ex) ShowMapClouds(scr, ex, northWest, southEast);
            if (!isHouse)
            {
                for (int i = 0; i < 4; i++)
                {
                    var cl = KitGlyph(scr, "cloud", Resources.Load<Sprite>("UI/Title/title_cloud_" + (i + 1)));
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
            var legend = new List<(string icon, string label)>();
            var signed = new HashSet<string>(); var taken = new List<UnityEngine.Rect>(); var pins = new List<(Vector2 uv, string icon)>();
            // 12-12 (QR, review round 9): Reserve the whole inset paper including its legend when placing map labels. 建议
            bool cardRight = destination.HasValue && destination.Value.x * w < 612 && destination.Value.y * h < 410;
            taken.Add(new UnityEngine.Rect(cardRight ? w - 572 : 16, 16, 556, 378));
            if (destination.HasValue)
            {
                var uv = destination.Value;
                destination = new Vector2(Mathf.Clamp(uv.x, 68 / w, 1 - 100 / w), Mathf.Clamp(uv.y, 64 / h, 1 - 100 / h));
                var p = destination.Value;
                taken.Add(new UnityEngine.Rect(p.x * w - 42, p.y * h - 12, 84, 90));
            }
            if (session.player) taken.Add(new UnityEngine.Rect(meUv.x * w - 82, meUv.y * h - 18, 164, 116));
            // 12-12 (QR, review round 9): Reserve the enlarged zoom and heading targets. 建议
            taken.Add(new UnityEngine.Rect(w - 168, h * .5f - 260, 168, 500));
            taken.Add(new UnityEngine.Rect(24, h - 112, 366, 100));
            taken.Add(new UnityEngine.Rect(w - 154, h - 150, 154, 150));
            var islandCenter = spotsProjected.Count > 0
                ? new Vector2(spotsProjected.Average(x => x.uv.x) * w, spotsProjected.Average(x => x.uv.y) * h)
                : new Vector2(w * .52f, h * .50f);
            foreach (var (sp, uv) in spotsProjected)
                if (MapKinds.TryGetValue(sp.kind, out var mk) && mk.sign)
                    taken.Add(new UnityEngine.Rect(uv.x * w - 16, uv.y * h - 16, 32, 32));
            foreach (var (sp, uv) in spotsProjected)
            {
                if (uv.x < .03f || uv.x > .97f || uv.y < .04f || uv.y > .95f) continue;
                if (!MapKinds.TryGetValue(sp.kind, out var kind)) continue;
                if (!legend.Any(l => l.label == kind.label)) legend.Add((kind.icon, kind.label));
                if (kind.sign && signed.Add(kind.label)) Sign(marks, uv, kind.icon, kind.label, taken, islandCenter, w, h);
                else if (!pins.Any(p => p.icon == kind.icon && Vector2.Scale(p.uv - uv, new Vector2(w, h)).sqrMagnitude < 42 * 42))
                { pins.Add((uv, kind.icon)); Pin(marks, uv, kind.icon); }
            }
            if (session.player && meUv.x > .02f && meUv.x < .98f && meUv.y > .02f && meUv.y < .96f)
            {
                var you = Panel(marks, "you", Yellow, UiKit.Pointer, false).Dock(meUv.x, meUv.y, .5f, .5f, 0, 18, 46, 46);
                you.localEulerAngles = new Vector3(0, 0, mover ? Mathf.Atan2(mover.Facing.z * sinP, mover.Facing.x) * Mathf.Rad2Deg : 90);
                var here = Panel(marks, "chip here", Hex("fff3d6"), Capsule, false, true).Dock(meUv.x, meUv.y, .5f, 0, 0, 42, 134, 40);
                Single(Label(here, "你在这里", FsMin, WoodDark, true)).Pad(8, 0, 8, 0);
            }

            if (destination.HasValue)
            {
                var uv = destination.Value;
                bool nearMe = Vector2.Scale(uv - meUv, new Vector2(w, h)).sqrMagnitude < 112 * 112;
                var dot = Panel(marks, "map goal", WoodDark, FlatCircle, false).Dock(uv.x, uv.y, .5f, .5f, 0, 0, 18, 18);
                var pin = Panel(dot, "goal pin", Picked, FlatCircle, false).Middle(nearMe ? 38 : 0, 29, 52, 52);
                KitImage(pin, "quest_mark", 36).Middle(0, 0, 36, 36);
            }

            bool hint = id == "expedition" && Explore.TreasureSense(session.S) == 0;
            // 12-12 (QR, review round 9): Lead with the objective and place area copy on its own lines, clear of the legend. Preserve the single-line return warning. 建议
            float cardH = id == "expedition" ? 316 : 358;
            var card = Framed(scr, "card", false).rectTransform;
            if (cardRight) card.LowR(28, 24, 530, cardH); else card.LowL(28, 24, 530, cardH);
            var body = card;
            KitImage(body, "quest_mark", 36).TopL(24, 16, 36, 36);
            Label(body, "下一步", FsMin, WoodMid, true, TextAlignmentOptions.Left).TopL(68, 14, 414, 40);
            var next = Label(body, goal != null ? goalText.text : "在岛上自由探索", FsBody, WoodDark, true, TextAlignmentOptions.Left);
            next.TopL(32, 54, 466, 84); next.enableAutoSizing = true; next.fontSizeMin = FsMin; next.fontSizeMax = FsBody;
            var ab = Label(body, about, FsMin, Ink, false, TextAlignmentOptions.Left);
            float rule = cardH - 118;
            ab.TopL(32, 138, 466, rule - 142);
            if (id == "expedition") Single(ab);
            DashedLine(body, -rule, 466);
            int count = Mathf.Min(hint ? 2 : 4, legend.Count);
            for (int i = 0; i < count; i++)
            {
                // 12-12 (QR, review round 9): Use two regular legend rows, a slim matte track and larger isolated zoom controls. 建议
                float x = 32 + i % 2 * 234, y = rule + 10 + i / 2 * 42;
                KitImage(body, legend[i].icon, 34).TopL(x, y + 3, 34, 34);
                Single(Label(body, legend[i].label, FsMin, Ink, false, TextAlignmentOptions.Left)).TopL(x + 44, y, 186, 40);
            }
            if (hint) Single(Label(body, "寻宝伙伴能标出云下的宝箱", FsMin, Muted, false, TextAlignmentOptions.Left)).LowL(32, 24, 466, 40);

            var zoomBar = Rect("zoom bar", scr).Dock(1, .5f, 1, .5f, -34, -24, 96, 412);
            Panel(zoomBar, "track", CreamDark, Capsule, false).Middle(0, 0, 18, 256);
            Panel(zoomBar, "track groove", Hex("bba589"), Capsule, false).Middle(0, 0, 6, 224);
            float kt = Mathf.InverseLerp(0.85f, 1.65f, zoom);
            var knob = Panel(zoomBar, "knob", Milk, FlatCircle, false).Middle(0, Mathf.Lerp(-96f, 96f, kt), 40, 40);
            Panel(knob, "knob core", Yellow, Circle, false).Middle(0, 0, 20, 20);
            var plusBtn = Panel(zoomBar, "zoom in", Color.white, HudFrost);
            plusBtn.Dock(.5f, 1, .5f, 1, 0, 0, TouchMin, TouchMin);
            Single(Label(plusBtn.transform, "+", FsTitle, WoodDark, true)).rectTransform.Fill();
            // 12-12 (QR, review round 9): Use the existing zoom limit to show when another tap would have no effect. 建议
            KitClick(plusBtn, () => { mapZoom = Mathf.Clamp(mapZoom + .20f, .85f, 1.65f); Fill("map"); }).interactable = zoom < 1.65f;
            var minusBtn = Panel(zoomBar, "zoom out", Color.white, HudFrost);
            minusBtn.Dock(.5f, 0, .5f, 0, 0, 0, TouchMin, TouchMin);
            Single(Label(minusBtn.transform, "−", FsTitle, WoodDark, true)).rectTransform.Fill();
            // 12-12 (QR, review round 9): Show the same inactive state at the wide end of the track. 建议
            KitClick(minusBtn, () => { mapZoom = Mathf.Clamp(mapZoom - .20f, .85f, 1.65f); Fill("map"); }).interactable = zoom > .85f;

            var topPill = Panel(scr, "map heading", Color.white, GoalWash, false).TopL(28, 24, 344, 80);
            Single(Label(topPill, "地图 · " + title, FsBody, WoodDark, true)).Pad(18, 10, 18, 2);
            CloseButton(scr, Close, 96).TopR(32, 26, 96, 96);
            if (poppedFor != openPanel) UiMotion.PopIn(card);
            poppedFor = openPanel;
        }

        void Sign(RectTransform parent, Vector2 uv, string icon, string label, List<UnityEngine.Rect> taken, Vector2 islandCenter, float w, float h)
        {
            // 11-29 M-14: radial outward + vertical leader search lets dense island labels spill cleanly into open sea margins.
            var chip = Panel(parent, "sign " + label, Hex("fff3d6"), Capsule, false, true).rectTransform;
            var t = Single(Label(chip, label, FsMin, WoodDark, true, TextAlignmentOptions.Left)); t.Pad(28, 0, 10, 0);
            float width = Mathf.Max(92, t.GetPreferredValues(label).x + 46);
            const float signH = 42f, pad = 10f;
            var at = new Vector2(uv.x * w, uv.y * h);
            var outDir = (at - islandCenter).sqrMagnitude > 4f ? (at - islandCenter).normalized : Vector2.up;
            float outAngle = Mathf.Atan2(outDir.y, outDir.x);

            UnityEngine.Rect best = default; float score = float.MaxValue;
            void TryCandidate(Vector2 center, float extraCost)
            {
                float x = Mathf.Clamp(center.x - width * .5f, 20f, w - width - 20f);
                float y = Mathf.Clamp(center.y - signH * .5f, 20f, h - signH - 20f);
                var r = new UnityEngine.Rect(x, y, width, signH);
                var padded = new UnityEngine.Rect(x - pad, y - pad, width + pad * 2f, signH + pad * 2f);
                int overlaps = taken.Count(o => o.Overlaps(padded));
                float dist = Vector2.Distance(r.center, at);
                float cost = overlaps * 5000f + dist + extraCost;
                if (cost < score) { best = r; score = cost; }
            }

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

            taken.Add(best);
            var delta = best.center - at;
            chip.Dock(uv.x, uv.y, .5f, .5f, delta.x, delta.y, width, signH);
            Panel(chip, "dot", Yellow, Circle, false).Dock(0, .5f, .5f, .5f, 15, 0, 9, 9);
            var end = new Vector2(Mathf.Clamp(at.x, best.xMin, best.xMax), Mathf.Clamp(at.y, best.yMin, best.yMax));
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
            var p = Panel(parent, "pin", Hex("fffcf4", .86f), FlatCircle, false).Dock(uv.x, uv.y, .5f, .5f, 0, 0, 36, 36);
            KitImage(p, icon, 26).Middle(0, 0, 26, 26);
        }

        string decoTab = "bag", selectedFurn;
        int selectedPlaced = -1;
        RectTransform NewDrawer(string title, float width)
        {
            RetireBox(); dim.color = new Color(.1f, .08f, .06f, .11f);
            // 12-12 (QR, review round 9): Anchor the drawer to the safe edge with room for the longest comfort message. 建议
            box = Rect("decorate screen", modalSafe).Fill();
            var d = Framed(box, "drawer").Dock(1, .5f, 1, .5f, -24, 0, width, 1016);
            KitHeading(d, title, width); CloseButton(d, Close, 96).TopR(18, 12, 96, 96);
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
            void Tab(string key, string label, string icon, int i)
            {
                // 12-12 (QR, review round 9): Keep each icon and label inside a separate pressable face on short screens. 建议
                var hit = Panel(b, "button " + label, Color.clear, FlatSmall); hit.TopL(20 + i * 152, 86, 148, 140);
                var face = Panel(hit.transform, "face", Color.white, decoTab == key ? TabOn : TabOff, false);
                face.Middle(0, 0, 128, 112);
                KitClick(hit, () => { decoTab = key; selectedFurn = null; selectedPlaced = -1; Fill("decorate"); }, face);
                KitImage(face.transform, icon, 48).Middle(0, 20, 48, 48);
                Single(Label(hit.transform, key == "bag" ? "背包里" : "已摆好", FsMin, WoodDark, true)).Middle(0, -28, 116, 42);
            }
            Tab("bag", $"背包里  {bag.Sum(x => x.count)}", "hud_bag", 0);
            Tab("placed", $"已摆好  {placed.Count}", "act_build", 1);
            // 12-05 (polish): show what this room will give on waking while there is still time to rearrange it.
            int comfort = Comfort.Of(s); var (cosy, bonus) = Comfort.Level(comfort);
            // 12-12 (QR, review round 9): Keep three bonus lines above the scroll mask. Align the grid and the action card. 建议
            var reward = Label(b, $"舒适度 {comfort} · {cosy}\n{Comfort.RewardText(bonus)}", FsMin, Muted,
                false, TextAlignmentOptions.Right);
            reward.TopR(36, 90, 314, 130);
            reward.enableAutoSizing = true; reward.fontSizeMin = 24; reward.fontSizeMax = FsMin * TextScale;
            // 12-12 (QR, review round 9): Keep the original four columns at the reference density and centre them within the drawer. 建议
            var grid = SlotGrid(b, "deco " + decoTab, new Vector2(36, -232), new Vector2(596, 568), Vector2.one * 132, 12, 4);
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
                Hint(info, decoTab == "bag" ? "背包里还没有家具：在营火边制作，或去小镇杂货铺看看；已摆好的家具在「已摆好」里调整" : "还没有摆家具",
                    // 12-12 (QR, review round 9): Let the empty-state tip wrap inside the footer. 建议
                    Vector2.one * .5f, Vector2.zero, new Vector2(532, 146)); return;
            }
            // 12-12 (QR, review round 9): Centre the illustration vertically alongside the furniture description. 建议
            KitGlyph(info, "art", Icon(pick)).TopL(16, 38, 96, 96);
            Single(Label(info, Name(pick), FsBody, Ink, true, TextAlignmentOptions.Left)).TopL(124, 12, 266, 50);
            if (decoTab != "bag" && selectedPlaced >= 0 && placed[selectedPlaced].smallWelcome)
                Single(Label(info, "奶奶的旧物", FsMin, Hex("9e5f14"), true, TextAlignmentOptions.Right)).TopR(16, 20, 160, 42);
            else if (Comfort.Points.TryGetValue(pick, out var pts))
                Single(Label(info, $"舒适 +{pts}", FsMin, Hex("9e5f14"), true, TextAlignmentOptions.Right)).TopR(16, 20, 120, 42);
            if (decoTab == "bag")
            {
                // 12-12 (QR, review round 9): Keep the place button beside the instructions so it never covers the last line. Space edit tools by thumb pitch. 建议
                var tip = Label(info, room != null ? "放在面前的格子上；放不下时换个位置再试。" : "进小屋后才能摆放",
                    FsMin, Muted, false, TextAlignmentOptions.Left);
                tip.TopL(124, 64, 286, 92);
                tip.enableAutoSizing = true; tip.fontSizeMin = FsMin; tip.fontSizeMax = FsMin * TextScale;
                var put = Button(info, "放在面前", Yellow, WoodDark, FsBody, () => room?.PlaceInFront(pick));
                put.SetLabel("放置"); put.LowR(16, 20, 160, TouchMin); put.interactable = room != null; return;
            }
            int index = selectedPlaced; var it = placed[index];
            Label(info, $"第 {it.x + 1} 列 · 第 {it.y + 1} 行\n用左侧工具调整位置", FsMin, Muted, false, TextAlignmentOptions.Left).TopL(124, 62, 438, 94);
            var strip = Framed(scr, "tool strip").Dock(0, .5f, 0, .5f, 30, 0, 166, 486);
            var tools = new (string label, string icon, Action act)[]
            {
                ("移到面前","act_build",() => room?.MoveInFront(index)), ("旋转","sparkle",() => room?.Rotate(index)),
                ("收回","act_chest",() => { selectedPlaced = -1; room?.PickUp(index); })
            };
            for (int i = 0; i < tools.Length; i++)
            {
                var (label, icon, act) = tools[i];
                // 12-12 (QR, review round 9): Give the left tools the same centred icon and caption rhythm as the HUD. 建议
                var hit = Panel(strip, "button " + label, Color.clear, FlatSmall); hit.TopL(9, 12 + i * 152, 148, 148);
                var glyph = KitImage(hit.transform, icon, 52); glyph.Middle(0, 24, 52, 52);
                var bt = KitClick(hit, act, glyph); bt.interactable = room != null;
                Single(Label(hit.transform, label, FsMin, WoodDark, true)).LowL(4, 20, 140, 42);
                if (i < 2) Panel(strip, "rule", Rule, FlatSmall, false).TopL(24, 162 + i * 152, 118, 2);
            }
        }
    }
}
