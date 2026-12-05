// 12-06 (QB-2, the last of the 星布谷地 list, docs/参考资料/星布谷地_画面参考.md #5): a tilt-shift "miniature" look.
// The top and bottom of the screen go a little soft and the island in the middle stays sharp, so the world reads like
// a toy diorama. Screen position only (phones have no depth texture), one 12-tap pass before post-processing, skipped
// where it is fully sharp. Phones get it only when they have plenty of memory (a proxy for a strong GPU).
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
        [Range(0, 1)] public float focus = .44f;       // 建议: centre of the sharp band, 0 = bottom of the screen, 1 = top
        [Range(0, .5f)] public float sharp = .20f;     // 建议: half-height of the band that stays fully sharp
        [Range(.05f, .6f)] public float falloff = .32f;
        [Range(0, 6)] public float radius = 2.4f;      // 建议: blur radius at the screen edge, in pixels at 1080 lines

        public static bool Allowed = !Application.isMobilePlatform || SystemInfo.systemMemorySize >= 7000;   // 建议
        public static bool Off;   // a cut-in or a test can switch it off

        static readonly int Params = Shader.PropertyToID("_TiltShift");
        Material material;
        Pass pass;

        public override void Create()
        {
            if (shader) material = CoreUtils.CreateEngineMaterial(shader);
            pass = new Pass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!material || !Allowed || Off || radius <= 0) return;
            var cam = renderingData.cameraData.camera;
            if (renderingData.cameraData.cameraType != CameraType.Game || !cam || cam.orthographic) return;
            material.SetVector(Params, new Vector4(focus, sharp, falloff, radius));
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
                var target = graph.CreateTexture(desc);
                graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, target, material, 0), "Tilt shift");
                res.cameraColor = target;
            }
        }
    }
}
