using System;
using Lingmu.Game;
using Lingmu.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public partial class GameUI
    {
        // 建议：一次横屏取景 640×360，JPEG 品质 75；普通存档和备份都能独立还原照片。
        const int PrintWidth = 960, PrintHeight = 540, JpegQuality = 84;
        Texture2D endingPrint;
        RectTransform endingSafe, captionPlate, speakerPlate, speakerTag;
        TextMeshProUGUI captionText, speakerText, speakerName;
        Action endingTap;
        RectTransform entering;
        float entryTime;

        void LateUpdate()
        {
            if (openPanel != "ending" || !entering) return;
            float t = Mathf.Clamp01((Time.unscaledTime - entryTime) / .27f);
            float settle = (1 - t) * (1 - t) * (1 - 1.75f * t);
            entering.localScale = Vector3.one * (1 - .085f * settle);
            if (t >= 1) entering = null;
        }

        void Arrive(RectTransform target)
        {
            entering = target; entryTime = Time.unscaledTime;
            target.localScale = Vector3.one * .915f;
        }
        bool guardianPress;
        Vector2 pressAt;

        internal static byte[] CaptureEnding(Camera camera)
        {
            var active = RenderTexture.active;
            var oldTarget = camera.targetTexture;
            RenderTexture frame = null;
            Texture2D pixels = null;
            try
            {
                frame = RenderTexture.GetTemporary(PrintWidth, PrintHeight, 24, RenderTextureFormat.ARGB32);
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = frame };
                if (RenderPipeline.SupportsRenderRequest(camera, request)) RenderPipeline.SubmitRenderRequest(camera, request);
                else { camera.targetTexture = frame; camera.Render(); }
                RenderTexture.active = frame;
                pixels = new Texture2D(PrintWidth, PrintHeight, TextureFormat.RGB24, false);
                pixels.ReadPixels(new UnityEngine.Rect(0, 0, PrintWidth, PrintHeight), 0, 0, false);
                return pixels.EncodeToJPG(JpegQuality);
            }
            catch (Exception error)
            {
                // Keep the already-saved day pending. A later visit can retake a lost graphics surface.
                Debug.LogWarning("[Lingmu] 合影取景失败，回到小镇会补拍。 " + error.Message);
                return null;
            }
            finally
            {
                camera.targetTexture = oldTarget; RenderTexture.active = active;
                if (frame) RenderTexture.ReleaseTemporary(frame);
                if (pixels) Destroy(pixels);
            }
        }

        void ReleaseEndingPrint()
        {
            if (endingPrint) Destroy(endingPrint);
            endingPrint = null;
        }

        void EndingPage(string name, Color background, Action tap)
        {
            entering = null;
            ReleaseEndingPrint(); RetireBox();
            endingTap = tap; dim.color = background;
            box = Panel(modal, name, Color.clear, FlatSmall).rectTransform.Fill();
            // 12-13 (QW, owner feedback): 字幕和章末操作跟随安全区，照片题签回到次标题档。 建议
            var touch = TapSurface(box);
            touch.onClick.AddListener(() => tap());
            endingSafe = Rect("safe", box).Fill();
            // 12-13 (QW, owner feedback): 字幕和章末操作跟随安全区，照片题签回到次标题档。 建议
            FitSafe(endingSafe);
            modal.SetAsLastSibling();
        }

        // 12-13 (QX-S, save/flow): Back keeps the current session. Only the retry button attempts another write. 建议
        internal void EndingWriteFailed(Action retry, Action keep)
        {
            Open("ending"); endingTap = keep;
            var card = NewBox("没能保存", new Vector2(102 * GridStep, 50 * GridStep));
            Label(card, "奖励已收到。请腾出空间后重试。\n也可以先回镇，保存前退出会丢失未存进度。", FsBody, Ink)
                .Middle(0, 3 * GridStep, 92 * GridStep, 17 * GridStep);
            Button(card, "保留本局回镇", Cream, WoodDark, FsBody, keep).LowL(10 * GridStep, 5 * GridStep, 38 * GridStep, Target);
            Button(card, "重试保存", Yellow, WoodDark, FsBody, retry).LowR(10 * GridStep, 5 * GridStep, 38 * GridStep, Target);
        }

        // 建议排版：以下尺寸和边距使用 UiKit 的 1920×1080 横屏参考坐标，在安全区内缩放。
        internal void BeginEnding(Action skip)
        {
            Open("ending");
            EndingPage("ending captions", Color.clear, skip);
            // 12-12 (QT, precision round): Give the voiced lines a contrast-safe plate and resident replies a separate cream speech tail. 建议
            // 12-13 (QW, owner feedback): 字幕和章末操作跟随安全区，照片题签回到次标题档。 建议
            // 12-23 (Claude): the words stand on the picture itself. A fall of dusk from the lower edge keeps them readable over
            // clouds and snow, where a brown plate used to cover a tenth of the scene. 建议
            var dusk = Panel(box, DecorationPrefix + "dusk", Hex("22304A", .62f), TopShade, false).rectTransform;
            dusk.anchorMin = Vector2.zero; dusk.anchorMax = new Vector2(1, 0);
            dusk.pivot = new Vector2(.5f, .5f);
            dusk.sizeDelta = new Vector2(0, 30 * GridStep); dusk.anchoredPosition = new Vector2(0, 15 * GridStep);
            dusk.localScale = new Vector3(1, -1, 1);
            dusk.SetAsFirstSibling();
            captionPlate = Rect("caption", endingSafe)
                .Dock(.5f, 0, .5f, 0, 0, 5 * GridStep, Mathf.Min(132 * GridStep, endingSafe.rect.width - 8 * GridStep), 12 * GridStep);
            captionText = Label(captionPlate, "", FsHeading, Ivory, true); captionText.Pad(20, 4, 20, 4);
            captionText.characterSpacing = 3; FieldInk(captionText);
            // 12-23 (Claude): whoever speaks is named above the words, with the name slip of the talk page, and the words stand where the tale's do. A cream
            // bubble used to hang over the heads: as soon as the lens came near, it covered the very faces that were speaking. 建议
            speakerPlate = Rect("resident bubble", endingSafe)
                .Dock(.5f, 0, .5f, 0, 0, 4 * GridStep, Mathf.Min(132 * GridStep, endingSafe.rect.width - 8 * GridStep), 18 * GridStep);
            speakerTag = Panel(speakerPlate, "name", Color.white, NameTab, false).Dock(.5f, 1, .5f, 1, 0, 0, 20 * GridStep, 6 * GridStep);
            speakerName = Single(Label(speakerTag, "", FsBody, WoodDark, true)); speakerName.Pad(1.5f * GridStep, .4f * GridStep, 1.5f * GridStep, 0);
            speakerText = Label(speakerPlate, "", FsHeading, Ivory, true); speakerText.Pad(20, GridStep, 20, 6.6f * GridStep);
            speakerText.characterSpacing = 3; FieldInk(speakerText);
            speakerPlate.gameObject.SetActive(false);
            // 12-12 (QT, precision round): Maintain the same skip path and dark quiet action on both story pages. 建议
            StoryExit("跳过", skip);
        }

        internal void EndingCaption(string line, Transform speaker = null)
        {
            // the actors are called B01_npc_granny and so on
            string key = speaker ? speaker.name.Substring(speaker.name.LastIndexOf('_') + 1) : null, name = key != null && GameData.Npcs.TryGetValue(key, out var who) ? who.name : null;
            bool voiced = speaker && name != null;
            Arrive(voiced ? speakerPlate : captionPlate);
            captionPlate.gameObject.SetActive(!voiced);
            speakerPlate.gameObject.SetActive(voiced);
            if (!voiced) { captionText.text = line; return; }
            speakerText.text = line; speakerName.text = name;
            speakerTag.sizeDelta = new Vector2(5 * GridStep + name.Length * FsBody * TextScale, speakerTag.sizeDelta.y);
        }

        // 12-12 (QT, precision round): Keep the visible return pill smaller than its padded hit area. 建议
        void StoryExit(string title, Action next)
        {
            // 12-23 (Claude): a light key half as tall as its touch area, so that it never weighs on the picture. 建议
            var hit = Panel(endingSafe, "button " + title, Color.clear, FlatSmall);
            hit.TopR(4 * GridStep, 2 * GridStep, 22 * GridStep, Target);
            var face = Panel(hit.transform, "face", new Color(1, .985f, .94f, .86f), Capsule, false);
            face.Pad(1.5f * GridStep, 2.5f * GridStep, 1.5f * GridStep, 2.5f * GridStep);
            KitClick(hit, next, face);
            Single(Label(hit.transform, title, FsSub, WoodDark, true)).Pad(2 * GridStep, 2.5f * GridStep, 2 * GridStep, 2.5f * GridStep);
        }

        internal void ShowEndingPhoto(Action next, bool journal)
        {
            var w = session.S.world; var copy = EndingLines.Text.photo_card;
            // 12-12 (QT, precision round): Mount the untouched camera print above a soft paper shadow. 建议
            EndingPage("ending photo", Scrim, next);
            var card = Panel(endingSafe, "print", Milk, FlatSmall, false, true).Middle(0, 22, 1008, 704);
            if (!journal) Arrive(card);
            var image = Rect("camera still", card).TopL(24, 24, 960, 540).gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            endingPrint = new Texture2D(2, 2, TextureFormat.RGB24, false);
            endingPrint.LoadImage(w.endingPhotoJpeg, true);
            image.texture = endingPrint;
            // 12-12 (QT, precision round): Place textile tape above the photograph and a cloud postmark beside the original day line. 建议
            for (int i = 0; i < 2; i++)
            {
                // 12-13 (QW, owner feedback): 相片胶带有意跨过纸边，标记贴纸本身。 建议
                var tape = Panel(card, DecorationPrefix + "tape", i == 0 ? LeafTint : Picked, FlatSmall, false).Dock(i, 1, .5f, .5f, i == 0 ? 50 : -50, -18, 168, 46);
                tape.localRotation = Quaternion.Euler(0, 0, i == 0 ? 26 : -26);
                Paper(tape, inset: 4, checks: true);
            }
            Panel(card, "rule", Rule, FlatSmall, false).LowL(82, 74, 838, 2);
            var seal = Rect(DecorationPrefix + "lighthouse seal", card).LowR(5, 4, 100, 100).gameObject.AddComponent<RawImage>();
            seal.raycastTarget = false;
            seal.texture = Resources.Load<Texture2D>("Vfx/MemorySeal");
            // 12-13 (QW, owner feedback): 字幕和章末操作跟随安全区，照片题签回到次标题档。 建议
            Label(card, copy.title, FsHeading, WoodDark, true).LowL(24, 77, 960, 50);
            Label(card, EndingLines.Pick(copy.lines, w.endingPhotoDay).Replace("{day}", w.endingPhotoDay.ToString()), FsSub, WoodDark)
                .LowL(64, 10, 830, 64);
            StoryExit(journal ? "回到手记" : "跳过", next);
        }

        internal void ShowChapterEnd(Action close)
        {
            // 12-24 (Claude): the name of the chapter stands over the place it tells of, as it did after the first flight; the lamp goes on turning behind it.
            // The painted sea, the island and the leaves that used to cover the scene were full of grain, and the small clouds beside the title had lost an edge. 建议
            var chapter = EndingLines.Text.chapter_end; int cut = chapter.title.IndexOf('·');
            string part = cut > 0 ? chapter.title.Substring(0, cut).Trim() : "第一章", name = chapter.title.Substring(cut + 1).Trim();
            EndingPage("ending chapter", Hex("16204A", .16f), close);
            var dusk = Panel(box, DecorationPrefix + "dusk", Hex("131C42", .74f), TopShade, false).rectTransform.Fill(); dusk.SetAsFirstSibling();
            TextMeshProUGUI Line(string text, float size, Color ink, float y, float wide, float high)
            {
                var t = Single(Label(endingSafe, text, size, ink, true)); t.fontSharedMaterial = Soft(t); t.Middle(0, y * GridStep, wide * GridStep, high * GridStep); return t;
            }
            Line(part, FsHeading, Hex("F6DFA8"), 39, 60, 6).characterSpacing = 10;
            Line(name, FsDisplay * 1.85f, Ivory, 29, 120, 13).characterSpacing = 18;
            KitImage(endingSafe, "deco_rule_wave_dots", 36 * GridStep).Middle(0, 20 * GridStep, 36 * GridStep, 6 * GridStep);
            Line(chapter.teaser, FsHeading, Ivory, 13.5f, 150, 6).characterSpacing = 3;
            Button(endingSafe, "回到小镇", Yellow, WoodDark, FsHeading, close).Dock(.5f, 0, .5f, 0, 0, 6 * GridStep, 36 * GridStep, 10 * GridStep);
        }
        // Words on a night sky: the letters themselves, and a breath of the dark round them.
        static Material Soft(TextMeshProUGUI t) { FieldInk(t); return t.fontSharedMaterial; }

        // 12-23 (Claude): the name of the chapter over the live island, once, after the first flight. It takes no tap and holds nothing up. 建议
        internal void ChapterCard(string title, string line) => StartCoroutine(Chapter(title, line));
        System.Collections.IEnumerator Chapter(string title, string line)
        {
            var card = Rect("chapter card", transform).Fill(); card.SetAsLastSibling(); var fade = card.gameObject.AddComponent<CanvasGroup>(); fade.blocksRaycasts = fade.interactable = false; fade.alpha = 0;
            Panel(card, DecorationPrefix + "light", new Color(1, 1, .98f, .72f), SoftBlob, false).Middle(0, 14 * GridStep, 190 * GridStep, 78 * GridStep);
            Single(Label(card, "第一章", FsBody, Hex("5C7A96"), true)).Middle(0, 23 * GridStep, 60 * GridStep, 5 * GridStep);
            var name = Single(Label(card, title, FsDisplay * 1.5f, Hex("164842"), true)); name.characterSpacing = 14; name.Middle(0, 15 * GridStep, 100 * GridStep, 10 * GridStep);
            KitImage(card, "deco_rule_wave", 40 * GridStep).Middle(0, 8.5f * GridStep, 40 * GridStep, 4 * GridStep);
            Single(Label(card, line, FsHeading, Hex("354A45"), true)).Middle(0, 3.5f * GridStep, 120 * GridStep, 6 * GridStep);
            for (float t = 0; t < 4.4f && card; t += Mathf.Min(Time.unscaledDeltaTime, .05f))
            {
                fade.alpha = Mathf.SmoothStep(0, 1, t / .7f) * (1 - Mathf.SmoothStep(0, 1, (t - 3.6f) / .8f));
                yield return null;
            }
            if (card) Destroy(card.gameObject);
        }

        internal void CloseEnding()
        {
            if (openPanel != "ending" || !session || !modal) return;
            entering = null;
            endingTap = null; ReleaseEndingPrint(); RetireBox();
            openPanel = null; Close();
        }

        void ReadGuardianTap(TownArea town)
        {
            if (session.S.world?.lighthouseBossDone != true || session.Clock.Paused) { guardianPress = false; return; }
            var pointer = UnityEngine.InputSystem.Pointer.current;
            if (pointer == null) return;
            if (pointer.press.wasPressedThisFrame)
            {
                pressAt = pointer.position.ReadValue(); guardianPress = !OverUi(pressAt);
            }
            if (!guardianPress || !pointer.press.wasReleasedThisFrame) return;
            guardianPress = false;
            var p = pointer.position.ReadValue(); var events = UnityEngine.EventSystems.EventSystem.current;
            float slop = events ? events.pixelDragThreshold : 5;
            if ((p - pressAt).sqrMagnitude <= slop * slop && !OverUi(p) && Camera.main)
                town.TapGuardian(Camera.main.ScreenPointToRay(p));
        }

        void CheckNightBeam()
        {
            var s = session.S;
            if (openPanel != null || session.Clock.Paused || s.world?.lighthouseBossDone != true ||
                !(session.Area is HomeArea or ExpeditionArea) || GameTime.PhaseAt(s.clock) == "day" ||
                s.world.lastBeamNight == s.day) return;
            // This clock counts through midnight to 30:00 before settlement increments day.
            s.world.lastBeamNight = s.day;
            ShowToast(EndingLines.Pick(EndingLines.Text.night_beam, s.day));
            session.Save();
        }
    }
}
