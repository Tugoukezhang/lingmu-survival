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
        RectTransform endingSafe, captionPlate, speakerPlate, tailEdge, tailFill;
        TextMeshProUGUI captionText, speakerText;
        Action endingTap;
        Transform voice;
        RectTransform entering;
        float entryTime;

        // Follow the final camera position, even when several frames pass between lines.
        void LateUpdate()
        {
            if (openPanel != "ending") return;
            if (voice && speakerPlate && speakerPlate.gameObject.activeInHierarchy && Camera.main)
                FollowVoice(voice);
            if (!entering) return;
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
            voice = null; entering = null;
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
            captionPlate = Panel(endingSafe, "caption", FloatInk, Capsule, false)
                .Dock(.5f, 0, .5f, 0, 0, 5 * GridStep, Mathf.Min(120 * GridStep, endingSafe.rect.width - 8 * GridStep), 12 * GridStep);
            captionText = Label(captionPlate, "", FsBody, Ivory); captionText.Pad(38, 4, 38, 4);
            speakerPlate = Panel(endingSafe, "resident bubble", Color.white, GoalWash, false).Middle(0, 0, 68 * GridStep, 12 * GridStep);
            Tail(speakerPlate, 120, Cream, WoodMid);
            tailEdge = (RectTransform)speakerPlate.Find("tail edge");
            tailFill = (RectTransform)speakerPlate.Find("tail");
            speakerText = Label(speakerPlate, "", FsSub, WoodDark); speakerText.Pad(24, 8, 24, 6);
            speakerPlate.gameObject.SetActive(false);
            // 12-12 (QT, precision round): Maintain the same skip path and dark quiet action on both story pages. 建议
            StoryExit("跳过", skip);
        }

        internal void EndingCaption(string line, Transform speaker = null)
        {
            voice = speaker;
            Arrive(speaker ? speakerPlate : captionPlate);
            captionPlate.gameObject.SetActive(!speaker);
            speakerPlate.gameObject.SetActive(speaker);
            if (!speaker) { captionText.text = line; return; }
            speakerText.text = line;
            FollowVoice(speaker);
        }

        void FollowVoice(Transform speaker)
        {
            var screen = Camera.main.WorldToScreenPoint(speaker.position + Vector3.up * (GameSession.HeroHeight + .25f));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(endingSafe, screen, null, out var p);
            var bounds = endingSafe.rect;
            var half = speakerPlate.sizeDelta * .5f;
            float inset = 3 * GridStep;
            speakerPlate.anchoredPosition = new Vector2(
                Mathf.Clamp(p.x, bounds.xMin + half.x + inset, bounds.xMax - half.x - inset),
                Mathf.Clamp(p.y + half.y + 14, bounds.yMin + half.y + inset, bounds.yMax - half.y - inset));
            float tailX = Mathf.Clamp(p.x - speakerPlate.anchoredPosition.x + half.x, 48, 2 * half.x - 48);
            tailEdge.anchoredPosition = new Vector2(tailX, -3);
            tailFill.anchoredPosition = new Vector2(tailX, 0);
        }

        // 12-12 (QT, precision round): Keep the visible return pill smaller than its padded hit area. 建议
        void StoryExit(string title, Action next)
        {
            var key = Button(endingSafe, title, FloatInk, Ivory, FsSub, next, Capsule);
            // 12-13 (QW, owner feedback): 字幕和章末操作跟随安全区，照片题签回到次标题档。 建议
            key.TopR(6 * GridStep, 4 * GridStep, 22 * GridStep, Target);
            key.GetComponentInChildren<TextMeshProUGUI>().color = Ivory;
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
            var chapter = EndingLines.Text.chapter_end;
            // 12-12 (QT, precision round): Frame the chapter title with the existing painted sea, island and foliage, keeping text on the cream centre. 建议
            EndingPage("ending chapter", Hex("DDEBF0"), close);
            var sky = KitGlyph(box, "cloud sea", Resources.Load<Sprite>("UI/Frame/expedition_cloud_sea"));
            sky.preserveAspect = false; sky.rectTransform.Fill(); sky.color = new Color(1, 1, 1, .74f);
            Panel(box, "cream centre", Cream, SoftBlob, false).Middle(0, 0, 2320, 1580);
            Paper(box, true);
            var island = KitGlyph(box, "island", Resources.Load<Sprite>("UI/Title/title_island"));
            island.Dock(.5f, .5f, .5f, .5f, 0, 306, 414, 280);
            var leaves = KitGlyph(box, "leaves", Resources.Load<Sprite>("UI/Title/title_leaves"));
            leaves.preserveAspect = false; leaves.rectTransform.Fill(); leaves.color = new Color(1, 1, 1, .52f);
            endingSafe.SetAsLastSibling();
            // 12-13 (QW, owner feedback): 字幕和章末操作跟随安全区，照片题签回到次标题档。 建议
            var tab = Panel(endingSafe, "title slip", Color.white, GoalWash, false).Middle(0, 11 * GridStep, 78 * GridStep, Target);
            KitImage(tab, "orn_cloud", 152).Middle(-344, 0, 152, 110);
            KitImage(tab, "orn_cloud", 152).Middle(344, 0, 152, 110);
            // 12-13 (QW, owner feedback): 章名避开两端云朵。 建议
            Single(Label(tab, chapter.title, FsTitle, WoodDark, true)).Pad(118, 4, 118, 0);
            KitGlyph(endingSafe, "upper rule", Kit5("deco_rule_wave")).Middle(0, 14, 552, 48);
            Label(endingSafe, chapter.teaser, FsBody, WoodDark).Middle(0, -66, 1280, 90);
            KitGlyph(endingSafe, "lower rule", Kit5("deco_rule_wave")).Middle(0, -142, 552, 48);
            // 12-13 (QW, owner feedback): 字幕和章末操作跟随安全区，照片题签回到次标题档。 建议
            Button(endingSafe, "回到小镇", Yellow, WoodDark, FsHeading, close).Middle(0, -27 * GridStep, 42 * GridStep, 12 * GridStep);
        }

        internal void CloseEnding()
        {
            if (openPanel != "ending" || !session || !modal) return;
            voice = null; entering = null;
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
