// Music, ambience and sound effects. Clips live in Resources/Audio (made by tools/audio/make_audio.py, all our own
// synthesized sound): Music/<track>, Ambience/<loop>, Sfx/<name>. A missing clip is simply skipped.
// Which music and ambience play is decided here every half second from the game state (area, day phase, battle),
// so the rest of the code only calls GameAudio.Play("…") for one-off sounds.
using System.Collections.Generic;
using Lingmu.Game;
using Lingmu.Rules;
using UnityEngine;

namespace Lingmu.UI
{
    public class GameAudio : MonoBehaviour
    {
        static GameAudio inst;
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

        AudioSource[] music = new AudioSource[2]; int activeMusic;
        AudioSource sfx, steps;
        // 12-05 P14: two ambience sources crossfade (day to night, home to town) instead of cutting; the near layers
        // (a pond, the leaves overhead) loop under them, each as loud as the player is close.
        readonly AudioSource[] ambs = new AudioSource[2]; int activeAmb; float ambFade = 1;
        readonly AudioSource[] near = new AudioSource[2];   // 0 water, 1 leaves
        static readonly string[] NearClips = { "water", "leaves" };
        readonly float[] nearTarget = new float[2], nearLevel = new float[2];
        public const float NearVolume = .5f;      // 建议：贴着池塘/树下时，近处声音比整片环境声略响
        public const float NearFadeTime = .8f;    // 建议：走近走远时约 0.8 秒跟上
        public static float NearLevel(int i) => inst ? inst.nearLevel[i] : 0;   // for tests
        public static string AmbienceName => inst ? inst.ambName : null;
        readonly AudioSource[] notes = new AudioSource[3]; int nextNote;
        string musicName, ambName;
        float ambGain = 1, musicGain = 1, nextCheck;
        float fade = 1;   // 0 → 1 while crossfading

        static GameAudio I
        {
            get
            {
                if (!inst)
                {
                    var go = new GameObject("GameAudio");
                    DontDestroyOnLoad(go);
                    inst = go.AddComponent<GameAudio>();
                }
                return inst;
            }
        }

        void Awake()
        {
            for (int i = 0; i < 2; i++) { music[i] = gameObject.AddComponent<AudioSource>(); music[i].loop = true; music[i].playOnAwake = false; }
            for (int i = 0; i < 2; i++) { ambs[i] = gameObject.AddComponent<AudioSource>(); ambs[i].loop = true; ambs[i].playOnAwake = false; }
            for (int i = 0; i < 2; i++) { near[i] = gameObject.AddComponent<AudioSource>(); near[i].loop = true; near[i].playOnAwake = false; }
            sfx = gameObject.AddComponent<AudioSource>(); sfx.playOnAwake = false;
            steps = gameObject.AddComponent<AudioSource>(); steps.playOnAwake = false;
            for (int i = 0; i < notes.Length; i++) { notes[i] = gameObject.AddComponent<AudioSource>(); notes[i].playOnAwake = false; }
            // the generated scenes have no AudioListener; all our sounds are 2D, so one on this object is enough
            if (!FindAnyObjectByType<AudioListener>()) gameObject.AddComponent<AudioListener>();
            if (Application.platform == RuntimePlatform.WebGLPlayer) Prepare(Clip("Sfx/click"));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (Application.isPlaying) { var _ = I; } }

        static AudioClip Clip(string path)
        {
            if (!cache.TryGetValue(path, out var c)) cache[path] = c = Resources.Load<AudioClip>("Audio/" + path);
            return c;
        }

        // ---------- one-off sounds ----------
        static readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        public static void Play(string name, float volume = 1, float pitchJitter = 0.04f)
        {
            if (!Application.isPlaying) return;
            var c = Clip("Sfx/" + name);
            if (!c) return;
            float now = Time.unscaledTime;
            if (lastPlayed.TryGetValue(name, out var t) && now - t < 0.05f) return;   // the same sound twice in one frame
            lastPlayed[name] = now;
            var s = I.sfx;
            s.pitch = pitchJitter == 0 ? 1 : 1 + Random.Range(-pitchJitter, pitchJitter);
            s.PlayOneShot(c, volume * Prefs.Sfx);
        }

