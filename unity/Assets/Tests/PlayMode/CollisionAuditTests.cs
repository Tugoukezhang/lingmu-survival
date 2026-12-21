// 12-12 collision audit (owner: "模型一定要调优，还有碰撞等等"). Explicit: it never runs with the suites, only when named
// (-testFilter CollisionAuditTests). For the home island, the town and an expedition island it finds every solid-looking
// model whose low part (the first 0.45 m above the ground, where legs and paws are) reaches over ground the hero may stand
// on — a spot where feet or a pet would sink into a log, a crate or a rock. It writes art/raw/unity/collision_audit.md
// (worst first), a top-down map per scene (free tiles light, blocked dark, prop footprints blue, overlaps red) and a shot
// of the hero standing on each of the worst spots.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Lingmu.Game;
using Lingmu.Rules;
using Lingmu.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

[Timeout(900000)]
public class CollisionAuditTests
{
    static string Dir => Path.GetFullPath(Path.Combine(Application.dataPath, "../../art/raw/unity"));
    const float Low = .45f, HeroR = .25f, Cell = .5f;   // HeroR: PlayerMover pushes the hero out with .25

    // walkable dressing, not obstacles
    static readonly string[] Soft = { "grass", "flower", "clover", "tuft", "petal", "leaf", "leaves", "moss", "path", "decal",
        "shadow", "water", "pond", "ripple", "sky", "cloud", "fog", "mist", "label", "fx", "spark", "glow", "beam",
        "ground", "terrain", "island", "cliff", "trim", "slab", "stepping", "plank", "pier", "dock", "rug", "mat", "soil",
        "field", "plot", "crop", "seed", "footprint", "firefl", "butterfl", "critter", "bird", "petal", "pebble" };

    class Hit { public string path; public Vector3 at; public int n; public float depth; public bool stand; }

    string saveDir;
    [SetUp] public void Setup()
    {
        saveDir = Path.Combine(Path.GetTempPath(), "lingmu-audit-" + System.Guid.NewGuid().ToString("N"));
        GameSession.SaveDirOverride = saveDir; GameSession.ForgetState();
    }
    [TearDown] public void Clean()
    {
        GameSession.SaveDirOverride = null; GameSession.ForgetState();
        try { Directory.Delete(saveDir, true); } catch { }
    }

    static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

    [UnityTest, Explicit("audit tool: run by name")]
    public IEnumerator CollisionAudit()
    {
        Directory.CreateDirectory(Dir);
        var md = new StringBuilder("# 碰撞审计 " + System.DateTime.Now.ToString("MM-dd HH:mm") + "\n\n");
        md.AppendLine("每行：模型路径 · 位置(m) · 落在可走地面上的低处顶点数 · 该点四周都能走的半径(m，越大说明模型越像完全没有碰撞) · 主角能否站在该点\n");

        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        SceneManager.LoadScene("HomeIsland"); yield return Frames(30);
        yield return Audit("home", md);

        var town = SaveRules.NewGameState(starter: "fox"); town.player.area = "town";
        GameSession.UseState(town); SceneManager.LoadScene("Town"); yield return Frames(30);
        yield return Audit("town", md);

        var trip = SaveRules.NewGameState(seed: 316, starter: "acorn");
        Assert.IsTrue(Travel.Depart(trip, "new").ok); trip.clock = 10 * 60;
        GameSession.UseState(trip); SceneManager.LoadScene("Expedition"); yield return Frames(30);
        yield return Audit("expedition", md);

        File.WriteAllText(Path.Combine(Dir, "collision_audit.md"), md.ToString(), new UTF8Encoding(false));
        Debug.Log("[audit] written " + Path.Combine(Dir, "collision_audit.md"));
    }

