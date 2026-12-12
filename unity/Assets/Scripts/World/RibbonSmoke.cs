// 12-12 (QT, precision round): Batch the island's smoke or the cottage's steam. Only anchor changes require a mesh upload.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    [DisallowMultipleComponent]
    internal sealed class RibbonSmoke : MonoBehaviour
    {
        // 12-12 (QT, precision round): One strip per mouth, twelve spans, two front-facing triangles per span. 建议
        const int Spans = 12;
        readonly List<Vector4> sources = new();
        readonly List<Vector3> vertices = new();
        readonly List<Vector4> uv = new();
        readonly List<int> indices = new();
        Mesh mesh;
        MeshRenderer view;
        Material paint;
        int count;
        // 12-12 (QT, precision round): Keep indoor air still even when only the travelling teapot remains.
        bool changed, indoor, refreshTea;
        Transform mug;

        // 12-12 (QT, precision round): Use world coordinates and the painted puff cell, sharing the existing atlas with AmbientFx.
        internal void Init(Transform parent, Shader shader, Texture2D atlas)
        {
            var go = new GameObject("ribbon smoke");
            go.transform.SetParent(parent, true);
            paint = new Material(shader) { name = "rising vapour", mainTexture = atlas };
            paint.EnableKeyword("LINGMU_RIBBON");
            paint.SetFloat("_Cull", (float)CullMode.Back);
            mesh = new Mesh { name = "smoke strips" };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = paint; view.enabled = false;
            view.receiveShadows = false; view.shadowCastingMode = ShadowCastingMode.Off;
            view.lightProbeUsage = LightProbeUsage.Off; view.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        // 12-12 (QT, precision round): Reuse slots across refuelling, extinguishing and moving furniture.
        internal void Add(Vector3 at, float height)
        {
            if (height <= 0) return;
            var source = new Vector4(at.x, at.y, at.z, height);
            if (count == sources.Count) { sources.Add(source); changed = true; }
            else if (sources[count] != source) { sources[count] = source; changed = true; }
            ++count;
        }

        // 12-12 (QT, precision round): Leave room for GPU wind displacement. Winding faces the eye when the shader expands along camera right. 建议
        internal void Flush()
        {
            if (count < sources.Count) { sources.RemoveRange(count, sources.Count - count); changed = true; }
            count = 0;
            // 12-12 (QT, precision round): The island and the renderer may unload in either order.
            if (!changed || !view) return;
            changed = false; view.enabled = sources.Count > 0;
            mesh.Clear(); vertices.Clear(); uv.Clear(); indices.Clear();
            if (!view.enabled) return;
            float tallest = 0;
            foreach (var source in sources)
            {
                tallest = Mathf.Max(tallest, source.w);
                for (int j = 0; j <= Spans; j++)
                {
                    float t = j / (float)Spans;
                    int k = vertices.Count;
                    var p = (Vector3)source + Vector3.up * (source.w * t);
                    vertices.Add(p); vertices.Add(p);
                    // 12-12 (QT, precision round): Pass the room's wind mask independently of the mug.
                    uv.Add(new Vector4(0, t, source.w, indoor ? 0 : 1));
                    uv.Add(new Vector4(1, t, source.w, indoor ? 0 : 1));
                    if (j == Spans) continue;
                    indices.Add(k); indices.Add(k + 2); indices.Add(k + 1);
                    indices.Add(k + 1); indices.Add(k + 2); indices.Add(k + 3);
                }
            }
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(indices, 0);
            var b = mesh.bounds; b.Expand(2 * tallest); mesh.bounds = b;
        }

        // 12-12 (QT, precision round): The cottage has no island terrain. Watch Furniture for rebuilds and keep the render mesh outside its managed children.
        internal static void Tea(Game.HouseArea house)
        {
            var furniture = house.transform.Find("Furniture");
            if (!furniture || furniture.TryGetComponent<RibbonSmoke>(out _)) return;
            var shader = Resources.Load<Shader>("Shaders/LingmuAmbientFx");
            var atlas = Resources.Load<Texture2D>("Textures/Fx/AmbientFx");
            if (!shader || !shader.isSupported || !atlas) return;
            var steam = furniture.gameObject.AddComponent<RibbonSmoke>();
            steam.Init(house.transform, shader, atlas);
            steam.mug = house.walk ? house.walk.transform.Find("nightstand mug") : null;
            // 12-12 (QT, precision round): Refresh even when a fallback table supplies the only steam source.
            steam.indoor = steam.refreshTea = true;
        }

        // 12-12 (QT, precision round): Defer placement until the furniture builder has finished the whole table. Use only identifiable rims and spouts. 建议
        void OnTransformChildrenChanged() { if (indoor) refreshTea = true; }
        void Update()
        {
            if (!refreshTea) return;
            refreshTea = false;
            if (mug && mug.TryGetComponent<Renderer>(out var cup))
                Add(cup.bounds.center + Vector3.up * cup.bounds.extents.y, .33f);
            foreach (Transform table in transform)
            {
                if (!table.gameObject.activeInHierarchy || table.name != "item_furn_table") continue;
                var spout = table.Find("spout");
                if (spout && table.Find("teapot")) Add(spout.TransformPoint(Vector3.up), .28f);
            }
            Flush();
        }

        // 12-12 (QT, precision round): The scene owns the strip mesh and material, never the shared texture.
        void OnDestroy()
        {
            if (view) { view.enabled = false; Destroy(view.gameObject); }
            if (paint) Destroy(paint);
            if (mesh) Destroy(mesh);
        }
    }
}
