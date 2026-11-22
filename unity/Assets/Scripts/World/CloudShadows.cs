// Cloud shadows drifting over the island (docs/22, the reference videos: big soft patches of shade sliding across the
// meadow). The sun gets a seamless cloud texture as its light cookie (Resources/Light/cloud_shadows.png: 1 = sun, 0.6 =
// under a cloud), ~70 m across, and its offset moves with the wind. Every lit shader takes it: URP Lit (ground, houses)
// and ours (grass, foliage, toon, water: multi_compile _LIGHT_COOKIES). Outdoors only.
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Lingmu.World
{
    public class CloudShadows : MonoBehaviour
    {
        public Vector2 wind = new Vector2(1.1f, 0.45f);   // metres per second across the ground
        UniversalAdditionalLightData data;
        Vector2 offset;

        public static CloudShadows Attach(Light sun)
        {
            if (!sun || sun.type != LightType.Directional) return null;
            var tex = Resources.Load<Texture2D>("Light/cloud_shadows");
            if (!tex) return null;
            tex.wrapMode = TextureWrapMode.Repeat;
            var cs = sun.GetComponent<CloudShadows>() ?? sun.gameObject.AddComponent<CloudShadows>();
            sun.cookie = tex;
            cs.data = sun.GetComponent<UniversalAdditionalLightData>() ?? sun.gameObject.AddComponent<UniversalAdditionalLightData>();
            cs.data.lightCookieSize = new Vector2(70, 70);
            cs.offset = new Vector2(Random.value, Random.value) * 70;
            return cs;
        }

        void Update()
        {
            if (!data) return;
            offset += wind * Time.deltaTime;
            data.lightCookieOffset = new Vector2(Mathf.Repeat(offset.x, 70), Mathf.Repeat(offset.y, 70));
        }
    }
}
