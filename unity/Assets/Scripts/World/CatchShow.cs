// 2026-12-25 (Claude): a new kind of fish, or a longer one than ever, is worth a moment. It leaps from the water into the arms, he turns round and holds it up
// for the lens, and then it goes into the bag. A step with the stick ends it at once; the bag had the fish all along. 建议
using UnityEngine;
using Lingmu.Game;
using Lingmu.Player;

namespace Lingmu.World
{
    [DefaultExecutionOrder(265)]
    internal sealed class CatchShow : MonoBehaviour
    {
        internal const float Leap = .16f, Land = .78f, Present = .84f, Hold = 2.05f, Tall = .29f;      // no taller than from the belt to the chin: the face stays free
        GameSession session; PlayerMover mover; CharacterLife life; Camera eye;
        SpriteRenderer art; Vector3 water; float t, size, foot; bool shown, done; System.Action present; System.Action<Vector3> away;

        // `present`: the moment he holds it up. `away`: it leaves his hands, from there.
        public static CatchShow Play(GameSession session, PlayerMover mover, Sprite look, float metres, Vector3 water, System.Action present, System.Action<Vector3> away)
        {
            var s = new GameObject("catch").AddComponent<CatchShow>(); s.transform.SetParent(session.transform, false);
            s.session = session; s.mover = mover; s.water = water; s.present = present; s.away = away; s.eye = Camera.main;
            s.life = mover ? mover.GetComponentInChildren<CharacterLife>() : null;
            s.art = s.gameObject.AddComponent<SpriteRenderer>(); s.art.sprite = look; s.art.sortingOrder = 41; s.art.enabled = false;
            float wide = .01f, low = 0; if (look) foreach (var p in look.vertices) { wide = Mathf.Max(wide, Mathf.Abs(p.x) * 2); low = Mathf.Min(low, p.y); }
            s.size = Mathf.Min(metres / wide, Tall / Mathf.Max(.02f, -2 * low)); s.foot = low * s.size; return s;
        }

        Vector3 Chest => mover ? mover.transform.position + mover.VisualForward * .30f + Vector3.up * .66f : water;

        void Update()
        {
            if (done || !session) return;
            t += Time.deltaTime; bool leaves = !mover || PlayerMover.LastPush > .3f && t > .1f || shown && mover.Acting || session.Battle != null;
            if (t >= Present && !shown && !leaves && !mover.Acting)
            {
                shown = true; t = Present; present?.Invoke();
                if (eye) mover.FaceTowards(eye.transform.position);
                if (life) { life.Play(HandAct.Give, Hold); life.Smile(); }
                OrbitCamera.LeanIn(Hold - .1f);
            }
            if (leaves || t >= Present + Hold) { Finish(); return; }
            float u = Mathf.Clamp01((t - Leap) / (Land - Leap)); art.enabled = u > 0 && art.sprite; if (!art.enabled) return;
            // up out of the ring of the splash and over in one bow
            var to = Chest; var at = Vector3.Lerp(water, to, u); float top = Mathf.Max(water.y, to.y) + .62f, k = 4 * u * (1 - u); at.y = Mathf.Lerp(water.y, to.y, u) + k * (top - (water.y + to.y) * .5f) * .92f;
            float roll = Mathf.Sin(t * 27) * 24 * (1 - u) + 200 * (1 - u) * (1 - u), grow = Mathf.Lerp(.45f, 1, Mathf.Clamp01(u * 2.2f));
            if (shown)
            {
                float s = t - Present, settle = Mathf.SmoothStep(0, 1, s / .30f); var palms = life && life.Palms(out var p) ? p : to;
                at = Vector3.Lerp(at, palms + (eye ? -eye.transform.forward * .06f : Vector3.zero) + Vector3.up * (-foot * .42f), settle);
                // two flaps of the tail, then only breath
                roll = Mathf.Sin(s * 21) * 11 * Mathf.Exp(-s * 2.6f) + 2.2f * Mathf.Sin(s * 3.4f); grow = 1 + .16f * Mathf.Sin(Mathf.Clamp01(s / .34f) * Mathf.PI);
            }
            transform.SetPositionAndRotation(at, (eye ? eye.transform.rotation : Quaternion.identity) * Quaternion.Euler(0, 0, roll)); transform.localScale = Vector3.one * (size * grow);
            art.color = Color.Lerp(Color.white, new Color(.74f, .79f, .95f), session.OutdoorNight * .7f);
        }

        void Finish()
        {
            if (done) return; done = true; OrbitCamera.LeanIn(0);
            if (!shown) present?.Invoke();
            away?.Invoke(art.enabled ? transform.position : Chest); Destroy(gameObject);
        }
    }
}
