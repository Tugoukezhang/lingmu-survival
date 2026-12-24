// 12-13 (QW, owner feedback): Show the successful transaction. The session owns the stone, save and evolve sound.
// 12-23 (Claude, owner: "宠物进化动画没有修，现在还是沿用老的，质量差了点"): The show itself is World/EvolutionStage, a set in the round. This
// is its screen: the clock (with a held breath of a few frames when it bursts), the two spoken lines, the white of the burst, and
// the card with what the companion has gained. One tap goes straight to the card.
using System;
using Lingmu.Rules;
using Lingmu.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public sealed class EvolveCeremony : MonoBehaviour, IPointerClickHandler
    {
        // What is said while the bud holds it, and what is written on its card (12-23, story text by Antigravity, edited). 建议
        static readonly System.Collections.Generic.Dictionary<string, (string rise, string card)> Lines = new System.Collections.Generic.Dictionary<string, (string, string)>
        {
            { "fox", ("暖暖的花苞里，有火苗轻轻跳动。", "尾巴尖挑着一盏小灯，走到哪儿都暖烘烘的。") },
            { "acorn", ("花苞圆得像颗橡果，稳稳抱住了它。", "头顶多了顶橡果小冠，滚起来像颗小栗子。") },
            { "shark", ("微光像小浪花，哗啦一下裹住了它。", "戴上了船长帽，迫不及待要去掌舵啦。") },
            { "pup", ("花苞像落了层薄雪，安静又暖和。", "毛尖泛着霜雪的微光，跑起来像一阵清风。") },
            { "starbear", ("星光掉进花苞里，像盖了床小被子。", "怀里抱着一兜碎星星，走几步就想打个盹。") },
            { "shadecat", ("夜色里飘来碎光，慢慢裹住了它。", "头顶亮起夜色小王冠，步子比云还轻。") }
        };
        const float Freeze = .075f, Tail = 1.1f;    // seconds: the burst stands still; without a card the show closes this long after it has come to rest
        EvolutionStage stage;
        RawImage film;
        Image flash;
        RectTransform safe, line, skip;
        TextMeshProUGUI words;
        AudioSource note;
        PetInstance pet;
        PetDef def;
        (int hp, int atk, int def, int spd)? before;
        Vector2Int screen;
        float age;
        int said = -1;
        public RectTransform Card { get; private set; }
        public Texture Film => film ? film.texture : null;
        // 12-13 (QW, owner feedback): Runs once when the ceremony closes (finished or skipped).
        Action done;

        // before: the values from before the change. With them the show ends on its own card; without them it closes by itself.
        public static void Play(Transform parent, PetInstance pet, Action done = null, (int hp, int atk, int def, int spd)? before = null)
        {
            if (pet == null || !pet.evolved || pet.form == "human") { done?.Invoke(); return; }
            var def = GameData.Species(pet.species);
            int school = def.element switch { "火" => 0, "水" => 1, "光" => 2, "暗" => 3, "森" => 4, _ => 2 };
            var stage = EvolutionStage.Create("pet_" + pet.species, PetClips.Body(pet.species, false), "pet_" + pet.species + "_evolved",
                PetClips.Body(pet.species, true), LightOf(def.element), school);
            if (!stage) { done?.Invoke(); return; }      // a partial content pack
            var screen = UiKit.Rect("evolution", parent).Fill();
            var show = screen.gameObject.AddComponent<EvolveCeremony>();
            show.pet = pet; show.def = def; show.done = done; show.before = before; show.stage = stage;
            if (before == null) stage.Aside = 0;
            show.Build(screen);
        }

        // 12-24 (Claude): the clear light of each element. Mixed with amber, as before, blue and violet had turned to grey. 建议
        static Color LightOf(string element) => element switch
        {
            "火" => Hex("FFAE5E"), "水" => Hex("7ED0F4"), "光" => Hex("FFD468"), "暗" => Hex("B898F2"), "森" => Hex("A4DC78"), _ => Hex("FFD08A")
        };

        void Build(RectTransform screen)
        {
            film = screen.gameObject.AddComponent<RawImage>(); film.texture = stage.Picture; film.material = UiKit.Film;
            flash = Panel(screen, "burst", new Color(1, .99f, .95f, 1), FlatSmall, false); flash.rectTransform.Fill(-40);
            safe = UiKit.Rect("safe", screen); FitSafe(safe);
            line = Panel(safe, "line", Hex("FFFCF4", .92f), Capsule, false).Dock(.5f, 0, .5f, 0, 0, 6 * GridStep, 74 * GridStep, 8 * GridStep);
            words = Single(Label(line, "", FsBody, Ink, true)); words.Pad(3 * GridStep, 2, 3 * GridStep, 0);
            line.gameObject.SetActive(false);
            skip = Panel(safe, "skip", Hex("FFFCF4", .80f), Capsule, false).TopR(4 * GridStep, 3 * GridStep, 15 * GridStep, 6 * GridStep);
            Single(Label(skip, "跳过", FsSub, WoodDark, true)).rectTransform.Fill(2);
            note = screen.gameObject.AddComponent<AudioSource>(); note.playOnAwake = false; note.clip = Resources.Load<AudioClip>("Audio/Sfx/chime") ?? Resources.Load<AudioClip>("Audio/Sfx/pickup");
            stage.OnBeat = i =>
            {
                note.pitch = Mathf.Pow(2, new[] { 0, 4, 7 }[Mathf.Min(i, 2)] / 12f); note.volume = (.5f + .16f * i) * Prefs.Sfx; if (note.clip) note.Play();
                GameAudio.Play("gale_thump", .34f + .16f * i);
            };
            stage.OnBurst = () => { GameAudio.Play("gale_light", .95f); GameAudio.Play("gale_finish", .7f); };
            stage.OnLand = () => { GameAudio.Play("gale_tap", .8f); GameAudio.Play("happy", .9f); };
            Pose();
        }

        void Say(int i, string text)
        {
            if (said == i) return;
            said = i; line.gameObject.SetActive(text != null); if (text == null) return;
            words.text = text; line.sizeDelta = new Vector2(Mathf.Max(40 * GridStep, words.GetPreferredValues(text).x + 9 * GridStep), line.sizeDelta.y); UiMotion.PopIn(line);
            GameAudio.Play(i == 0 ? "sparkle" : "gale_wind", .55f);
        }

        void Update()
        {
            age += Time.deltaTime;      // the same clock as the animators, also under a slow capture
            if (screen.x != Screen.width || screen.y != Screen.height)
            {
                screen = new Vector2Int(Screen.width, Screen.height); stage.Resize(); FitSafe(safe);
            }
            Pose();
            if (!Card && before != null && age >= EvolutionStage.Rest + Freeze + .25f) Result();      // not before the lens has come to rest on it
            if (before == null && age >= EvolutionStage.Rest + Tail) Finish();
        }

        void Pose()
        {
            const float burst = EvolutionStage.Burst;
            float t = age < burst ? age : age < burst + Freeze ? burst : age - Freeze;
            stage.Pose(t); film.texture = stage.Picture;
            string name = PetMath.DisplayName(pet) == def.evolution.name ? def.name : PetMath.DisplayName(pet);
            if (t >= burst - .25f) Say(9, null);
            else if (t >= EvolutionStage.Wrap + .15f) Say(1, Lines.TryGetValue(pet.species, out var told) ? told.rise : "光的花瓣合拢来，把它轻轻抱住了。");
            else if (t >= .30f) Say(0, name + "身上亮起来了……");
            // it opens out of white and bursts in white, once
            float open = 1 - age / .38f, white = age < burst ? 0 : .80f * Mathf.Exp(-(age - burst) / .17f);
            var c = flash.color; c.a = Mathf.Clamp01(Mathf.Max(open, white)); flash.color = c; flash.enabled = c.a > .004f;
        }

        // Name, element, four values with what was added, and the new move.
        void Result()
        {
            if (Card) return;
            line.gameObject.SetActive(false); skip.gameObject.SetActive(false);
            const float g = GridStep;
            var card = Framed(safe, "result").Dock(1, .5f, 1, .5f, -7 * g, -g, 66 * g, 80 * g); Card = card;
            Ribbon(card, "进化成功！", null, 48 * g, true);
            Single(Label(card, def.evolution.name, FsDisplay, WoodDark, true)).TopL(3 * g, 8 * g, 60 * g, 7 * g);
            var tag = UiKit.Rect("tags", card).Dock(.5f, 1, .5f, 1, 0, -16 * g, 32 * g, 5 * g);
            KitImage(tag, ElementBadge(def.element), 5 * g).Dock(0, .5f, 0, .5f, g, 0, 5 * g, 5 * g);
            Chip(tag, def.element + "属性", Color.Lerp(ElementColor(def.element), Milk, .56f), 13 * g, 5 * g).Dock(0, .5f, 0, .5f, 7 * g, 0, 13 * g, 5 * g);
            Chip(tag, $"Lv.{pet.level}", LeafTint, 10 * g, 5 * g).Dock(0, .5f, 0, .5f, 21 * g, 0, 10 * g, 5 * g);
            if (Lines.TryGetValue(pet.species, out var told)) Single(Label(card, told.card, FsSub, WoodMid, true)).TopL(3 * g, 22 * g, 60 * g, 5 * g);
            var now = PetMath.CalcStats(pet); var was = before ?? (now.hp, now.atk, now.def, now.spd);
            var rows = new[] { ("生命", was.hp, now.hp, Red), ("攻击", was.atk, now.atk, Orange), ("防御", was.def, now.def, Sky), ("速度", was.spd, now.spd, Grass) };
            for (int i = 0; i < rows.Length; i++)
            {
                var (label, a, b, c) = rows[i];
                var row = Panel(card, "value " + label, CreamDark, Capsule, false).TopL(5 * g, (28.5f + 7 * i) * g, 56 * g, 6 * g);
                Panel(row, "mark", c, FlatCircle, false).Dock(0, .5f, 0, .5f, 2 * g, 0, 2 * g, 2 * g);
                Single(Label(row, label, FsSub, Ink, true, TextAlignmentOptions.Left)).TopL(5.5f * g, 0, 10 * g, 6 * g);
                Single(Label(row, a.ToString(), FsSub, UiKit.Muted, true, TextAlignmentOptions.Right)).TopL(16 * g, 0, 8 * g, 6 * g);
                Panel(row, "to", UiKit.Muted, Direction, false).TopL(26 * g, 2.1f * g, 1.8f * g, 1.8f * g).localRotation = Quaternion.Euler(0, 0, -90);
                Single(Label(row, b.ToString(), FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(30 * g, 0, 10 * g, 6 * g);
                if (b > a) Single(Label(row, "+" + (b - a), FsSub, GrassDark, true, TextAlignmentOptions.Right)).TopL(41 * g, 0, 12 * g, 6 * g);
            }
            var move = Panel(card, "move", Picked, Capsule, false).TopL(5 * g, 57.5f * g, 56 * g, 6.5f * g);
            KitImage(move, "sparkle", 5 * g).Dock(0, .5f, 0, .5f, g, 0, 5 * g, 5 * g);
            Single(Label(move, "学会了「" + GameData.Skill(def.evolution.skill).name + "」", FsBody, WoodDark, true)).Pad(6 * g, 0, 3 * g, 0);
            Button(card, "继续", Yellow, WoodDark, FsHeading, Finish).Dock(.5f, 0, .5f, 0, 0, 2.5f * g, 36 * g, Target);
            UiMotion.PopIn(card); GameAudio.Play("levelup", .8f);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (before == null) { Finish(); return; }
            if (Card) return;
            age = EvolutionStage.Rest + Freeze + .30f; stage.Skip(EvolutionStage.Rest + .30f); Pose(); Result();
        }

        // Hand off in the same frame. Waiting for OnDestroy briefly exposes the party menu.
        void Finish()
        {
            if (!gameObject.activeSelf) return;
            var next = done; done = null;
            gameObject.SetActive(false); Destroy(gameObject);
            next?.Invoke();
        }
        void OnDisable() { if (stage) { Destroy(stage.gameObject); stage = null; } }
    }
}
