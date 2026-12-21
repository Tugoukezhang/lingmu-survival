// 12-12 (QT, precision round): Show the awarded sprite at the hit, then fly it to the actual overlay bag. Inventory is already settled.
using System;
using UnityEngine;
using UnityEngine.UI;
using Cell = Lingmu.World.AmbientFxPool.Cell;

namespace Lingmu.World
{
    // 12-12 (QT, precision round): Follow the orbit and HUD in Update. Include the longest stagger and bag burst in the visual budget. 建议
    [DefaultExecutionOrder(270)]
    public class WorldDrop : MonoBehaviour
    {
        const float Pop = .17f, Takeoff = .23f, Flight = .23f, Burst = .11f, Size = .55f;
        static readonly WorldDrop[] slots = new WorldDrop[12];
        static RectTransform bag;
        Transform target, shadow;
        SpriteRenderer icon, shade;
        RectTransform layer, destination;
        Image flying;
        RawImage[] marks;
        Camera eye;
        Vector3 from, land;
        Vector2 start;
        // 12-12 (QT, precision round): Modal stars linger longer than the bag tap and keep no inventory callback. 建议
        const float RewardTime = .43f;
        float age, iconScale;
        Action arrive;
        bool delivered = true, launched, bursting, reward;

        // 12-12 (QT, precision round): Cache a scene-local slot and its painted trail. If all slots are busy, deliver the receipt without losing an item. 建议
        static WorldDrop Borrow(UnityEngine.SceneManagement.Scene scene)
        {
            for (int i = 0; i < slots.Length; ++i)
            {
                var d = slots[i];
                if (d && (d.gameObject.activeSelf || d.gameObject.scene != scene)) continue;
                if (!d)
                {
                    d = slots[i] = new GameObject("drop").AddComponent<WorldDrop>();
                    d.Build();
                }
                d.launched = d.bursting = d.reward = false;
                d.gameObject.SetActive(true);
                return d;
            }
            return null;
        }

        // 12-12 (QT, precision round): Cache the sprite span and prepare any missing UI objects at spawn, never during a flight. 建议
        public static WorldDrop Spawn(Sprite sprite, Vector3 from, Vector3 land, Transform target, float delay, Action arrive,
            RectTransform toUI = null)
        {
            var scene = target ? target.gameObject.scene : UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var d = Borrow(scene);
            if (!d) { arrive?.Invoke(); return null; }
            d.from = from; d.land = land; d.target = target; d.arrive = arrive;
            d.delivered = false; d.age = -Mathf.Min(.03f, delay * .25f);
            d.eye = Camera.main;
            d.Bind(toUI ? toUI : d.Bag());
            d.icon.sprite = sprite;
            float span = sprite ? Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y) : 1;
            d.iconScale = Size / Mathf.Max(span, .01f);
            d.Pose(from, .5f);
            return d;
        }

        // 12-12 (QT, precision round): An overlay celebration starts directly on the burst and never masquerades as a pickup. 建议
        internal static void Celebrate(RectTransform portrait)
        {
            if (!portrait) return;
            var d = Borrow(portrait.gameObject.scene);
            if (!d) return;
            d.reward = true; d.age = 0; d.target = null;
            d.icon.enabled = d.shade.enabled = false;
            d.Bind(portrait);
            if (d.destination) d.layer.gameObject.SetActive(true);
            else d.Retire();
        }

        // 12-12 (QT, precision round): Reuse the icon and contact shadow across drops. 建议
        void Build()
        {
            icon = new GameObject("icon").AddComponent<SpriteRenderer>();
            icon.transform.SetParent(transform, false); icon.sortingOrder = 40;
            shade = new GameObject("drop shadow").AddComponent<SpriteRenderer>();
            shadow = shade.transform; shadow.SetParent(transform, false);
            shade.sprite = UI.UiKit.FlatCircle; shade.color = new Color(.22f, .15f, .09f, .26f); shade.sortingOrder = 39;
            shadow.rotation = Quaternion.Euler(90, 0, 0);
        }

        // 12-12 (QT, precision round): MenuCell places the icon above its caption. Resolve by hierarchy once per scene, including a hidden HUD.
        RectTransform Bag()
        {
            if (!bag || bag.gameObject.scene != gameObject.scene)
            {
                var ui = FindAnyObjectByType<UI.GameUI>();
                if (ui && ui.gameObject.scene == gameObject.scene)
                    bag = ui.transform.Find("safe area/hud/menu/button 背包/disc/hud_bag") as RectTransform;
            }
            return bag;
        }

