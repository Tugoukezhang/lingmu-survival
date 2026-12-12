// 12-12 (QT, precision round): Only soften the distant skyline. No depth texture, history or blur on the near pier.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Lingmu.World
{
    public class TiltShiftFeature : ScriptableRendererFeature
    {
        public Shader shader;
        // 12-12 (QT, precision round): Share the startup decision and cap the radius at 1080 lines. 建议
        [Range(0, 1.5f)] public float radius = 1.2f;
        public static bool Allowed => DeviceTier.Current != DeviceTier.Level.Low;
        public static bool Off;   // a cut-in or a test can switch it off

        // 12-12 (QT, precision round): The shader fixes the top band so serialized data cannot blur the bottom.
        static readonly int Radius = Shader.PropertyToID("_TiltShiftRadius");
        Material material;
        Pass pass;

        public override void Create()
        {
            if (shader) material = CoreUtils.CreateEngineMaterial(shader);
            pass = new Pass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            // 12-12 (QT, precision round): Skip before requesting an intermediate target, including UI and pet previews.
            if (!material || !Allowed || Off || radius <= 0) return;
            var data = renderingData.cameraData;
            if (data.cameraType != CameraType.Game || !data.camera || data.camera.orthographic ||
                !data.postProcessEnabled || !data.resolveFinalTarget || data.renderType != CameraRenderType.Base) return;
            material.SetFloat(Radius, radius);
            pass.material = material;
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(material);

        class Pass : ScriptableRenderPass
        {
            public Material material;
            public Pass() { requiresIntermediateTexture = true; }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var res = frame.Get<UniversalResourceData>();
                if (res.isActiveTargetBackBuffer || !material) return;
                var source = res.activeColorTexture;
                var desc = graph.GetTextureDesc(source);
                desc.name = "_TiltShiftColor"; desc.clearBuffer = false;
                // 12-12 (QT, precision round): This blit samples resolved colour. Avoid storing identical MSAA samples again.
                desc.msaaSamples = MSAASamples.None;
                desc.bindTextureMS = false;
                var target = graph.CreateTexture(desc);
                graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, target, material, 0), "Tilt shift");
                res.cameraColor = target;
            }
        }
    }
}
