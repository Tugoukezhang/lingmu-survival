// Unity.exe -batchmode -projectPath unity -executeMethod PerfReport.Run -quit
// Reads assets in edit mode. Both reports go to <repo>/art/raw/perf/.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Lingmu.World;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class PerfReport
{
    const string Android = "Android";
    const long MiB = 1024L * 1024;
    const int TriangleLimit = 150000, RendererLimit = 150, TextureEdgeLimit = 2048;
    const long TextureLimit = 200 * MiB, AudioLimit = MiB;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    sealed class Report
    {
        public string generatedUtc = DateTime.UtcNow.ToString("O", Inv);
        public string unity, editorTarget, androidTextureSubtarget;
        public string scope = "Android 静态预算首测。没有真机采样。MB 按 MiB（1,048,576 字节）计算。";
        public string thresholds = $"每视角 > {TriangleLimit:N0} 个三角形或 > {RendererLimit} 个合批前 Renderer。每场景已知纹理 > 200 MiB 或配置实时投影的灯 > 1 盏（另查管线限制）。Android MSAA ≥ 8×、HDR 开启或 Render Scale > 1。PCM 音频 > 1 MiB。Android 纹理导入后任一边 > {TextureEdgeLimit} px。这些都是中端手机的排查线。";
        public string viewMethod = "按快照中相机的姿态、宽高比、层遮罩和 Renderer 世界包围盒测试视锥。每个可绘制实例分别累加所有三角形/四边形子网格。场景合计覆盖全部方向，每台相机独立统计。未模拟遮挡、LOD 选择、材质多 Pass、阴影遍数、批处理或相机堆叠。网格数之外还可能有粒子、线条、Canvas 与直接实例化绘制。";
        public string textureMethod = "按纹理对象去重，收集场景层级的引用（含未激活对象、预制体依赖）、材质槽、天空盒和烘焙光照。按 Android 覆盖或默认导入设置、源尺寸、NPOT 与 Max Size 缩放，逐级按实际格式块计满 mip 链。已知小计含代码直接创建的纹理。嵌入资源没有 Android 格式依据时，以编辑器格式另估。图集重打包、驱动对齐/格式回退、CPU 副本、流送与运行时按名加载都会影响真机占用。";
        public string deviceOnly = "用 Android Development Build 在同一段路线和 Gale 战斗中记录 CPU/GPU 帧时间、实际提交与合批、透明过绘、纹理驻留和总内存峰值、加载卡顿及持续游玩的温度/降频。用 Unity Profiler、Frame Debugger 或 Android GPU Inspector 验证。";
        public List<PipelineRow> androidQuality = new List<PipelineRow>();
        public List<SceneRow> scenes = new List<SceneRow>();
        public int projectTextureCount;
        public List<Tex> top30Textures, otherTextureEstimates;
        public List<ShaderRow> shaders;
        public List<AudioRow> audio = new List<AudioRow>();
        public List<Flag> flags = new List<Flag>();
        public List<string> errors = new List<string>();
        public List<Risk> priorities;
    }

    sealed class PipelineRow
    {
        public string quality, source, asset, mainLightMode, additionalLightMode;
        public bool? androidDefault, hdr, srpBatcher, mainShadows, additionalShadows;
        public float? renderScale, shadowDistance;
        public int? msaa, cascades, mainShadowAtlas, additionalShadowAtlas;
        public List<string> renderers = new List<string>();
        public string defaultVolume;
    }

    sealed class SceneRow
    {
        public string name, path, coverage;
        public List<Snapshot> snapshots = new List<Snapshot>();
    }

    sealed class Geometry
    {
        public int renderers, withoutCountableMesh;
        public long meshTriangles, skinnedTriangles;
        public long totalTriangles => meshTriangles + skinnedTriangles;
        public int grassBatches;
        public long grassTriangles;
        public long trianglesWithGrass => totalTriangles + grassTriangles;
        public string largestMeshInstance;
        public long largestMeshTriangles;

        public void Add(string instance, long? triangles, bool skinned)
        {
            renderers++;
            if (!triangles.HasValue) { withoutCountableMesh++; return; }
            long n = triangles.Value;
            if (skinned) skinnedTriangles += n; else meshTriangles += n;
            if (n > largestMeshTriangles) { largestMeshTriangles = n; largestMeshInstance = instance; }
        }
    }

    sealed class View
    {
        public string camera, stackRole;
        public bool enabled, postProcessing;
        public float aspect;
        public int cullingMask, volumeMask;
        public string[] matchingVolumes;
        public Geometry geometry; // null for a disabled camera
    }

    sealed class Skin { public string renderer, mesh; public bool enabled; public int boneSlots, assignedBones; }
    sealed class LightGroup { public string type, shadows, bake; public int count, enabled; }
    sealed class VolumeRow
    {
        public string volume, profile;
        public bool enabled, global;
        public int layer;
        public float weight;
        public string[] overrides;
    }

    sealed class Snapshot
    {
        public string stage;
        public int allRenderers, distinctMaterials, distinctShaders, particleSystems, grassFieldsBuilt;
        public long maxParticles, grassBladeInstances;
        public Geometry eligible = new Geometry();
        public List<Skin> skins = new List<Skin>();
        public List<LightGroup> lights = new List<LightGroup>();
        public List<string> realtimeShadowLights = new List<string>();
        public int? androidShadowLightUpperBound;
        public List<VolumeRow> volumes = new List<VolumeRow>();
        public List<View> cameras = new List<View>();
        public List<Tex> textures;
        public long knownTextureBytes, proxyTextureBytes;
        public int unknownTextures;
    }

    sealed class Tex
    {
        public string asset, basis, format, note;
        public int width, height, depth = 1, layers = 1, mipLevels;
        public int? androidMaxSize;
        public long? bytes;
        public bool editorProxy;
    }

    sealed class ShaderRow
    {
        public string shader, path;
        public string[] declaredKeywords;
        public SortedSet<string> materialKeywordSets = new SortedSet<string>(StringComparer.Ordinal);
    }

    sealed class AudioRow
    {
        public string asset, settings, loadType, compression, sampleRateMode;
        public int channels, estimatedHz;
        public long? pcm16Bytes;
    }

    sealed class Flag { public string subject, rule, evidence; }
    enum Problem
    {
        Geometry, Submissions, SceneTextures, DynamicShadows, Grass, OversizeTexture, Hdr, Msaa,
        RenderScale, Audio, PostProcessing, ShadowAtlas, Skinning, Particles, Variants, RuntimeGeneration
    }
    sealed class Risk
    {
        public string problem, status, evidence, change;
        [JsonIgnore] public int tier = 2;
        [JsonIgnore] public double magnitude;
    }

    // Catalog order breaks ties within each evidence tier. Keep one actionable example per problem.
    sealed class Audit
    {
        public readonly Report report = new Report();
        public readonly Dictionary<string, Tex> textureCache = new Dictionary<string, Tex>(StringComparer.Ordinal);
        public readonly Dictionary<string, ShaderRow> shaderBook = new Dictionary<string, ShaderRow>(StringComparer.Ordinal);
        public readonly Dictionary<Problem, Risk> risks = new Dictionary<Problem, Risk>
        {
            [Problem.Geometry] = Candidate("单视角几何负担", "给视角内三角形最多的网格制作低模 LOD1。如果草地占多数，优先缩短草地绘制距离。"),
            [Problem.Submissions] = Candidate("单视角提交数量", "把同材质且相邻的静态小道具按街区合并，重复道具用 GPU Instancing，再比较 Batches。"),
            [Problem.SceneTextures] = Candidate("场景纹理占用", "把该场景最大导入纹理的 Android Max Size 降一级。对代码创建的纹理，降低生成尺寸。"),
            [Problem.DynamicShadows] = Candidate("多灯实时投影", "保留主方向光投影，烘焙固定补光或把次要灯的 Shadows 设为 None。"),
            [Problem.Grass] = Candidate("草地实例与透明过绘", "在高密区域对比 GrassField.lawnPerTile 减半的版本，检查远处草层的 GPU 时间。"),
            [Problem.OversizeTexture] = Candidate("超大 Android 纹理", "将该资产的 Android Max Size 设为 2048。小屏道具再比较 1024 和 ASTC 6×6。"),
            [Problem.Hdr] = Candidate("HDR 中间缓冲", "在对应的 Android URP Asset 关闭 HDR，比较 Bloom、色调映射和 GPU 帧时间。"),
            [Problem.Msaa] = Candidate("多重采样带宽", "把 Android URP Asset 的 MSAA 降一级，对照角色轮廓和 GPU 时间。"),
            [Problem.RenderScale] = Candidate("超分辨率渲染", "把 Android URP Asset 的 Render Scale 设为 1，再测试较低档位。"),
            [Problem.Audio] = Candidate("音频解压开销", "长循环改用 Vorbis + Streaming，较大短音效比较 ADPCM + Compressed In Memory。"),
            [Problem.PostProcessing] = Candidate("相机后处理", "在对应相机关闭 Post Processing 作对照，再逐项恢复 Volume 中需要的效果。"),
            [Problem.ShadowAtlas] = Candidate("阴影图与级联", "将移动主光阴影图降一级，或把级联减为 1，比较近景阴影和 GPU 时间。"),
            [Problem.Skinning] = Candidate("骨骼蒙皮", "给所列模型制作减少骨骼的远景 LOD，并比较角色聚集时的蒙皮耗时。"),
            [Problem.Particles] = Candidate("粒子上限", "给高粒子场景的主要特效降低 Main / Max Particles 和发射率，比较叠加时的 GPU 时间。"),
            [Problem.Variants] = Candidate("着色器变体", "统一使用相同效果的材质关键字，检查 Android 构建日志后剔除未使用的组合。"),
            [Problem.RuntimeGeneration] = Candidate("远征与战斗生成峰值", "若远征或 Gale 入场出现尖峰，分帧创建道具并复用战斗特效对象。")
        };

        static Risk Candidate(string problem, string change) => new Risk {
            problem = problem, change = change, status = "待验证的假设", evidence = "需要在目标手机上复现。"
        };

        public void Observe(Problem kind, string subject, string evidence, double magnitude, bool threshold = false)
        {
            var risk = risks[kind];
            if (threshold) report.flags.Add(new Flag { subject = subject, rule = risk.problem, evidence = evidence });
            int tier = threshold ? 0 : 1;
            if (tier > risk.tier || (tier == risk.tier && magnitude <= risk.magnitude)) return;
            risk.tier = tier; risk.magnitude = magnitude;
            risk.status = threshold ? "触发静态排查线" : "已观察到，影响待测";
            risk.evidence = subject + " · " + evidence;
        }
    }

    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("PerfReport.Run 需要编辑模式。");
        var setup = EditorSceneManager.GetSceneManagerSetup();
        if (!Application.isBatchMode && Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
            .Any(s => s.isDirty || (string.IsNullOrEmpty(s.path) && s.rootCount > 0)))
            throw new InvalidOperationException("请先保存打开的场景，再从磁盘扫描。");

        var a = new Audit();
        a.report.unity = Application.unityVersion;
        a.report.editorTarget = EditorUserBuildSettings.activeBuildTarget.ToString();
        a.report.androidTextureSubtarget = EditorUserBuildSettings.androidBuildSubtarget.ToString();
        try
        {
            Inspect(a, "Android 质量设置", () => ReadQuality(a));
            Inspect(a, "构建场景", () => ReadScenes(a));
        }
        finally
        {
            // Opening single scenes discards the in-memory previews. Never save a scene or reimport an asset.
            Inspect(a, "关闭扫描场景", () =>
            {
                if (!Application.isBatchMode && setup.Length > 0 && setup.All(s => !string.IsNullOrEmpty(s.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(setup);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            });
        }
        Inspect(a, "项目资产", () => ReadProjectAssets(a));
        Inspect(a, "Resources/Audio", () => ReadAudio(a));
        var projectTextures = a.textureCache.Values.Where(t => t.asset.StartsWith("Assets/", StringComparison.Ordinal)).ToList();
        a.report.projectTextureCount = projectTextures.Count;
        a.report.top30Textures = SortedTextures(projectTextures.Where(t => t.bytes.HasValue && !t.editorProxy)).Take(30).ToList();
        a.report.otherTextureEstimates = SortedTextures(projectTextures.Where(t => !t.bytes.HasValue || t.editorProxy));
        a.report.shaders = a.shaderBook.Values.OrderBy(s => s.shader, StringComparer.Ordinal).ThenBy(s => s.path, StringComparer.Ordinal).ToList();
        foreach (var s in a.report.shaders.Where(s => s.materialKeywordSets.Count > 1))
            a.Observe(Problem.Variants, s.shader, $"{s.materialKeywordSets.Count} 种已观察材质组合，声明 {s.declaredKeywords.Length} 个关键字。", s.materialKeywordSets.Count);
        a.report.priorities = a.risks.OrderBy(p => p.Value.tier).ThenBy(p => p.Key).Take(10).Select(p => p.Value).ToList();

        var root = Directory.GetParent(Application.dataPath).Parent.FullName;
        var dir = Path.Combine(root, "art", "raw", "perf");
        var markdown = Markdown(a.report);
        var json = JsonConvert.SerializeObject(a.report, Formatting.Indented);
        WriteReports(dir, markdown, json);
        Debug.Log($"[PerfReport] {dir} · {a.report.scenes.Count(s => s.snapshots.Count > 0)} 个场景，{a.report.flags.Count} 条标记，{a.report.errors.Count} 个读取错误。");
        if (a.report.errors.Count > 0)
            throw new InvalidOperationException("PerfReport 已写出部分报告，读取错误见报告。");
    }

    // Lock both outputs before changing either. A failed rewrite retains the previous report pair.
    static void WriteReports(string dir, string markdown, string json)
    {
        Directory.CreateDirectory(dir);
        string mdPath = Path.Combine(dir, "perf_report.md"), jsonPath = Path.Combine(dir, "perf_report.json");
        bool hadMd = true, hadJson = true, written = false;
        FileStream mdFile = null, jsonFile = null;
        try
        {
            mdFile = OpenOutput(mdPath, out hadMd);
            jsonFile = OpenOutput(jsonPath, out hadJson);
            using var oldMd = new MemoryStream();
            using var oldJson = new MemoryStream();
            mdFile.CopyTo(oldMd); jsonFile.CopyTo(oldJson);
            try
            {
                ReplaceContents(jsonFile, Encoding.UTF8.GetBytes(json));
                ReplaceContents(mdFile, Encoding.UTF8.GetBytes(markdown));
                written = true;
            }
            catch
            {
                try { if (hadJson) ReplaceContents(jsonFile, oldJson.ToArray()); }
                finally { if (hadMd) ReplaceContents(mdFile, oldMd.ToArray()); }
                throw;
            }
        }
        finally
        {
            jsonFile?.Dispose(); mdFile?.Dispose();
            if (!written && !hadMd && mdFile != null) File.Delete(mdPath);
            if (!written && !hadJson && jsonFile != null) File.Delete(jsonPath);
        }
    }

    static FileStream OpenOutput(string path, out bool existed)
    {
        existed = true;
        try { return new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
        catch (FileNotFoundException)
        {
            existed = false;
            return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        }
    }

    static void ReplaceContents(Stream stream, byte[] bytes)
    {
        stream.Position = 0; stream.Write(bytes, 0, bytes.Length); stream.SetLength(bytes.Length); stream.Flush();
    }

    static void Inspect(Audit a, string what, Action read)
    {
        try { read(); }
        catch (Exception ex)
        {
            a.report.errors.Add(what + " · " + ex.GetType().Name + " · " + ex.Message);
            Debug.LogWarning("[PerfReport] " + what + "\n" + ex);
        }
    }

    static string PathOf(Object o) => o ? AssetDatabase.GetAssetPath(o) ?? "" : "";
    static string NameOf(Transform t) => t.parent ? NameOf(t.parent) + "/" + t.name : t.name;
    static string AssetLabel(Object o)
    {
        var path = PathOf(o);
        if (string.IsNullOrEmpty(path)) return "〈运行时创建〉" + o.name;
        if (!AssetDatabase.IsMainAsset(o))
        {
            var suffix = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out string _, out long id) ? " #" + id : "";
            return path + " / " + o.name + suffix;
        }
        return path;
    }

    static int? AndroidDefaultQuality()
    {
        var obj = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset").FirstOrDefault();
        if (!obj) return null;
        var map = new SerializedObject(obj).FindProperty("m_PerPlatformDefaultQuality");
        if (map == null || !map.isArray) return null;
        for (int i = 0; i < map.arraySize; ++i)
        {
            var pair = map.GetArrayElementAtIndex(i);
            if (pair.FindPropertyRelative("first")?.stringValue == Android)
                return pair.FindPropertyRelative("second")?.intValue;
        }
        return null;
    }

    static string[] Overrides(VolumeProfile p) => p ? p.components.Where(c => c).Select(c =>
        c.GetType().Name + (c.active ? "" : " [关闭]") + " (" + c.parameters.Count(v => v != null && v.overrideState) + " 项覆盖)").ToArray() : Array.Empty<string>();

    static void ReadQuality(Audit a)
    {
        var levels = QualitySettings.GetActiveQualityLevelsForPlatform(Android);
        if (levels.Length == 0) throw new InvalidOperationException("找不到 Android 可用品质档。");
        int? defaultLevel = AndroidDefaultQuality() ?? (levels.Length == 1 ? (int?)levels[0] : null);
        foreach (int i in levels)
        {
            var asset = QualitySettings.GetRenderPipelineAssetAt(i);
            var q = new PipelineRow { quality = QualitySettings.names[i], androidDefault = defaultLevel.HasValue ? i == defaultLevel : (bool?)null,
                source = asset ? "品质档覆盖" : "Graphics 默认", asset = PathOf(asset ? asset : GraphicsSettings.defaultRenderPipeline) };
            a.report.androidQuality.Add(q);
            var u = (asset ? asset : GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;
            if (!u) { q.source += "（非 URP 或未配置）"; continue; }
            q.renderScale = u.renderScale; q.msaa = u.msaaSampleCount; q.hdr = u.supportsHDR; q.srpBatcher = u.useSRPBatcher;
            q.shadowDistance = u.shadowDistance; q.cascades = u.shadowCascadeCount;
            q.mainShadows = u.supportsMainLightShadows; q.additionalShadows = u.supportsAdditionalLightShadows;
            q.mainLightMode = u.mainLightRenderingMode.ToString(); q.additionalLightMode = u.additionalLightsRenderingMode.ToString();
            q.mainShadowAtlas = u.mainLightShadowmapResolution; q.additionalShadowAtlas = u.additionalLightsShadowmapResolution;
            q.defaultVolume = u.volumeProfile ? PathOf(u.volumeProfile) + " · " + string.Join("、", Overrides(u.volumeProfile)) : "无品质档 Volume Profile";
            int defaultRenderer = new SerializedObject(u).FindProperty("m_DefaultRendererIndex")?.intValue ?? 0;
            var rendererList = u.rendererDataList;
            for (int j = 0; j < rendererList.Length; j++)
            {
                var rd = rendererList[j];
                var pp = rd ? new SerializedObject(rd).FindProperty("postProcessData") : null;
                var data = pp?.objectReferenceValue;
                q.renderers.Add($"{j}{(j == defaultRenderer ? "（默认）" : "")} {PathOf(rd)} · PostProcessData {(pp == null ? "未知" : data ? PathOf(data) : "无")}");
            }
            string who = q.quality + " · " + q.asset;
            if (u.supportsHDR) a.Observe(Problem.Hdr, who, "HDR 开启", 1, true);
            if (u.msaaSampleCount > 1) a.Observe(Problem.Msaa, who, "MSAA " + u.msaaSampleCount + "×", u.msaaSampleCount, u.msaaSampleCount >= 8);
            if (u.renderScale > 1) a.Observe(Problem.RenderScale, who, "Render Scale " + F(u.renderScale), u.renderScale, true);
            if (u.supportsMainLightShadows) a.Observe(Problem.ShadowAtlas, who, $"主光阴影图 {u.mainLightShadowmapResolution}，{u.shadowCascadeCount} 级，距离 {F(u.shadowDistance)} m。", u.mainLightShadowmapResolution);
        }
    }

    static void ReadScenes(Audit a)
    {
        var entries = EditorBuildSettings.scenes;
        foreach (var e in entries)
        {
            var s = new SceneRow { name = Path.GetFileNameWithoutExtension(e.path), path = e.path };
            a.report.scenes.Add(s);
            if (!e.enabled) { s.coverage = "跳过 · 构建设置未启用"; continue; }
            if (e.path == "Assets/Scenes/SampleScene.unity" && !SceneKit.BuildOrder.Contains(s.name))
            { s.coverage = "跳过 · 启用的模板场景，在 SceneKit 的游戏场景清单之外"; continue; }
            s.coverage = "打开场景后的静态内容，包含自动运行的 ExecuteAlways（如 IslandTerrain、WaterDisc）。";
            switch (s.name)
            {
                case "Title": s.coverage += "TitleStage.Start 的镜头移动、角色、景深和 TitleUI 启动界面未运行。"; break;
                case "HomeIsland": s.coverage += "家园扩建、伙伴、天气和界面依赖 GameSession / 存档。"; break;
                case "Expedition": s.coverage += "ExpeditionArea.Awake 从 GameSession.I.S 的种子和进度生成整岛、生物与道具。此处只覆盖落盘内容及明确列出的预览。"; break;
                case "Town": s.coverage += "TownArea.Start 的灯塔及进度相关对象未生成。"; break;
                case "House": s.coverage += "HouseArea.Awake / Refresh 从存档放置的家具未生成。"; break;
            }
            Inspect(a, e.path, () =>
            {
                Debug.Log("[PerfReport] " + e.path);
                var scene = EditorSceneManager.OpenScene(e.path, OpenSceneMode.Single);
                if (!scene.IsValid() || !scene.isLoaded) throw new IOException("未能打开场景。");
                var roots = scene.GetRootGameObjects();
                AddSnapshot(a, s, Measure(a, roots, "打开场景 · 编辑模式", null));
                var fields = Components<GrassField>(roots).Where(f => f.isActiveAndEnabled).ToArray();
                var orbits = Components<Lingmu.Player.OrbitCamera>(roots).Where(c => c.isActiveAndEnabled && c.target).ToArray();
                if (fields.Length + orbits.Length > 0)
                {
                    Inspect(a, e.path + " · 局部预览", () =>
                    {
                        foreach (var f in fields) f.Build();   // exactly the method called by GrassField.Start
                        foreach (var c in orbits) c.Snap();
                        var cost = Measure(a, scene.GetRootGameObjects(),
                            $"局部预览 · GrassField.Build ×{fields.Length}，OrbitCamera.Snap ×{orbits.Length}", GrassBatches(fields));
                        cost.grassFieldsBuilt = fields.Length;
                        cost.grassBladeInstances = fields.Sum(f => (long)f.TuftCount);
                        AddSnapshot(a, s, cost);
                    });
                }
            });
            if (s.snapshots.Count == 0) s.coverage = "读取失败，详见报告开头的读取错误。";
        }
        foreach (var name in SceneKit.BuildOrder.Where(n => !entries.Any(e => Path.GetFileNameWithoutExtension(e.path) == n)))
            a.report.scenes.Add(new SceneRow { name = name, coverage = "跳过 · 游戏场景不在当前构建设置" });
        a.report.scenes.Add(new SceneRow { name = "Gale 战斗场", coverage =
            "跳过 · 运行时叠加场地。GaleView 从战斗状态调用 GaleArena.Build。其必经的 PropFx.Piece 用 Object.Destroy 延迟删除碰撞体，GaleArena.OnDestroy 也依赖延迟清理。原构建路径无法在编辑模式完整、安全地执行。未将场地成本记为零。" });
        a.Observe(Problem.RuntimeGeneration, "Expedition / Gale", "远征种子、存档及战斗启动路径未采样。入场峰值待真机验证。", 1);
    }

    static IEnumerable<T> Components<T>(GameObject[] roots) where T : Component =>
        roots.SelectMany(r => r.GetComponentsInChildren<T>(true));

    sealed class GrassBatch { public Material material; public Bounds bounds; public int layer; public long triangles; }

    // The game submits these directly to Graphics.RenderMeshInstanced; they have no Renderer.
    // Inspect the actual built batches, so the estimator does not duplicate the generator or guess its density.
    static List<GrassBatch> GrassBatches(GrassField[] fields)
    {
        var batches = new List<GrassBatch>();
        if (fields.Length == 0) return batches;
        var list = typeof(GrassField).GetField("draws", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (list == null) throw new InvalidOperationException("GrassField.draws 已改变，无法读取实例化批次。");
        var type = list.FieldType.GetGenericArguments()[0];
        var mesh = type.GetField("mesh"); var material = type.GetField("mat");
        var matrices = type.GetField("matrices"); var bounds = type.GetField("bounds");
        foreach (var f in fields)
            foreach (var d in (System.Collections.IEnumerable)list.GetValue(f))
                batches.Add(new GrassBatch { material = (Material)material.GetValue(d), bounds = (Bounds)bounds.GetValue(d),
                    layer = f.gameObject.layer, triangles = MeshTriangles((Mesh)mesh.GetValue(d)) * ((Array)matrices.GetValue(d)).Length });
        return batches;
    }

    static long MeshTriangles(Mesh mesh)
    {
        long n = 0;
        for (int i = 0; i < mesh.subMeshCount; ++i)
        {
            var topology = mesh.GetTopology(i);
            long indices = mesh.GetIndexCount(i);  // works for meshes with Read/Write disabled
            if (topology == MeshTopology.Triangles) n += indices / 3;
            if (topology == MeshTopology.Quads) n += indices / 4 * 2;
        }
        return n;
    }

    static Snapshot Measure(Audit a, GameObject[] roots, string stage, List<GrassBatch> grass)
    {
        var s = new Snapshot { stage = stage };
        var materials = new HashSet<Material>();
        var textures = new HashSet<Texture>();
        var references = new List<Object>(roots);
        if (RenderSettings.skybox) { references.Add(RenderSettings.skybox); RegisterMaterial(a, RenderSettings.skybox); }
        if (RenderSettings.customReflectionTexture) textures.Add(RenderSettings.customReflectionTexture);
        foreach (var l in LightmapSettings.lightmaps ?? Array.Empty<LightmapData>())
        {
            if (l == null) continue;
            if (l.lightmapColor) textures.Add(l.lightmapColor);
            if (l.lightmapDir) textures.Add(l.lightmapDir);
            if (l.shadowMask) textures.Add(l.shadowMask);
        }
        foreach (var v in Components<Volume>(roots))
            s.volumes.Add(new VolumeRow { volume = NameOf(v.transform), enabled = v.isActiveAndEnabled, global = v.isGlobal,
                layer = v.gameObject.layer, weight = v.weight, profile = PathOf(v.sharedProfile), overrides = Overrides(v.sharedProfile) });
        var planes = new Dictionary<View, Plane[]>();
        foreach (var cam in Components<Camera>(roots))
        {
            var data = cam.GetComponent<UniversalAdditionalCameraData>(); // the GetUniversal... extension can add a component
            var v = new View { camera = NameOf(cam.transform), enabled = cam.isActiveAndEnabled, aspect = cam.aspect,
                cullingMask = cam.cullingMask, volumeMask = data ? data.volumeLayerMask.value : 1,
                postProcessing = data && data.renderPostProcessing, stackRole = data ? data.renderType.ToString() : "Base" };
            v.matchingVolumes = s.volumes.Where(x => x.enabled && x.weight > 0 && (v.volumeMask & (1 << x.layer)) != 0)
                .Select(x => x.volume).ToArray();
            if (v.enabled) { v.geometry = new Geometry(); planes[v] = GeometryUtility.CalculateFrustumPlanes(cam); }
            s.cameras.Add(v);
        }
        var costs = new Dictionary<Mesh, long>();
        var block = new MaterialPropertyBlock();
        foreach (var r in Components<Renderer>(roots))
        {
            s.allRenderers++;
            var shared = r.sharedMaterials;
            foreach (var m in shared) if (m) materials.Add(m);
            if (r.HasPropertyBlock())
            {
                r.GetPropertyBlock(block);
                foreach (var m in shared) BlockTextures(m, block, textures);
                for (int i = 0; i < shared.Length; ++i) { r.GetPropertyBlock(block, i); BlockTextures(shared[i], block, textures); }
            }
            var skin = r as SkinnedMeshRenderer;
            var mesh = skin ? skin.sharedMesh : (r is MeshRenderer ? r.GetComponent<MeshFilter>()?.sharedMesh : null);
            bool eligible = r.enabled && r.gameObject.activeInHierarchy && !r.forceRenderingOff && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly;
            if (skin)
            {
                var bones = skin.bones;
                s.skins.Add(new Skin { renderer = NameOf(r.transform), mesh = mesh ? mesh.name : "无", enabled = eligible,
                    boneSlots = bones.Length, assignedBones = bones.Count(b => b) });
            }
            if (!eligible || ((skin || r is MeshRenderer) && !mesh)) continue;
            long? triangles = null;
            if (mesh)
            {
                if (!costs.TryGetValue(mesh, out long n)) costs[mesh] = n = MeshTriangles(mesh);
                triangles = n;
            }
            string label = NameOf(r.transform) + (mesh ? " · " + mesh.name : "");
            s.eligible.Add(label, triangles, skin);
            foreach (var p in planes)
                if (InView(p.Key, p.Value, r.gameObject.layer, r.bounds)) p.Key.geometry.Add(label, triangles, skin);
        }
        if (grass != null)
            foreach (var b in grass)
            {
                if (b.material) materials.Add(b.material);
                s.eligible.grassBatches++; s.eligible.grassTriangles += b.triangles;
                foreach (var p in planes)
                    if (InView(p.Key, p.Value, b.layer, b.bounds))
                    { p.Key.geometry.grassBatches++; p.Key.geometry.grassTriangles += b.triangles; }
            }
        s.distinctMaterials = materials.Count;
        s.distinctShaders = materials.Where(m => m.shader).Select(m => m.shader).Distinct().Count();
        foreach (var m in materials)
        {
            RegisterMaterial(a, m);
            references.Add(m);
            foreach (int id in m.GetTexturePropertyNameIDs()) { var t = m.GetTexture(id); if (t) textures.Add(t); }
        }
        foreach (var t in EditorUtility.CollectDependencies(references.ToArray()).OfType<Texture>()) if (t) textures.Add(t);
        s.textures = SortedTextures(textures.Select(t => ReadTexture(a, t)));
        s.knownTextureBytes = s.textures.Where(t => !t.editorProxy).Sum(t => t.bytes ?? 0);
        s.proxyTextureBytes = s.textures.Where(t => t.editorProxy).Sum(t => t.bytes ?? 0);
        s.unknownTextures = s.textures.Count(t => !t.bytes.HasValue);
        foreach (var ps in Components<ParticleSystem>(roots)) { s.particleSystems++; s.maxParticles += ps.main.maxParticles; }
        int directionalCasters = 0, punctualCasters = 0;
        foreach (var group in Components<Light>(roots).GroupBy(l => new { l.type, l.shadows, l.lightmapBakeType }))
        {
            s.lights.Add(new LightGroup { type = group.Key.type.ToString(), shadows = group.Key.shadows.ToString(),
                bake = group.Key.lightmapBakeType.ToString(), count = group.Count(), enabled = group.Count(l => l.isActiveAndEnabled) });
            if (group.Key.shadows != LightShadows.None && group.Key.lightmapBakeType != LightmapBakeType.Baked)
            {
                var casters = group.Where(l => l.isActiveAndEnabled && l.shadowStrength > 0 && l.intensity > 0).ToList();
                s.realtimeShadowLights.AddRange(casters.Select(l => NameOf(l.transform)));
                if (group.Key.type == LightType.Directional) directionalCasters += casters.Count;
                if (group.Key.type == LightType.Point || group.Key.type == LightType.Spot) punctualCasters += casters.Count;
            }
        }
        var q = a.report.androidQuality.FirstOrDefault(x => x.androidDefault == true);
        if (q?.mainShadows != null && q.additionalShadows.HasValue)
            s.androidShadowLightUpperBound = (q.mainShadows == true && q.mainLightMode == "PerPixel" ? Math.Min(1, directionalCasters) : 0)
                + (q.additionalShadows == true && q.additionalLightMode == "PerPixel" ? punctualCasters : 0);
        return s;
    }

    static bool InView(View camera, Plane[] planes, int layer, Bounds bounds) =>
        (camera.cullingMask & (1 << layer)) != 0 && GeometryUtility.TestPlanesAABB(planes, bounds);

    static void BlockTextures(Material m, MaterialPropertyBlock block, HashSet<Texture> textures)
    {
        if (!m || block.isEmpty) return;
        foreach (int id in m.GetTexturePropertyNameIDs()) { var t = block.GetTexture(id); if (t) textures.Add(t); }
    }

    static void AddSnapshot(Audit a, SceneRow scene, Snapshot s)
    {
        scene.snapshots.Add(s);
        string name = scene.name + " · " + s.stage;
        foreach (var v in s.cameras.Where(v => v.enabled))
        {
            var g = v.geometry;
            string who = name + " / " + v.camera;
            long tris = g.trianglesWithGrass;
            if (tris > 0) a.Observe(Problem.Geometry, who, $"共 {tris:N0} 个三角形（网格 {g.totalTriangles:N0} + 草地 {g.grassTriangles:N0}）。最大网格 {g.largestMeshInstance} ({g.largestMeshTriangles:N0})。", tris, tris > TriangleLimit);
            if (g.renderers > 0) a.Observe(Problem.Submissions, who, $"视锥内 {g.renderers} 个 Renderer（合批前）。", g.renderers, g.renderers > RendererLimit);
            if (v.postProcessing) a.Observe(Problem.PostProcessing, who, $"后处理开启，Volume 层命中 {v.matchingVolumes.Length} 个场景 Volume。", 1 + v.matchingVolumes.Length);
        }
        if (s.knownTextureBytes > 0)
        {
            var t = s.textures.First(x => !x.editorProxy && x.bytes.HasValue);
            a.Observe(Problem.SceneTextures, name, $"已知 {Memory(s.knownTextureBytes)}。最大项 {t.asset} ({Memory(t.bytes)})。", s.knownTextureBytes, s.knownTextureBytes > TextureLimit);
        }
        int lights = s.realtimeShadowLights.Count;
        if (lights > 1)
        {
            string evidence = $"{lights} 盏灯配置了实时/混合投影（{Join(s.realtimeShadowLights)}），Android 默认管线上限 {Cell(s.androidShadowLightUpperBound)}。";
            if (s.androidShadowLightUpperBound <= 1)
                a.report.flags.Add(new Flag { subject = name, rule = "多灯投影配置（默认管线已限制）", evidence = evidence });
            else a.Observe(Problem.DynamicShadows, name, evidence, lights, true);
        }
        if (s.eligible.grassBatches > 0) a.Observe(Problem.Grass, name, $"整场草地 {s.grassBladeInstances:N0} 个草叶/芦苇/草坪实例，含花朵共 {s.eligible.grassBatches} 批。", s.eligible.grassTriangles);
        var skin = s.skins.Where(x => x.enabled).OrderByDescending(x => x.assignedBones).FirstOrDefault();
        if (skin != null) a.Observe(Problem.Skinning, name + " / " + skin.renderer, $"{skin.mesh} 绑定 {skin.assignedBones} 根骨骼。", skin.assignedBones);
        if (s.maxParticles > 0) a.Observe(Problem.Particles, name, $"{s.particleSystems} 个系统，配置容量合计 {s.maxParticles:N0}（包括休眠系统）。", s.maxParticles);
    }

    static List<Tex> SortedTextures(IEnumerable<Tex> items) => items.OrderByDescending(t => t.bytes ?? -1)
        .ThenBy(t => t.asset, StringComparer.Ordinal).ToList();

    static Tex ReadTexture(Audit a, Texture t)
    {
        string path = PathOf(t), label = AssetLabel(t);
        if (path.Length > 0 && a.textureCache.TryGetValue(label, out var cached)) return cached;
        var row = new Tex { asset = label };
        try
        {
            if (path.Length > 0 && AssetImporter.GetAtPath(path) is TextureImporter ti)
                ImportedTexture(row, t, ti);
            else
            {
                Shape(row, t);
                // Native .asset textures (including TMP atlases) store their format without a TextureImporter.
                var native = t is Texture2D && path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)
                    ? new SerializedObject(t).FindProperty("m_TextureFormat") : null;
                if (native != null)
                {
                    var format = (TextureFormat)native.intValue;
                    row.basis = "原生资产 · 序列化格式"; row.format = format.ToString();
                    FormatBytes(row, format, t.mipmapCount);
                }
                else
                {
                    row.editorProxy = path.Length > 0;
                    row.basis = row.editorProxy ? "嵌入/内置资源 · 编辑器格式代理" : "代码创建 · 当前构造格式";
                    row.format = t.graphicsFormat.ToString();
                    if (t is RenderTexture || t.graphicsFormat == GraphicsFormat.None)
                        row.note = "渲染目标或格式不可用，未估入。";
                    else row.bytes = MipBytes(row, t.mipmapCount,
                        (w, h, d) => GraphicsFormatUtility.ComputeMipmapSize(w, h, d, t.graphicsFormat));
                }
            }
        }
        catch (Exception ex) { row.note = "估算不可用 · " + ex.Message; }
        if (path.Length > 0) a.textureCache[label] = row;
        if (!row.editorProxy && Math.Max(row.width, row.height) > TextureEdgeLimit)
            a.Observe(Problem.OversizeTexture, label, $"{row.width}×{row.height} · {row.basis}", Math.Max(row.width, row.height), true);
        return row;
    }

    static void Shape(Tex row, Texture t)
    {
        row.width = t.width; row.height = t.height;
        if (t is Texture3D volume) row.depth = volume.depth;
        if (t is Texture2DArray array) row.layers = array.depth;
        if (t is Cubemap) row.layers = 6;
        if (t is CubemapArray cubes) row.layers = 6 * cubes.cubemapCount;
    }

    static void ImportedTexture(Tex row, Texture t, TextureImporter ti)
    {
        var platform = ti.GetPlatformTextureSettings(Android);
        var settings = platform.overridden ? platform : ti.GetDefaultPlatformTextureSettings();
        row.basis = platform.overridden ? "Android 覆盖" : "Android 继承默认";
        row.androidMaxSize = settings.maxTextureSize;
        if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android)
            Shape(row, t); // the imported dimensions already include NPOT, faces, slices and target limits
        else
        {
            ti.GetSourceTextureWidthAndHeight(out int w, out int h);
            if (w <= 0 || h <= 0) { row.note = "未取得源尺寸。"; return; }
            switch (ti.textureShape)
            {
                case TextureImporterShape.TextureCube:
                    int edge;
                    if (w == 6 * h) edge = h;
                    else if (h == 6 * w) edge = w;
                    else if (w * 3 == h * 4) edge = w / 4;
                    else if (h * 3 == w * 4) edge = h / 4;
                    else { row.note = "环境投影无法从源图确定面尺寸，在 Android 导入目标下可读取。"; return; }
                    w = h = edge; row.layers = 6; break;
                case TextureImporterShape.Texture2DArray:
                case TextureImporterShape.Texture3D:
                    var ts = new TextureImporterSettings(); ti.ReadTextureSettings(ts);
                    int cols = Math.Max(1, ts.flipbookColumns), rows = Math.Max(1, ts.flipbookRows);
                    w /= cols; h /= rows;
                    if (ti.textureShape == TextureImporterShape.Texture3D) row.depth = cols * rows;
                    else row.layers = cols * rows;
                    break;
            }
            w = Npot(w, ti.npotScale); h = Npot(h, ti.npotScale);
            double scale = Math.Min(1.0, settings.maxTextureSize / (double)Math.Max(w, h));
            row.width = Math.Max(1, (int)Math.Round(w * scale, MidpointRounding.AwayFromZero));
            row.height = Math.Max(1, (int)Math.Round(h * scale, MidpointRounding.AwayFromZero));
        }
        var format = settings.format;
        if ((int)format < 0) format = ti.GetAutomaticFormat(Android);
        row.format = format.ToString();
        if ((int)format < 0) { row.note = "Unity 未解析 Android 自动格式。检查 Android Build Support。"; return; }
        // TextureImporterFormat and TextureFormat share native IDs. Crunch is a disk encoding.
        var gpu = (TextureFormat)format;
        if ((gpu == TextureFormat.ETC_RGB4 || gpu == TextureFormat.ETC_RGB4Crunched) && settings.allowsAlphaSplitting && ti.textureType == TextureImporterType.Sprite)
            row.note = "打包时若另建 Alpha 图集，其占用需在构建后核对。";
        FormatBytes(row, gpu, ti.mipmapEnabled ? int.MaxValue : 1);
    }

    static void FormatBytes(Tex row, TextureFormat gpu, int levels)
    {
        switch (gpu)
        {
            case TextureFormat.DXT1Crunched: gpu = TextureFormat.DXT1; break;
            case TextureFormat.DXT5Crunched: gpu = TextureFormat.DXT5; break;
            case TextureFormat.ETC_RGB4Crunched: gpu = TextureFormat.ETC_RGB4; break;
            case TextureFormat.ETC2_RGBA8Crunched: gpu = TextureFormat.ETC2_RGBA8; break;
        }
        if (!Enum.IsDefined(typeof(TextureFormat), gpu)) { row.note = "没有可核实的 GPU 格式映射。"; return; }
        row.bytes = MipBytes(row, levels, (w, h, d) => GraphicsFormatUtility.ComputeMipmapSize(w, h, d, gpu));
    }

    static int Npot(int size, TextureImporterNPOTScale mode)
    {
        if (mode == TextureImporterNPOTScale.None) return size;
        if (mode == TextureImporterNPOTScale.ToNearest) return Mathf.ClosestPowerOfTwo(size);
        int up = Mathf.NextPowerOfTwo(size);
        if (mode == TextureImporterNPOTScale.ToLarger) return up;
        if (mode == TextureImporterNPOTScale.ToSmaller && up != size) return Math.Max(1, up / 2);
        return size;
    }

    static long MipBytes(Tex t, int levels, Func<int, int, int, long> levelSize)
    {
        int w = t.width, h = t.height, d = t.depth;
        if (Math.Min(w, Math.Min(h, d)) <= 0 || levels < 1 || t.layers < 1)
            throw new InvalidDataException("尺寸或 mip 层数无效。");
        long total = 0;
        for (int i = 0; i < levels; i++)
        {
            long bytes = levelSize(w, h, d);
            if (bytes <= 0) throw new InvalidDataException("格式块大小不可用。");
            total = checked(total + bytes * t.layers); t.mipLevels = i + 1;
            if (w == 1 && h == 1 && d == 1) break;
            w = Math.Max(1, w / 2); h = Math.Max(1, h / 2); d = Math.Max(1, d / 2);
        }
        return total;
    }

    static ShaderRow RegisterShader(Audit a, Shader shader)
    {
        string path = PathOf(shader), key = path + "/" + shader.name;
        if (!a.shaderBook.TryGetValue(key, out var s))
        {
            s = new ShaderRow { shader = shader.name, path = path, declaredKeywords = shader.keywordSpace.keywords
                .Select(k => k.name).OrderBy(k => k, StringComparer.Ordinal).ToArray() };
            a.shaderBook.Add(key, s);
        }
        return s;
    }

    static void RegisterMaterial(Audit a, Material m)
    {
        if (!m.shader) return;
        var keys = m.enabledKeywords.Select(k => k.name).OrderBy(k => k, StringComparer.Ordinal);
        var set = string.Join(" ", keys);
        RegisterShader(a, m.shader).materialKeywordSets.Add(set.Length == 0 ? "（无关键字）" : set);
    }

    static void ReadProjectAssets(Audit a)
    {
        var folders = new[] { "Assets" };
        // Include model subassets and font atlases as well as standalone imports.
        var paths = new[] { "Texture", "Material", "Shader", "Mesh", "TMP_FontAsset" }
            .SelectMany(type => AssetDatabase.FindAssets("t:" + type, folders)).Distinct()
            .Select(AssetDatabase.GUIDToAssetPath).Where(p => !p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p, StringComparer.Ordinal).ToArray();
        int read = 0;
        foreach (var path in paths)
        {
            Inspect(a, path, () =>
            {
                foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (obj is Texture t && t) ReadTexture(a, t);
                    else if (obj is Shader shader && shader) RegisterShader(a, shader);
                    else if (obj is Material m && m) RegisterMaterial(a, m);
                }
            });
            if (++read % 64 == 0) EditorUtility.UnloadUnusedAssetsImmediate();
        }
    }

    static void ReadAudio(Audit a)
    {
        var paths = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.IndexOf("/Resources/Audio/", StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(p => p, StringComparer.Ordinal);
        foreach (string path in paths)
            Inspect(a, path, () =>
            {
                var ai = AssetImporter.GetAtPath(path) as AudioImporter;
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (!ai || !clip) throw new InvalidDataException("无法读取 AudioImporter / AudioClip。");
                bool over = ai.ContainsSampleSettingsOverride(BuildTargetGroup.Android);
                var s = over ? ai.GetOverrideSampleSettings(BuildTargetGroup.Android) : ai.defaultSampleSettings;
                int rate = s.sampleRateSetting == AudioSampleRateSetting.OverrideSampleRate ? (int)s.sampleRateOverride : clip.frequency;
                var row = new AudioRow { asset = path, settings = over ? "Android 覆盖" : "继承默认",
                    loadType = s.loadType.ToString(), compression = s.compressionFormat.ToString(), sampleRateMode = s.sampleRateSetting.ToString(),
                    estimatedHz = rate, channels = ai.forceToMono ? 1 : clip.channels };
                if (clip.frequency > 0 && clip.samples > 0 && rate > 0 && row.channels > 0)
                    row.pcm16Bytes = (long)Math.Round((double)clip.samples * rate / clip.frequency) * row.channels * 2;
                a.report.audio.Add(row);
                if (row.pcm16Bytes > AudioLimit && (s.compressionFormat == AudioCompressionFormat.PCM || s.loadType == AudioClipLoadType.DecompressOnLoad))
                    a.Observe(Problem.Audio, path, $"{row.compression} / {row.loadType}，PCM16 等价值 {Memory(row.pcm16Bytes)}。",
                        row.pcm16Bytes.Value, s.compressionFormat == AudioCompressionFormat.PCM);
            });
    }

    static string F(float? n) => n.HasValue ? n.Value.ToString("0.###", Inv) : "—";
    static string Memory(long? n)
    {
        if (!n.HasValue) return "未知";
        if (n < 1024) return n + " B";
        if (n < MiB) return (n.Value / 1024.0).ToString("0.##", Inv) + " KiB";
        return (n.Value / (double)MiB).ToString("0.##", Inv) + " MiB";
    }
    static string Cell(object v)
    {
        if (v == null) return "—";
        if (v is bool b) return b ? "开" : "关";
        return Convert.ToString(v, Inv).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
            .Replace("|", "\\|").Replace("\r", "").Replace("\n", " ");
    }
    static void Para(StringBuilder b, string line) => b.AppendLine(line).AppendLine();
    static object[] Row(params object[] values) => values;
    static void Table<T>(StringBuilder b, string header, IEnumerable<T> rows, Func<T, object[]> cells)
    {
        bool started = false;
        foreach (var item in rows)
        {
            if (!started)
            {
                b.AppendLine("| " + header + " |");
                b.AppendLine("| " + string.Join(" | ", header.Split('|').Select(_ => "---")) + " |");
                started = true;
            }
            b.AppendLine("| " + string.Join(" | ", cells(item).Select(Cell)) + " |");
        }
        if (!started) b.AppendLine("无。");
        b.AppendLine();
    }
    static string Join(IEnumerable<string> items) => string.Join("、", items);
    static void TextureTable(StringBuilder b, IEnumerable<Tex> textures) =>
        Table(b, "资产 | 估算占用 | 尺寸（宽×高×深 / 层或面） | Android 上限 | 格式 | mip 层 | 依据", textures,
            t => Row(t.asset, Memory(t.bytes), t.width > 0 ? $"{t.width}×{t.height}×{t.depth} / {t.layers}" : "未知",
                t.androidMaxSize, t.format, t.mipLevels > 0 ? (int?)t.mipLevels : null, t.basis + (t.note == null ? "" : " · " + t.note)));

    static string Markdown(Report r)
    {
        var b = new StringBuilder();
        Para(b, "# Android 移动性能静态报告");
        Para(b, $"{r.generatedUtc} · Unity {r.unity} · 编辑器导入目标 {r.editorTarget} · Android 纹理目标 {r.androidTextureSubtarget}");
        Para(b, r.scope);
        if (r.errors.Count > 0)
        {
            Para(b, "**部分数据未取得**");
            foreach (var error in r.errors) b.AppendLine("- " + Cell(error));
            b.AppendLine();
        }
        Para(b, "## 中端手机排查线");
        Para(b, r.thresholds);
        Para(b, $"本次触发 {r.flags.Count} 条。场景标记注明采样阶段，每台启用相机独立判断视角预算。");
        Table(b, "范围 | 排查项 | 证据", r.flags, f => Row(f.subject, f.rule, f.evidence));
        Para(b, "## Android 使用的 URP");
        Para(b, "从 Android 可用品质档读取管线覆盖，未指定管线的档位使用 Graphics 默认资源。这里列出项目品质设置。自定义 Build Profile 和游戏中切档可能改变最终选择。后处理由 Renderer Data、相机开关及 Volume 共同决定。");
        Table(b, "品质档 | Android 默认 | 来源 | 资源 | Render Scale | MSAA | HDR | SRP Batcher | 阴影距离 m | 级联 | 主光阴影 / 图边长 | 附加光阴影 / 图边长",
            r.androidQuality, q => Row(q.quality, q.androidDefault.HasValue ? (q.androidDefault.Value ? "是" : "否") : "未知",
                q.source, q.asset, F(q.renderScale), q.msaa, q.hdr, q.srpBatcher, F(q.shadowDistance), q.cascades,
                Cell(q.mainShadows) + " / " + Cell(q.mainShadowAtlas), Cell(q.additionalShadows) + " / " + Cell(q.additionalShadowAtlas)));
        foreach (var q in r.androidQuality)
        {
            Para(b, $"**{q.quality}**　{string.Join("。", q.renderers)}");
            Para(b, "品质档 Volume　" + q.defaultVolume);
        }
        Para(b, "## 游戏场景");
        Para(b, r.viewMethod);
        Para(b, "场景快照只运行 Unity 自带的编辑模式回调及标题中明确列出的游戏方法。草地另按游戏生成的实例批次和包围盒估算。与 Renderer 网格合计后判断每个视角的三角形预算。草地实例数指草叶、芦苇和草坪，草地批次与三角形另含花朵。");
        Para(b, r.textureMethod);
        foreach (var scene in r.scenes)
        {
            Para(b, "### " + scene.name);
            Para(b, (string.IsNullOrEmpty(scene.path) ? "" : scene.path + " · ") + scene.coverage);
            foreach (var s in scene.snapshots) WriteSnapshot(b, s);
        }
        Para(b, "## 项目纹理 · Android 估算前 30");
        Para(b, $"扫描 Assets 下的独立及嵌入纹理，共 {r.projectTextureCount} 项。按可核实的单项 GPU 估算降序排列，项目库存包含未随游戏加载的资产。");
        TextureTable(b, r.top30Textures);
        if (r.otherTextureEstimates.Count > 0)
        {
            Para(b, "<details><summary>只有编辑器代理值或缺少估算的项目纹理</summary>");
            TextureTable(b, r.otherTextureEstimates); Para(b, "</details>");
        }
        Para(b, "## 着色器与关键字");
        Para(b, "覆盖 Assets 的 Shader（含 Shader Graph），以及场景和项目材质引用的包内/内置 Shader。表中展示前 12 个声明关键字和前 3 种已观察到的材质关键字组合，完整列表见 JSON。Android 最终变体数取决于 Pass、图形 API、运行时关键字和构建剔除。");
        Table(b, "Shader | 资产 | 声明数 | 声明示例 | 材质组合数 | 组合示例", r.shaders,
            s => Row(s.shader, s.path, s.declaredKeywords.Length, Join(s.declaredKeywords.Take(12)),
                s.materialKeywordSets.Count, string.Join(" / ", s.materialKeywordSets.Take(3))));
        Para(b, "## Resources/Audio");
        Para(b, "按 Android 覆盖优先读取。PCM16 等价值按时长 × 采样率 × 声道 × 2 字节估算。保留/优化采样率时取当前已导入剪辑的采样率。PCM 编码超过 1 MiB 触发排查线，压缩编码的 DecompressOnLoad 单列为内存风险。");
        Table(b, "剪辑 | 设置来源 | 加载方式 | 压缩 | 采样率模式 | 估算 Hz | 声道 | PCM16 等价值", r.audio,
            x => Row(x.asset, x.settings, x.loadType, x.compression, x.sampleRateMode, x.estimatedHz, x.channels, Memory(x.pcm16Bytes)));
        Para(b, "## 首次真机验证");
        Para(b, r.deviceOnly);
        Para(b, "## 优先排查的 10 项与建议改动");
        Para(b, "先列超出排查线的项目，再列有静态线索的项目，最后补充待验证假设。同类保留证据最强的场景或资产。改动均未执行。");
        for (int i = 0; i < r.priorities.Count; ++i)
        {
            var risk = r.priorities[i];
            b.AppendLine($"{i + 1}. **{risk.problem}**（{risk.status}）{Cell(risk.evidence)} {risk.change}");
        }
        return b.ToString();
    }

    static void WriteSnapshot(StringBuilder b, Snapshot s)
    {
        Para(b, "#### " + s.stage);
        var g = s.eligible;
        Para(b, $"Renderer 组件 **{s.allRenderers}**（含停用），可绘制候选 **{g.renderers}**。Renderer 与已生成草地共用到 **{s.distinctMaterials}** 种材质、**{s.distinctShaders}** 种 Shader。全场候选普通网格 **{g.meshTriangles:N0}**、蒙皮 **{g.skinnedTriangles:N0}** 个三角形，另有 {g.withoutCountableMesh} 个无法静态计面的 Renderer。");
        Para(b, $"粒子系统 **{s.particleSystems}** 个，Main.maxParticles 合计 **{s.maxParticles:N0}**。启用的实时/混合投影灯 **{s.realtimeShadowLights.Count}** 盏，Android 默认管线最多允许 **{Cell(s.androidShadowLightUpperBound)}** 盏参与投影。SkinnedMeshRenderer **{s.skins.Count}** 个。");
        if (s.grassFieldsBuilt > 0)
            Para(b, $"GrassField.Build 生成 {s.grassBladeInstances:N0} 个草叶类实例。全部草地 {g.grassBatches} 批、{g.grassTriangles:N0} 个三角形。");
        Para(b, $"**相机与视角估算**（{s.cameras.Count} 台。停用相机的视角留空）");
        Table(b, "相机 | 启用 | 类型 | 宽高比 | Renderer | 普通三角形 | 蒙皮三角形 | 网格合计 | 另计草地批 / 三角形 | 后处理 | Volume 层遮罩 | 匹配的场景 Volume",
            s.cameras, v => Row(v.camera, v.enabled, v.stackRole, F(v.aspect), v.geometry?.renderers,
                v.geometry?.meshTriangles, v.geometry?.skinnedTriangles, v.geometry?.totalTriangles,
                v.geometry == null ? null : $"{v.geometry.grassBatches} / {v.geometry.grassTriangles}", v.postProcessing,
                $"0x{v.volumeMask:X8}", Join(v.matchingVolumes)));
        Para(b, "**灯光**");
        Table(b, "类型 | 阴影模式 | 烘焙模式 | 全部 | 启用", s.lights, l => Row(l.type, l.shadows, l.bake, l.count, l.enabled));
        Para(b, "**场景 Volume**（列出配置的覆盖项。局部 Volume 的实际混合取决于相机位置和权重）");
        Table(b, "对象 | 启用 | 范围 | 层 | 权重 | Profile | 组件与覆盖参数数", s.volumes,
            v => Row(v.volume, v.enabled, v.global ? "全局" : "局部", v.layer, F(v.weight), v.profile, Join(v.overrides)));
        if (s.skins.Count > 0)
        {
            Para(b, "**蒙皮与骨骼**");
            Table(b, "对象 | 网格 | 可绘制 | 骨骼槽 | 已绑定", s.skins, x => Row(x.renderer, x.mesh, x.enabled, x.boneSlots, x.assignedBones));
        }
        Para(b, $"**引用纹理**　{s.textures.Count} 项，已知小计 **{Memory(s.knownTextureBytes)}**，另有编辑器代理估算 {Memory(s.proxyTextureBytes)}，无法估算 {s.unknownTextures} 项。");
        if (s.textures.Count > 0)
        {
            Para(b, "<details><summary>展开本快照逐项纹理估算</summary>");
            TextureTable(b, s.textures); Para(b, "</details>");
        }
    }
}