        // 12-12 (QT, precision round): Build the overlay only once per slot. Nothing here intercepts clicks or requires a second camera. 建议
        void BuildOverlay(RectTransform canvas)
        {
            layer = UI.UiKit.Rect("pickup flight", canvas);
            layer.gameObject.SetActive(false);
            layer.anchorMin = Vector2.zero; layer.anchorMax = Vector2.one; layer.sizeDelta = Vector2.zero;
            marks = new RawImage[GameplayFx.Mobile ? 3 : 5];
            var atlas = GameplayFx.Atlas;
            for (int i = 0; i < marks.Length; ++i)
            {
                var m = marks[i] = UI.UiKit.Rect("paint", layer).gameObject.AddComponent<RawImage>();
                m.texture = atlas; m.raycastTarget = false; m.enabled = atlas;
            }
            flying = UI.UiKit.Rect("pickup icon", layer).gameObject.AddComponent<Image>();
            flying.preserveAspect = true; flying.raycastTarget = false;
            flying.rectTransform.sizeDelta = Vector2.one * 64;
        }

        // 12-12 (QT, precision round): Keep overlay geometry under the current canvas when reusing a flight for a different panel.
        void Bind(RectTransform anchor)
        {
            var canvas = anchor ? anchor.GetComponentInParent<Canvas>(true) : null;
            destination = canvas ? anchor : null;
            if (!canvas) return;
            var root = (RectTransform)canvas.rootCanvas.transform;
            if (!layer) BuildOverlay(root);
            if (layer.parent != root) layer.SetParent(root, false);
            layer.SetAsLastSibling();
        }

