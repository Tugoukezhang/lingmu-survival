// Explicit measurement (P13 round 2): triangles inside the game camera's frustum on generated expedition islands.
// PerfReport only reads saved scenes; the expedition island is built at runtime from the save's seed.
// Run: -testFilter PerfProbeTests.远征岛视锥三角面 ; writes art/raw/unity/perf_probe_expedition.md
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

public class PerfProbeTests
{
    static string OutDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../../art/raw/unity"));
    static readonly List<Renderer> renderers = new List<Renderer>();
    static readonly Plane[] planes = new Plane[6];

    static int Triangles(Mesh m)
    {
        if (!m) return 0;
        long n = 0;
        for (int i = 0; i < m.subMeshCount; i++)
            if (m.GetTopology(i) == MeshTopology.Triangles) n += m.GetIndexCount(i) / 3;
        return (int)n;
    }

    // P13c: a renderer under a LODGroup counts only while its LOD is the one drawn. Uses the phone quality level's
    // LOD bias (1; the editor's PC level is 2), with Unity's screen-height rule for a perspective camera.
    const float PhoneLodBias = 1;
    static bool ActiveLod(Camera cam, Renderer r)
    {
        var group = r.GetComponentInParent<LODGroup>();
        if (!group) return true;
        var t = group.transform; var lods = group.GetLODs();
        float size = group.size * Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.y), Mathf.Abs(t.lossyScale.z));
        float distance = Vector3.Distance(cam.transform.position, t.TransformPoint(group.localReferencePoint));
        float height = size / (2 * Mathf.Max(distance, 1e-3f) * Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad)) * PhoneLodBias;
        for (int i = 0; i < lods.Length; i++)
            if (height >= lods[i].screenRelativeTransitionHeight || i == lods.Length - 1)
                return System.Array.IndexOf(lods[i].renderers, r) >= 0;
        return false;
    }

    // Visible mesh triangles by mesh name (MeshRenderer + SkinnedMeshRenderer; instanced grass is not a renderer).
    static int Count(Camera cam, Dictionary<string, int> byMesh)
    {
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        renderers.Clear(); renderers.AddRange(Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None));
        int total = 0;
        foreach (var r in renderers)
        {
            if (!r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy) continue;
            if ((cam.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
            Mesh mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r is MeshRenderer && r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;
            if (!mesh || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
            if (!ActiveLod(cam, r)) continue;
            int t = Triangles(mesh); total += t;
            if (byMesh != null)
            {
                string key = mesh.name + " ×" + t.ToString("N0");   // per-instance size, so count × size reads at a glance
                byMesh.TryGetValue(key, out int v); byMesh[key] = v + t;
            }
        }
        return total;
    }

    [UnityTest, Explicit, Timeout(420000)] public IEnumerator 远征岛视锥三角面()
    {
        var report = new StringBuilder();
        report.AppendLine("# 远征岛视锥三角面（PlayMode 实测）").AppendLine();
        report.AppendLine("每个种子取岛上可站格（每 3 格一个），每处 4 个机位朝向；只计 MeshRenderer / SkinnedMeshRenderer（有 LOD 的只计手机上该显示的那一级），草另计。").AppendLine();
        report.AppendLine("| 种子 | 采样镜头 | 登陆镜头 | 平均 | 峰值 | 峰值位置 |").AppendLine("| --- | ---: | ---: | ---: | ---: | --- |");
        int worst = 0; string worstAt = ""; Dictionary<string, int> worstMix = null;
        var all = new List<int>();
        foreach (int seed in new[] { 20261108, 1, 2, 3, 4, 5 })
        {
            var st = SaveRules.NewGameState(seed: seed, starter: "fox"); st.day = 3;
            Travel.Depart(st, "new"); st.clock = 10 * 60;
            GameSession.UseState(st); SceneManager.LoadScene("Expedition");
            for (int i = 0; i < 8; i++) yield return null;
            var g = GameSession.I; g.timeScale = 0;
            var area = (ExpeditionArea)g.Area; var isl = area.Island;
            foreach (var w in Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None)) w.cooldown = Time.time + 9999;
            var mover = g.player.GetComponent<Lingmu.Player.PlayerMover>(); if (mover) mover.enabled = false;
            var cam = Camera.main; var orbit = cam.GetComponent<Lingmu.Player.OrbitCamera>();
            yield return null;
            int landing = Count(cam, null);
            float baseYaw = orbit.yaw;
            int peak = 0; string peakAt = ""; Dictionary<string, int> peakMix = null; long sum = 0; int shots = 0;
            for (int ty = 1; ty < isl.rows; ty += 3)
                for (int tx = 1; tx < isl.cols; tx += 3)
                {
                    if (!isl.walk[ty][tx] || isl.water[ty][tx]) continue;
                    var at = HomeIslandLayout.TileToWorld(tx, ty);
                    if (!area.CanStand(at)) continue;
                    g.player.position = new Vector3(at.x, g.player.position.y, at.z);
                    orbit.yaw = baseYaw; orbit.Snap();
                    yield return null;                       // 12-23 (Claude): one drawn frame a place; Snap poses the camera at once for the four directions
                    for (int k = 0; k < 4; k++)
                    {
                        orbit.yaw = baseYaw + k * Mathf.PI / 2; orbit.Snap();
                        var mix = new Dictionary<string, int>();
                        int n = Count(cam, mix); sum += n; shots++; all.Add(n);
                        if (n > peak) { peak = n; peakAt = $"格 ({tx},{ty}) 朝向 {k * 90}°"; peakMix = mix; }
                    }
                }
            report.AppendLine($"| {seed} | {shots} | {landing:N0} | {(shots > 0 ? sum / shots : 0):N0} | {peak:N0} | {peakAt} |");
            if (peak > worst) { worst = peak; worstAt = $"种子 {seed}，{peakAt}"; worstMix = peakMix; }
        }
        all.Sort();
        int P(float q) => all.Count == 0 ? 0 : all[Mathf.Clamp(Mathf.RoundToInt(q * (all.Count - 1)), 0, all.Count - 1)];
        report.AppendLine().AppendLine($"全部 {all.Count} 个镜头：中位 {P(.5f):N0}，90% {P(.9f):N0}，99% {P(.99f):N0}，峰值 {worst:N0}（{worstAt}）。").AppendLine();
        report.AppendLine("## 峰值镜头里的网格（前 15，网格名 ×单件面数）").AppendLine().AppendLine("| 网格 | 件数 | 三角面 |").AppendLine("| --- | ---: | ---: |");
        if (worstMix != null)
            foreach (var kv in worstMix.OrderByDescending(kv => kv.Value).Take(15))
            {
                int each = int.Parse(kv.Key.Substring(kv.Key.LastIndexOf('×') + 1).Replace(",", ""));
                report.AppendLine($"| {kv.Key} | {(each > 0 ? kv.Value / each : 0)} | {kv.Value:N0} |");
            }
        Directory.CreateDirectory(OutDir);
        File.WriteAllText(Path.Combine(OutDir, "perf_probe_expedition.md"), report.ToString(), new UTF8Encoding(false));
        Debug.Log(report.ToString());
        Assert.Greater(all.Count, 0);
    }
}
