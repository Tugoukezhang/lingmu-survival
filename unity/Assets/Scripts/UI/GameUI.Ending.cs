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
        const int PrintWidth = 640, PrintHeight = 360, JpegQuality = 75;
        Texture2D endingPrint;
        RectTransform endingSafe, captionPlate, speakerPlate;
        TextMeshProUGUI captionText, speakerText;
        Action endingTap;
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
            ReleaseEndingPrint(); RetireBox();
            endingTap = tap; dim.color = background;
            box = Panel(modal, name, Color.clear, FlatSmall).rectTransform.Fill();
            var touch = box.gameObject.AddComponent<Button>(); touch.transition = Selectable.Transition.None;
            touch.onClick.AddListener(() => tap());
            endingSafe = Rect("safe", box).Fill();
            endingSafe.anchorMin = safe.anchorMin; endingSafe.anchorMax = safe.anchorMax;
            modal.SetAsLastSibling();
        }

        // 建议排版：以下尺寸和边距使用 UiKit 的 1920×1080 横屏参考坐标，在安全区内缩放。
        internal void BeginEnding(Action skip)
        {
            Open("ending");
            EndingPage("ending captions", Color.clear, skip);
            var paper = Cream; paper.a = .94f;
            captionPlate = Panel(endingSafe, "caption", paper, Capsule, false)
                .Dock(.5f, 0, .5f, 0, 0, 42, Mathf.Min(1060, safe.rect.width - 80), 86);
            captionText = Label(captionPlate, "", FsBody, WoodDark); captionText.Pad(32, 4, 32, 4);
            speakerPlate = Panel(endingSafe, "resident bubble", paper, FlatSmall, false).Middle(0, 0, 640, 94);
            speakerText = Label(speakerPlate, "", FsSub, WoodDark); speakerText.Pad(24, 4, 24, 4);
            speakerPlate.gameObject.SetActive(false);
            Button(endingSafe, "跳过", Cream, WoodDark, FsMin, skip, Capsule).TopR(28, 24, 150, TouchMin);
        }

        internal void EndingCaption(string line, Transform speaker = null)
        {
            captionPlate.gameObject.SetActive(!speaker);
            speakerPlate.gameObject.SetActive(speaker);
            if (!speaker) { captionText.text = line; return; }
            speakerText.text = line;
            var screen = Camera.main.WorldToScreenPoint(speaker.position + Vector3.up * (GameSession.HeroHeight + .25f));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(endingSafe, screen, null, out var p);
            var bounds = endingSafe.rect;
            var half = speakerPlate.sizeDelta * .5f;
            speakerPlate.anchoredPosition = new Vector2(
                Mathf.Clamp(p.x, bounds.xMin + half.x, bounds.xMax - half.x),
                Mathf.Clamp(p.y + half.y, bounds.yMin + half.y, bounds.yMax - half.y));
        }

        internal void ShowEndingPhoto(Action next, bool journal)
        {
            var w = session.S.world; var copy = EndingLines.Text.photo_card;
            EndingPage("ending photo", new Color(.19f, .16f, .14f, .40f), next);
            var card = Panel(endingSafe, "print", Cream, FlatSmall, false).Middle(0, 22, 1008, 704);
            var image = Rect("camera still", card).TopL(24, 24, 960, 540).gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            endingPrint = new Texture2D(2, 2, TextureFormat.RGB24, false);
            endingPrint.LoadImage(w.endingPhotoJpeg, true);
            image.texture = endingPrint;
            Label(card, copy.title, FsTitle, WoodDark, true).LowL(24, 77, 960, 50);
            Label(card, EndingLines.Pick(copy.lines, w.endingPhotoDay).Replace("{day}", w.endingPhotoDay.ToString()), FsSub, WoodDark)
                .LowL(24, 16, 960, 58);
            Button(endingSafe, journal ? "回到手记" : "跳过", Cream, WoodDark, FsMin, next, Capsule).TopR(28, 24, 180, TouchMin);
        }

        internal void ShowChapterEnd(Action close)
        {
            var chapter = EndingLines.Text.chapter_end;
            // 12-12 (QT, precision round): Tile the approved 5% motif only on the opaque full-screen page. 建议
            EndingPage("ending chapter", Hex("DDEBF0"), close);
            Paper(box, true);
            Label(endingSafe, chapter.title, FsTitle, WoodDark, true).Middle(0, 72, 1120, 94);
            Label(endingSafe, chapter.teaser, FsBody, WoodDark).Middle(0, -24, 1280, 90);
            Button(endingSafe, "回到小镇", Picked, WoodDark, FsBody, close, Capsule).Middle(0, -188, 260, TouchMin);
        }

        internal void CloseEnding()
        {
            if (openPanel != "ending" || !session || !modal) return;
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
