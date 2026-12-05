using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    // Both marks use the same unit mesh, material and opaque-scene depth test.
    public class ExpeditionRing : MonoBehaviour
    {
        const int Sectors = 32; // 建议：32 段，64 个三角面。
        public const float GroundLift = .10f; // 建议：地面上方 10 厘米，跨过岛面缓坡
        static Mesh mesh;
        static Material ink;
        static MaterialPropertyBlock block;
        static readonly int Style = Shader.PropertyToID("_RingStyle");
        MeshRenderer view;
        bool mist;
        float shownOpacity = -1, shownElapsed;

        public static ExpeditionRing Create(Transform parent, string label, Vector3 at, float radius, bool mist)
        {
            var go = new GameObject(label); go.transform.SetParent(parent, false);
            go.transform.position = at; go.transform.localScale = Vector3.one * radius;
            var mark = go.AddComponent<ExpeditionRing>(); mark.mist = mist;
            if (!mesh)
            {
                var vertices = new Vector3[(Sectors + 1) * 2]; var uv = new Vector2[vertices.Length];
                var indices = new int[Sectors * 6];
                for (int i = 0; i <= Sectors; i++)
                {
                    float turn = (float)i / Sectors, a = turn * Mathf.PI * 2;
                    var v = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); int j = i * 2;
                    vertices[j] = v * .92f; vertices[j + 1] = v; // 建议：警戒带占半径外侧 8%
                    uv[j] = new Vector2(0, turn); uv[j + 1] = new Vector2(1, turn);
                    if (i == Sectors) break;
                    int t = i * 6;
                    indices[t] = j; indices[t + 1] = j + 2; indices[t + 2] = j + 1;
                    indices[t + 3] = j + 1; indices[t + 4] = j + 2; indices[t + 5] = j + 3;
                }
                mesh = new Mesh { name = "expedition unit ring", vertices = vertices, uv = uv, triangles = indices };
                mesh.UploadMeshData(true);
            }
            if (!ink) ink = new Material(Resources.Load<Shader>("Shaders/ExpeditionRing")) { enableInstancing = true };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            mark.view = go.AddComponent<MeshRenderer>(); mark.view.sharedMaterial = ink;
            mark.view.shadowCastingMode = ShadowCastingMode.Off; mark.view.receiveShadows = false;
            mark.view.lightProbeUsage = LightProbeUsage.Off; mark.view.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mark.Show(mist ? 1 : 0);
            return mark;
        }

        public void Show(float opacity, float elapsed = 0)
        {
            if (shownOpacity == opacity && shownElapsed == elapsed) return;
            shownOpacity = opacity; shownElapsed = elapsed;
            view.enabled = opacity > 0;
            if (!view.enabled) return;
            block ??= new MaterialPropertyBlock();
            block.SetVector(Style, new Vector4(opacity, elapsed, mist ? 1 : 0, 0));
            view.SetPropertyBlock(block);
        }
    }
}
