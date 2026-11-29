// 11-29 (docs/28 #3, Luma Island study): a gathered item is a little thing in the world for a moment. It pops out of
// the tree or rock on an arc (0.42 s), bounces once, rests a beat, and once the hero is within 2.2 m it is pulled into
// the hero's chest (0.26 s, slow then snapping in). Only then does it show in the pickup feed.
// Purely visual: the rule already put the item in the bag when the tool landed, so a drop that never arrives (area
// change, 8 s timeout) still reports when it is destroyed. Icons are camera-facing sprites; no lights, no physics.
using System;
using UnityEngine;

namespace Lingmu.World
{
    public class WorldDrop : MonoBehaviour
    {
        const float PopTime = .42f, Apex = .55f, BounceTime = .16f, Rest = .16f, PullTime = .26f;
        const float MagnetRadius = 2.2f, GiveUp = 8f, Size = .46f;
        Transform target, art, shadow;
        SpriteRenderer icon, shade;
        Vector3 from, land, pullFrom;
        float age, pullAt = -1;
        Action arrive;
        bool delivered;

        public static WorldDrop Spawn(Sprite sprite, Vector3 from, Vector3 land, Transform target, float delay, Action arrive)
        {
            var go = new GameObject("drop");
            go.transform.position = from;
            var d = go.AddComponent<WorldDrop>();
            d.from = from; d.land = land; d.target = target; d.arrive = arrive; d.age = -delay;
            d.art = new GameObject("art").transform; d.art.SetParent(go.transform, false);
            d.icon = new GameObject("icon").AddComponent<SpriteRenderer>();
            d.icon.transform.SetParent(d.art, false);
            d.icon.sprite = sprite; d.icon.sortingOrder = 40;
            float span = sprite ? Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y) : 1;
            d.icon.transform.localScale = Vector3.one * (Size / Mathf.Max(span, .01f));
            d.shade = new GameObject("drop shadow").AddComponent<SpriteRenderer>();
            d.shadow = d.shade.transform; d.shadow.SetParent(go.transform, true);
            d.shade.sprite = UI.UiKit.FlatCircle; d.shade.color = new Color(.22f, .15f, .09f, .26f); d.shade.sortingOrder = 39;
            d.shadow.rotation = Quaternion.Euler(90, 0, 0);
            d.Pose(from, 0, 0);
            return d;
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age < 0) return;
            Vector3 p; float sx = 1, sy = 1;
            if (pullAt < 0)
            {
                if (age < PopTime)
                {
                    float k = age / PopTime, e = 1 - (1 - k) * (1 - k);   // eases out across the ground
                    p = Vector3.Lerp(from, land, e);
                    p.y = Mathf.Lerp(from.y, land.y, k) + 4 * Apex * k * (1 - k);
                    sx = sy = Mathf.Lerp(.5f, 1, Mathf.Clamp01(k * 3.5f));
                }
                else if (age < PopTime + BounceTime)
                {
                    float b = (age - PopTime) / BounceTime;
                    p = land + Vector3.up * (4 * .13f * b * (1 - b));
                    if (b < .35f) { float q = Mathf.Sin(Mathf.PI * b / .35f); sx = 1 + .18f * q; sy = 1 - .18f * q; }
                }
                else
                {
                    float idle = age - PopTime - BounceTime;
                    p = land + Vector3.up * (.035f * (1 - Mathf.Cos(idle * 4.2f)));
                    bool near = target && Flat(target.position - land) < MagnetRadius;
                    if ((idle >= Rest && (near || !target)) || age > GiveUp) { pullAt = age; pullFrom = p; }
                }
            }
            else
            {
                float k = Mathf.Clamp01((age - pullAt) / PullTime), e = k * k;
                var chest = target ? target.position + Vector3.up * .95f : pullFrom + Vector3.up * .8f;
                p = Vector3.Lerp(pullFrom, chest, e) + Vector3.up * (.32f * Mathf.Sin(Mathf.PI * k));
                sx = sy = Mathf.Lerp(1, .45f, e);
                if (k >= 1) { Deliver(); Destroy(gameObject); return; }
            }
            Pose(p, sx, sy);
        }

        void Pose(Vector3 p, float sx, float sy)
        {
            transform.position = p;
            art.localScale = new Vector3(sx, sy, 1);
            var cam = Camera.main;
            if (cam) art.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
            float h = Mathf.Max(0, p.y - land.y);
            shadow.position = new Vector3(p.x, land.y + .02f, p.z);
            shadow.localScale = Vector3.one * (.3f * Mathf.Lerp(1, .55f, Mathf.Clamp01(h / 1.1f)) * Mathf.Max(sx, .01f));
            var c = shade.color; c.a = (pullAt < 0 ? .26f : .26f * (1 - Mathf.Clamp01((age - pullAt) / (PullTime * .6f)))) * (age < 0 ? 0 : 1);
            shade.color = c;
            icon.enabled = age >= 0;
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
        public string Debug() => $"drop at {transform.position} land {land} age {age:0.00} pull {pullAt:0.00} target {(target ? target.name : "none")}";

        void Deliver()
        {
            if (delivered) return;
            delivered = true;
            arrive?.Invoke();
        }

        void OnDestroy() => Deliver();
    }
}
