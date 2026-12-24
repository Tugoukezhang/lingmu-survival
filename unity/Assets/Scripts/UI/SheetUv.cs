// 12-24 (Claude): the place of a corner inside its own rectangle, 0..1, in the second texture channel. A shader that lays one picture over a whole page needs it:
// the pixel position is upside down on some targets and scaled on others. 建议
using UnityEngine;
using UnityEngine.UI;

namespace Lingmu.UI
{
    [RequireComponent(typeof(Graphic))]
    public class SheetUv : BaseMeshEffect
    {
        public Rect part = new Rect(0, 0, 1, 1);        // which part of the picture lies on the rectangle
        protected override void OnEnable() { base.OnEnable(); Ask(); }
        protected override void OnTransformParentChanged() { base.OnTransformParentChanged(); Ask(); }
        void Ask() { if (graphic && graphic.canvas) graphic.canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1; }
        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            var r = graphic.rectTransform.rect; var v = default(UIVertex);
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                v.uv1 = new Vector4(part.x + part.width * Mathf.InverseLerp(r.xMin, r.xMax, v.position.x), part.y + part.height * Mathf.InverseLerp(r.yMin, r.yMax, v.position.y));
                vh.SetUIVertex(v, i);
            }
        }
    }
}
