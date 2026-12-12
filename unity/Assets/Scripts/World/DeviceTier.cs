// 12-12 (QT, precision round): Choose once before any scene creates its cameras or emitters.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Lingmu.World
{
    public static class DeviceTier
    {
        public enum Level { Low, Mid, High }
        public static Level Current { get; private set; } = Level.High;
        public static bool ReduceParticles => Current == Level.Low;

        // 12-12 (QT, precision round): Shared GPU memory can be unknown. Only promote a known fast family with headroom. 建议
        static Level Choose(int ram, string gpu, int graphicsMemory, int shaderLevel)
        {
            gpu = (gpu ?? "").ToLowerInvariant().Replace("(tm)", "").Replace(" ", "");
            if ((ram > 0 && ram < 4608) || (graphicsMemory > 0 && graphicsMemory < 512) || shaderLevel < 45 ||
                gpu.Contains("adreno5") || gpu.Contains("adreno610") || gpu.Contains("adreno612") ||
                gpu.Contains("mali-t") || gpu.Contains("mali-g31") || gpu.Contains("mali-g51") ||
                gpu.Contains("mali-g52") || gpu.Contains("powervrroguege"))
                return Level.Low;
            if (ram >= 7000 && graphicsMemory >= 1536 &&
                (gpu.Contains("adreno730") || gpu.Contains("adreno740") || gpu.Contains("adreno750") ||
                 gpu.Contains("adreno8") || gpu.Contains("immortalis") || gpu.Contains("applea") || gpu.Contains("applem")))
                return Level.High;
            return Level.Mid;
        }

        // 12-12 (QT, precision round): Only change the player copy of the mobile pipeline. Keep one shadow cascade on all phones. 建议
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            if (Application.isEditor || !Application.isMobilePlatform) return;
            Current = Choose(SystemInfo.systemMemorySize, SystemInfo.graphicsDeviceName,
                SystemInfo.graphicsMemorySize, SystemInfo.graphicsShaderLevel);
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset rp)
            {
                if (Current == Level.Low)
                {
                    rp.mainLightShadowmapResolution = 512;
                    rp.shadowDistance = 18;
                    rp.msaaSampleCount = 1;
                }
                else if (Current == Level.High) rp.mainLightShadowmapResolution = 2048;
            }

            // 12-12 (QT, precision round): Override scene bloom and TitleStage's runtime DOF without editing shared profiles. 建议
            var limits = new GameObject("Mobile post limits").AddComponent<Volume>();
            Object.DontDestroyOnLoad(limits.gameObject);
            limits.isGlobal = true; limits.priority = 1;
            limits.profile.Add<Bloom>().intensity.Override(0);
            limits.profile.Add<DepthOfField>().mode.Override(DepthOfFieldMode.Off);
        }
    }
}
