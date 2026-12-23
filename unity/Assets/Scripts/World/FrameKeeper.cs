// 12-23 (Claude, owner: "手机上可能会卡，需要真机确认"): the town now draws up to 58k triangles for its street, and no phone here can say what that
// costs. So the phone measures itself. Every two seconds this takes the median frame; three slow windows in a row (under 26 pictures a second)
// give up one step of picture: first a finer grid of pixels, then the length of the shadows. It never climbs back by itself, so nothing flickers.
// With "fps" in the page address (…/index.html?fps) a small line shows the numbers of each scene, to be photographed and sent back.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Lingmu.World
{
    public sealed class FrameKeeper : MonoBehaviour
    {
        internal const float Slow = 1 / 26f, Window = 2;
        // share of the screen's pixels along each side, share of the shadow distance
        internal static readonly (float scale, float shadow)[] Steps = { (1, 1), (.85f, 1), (.75f, .75f), (.65f, .6f) };
        public static int Step { get; private set; }

        readonly List<float> frames = new List<float>(256);
        readonly Dictionary<string, (float median, float worst)> seen = new Dictionary<string, (float, float)>();
        float open, shadows = -1; int slow; bool show; GUIStyle style; string text = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            Step = 0; if (Application.isEditor || !Application.isMobilePlatform && Application.platform != RuntimePlatform.WebGLPlayer) return;
            var g = new GameObject("frame keeper"); DontDestroyOnLoad(g); var keeper = g.AddComponent<FrameKeeper>();
            keeper.show = (Application.absoluteURL ?? "").Contains("fps");
        }

        void OnEnable() => SceneManager.sceneLoaded += Fresh;
        void OnDisable() => SceneManager.sceneLoaded -= Fresh;
        // the first seconds of a scene load and compile: they say nothing about the scene
        void Fresh(Scene scene, LoadSceneMode mode) { frames.Clear(); open = -3; slow = 0; }

        void Update()
        {
            float d = Time.unscaledDeltaTime; open += d; if (open < 0 || d > .5f) return;      // half a second: the browser tab slept
            frames.Add(d); if (open < Window || frames.Count < 8) return;
            frames.Sort(); float median = frames[frames.Count / 2], worst = frames[Mathf.Min(frames.Count - 1, frames.Count * 97 / 100)]; frames.Clear(); open = 0;
            if (Judge(median, ref slow, Step)) { Step++; Apply(); }
            if (!show) return;
            seen[SceneManager.GetActiveScene().name] = (median, worst); text = $"{SystemInfo.graphicsDeviceName}  {Screen.width}x{Screen.height}  tier {DeviceTier.Current}  step {Step}";
            foreach (var s in seen) text += $"\n{s.Key}: {1 / s.Value.median:0} fps, slow frames {1 / s.Value.worst:0}";
        }

        // true: time to give up a step
        internal static bool Judge(float median, ref int slow, int step)
        {
            slow = median > Slow ? slow + 1 : 0; if (slow < 3 || step >= Steps.Length - 1) return false;
            slow = 0; return true;
        }

        void Apply()
        {
            if (!((QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline) is UniversalRenderPipelineAsset rp)) return;
            if (shadows < 0) shadows = rp.shadowDistance;
            rp.renderScale = Steps[Step].scale; rp.shadowDistance = shadows * Steps[Step].shadow;
        }

        void OnGUI()
        {
            if (!show || text.Length == 0) return;
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = Mathf.Max(14, Screen.height / 42), wordWrap = false };
            var size = style.CalcSize(new GUIContent(text)); GUI.Box(new Rect(Screen.width * .5f - size.x * .5f, 6, size.x, size.y), text, style);
        }
    }
}
