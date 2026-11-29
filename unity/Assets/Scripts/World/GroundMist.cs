using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public class GroundMist : MonoBehaviour
    {
        [Range(0, 1)] public float amount;
        readonly (MeshRenderer view, Vector3 anchor, float phase)[] cards = new (MeshRenderer, Vector3, float)[14];
        static readonly int Base = Shader.PropertyToID("_BaseColor"), MapST = Shader.PropertyToID("_BaseMap_ST");
        Material material;
        MaterialPropertyBlock block;
        IslandTerrain terrain;
        bool visible;

        public static GroundMist Create(Transform parent, Bounds island)
        {
            var template = Resources.Load<Material>("Materials/MistCard");
            if (!template) return null;
            var root = new GameObject("ground mist").transform; root.SetParent(parent, false);
            var mist = root.gameObject.AddComponent<GroundMist>();
            mist.material = new Material(template); mist.block = new MaterialPropertyBlock();
            mist.terrain = parent.GetComponent<IslandTerrain>();
            var walk = parent.GetComponent<IslandWalkMap>();
            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var rng = new System.Random(mist.terrain?.shape?.seed ?? 11);
            float R() => (float)rng.NextDouble();
            bool Inland(int tx, int ty)
            {
                if (!walk) return true;
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                        if (!walk.IsLand(tx + dx, ty + dy)) return false;
                return true;
            }
            for (int i = 0; i < mist.cards.Length; i++)
            {
                float a = (i + .5f * R()) * 2 * Mathf.PI / mist.cards.Length;
                var spoke = new Vector3(Mathf.Cos(a) * island.extents.x, 0, Mathf.Sin(a) * island.extents.z);
                float radius = i % 3 == 0 ? .14f + .32f * R() : .48f + .22f * R();
                var p = island.center + radius * spoke;
                while (walk && radius > .05f)
                {
                    var tile = IslandWalkMap.TileAt(p);
                    if (Inland(tile.x, tile.y)) break;
                    radius -= .05f; p = island.center + radius * spoke;
                }
                p.y += .32f + .36f * R();
                var t = new GameObject("mist card").transform; t.SetParent(root, false);
                t.localPosition = p; t.localScale = new Vector3(1.7f + 1.1f * R(), .50f + .26f * R(), 1);
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = quad;
                var view = t.gameObject.AddComponent<MeshRenderer>(); view.sharedMaterial = mist.material;
                view.shadowCastingMode = ShadowCastingMode.Off; view.receiveShadows = false; view.enabled = false;
                mist.cards[i] = (view, p, R() * 2 * Mathf.PI);
            }
            return mist;
        }

        void LateUpdate()
        {
            if (amount <= 0 && !visible) return;
            var cam = Camera.main; visible = amount > 0 && cam;
            float t = Time.time;
            for (int i = 0; i < cards.Length; i++)
            {
                var (view, p, phase) = cards[i];
                if (!visible) { view.enabled = false; continue; }
                p.x += .38f * Mathf.Sin(t * .12f + phase); p.z += .27f * Mathf.Cos(t * .11f + phase);
                p.y += .04f * Mathf.Sin(t * .29f + phase);
                if (terrain) p.y += terrain.SurfaceHeightAt(p.x, -p.z);
                var card = view.transform; card.localPosition = p;
                var delta = card.position - cam.transform.position;
                float near = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(4.5f, 7, delta.magnitude));
                view.enabled = near > 0; if (!view.enabled) continue;
                // 11-28 review: yaw alone keeps the wisps low and broad as the camera pitches down.
                delta.y = 0; if (delta.sqrMagnitude > .0001f) card.rotation = Quaternion.LookRotation(delta);
                float alpha = Mathf.SmoothStep(0, 1, amount) * near * (.24f + .05f * Mathf.Sin(t * .36f + phase));
                block.SetColor(Base, new Color(.84f, .83f, .98f, alpha));
                block.SetVector(MapST, new Vector4(.498f, .498f, .001f + i % 2 * .5f, .001f + i / 2 % 2 * .5f));
                view.SetPropertyBlock(block);
            }
        }

        void OnDestroy() { if (material) Destroy(material); }
    }
}
