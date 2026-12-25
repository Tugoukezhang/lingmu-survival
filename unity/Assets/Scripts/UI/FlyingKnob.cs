// 2026-12-25 (Claude): the knob of the two volume rows is the airship. It noses up when the sound grows and down when it fades, hovers a little, and leaves
// small puffs on the way. Only the picture moves; the slider and its touch area are the plain ones. 建议
using UnityEngine;
using UnityEngine.UI;

namespace Lingmu.UI
{
    internal sealed class FlyingKnob : MonoBehaviour
    {
        Slider slider; RectTransform ship; readonly Image[] puffs = new Image[4]; readonly float[] born = new float[4];
        float last, tilt, speed, since; int next;

        internal void Bind(Slider slider, RectTransform ship)
        {
            this.slider = slider; this.ship = ship; last = slider.normalizedValue; var cloud = UiKit.Kit("orn_cloud");
            for (int i = 0; i < puffs.Length && cloud; i++)
            {
                var p = new GameObject("deco_puff", typeof(RectTransform)).AddComponent<Image>(); p.rectTransform.SetParent(ship.parent, false); p.rectTransform.SetAsFirstSibling();
                p.sprite = cloud; p.preserveAspect = true; p.raycastTarget = false; p.color = Color.clear; puffs[i] = p; born[i] = -9;
            }
        }

        void Update()
        {
            if (!slider || !ship) return;
            float dt = Mathf.Max(.001f, Time.unscaledDeltaTime), v = slider.normalizedValue; bool still = World.GaleFx.MotionReduced();
            speed = Mathf.Lerp(speed, (v - last) / dt, 1 - Mathf.Exp(-dt * 10)); last = v;
            tilt = Mathf.Lerp(tilt, still ? 0 : Mathf.Clamp(speed * 34, -17, 17), 1 - Mathf.Exp(-dt * 9));
            ship.localRotation = Quaternion.Euler(0, 0, tilt + (still ? 0 : 1.3f * Mathf.Sin(Time.unscaledTime * 1.9f + ship.GetSiblingIndex())));
            since += dt;
            if (!still && Mathf.Abs(speed) > .12f && since > .07f && puffs[next])
            {
                since = 0; var p = puffs[next].rectTransform; p.anchorMin = p.anchorMax = ship.anchorMin; p.pivot = Vector2.one * .5f;
                p.anchoredPosition = ship.anchoredPosition + new Vector2(-Mathf.Sign(speed) * 3.4f * UiKit.GridStep, -1.6f * UiKit.GridStep); born[next] = Time.unscaledTime; next = (next + 1) % puffs.Length;
            }
            for (int i = 0; i < puffs.Length; i++)
            {
                if (!puffs[i]) continue; float u = (Time.unscaledTime - born[i]) / .55f; bool live = u >= 0 && u < 1;
                puffs[i].color = new Color(1, 1, 1, live ? .85f * (1 - u) : 0); if (live) puffs[i].rectTransform.sizeDelta = Vector2.one * (Mathf.Lerp(1.6f, 3.2f, u) * UiKit.GridStep);
            }
        }
    }
}
