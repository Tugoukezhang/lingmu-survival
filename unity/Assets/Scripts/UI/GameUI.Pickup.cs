// 11-29 (docs/28 #3, Luma Island study): pickups. A gathered item drops into the world (WorldDrop), is pulled to the
// hero and only then joins the pickup feed: small rows on the left above the joystick that stack (newest at the bottom), merge a
// repeat of the same item into one row (+1 → +3, with a little punch) and fade after 2.6 s. Each arrival plays a note
// that climbs a major scale for a quick run (GameAudio.Pickup) and punches the bag button.
// It replaced the old "得到 木材 ×2" toast (one at a time, each new one pushed the last away) and the icon that flew
// from the press point to the bag before the tool had even landed.
using System.Collections.Generic;
using Lingmu.Rules;
using Lingmu.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public partial class GameUI
    {
        // 12-12 (QT, precision round): Leave clearance around the overhanging pickup seal. 建议
        // 12-13 (QW, owner feedback): 拾取小条按文字实际宽度对齐网格，给摇杆留出间隔。 建议
        const float FeedLife = 2.6f, FeedRowH = 6 * GridStep, FeedStep = 8 * GridStep, FeedX = 6 * GridStep;
        const int FeedMax = 4, DropsPerGain = 3;
        RectTransform feedRoot;
        class FeedRow { public string id; public int n; public RectTransform r; public TextMeshProUGUI label; public CanvasGroup g; public float born, until, punch; }
        readonly List<FeedRow> feed = new List<FeedRow>();
        // 12-12 (QT, precision round): Keep the total distinct on cocoa. 建议
        static readonly Color feedCount = Picked;

        void BuildFeed()
        {
            feedRoot = Rect("pickup feed", hudRoot).Fill();
            feedRoot.SetSiblingIndex(flyLayer ? flyLayer.GetSiblingIndex() + 1 : 0);
        }

        void OnItemGained(string itemId, Vector3 at, int count)
        {
            if (!this || count <= 0) return;
            var player = session.player;
            var sprite = session.GainLook ? session.GainLook : Icon(itemId);
            if (!player || !sprite || !Camera.main) { AddPickup(itemId, count); return; }
            int drops = Mathf.Clamp(count, 1, DropsPerGain);
            var toHero = Vector3.ProjectOnPlane(player.position - at, Vector3.up);
            float baseYaw = toHero.sqrMagnitude > .01f ? Mathf.Atan2(toHero.x, toHero.z) * Mathf.Rad2Deg : Random.Range(0f, 360f);
            for (int i = 0; i < drops; i++)
            {
                int share = count / drops + (i < count % drops ? 1 : 0);
                // most land between the tree or rock and the hero, fanned out so a few don't stack on one spot
                float yaw = baseYaw + (drops == 1 ? Random.Range(-35f, 35f) : Mathf.Lerp(-55, 55, i / (drops - 1f)) + Random.Range(-12f, 12f));
                var dir = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                var land = at + dir * Random.Range(.55f, .9f);
                land.y = at.y;
                WorldDrop.Spawn(sprite, at + Vector3.up * .6f, land, player, i * .06f, () => { if (this) AddPickup(itemId, share); });
            }
        }

        void AddPickup(string itemId, int n)
        {
            if (!feedRoot) return;
            GameAudio.Pickup();
            // 12-13 (QW, owner feedback): 慢速截图下拾取与背包反馈共用游戏帧时间。 建议
            bagPunch = Time.time;
            float now = Time.time;
            var row = feed.Find(f => f.id == itemId && f.until - now > .3f);
            if (row != null) { row.n += n; row.until = now + FeedLife; row.punch = now; SetFeedText(row); return; }
            while (feed.Count >= FeedMax) RemoveFeed(0);
            row = new FeedRow { id = itemId, n = n, born = now, until = now + FeedLife, punch = -9 };
            // 12-12 (QT, precision round): Use the same rimmed seal and smoke pill as the HUD, with a non-interactive counter. 建议
            // 12-13 (QW, owner feedback): 拾取提示共用短纸签，小图标直接落在深底上。 建议
            var r = Panel(feedRoot, "pickup " + itemId, Color.white, TipCard, false).rectTransform;
            KitGlyph(r, "icon", Icon(itemId)).Dock(0, .5f, 0, .5f, 12, 0, 40, 40);
            row.label = Single(Label(r, "", FsMin, Ivory, true, TextAlignmentOptions.Left));
            // 12-13 (QW, owner feedback): 拾取小条按文字实际宽度对齐网格，给摇杆留出间隔。 建议
            row.label.richText = true; row.label.Pad(6 * GridStep, 0, 2 * GridStep, 0);
            row.r = r;
            row.g = r.gameObject.AddComponent<CanvasGroup>(); row.g.alpha = 0; row.g.interactable = row.g.blocksRaycasts = false;
            feed.Add(row);
            SetFeedText(row);
            r.Dock(0, 0, 0, 0, FeedX - 36, FeedOrigin().y, r.sizeDelta.x, FeedRowH);
        }

        void SetFeedText(FeedRow row)
        {
            int have = session.S != null ? Inventory.CountOf(session.S.inventory, row.id) : 0;
            string name = GameData.Item(row.id)?.name ?? row.id;
            // 12-12 (QT, precision round): Keep both gain and inventory total at the phone minimum. 建议
            // 12-05 (review): a bare count after the gain read as "木材 +1 1"; say what it is
            string text = $"{name} +{row.n}" + (have > 0 ? $"  <color=#{ColorUtility.ToHtmlStringRGB(feedCount)}>共 {have}</color>" : "");
            row.label.text = text;
            // 12-13 (QW, owner feedback): 拾取小条按文字实际宽度对齐网格，给摇杆留出间隔。 建议
            float w = Mathf.Clamp(GridCeil(row.label.GetPreferredValues(text).x + 9 * GridStep), 18 * GridStep, 48 * GridStep);
            row.r.sizeDelta = new Vector2(w, FeedRowH);
        }

        void RemoveFeed(int i)
        {
            var r = feed[i].r; feed.RemoveAt(i);
            if (r) Destroy(r.gameObject);
        }

        Vector2 FeedOrigin()
        {
            float height = hudRoot.rect.height;
            // 12-12 (QR, review round 9): Stack pickups below the actual tracker height, including wrapped objectives. 建议
            float ceiling = goalCard.gameObject.activeSelf ? -goalCard.anchoredPosition.y + goalCard.rect.height + 16 : 285;
            float topLimit = height - ceiling - FeedRowH - FeedStep * Mathf.Max(0, feed.Count - 1);
            float aboveHand = joyBase.anchoredPosition.y + joyBase.rect.height * .5f + 48;
            float y = Mathf.Min(topLimit, Mathf.Max(height * .47f, aboveHand));
            float x = aboveHand > y && joyBase.anchoredPosition.x < 500
                ? joyBase.anchoredPosition.x + joyBase.rect.width * .5f + 38 : FeedX;
            // 12-12 (QT, precision round): Keep the gain badge clear of a left-pointing objective arrow. 建议
            if (goalArrow && goalArrow.gameObject.activeInHierarchy && goalArrow.anchoredPosition.x < 180)
                x = Mathf.Max(x, goalArrow.anchoredPosition.x + 76);
            return new Vector2(x, y);
        }

        void UpdateFeed()
        {
            if (!feedRoot) return;
            // 12-13 (QW, owner feedback): 拾取行按游戏帧淡出。 建议
            float now = Time.time;
            for (int i = feed.Count - 1; i >= 0; i--)
                if (now >= feed[i].until || !feed[i].r) RemoveFeed(i);
            feedRoot.gameObject.SetActive(openPanel == null);
            var origin = FeedOrigin();
            for (int i = 0; i < feed.Count; i++)
            {
                var f = feed[i];
                int fromBottom = feed.Count - 1 - i;
                float enter = Mathf.Clamp01((now - f.born) / .18f), exit = Mathf.Clamp01((f.until - now) / .35f);
                f.g.alpha = Mathf.SmoothStep(0, 1, Mathf.Min(enter, exit));
                var want = origin + new Vector2(-36 * (1 - Mathf.SmoothStep(0, 1, enter)), FeedStep * fromBottom);
                // 12-13 (QW, owner feedback): 拾取移位与生命周期同步。 建议
                f.r.anchoredPosition = Vector2.Lerp(f.r.anchoredPosition, want, 1 - Mathf.Exp(-22 * Time.deltaTime));
                float p = (now - f.punch) / .2f;
                f.r.localScale = Vector3.one * (p >= 0 && p < 1 ? 1 + .1f * Mathf.Sin(Mathf.PI * p) : 1);
            }
        }
    }
}
