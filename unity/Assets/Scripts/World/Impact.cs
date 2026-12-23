using UnityEngine;

namespace Lingmu.World
{
    public static class Impact
    {
        public static string KindOf(string verb) => verb switch
        {
            "砍树" or "开路" => "wood", "敲石头" => "stone", "挖雾晶" => "crystal",
            "开垦" or "播种" => "dirt", "浇水" => "water", "摘浆果" or "割草" or "收获" => "leaf", _ => null
        };

        // Capture only rendered geometry, never duplicate the plot component, scripts or colliders.
        // The farm presenter may rebuild the tile immediately after Harvest, before the hand reaches it.
        public static GameObject HarvestSprig(Vector3 at)
        {
            var root = new GameObject("harvest rebound"); root.transform.position = at;
            bool copied = false;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (!mf.sharedMesh || !mf.TryGetComponent<MeshRenderer>(out var r) || !r.enabled) continue;
                var b = r.bounds; var d = b.center - at;
                if (Mathf.Abs(d.x) > .49f || Mathf.Abs(d.z) > .49f || d.y < .025f || d.y > 1.2f ||
                    b.size.y < .065f || b.size.y > 1.65f || b.size.x > 1.28f || b.size.z > 1.28f) continue;
                bool plant = false;
                for (var t = mf.transform; t; t = t.parent)
                {
                    var n = t.name.ToLowerInvariant();
                    if (n.Contains("crop") || n.Contains("plant") || n.Contains("plot") || n.Contains("farm")) { plant = true; break; }
                }
                if (!plant) continue;
                var part = PropFx.Child(root.transform, "picked stem", Vector3.zero);
                part.SetPositionAndRotation(mf.transform.position, mf.transform.rotation); part.localScale = mf.transform.lossyScale;
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var dst = part.gameObject.AddComponent<MeshRenderer>(); dst.sharedMaterials = r.sharedMaterials;
                var mpb = new MaterialPropertyBlock(); r.GetPropertyBlock(mpb); dst.SetPropertyBlock(mpb);
                copied = true;
            }
            if (!copied)
            {
                for (int i = 0; i < 4; i++)
                {
                    var leaf = PropFx.Piece(root.transform, "leaf", Vector3.up * .14f, new Vector3(.09f, .26f, .09f),
                        PropFx.Green, PrimitiveType.Sphere).transform;
                    leaf.localRotation = Quaternion.Euler(0, 90 * i, 0) * Quaternion.Euler(32, 0, 0);
                    leaf.localPosition += leaf.up * .08f;
                }
            }
            return root;
        }

        static HitReaction Reaction(GameObject target) =>
            target.GetComponent<HitReaction>() ?? target.AddComponent<HitReaction>();

        // A final swing consumes the resource before the tool lands. Keep the prop in view without
        // starting its fall (or letting an earlier wobble expire) until Hit supplies the contact.
        internal static void AwaitContact(GameObject target) => Reaction(target).enabled = false;

        public static void Hit(GameObject target, Vector3 at, string kind, bool breaks, Vector3 hero) =>
            Hit(target, at, kind, breaks, hero, null);
        public static void Hit(GameObject target, Vector3 at, string kind, bool breaks, Vector3 hero, Vector3? tip)
        {
            if (kind == null) return;
            if (kind == "water")
            {
                var dir = Vector3.ProjectOnPlane(at - hero, Vector3.up).normalized;
                if (dir.sqrMagnitude < .1f) dir = Vector3.forward;
                var source = tip ?? (hero + dir * .27f + Vector3.up * .68f);
                // 12-12 (QT, F5 wiring): drops along the pour, a wet patch, a ring and a little spray (GameplayFx, pooled) replace
                // the particle-system arc
                GameplayFx.Water(source, new Vector3(at.x, at.y + .025f, at.z));
                return;
            }
            if (target)
            {
                var b = ModelLibrary.Bounds(target);
                var toHero = Vector3.ProjectOnPlane(hero - b.center, Vector3.up).normalized;
                at = new Vector3(b.center.x, Mathf.Min(b.min.y + .55f, b.center.y), b.center.z) + toHero * Mathf.Min(b.extents.x, .35f);
                if (tip.HasValue && kind is ("wood" or "stone" or "crystal"))
                {
                    if (kind == "wood")
                    {
                        var trunk = target.transform.position;
                        var face = Vector3.ProjectOnPlane(hero - trunk, Vector3.up).normalized;
                        at = trunk + face * .28f;
                        at.y = Mathf.Clamp(tip.Value.y, hero.y + .36f, hero.y + .62f);
                    }
                    else
                    {
                        at = b.ClosestPoint(tip.Value);
                        at.y = Mathf.Max(at.y, b.max.y - .04f);
                    }
                }
                var r = Reaction(target);
                r.enabled = true;
                r.Init(kind, breaks, hero);
                if (kind == "wood") r.CrownLeaves(b.center + Vector3.up * b.extents.y * .46f, b.extents.x * .72f);
            }
            // 12-12 (QT, F5 wiring): each material its own contact (chips, bark dust and leaves; stone grit, one crystal glint;
            // ochre clods); anything else keeps the generic puff
            if (kind == "wood") GameplayFx.Chop(at, hero - at);
            else if (kind is "stone" or "crystal") GameplayFx.Mine(at, hero - at, kind == "crystal");
            else if (kind == "dirt") GameplayFx.Hoe(at, hero - at);
            else if (kind != "leaf") Puff(at, kind, .09f);   // leaf contacts (Cut/Harvest) are chosen by verb in GameSession
            if (kind is "wood" or "stone" or "crystal") Player.OrbitCamera.Kick(breaks ? .054f : .031f);
        }

