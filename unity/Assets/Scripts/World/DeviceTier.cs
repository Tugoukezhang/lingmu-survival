// 12-12 (QT, precision round): Choose once before any scene creates its cameras or emitters.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
// 12-13 (QX, battle 2.0): Apply the main lens policy before the first rendered frame of each scene.
using UnityEngine.SceneManagement;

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

        // 12-13 (QX, battle 2.0): Leave Editor assets alone and let the player choose the HDR/MSAA targets once. 建议
        static bool Phone => Application.isMobilePlatform && !Application.isEditor;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            Current = Phone ? Choose(SystemInfo.systemMemorySize, SystemInfo.graphicsDeviceName,
                SystemInfo.graphicsMemorySize, SystemInfo.graphicsShaderLevel) : Level.High;
            SceneManager.sceneLoaded -= ApplyCamera;
            SceneManager.sceneLoaded += ApplyCamera;
            // 12-13 (QX, battle 2.0): Reapply the tier when saved preferences or the settings panel select a different pipeline.
            QualitySettings.activeQualityLevelChanged -= ApplyPipeline;
            QualitySettings.activeQualityLevelChanged += ApplyPipeline;
            ApplyPipeline(0, QualitySettings.GetQualityLevel());

            // 12-13 (QX, battle 2.0): Suppress the generated scenes' low-threshold bloom, including between battles. 建议
            var limits = new GameObject("Scene post limits").AddComponent<Volume>();
            Object.DontDestroyOnLoad(limits.gameObject);
            limits.isGlobal = true; limits.priority = 10;
            limits.profile.Add<Bloom>().intensity.Override(0);
            limits.profile.Add<DepthOfField>().mode.Override(DepthOfFieldMode.Off);
        }

        // 12-13 (QX, battle 2.0): Keep native resolution and the low-tier budget across quality changes without mutating shared Editor assets. 建议
        static void ApplyPipeline(int previous, int current)
        {
            // 12-13 (QX, battle 2.0): Read the selected asset even during a quality change. Native mobile avoids the two FSR setup passes. 建议
            if (!Phone || !((QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline) is UniversalRenderPipelineAsset rp)) return;
            rp.upscalingFilter = UpscalingFilterSelection.Auto;
            rp.supportsHDR = Current != Level.Low;
            rp.hdrColorBufferPrecision = HDRColorBufferPrecision._32Bits;
            rp.msaaSampleCount = Current == Level.High ? 4 : Current == Level.Mid ? 2 : 1;
            rp.renderScale = 1;
            rp.mainLightShadowmapResolution = Current == Level.Low ? 512 : 2048;
            if (Current == Level.Low) rp.shadowDistance = 18;
            // 12-13 (QX, battle 2.0): The fallback depends on the selected renderer and its opaque texture setting.
            var cam = Camera.main;
            if (cam) ApplyCamera(cam.gameObject.scene, LoadSceneMode.Single);
        }

        // 12-13 (QX, battle 2.0): Only a live HDR impact can enable the extra pass. URP's soft knee starts at half the linear threshold. 建议
        internal static Volume CoreBloom(Transform arena)
        {
            if (Current == Level.Low) return null;
            var glow = arena.gameObject.AddComponent<Volume>();
            glow.isGlobal = true; glow.priority = 11; glow.weight = 0;
            var bloom = glow.profile.Add<Bloom>();
            bloom.threshold.Override(2.65f);
            bloom.intensity.Override(.21f);
            bloom.scatter.Override(.34f);
            bloom.clamp.Override(18);
            bloom.highQualityFiltering.Override(false);
            bloom.filter.Override(BloomFilterMode.Dual);
            bloom.downscale.Override(BloomDownscaleMode.Quarter);
            bloom.maxIterations.Override(3);
            return glow;
        }

        // 12-13 (QX, battle 2.0): Ask once per scene or quality switch. Use the mobile HDR format and its half-float fallback. 建议
        static bool CanResolve(Camera cam)
        {
            if ((QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline) is UniversalRenderPipelineAsset rp &&
                rp.supportsCameraOpaqueTexture && !SystemInfo.supportsStoreAndResolveAction) return false;
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float)
                ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.ARGBHalf;
            var target = new RenderTextureDescriptor(Mathf.Max(1, cam.pixelWidth), Mathf.Max(1, cam.pixelHeight), format, 24)
                { msaaSamples = Current == Level.High ? 4 : 2 };
            return SystemInfo.GetRenderTextureSupportedMSAASampleCount(target) > 1;
        }

        // 12-13 (QX, battle 2.0): The battle borrows the main camera. Overlay text resolves afterwards. Skip portrait and minimap targets.
        static void ApplyCamera(Scene scene, LoadSceneMode mode)
        {
            var cam = Camera.main;
            if (!cam || cam.gameObject.scene != scene || cam.targetTexture) return;
            var data = cam.GetUniversalAdditionalCameraData();
            cam.allowHDR = Current != Level.Low;
            // 12-13 (QX, battle 2.0): Use a single filter on fur and grass. Reserve FXAA for an unsupported mobile MSAA target.
            bool phoneAA = Phone && Current != Level.Low;
            cam.allowMSAA = phoneAA && CanResolve(cam);
            data.renderPostProcessing = true;
            data.antialiasing = !Phone ? AntialiasingMode.SubpixelMorphologicalAntiAliasing :
                phoneAA && !cam.allowMSAA ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.None;
            data.antialiasingQuality = AntialiasingQuality.High;
            var sun = RenderSettings.sun;
            if (Phone && sun && sun.shadows == LightShadows.Soft)
                sun.GetUniversalAdditionalLightData().softShadowQuality =
                    Current == Level.High ? SoftShadowQuality.Medium : SoftShadowQuality.Low;
        }
    }
}