        // 12-13 (QW, owner feedback): Prewarm separate voices for overlapping impact layers. Never bend another sound's pitch. 建议
        AudioSource[] layers;
        int nextLayer;
        internal static void PrepareLayers(string[] paths)
        {
            if (!Application.isPlaying) return;
            var g = I;
            if (g.layers == null)
            {
                g.layers = new AudioSource[12];
                for (int i = 0; i < g.layers.Length; i++)
                {
                    var voice = g.gameObject.AddComponent<AudioSource>();
                    voice.playOnAwake = false;
                    g.layers[i] = voice;
                }
            }
            foreach (var path in paths) Clip(path);
        }

        // 12-13 (QW, owner feedback): Reuse idle voices before stealing the oldest slot in a crowded relay. 建议
        internal static void Layer(string path, float volume, float pitch)
        {
            if (!Application.isPlaying || !inst || inst.layers == null) return;
            var clip = Clip(path);
            var gain = volume * Prefs.Sfx;
            if (!clip || gain <= 0) return;
            var g = inst;
            for (int i = 0; i < g.layers.Length && g.layers[g.nextLayer].isPlaying; i++)
                g.nextLayer = (g.nextLayer + 1) % g.layers.Length;
            var voice = g.layers[g.nextLayer];
            g.nextLayer = (g.nextLayer + 1) % g.layers.Length;
            voice.clip = clip;
            voice.pitch = pitch * Random.Range(.96f, 1.04f);
            voice.volume = gain;
            voice.Play();
        }

        // 12-13 (QW, owner feedback): Mid-shot speed toggles affect only the arena voices. Leave music and UI sounds alone.
        internal static void RetimeLayers(float ratio)
        {
            if (!inst || inst.layers == null) return;
            foreach (var voice in inst.layers) if (voice.isPlaying) voice.pitch *= ratio;
        }

        // 12-13 (QW, owner feedback): Retire a cancelled arena's tails without touching music or the outcome jingle.
        internal static void StopLayers()
        {
            if (!inst || inst.layers == null) return;
            foreach (var voice in inst.layers) if (voice && voice.isPlaying) voice.Stop();
        }

        // docs/28 #7 (Luma Island study): a quick run of pickups climbs a major scale, so a good haul sounds like one.
        // Notes take turns on their own sources: changing a source's pitch would bend a note that is still ringing.
        static readonly float[] Scale = { 1f, 1.1225f, 1.2599f, 1.3348f, 1.4983f, 1.6818f, 1.8877f, 2f };
        static int pickStep; static float pickAt = -9;
        public static void Pickup()
        {
            if (!Application.isPlaying) return;
            var c = Clip("Sfx/pickup") ?? Clip("Sfx/pick");
            if (!c) return;
            float now = Time.unscaledTime;
            pickStep = now - pickAt < 1.1f ? Mathf.Min(pickStep + 1, Scale.Length - 1) : 0;
            pickAt = now;
            var g = I; var s = g.notes[g.nextNote]; g.nextNote = (g.nextNote + 1) % g.notes.Length;
            s.pitch = Scale[pickStep];
            s.PlayOneShot(c, .75f * Prefs.Sfx);
        }

        // 12-05 P14: a footstep on "grass", "dirt", "wood" or "stone": three takes per ground, never the same twice in a
        // row. Steps have a source of their own, so their pitch wobble never bends another sound that is still ringing.
        public const float StepVolume = .45f;   // 建议：脚步比其他音效轻
        static int lastTake = -1;
        public static void Step(string ground)
        {
            if (!Application.isPlaying || string.IsNullOrEmpty(ground)) return;
            int take = lastTake < 0 ? Random.Range(0, 3) : (lastTake + Random.Range(1, 3)) % 3;
            var c = Clip("Sfx/step_" + ground + "_" + (take + 1));
            if (!c) return;
            lastTake = take;
            var s = I.steps;
            s.pitch = 1 + Random.Range(-.05f, .05f);
            s.PlayOneShot(c, StepVolume * Prefs.Sfx);
        }

        public static void Refresh() { if (inst) inst.ApplyVolumes(); }

        // a sound for the verb of an action spot (farm, gathering)
        public static void Verb(string verb)
        {
            if (string.IsNullOrEmpty(verb)) return;
            string n = verb.Contains("浇") ? "water" : verb.Contains("播") ? "plant" : verb.Contains("收获") ? "harvest" : verb.Contains("开垦") ? "dig"
                : verb.Contains("砍") ? "chop" : verb.Contains("敲") || verb.Contains("挖") ? "mine" : verb.Contains("摘") || verb.Contains("捡") ? "pick"
                : verb.Contains("打开") ? "chest" : null;
            if (n != null) Play(n);
        }