        public static void Puff(Vector3 at, string kind, float radius = .1f)
        {
            // 12-23 (Claude): the drawn burst carries the moment, the specks below only fly out of it; specks alone looked like spilled confetti
            float wide = .55f + 1.5f * radius;
            switch (kind)
            {
                case "crystal": ToonFx.Glint(at, wide * 1.25f); ToonFx.Poof(at - Vector3.up * .12f * wide, wide, FlipInk.Smoke, .04f); break;
                case "stone": ToonFx.Poof(at, wide, FlipInk.Smoke); ToonFx.Tap(at, wide * .8f, FlipInk.Stone); break;
                case "wood": ToonFx.Splinters(at, wide); break;
                case "water": break;                                        // GameplayFx.Splash draws the crown
                case "dirt": ToonFx.Clods(at, wide, FlipInk.Soil); break;
                default: ToonFx.Shed(at, wide); break;
            }
            switch (kind)
            {
                case "wood":   // docs/28 #4 (Luma Island: 6-10 chips at the hit): fewer, heavier splinters; the crown sheds the leaves
                    PropFx.Bits(at, "chip", new Color(.58f, .36f, .19f), new Color(.95f, .79f, .54f), 10, 1.85f, 1.25f, .085f, .62f, radius); break;
                case "stone":
                    PropFx.Bits(at, "white", new Color(.48f, .48f, .51f), new Color(.83f, .81f, .76f), 16, 1.93f, 1.26f, .063f, .61f, radius); break;
                case "crystal":
                    PropFx.Bits(at, "star", new Color(.49f, .76f, 1), PropFx.Cream, 21, 1.55f, .64f, .098f, .82f, radius); break;
                case "dirt":
                    PropFx.Bits(at, "drop", new Color(.47f, .31f, .20f), new Color(.70f, .51f, .30f), 17, 1.31f, .92f, .074f, .58f, radius); break;
                case "water":
                    // 12-13 (QV, review round 11): Keep isolated water contacts as translucent and small as the pooled splash. 建议
                    PropFx.Bits(at, "drop", new Color(.70f, .93f, 1, .38f), new Color(.97f, 1, 1, .58f),
                        5, .56f, .52f, .047f, .27f, radius); break;
                case "leaves":
                    PropFx.Bits(at, "leaf", PropFx.Green, new Color(.83f, .87f, .39f), 10, .49f, .13f, .11f, 1.4f, radius); break;
                default:
                    PropFx.Bits(at, "leaf", PropFx.Green, new Color(.94f, .88f, .47f), 13, .97f, .44f, .096f, .77f, radius); break;
            }
        }
    }

    public class WaterArc : MonoBehaviour
    {
        // 12-13 (QV, review round 11): Legacy callers use the same plot trajectory and timed splash without a second white emitter.
        public void Init(Vector3 from, Vector3 to)
        {
            GameplayFx.Water(from, to);
            Destroy(gameObject);
        }
    }

    // 11-29 (docs/28, Luma Island comparison): a struck tree leans away from the hero ~9° and springs back two or three
    // times (it used to wobble ±5° four times a second); the crown drops its leaves a beat (0.05 s) after the chips; a
    // felled tree falls away in 0.55 s, slow first then fast (t^2.3), bounces once, bursts into leaves and dust and fades
    // out where it lies (it used to sink into the ground).
    // 12-04: a tree or rock that grows back (home island, Rules/HomeWild) is hidden and set back to its pose when it
    // breaks instead of destroyed, so the area can show it again on the morning it stands again
    public class Regrows : MonoBehaviour { }

    public class HitReaction : MonoBehaviour
    {
        string kind; bool breaks, started, secondary;
        float age, leavesAt = -1;
        Quaternion rot; Vector3 pos, scale, axis, away;
        const float FallDelay = .08f, FallTime = .55f, BounceTime = .12f, FadeFrom = .30f, FadeTime = .38f;
        public void CrownLeaves(Vector3 at, float radius) { leavesAt = .05f; }   // the rustle only (QT, F5 wiring)
        void Finish()
        {
            if (!GetComponent<Regrows>()) { Destroy(gameObject); return; }
            transform.SetPositionAndRotation(pos, rot); transform.localScale = scale;
            gameObject.SetActive(false); Destroy(this);
        }
        public void Init(string k, bool b, Vector3 hero)
        {
            if (!started) { rot = transform.rotation; pos = transform.position; scale = transform.localScale; started = true; }
            if (b && !breaks && k == "wood") Lingmu.UI.GameAudio.Play("creak", .7f);   // docs/28 #7: the trunk gives way
            kind = k; breaks |= b; age = 0; secondary = false;
            away = Vector3.ProjectOnPlane(pos - hero, Vector3.up).normalized;
            if (away.sqrMagnitude < .1f) away = Vector3.forward;
            axis = Vector3.Cross(Vector3.up, away);
        }
        void Update()
        {
            age += Time.deltaTime;
            if (leavesAt >= 0 && age >= leavesAt)
            { leavesAt = -1; Lingmu.UI.GameAudio.Play("rustle", .55f, .1f); }   // 12-12 (QT, F5 wiring): GameplayFx.Chop drops the leaves now
            float wave = Mathf.Exp(-6 * age) * Mathf.Sin(27 * age);
            if (kind == "leaf")
            {
                float pull = Mathf.Sin(Mathf.PI * Mathf.Clamp01(age / .31f));
                float s = breaks ? 1 - Mathf.SmoothStep(0, .998f, (age - .27f) / .30f) : 1;
                transform.localScale = Vector3.Scale(scale, new Vector3(1 + .18f * wave, 1 - .27f * wave, 1 + .18f * wave)) * s;
                transform.position = pos + Vector3.up * (pull * .09f);
                transform.rotation = Quaternion.AngleAxis(7 * wave, axis) * rot;
                if (breaks && age >= .58f) { Finish(); return; }
            }
            else if (breaks && kind == "wood")
            {
                float t = Mathf.Clamp01((age - FallDelay) / FallTime);
                float landed = age - FallDelay - FallTime;                       // < 0 while falling
                float angle = 88 * Mathf.Pow(t, 2.3f);
                if (landed >= 0 && landed < BounceTime) angle -= 4 * Mathf.Sin(Mathf.PI * landed / BounceTime);
                transform.rotation = Quaternion.AngleAxis(angle, axis) * rot;
                if (!secondary && t >= 1)
                {
                    // 12-12 (QT, F5 wiring): the trunk's landing is its own beat: ground dust fans out along the fall
                    secondary = true;
                    GameplayFx.Dust(pos + away * .76f, away, landing: true);
                    Lingmu.UI.GameAudio.Play("fell"); Player.OrbitCamera.Kick(.05f);
                }
                if (landed >= FadeFrom)
                {
                    float k = Mathf.SmoothStep(0, 1, (landed - FadeFrom) / FadeTime);
                    transform.localScale = scale * (1 - .999f * k);
                }
                if (landed >= FadeFrom + FadeTime + .02f) Finish();
                return;
            }
            else if (breaks)
            {
                float t = Mathf.Clamp01(age / .105f), shrink = Mathf.SmoothStep(1, .002f, (age - .105f) / .20f);
                transform.localScale = Vector3.Scale(scale, new Vector3(1 + .14f * t, 1 - .22f * t, 1 + .14f * t)) * shrink;
                if (!secondary && t >= 1)
                {
                    secondary = true;
                    // 12-12 (QT, F5 wiring): GameplayFx.Mine already threw the grit at the contact; the crumble keeps only its sound
                    Lingmu.UI.GameAudio.Play(kind == "crystal" ? "sparkle" : "crumble");
                }
                if (age >= .32f) Finish();
                return;
            }
            else if (kind == "wood")
            {
                float lean = 9 * Mathf.Exp(-5.2f * age) * Mathf.Sin(19.6f * age);   // away from the hero first
                transform.rotation = Quaternion.AngleAxis(lean, axis) * rot;
            }
            else
            {
                transform.localScale = scale * (1 - .075f * Mathf.Abs(wave));
                transform.position = pos + away * (.034f * wave);
            }
            if (!breaks && age > .80f)
            { transform.rotation = rot; transform.localScale = scale; transform.position = pos; Destroy(this); }
        }
    }
}
