// 12-13 (QW, owner feedback): One north-up chart per area. Only the coverage mask and the stamp list depend on the world.
using System;
using System.Collections.Generic;
using Lingmu.Game;
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.UI
{
    // 12-13 (QW, owner feedback): Follow the player's Update and the existing HUD pins before screenshots. 建议
    [DefaultExecutionOrder(101)]
    internal sealed class MapPaintLayer : MonoBehaviour
    {
        // 12-13 (QW, owner feedback): Match the row order of the three transparent atlas pages. 建议
        enum Ink
        {
            Tree, Pine, Bush, Rock, Crystal, Tent, Fire, Chest, Cottage, Shop, Workshop, Lab, Dock, Ship, Bridge, Fountain,
            LitTower, Tower, Broken, North, Box, Seeds, Storage, Mail, Grass, Thorn, Board, Bag, Bed, Door, Field, Sign,
            Islet, Lot, Hedge, Lamp
        }

        // 12-13 (QW, owner feedback): The world owns the layout. Keep GPU resources local to this HUD, including while it is hidden.
        internal Action Follow;
        internal Rect Bounds { get; private set; }
        // 12-13 (QW, owner feedback): Keep the same cloud positions on the cached paper and its pannable margins.
        internal Rect SkyBounds { get; private set; }
        internal Texture2D Sea { get; private set; }
        internal Texture2D Village { get; private set; }
        GameSession game;
        Material paint;
        Texture2D coverage;
        Mesh mesh;
        CommandBuffer draw;
        bool dirty = true;
        List<(Vector2 a, Vector2 b, float w)> paths;
        readonly List<(Ink ink, Rect rect)> stamps = new(), last = new();
        readonly List<Vector3> vertices = new(), uv = new();
        readonly List<int> triangles = new();

        // 12-13 (QW, owner feedback): Placing a fire saves without sending Changed. Compare its count without allocating a list. 建议
        int fireCount;
        internal bool NeedsPaint => dirty || (game.S.expedition?.fires?.Count ?? 0) != fireCount;
        void Update() => Follow?.Invoke();
        void Invalidate() => dirty = true;
        void OnDestroy()
        {
            if (game) game.Changed -= Invalidate;
            draw?.Release();
            if (mesh) Destroy(mesh);
            if (paint) Destroy(paint);
            if (coverage) Destroy(coverage);
        }

        // 12-13 (QW, owner feedback): Reserve real overhangs for the western/eastern bridgeheads, the tower and the southern berth. 建议
        void Init(GameSession session, IslandWalkMap walk, Material template, ref RenderTexture target)
        {
            game = session;
            var area = game.Area;
            int w = walk.Cols, h = walk.Rows;
            Bounds = Rect.MinMaxRect(area is HomeArea ? -8 : -2, area is TownArea ? -12 : -2,
                w + (area is TownArea ? 11 : area is ExpeditionArea ? 5 : 2),
                h + (area is HomeArea || area is ExpeditionArea ? 6 : 2));
            int scale = Mathf.Min(48, Mathf.FloorToInt(1536 / Mathf.Max(Bounds.width, Bounds.height)));
            target = new RenderTexture((int)Bounds.width * scale, (int)Bounds.height * scale, 0, RenderTextureFormat.ARGB32)
            {
                name = "Illustrated map", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear,
                useMipMap = true, autoGenerateMips = false
            };

            // 12-13 (QW, owner feedback): Read the same pond plane and ground triangles that IslandTerrain uses for its shore.
            var terrain = walk.GetComponent<IslandTerrain>();
            paths = terrain?.Layout?.PathSegments();
            coverage = Coverage(walk, area as ExpeditionArea, terrain);
            Sea = Resources.Load<Texture2D>("UI/Map/Waves");
            Sea.wrapMode = TextureWrapMode.Mirror;
            Village = Resources.Load<Texture2D>("UI/Map/Village");
            paint = new Material(template) { name = "Map ink" };
            paint.SetTexture("_MainTex", coverage);
            // 12-13 (QW, owner feedback): 家园单独用细笔触整张草地，小镇铺地和远征水岸继续用原色板。
            bool home = area is HomeArea;
            paint.SetTexture("_PaperTex", Resources.Load<Texture2D>("UI/Map/Fieldbook"));
            // 12-13 (QW, owner feedback): Span the initial phone view with one cloud painting, leaving mirroring for overscroll. 建议
            SkyBounds = new Rect(-15, -6, w + 25, h + 11);
            // 12-13 (QW, owner feedback): 家园陆地落在 paperUV 的首个 15 格内，避开镜像折线。围绕遮罩左上角 (-1,-1) 等比换算，保持地形与云海对齐。 建议
            float k = home ? 15f / w : 1;
            Vector4 PaperBounds(Rect r) => new Vector4((r.x + 1) * k - 1, (r.y + 1) * k - 1, r.width * k, r.height * k);
            paint.SetVector("_SkyBounds", PaperBounds(SkyBounds));
            paint.SetTexture("_Sea", Sea); paint.SetFloat("_Clear", area is ExpeditionArea ? 1 : 0);
            paint.SetTexture("_Icons", Resources.Load<Texture2D>("UI/Map/Landmarks"));
            paint.SetTexture("_Village", Village);
            paint.SetTexture("_Banks", Resources.Load<Texture2D>("UI/Map/Banks"));
            // 12-13 (QW, owner feedback): 着色器用 (p + 1) / (grid + 2) 取遮罩，连同两边补格一起缩放。 建议
            paint.SetVector("_Grid", new Vector4((w + 2) * k - 2, (h + 2) * k - 2, area is TownArea ? 1 : 0, area is HouseArea ? 1 : 0));
            paint.SetVector("_Bounds", PaperBounds(Bounds));
            mesh = new Mesh { name = "Chart quads" };
            draw = new CommandBuffer { name = "Paint island chart" };
            game.Changed += Invalidate;
        }

        // 12-13 (QW, owner feedback): Round the broad pond shape in the existing coast and cloud sweeps. 建议
        static void Smooth(Color32[] src, Color32[] dst, int length, int lines, int step, int stride, int pondRadius)
        {
            for (int line = 0; line < lines; line++)
            {
                int start = line * stride, r = 0, g = 0, shadow = 0;
                for (int i = -4; i < length; i++)
                {
                    if (i + 4 < length) shadow += src[start + (i + 4) * step].a;
                    if (i >= 5) shadow -= src[start + (i - 5) * step].a;
                    // 12-13 (QW, owner feedback): Match the land filter when only a cell mask is available. 建议
                    if (i >= -pondRadius && i + pondRadius < length) g += src[start + (i + pondRadius) * step].g;
                    if (i > pondRadius) g -= src[start + (i - pondRadius - 1) * step].g;
                    if (i < -2) continue;
                    if (i + 2 < length) r += src[start + (i + 2) * step].r;
                    if (i >= 3) r -= src[start + (i - 3) * step].r;
                    if (i < 0) continue;
                    int k = start + i * step;
                    // 12-13 (QW, owner feedback): Only green changes. Keep the cliff edge and shadow identical. 建议
                    byte pond = (byte)((g + pondRadius) / (pondRadius * 2 + 1));
                    dst[k] = new Color32((byte)((r + 2) / 5), pond, 0, (byte)((shadow + 4) / 9));
                }
            }
        }

        // 12-13 (QW, owner feedback): A submerged centre can carry a crystal even when the rules reserve its tile as dry. 建议
        Texture2D Coverage(IslandWalkMap walk, ExpeditionArea ex, IslandTerrain terrain)
        {
            const int samples = 4;
            bool fitted = terrain && terrain.Layout?.water != null;
            int pondRadius = fitted ? 4 : 2;
            int w = (walk.Cols + 2) * samples, h = (walk.Rows + 2) * samples;
            var data = new Color32[w * h];
            var temp = new Color32[data.Length];
            for (int y = 0; y < walk.Rows; y++) for (int x = 0; x < walk.Cols; x++)
            {
                if (!walk.IsLand(x, y)) continue;
                // 12-13 (QW, owner feedback): Seed the basin from submerged ground, retaining the grid for unfitted layouts. 建议
                bool wet = fitted ? terrain.SurfaceHeightAt(x + .5f, y + .5f) < 2 * IslandTerrain.PondY
                    : ex && ex.Island.water[y][x];
                var cell = new Color32(255, (byte)(wet ? 255 : 0), 0, 255);
                int start = ((y + 1) * w + x + 1) * samples;
                for (int j = 0; j < samples; j++) for (int i = 0; i < samples; i++) data[start + j * w + i] = cell;
            }
            for (int pass = 0; pass < 2; pass++)
            {
                // 12-13 (QW, owner feedback): Use the same radius on both axes. 建议
                Smooth(data, temp, w, h, 1, w, pondRadius);
                Smooth(temp, data, h, w, w, 1, pondRadius);
            }

            // 12-13 (QW, owner feedback): Fit the curved edge to PondY minus ground height so adjacent basins keep their dry saddle. 建议
            if (fitted || ex) for (int k = 0; k < data.Length; k++)
            {
                if (data[k].g == 0 || data[k].g == 255) continue;
                float x = (k % w + .5f) / samples - 1, y = (k / w + .5f) / samples - 1;
                float wet = data[k].g / 255f;
                if (fitted)
                {
                    float shore = terrain.WaterDepthAt(x, y) > 0
                        ? Mathf.InverseLerp(0, 2 * IslandTerrain.PondY, terrain.SurfaceHeightAt(x, y)) : 0;
                    wet = Mathf.Lerp(wet, shore, .28f);
                }
                // 12-13 (QW, owner feedback): Stretch BakePondShore's ripples into gentle bends readable at phone scale. 建议
                x *= .27f; y *= .27f;
                float wave = Mathf.Sin(x * 3.1f + 1.7f * Mathf.Sin(y * 2.3f)) + Mathf.Sin(y * 3.9f - x * 1.8f);
                data[k].g = (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(wet + .056f * wave));
            }

            // 12-13 (QW, owner feedback): Visit only each path segment's bounding box. Blue holds feathered track coverage. 建议
            if (paths != null) foreach (var (a, b, width) in paths)
            {
                var d = b - a;
                float inv = 1 / Mathf.Max(1e-7f, d.sqrMagnitude), radius = width * .5f;
                var pad = Vector2.one * (radius + .3f);
                var lo = Vector2Int.FloorToInt((Vector2.Min(a, b) - pad + Vector2.one) * samples);
                var hi = Vector2Int.CeilToInt((Vector2.Max(a, b) + pad + Vector2.one) * samples);
                for (int y = Mathf.Max(0, lo.y); y < Mathf.Min(hi.y, h); y++)
                    for (int x = Mathf.Max(0, lo.x); x < Mathf.Min(hi.x, w); x++)
                    {
                        var v = new Vector2((x + .5f) / samples - 1, (y + .5f) / samples - 1) - a;
                        float edge = (v - d * Mathf.Clamp01(Vector2.Dot(v, d) * inv)).magnitude - radius;
                        float amount = Mathf.InverseLerp(.27f, -.25f, edge);
                        byte stroke = (byte)Mathf.RoundToInt(255 * Mathf.SmoothStep(0, 1, amount));
                        if (stroke > data[y * w + x].b) data[y * w + x].b = stroke;
                    }
            }
            var mask = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
                { name = "Chart coverage", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            mask.SetPixels32(data); mask.Apply(false, true);
            return mask;
        }

        // 12-13 (QW, owner feedback): Store extents in tile metres. Only tall pictograms lift their centre above the footprint. 建议
        void Put(Ink ink, float x, float y, float width, float height = 0)
        {
            if (height <= 0) height = width;
            if (ink is Ink.Tree or Ink.Pine) y -= height * .16f;
            stamps.Add((ink, new Rect(x - width * .5f, y - height * .5f, width, height)));
        }

        // 12-13 (QW, owner feedback): Match LingmuScenes.RopeBridge, including the moss cap on the far side. 建议
        void Bridge(float x, float y, int direction)
        {
            Put(Ink.Islet, x + direction * (4.325f + 2.9f), y - direction * .05f, 6.4f, 6.5f);
            Put(Ink.Bridge, x + direction * 2.15f, y, 4.55f);
        }

        // 12-13 (QW, owner feedback): Match HomeIslandBuilder's path exclusions and HomeWild's regrowth, without reading props from the scene. 建议
        void Home(HomeIslandLayout l, GameState state)
        {
            void Plot(TileRect r, Ink ink) => Put(ink, r.x + r.w * .5f, r.y + r.h * .5f, r.w, r.h);
            Plot(l.FarmRect, Ink.Field);
            Plot(l.ExpandRect, state.world?.expanded == true ? Ink.Field : Ink.Lot);
            var c = l.CottageRect;
            Put(Ink.Cottage, c.x + c.w * .5f, c.y + c.h * .5f, c.w * 1.1f);
            Put(Ink.Mail, c.x + c.w - .5f, c.y + c.h + .5f, 1.1f);
            Put(Ink.Tent, l.Tent.x + .5f, l.Tent.y + .35f, 2.25f);
            Put(Ink.Fire, l.Campfire.x + .5f, l.Campfire.y + .5f, 1.6f);
            var chest = IslandShape.HomeChestCentre(l);
            Put(Ink.Storage, chest.x, chest.y, 1.35f);
            Put(Ink.Box, l.ShipBox.x + .5f, l.ShipBox.y + .5f, 1.45f);
            Put(Ink.Seeds, l.SeedStand.x + .5f, l.SeedStand.y + .5f, 1.7f);
            Put(Ink.Dock, l.DockTile.x + .5f, l.DockTile.y + .5f + 1.9f, 3.9f);
            Put(Ink.Ship, l.DockTile.x + .5f + 2.4f, l.DockTile.y + .5f + 3.15f, 3.4f);
            Bridge(l.BridgeTile.x, l.BridgeTile.y + .5f, -1);
            void Wild(PlacedProp p, bool tree)
            {
                float x = p.x + .5f, y = p.y + .5f;
                if (paths != null && IslandShape.PathClearance(new Vector2(x, y), paths) <= .9f) return;
                if (state.homeWild != null && !HomeWild.Standing(state, HomeWild.Key(tree, p.x, p.y))) return;
                if (tree) Put(p.kind == "pine" ? Ink.Pine : Ink.Tree, x, y, p.kind == "pine" ? 2.75f : 2.5f);
                else Put(Ink.Rock, x, y, p.kind == "rock_b" ? 1.26f : 1.47f);
            }
            foreach (var p in l.Trees) Wild(p, true);
            foreach (var p in l.Rocks) Wild(p, false);
        }

        // 12-13 (QW, owner feedback): Buildings follow their lots, not moving residents. North remains broken until the bridge is restored. 建议
        void Town(TownArea town, WorldState world)
        {
            var (east, north) = TownArea.Bridges();
            Bridge(east.x + 1, east.y + .5f, 1);
            float nx = north.x + .5f;
            float landing = north.y - 4.325f;
            Put(Ink.Islet, nx, landing - 3.05f, 8.9f, 6.4f);
            if (world?.bridge == true || world?.lighthouseBossDone == true)
            {
                Put(Ink.North, nx, north.y - 2.15f, 4.65f);
                Put(world.lighthouseLit ? Ink.LitTower : Ink.Tower, nx, landing - LighthouseView.BankInset, 3.35f);
            }
            else Put(Ink.Broken, nx, north.y - .85f, 2.2f);
            foreach (var h in TownArea.Houses)
                Put(h.npc switch { "granny" => Ink.Shop, "ali" => Ink.Workshop, _ => Ink.Lab },
                    h.x + h.w * .5f, h.y + h.h * .5f, h.w * .94f);
            float x = TownArea.W * .5f, y = TownArea.H * .5f;
            Put(Ink.Fountain, x, y, 2.65f);
            if (town.noticeBoard) Put(Ink.Board, town.noticeBoard.position.x, -town.noticeBoard.position.z, 1.38f);
            // 12-13 (QW, owner feedback): The three beds and four lamps are baked by LingmuScenes.BuildTownStreet / Town. 建议
            Put(Ink.Hedge, 7.5f, 12.7f, 2.5f); Put(Ink.Hedge, 26, 14.15f, 2.5f); Put(Ink.Hedge, 13.6f, 5, 2.5f);
            void Lamp(float dx, float dy) => Put(Ink.Lamp, x + dx, y + dy - .54f, 1.48f);
            Lamp(-3.95f, .8f); Lamp(5.5f, -3); Lamp(-5.5f, 3); Lamp(5.5f, 3);
        }

        // 12-13 (QW, owner feedback): Mirror ExpeditionArea.Hash for species/scale. Only live resources and unopened chests get ink. 建议
        void Expedition(IslandMap island, GameState state)
        {
            foreach (var r in island.resources)
            {
                int h = unchecked(island.seed * 31);
                foreach (char c in r.id) h = unchecked(h * 131 + c);
                h &= 0x7fffffff;
                float x = r.tx + .5f, y = r.ty + .5f;
                switch (r.type)
                {
                    case "tree":
                        bool pine = h % 3 == 0;
                        Put(pine ? Ink.Pine : Ink.Tree, x, y, (pine ? 2.35f : 2.15f) * (.85f + h % 30 / 100f));
                        break;
                    case "rock": Put(Ink.Rock, x, y, 1.24f + h % 25 / 100f); break;
                    case "bush": Put(Ink.Bush, x, y, 1.42f); break;
                    case "grass": Put(Ink.Grass, x, y, .93f); break;
                    case "crystal": Put(Ink.Crystal, x, y, 1.46f); break;
                }
            }
            foreach (var t in island.thorns) Put(Ink.Thorn, t.tx + .5f, t.ty + .5f, 1.03f);
            foreach (var c in island.chests) Put(Ink.Chest, c.tx + .5f, c.ty + .5f, 1.32f);
            foreach (var f in Camp.Fires(state)) Put(Ink.Fire, f.tx + .5f, f.ty + .5f, 1.6f);
            var bag = state.expedition?.lostBag;
            if (bag != null) Put(Ink.Bag, (float)bag.x / GameSession.PxPerMeter, (float)bag.y / GameSession.PxPerMeter, 1.3f);
            var berth = island.airship;
            Put(Ink.Dock, berth.tx + .5f, berth.ty + .5f + .9f, 3.9f);
            Put(Ink.Ship, berth.tx + .5f + 2.35f, berth.ty + .5f + 2.1f, 3.2f);
        }

        // 12-13 (QW, owner feedback): One terrain quad and one mesh of sorted stickers. UV.z selects the page; all corners use bottom-up texture UV. 建议
        void Quad(Rect r, Rect source, int page)
        {
            int first = vertices.Count;
            void Corner(float x, float y, float u, float v)
            {
                vertices.Add(new Vector3((x - Bounds.xMin) / Bounds.width, 1 - (y - Bounds.yMin) / Bounds.height, 0));
                uv.Add(new Vector3(u, v, page));
            }
            Corner(r.xMin, r.yMin, source.xMin, source.yMax);
            Corner(r.xMax, r.yMin, source.xMax, source.yMax);
            Corner(r.xMax, r.yMax, source.xMax, source.yMin);
            Corner(r.xMin, r.yMax, source.xMin, source.yMin);
            triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
            triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
        }

        // 12-13 (QW, owner feedback): Sort tall silhouettes south over north. Keep footings below the bridge, tower and ship. 建议
        static int Order(Ink ink) => ink switch
        {
            Ink.Islet or Ink.Field or Ink.Lot => -1,
            Ink.Chest or Ink.Ship or Ink.LitTower or Ink.Tower => 1,
            _ => 0
        };

        // 12-13 (QW, owner feedback): 给新纸签预留整艘飞艇与栈桥，其余地标维持原有间距。 建议
        internal void ReserveLandmarks(List<Rect> taken, Vector2 center, Vector2 viewport, float pixels)
        {
            foreach (var (ink, r) in last)
            {
                if (ink is Ink.Tree or Ink.Pine or Ink.Rock or Ink.Bush or Ink.Grass or Ink.Thorn or Ink.Crystal
                    or Ink.Hedge or Ink.Lamp or Ink.Islet) continue;
                var delta = r.center - center;
                var at = viewport * .5f + new Vector2(delta.x, -delta.y) * pixels;
                // 12-13 (QW, owner feedback): 保护船头和码头边缘，任务签也不能压住。 建议
                var size = r.size * ((ink is Ink.Ship or Ink.Dock ? 1 : .83f) * pixels);
                taken.Add(new Rect(at - size * .5f, size));
            }
        }

        // 12-13 (QW, owner feedback): An action can change inventory without changing the map. Compare actual visible stamps before submitting any draws. 建议
        internal void Paint(GameSession session, IslandWalkMap walk, Material template, ref RenderTexture target)
        {
            if (!paint) Init(session, walk, template, ref target);
            bool lost = !target.IsCreated();
            fireCount = game.S.expedition?.fires?.Count ?? 0;
            stamps.Clear();
            switch (game.Area)
            {
                case HomeArea home: Home(home.Layout, game.S); break;
                case TownArea town: Town(town, game.S.world); break;
                case ExpeditionArea ex: Expedition(ex.Island, game.S); break;
                case HouseArea room:
                    foreach (var s in room.MapSpots())
                    {
                        if (s.kind == "bed") Put(Ink.Bed, s.pos.x, -s.pos.z - .65f, 2);
                        if (s.kind == "door") Put(Ink.Door, s.pos.x, -s.pos.z, 1.5f);
                        if (s.kind == "decorate") Put(Ink.Board, s.pos.x, -s.pos.z, 1.4f);
                    }
                    break;
            }
            dirty = false;
            stamps.Sort((a, b) =>
            {
                int layer = Order(a.ink).CompareTo(Order(b.ink));
                return layer != 0 ? layer : a.rect.yMax.CompareTo(b.rect.yMax);
            });
            if (!lost && stamps.Count == last.Count)
            {
                int i = 0;
                while (i < stamps.Count && stamps[i].Equals(last[i])) i++;
                if (i == stamps.Count) return;
            }

            // 12-13 (QW, owner feedback): Leave filtering gutters inside each atlas cell and generate the HUD mip chain once per change. 建议
            vertices.Clear(); uv.Clear(); triangles.Clear();
            Quad(Bounds, new Rect(0, 0, 1, 1), 0);
            foreach (var (ink, rect) in stamps)
            {
                // 12-13 (QW, owner feedback): The bridge islet is outside the walk grid. Put its cloud shadow under it in the same mesh. 建议
                if (ink == Ink.Islet)
                {
                    var halo = rect.size * 1.4f;
                    Quad(new Rect(rect.center - halo * .5f, halo), new Rect(-1.4f, -1.4f, 2.8f, 2.8f), 3);
                }
                int id = (int)ink, page = id / 16, n = page == 2 ? 2 : 4;
                int col = id % n, row = id % 16 / n;
                // 12-13 (QW, owner feedback): The artwork fills 224 of the sampled 240 pixels. Compensate so bridges meet both banks. 建议
                var outer = rect.size * (240f / 224f);
                Quad(new Rect(rect.center - outer * .5f, outer),
                    new Rect((col + .03125f) / n, (n - 1 - row + .03125f) / n, .9375f / n, .9375f / n), page);
            }
            mesh.Clear(); mesh.SetVertices(vertices); mesh.SetUVs(0, uv);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(triangles, 0, 6, 0);
            mesh.SetTriangles(triangles, 6, triangles.Count - 6, 1);
            if (lost) target.Create();
            draw.Clear();
            draw.SetRenderTarget(target, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
            draw.DrawMesh(mesh, Matrix4x4.identity, paint, 0, 0);
            draw.DrawMesh(mesh, Matrix4x4.identity, paint, 1, 1);
            draw.GenerateMips(target);
            Graphics.ExecuteCommandBuffer(draw);
            last.Clear(); last.AddRange(stamps);
        }
    }
}
