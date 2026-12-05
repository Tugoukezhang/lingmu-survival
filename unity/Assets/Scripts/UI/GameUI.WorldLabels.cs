using System.Collections.Generic;
using Lingmu.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public partial class GameUI
    {
        // Native tags supply their current text and alert meter. One overlay draws their whole contents,
        // so a balloon cannot leave individual letters poking around its edge.
        sealed class ActorTag
        {
            public WorldTag tag;
            public TMP_Text[] words;
            public Transform fill;
            public readonly Dictionary<Renderer, bool> originalVisibility = new Dictionary<Renderer, bool>();
            public bool used;
            public string Words
            {
                get
                {
                    if (tag.Wild) return tag.Wild.DisplayName;
                    for (int i = words.Length - 1; i >= 0; i--)
                        if (words[i] && words[i].isActiveAndEnabled && words[i].text.Length > 0) return words[i].text;
                    return null;
                }
            }
        }

        struct WorldLabel
        {
            public Spot spot;
            public ActorTag actor;
            public Vector3 anchor;
            public Vector2 screen;
            public float distance;
            public bool active;
            public int order;
            public bool Same(WorldLabel other)
            {
                if (actor != null && other.actor != null) return actor == other.actor;
                if (spot == null || other.spot == null || spot.kind != other.spot.kind) return false;
                if (spot.key != null || other.spot.key != null) return spot.key == other.spot.key;
                return (spot.pos - other.spot.pos).sqrMagnitude < .08f;
            }
        }

        sealed class LabelSlot
        {
            public Image plate, icon;
            public RectTransform meter;
            public TextMeshProUGUI text;
            public CanvasGroup group;
            public WorldLabel source;
            public string raw, mood;
            public bool occupied, selected;
            public float width;
        }

        readonly LabelSlot[] labelSlots = new LabelSlot[3];
        readonly List<WorldLabel> labelCandidates = new List<WorldLabel>();
        readonly List<Spot> nearbySpots = new List<Spot>();
        readonly List<Renderer> tagRenderers = new List<Renderer>();
        readonly List<ActorTag> actorTags = new List<ActorTag>();
        readonly List<UnityEngine.Rect> labelRects = new List<UnityEngine.Rect>(3);
        RectTransform labelLayer;
        float nextSpots;

        void BuildWorldLabels()
        {
            labelLayer = Rect("world labels", hudRoot).Fill(); labelLayer.SetAsFirstSibling();
            for (int i = 0; i < labelSlots.Length; i++)
            {
                var v = labelSlots[i] = new LabelSlot();
                v.plate = Panel(labelLayer, "world label", Cream, Capsule, false);
                v.plate.Dock(0, 0, .5f, .5f, 0, 0, 160, 44);
                v.icon = KitImage(v.plate.transform, "quest_mark", 32);
                v.icon.Dock(0, .5f, 0, .5f, 10, 0, 32, 32);
                v.text = Single(Label(v.plate.transform, "", FsMin, WoodDark, true));
                v.text.richText = false;
                v.meter = Panel(v.plate.transform, "notice", WoodMid, Capsule, false).LowL(12, 2, 0, 4);
                v.group = v.plate.gameObject.AddComponent<CanvasGroup>();
                v.group.alpha = 0; v.group.blocksRaycasts = v.group.interactable = false;
            }
            ObserveWorldTags();
        }

        void OnEnable() { if (labelLayer) ObserveWorldTags(); }
        void OnDisable()
        {
            if (!labelLayer) return;
            ReleaseWorldLabels();
            foreach (var slot in labelSlots) { slot.group.alpha = 0; slot.occupied = false; }
            if (orbit) orbit.FrameDock(null);
        }

        void ObserveWorldTags()
        {
            TMPro_EventManager.TEXT_CHANGED_EVENT.Add(WorldTextChanged);
            foreach (var tag in FindObjectsByType<WorldTag>(FindObjectsInactive.Include, FindObjectsSortMode.None)) TrackTag(tag);
        }

        void WorldTextChanged(Object source)
        {
            if (source is TextMeshPro text && text.transform.parent && text.transform.parent.TryGetComponent(out WorldTag tag)) TrackTag(tag, text);
        }

        void TrackTag(WorldTag tag, TMP_Text changed = null)
        {
            if (!tag || tag.gameObject.scene != gameObject.scene) return;
            ActorTag actor = null;
            foreach (var known in actorTags) if (known.tag == tag) { actor = known; break; }
            if (actor == null)
            {
                actor = new ActorTag { tag = tag }; actorTags.Add(actor);
            }
            if (tag.Wild) return;
            if (actor.words == null || changed && System.Array.IndexOf(actor.words, changed) < 0)
                actor.words = tag.GetComponentsInChildren<TMP_Text>(true);
            if (!actor.fill) actor.fill = tag.transform.Find("fill");
            // TMP may add a child renderer when a new Chinese glyph needs a fallback font.
            tag.GetComponentsInChildren(true, tagRenderers);
            foreach (var r in tagRenderers)
            {
                if (!actor.originalVisibility.ContainsKey(r)) actor.originalVisibility.Add(r, r.forceRenderingOff);
                r.forceRenderingOff = true;
            }
            tagRenderers.Clear();
        }

        void ReleaseWorldLabels()
        {
            TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(WorldTextChanged);
            foreach (var a in actorTags)
                foreach (var part in a.originalVisibility)
                    if (part.Key) part.Key.forceRenderingOff = part.Value;
            actorTags.Clear();
        }

        static float AnchorHeight(string kind) => kind switch
        {
            "tent" => 1.85f, "dock" or "airship" => 1.58f, "npc" => 1.48f,
            "fish" => .38f, "gather" or "wild" or "plot" => .86f, _ => 1.22f
        };

        void LayoutWorldLabels()
        {
            if (!labelLayer || !session.player) return;
            var cam = Camera.main;
            if (!cam || openPanel != null || session.Battle != null || !canvas.enabled)
            {
                foreach (var slot in labelSlots) { slot.group.alpha = 0; slot.occupied = false; }
                return;
            }
            var hero = session.player.position;
            var aimed = (session.Area as ExpeditionArea)?.AimedPet;
            var head = HeadRect(cam, hero);
            if (Time.unscaledTime >= nextSpots)
            {
                nearbySpots.Clear();
                if (session.Area) nearbySpots.AddRange(session.Area.MapSpots());
                nextSpots = Time.unscaledTime + .4f;
            }

            labelCandidates.Clear();
            void Offer(Spot s, ActorTag a, bool active)
            {
                if (s == null && (a == null || a.Words == null)) return;
                var feet = s != null ? s.pos : a.tag.transform.parent.position;
                var pet = a?.tag.Wild;
                float d = pet ? pet.GroundDistanceSquared(hero) : (feet - hero).sqrMagnitude;
                // Keep the actual throw target through the arm animation even if the interaction prompt changes.
                bool aiming = aimed && pet == aimed;
                if (!active && !aiming && (pet ? d > WildPet.TagRange * WildPet.TagRange : d > 81)) return;
                var anchor = a != null ? a.tag.transform.position : feet + Vector3.up * AnchorHeight(s.kind);
                var item = new WorldLabel { spot = s, actor = a, anchor = anchor, active = active || aiming, distance = d, order = labelCandidates.Count };
                if (!ProjectLabel(cam, anchor, out item.screen, item.active)) return;
                if (labelCandidates.Count > 0 && labelCandidates[0].active && item.Same(labelCandidates[0])) return;
                labelCandidates.Add(item);
            }

            for (int i = actorTags.Count - 1; i >= 0; i--)
            {
                if (!actorTags[i].tag) actorTags.RemoveAt(i);
                else actorTags[i].used = false;
            }
            ActorTag OwnerTag(Spot s)
            {
                if (s == null || !(s.kind is "npc" or "throw") && !(s.data is Component)) return null;
                foreach (var a in actorTags)
                {
                    if (!a.tag.isActiveAndEnabled) continue;
                    var owner = a.tag.transform.parent;
                    if (s.data is Component c && c.transform == owner ||
                        s.kind == "npc" && (owner.position - s.pos).sqrMagnitude < .09f)
                    { a.used = true; return a; }
                }
                return null;
            }
            if (spot != null) Offer(spot, OwnerTag(spot), true);
            foreach (var s in nearbySpots)
                if (s.kind != "expand" || !(session.S.world?.expanded ?? false)) Offer(s, OwnerTag(s), false);
            foreach (var a in actorTags)
                if (!a.used && a.tag.isActiveAndEnabled) Offer(null, a, false);
            labelCandidates.Sort((a, b) =>
            {
                int active = b.active.CompareTo(a.active);
                if (active != 0) return active;
                int d = a.distance.CompareTo(b.distance);
                return d != 0 ? d : a.order.CompareTo(b.order);
            });

            foreach (var slot in labelSlots) slot.selected = false;
            labelRects.Clear();
            int accepted = 0;
            foreach (var item in labelCandidates)
            {
                if (orbit && orbit.HidesAnchor(item.anchor)) continue;
                LabelSlot slot = null;
                foreach (var v in labelSlots)
                    if (v.occupied && v.source.Same(item)) { slot = v; break; }
                if (slot == null)
                    foreach (var v in labelSlots) if (!v.occupied) { slot = v; break; }
                if (slot != null)
                {
                    BindLabel(slot, item);
                    slot.selected = PlaceLabel(slot, item.screen, head);
                    if (!slot.selected) { slot.occupied = false; slot.group.alpha = 0; continue; }
                }
                if (++accepted == labelSlots.Length) break;
            }

            float step = 6 * Time.unscaledDeltaTime;
            foreach (var slot in labelSlots)
            {
                if (!slot.occupied) continue;
                if (!slot.selected)
                {
                    // Still place the outgoing chip safely while it fades. Behind a solid, hide the entire group immediately.
                    var wild = slot.source.actor?.tag ? slot.source.actor.tag.Wild : null;
                    if (wild && aimed != wild && spot?.data as WildPet != wild && wild.GroundDistanceSquared(hero) > WildPet.TagRange * WildPet.TagRange ||
                        !ProjectLabel(cam, slot.source.anchor, out var at, slot.source.active) || orbit && orbit.HidesAnchor(slot.source.anchor) ||
                        !PlaceLabel(slot, at, head)) slot.group.alpha = 0;
                }
                slot.group.alpha = Mathf.MoveTowards(slot.group.alpha, slot.selected ? 1 : 0, step);
                if (slot.group.alpha == 0 && !slot.selected) slot.occupied = false;
            }
        }

        bool ProjectLabel(Camera cam, Vector3 world, out Vector2 at, bool active = false)
        {
            var p = cam.WorldToScreenPoint(world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(labelLayer, p, null, out at);
            at -= labelLayer.rect.min;
            return p.z >= cam.nearClipPlane && p.z <= cam.farClipPlane && (active || cam.pixelRect.Contains(p));
        }

        UnityEngine.Rect HeadRect(Camera cam, Vector3 feet)
        {
            var right = cam.transform.right * .48f;
            ProjectLabel(cam, feet + Vector3.up * .74f - right, out var lo);
            ProjectLabel(cam, feet + Vector3.up * (GameSession.HeroHeight + .23f) + right, out var hi);
            return UnityEngine.Rect.MinMaxRect(lo.x - 10, lo.y - 10, hi.x + 10, hi.y + 10);
        }

        bool PlaceLabel(LabelSlot v, Vector2 at, UnityEngine.Rect head)
        {
            var size = v.plate.rectTransform.sizeDelta;
            var area = labelLayer.rect.size;
            if (area.x < size.x + 24 || area.y < size.y + 24) return false;
            for (int i = 0; i < 5; i++)
            {
                var p = at;
                if (i == 0) p.y += size.y * .5f + 9;
                if (i == 1) p.y = Mathf.Max(at.y, head.yMax) + size.y * .5f + 12;
                if (i == 2) p.x = Mathf.Max(at.x, head.xMax) + size.x * .5f + 12;
                if (i == 3) p.x = Mathf.Min(at.x, head.xMin) - size.x * .5f - 12;
                if (i == 4) p.y = Mathf.Min(at.y, head.yMin) - size.y * .5f - 12;
                p.x = Mathf.Clamp(p.x, size.x * .5f + 12, area.x - size.x * .5f - 12);
                p.y = Mathf.Clamp(p.y, size.y * .5f + 12, area.y - size.y * .5f - 12);
                var rect = new UnityEngine.Rect(p - size * .5f, size);
                if (rect.Overlaps(head)) continue;
                bool overlap = false;
                foreach (var placed in labelRects) if (rect.Overlaps(placed)) { overlap = true; break; }
                if (overlap) continue;
                labelRects.Add(rect); v.plate.rectTransform.anchoredPosition = p; return true;
            }
            return false;
        }

        void BindLabel(LabelSlot v, WorldLabel item)
        {
            var s = item.spot;
            string raw = s?.kind switch
            {
                "fish" => s.verb == "钓鱼" ? "钓点" : s.label == "!" ? "咬钩了" : "浮漂",
                "dock" => "飞艇码头", _ => s?.label
            };
            if (string.IsNullOrEmpty(raw)) raw = s != null && MapKinds.TryGetValue(s.kind, out var kind) ? kind.label : item.actor?.Words ?? s?.verb;
            if (string.IsNullOrEmpty(raw)) raw = s?.kind == "lighthouse" ? "灯塔" : "目的地";
            // Keep a resident's short greeting and a wild pet's alert visible even when that actor is the selected spot.
            var wild = item.actor?.tag.Wild;
            if (wild) raw = wild.DisplayName;
            string mood = wild ? wild.StateMark : item.actor?.Words;
            if (v.raw != raw || v.mood != mood || v.source.active != item.active || !v.occupied || v.source.spot?.verb != s?.verb)
            {
                int split = raw.IndexOf(" ·", System.StringComparison.Ordinal);
                string caption = split < 0 ? raw : raw.Substring(0, split);
                v.text.richText = wild;
                if (wild && mood != null) caption += " <size=80%>" + mood + "</size>"; // 建议：状态符号为名字字号的 80%
                else if (!wild && s != null && !string.IsNullOrEmpty(mood) && !mood.StartsWith("Lv.")) caption += " · " + mood;
                bool icon = item.active && !wild;
                v.icon.enabled = icon;
                if (icon) v.icon.sprite = Kit(ActionIcon(s?.verb ?? "")) ?? Kit("quest_mark");
                v.text.text = caption; v.text.Pad(icon ? 46 : 12, 0, 12, 0);
                v.width = Mathf.Clamp(v.text.GetPreferredValues(caption).x + (icon ? 64 : 32), 68, 520);
                v.plate.color = item.active ? Picked : Cream;
                v.raw = raw; v.mood = mood;
            }
            v.plate.rectTransform.sizeDelta = new Vector2(Mathf.Min(v.width, Mathf.Max(1, labelLayer.rect.width - 24)), item.active ? 48 : 40);
            var fill = item.actor?.fill;
            float progress = wild ? wild.Suspicion : fill && fill.gameObject.activeInHierarchy ? Mathf.Clamp01(fill.localScale.x / .46f) : 0;
            v.meter.gameObject.SetActive(progress > 0);
            if (progress > 0)
            {
                v.meter.sizeDelta = new Vector2((v.width - 24) * progress, 4);
                v.meter.GetComponent<Image>().color = wild && wild.Alarmed ? Hex("f0874f") : WoodMid;
            }
            v.source = item; v.occupied = true;
        }
    }
}