        // 12-12 (QT, precision round): Project only once at handoff. A moving camera cannot pull an airborne UI item off course.
        void Launch()
        {
            launched = true;
            if (!destination || !destination.gameObject.activeInHierarchy || !eye || !icon.sprite) return;
            var screen = eye.WorldToScreenPoint(land);
            if (screen.z <= 0) return;
            // 12-12 (QT, precision round): The HUD is a screen-space overlay.
            if (!layer || !RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, null, out start)) return;
            layer.gameObject.SetActive(true);
            flying.sprite = icon.sprite; flying.enabled = true;
            foreach (var m in marks) m.uvRect = AmbientFxPool.Stamp(Cell.Haze);
            icon.enabled = shade.enabled = false;
        }

        // 12-12 (QT, precision round): Take a shallow curved path under the top margin and accelerate into the bag. 建议
        Vector2 Arc(Vector2 end, float t)
        {
            float u = t * (.42f + .58f * t);
            // 12-12 (QT, precision round): Keep the curve below the top edge on narrow devices, including drops high in the view. 建议
            float rise = Mathf.Min(128, (end - start).magnitude * .18f);
            rise = Mathf.Min(rise, Mathf.Max(0, layer.rect.yMax - 32 - (start.y + end.y) * .5f) * .5f);
            return Vector2.Lerp(start, end, u) + Vector2.up * (4 * u * (1 - u) * rise);
        }

        // 12-12 (QT, precision round): Stretch overlapping painted halos along the trajectory. Reuse those same slots for the final glints. 建议
        void Overlay(float elapsed)
        {
            Vector2 end = layer.InverseTransformPoint(destination.TransformPoint(destination.rect.center));
            if (elapsed < Flight)
            {
                float t = elapsed / Flight;
                var p = Arc(end, t);
                flying.rectTransform.anchoredPosition = p;
                flying.rectTransform.localScale = Vector3.one * Mathf.Lerp(1, .54f, t * t);
                for (int i = 0; i < marks.Length; ++i)
                {
                    float k = i / (float)marks.Length;
                    var tail = Arc(end, Mathf.Max(0, t - (i + 1) * .14f / marks.Length));
                    var m = marks[i]; var r = m.rectTransform;
                    r.anchoredPosition = (p + tail) * .5f;
                    r.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(p.y - tail.y, p.x - tail.x) * Mathf.Rad2Deg);
                    r.sizeDelta = new Vector2((p - tail).magnitude * 1.48f + 8, 21 - 14 * k);
                    m.color = new Color(1, .84f, .53f, .48f * (1 - k) * Mathf.Clamp01(t * 8));
                    p = tail;
                }
                return;
            }
            if (!bursting)
            {
                bursting = true; flying.enabled = false;
                foreach (var m in marks)
                {
                    m.uvRect = AmbientFxPool.Stamp(Cell.Star);
                    m.rectTransform.localRotation = Quaternion.identity;
                }
            }
            // 12-12 (QT, precision round): Reuse the glints around the portrait edge and keep the centre readable. 建议
            float u = Mathf.Clamp01((elapsed - Flight) / (reward ? RewardTime : Burst));
            float radius = reward ? 37 + 39 * u : 17 + 25 * u;
            // 12-12 (QT, precision round): Flank wide quest notices instead of painting over the reward text. 建议
            var bounds = destination.rect;
            bool notice = reward && bounds.width > 1.5f * bounds.height;
            for (int i = 0; i < marks.Length; ++i)
            {
                float a = (i + .15f) * 2 * Mathf.PI / marks.Length;
                var m = marks[i];
                var offset = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                if (notice) offset = new Vector2(Mathf.Sign(offset.x) * (bounds.width * .5f + radius * .32f), offset.y * .44f);
                m.rectTransform.anchoredPosition = end + offset;
                m.rectTransform.sizeDelta = Vector2.one * ((reward ? 32 : 21) - 9 * u);
                m.color = new Color(1, .81f, .39f, 1 - u * u);
            }
        }

        // 12-12 (QT, precision round): Retain a real crop pop and a short squash. If the HUD is hidden, complete the same receipt at the hero. 建议
        void Update()
        {
            // 12-12 (QT, precision round): HUD celebrations remain responsive while the game clock is paused.
            if (reward)
            {
                age += Time.unscaledDeltaTime;
                if (!layer || !destination || !destination.gameObject.activeInHierarchy || age >= RewardTime) Retire();
                else Overlay(Flight + age);
                return;
            }
            age += Time.deltaTime;
            if (age < 0) return;
            if (age < Takeoff)
            {
                float t = Mathf.Clamp01(age / Pop), u = Mathf.Clamp01((age - Pop) / (Takeoff - Pop));
                var p = Vector3.Lerp(from, land, t * (2 - t));
                p.y = Mathf.Lerp(from.y, land.y, t) + 4 * (.39f * t * (1 - t) + .07f * u * (1 - u));
                Pose(p, Mathf.Lerp(.50f, 1, Mathf.Clamp01(t * 3)) - .06f * Mathf.Sin(u * Mathf.PI));
                return;
            }
            if (!launched) Launch();
            float elapsed = age - Takeoff;
            if (elapsed >= Flight) Deliver();
            // 12-12 (QT, precision round): A closed panel must never leave a trail over the following menu.
            if (elapsed >= Flight + Burst) { Retire(); return; }
            if (layer && layer.gameObject.activeSelf && destination && destination.gameObject.activeInHierarchy) Overlay(elapsed);
            else
            {
                if (layer && layer.gameObject.activeSelf) layer.gameObject.SetActive(false);
                float k = Mathf.Clamp01(elapsed / Flight);
                var end = target ? target.position + Vector3.up * .95f : land + Vector3.up * .8f;
                Pose(Vector3.Lerp(land, end, k * k) + Vector3.up * (.32f * Mathf.Sin(Mathf.PI * k)), 1 - k);
            }
        }

        // 12-12 (QT, precision round): Face the gameplay lens and keep the shade on the receiving tile. 建议
        void Pose(Vector3 p, float scale)
        {
            transform.position = p;
            if (eye) icon.transform.rotation = eye.transform.rotation;
            icon.enabled = shade.enabled = age >= 0 && scale > 0;
            icon.transform.localScale = Vector3.one * (scale * iconScale);
            shadow.position = new Vector3(p.x, land.y + .02f, p.z);
            shadow.localScale = Vector3.one * (.3f * scale * Mathf.Lerp(1, .55f, Mathf.Clamp01((p.y - land.y) / 1.1f)));
        }

        // 12-12 (QT, precision round): Clear pooled references to a temporary portrait before a panel is rebuilt.
        void Retire()
        {
            if (layer) layer.gameObject.SetActive(false);
            destination = null; target = null;
            gameObject.SetActive(false);
        }

        // 12-12 (QT, precision round): Keep the original test diagnostic and deliver exactly once even on a scene change.
        public string Debug() => $"drop at {transform.position} land {land} age {age:0.00} target {(target ? target.name : "none")}";
        void Deliver()
        {
            if (delivered) return;
            delivered = true;
            var done = arrive; arrive = null;
            done?.Invoke();
        }

        void OnDestroy()
        {
            Deliver();
            if (layer) Destroy(layer.gameObject);
        }
    }
}
