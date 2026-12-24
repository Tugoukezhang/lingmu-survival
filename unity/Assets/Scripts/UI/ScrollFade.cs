// A vertical list melts away at the edge where there is more to read (11-27 review: the shop's last row was cut by a hard edge and read as a bug).
// 12-24 (Claude): the edge itself is see-through now. The strip in the colour of the paper stood as a white block under the companions, whose list lies on a picture. 建议
using UnityEngine;
using UnityEngine.UI;

namespace Lingmu.UI
{
    public class ScrollFade : MonoBehaviour
    {
        ScrollRect sr; RectMask2D mask; int soft, was = -1;

        public static void Add(ScrollRect sr, float height = 72)
        {
            var f = sr.gameObject.AddComponent<ScrollFade>();
            f.sr = sr; f.mask = sr.GetComponent<RectMask2D>(); f.soft = Mathf.RoundToInt(height);
        }

        // Before the picture is drawn, so that the first frame of a page is right too.
        void LateUpdate()
        {
            if (!sr || !sr.content || !mask) return;
            float over = sr.content.rect.height - ((RectTransform)sr.transform).rect.height;
            float at = sr.content.anchoredPosition.y;
            int now = over <= 4 ? 0 : (over - at > 3 ? 1 : 0) + (at > 3 ? 2 : 0);      // 1 = more below, 2 = more above
            if (now == was) return; was = now;
            // the mask is soft on both sides: a side without anything behind it is moved out of the way
            mask.softness = new Vector2Int(0, now == 0 ? 0 : 2 * soft);      // full ink is reached at half of it
            mask.padding = new Vector4(0, now == 2 ? -soft : 0, 0, now == 1 ? -soft : 0);
        }
    }
}