    IEnumerator Audit(string scene, StringBuilder md)
    {
        var g = GameSession.I; Assert.IsNotNull(g, scene + ": no session");
        var mover = g.player.GetComponent<Lingmu.Player.PlayerMover>();
        var map = mover ? mover.map : null; Assert.IsNotNull(map, scene + ": no walk map");
        var terrain = Object.FindAnyObjectByType<IslandTerrain>();
        float GroundY(Vector3 p) => terrain ? terrain.FootHeightAt(p.x, -p.z) : g.player.position.y;
        // every body pushes the hero out (SolidBody.PushOut), props and characters alike
        var bodies = Object.FindObjectsByType<SolidBody>(FindObjectsSortMode.None).Select(sb => (c: sb.transform.position, r: sb.radius)).ToArray();
        bool Stand(Vector3 p)
        {
            if (!map.FootFits(p)) return false;
            foreach (var (c, r) in bodies) { float dx = p.x - c.x, dz = p.z - c.z, m = r + HeroR; if (dx * dx + dz * dz < m * m) return false; }
            return true;
        }

        var skipRoots = new HashSet<Transform> { g.player };
        foreach (var a in Object.FindObjectsByType<Animator>(FindObjectsSortMode.None)) skipRoots.Add(a.transform);   // people, pets
        var hits = new Dictionary<(string, int, int), Hit>();
        int checkedR = 0, unreadable = 0;

        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            if (skipRoots.Any(s => r.transform.IsChildOf(s))) continue;
            var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : (r as SkinnedMeshRenderer)?.sharedMesh;
            if (!mesh) continue;
            var path = PathOf(r.transform) + " [" + mesh.name + "]";
            // only the model's own names decide (a parent called "Island" or "Props" must not hide everything under it)
            var low = (r.name + "/" + (r.transform.parent ? r.transform.parent.name : "") + "/" + mesh.name).ToLowerInvariant();
            if (Soft.Any(w => low.Contains(w))) continue;
            var b = r.bounds;
            if (b.size.y < .16f || b.size.x > 40 || b.size.z > 40) continue;          // flat dressing or whole-island meshes
            if (b.min.y > GroundY(b.center) + Low) continue;                            // hangs above the feet (roof, sign)
            checkedR++;
            IEnumerable<Vector3> pts;
            if (mesh.isReadable) { var m = r.transform.localToWorldMatrix; pts = mesh.vertices.Select(v => m.MultiplyPoint3x4(v)); }
            else { unreadable++; pts = BoxSamples(r.transform, mesh.bounds); }
            foreach (var p in pts)
            {
                float gy = GroundY(p);
                if (p.y < gy - .05f || p.y > gy + Low) continue;
                if (!Stand(p)) continue;                                                 // the hero cannot put its centre here
                var key = (path, Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));
                if (hits.TryGetValue(key, out var seen)) { seen.n++; continue; }         // depth once per 0.5 m cell (speed)
                // how open the spot is: the radius around it the hero can stand on everywhere (large = no collision at all)
                float depth = 0;
                for (float d = .05f; d <= .6f; d += .05f)
                {
                    bool all = true;
                    for (int k = 0; k < 8 && all; k++) { var o = Quaternion.Euler(0, k * 45, 0) * Vector3.forward * d; all = Stand(p + o); }
                    if (!all) break; depth = d;
                }
                hits[key] = new Hit { path = path, at = p, n = 1, depth = depth, stand = true };
            }
        }

        // merge cells of one model into its worst spot, then rank
        var byModel = hits.Values.GroupBy(h => h.path).Select(gp =>
        {
            var w = gp.OrderByDescending(h => h.n * (1 + h.depth)).First();
            return new Hit { path = gp.Key, at = w.at, n = gp.Sum(h => h.n), depth = gp.Max(h => h.depth), stand = true };
        }).OrderByDescending(h => h.n * (1 + 4 * h.depth)).ToList();

        md.AppendLine($"## {scene}\n\n检查模型 {checkedR} 个（其中 {unreadable} 个网格不可读，用包围盒采样）；有问题的模型 {byModel.Count} 个。\n");
        int i = 0;
        foreach (var h in byModel.Take(40))
            md.AppendLine($"{++i}. `{h.path}` · ({h.at.x:0.0}, {h.at.z:0.0}) · {h.n} · {h.depth:0.00} · tile {IslandWalkMap.TileAt(h.at)}");
        md.AppendLine();

        MapPng(scene, map, hits.Values);
        // shots of the hero on the worst six spots
        var cam = Camera.main; var orbit = cam ? cam.GetComponent<Lingmu.Player.OrbitCamera>() : null;
        int s = 0;
        foreach (var h in byModel.Take(6))
        {
            var p = g.player.position; g.player.position = new Vector3(h.at.x, p.y, h.at.z);
            if (orbit) orbit.Snap();
            yield return Frames(8);
            Grab(cam, Path.Combine(Dir, $"audit_{scene}_{++s}.png"));
        }
    }

    static IEnumerable<Vector3> BoxSamples(Transform t, Bounds lb)
    {
        var m = t.localToWorldMatrix;
        for (int x = 0; x <= 6; x++) for (int y = 0; y <= 3; y++) for (int z = 0; z <= 6; z++)
            yield return m.MultiplyPoint3x4(lb.min + Vector3.Scale(lb.size, new Vector3(x / 6f, y / 3f, z / 6f)));
    }

    static string PathOf(Transform t)
    {
        var parts = new List<string>();
        for (int i = 0; t && i < 5; i++, t = t.parent) parts.Add(t.name);
        parts.Reverse(); return string.Join("/", parts);
    }

    static void MapPng(string scene, IslandWalkMap map, IEnumerable<Hit> hits)
    {
        const int P = 8; int W = map.Cols * P, H = map.Rows * P;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        var px = new Color32[W * H];
        for (int ty = 0; ty < map.Rows; ty++) for (int tx = 0; tx < map.Cols; tx++)
        {
            var c = !map.IsLand(tx, ty) ? new Color32(40, 60, 90, 255) : map.IsFree(tx, ty) ? new Color32(225, 220, 200, 255) : new Color32(120, 110, 95, 255);
            for (int y = 0; y < P; y++) for (int x = 0; x < P; x++) px[(H - 1 - (ty * P + y)) * W + tx * P + x] = c;
        }
        void Dot(Vector3 p, Color32 c, int r)
        {
            int cx = Mathf.RoundToInt(p.x * P), cy = H - 1 - Mathf.RoundToInt(-p.z * P);
            for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++)
            { int X = cx + x, Y = cy + y; if (X >= 0 && Y >= 0 && X < W && Y < H && x * x + y * y <= r * r) px[Y * W + X] = c; }
        }
        foreach (var b in Object.FindObjectsByType<SolidBody>(FindObjectsSortMode.None)) if (b.prop) Dot(b.transform.position, new Color32(70, 120, 220, 255), Mathf.Max(1, Mathf.RoundToInt(b.radius * P)));
        foreach (var h in hits) Dot(h.at, new Color32(220, 40, 40, 255), 2 + Mathf.RoundToInt(h.depth * P));
        tex.SetPixels32(px); tex.Apply();
        File.WriteAllBytes(Path.Combine(Dir, $"audit_{scene}_map.png"), tex.EncodeToPNG());
        Object.Destroy(tex);
    }

    static void Grab(Camera cam, string file)
    {
        if (!cam) return;
        const int W = 1280, H = 720;
        var rt = RenderTexture.GetTemporary(W, H, 24); var old = cam.targetTexture;
        cam.targetTexture = rt; cam.Render(); cam.targetTexture = old;
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(file, tex.EncodeToPNG()); Object.Destroy(tex);
    }
}