        // ---------- music and ambience ----------
        void Update()
        {
            if (fade < 1)
            {
                fade = Mathf.Min(1, fade + Time.unscaledDeltaTime / 1.2f);
                ApplyVolumes();
                if (fade >= 1) music[1 - activeMusic].Stop();
            }
            if (ambFade < 1)
            {
                ambFade = Mathf.Min(1, ambFade + Time.unscaledDeltaTime / 2f);
                ApplyVolumes();
                if (ambFade >= 1) ambs[1 - activeAmb].Stop();
            }
            UpdateNear();
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.5f;
            var g = GameSession.I;
            string m, a; float ag = 1, mg = 1;
            nearTarget[0] = nearTarget[1] = 0;
            if (!g || g.S == null) { m = "home"; a = null; }
            else
            {
                bool night = GameTime.PhaseAt(g.S.clock) == "night";
                string area = g.Area ? g.Area.Id : "home";
                if (g.Battle != null && g.Battle.over == null) { m = "battle"; a = null; }
                else if (area == "expedition") { m = "explore"; a = night ? "fog" : "wind"; mg = night ? 0.6f : 1; }
                // 12-05 (polish): the daytime breeze carries the eave bells across the plaza.
                else { m = "home"; a = night ? "night" : area == "town" ? "town" : "day"; ag = area == "house" ? 0.35f : 1; mg = night ? 0.7f : 1; }
                if (g.Area && g.player && area != "house" && (g.Battle == null || g.Battle.over != null))
                {
                    var (water, leaves) = g.Area.Nearby(g.player.position);
                    nearTarget[0] = water; nearTarget[1] = leaves * (night ? .6f : 1);   // 建议：夜里树叶声轻一些
                }
            }
            SetMusic(m); SetAmbience(a);
            if (ag != ambGain || mg != musicGain) { ambGain = ag; musicGain = mg; ApplyVolumes(); }
        }

        void SetMusic(string name)
        {
            if (name == musicName) return;
            var c = name != null ? Clip("Music/" + name) : null;
            musicName = name;
            activeMusic = 1 - activeMusic;
            var src = music[activeMusic];
            src.clip = c;
            if (c) src.Play(); else src.Stop();
            fade = 0;
            ApplyVolumes();
        }

        void SetAmbience(string name)
        {
            if (name == ambName) return;
            ambName = name;
            var c = name != null ? Clip("Ambience/" + name) : null;
            activeAmb = 1 - activeAmb;
            var src = ambs[activeAmb];
            src.clip = c;
            if (c) src.Play(); else src.Stop();
            ambFade = 0;
            ApplyVolumes();
        }

        // The browser decodes on a separate thread. Reading length before it has a buffer returns zero.
        static bool Prepare(AudioClip clip)
        {
            if (!clip) return false;
            if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            return clip.loadState == AudioDataLoadState.Loaded;
        }

        void UpdateNear()
        {
            float step = Time.unscaledDeltaTime / NearFadeTime;
            for (int i = 0; i < 2; i++)
            {
                if (nearLevel[i] == nearTarget[i] && (nearLevel[i] > 0) == near[i].isPlaying) continue;
                nearLevel[i] = Mathf.MoveTowards(nearLevel[i], nearTarget[i], step);
                var s = near[i];
                if (nearLevel[i] > 0 && !s.isPlaying)
                {
                    var clip = s.clip ? s.clip : Clip("Ambience/" + NearClips[i]);
                    if (!clip || (Application.platform == RuntimePlatform.WebGLPlayer && !Prepare(clip)))
                    {
                        nearLevel[i] = 0;
                        continue;
                    }
                    if (!s.clip) s.clip = clip;
                    s.time = Random.Range(0, s.clip.length * .9f);   // not always the same bar of the loop
                    s.Play();
                }
                else if (nearLevel[i] <= 0 && s.isPlaying) s.Stop();   // nothing near: no voice spent on silence
                s.volume = Prefs.Sfx * NearVolume * nearLevel[i];
            }
        }

        void ApplyVolumes()
        {
            float mv = Prefs.Music * 0.55f * musicGain;
            music[activeMusic].volume = mv * fade;
            music[1 - activeMusic].volume = mv * (1 - fade);
            float av = Prefs.Sfx * 0.45f * ambGain;
            ambs[activeAmb].volume = av * ambFade;
            ambs[1 - activeAmb].volume = av * (1 - ambFade);
            for (int i = 0; i < 2; i++) near[i].volume = Prefs.Sfx * NearVolume * nearLevel[i];
        }
    }
}
