// The 「乘风」 battle (docs/23, phase 1 feel prototype; rules in Rules/Gale.cs, stage in World/GaleArena.cs).
// Press anywhere and pull back: a dotted line shows where your pet will fly, bent by the wind; let go and it bounces off
// rocks and the stone rim into the wild pet, raising its 安心 (calm). Then the wild pet has its turn (a bold one charges
// back, a shy one hops away). When its calm is full, draw a circle round it to take it home, or let it go.
// The end goes through the same summary as the turn-based battle (BattleView.ShowOutcome), which stays as the control
// (settings: 对战玩法).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using Lingmu.World;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public class GaleView : MonoBehaviour
    {
        GameSession session; BattleView outcome;
        GaleState g; GaleArena arena;
        GaleArena.PetView meView, foeView;
        string phase;                       // aim | moving | wild | circle | done

        // camera handed back when the battle ends
        Camera cam; OrbitCamera orbit; bool orbitWas; Vector3 camPos; Quaternion camRot;

        // HUD
        RectTransform hud, strokeLayer, foeCard, meCard;
        TextMeshProUGUI hint, foeName, meName, windText, calmText, vigorText;
        Bar calmBar, vigorBar; Image windArrow, foeBadge, meBadge;
        Button fleeBtn, letGoBtn;
        readonly List<Image> strokeDots = new List<Image>();

        // input
        bool dragging; Vector2 anchor; GV aimDir; float aimPower; bool aimOk;
        GV previewWind; int previewTurn;
        readonly List<GV> stroke = new List<GV>();
        bool usedWind, usedBank;            // has the player found the two tricks yet (for the tip)

        public bool Busy => phase is "moving" or "wild" or "done";
        public string Phase => phase;
        public GaleState State => g;

        public static GaleView Create(Transform parent)
        {
            var root = Rect("gale", parent).Fill();
            var v = root.gameObject.AddComponent<GaleView>(); v.Build(root); root.gameObject.SetActive(false); return v;
        }

        // ---------- HUD ----------
        void Build(RectTransform root)
        {
            hud = root;
            strokeLayer = Rect("stroke", root).Fill();
            // the wild pet: top left
            foeCard = Panel(root, "foe card", Color.white, SubCardSprite, false, true).rectTransform; foeCard.TopL(28, 24, 470, 128);
            foeBadge = KitImage(foeCard, "el_normal", 40); foeBadge.TopL(18, 14, 40, 40);
            foeName = Single(Label(foeCard, "", FsBody, WoodDark, true, TextAlignmentOptions.Left)); foeName.TopL(68, 8, 390, 48);
            KitImage(foeCard, "heart", 28).LowL(18, 20, 28, 28);
            calmBar = MakeBar(foeCard, "calm", Hex("f2a3b3")); calmBar.root.LowL(54, 24, 250, 20);
            calmBar.value.gameObject.SetActive(false);
            calmText = Single(Label(foeCard, "", FsMin, WoodDark, true, TextAlignmentOptions.Left)); calmText.LowL(314, 12, 150, 48);
            // my pet: bottom left
            meCard = Panel(root, "me card", Color.white, SubCardSprite, false, true).rectTransform; meCard.LowL(28, 24, 470, 128);
            meBadge = KitImage(meCard, "el_normal", 40); meBadge.TopL(18, 14, 40, 40);
            meName = Single(Label(meCard, "", FsBody, WoodDark, true, TextAlignmentOptions.Left)); meName.TopL(68, 8, 390, 48);
            Single(Label(meCard, "活力", FsMin, Muted, true, TextAlignmentOptions.Left)).LowL(16, 12, 70, 48);
            vigorBar = MakeBar(meCard, "vigor", Grass); vigorBar.root.LowL(86, 24, 220, 20);
            vigorBar.value.gameObject.SetActive(false);
            vigorText = Single(Label(meCard, "", FsMin, WoodDark, true, TextAlignmentOptions.Left)); vigorText.LowL(316, 12, 150, 48);
            // the wind: top right
            var wind = Panel(root, "wind", Color.white, DarkGlass, false, true).rectTransform; wind.TopR(28, 24, 250, 92);
            // an arrow drawn from three bars (shaft and a two-stroke head), turned to where the wind blows on screen
            var arrow = Rect("arrow", wind); arrow.Dock(0, .5f, .5f, .5f, 52, 0, 56, 56);
            windArrow = Panel(arrow, "shaft", Hex("5f93ad"), Capsule, false); windArrow.rectTransform.Middle(-3, 0, 40, 9);
            foreach (float a in new[] { 40f, -40f })
            {
                var head = Panel(arrow, "head", Hex("5f93ad"), Capsule, false).rectTransform;
                head.Place(new Vector2(.5f, .5f), new Vector2(1, .5f), new Vector2(19, 0), new Vector2(24, 9)); head.localRotation = Quaternion.Euler(0, 0, a);
            }
            windText = Single(Label(wind, "", FsSub, WoodDark, true, TextAlignmentOptions.Left)); windText.Pad(100, 0, 14, 0);
            // the hint line
            var hintBox = Panel(root, "hint", Color.white, DarkGlass, false).rectTransform; hintBox.Dock(.5f, 1, .5f, 1, 0, -30, 900, 80);
            hint = Label(hintBox, "", FsSub, WoodDark, true); hint.Pad(28, 2, 28, 2);
            fleeBtn = Button(root, "溜走", CreamDark, WoodDark, FsSub, Flee); fleeBtn.LowR(28, 24, 180, TouchMin);
            letGoBtn = Button(root, "让它回去", Grass, WoodDark, FsSub, LetGo); letGoBtn.LowR(222, 24, 236, TouchMin);
            letGoBtn.gameObject.SetActive(false);
        }

        void Refresh()
        {
            if (g == null) return;
            var foe = g.Foe; var m = foe.mon; var pet = g.Pet;
            foeName.text = $"{m.name}  <size=26>Lv.{m.level} · {(foe.temper == "bold" ? "好斗" : "胆小")}</size>";
            foeBadge.sprite = Kit(ElementBadge(m.element)); foeBadge.enabled = foeBadge.sprite;
            SetBar(calmBar, foe.calm / (float)Gale.CalmMax, ""); calmText.text = $"安心 {foe.calm}";
            calmBar.fill.color = foe.Calm ? Yellow : Hex("f2a3b3");
            meName.text = $"{pet.name}  <size=26>Lv.{pet.level}</size>";
            meBadge.sprite = Kit(ElementBadge(pet.element)); meBadge.enabled = meBadge.sprite;
            float f = pet.hp / (float)Mathf.Max(1, pet.maxHp);
            SetBar(vigorBar, f, ""); vigorText.text = $"{pet.hp}/{pet.maxHp}"; vigorBar.fill.color = f > .5f ? Grass : f > .2f ? Orange : Red;
            float s = g.field.wind.Len;
            windText.text = s < 2.5f ? "风：微风" : s < 3.0f ? "风：和风" : "风：大风";
            PointWindArrow();
        }

        void PointWindArrow()
        {
            if (!cam || arena == null) return;
            var d = g.field.wind.Norm;
            Vector2 a = cam.WorldToScreenPoint(arena.W(new GV(0, 0))), b = cam.WorldToScreenPoint(arena.W(d * 2));
            var v = b - a; windArrow.rectTransform.parent.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
        }

        void Say(string text) => hint.text = text;

        // ---------- start and end ----------
        public void Show(GameSession s, BattleState b, BattleView result)
        {
            session = s; outcome = result; StopAllCoroutines();
            g = Gale.Create(b, Gale.Seed(b.foe.mons[0].uid, s.S.day));
            usedWind = usedBank = false; dragging = aimOk = false; stroke.Clear(); ClearStroke();
            gameObject.SetActive(true); foreach (Transform part in hud) part.gameObject.SetActive(true);
            letGoBtn.gameObject.SetActive(false); fleeBtn.gameObject.SetActive(true);
            // the stage floats over the cloud sea, out beyond the island and behind the camera's back, so the island stays out of view
            var bd = FindAnyObjectByType<Backdrop>();
            var origin = bd ? bd.centre + new Vector3(0, 1.5f, bd.islandRadius + 80) : (s.player ? s.player.position : Vector3.zero) + new Vector3(0, 1.5f, 140);
            arena = GaleArena.Build(origin, g);
            Backdrop.KeepClear = new Vector4(origin.x, origin.y, origin.z, 34);
            meView = arena.Spawn(g.Pet.species, g.me.p, new GV(0, 1));
            foeView = arena.Spawn(g.Foe.mon.species, g.Foe.body.p, new GV(0, -1));
            TakeCamera();
            Refresh();
            Say(b.ambush ? $"你悄悄靠近了野生{g.Foe.mon.name}，它开局就安心了一些。按住屏幕往后拉，松手！" : "按住屏幕往后拉，松手——顺着风把伙伴弹过去");
            phase = "aim";
            UiMotion.PopIn(foeCard); UiMotion.PopIn(meCard);
            GameAudio.Play("send");
        }

        void TakeCamera()
        {
            cam = Camera.main; if (!cam) return;
            orbit = cam.GetComponent<OrbitCamera>(); orbitWas = orbit && orbit.enabled; if (orbit) orbit.enabled = false;
            camPos = cam.transform.position; camRot = cam.transform.rotation;
            // look down at about 52°, from the near side, as far back as needed for the whole rim to fit between the cards
            const float pitch = 52f;
            var rot = Quaternion.Euler(pitch, 0, 0); var look = arena.W(new GV(0, .25f));
            for (float d = 7; d < 30; d += .25f)
            {
                cam.transform.SetPositionAndRotation(look - rot * Vector3.forward * d, rot);
                bool fits = true;
                for (int i = 0; i < 24 && fits; i++)
                {
                    float a = i / 24f * Mathf.PI * 2;
                    var p = cam.WorldToViewportPoint(arena.W(new GV(Mathf.Cos(a), Mathf.Sin(a)) * (g.field.radius + .5f)));
                    fits = p.x > .03f && p.x < .97f && p.y > .05f && p.y < .88f;   // the cards sit in the corners, the hint above
                }
                if (fits) break;
            }
        }

        void Teardown()
        {
            if (g == null) return;
            StopAllCoroutines();
            if (arena) Destroy(arena.gameObject);
            arena = null; meView = foeView = null; WindField.Clear(); Backdrop.KeepClear = null;
            if (cam) cam.transform.SetPositionAndRotation(camPos, camRot);
            if (orbit) { orbit.enabled = orbitWas; orbit.Snap(); }
            ClearStroke(); g = null; phase = null;
            if (gameObject.activeInHierarchy) gameObject.SetActive(false);
        }

        // audit #02: unloading with the result open must also clear the arena's camera and backdrop overrides.
        void OnDisable() => Teardown();

        void End(float wait = .7f)
        {
            if (phase == "done") return;
            phase = "done"; dragging = false; arena.HideAim(); arena.CircleHint(foeView, false); ClearStroke();
            letGoBtn.gameObject.SetActive(false); fleeBtn.gameObject.SetActive(false);
            StartCoroutine(Outro(wait));
        }

        IEnumerator Outro(float wait)
        {
            var over = g.b.over;
            if (over is "win" or "caught") { GaleArena.Act(meView, "happy"); }
            yield return new WaitForSeconds(wait);
            // hide the HUD's parts, not this object: disabling it tears the arena down (OnDisable), and the summary card
            // should sit over the arena until 继续
            foreach (Transform part in hud) part.gameObject.SetActive(false);
            outcome.ShowOutcome(session, g.b, Teardown);   // its 继续 closes the battle for GameUI
        }

        void Flee()
        {
            if (Busy || g == null) return;
            Gale.Flee(g); Say("悄悄溜走了"); GameAudio.Play("flee"); End(.3f);
        }

        void LetGo()
        {
            if (phase != "circle") return;
            if (!Gale.LetGo(g)) return;
            Say($"{g.Foe.mon.name}开开心心地回家了"); GameAudio.Play("happy");
            StartCoroutine(HopOff(foeView, g.Foe.body.p, (g.Foe.body.p - g.me.p).Norm));
            End(1.1f);
        }

        // ---------- every frame ----------
        void Update()
        {
            if (g == null || !arena) return;
            arena.CalmRing(foeView, g.Foe.calm);
            arena.CircleHint(foeView, phase == "circle");
            if (phase == "aim") AimInput();
            else if (phase == "circle") CircleInput();
            if (phase is "aim" or "circle")
            {
                GaleArena.Rest(meView);
                GaleArena.Face(meView, phase == "aim" && dragging && aimOk ? aimDir : g.Foe.body.p - g.me.p);
                GaleArena.Face(foeView, g.me.p - g.Foe.body.p);
            }
        }

        static bool OverButton(Vector2 p) => OrbitCamera.OverUi != null && OrbitCamera.OverUi(p);

        void AimInput()
        {
            var ptr = UnityEngine.InputSystem.Pointer.current; if (ptr == null) return;
            var pos = ptr.position.ReadValue();
            if (!dragging && ptr.press.wasPressedThisFrame && !OverButton(pos)) { dragging = true; anchor = pos; aimOk = false; }
            if (!dragging) return;
            var pull = anchor - pos;   // pull back from where you pressed; the pet flies the other way
            if (pull.magnitude >= Screen.height * .035f) Aim(ScreenToField(pull), Mathf.Clamp01(pull.magnitude / (Screen.height * .26f)));
            else { aimOk = false; arena.HideAim(); }
            if (ptr.press.wasReleasedThisFrame || !ptr.press.isPressed)
            {
                dragging = false;
                if (aimOk) Fire(aimDir, aimPower); else arena.HideAim();
            }
        }

        // a direction on the screen → the same direction on the arena floor, through the camera's perspective
        GV ScreenToField(Vector2 screenDir)
        {
            Vector2 at = cam.WorldToScreenPoint(meView.holder.position);
            var to = at + screenDir.normalized * Screen.height * .12f;
            var plane = new Plane(Vector3.up, arena.transform.position);
            var ray = cam.ScreenPointToRay(to);
            if (!plane.Raycast(ray, out var d)) return new GV(screenDir.x, screenDir.y).Norm;
            return (arena.F(ray.GetPoint(d)) - g.me.p).Norm;
        }

        // public so the tests can aim without a finger
        public void Aim(GV dir, float power)
        {
            if (phase != "aim") return;
            dir = dir.Norm;
            var wind = g.field.wind;
            // audit #23: the drawn path stays valid while the aim, wind and turn stay the same.
            if (aimOk && aimPower == power && aimDir.x == dir.x && aimDir.y == dir.y &&
                previewTurn == g.turn && previewWind.x == wind.x && previewWind.y == wind.y) return;
            aimDir = dir; aimPower = power; aimOk = true; previewWind = wind; previewTurn = g.turn;
            var shot = Gale.Preview(g, aimDir, power);
            arena.ShowAim(meView, shot.path, Gale.PreviewCut(shot), power, arena.W(g.me.p - aimDir * (.55f + power * 1.25f)));
        }

        public void Fire(GV dir, float power)
        {
            if (phase != "aim" || g.b.over != null) return;
            arena.HideAim(); aimOk = false; phase = "moving";
            var shot = Gale.Shoot(g, dir, power);
            if (shot == null) { phase = "aim"; return; }
            StartCoroutine(MyShot(shot));
        }

        // ---------- playing a shot back ----------
        IEnumerator MyShot(GaleShot shot)
        {
            GameAudio.Play("swish"); meView.squash = .3f;
            yield return Replay(shot, meView, new[] { foeView }, true);
            Refresh();
            if (g.b.over != null) { End(); yield break; }
            if (Gale.AllCalm(g)) { BeginCircle(); yield break; }
            yield return WildTurn();
        }

        IEnumerator Replay(GaleShot shot, GaleArena.PetView mover, GaleArena.PetView[] others, bool mine)
        {
            float t = 0, hold = 0; int next = 0; int n = shot.path.Count;
            while (true)
            {
                if (hold > 0) { hold -= Time.deltaTime; yield return null; continue; }
                t += Time.deltaTime;
                int i = Mathf.Min(n - 1, (int)(t / Gale.Dt)); int j = Mathf.Max(0, i - 2);
                var v = (shot.path[i] - shot.path[j]) * (1f / Mathf.Max(Gale.Dt, (i - j) * Gale.Dt));
                arena.Move(mover, shot.path[i], v.Len, v);
                for (int k = 0; k < others.Length && k < shot.others.Count; k++)
                {
                    var ov = (shot.others[k][i] - shot.others[k][j]) * (1f / Mathf.Max(Gale.Dt, (i - j) * Gale.Dt));
                    arena.Move(others[k], shot.others[k][i], ov.Len, ov.Len > .3f ? -ov : new GV(0, 0));
                }
                while (next < shot.hits.Count && shot.hits[next].t <= t) { hold = Hit(shot.hits[next++], mover, others, mine); }
                if (i >= n - 1) break;
                yield return null;
            }
            GaleArena.Rest(mover); foreach (var o in others) GaleArena.Rest(o);
        }

        // effects of one contact; returns a short hit-stop
        float Hit(GaleHit h, GaleArena.PetView mover, GaleArena.PetView[] others, bool mine)
        {
            mover.squash = .28f;
            if (h.kind != "body")
            {
                Impact.Puff(arena.W(h.at, .28f), "stone", .12f); GameAudio.Play("hit_weak", .55f);
                if (mine) usedBank = true;
                return 0;
            }
            var other = others[Mathf.Clamp(h.index, 0, others.Length - 1)];
            other.squash = .22f;
            if (mine)
            {
                var top = other.holder.position + Vector3.up * (other.height + .1f);
                if (h.calm > 0)
                {
                    PropFx.Bits(top, "heart", new Color(1, .42f, .56f), new Color(1, .76f, .8f), 7 + h.calm / 8, .8f, -.03f, .13f, 1f, .12f);
                    FloatText.Show(top + Vector3.up * .25f, $"安心 +{h.calm}", new Color(1, .52f, .64f), 4.6f);
                    float y = .72f;
                    if (h.banks > 0) { FloatText.Show(top + Vector3.up * y + Vector3.right * .7f, $"反弹 ×{1 + Gale.BankBonus * Mathf.Min(h.banks, Gale.BankCap):0.0}", new Color(1, .84f, .36f), 3.4f); y += .5f; usedBank = true; }
                    if (h.downwind) { FloatText.Show(top + Vector3.up * y - Vector3.right * .7f, $"顺风 ×{Gale.DownwindBonus:0.0}", new Color(.55f, .82f, 1f), 3.4f); usedWind = true; }
                    GameAudio.Play("hit_weak", .8f); GameAudio.Play("happy", .55f);
                    GaleArena.Act(other, h.calmed ? "happy" : "hit");
                    if (h.calmed) { PropFx.Bits(top, "star", PropFx.Gold, PropFx.Cream, 16, 1.4f, .3f, .1f, .9f, .2f); GameAudio.Play("sparkle"); }
                    Refresh();
                    return .07f;
                }
                GaleArena.Act(other, "happy");
                return 0;
            }
            // a wild pet's charge reached my pet
            GaleArena.Act(other, "hit"); GameAudio.Play("hit");
            if (h.vigor > 0) FloatText.Show(other.holder.position + Vector3.up * (other.height + .2f), $"活力 -{h.vigor}", new Color(1, .62f, .5f), 3.2f);
            Refresh();
            return .06f;
        }

        // ---------- the wild pet's turn ----------
        IEnumerator WildTurn()
        {
            phase = "wild";
            yield return new WaitForSeconds(.35f);
            var acts = Gale.WildActs(g);
            foreach (var a in acts)
            {
                switch (a.act)
                {
                    case "charge":
                        Say($"野生{a.foe.mon.name}扑过来了！");
                        GaleArena.Face(foeView, g.me.p - a.from, true); GaleArena.Act(foeView, "attack");
                        yield return new WaitForSeconds(.35f);
                        GaleArena.BackToMove(foeView);
                        yield return Replay(a.shot, foeView, new[] { meView }, false);
                        break;
                    case "hop":
                        Say($"{a.foe.mon.name}有点害怕，跳开了");
                        yield return Hop(foeView, a.from, a.to);
                        break;
                    case "run":
                        Say($"{a.foe.mon.name}吓跑了……下次悄悄靠近试试");
                        yield return HopOff(foeView, a.from, (a.from - g.me.p).Norm);
                        break;
                    case "wait":
                        FloatText.Show(foeView.holder.position + Vector3.up * (foeView.height + .3f), "♪", new Color(1, .75f, .8f), 4f);
                        GaleArena.Act(foeView, "eat");
                        Say($"{a.foe.mon.name}好像不那么怕你了");
                        yield return new WaitForSeconds(.6f);
                        GaleArena.BackToMove(foeView);
                        break;
                }
                if (a.swapped)
                {
                    Say($"伙伴玩累了，换{a.swapName}上场");
                    Destroy(meView.holder.gameObject);
                    meView = arena.Spawn(g.Pet.species, g.me.p, g.Foe.body.p - g.me.p);
                    GameAudio.Play("send");
                    yield return new WaitForSeconds(.6f);
                }
            }
            Refresh();
            if (g.b.over != null) { if (g.b.over == "lose") Say("伙伴们都玩累了"); End(); yield break; }
            arena.SetWind(g.field.wind); PointWindArrow();
            yield return new WaitForSeconds(.25f);
            Say(TipLine());
            phase = "aim";
        }

        string TipLine()
        {
            if (g.note == "restless") return $"{g.Foe.mon.name}有点想逃了，快让它安心";
            if (g.turn >= 1 && !usedWind) return "小窍门：顺着风弹（看草往哪边倒），安心涨得多";
            if (g.turn >= 2 && !usedBank) return "小窍门：先撞石头或石边再撞它，反弹越多安心越多";
            if (g.Foe.temper == "bold" && g.Foe.calm < Gale.CalmFriendly) return $"好斗的{g.Foe.mon.name}会扑过来，小心活力";
            return "风向变了，看看草再弹";
        }

        IEnumerator Hop(GaleArena.PetView v, GV from, GV to)
        {
            GaleArena.Act(v, "happy");
            for (float t = 0; t < .5f; t += Time.deltaTime)
            {
                float k = t / .5f; var p = from + (to - from) * k;
                arena.Move(v, p, 3, to - from); v.holder.position += Vector3.up * (Mathf.Sin(k * Mathf.PI) * .55f);
                yield return null;
            }
            arena.Move(v, to, 0, to - from); GaleArena.Rest(v); GaleArena.BackToMove(v);
        }

        IEnumerator HopOff(GaleArena.PetView v, GV from, GV dir)
        {
            var to = from + dir * 4;
            for (float t = 0; t < .8f; t += Time.deltaTime)
            {
                float k = t / .8f; arena.Move(v, from + (to - from) * k, 5, dir);
                v.holder.position += Vector3.up * (Mathf.Abs(Mathf.Sin(k * Mathf.PI * 2)) * .4f);
                v.holder.localScale = Vector3.one * (1 - k);
                yield return null;
            }
            v.holder.gameObject.SetActive(false);
        }

        // ---------- calm: draw a circle round it ----------
        void BeginCircle()
        {
            phase = "circle"; GaleArena.Act(foeView, "happy");
            letGoBtn.gameObject.SetActive(true);
            bool net = Gale.NetFor(g) != null;
            Say(net ? $"{g.Foe.mon.name}安心了！用手指画个圈把它圈住，带它回家" : "没有捕宠网了：让它自己回家吧（网在「制作」里用草编）");
            GameAudio.Play("sparkle");
        }

        void CircleInput()
        {
            if (Gale.NetFor(g) == null) return;
            var ptr = UnityEngine.InputSystem.Pointer.current; if (ptr == null) return;
            var pos = ptr.position.ReadValue();
            if (ptr.press.wasPressedThisFrame && !OverButton(pos)) { dragging = true; stroke.Clear(); ClearStroke(); }
            if (!dragging) return;
            if (stroke.Count == 0 || (stroke[stroke.Count - 1] - new GV(pos.x, pos.y)).Len > Screen.height * .012f) { stroke.Add(new GV(pos.x, pos.y)); StrokeDot(pos); }
            if (ptr.press.wasReleasedThisFrame || !ptr.press.isPressed)
            {
                dragging = false;
                if (!TryCircle(stroke)) { Say("再画圆一点，把它整个圈住"); ClearStroke(); }
            }
        }

        // public so the tests can draw the circle: screen points of a stroke
        public bool TryCircle(IList<GV> pts)
        {
            if (phase != "circle" || g.b.over != null) return false;
            Vector2 c = cam.WorldToScreenPoint(foeView.holder.position + Vector3.up * foeView.height * .45f);
            if (!Gale.Encircles(pts, new GV(c.x, c.y), Screen.height * .045f)) return false;
            if (!Gale.TakeHome(g, g.Foe)) return false;
            StartCoroutine(NetClose());
            return true;
        }

        // the screen points of a loop round the wild pet (tests; also a fallback for players who can't draw one)
        public List<GV> CircleAroundFoe()
        {
            Vector2 c = cam.WorldToScreenPoint(foeView.holder.position + Vector3.up * foeView.height * .45f);
            float r = Screen.height * .12f; var list = new List<GV>();
            for (int i = 0; i <= 40; i++) { float a = i / 40f * Mathf.PI * 2; list.Add(new GV(c.x + Mathf.Cos(a) * r, c.y + Mathf.Sin(a) * r * .8f)); }
            return list;
        }

        IEnumerator NetClose()
        {
            phase = "done"; dragging = false; letGoBtn.gameObject.SetActive(false); fleeBtn.gameObject.SetActive(false);
            Say($"带{g.Foe.mon.name}回家啦！"); GameAudio.Play("catch");
            arena.CircleHint(foeView, false); ClearStroke();
            var top = foeView.holder.position + Vector3.up * foeView.height * .5f;
            PropFx.Bits(top, "star", PropFx.Gold, PropFx.Cream, 22, 1.2f, .1f, .11f, 1f, .35f);
            var start = foeView.holder.localScale;
            for (float t = 0; t < .55f; t += Time.deltaTime)
            { foeView.holder.localScale = start * (1 - t / .55f); yield return null; }
            foeView.holder.gameObject.SetActive(false);
            PropFx.Bits(top, "heart", new Color(1, .42f, .56f), new Color(1, .76f, .8f), 12, .9f, -.03f, .14f, 1.1f, .2f);
            phase = null; End(.8f);
        }

        // the finger's stroke, drawn as small dots on the HUD
        void StrokeDot(Vector2 screen)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(strokeLayer, screen, null, out var local)) return;
            var dot = strokeDots.FirstOrDefault(d => !d.gameObject.activeSelf);
            if (!dot) { dot = Panel(strokeLayer, "dot", new Color(1, .93f, .62f, .95f), FlatCircle, false); strokeDots.Add(dot); }
            dot.gameObject.SetActive(true); dot.rectTransform.Place(new Vector2(.5f, .5f), new Vector2(.5f, .5f), local, new Vector2(22, 22));
        }

        void ClearStroke() { foreach (var d in strokeDots) if (d) d.gameObject.SetActive(false); }
    }
}
