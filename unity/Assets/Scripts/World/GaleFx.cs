// 12-06 (质感大修, owner: "战斗玩法的动作特效也不够"): the impact language of the 乘风 match. A launch kicks a ring of
// wind and dust off the ground, the sliding pet draws a wind ribbon, every contact flashes a ground ring and a fan of
// streaking sparks (rock and rim bounces had no picture at all), and the camera gives a small kick scaled by the hit.
// All of it is presentation: the shot is already resolved by Rules/Gale.cs before the replay starts.
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public static class GaleFx
    {
        // a flat ring on the ground that bursts outward and fades (radius in metres)
        public static void Ring(Vector3 at, Color c, float from, float to, float life)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(go.GetComponent<Collider>());
            go.name = "gale ring";
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(90, Random.Range(0f, 360f), 0));
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = PropFx.Ink("ring"); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            go.AddComponent<RingFade>().Init(r, c, from, to, life);
        }

        // short glowing streaks thrown out in a fan around `normal` (world direction, flattened)
        public static void Sparks(Vector3 at, Vector3 normal, Color a, Color b, int count, float speed)
        {
            var ps = PropFx.Emitter(null, "dot", .35f);
            var pr = ps.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch; pr.velocityScale = .085f; pr.lengthScale = 1.1f;
            ps.transform.position = at;
            normal.y = 0;
            var n = normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector3.forward;
            for (int i = 0; i < count; i++)
            {
                // most go out along the normal, a few back across it, all with a little lift
                float ang = (Random.value < .78f ? 0 : 180) + Random.Range(-72f, 72f);
                var d = Quaternion.Euler(0, ang, 0) * n + Vector3.up * Random.Range(.15f, .6f);
                PropFx.Emit(ps, at, d.normalized * speed * Random.Range(.7f, 1.3f), Color.Lerp(a, b, Random.value),
                    .075f * Random.Range(.8f, 1.25f), .28f * Random.Range(.8f, 1.15f));
            }
            Object.Destroy(ps.gameObject, .55f);
        }

        // soft dust kicked backwards from the feet
        public static void Dust(Vector3 at, Vector3 back, int count)
        {
            back.y = 0;
            PropFx.Bits(at, "mist", new Color(1, .97f, .88f, .85f), Color.white, count, .32f, -.03f, .24f, .5f, .1f,
                back.normalized * .55f);
        }

        // a small camera kick (metres at the camera); the strongest recent kick wins
        public static void Shake(float amp, float time)
        {
            var cam = Camera.main; if (!cam || amp <= 0) return;
            var s = cam.GetComponent<CamShake>() ?? cam.gameObject.AddComponent<CamShake>();
            s.Kick(amp, time);
        }

        sealed class RingFade : MonoBehaviour
        {
            Renderer r; Color c; float from, to, life, age;
            public void Init(Renderer renderer, Color colour, float a, float b, float seconds)
            {
                r = renderer; c = colour; from = a; to = b; life = Mathf.Max(.05f, seconds);
                Step();
            }
            void Update() { age += Time.deltaTime; Step(); }
            void Step()
            {
                float k = Mathf.Clamp01(age / life), eased = 1 - (1 - k) * (1 - k) * (1 - k);
                transform.localScale = Vector3.one * (2 * Mathf.Lerp(from, to, eased));
                var tint = c; tint.a = c.a * Mathf.Pow(1 - k, 1.4f);
                PropFx.Tint(r, tint);
                if (k >= 1) Destroy(gameObject);
            }
        }
    }

    // Additive camera kick. It only takes back its own offset when nothing else moved the camera since, so it never
    // fights the orbit camera or the battle framing.
    [DefaultExecutionOrder(1000)]
    public sealed class CamShake : MonoBehaviour
    {
        float amp, life, age = 1, seed;
        Vector3 applied, leftAt;
        public void Kick(float a, float time)
        {
            float now = life > 0 ? amp * Mathf.Max(0, 1 - age / life) : 0;
            if (a < now) return;
            amp = a; life = Mathf.Max(.05f, time); age = 0; seed = Random.value * 50;
        }
        void LateUpdate()
        {
            if (transform.position == leftAt) transform.position -= applied;
            applied = Vector3.zero;
            if (age < life)
            {
                age += Time.unscaledDeltaTime;
                float k = 1 - Mathf.Clamp01(age / life); k *= k;
                float t = Time.unscaledTime * 34 + seed;
                applied = (transform.right * (Mathf.PerlinNoise(t, 1.7f) - .5f) + transform.up * (Mathf.PerlinNoise(3.1f, t) - .5f)) * (2 * amp * k);
                transform.position += applied;
            }
            leftAt = transform.position;
        }
    }
}
