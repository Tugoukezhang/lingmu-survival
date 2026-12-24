// 2026-12-24 (Claude): what the whole chapter is about can be seen from the first day: a dark lighthouse beyond the broken bridge, and mist round it.
// Low banks lie at the foot of the tower until the bridge is mended, far ones on the sea until its lamp has driven them away (BeaconShow tells that
// moment, with the same banks). Cards of World/SoftCloud; nothing here can be walked on or clicked.
using UnityEngine;

namespace Lingmu.World
{
    public sealed class NorthMist : MonoBehaviour
    {
        // Mist has no colour of its own: it is the air at the horizon, a little lighter where the sky meets it, a little more violet underneath.
        internal static void Tones(out Color white, out Color shade)
        {
            var air = RenderSettings.fogColor; float l = Mathf.Max(.10f, air.grayscale);
            white = Color.Lerp(air * 1.12f, new Color(1.24f * l, 1.20f * l, 1.29f * l), .5f); shade = Color.Lerp(air * .80f, new Color(air.r * .74f, air.g * .69f, air.b * .86f), .6f); white.a = shade.a = 1;
        }
        // from the foot of the tower, metres: to the right, height of the card's foot, towards the sea; width, height share, picture
        static readonly (Vector3 at, float wide, float high, int kind)[] Foot =
        {
            (new Vector3(-2.6f, -.62f, -2.5f), 5.4f, .50f, 1), (new Vector3(2.9f, -.66f, -2.3f), 5.8f, .48f, 6), (new Vector3(.2f, -.95f, -2.95f), 5.0f, .40f, 3),
            (new Vector3(-3.6f, -.50f, .9f), 6.0f, .56f, 4), (new Vector3(3.8f, -.50f, 1.2f), 6.4f, .54f, 2), (new Vector3(.3f, -.40f, 2.4f), 7.5f, .52f, 5)
        };

        Material near, far; Transform[] low, sea; Vector3[] lowHome, seaHome; Vector3 along; float lowThere = 1, seaThere = 1; Color air;
        // What the story says: is the foot of the tower still hidden, is the sea still covered.
        public bool Shore = true, Sea = true;

        // yaw: which way the lens looks past the tower, degrees; in the town that is north.
        public static NorthMist Begin(Transform town, Vector3 tower, float lawn, bool shore, bool sea, float yaw = 0)
        {
            var mist = new GameObject("north mist").AddComponent<NorthMist>(); mist.transform.SetParent(town, false); mist.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            mist.Shore = shore; mist.Sea = sea; mist.lowThere = shore ? 1 : 0; mist.seaThere = sea ? 1 : 0; mist.Build(tower, lawn, Quaternion.Euler(0, yaw, 0)); return mist;
        }

        void Build(Vector3 tower, float lawn, Quaternion facing)
        {
            along = facing * Vector3.right;
            near = SoftCloud.Paint(Color.white, Color.gray, 2994, .25f, .55f); far = SoftCloud.Paint(Color.white, Color.gray, 2992, .45f, .60f);
            low = new Transform[Foot.Length]; lowHome = new Vector3[Foot.Length];
            for (int i = 0; i < Foot.Length; i++)
            {
                var f = Foot[i]; lowHome[i] = new Vector3(tower.x, lawn, tower.z) + facing * f.at;
                low[i] = SoftCloud.Heap(transform, lowHome[i], f.wide, near, f.kind, f.high);
            }
            var banks = BeaconShow.Mist; sea = new Transform[banks.Length]; seaHome = new Vector3[banks.Length];
            for (int i = 0; i < banks.Length; i++)
            {
                var m = banks[i]; seaHome[i] = tower + facing * (Quaternion.Euler(0, m.turn, 0) * Vector3.forward) * m.far; seaHome[i].y = lawn + m.foot;
                sea[i] = SoftCloud.Heap(transform, seaHome[i], m.wide, far, m.kind, m.high);
            }
            Move(0);
        }

        void LateUpdate() => Move(Time.deltaTime);

        void Move(float dt)
        {
            lowThere = Mathf.MoveTowards(lowThere, Shore ? 1 : 0, dt / 2.6f); seaThere = Mathf.MoveTowards(seaThere, Sea ? 1 : 0, dt / 4f);
            if (air != RenderSettings.fogColor) { air = RenderSettings.fogColor; Tones(out var white, out var shade); SoftCloud.Tone(near, white, shade); SoftCloud.Tone(far, white, shade); }
            float now = Time.time;
            for (int i = 0; i < low.Length; i++) Set(low[i], lowHome[i] + along * (.34f * Mathf.Sin(now * .21f + i * 1.9f) + (1 - lowThere) * 2.4f * Mathf.Sign(Foot[i].at.x)) + Vector3.up * (.05f * Mathf.Sin(now * .33f + i)), .92f * lowThere);
            for (int i = 0; i < sea.Length; i++) Set(sea[i], seaHome[i] + along * (.9f * Mathf.Sin(now * .11f + i * 1.7f)) + Vector3.up * (.12f * Mathf.Sin(now * .19f + i * 2.3f)), seaThere);
            void Set(Transform t, Vector3 at, float there)
            {
                bool on = there > .01f; if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on); if (!on) return;
                t.position = at; var s = t.localScale; s.z = there; t.localScale = s;
            }
        }

        void OnDestroy() { if (near) Destroy(near); if (far) Destroy(far); }
    }
}
