// 12-05 R5 (round-2 review, GPT N09 / Gemini M19: "the 乘风 backdrop is a flat grey"): two layers of painted cloud drift
// under the islet, the lower one slower, both along the battle wind, so the stage floats over a living cloud sea.
// The texture is GPT-painted (Resources/Textures/Gale/cloud_floor, made seamless). The quads are wide enough that the
// scene fog swallows their edges.
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public class GaleCloudFloor : MonoBehaviour
    {
        // 12-12 (QS, review round 10): Keep the far corners covered at the shallowest landscape pitch with the deeper cloud floor. 建议
        const float Size = 360f;
        // 12-12 (QS, review round 10): Clear the 6.9 m keel with both sheets. Keep the old depth gap and compensate for the longer sightline. 建议
        internal const float UpperDepth = 7.1f;
        static readonly float[] Depth = { 10.8f, UpperDepth };
        static readonly float[] Tile = { 53f, 34f };
        static readonly float[] Drift = { .2f, .45f };    // 建议: m/s along the wind (parallax: the near layer runs faster)
        static readonly float[] Alpha = { 1f, .32f };     // 建议
        static readonly float[] Light = { .6f, .75f };    // 建议: how far each layer leans from the fog colour to cloud white
        static readonly Color Warm = new Color(1f, .97f, .91f);
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        readonly Material[] mats = new Material[2];
        readonly Vector2[] offset = new Vector2[2];
        // 12-12 (QR, review round 9): Drive parallax from the full field wind. Keep the old drift as the moderate-speed reference. 建议
        Vector2 wind = new Vector2(.6f, .8f);
        float parallax = 1;

        public static GaleCloudFloor Build(Transform arena)
        {
            var paint = Resources.Load<Texture2D>("Textures/Gale/cloud_floor");
            var tpl = Resources.Load<Material>("Materials/TransparentUnlit");
            if (!paint || !tpl) return null;
            var floor = new GameObject("cloud floor").AddComponent<GaleCloudFloor>();
            floor.transform.SetParent(arena, false);
            for (int i = 0; i < 2; i++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = i == 0 ? "lower clouds" : "upper clouds";
                Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(floor.transform, false);
                q.transform.localPosition = Vector3.down * Depth[i];
                q.transform.localRotation = Quaternion.Euler(90, 0, 0);   // face up; u runs along the arena's x, v along its z
                q.transform.localScale = new Vector3(Size, Size, 1);
                // Drawn after the Backdrop's cloud-shelf ring (2998), which lies under the stage too and would paint over a
                // floor that doesn't write depth, and before the stage's own see-through things (ink, fog wreaths: 3000).
                // Both layers share 2999; back-to-front sorting draws the lower (farther) one first.
                var m = new Material(tpl) { name = q.name, renderQueue = 2999 };
                m.SetTexture("_BaseMap", paint);
                m.SetTextureScale("_BaseMap", Vector2.one * (Size / Tile[i]));
                m.SetTextureOffset("_BaseMap", new Vector2(.37f * i, .61f * i));   // the two layers never line up
                if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0);
                floor.mats[i] = m;
                var r = q.GetComponent<MeshRenderer>();
                r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            // 12-12 (QR, review round 9): Set first-frame tint and offsets immediately, including entrance captures. 建议
            floor.Update();
            return floor;
        }

        // the battle wind in arena space (x, z)
        // 12-12 (QR, review round 9): UVs are local to the arena, including the rotated guardian island. Stop for zero wind. 建议
        public void SetWind(Vector2 dir)
        {
            parallax = Mathf.Clamp(dir.magnitude / 2.6f, 0, 1.45f);
            wind = dir.normalized;
        }

        // 12-12 (QR, review round 9): Advance before screenshot coroutines and preserve the painted sky at night. 建议
        void Update()
        {
            // Follow the time of day through the fog colour; at night the clouds keep close to the dark sky.
            var fog = RenderSettings.fogColor;
            float day = Mathf.Clamp01((.3f * fog.r + .59f * fog.g + .11f * fog.b) / .8f);
            float dt = Time.deltaTime;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i]; if (!m) continue;
                // moving the texture's offset against the wind carries the painted clouds along it
                // 12-12 (QR, review round 9): Keep both painted layers on the same heading at different speeds. 建议
                offset[i] -= wind * (parallax * Drift[i] / Tile[i] * dt);
                offset[i].x = Mathf.Repeat(offset[i].x, 1); offset[i].y = Mathf.Repeat(offset[i].y, 1);
                m.SetTextureOffset("_BaseMap", offset[i] + new Vector2(.37f * i, .61f * i));
                var c = Color.Lerp(fog, Warm, Light[i] * day); c.a = Alpha[i];
                m.SetColor(BaseColor, c);
            }
        }

        void OnDestroy() { foreach (var m in mats) if (m) Destroy(m); }
    }
}
