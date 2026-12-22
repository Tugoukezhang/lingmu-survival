using System.Collections.Generic;
using Lingmu.Game;
// 12-13 (QV, review round 11): Ignore flame cards when measuring the solid hearth.
using Lingmu.World;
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
            public bool used, drivenHeight;
            public float restTagY = float.NaN, bodyTop = float.NaN;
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
            public int priority;
            public bool Before(WorldLabel other) => priority != other.priority ? priority < other.priority : distance < other.distance;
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
            // 12-12 (QT, precision round): Cache the speech paper, medal and pointer with the pooled world label. 建议
            public Image plate, icon, tail;
            // 12-13 (QW, owner feedback): 物件图标直接使用标签底色，移除多余底座节点。 建议
            public RectTransform speech, speechTip, nameTint;
            public RectTransform meter;
            public TextMeshProUGUI text;
            public CanvasGroup group;
            public WorldLabel source;
            public string caption, verb;
            public bool occupied, selected;
            public UnityEngine.Rect rect;
        }

        const int MaxLabels = 3; // 建议
        const float PlaceRange = 6f; // 建议
        const float NameRange = 7f; // 建议
        const float HudMarginPx = 6f; // 建议
        const float HeadClearance = .25f; // 建议

        struct LabelLook
        {
            public string raw, mood, caption;
            public bool rich, icon, withSpot;
            public float width;
            public int frame;
        }

        readonly LabelSlot[] labelSlots = new LabelSlot[MaxLabels];
        readonly List<WorldLabel> labelCandidates = new List<WorldLabel>();
        readonly List<Spot> nearbySpots = new List<Spot>();
        readonly List<Renderer> tagRenderers = new List<Renderer>();
        readonly List<ActorTag> actorTags = new List<ActorTag>();
        readonly List<UnityEngine.Rect> labelRects = new List<UnityEngine.Rect>(MaxLabels);
        readonly List<UnityEngine.Rect> labelHudRects = new List<UnityEngine.Rect>();
        readonly List<LabelLook> labelLooks = new List<LabelLook>();
        readonly Dictionary<Transform, float> untaggedTops = new Dictionary<Transform, float>();
        // 12-13 (QV, review round 11): Map and action spots share a position, even for a newly built expedition fire.
        readonly Dictionary<Vector3, Renderer[]> labelProps = new Dictionary<Vector3, Renderer[]>();
        readonly Vector3[] labelCorners = new Vector3[4];
        RectTransform labelLayer, labelMenu, labelCoins, labelNorth;
        TextMeshProUGUI labelRuler;
        UnityEngine.Rect labelSafe;
        // 12-13 (QW, owner feedback): 复用深色纸底，避免绑定时重复解析色值。 建议
        static readonly Color LabelPaper = Hex("594130", .90f);
        Color labelAlarmColor;
        float nextSpots, labelHudPad;

        void BuildWorldLabels()
        {
            labelLayer = Rect("world labels", hudRoot).Fill(); labelLayer.SetAsFirstSibling();
            labelMenu = bagCell.transform.parent as RectTransform;
            labelCoins = cloverText.transform.parent as RectTransform;
            labelNorth = miniRoot.Find("north") as RectTransform;
            labelRuler = Single(Label(labelLayer, "", FsMin, WoodDark, true));
            labelRuler.enabled = false;
            labelAlarmColor = Hex("f0874f");
            for (int i = 0; i < labelSlots.Length; i++)
            {
                var v = labelSlots[i] = new LabelSlot();
                // 12-13 (QW, owner feedback): 加深被动标签并加边影，亮窗和暗景都能分开。 建议
                // 12-13 (QW, owner feedback): 使用统一的世界名签。 建议
                v.plate = Panel(labelLayer, "world label", CreamDark, WorldTagCard, false);
                v.plate.Dock(0, 0, .5f, .5f, 0, 0, 160, 50);
                // 12-12 (QT, precision round): A cream speech bubble replaces only the resident's backing. Keep the pooled hit and the original caption. 建议
                v.tail = Panel(v.plate.transform, "tail", FloatInk, Direction, false);
                v.tail.Dock(.5f, 0, .5f, .5f, 0, -4, 26, 12).localRotation = Quaternion.Euler(0, 0, 180);
                v.speech = Panel(v.plate.transform, "speech", Color.white, GoalWash, false).rectTransform.Fill();
                v.speechTip = Rect("speech tip", v.speech).Dock(.5f, 0, .5f, 0, 0, 0, 52, 25);
                Tail(v.speechTip, 26, Cream, WoodMid);
                v.nameTint = Panel(v.speech, "name tint", Picked, Capsule, false).rectTransform;
                // 12-13 (QW, owner feedback): 图标和文本共用同一张标签，留足左边距。 建议
                v.icon = KitImage(v.plate.transform, "quest_mark", 36);
                v.icon.Dock(0, .5f, .5f, .5f, 30, 0, 36, 36);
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
            actorTags.Clear(); untaggedTops.Clear(); labelLooks.Clear();
            // 12-13 (QV, review round 11): Release scene references with the actor cache.
            labelProps.Clear();
        }

        static float AnchorHeight(string kind) => kind switch
        {
            "tent" => 1.85f, "dock" or "airship" => 1.58f, "npc" => 1.48f,
            "fish" => .38f, "gather" or "wild" or "plot" => .86f, _ => 1.22f
        };

        static bool NameSpot(Spot s) => s?.kind is "npc" or "pet";

        // 12-13 (QV, review round 11): The interaction tile can be off centre. Resolve the actual model once per facility.
        static bool PropSpot(Spot s) => s?.kind is "campfire" or "mail" or "storage" or "fire";

        Transform LabelProp(Spot s)
        {
            if (session.Area is HomeArea home && s.kind == "mail") return home.transform.Find("mailbox");
            var props = GameObject.Find("Props");
            if (!props || props.scene != gameObject.scene) return null;
            if (s.kind == "campfire") return props.transform.Find("C15_campfire_lit");
            if (s.kind == "storage") return props.transform.Find("C10_storage");
            // 12-13 (QV, review round 11): Every expedition hearth has the same name. Its emitter sits over its own tile.
            foreach (var fx in props.GetComponentsInChildren<FxEmitter>(true))
                if (fx.kind == "fire" && IslandWalkMap.TileAt(fx.transform.position) == IslandWalkMap.TileAt(s.pos))
                    return fx.transform.parent;
            return null;
        }

        // 12-13 (QV, review round 11): Use the visible mesh union, excluding smoke, animated light and foot decals.
        bool PropTop(Spot s, out Vector3 top)
        {
            top = default;
            if (!labelProps.TryGetValue(s.pos, out var parts))
            {
                var root = LabelProp(s);
                if (!root) return false;
                root.GetComponentsInChildren(true, tagRenderers);
                tagRenderers.RemoveAll(r => !(r is MeshRenderer or SkinnedMeshRenderer) ||
                    r.name is "contact shadow" or "fire pool" || r.GetComponentInParent<FxEmitter>(true));
                labelProps.Add(s.pos, parts = tagRenderers.ToArray());
                tagRenderers.Clear();
            }
            bool found = false;
            Bounds body = default;
            foreach (var r in parts)
            {
                if (!r || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy ||
                    r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                if (found) body.Encapsulate(r.bounds); else { body = r.bounds; found = true; }
            }
            top = body.center; top.y = body.max.y;
            return found;
        }

        static Transform NameOwner(Spot s, ActorTag a)
        {
            if (a != null) return a.tag.transform.parent;
            if (!NameSpot(s)) return null;
            if (s.data is GameObject go && go) return go.transform;
            return s.data is Component c && c ? c.transform : null;
        }

        float MeasureBodyTop(Transform owner)
        {
            // 12-05 (review): measure the body, not its floating text, meter or effects.
            float top = float.NegativeInfinity;
            owner.GetComponentsInChildren(false, tagRenderers);
            foreach (var r in tagRenderers)
                if (r.enabled && !r.forceRenderingOff && (r is MeshRenderer or SkinnedMeshRenderer or SpriteRenderer) && !r.GetComponentInParent<WorldTag>())
                    top = Mathf.Max(top, r.bounds.max.y);
            tagRenderers.Clear();
            return top - owner.position.y;
        }

        Vector3 LabelAnchor(Spot s, ActorTag a, Transform owner, Vector3 feet)
        {
            // The cottage exit is a floor threshold. Keep the sign by the mat, clear of the hero.
            if (s?.kind == "door" && session.Area is HouseArea)
                return feet + new Vector3(1.02f, .04f, -1.08f);
            if (a == null && session.Area is TownArea town)
            {
                if (s?.kind == "lighthouse") return town.TowerFoot + Vector3.up * 1.1f;
                if (s?.kind == "guardian") return town.GuardianAt + Vector3.up * 1.5f;
            }
            var anchor = a != null ? a.tag.transform.position : feet + Vector3.up * AnchorHeight(s.kind);
            if (!owner) return anchor;
            float offset;
            if (a != null)
            {
                // 12-05 (review): a model driving its own tag height remains authoritative.
                float y = a.tag.transform.localPosition.y;
                if (float.IsNaN(a.restTagY)) a.restTagY = y;
                else if (!Mathf.Approximately(y, a.restTagY)) a.drivenHeight = true;
                if (a.drivenHeight) return anchor;
                if (float.IsNaN(a.bodyTop)) a.bodyTop = MeasureBodyTop(owner);
                offset = a.bodyTop;
            }
            else if (!untaggedTops.TryGetValue(owner, out offset))
                untaggedTops.Add(owner, offset = MeasureBodyTop(owner));

            float top = feet.y + offset;
            if (!float.IsNegativeInfinity(top) && (a == null || anchor.y < top || anchor.y > top + HeadClearance))
                anchor.y = top + HeadClearance;
            return anchor;
        }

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
            GatherLabelHud(cam);
            // 12-13 (QV, review round 11): Clear the cap with the full pointer too, including any plate fading at its last valid position. 建议
            var head = HeadRect(cam, hero);
            head.yMax += 10;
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
                var owner = NameOwner(s, a);
                var feet = owner ? owner.position : s != null ? s.pos : a.tag.transform.position;
                var pet = a?.tag.Wild;
                var delta = feet - hero;
                float d = pet ? pet.GroundDistanceSquared(hero) : delta.x * delta.x + delta.z * delta.z;
                // Keep the actual throw target through the arm animation even if the interaction prompt changes.
                bool aiming = aimed && pet == aimed;
                float range = a != null || NameSpot(s) ? NameRange : PlaceRange;
                // The spot the action button acts on always keeps its label, whatever its reach.
                if (pet ? !active && !aiming && d > WildPet.TagRange * WildPet.TagRange : !active && d > range * range) return;
                // 12-13 (QV, review round 11): Only facilities replace the nominal height. Actors retain HeadClearance.
                Vector3 anchor;
                if (a == null && PropSpot(s)) { if (!PropTop(s, out anchor)) return; }
                else anchor = LabelAnchor(s, a, owner, feet);
                // 12-08 (QO, Antigravity round 6 #6: "the 果蔬筐 label sits right against Granny's speech line"): a resident's
                // line or name is placed before a plain place label, and a place label keeps a gap from it (TryLabelRect)
                int priority = active ? 0 : aiming || pet && pet.Alarmed ? 1 : a != null ? 2 : 3;
                var item = new WorldLabel { spot = s, actor = a, anchor = anchor, active = active || aiming, distance = d, priority = priority };
                if (!ProjectLabel(cam, anchor, out item.screen)) return;
                foreach (var previous in labelCandidates) if (item.Same(previous)) return;
                int at = labelCandidates.Count;
                while (at > 0 && item.Before(labelCandidates[at - 1])) at--;
                labelCandidates.Insert(at, item);
            }

            for (int i = actorTags.Count - 1; i >= 0; i--)
            {
                if (!actorTags[i].tag) actorTags.RemoveAt(i);
                else actorTags[i].used = false;
            }
            ActorTag OwnerTag(Spot s)
            {
                if (s == null || !NameSpot(s) && s.kind != "throw" && !(s.data is Component) && !(s.data is GameObject)) return null;
                foreach (var a in actorTags)
                {
                    if (!a.tag.isActiveAndEnabled) continue;
                    var owner = a.tag.transform.parent;
                    if (!owner) continue;
                    if (s.data is Component c && c && c.transform == owner || s.data is GameObject go && go && go.transform == owner ||
                        NameSpot(s) && (owner.position - s.pos).sqrMagnitude < .09f)
                    { a.used = true; return a; }
                }
                return null;
            }
            if (spot != null) Offer(spot, OwnerTag(spot), true);
            foreach (var s in nearbySpots)
                if (s.kind != "expand" || !(session.S.world?.expanded ?? false)) Offer(s, OwnerTag(s), false);
            foreach (var a in actorTags)
                if (!a.used && a.tag.isActiveAndEnabled) Offer(null, a, false);

            foreach (var slot in labelSlots) slot.selected = false;
            labelRects.Clear();
            foreach (var item in labelCandidates)
            {
                if (orbit && orbit.HidesAnchor(item.anchor)) continue;
                var look = MeasureLabel(item);
                // 12-12 (QT, precision round): Reserve the taller paper in the existing collision solve. 建议
                // 12-13 (QW, owner feedback): 实测占位按新高度避让，标签不挤出图标。 建议
                var size = new Vector2(Mathf.Min(look.width, Mathf.Max(1, labelLayer.rect.width - 24)), item.spot?.kind == "npc" ? 56 : item.active ? 54 : 50);
                if (!TryLabelRect(item, size, head, out var rect)) continue;
                LabelSlot slot = null;
                foreach (var v in labelSlots)
                    if (v.occupied && v.source.Same(item)) { slot = v; break; }
                if (slot == null)
                    foreach (var v in labelSlots) if (!v.occupied) { slot = v; break; }
                if (slot != null && !HitsDrawnLabel(slot, rect))
                {
                    BindLabel(slot, item, look, rect);
                    slot.selected = true;
                }
                // 12-13 (QV, review round 11): Do not pin a facility at its previous screen position during a camera turn.
                else if (!PropSpot(item.spot) && slot != null && slot.occupied && slot.plate.gameObject.activeSelf && ClearOfHud(slot.rect) &&
                         !slot.rect.Overlaps(head) && !TouchesLabelRects(slot.rect, labelRects))
                {
                    // 12-05 (review): hold the winner still while a lower chip fades out of its path.
                    if (slot.rect.size == size) BindLabel(slot, item, look, slot.rect);
                    slot.selected = true;
                }
                // 12-05 (review): reserve the winning rect even if its physical slot isn't free yet.
                labelRects.Add(rect);
                if (labelRects.Count == MaxLabels) break;
            }

            float step = 6 * Time.unscaledDeltaTime;
            foreach (var slot in labelSlots)
            {
                if (!slot.occupied) continue;
                if (!slot.selected && slot.plate.gameObject.activeSelf)
                {
                    var wild = slot.source.actor?.tag ? slot.source.actor.tag.Wild : null;
                    bool outOfRange = wild && aimed != wild && spot?.data as WildPet != wild && wild.GroundDistanceSquared(hero) > WildPet.TagRange * WildPet.TagRange;
                    PlaceFadingLabel(slot, cam, head, outOfRange);
                }
                slot.group.alpha = Mathf.MoveTowards(slot.group.alpha, slot.selected ? 1 : 0, step);
                if (slot.group.alpha == 0 && !slot.selected) slot.occupied = false;
            }
            for (int i = labelLooks.Count - 1; i >= 0; i--)
                if (labelLooks[i].frame != Time.frameCount) labelLooks.RemoveAt(i);
        }

        void PlaceFadingLabel(LabelSlot slot, Camera cam, UnityEngine.Rect head, bool hidden)
        {
            var item = slot.source;
            // 12-13 (QV, review round 11): A cut or removed prop should not leave its pointer behind.
            if (PropSpot(item.spot) && !PropTop(item.spot, out item.anchor)) hidden = true;
            if (item.actor == null || item.actor.tag)
            {
                var owner = NameOwner(item.spot, item.actor);
                if (owner) item.anchor = LabelAnchor(item.spot, item.actor, owner, owner.position);
            }
            if (!hidden && ProjectLabel(cam, item.anchor, out item.screen))
            {
                hidden = orbit && orbit.HidesAnchor(item.anchor);
                // 12-13 (QV, review round 11): Avoid leaving a fading facility pointer floating over its previous location.
                if (!hidden && TryLabelRect(item, slot.rect.size, head, out var rect) && !HitsDrawnLabel(slot, rect))
                    SetLabelRect(slot, rect, item);
                else if (PropSpot(item.spot)) hidden = true;
            }
            else if (PropSpot(item.spot)) hidden = true;
            // 12-05 (review): fade at the last legal rect; mask it if even that rect is now covered.
            if (hidden || !ClearOfHud(slot.rect) || slot.rect.Overlaps(head)) slot.plate.gameObject.SetActive(false);
        }

        Vector2 LabelPoint(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(labelLayer, screen, null, out var local);
            return local - labelLayer.rect.min;
        }

        void GatherLabelHud(Camera cam)
        {
            // 12-05 (review): compare everything in safe-layer units, but leave six physical pixels of air.
            var viewport = cam.pixelRect;
            var lo = Vector2.Max(Vector2.zero, LabelPoint(viewport.min));
            var hi = Vector2.Min(labelLayer.rect.size, LabelPoint(viewport.max));
            labelSafe = UnityEngine.Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            labelHudPad = HudMarginPx / canvas.scaleFactor;
            // 12-13 (QV, review round 11): Finalise farm feedback after TickToasts, before reserving HUD space in this Update.
            LayoutFarmHud(cam);
            labelHudRects.Clear();
            ReadLabelHudChildren(canvas.transform);
        }

        void AddLabelBlock(RectTransform r)
        {
            if (!r || !r.gameObject.activeInHierarchy) return;
            r.GetWorldCorners(labelCorners);
            Vector2 lo = labelLayer.InverseTransformPoint(labelCorners[0]), hi = lo;
            for (int i = 1; i < labelCorners.Length; i++)
            {
                Vector2 p = labelLayer.InverseTransformPoint(labelCorners[i]);
                lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p);
            }
            lo -= labelLayer.rect.min; hi -= labelLayer.rect.min;
            labelHudRects.Add(UnityEngine.Rect.MinMaxRect(lo.x - labelHudPad, lo.y - labelHudPad, hi.x + labelHudPad, hi.y + labelHudPad));
        }

        void ReadLabelHudChildren(Transform parent)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var r = parent.GetChild(i) as RectTransform;
                if (!r || !r.gameObject.activeInHierarchy || r == labelLayer || r == modal || hurt && r == hurt.rectTransform) continue;
                if (r == statusRt)
                {
                    AddLabelBlock(statusRt); AddLabelBlock(dreamChip);
                    AddLabelBlock(hpBar.value.transform.parent as RectTransform);
                    AddLabelBlock(hungerBar.value.transform.parent as RectTransform);
                }
                else if (r == miniRoot) { AddLabelBlock(miniRoot); AddLabelBlock(labelNorth); }
                // The quest mark floats over its own target in the world; only the edge arrow is HUD.
                else if (r == flyLayer) AddLabelBlock(goalArrow);
                else if (r == goalCard || r == moreTray || r == labelCoins) AddLabelBlock(r);
                else if (r == labelMenu)
                {
                    for (int j = 0; j < r.childCount; j++) AddLabelBlock(r.GetChild(j) as RectTransform);
                }
                else if (r == joyBase) { AddLabelBlock(joyBase); AddLabelBlock(joyKnob); }
                // 12-12 (QT, precision round): Keep labels clear of the animated water rim. 建议
                else if (r == actionBtn.transform) { AddLabelBlock(r); AddLabelBlock(actionHint); AddLabelBlock(biteRing); }
                else if (r == toastRoot)
                {
                    for (int j = 0; j < toasts.Count; j++) AddLabelBlock(toasts[j].r);
                }
                else
                {
                    // 12-05 (review): transient pickup rows/icons count, not their empty layout rail.
                    if (r.TryGetComponent<CanvasGroup>(out var group) && group.alpha <= 0) continue;
                    if (r.TryGetComponent<Graphic>(out var ink) && ink.enabled && ink.color.a > 0) AddLabelBlock(r);
                    ReadLabelHudChildren(r);
                }
            }
        }

        static bool TouchesLabelRects(UnityEngine.Rect rect, List<UnityEngine.Rect> rects)
        {
            foreach (var other in rects) if (rect.Overlaps(other)) return true;
            return false;
        }

        bool ClearOfHud(UnityEngine.Rect rect) => rect.xMin >= labelSafe.xMin && rect.yMin >= labelSafe.yMin &&
            rect.xMax <= labelSafe.xMax && rect.yMax <= labelSafe.yMax && !TouchesLabelRects(rect, labelHudRects);

        bool HitsDrawnLabel(LabelSlot except, UnityEngine.Rect rect)
        {
            foreach (var v in labelSlots)
                if (v != except && v.occupied && v.group.alpha > 0 && v.plate.gameObject.activeSelf && rect.Overlaps(v.rect)) return true;
            return false;
        }

        bool ProjectLabel(Camera cam, Vector3 world, out Vector2 at)
        {
            var p = cam.WorldToScreenPoint(world);
            at = LabelPoint(p);
            return p.z >= cam.nearClipPlane && p.z <= cam.farClipPlane && labelSafe.Contains(at);
        }

        UnityEngine.Rect HeadRect(Camera cam, Vector3 feet)
        {
            var right = cam.transform.right * .48f;
            ProjectLabel(cam, feet + Vector3.up * .74f - right, out var lo);
            ProjectLabel(cam, feet + Vector3.up * (GameSession.HeroHeight + .23f) + right, out var hi);
            return UnityEngine.Rect.MinMaxRect(lo.x - 10, lo.y - 10, hi.x + 10, hi.y + 10);
        }

        // 12-13 (QV, review round 11): Keep a sidestepping bubble's pointer as close to the object as the rounded ends allow. 建议
        static void SetLabelRect(LabelSlot slot, UnityEngine.Rect rect, WorldLabel item)
        {
            slot.rect = rect;
            slot.plate.rectTransform.sizeDelta = rect.size;
            slot.plate.rectTransform.anchoredPosition = rect.center;
            float reach = Mathf.Max(0, (rect.width - rect.height) * .5f);
            float dx = PropSpot(item.spot) ? Mathf.Clamp(item.screen.x - rect.center.x, -reach, reach) : 0;
            slot.tail.rectTransform.anchoredPosition = new Vector2(dx, -4);
            if (item.spot?.kind == "npc")
            {
                // Point at the speaker even when another label shifts the bubble sideways.
                float limit = Mathf.Max(0, rect.width * .5f - 40);
                slot.speechTip.anchoredPosition = new Vector2(Mathf.Clamp(item.screen.x - rect.center.x, -limit, limit), 0);
            }
        }

        bool TryLabelRect(WorldLabel item, Vector2 size, UnityEngine.Rect head, out UnityEngine.Rect rect)
        {
            bool name = item.actor != null || NameSpot(item.spot);
            var p = item.screen;
            // 12-13 (QV, review round 11): Leave six screen pixels below the ten-unit pointer, independent of camera zoom. 建议
            bool prop = !name && PropSpot(item.spot);
            // 12-13 (QW, owner feedback): 信箱名向窗边让开，尾尖仍指向物件锚点。 建议
            if (item.spot?.kind == "mail") p.x += Mathf.Max(0, (size.x - size.y) * .5f);
            p.y += size.y * .5f + (name ? 0 : prop ? 10 + labelHudPad : 9);
            rect = new UnityEngine.Rect(p - size * .5f, size);
            // QO: a plain place label (priority 3) keeps 14 units clear of the labels already placed, or yields, so two chips
            // never read as one cluster; the others only need to clear them 建议
            float gap = item.priority >= 3 ? 14 : 0;
            // 12-13 (QV, review round 11): Slide beside the cap at the same height instead of hoisting the fire label to a window. 建议
            if (prop && rect.Overlaps(head))
            {
                bool right = p.x >= head.center.x;
                rect.x = right ? head.xMax + labelHudPad : head.xMin - labelHudPad - size.x;
                return ClearOfHud(rect) && !TouchesLabelRects(Grown(rect, gap), labelRects);
            }
            if (!ClearOfHud(rect) || TouchesLabelRects(Grown(rect, gap), labelRects)) return false;
            if (!rect.Overlaps(head)) return true;
            // 12-05 (review): a label that would cover the hero's head (a pet just ahead of the hero, a place behind it)
            // lifts clear above it instead of vanishing.
            p.y = Mathf.Max(item.screen.y, head.yMax) + size.y * .5f + 12;
            rect.center = p;
            return ClearOfHud(rect) && !TouchesLabelRects(Grown(rect, gap), labelRects);
        }
        static UnityEngine.Rect Grown(UnityEngine.Rect r, float by) =>
            by <= 0 ? r : new UnityEngine.Rect(r.x - by, r.y - by, r.width + 2 * by, r.height + 2 * by);

        LabelLook MeasureLabel(WorldLabel item)
        {
            var s = item.spot;
            string raw = s?.kind switch
            {
                "fish" => s.verb == "钓鱼" ? "钓点" : s.label == "!" ? "咬钩了" : "浮漂",
                "dock" => "飞艇码头", _ => s?.label
            };
            // 12-12 (QT, precision round): Actor-only labels do not always have a spot kind. 建议
            if (string.IsNullOrEmpty(raw)) raw = s?.kind != null && MapKinds.TryGetValue(s.kind, out var kind) ? kind.label : item.actor?.Words ?? s?.verb;
            if (string.IsNullOrEmpty(raw)) raw = s?.kind == "lighthouse" ? "灯塔" : "目的地";
            // Keep a resident's short greeting and a wild pet's alert visible even when that actor is the selected spot.
            var wild = item.actor?.tag.Wild;
            if (wild) raw = wild.DisplayName;
            string mood = wild ? wild.StateMark : item.actor?.Words;
            // 12-05 (review): test exact widths without rebinding a visible slot or rebuilding unchanged strings.
            // 12-12 (QT, precision round): Give recognised places their landmark stamp even when not selected. Keep wild mood marks readable. 建议
            // 12-13 (QW, owner feedback): 为信箱补独立图标，不往地图新增地点。 建议
            bool rich = wild, icon = !wild && (item.active || s?.kind == "mail" || s?.kind != null && MapKinds.ContainsKey(s.kind)), withSpot = s != null;
            for (int i = 0; i < labelLooks.Count; i++)
            {
                var cached = labelLooks[i];
                if (cached.raw != raw || cached.mood != mood || cached.rich != rich || cached.icon != icon || cached.withSpot != withSpot) continue;
                cached.frame = Time.frameCount; labelLooks[i] = cached; return cached;
            }
            int split = raw.IndexOf(" ·", System.StringComparison.Ordinal);
            string caption = split < 0 ? raw : raw.Substring(0, split);
            // 12-13 (QW, owner feedback): 状态符号使用小字档，实测字宽后再确定标牌宽度。 建议
            if (wild && mood != null) caption += " " + SmallRun(mood);
            else if (!wild && s != null && !string.IsNullOrEmpty(mood) && !mood.StartsWith("Lv.")) caption += " · " + mood;
            labelRuler.richText = rich;
            // 12-13 (QW, owner feedback): 状态符号使用小字档，实测字宽后再确定标牌宽度。 建议
            var look = new LabelLook { raw = raw, mood = mood, caption = caption, rich = rich, icon = icon, withSpot = withSpot,
                // 12-13 (QW, owner feedback): 预留左图和双侧内距。 建议
                width = Mathf.Clamp(GridCeil(labelRuler.GetPreferredValues(caption).x + (icon ? 8 * GridStep : 4 * GridStep)), 8 * GridStep, 54 * GridStep), frame = Time.frameCount };
            labelLooks.Add(look); return look;
        }

        void BindLabel(LabelSlot v, WorldLabel item, LabelLook look, UnityEngine.Rect rect)
        {
            var s = item.spot;
            var wild = item.actor?.tag.Wild;
            // 12-12 (QT, precision round): Rebind the paper even if a different actor has an identical caption. 建议
            if (!v.occupied || v.source.spot?.kind != s?.kind || v.caption != look.caption || v.verb != s?.verb || v.text.richText != look.rich || v.source.active != item.active)
            {
                bool icon = look.icon;
                v.text.richText = look.rich;
                // 12-12 (QT, precision round): Reuse map pictograms in the same icon gutter without changing the string that the tests read. 建议
                bool resident = s?.kind == "npc";
                v.speech.gameObject.SetActive(resident);
                // 12-13 (QW, owner feedback): 邮箱取信封图，标签隐藏时不留孤立底座。 建议
                v.icon.enabled = icon;
                if (icon) v.icon.sprite = s?.kind == "mail" ? Kit("hud_mail") ?? Icon("item_letter")
                    : s?.kind != null && MapKinds.TryGetValue(s.kind, out var kind)
                    ? Kit(kind.icon) : Kit(ActionIcon(s?.verb ?? "")) ?? Kit("quest_mark");
                if (resident)
                {
                    int stop = look.caption.IndexOf(" ·", System.StringComparison.Ordinal);
                    float width = (stop > 0 ? stop : look.caption.Length) * FsMin * TextScale + 12;
                    // 12-13 (QW, owner feedback): 姓名浅色签和文字避开图标列。 建议
                    v.nameTint.Dock(0, .5f, 0, .5f, icon ? 50 : 12, 0, Mathf.Min(rect.width - (icon ? 62 : 24), width), 38);
                }
                v.text.text = look.caption; v.text.Pad(icon ? 56 : 18, 2, 18, 2);
                // 12-13 (QW, owner feedback): 普通名签用深色衬底，交互中的标签保持暖黄。 建议
                v.plate.color = item.active ? Picked : LabelPaper;
                // 12-12 (QT, precision round): Resident text stays dark on paper even before interaction. 建议
                v.text.color = resident || item.active ? WoodDark : Ivory;
                // 12-12 (QT, precision round): Do not draw a second pointer below speech. 建议
                v.tail.enabled = !resident; v.tail.color = v.plate.color;
                v.caption = look.caption; v.verb = s?.verb;
            }
            // 12-13 (QV, review round 11): A reused slot needs the current projected centre.
            SetLabelRect(v, rect, item);
            if (!v.plate.gameObject.activeSelf) v.plate.gameObject.SetActive(true);
            var fill = item.actor?.fill;
            float progress = wild ? wild.Suspicion : fill && fill.gameObject.activeInHierarchy ? Mathf.Clamp01(fill.localScale.x / .46f) : 0;
            v.meter.gameObject.SetActive(progress > 0);
            if (progress > 0)
            {
                v.meter.sizeDelta = new Vector2((rect.width - 24) * progress, 4);
                v.meter.GetComponent<Image>().color = wild && wild.Alarmed ? labelAlarmColor : WoodMid;
            }
            v.source = item; v.occupied = true;
        }
    }
}
