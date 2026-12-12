using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lingmu.Rules;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Lingmu.Game
{
    public class FileSaveStorage : ISaveStorage
    {
        readonly string dir;
        public FileSaveStorage(string dir) { this.dir = dir; Directory.CreateDirectory(dir); }
        string PathOf(string key) => Path.Combine(dir, key + ".txt");
        public string Get(string key) => File.Exists(PathOf(key)) ? File.ReadAllText(PathOf(key)) : null;
        public void Set(string key, string value)
        {
            var path = PathOf(key); var tmp = path + ".tmp";
            File.WriteAllText(tmp, value); if (File.Exists(path)) File.Delete(path); File.Move(tmp, path);
        }
        public void Remove(string key) { if (File.Exists(PathOf(key))) File.Delete(PathOf(key)); }
    }
    public class Spot { public string kind, verb, label, key; public Vector3 pos; public object data; }

    public abstract class Area : MonoBehaviour
    {
        public abstract string Id { get; }
        public abstract Vector3 ArrivePoint(GameState s);
        public virtual bool CanStand(Vector3 p) => true;
        public virtual Spot CurrentSpot(Vector3 p) => null;
        public virtual string Act(Spot s) => null;
        public virtual string Act(Spot s, out bool ok) { ok = true; return Act(s); }
        public virtual GameObject ViewOf(Spot s) => null;
        public GameObject keepView;
        public virtual void OnTick() { }
        public virtual void OnDayEnded() { }
        public virtual void OnBattleEnded(string wildId, string result) { }
        public virtual IEnumerable<Spot> MapSpots() => Array.Empty<Spot>();
        // 12-05 P14: what the ground under p is made of, for footsteps: the island's painted ground, and wood wherever one
        // can stand off it (piers, bridges) or indoors.
        Lingmu.World.IslandTerrain groundMap; bool groundLooked;
        public virtual string Ground(Vector3 p)
        {
            if (!groundLooked)
            {
                groundLooked = true;   // scenes overlap for a moment while travelling: only this area's own island counts
                foreach (var t in FindObjectsByType<Lingmu.World.IslandTerrain>(FindObjectsSortMode.None))
                    if (t.gameObject.scene == gameObject.scene) groundMap = t;
            }
            return (groundMap ? groundMap.GroundAt(p) : null) ?? "wood";
        }
        // 12-05 P14: how strongly the pond and the trees around p should be heard, each 0..1 (GameAudio's near layers).
        public const float WaterNear = 1.5f, WaterFar = 9f;   // 建议：离水 1.5 米内最响，9 米外听不到
        // 建议：4 米内的树才算，一棵树贴身就最响；家园上约 1/4 的地方听不到、1/10 最响（P14 测试里有分布）
        public const float LeavesFar = 4f, LeavesFull = 1f;
        public virtual (float water, float leaves) Nearby(Vector3 p)
        {
            Ground(p);   // finds this area's island
            float d = groundMap ? groundMap.WaterDistance(p) - .5f : float.MaxValue;
            float water = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(WaterNear, WaterFar, d));
            float leaves = 0;
            foreach (var c in Lingmu.World.Foliage.Crowns)
            {
                if (!c || !c.gameObject.activeInHierarchy || c.gameObject.scene != gameObject.scene) continue;
                var o = c.position - p; o.y = 0;
                float k = 1 - Mathf.Clamp01(o.magnitude / LeavesFar); leaves += k * k;
            }
            return (water, Mathf.Clamp01(leaves / LeavesFull));
        }
        public virtual Vector3? FindPlace(string place, Vector3 from)
        {
            int c = place.IndexOf(':');
            string kind = c < 0 ? place : place.Substring(0, c), key = c < 0 ? null : place.Substring(c + 1);
            Vector3? best = null; float bd = float.MaxValue;
            foreach (var s in MapSpots())
            {
                if (s.kind != kind || (key != null && s.key != key)) continue;
                float d = (s.pos - from).sqrMagnitude; if (d < bd) { bd = d; best = s.pos; }
            }
            return best;
        }
        protected GameSession Session => GameSession.I;
        protected GameState S => Session.S;
    }

    // The aperture is geometry (in canvas pixels), not an Animator, a camera post effect or a blocking coroutine.
    // No raycaster. Exactly one temporary persistent canvas, including during back-to-back GoTo calls.
    public class TravelIris : MaskableGraphic
    {
        static TravelIris live;
        string destination;
        bool reveal, door;
        float progress, armedAt;
        Vector2 focus;
        public static bool ArrivingThroughDoor(string scene) => live && live.door && live.destination == scene;
        public static void Cross(string scene, bool throughDoor, Transform hero)
        {
            if (!live)
            {
                var root = new GameObject("Travel aperture", typeof(RectTransform), typeof(Canvas));
                DontDestroyOnLoad(root);
                var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32760;
                var g = new GameObject("Iris", typeof(RectTransform), typeof(CanvasRenderer));
                g.transform.SetParent(root.transform, false);
                var rt = (RectTransform)g.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                live = g.AddComponent<TravelIris>(); live.raycastTarget = false; live.maskable = false;
            }
            live.focus = new Vector2(.5f, .49f);
            var cam = Camera.main;
            if (hero && cam)
            {
                var p = cam.WorldToViewportPoint(hero.position + Vector3.up * .64f);
                if (p.z > 0) live.focus = new Vector2(Mathf.Clamp(p.x, .22f, .78f), Mathf.Clamp(p.y, .22f, .78f));
            }
            live.destination = scene; live.door = throughDoor; live.reveal = false;
            live.progress = .22f; live.armedAt = Time.unscaledTime; live.SetVerticesDirty();
        }
        protected override void OnEnable() { base.OnEnable(); SceneManager.sceneLoaded += Loaded; }
        protected override void OnDisable() { SceneManager.sceneLoaded -= Loaded; base.OnDisable(); }
        void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single && scene.name != destination) return;
            reveal = true; progress = 0; armedAt = Time.unscaledTime; SetVerticesDirty();
        }
        void Update()
        {
            if (!reveal && Time.unscaledTime - armedAt > .6f) { reveal = true; armedAt = Time.unscaledTime; }
            float t = Time.unscaledTime - armedAt;
            progress = reveal ? Mathf.SmoothStep(0, 1, t / .28f) : Mathf.Lerp(.22f, 0, t / .075f);
            SetVerticesDirty();
            if (reveal && t >= .28f)
            {
                if (live == this) live = null;
                Destroy(transform.parent.gameObject);
            }
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect = rectTransform.rect;
            Vector2 centre = rect.min + Vector2.Scale(rect.size, focus);
            float far = rect.size.magnitude * 1.03f + 12, radius = progress * far;
            const int n = 80;
            for (int i = 0; i <= n; i++)
            {
                float a = i * 2 * Mathf.PI / n; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                vh.AddVert(centre + d * radius, new Color32(172, 134, 96, 0), Vector2.zero);
                vh.AddVert(centre + d * (radius + 3), new Color32(93, 76, 72, 220), Vector2.zero);
                vh.AddVert(centre + d * (radius + 8), new Color32(40, 38, 48, 255), Vector2.zero);
                vh.AddVert(centre + d * (far + 12), new Color32(34, 34, 44, 255), Vector2.zero);
                if (i == 0) continue;
                for (int j = 4 * (i - 1); j < 4 * (i - 1) + 3; j++)
                { vh.AddTriangle(j, j + 4, j + 1); vh.AddTriangle(j + 1, j + 4, j + 5); }
            }
        }
    }

    [DefaultExecutionOrder(-100)]
    public class GameSession : MonoBehaviour
    {
        public static GameSession I { get; private set; }
        public const float PxPerMeter = 48f, HeroHeight = 1.35f;
        public static readonly Dictionary<string, string> Scenes = new Dictionary<string, string> {
            {"home","HomeIsland"}, {"expedition","Expedition"}, {"town","Town"}, {"house","House"}
        };
        public Transform player; public Light sun; public float timeScale = 1; public bool indoor;
        public static string SaveDirOverride;
        static GameState shared; static SaveStore store; static string storeDir;
        public static SettlementReport PendingReport; public static string PendingToast;
        public GameState S { get; private set; }
        public Area Area { get; private set; }
        public readonly GameClock Clock = new GameClock();
        public event Action Changed, Hurt;
        public event Action<string> Toast;
        public event Action<SettlementReport> DayEnded;
        public event Action<BattleState> BattleStarted;
        public event Action<BattleSummary> BattleFinished;
        public event Action<string, Vector3, int> ItemGained;
        public void HurtFlash() => Hurt?.Invoke();
        // docs/28 #3: what an action gathers drops into the world when the tool lands, not when the button is pressed,
        // so gains reported while Act runs are held and released by Land().
        readonly List<(string id, Vector3 at, int n)> heldGains = new List<(string, Vector3, int)>();
        public void Gained(string itemId, Vector3 at, int count = 1)
        {
            if (actingSpot != null) heldGains.Add((itemId, at, count));
            else ItemGained?.Invoke(itemId, at, count);
        }
        public string LoadProblem { get; private set; }
        public BattleState Battle { get; private set; }
        internal string EndingReward { get; private set; }
        string battleWild;
        SaveStore battleStore;
        string BattleSaveLock => "battle:" + GetInstanceID();
        bool resultOpen;
        internal bool BattleResultOpen => resultOpen;
        Color sunColor, ambient, equator, groundAmb, fogColor;
        float sunIntensity, skyExposure; Material sky;
        // 12-12 (QT, precision round): Keep the shadow lift local to this outdoor scene.
        UnityEngine.Rendering.Universal.LiftGammaGain outdoorLift;
        World.OutdoorWeather outdoor;
        // 12-12 (QS, review round 10): Track the actual fire emitters, including fuel-controlled expedition hearths.
        static readonly int FireLight = Shader.PropertyToID("_LingmuFireLight");
        readonly List<(World.FxEmitter fx, Light light)> hearths = new List<(World.FxEmitter, Light)>();
        int hearthCount;
        Vector4 fireLight;
        float wetness, targetWetness;
        int ticksSinceSave, framesHere;
        bool leaving;
        Spot actingSpot;
        static string Dir => SaveDirOverride ?? Path.Combine(Application.persistentDataPath, "save");
        public static SaveStore Store
        {
            get
            {
                if (store == null || storeDir != Dir) { store = new SaveStore(new FileSaveStorage(Dir)); storeDir = Dir; shared = null; }
                return store;
            }
        }
        public static bool HasSave => Store.Load(() => null).source != "new";
        public static void UseState(GameState s) { var _ = Store; shared = s; }
        public static void ForgetState() => shared = null;
        void OnDestroy()
        {
            ReleaseBattleSaveLock();
            CloseBattleResult();
            if (I == this)
            {
                Shader.SetGlobalFloat("_LingmuWetness", 0);
                Shader.SetGlobalFloat("_LingmuLamplight", 0);
                // 12-12 (QS, review round 10): A local hearth must not light the next scene.
                Shader.SetGlobalVector(FireLight, Vector4.zero);
                Player.PlayerMover.SpeedMultiplier = 1f; I = null;
            }
            if (sky) Destroy(sky);
        }

        void Awake()
        {
            I = this; Area = FindAnyObjectByType<Area>(); var st = Store;
            if (shared == null)
            {
                var loaded = st.Load(() => SaveRules.NewGameState(starter: "fox")); shared = loaded.state; LoadProblem = loaded.problem;
            }
            S = shared;
            if (Area != null && S.player.area != Area.Id)
            {
                if (Area.Id == "expedition" && S.expedition == null) S.expedition = new ExpeditionState { seed = Travel.NewIslandSeed(S) };
                S.player.area = Area.Id; S.player.x = S.player.y = null;
            }
            if (sun) { sunColor = sun.color; sunIntensity = sun.intensity; }
            if (sun && !indoor) World.CloudShadows.Attach(sun);
            Shader.SetGlobalFloat("_LingmuWetness", 0);
            Shader.SetGlobalFloat("_LingmuLamplight", 0);
            // 12-12 (QS, review round 10): Reset even when the previous session unloads after this one.
            Shader.SetGlobalVector(FireLight, Vector4.zero);
            // 12-12 (QT, precision round): Use the existing grading LUT, preserving paper tone, skin colours and overlay UI. 建议
            if (!indoor)
            {
                outdoor = gameObject.AddComponent<World.OutdoorWeather>();
                var grade = gameObject.AddComponent<UnityEngine.Rendering.Volume>();
                grade.isGlobal = true; grade.priority = 1;
                outdoorLift = grade.profile.Add<UnityEngine.Rendering.Universal.LiftGammaGain>();
                grade.profile.Add<UnityEngine.Rendering.Universal.ColorAdjustments>().saturation.Override(-2f);
            }
            ambient = RenderSettings.ambientSkyColor; equator = RenderSettings.ambientEquatorColor;
            groundAmb = RenderSettings.ambientGroundColor; fogColor = RenderSettings.fogColor;
            if (RenderSettings.skybox)
            {
                sky = new Material(RenderSettings.skybox); RenderSettings.skybox = sky;
                skyExposure = sky.HasProperty("_Exposure") ? sky.GetFloat("_Exposure") : 1;
            }
            SwapHero();
        }
        void SwapHero()
        {
            if (!player) return;
            var m = player.GetComponent<Player.PlayerMover>(); var e = World.ModelLibrary.Get ? World.ModelLibrary.Get.Find("hero") : null;
            if (!m || !m.model || e == null || !e.model) return;
            var old = m.model; var g = World.ModelLibrary.Place("hero", player, player.position, HeroHeight, true, 0);
            g.transform.localPosition = new Vector3(0, g.transform.localPosition.y, 0); m.model = g.transform;
            m.walkRef = .49f; m.runRef = 1.28f; m.speed = 2.4f; m.maxPlayback = 1.35f; Destroy(old.gameObject);
        }

        // Never put the hero where its feet can't stand (11-28: an arrival point over the void froze the hero for good):
        // the nearest standable spot, searched outward in rings up to 4 m.
        Vector3 Standable(Vector3 at)
        {
            if (Area == null || Area.CanStand(at)) return at;
            for (float r = .25f; r <= 4f; r += .25f)
                for (int i = 0, n = Mathf.CeilToInt(r * 16); i < n; i++)
                {
                    float a = i * Mathf.PI * 2 / n; var p = at + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                    if (Area.CanStand(p)) return p;
                }
            return at;
        }

        void Start()
        {
            if (player && Area != null)
            {
                var at = Standable(Area.ArrivePoint(S));
                if (S.player.x != null && S.player.y != null)
                {
                    var saved = new Vector3((float)S.player.x.Value / PxPerMeter, at.y, -(float)S.player.y.Value / PxPerMeter);
                    if (Area is ExpeditionArea ex ? ex.CanRestoreAt(saved) : Area.CanStand(saved)) at = saved;
                }
                player.position = new Vector3(at.x, player.position.y, at.z); S.flags.arriveAt = null;
                (GetComponent<LeadPetFollower>() ?? gameObject.AddComponent<LeadPetFollower>()).Init(this);
                if (Area.Id is "home" or "town" or "house") StartCoroutine(InstallDoors());
            }
            if (LoadProblem != null) Say("存档出了点小问题，已用备份或新存档继续");
            if (PendingToast != null) { Say(PendingToast); PendingToast = null; }
            ApplyLight(); World.Foliage.ApplyScene();
            if (player && !indoor)
            {
                var fx = new GameObject("motes").AddComponent<World.FxEmitter>(); fx.kind = "motes"; fx.transform.SetParent(player, false);
            }
            AfterAction();
        }

        bool IsDoor(Spot s)
        {
            if (s == null || Area == null) return false;
            if (s.kind == "door" || s.verb is "进屋" or "出屋" or "出门") return true;
            if (Area.Id == "house") return s.kind is "exit" or "home" or "leave" or "back";
            return Area.Id == "town" && (s.kind is "building" or "shop" or "store" or "inn" or "clinic" or "smith" or "guild" or "library");
        }
        World.DoorProp DoorAt(Vector3 p) => World.DoorProp.At(Area.transform, p, Area.Id == "house" ? Vector3.forward : Vector3.back);
        System.Collections.IEnumerator InstallDoors()
        {
            // Other Areas can populate MapSpots in Start. This coroutine only installs scenery; it NEVER loads a scene.
            bool arrive = TravelIris.ArrivingThroughDoor(gameObject.scene.name);
            yield return null;
            if (!Area || leaving) yield break;
            Spot closest = null; float bd = float.MaxValue;
            foreach (var s in Area.MapSpots())
            {
                if (!IsDoor(s)) continue;
                DoorAt(s.pos);
                float d = (s.pos - player.position).sqrMagnitude;
                if (d < bd) { closest = s; bd = d; }
            }
            if (arrive)
            {
                var spot = closest ?? Area.CurrentSpot(player.position);
                if (IsDoor(spot)) DoorAt(spot.pos).SwingOpen();
                else if (Area.Id == "house") DoorAt(Area.ArrivePoint(S)).SwingOpen();
            }
        }

        void Update()
        {
            if (leaving) return;
            float dt = ++framesHere <= 10 || Time.timeSinceLevelLoad < .5f ? 0 : Time.deltaTime;
            foreach (var e in Clock.Advance(S, dt * 1000 * timeScale))
            {
                if (e.type == "tick") OnTick();
                else if (e.type == "phase") OnPhase(e.to);
                else if (e.type == "bedtime") { Say("太晚了……你困得睡着了"); EndDay(true); }
                else if (e.type == "dawn") { Say("天亮了，你一夜没睡"); EndDay(false); }
                if (leaving) break;
            }
            // docs/28 #8: the light follows the clock minute by minute (it used to step every 10-minute tick)
            if (!leaving && S.clock != litClock) ApplyLight();
            if (!leaving && wetness != targetWetness)
            {
                wetness = Mathf.MoveTowards(wetness, targetWetness, Time.deltaTime * (targetWetness > 0 ? .55f : .35f));
                Shader.SetGlobalFloat("_LingmuWetness", wetness);
                OutdoorLight();
            }
            // 12-12 (QS, review round 10): Moving between fires also changes the nearest wash while the clock is paused.
            if (!leaving && !indoor && player) UpdateFireLight();
        }

        // 12-12 (QS, review round 10): Match FxEmitter.UpdateFire's switch. Cache on placement, share one soft 2 m light centred in the flame. 建议
        void UpdateFireLight()
        {
            int count = Area is HomeArea ? 1 : Area is ExpeditionArea ? (S.expedition?.fires?.Count ?? 0) : 0;
            if (hearthCount != count)
            {
                hearthCount = count; hearths.Clear();
                foreach (var fx in FindObjectsByType<World.FxEmitter>(FindObjectsSortMode.None))
                    if (fx.gameObject.scene == gameObject.scene && fx.kind == "fire" && fx.transform.parent)
                        hearths.Add((fx, fx.transform.parent.GetComponentInChildren<Light>(true)));
            }
            var next = Vector4.zero;
            float nearest = float.PositiveInfinity;
            foreach (var (fx, lamp) in hearths)
            {
                if (!fx || !fx.isActiveAndEnabled || !(lamp ? lamp.enabled : fx.addLight)) continue;
                var p = fx.transform.position + Vector3.up * fx.size;
                float d = (player.position - p).sqrMagnitude;
                if (d >= nearest) continue;
                nearest = d;
                next = new Vector4(p.x, p.y, p.z, .25f);
            }
            if (next == fireLight) return;
            fireLight = next; Shader.SetGlobalVector(FireLight, next);
        }
        int litClock = -1;
        ParticleSystem rain;
        void OnPhase(string to)
        {
            ApplyLight();
            if (S.player.area == "expedition" && (to is "dusk" or "night")) return; // shown beside the clock
            Say(to switch {
                "dusk" => "天色暗下来了", "night" => "夜深了，早点去睡吧", "day" => "天亮了", _ => null
            });
        }
        void OnTick()
        {
            foreach (var ev in Survival.Tick(S.player, S.player.area))
            {
                Say(ev switch { "hungry" => "肚子有点饿了，记得吃东西", "empty" => "饿坏了！再不吃东西就要掉生命啦",
                    "floor" => "快去吃点东西！再饿下去就走不动了", _ => null });
                if (ev == "faint") { Faint(); return; }
            }
            Area?.OnTick(); ApplyLight(); AfterAction(); if (++ticksSinceSave >= 6) Save();
        }
        public void ApplyLight()
        {
            // 12-05 (polish): this runs on arrival and on each clock change, including travel time.
            Player.PlayerMover.SpeedMultiplier = Cottage.DreamMultiplier(S);
            litClock = S.clock;
            if (!indoor)
            {
                bool raining = (Area is HomeArea || Area is ExpeditionArea) && Weather.Of(S, S.day) == "rain";
                targetWetness = raining ? 1 : 0;
                // 12-12 (QT, precision round): Halve rain only on first creation. Clock ticks and dry spells reuse the same emitter. 建议
                bool hadRain = rain;
                IslandRain.Show(ref rain, raining);
                if (!hadRain && rain && World.DeviceTier.ReduceParticles)
                {
                    var main = rain.main; main.maxParticles /= 2;
                    var emission = rain.emission; emission.rateOverTimeMultiplier *= .5f;
                }
                if (rain && outdoor) outdoor.BindSplashes(rain);
                OutdoorLight();
                return;
            }
            var (rgb, dark) = GameTime.TintAt(S.clock);
            var tint = new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
            float d = (float)dark;
            if (d > 0) { tint = Color.Lerp(tint, new Color(1, .89f, .73f), .65f); d *= .4f; }
            float k = Mathf.Clamp01(d * 1.35f);
            if (sun) { sun.color = sunColor * tint; sun.intensity = sunIntensity * Mathf.Lerp(1, .12f, k); }
            var amb = Color.Lerp(tint, Color.white, .2f) * Mathf.Lerp(1, .38f, k);
            RenderSettings.ambientSkyColor = ambient * amb; RenderSettings.ambientEquatorColor = equator * amb;
            RenderSettings.ambientGroundColor = groundAmb * amb;
            RenderSettings.fogColor = Color.Lerp(fogColor * tint, new Color(.16f, .19f, .32f), k * .85f);
            if (sky)
            {
                if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", skyExposure * Mathf.Lerp(1, .2f, k));
                if (sky.HasProperty("_SkyTint")) sky.SetColor("_SkyTint", Color.Lerp(new Color(.55f, .72f, .95f), new Color(.2f, .25f, .5f), k));
                if (sky.HasProperty("_Tint"))
                {
                    var grey = new Color(.5f, .5f, .5f);
                    sky.SetColor("_Tint", Color.Lerp(Color.Lerp(grey, grey * tint, .7f), new Color(.22f, .26f, .45f), k));
                }
            }
        }

        // 建议 · 晴 / 暮 / 夜。颜色为 sRGB；俯角、方位为 Unity 方向光的 X/Y 欧拉角。
        static readonly (int zenith, int horizon, int skyFill, int sideFill, int bounce, int sun,
            float intensity, float pitch, float yaw, float lamps)[] OutdoorKeys = {
            // 12-07 (QI, GPT + Antigravity round 5): the day sun stood behind the default camera's right shoulder (-32), so cast
            // shadows hid behind their objects and the scene read flat. From ESE (-62) shadows run visibly left across the
            // turf; house fronts keep most light (half-Lambert). Dawn now swings through the east, as a sunrise should. 建议
            // 12-12 (QT, precision round): Keep shadows cool but the ground bounce nearly neutral through the dawn blend. 建议
            (0x468aca, 0xc9e1ec, 0xbacfe7, 0xa8b1bd, 0x797679, 0xfff3df, 1.65f, 49, -62, 0),
            // 12-12 (QT, precision round): Rake the sun across the far side of both dock views. Fill the near side with lavender. 建议
            (0x706f9d, 0xedba98, 0xb1abcc, 0x9d92b3, 0x756778, 0xffbf80, 1.25f, 21, -174, .36f),
            // 12-06 (质感大修 2, 星布谷地: 夜晚不压暗): night lifted about a third, kept blue so lamps and fires still glow warm
            // 12-08 (QP, Antigravity round 8 #4: "at 22:00 the moss stones turn a harsh saturated cobalt"): the night fills keep
            // their value but lose about a quarter of their blue saturation (grey indigo) 建议
            // 12-12 (QS, review round 10): Lift linear night fill about 15% toward soft violet without raising chroma or changing the moon. 建议
            // 12-12 (QT, precision round): Shift just sky and fog to indigo. Retain the D4 fills, moon and lamp timing. 建议
            (0x343865, 0x656998, 0x8085ae, 0x646b8b, 0x464963, 0xb6cbf6,  .30f, 37, 136, 1)
        };
        static Color Rgb(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        void OutdoorLight()
        {
            float hour = Mathf.Repeat(S.clock, 1440) / 60f;
            int from, to; float t;
            if (hour < 7)         { from = 2; to = 0; t = Mathf.InverseLerp(4.5f, 7, hour); }
            else if (hour < 18 + 2f / 3)
                                  { from = 0; to = 1; t = Mathf.InverseLerp(16, 18 + 2f / 3, hour); }
            else                  { from = 1; to = 2; t = Mathf.InverseLerp(18 + 2f / 3, 21, hour); }
            t = Mathf.SmoothStep(0, 1, t);
            // 12-12 (QT, precision round): Raise cool shadow detail through dusk and release it at dawn, independent of rain lamps. 建议
            float night = from == 2 ? 1 - t : to == 2 ? t : 0;
            // 12-12 (QT review): the lift volume exists only outdoors; guard it in case a wetness fade reaches an indoor session.
            if (outdoorLift) outdoorLift.lift.Override(Vector4.Lerp(new Vector4(1, 1, 1, 0), new Vector4(.94f, .89f, 1, .01f), night));
            var a = OutdoorKeys[from]; var b = OutdoorKeys[to];
            Color Blend(int first, int last) => Color.Lerp(Rgb(first), Rgb(last), t);
            var zenith = Blend(a.zenith, b.zenith); var horizon = Blend(a.horizon, b.horizon);
            var rainSky = Color.Lerp(zenith, new Color(.44f, .52f, .59f), .46f);
            zenith = Color.Lerp(zenith, rainSky, wetness);
            horizon = Color.Lerp(horizon, Color.Lerp(zenith, horizon, .4f), wetness * .72f);
            float fill = 1 - .12f * wetness;
            // 12-12 (QT, precision round): Share the rain-adjusted upper fill with the visible low sky.
            var skyFill = Blend(a.skyFill, b.skyFill) * fill;
            RenderSettings.ambientSkyColor = skyFill;
            RenderSettings.ambientEquatorColor = Blend(a.sideFill, b.sideFill) * fill;
            RenderSettings.ambientGroundColor = Blend(a.bounce, b.bounce) * fill;
            RenderSettings.fogColor = horizon;
            if (sun)
            {
                // 12-05 (R6): rain dims the light by about a quarter and cools it. Through the colour, not the intensity:
                // the gouache ground and toon shading normalise the sun's strength away and only read its colour.
                sun.color = Blend(a.sun, b.sun) * Color.Lerp(Color.white, new Color(.70f, .76f, .86f), wetness);   // 建议
                sun.intensity = Mathf.Lerp(a.intensity, b.intensity, t);
                sun.transform.rotation = Quaternion.Euler(Mathf.Lerp(a.pitch, b.pitch, t), Mathf.LerpAngle(a.yaw, b.yaw, t), 0);
            }
            // Backdrop owns a second sky instance after Start. Write the one the camera actually draws.
            var visibleSky = RenderSettings.skybox;
            if (visibleSky && visibleSky.HasProperty("_Zenith"))
            {
                visibleSky.SetColor("_Zenith", zenith);
                // 12-12 (QT, precision round): Tie the low gradient to the trilight and fade the warm band before moonlight. 建议
                visibleSky.SetColor("_MidSky", Color.Lerp(Color.Lerp(zenith, horizon, .46f), skyFill, .2f));
                visibleSky.SetColor("_Horizon", horizon); visibleSky.SetColor("_Below", horizon);
                visibleSky.SetColor("_Warm", Color.Lerp(horizon, Blend(a.sun, b.sun), .23f * (1 - night) * (1 - wetness)));
            }
            else if (visibleSky && visibleSky.HasProperty("_SkyTint"))
            {
                visibleSky.SetColor("_SkyTint", zenith); visibleSky.SetColor("_GroundColor", horizon);
                visibleSky.SetFloat("_Exposure", Mathf.Lerp(1.1f, .36f, Mathf.Lerp(a.lamps, b.lamps, t)));
            }
            float lamps = Mathf.Lerp(a.lamps, b.lamps, t);
            // Keep a low amber light in wet daylight without pushing the tree crowns into their night palette.
            Shader.SetGlobalFloat("_LingmuLamplight", Mathf.Lerp(lamps, 1, .34f * wetness));
            Lingmu.World.StoneKit.LightFoam();   // 12-12 (QQ): the pond crystals' contact foam follows the light
            // 12-12 (QS, review round 10): Crowns take only .07 of SH. Lift their separate night palette from .43 to .4585, keeping the real lamp clock intact. 建议
            // 12-12 (QT, precision round): Reuse the same night weight, preserving D4's independent leaf lift.
            if (outdoor) outdoor.SetLight(wetness, lamps - .05f * night);
        }

        public void AfterAction()
        {
            var goal = Guide.Check(S); if (goal != null) Say("完成目标：" + goal.text.Split('，', '：')[0]);
            var tip = Guide.NextTip(S); if (tip != null && tip != Guide.FogTip) Say(tip);
            var d = Daily.Check(S); foreach (var t in d.done) Say($"每日任务完成：{t.text}（四叶草 +{Daily.TaskReward}）");
            // 12-12 (QT, F5 wiring): one small celebration at the hero when a goal or daily task completes (once per action)
            if (player && (goal != null || d.done.Count > 0)) World.GameplayFx.Celebrate(player.position);
            if (d.bonus) Say($"今天的任务全部完成！四叶草 +{d.bonusClover}，还有一包{GameData.Item(d.bonusSeed).name}" + (d.seedStored ? "（背包已满，已送到家园仓库）" : ""));
            Changed?.Invoke();
        }
        static void Sfx(string name) => Lingmu.UI.GameAudio.Play(name);
        public void Say(string text) { if (!string.IsNullOrEmpty(text)) Toast?.Invoke(text); }
        public void Save() => TrySave();
        internal bool TrySave()
        {
            ticksSinceSave = 0;
            if (player && !leaving) { S.player.x = Math.Round(player.position.x * PxPerMeter); S.player.y = Math.Round(-player.position.z * PxPerMeter); }
            if (Store.Save(S)) return true;
            Debug.LogWarning("[Lingmu] save failed: " + Store.lastError);
            return false;
        }
        void OnApplicationPause(bool paused) { if (paused && Battle == null) Save(); }
        void OnApplicationQuit() { if (Battle == null && !leaving) Save(); }
        public void PauseFor(string reason) => Clock.Pause(reason);
        public void ResumeFor(string reason) => Clock.Resume(reason);
        FishingLine fishing;
        public Spot CurrentSpot() => player && Area != null && Battle == null ? fishing?.Prompt ?? Area.CurrentSpot(player.position) : null;

        // 11-29 (docs/28, Luma Island comparison): the axe, pick and hoe used to land 1.1–1.2 s after the press, with the
        // reward showing before the hit. Each work clip now starts 0.40 s before its strike (strike at 1.45 / 1.6 / 2.55 s in
        // the clip, see PlayerMover.PlayAction) so the tool lands at 0.40 s; the clip still ends where it did, so the follow-
        // through plays and the next swing can start sooner.
        internal static (string clip, float from, float hold, string tool, float impact, float reach) ActionClip(string verb) => verb switch
        {
            "砍树" or "开路" => ("axe_chop", 1.05f, 1.05f, "tool_axe", .4f, 1),
            "敲石头" or "挖雾晶" => ("pick_strike", 1.2f, 1.3f, "tool_pickaxe", .4f, .95f),
            "摘浆果" or "割草" or "捡回" or "打开" or "收获" => ("pick_up", .2f, 1.8f, null, .8f, .6f),
            "播种" => ("dig", 1.4f, 1.6f, null, .5f, .55f), "开垦" => ("hoe_dig", 2.15f, .9f, "tool_hoe", .4f, .9f),
            "浇水" => ("water", 0, 1.6f, "tool_can", .6f, .75f), "聊天" => ("greet_01", 1, 1.7f, null, 0, 0),
            "摸摸" or "喂食" => ("pick_up", .43f, 1.15f, null, .32f, 0), _ => (null, 0, 0, null, 0, 0)
        };
        System.Collections.IEnumerator After(float seconds, Action a) { yield return new WaitForSeconds(seconds); a(); }
        public bool HeroAction(string clip, float from, float hold, string then = null, float thenFrom = 0, float thenHold = 0, string tool = null)
        {
            var m = player ? player.GetComponent<Player.PlayerMover>() : null;
            return m && m.PlayAction(clip, from, hold, then, thenFrom, thenHold, tool);
        }

        public string Act(Spot s)
        {
            if (s == null || Area == null || leaving) return null;
            if (s.kind == "fish" && player) { (fishing ??= new FishingLine(this)).Press(s); return null; }
            var area = Area;
            var view = area.ViewOf(s);
            string kind = World.Impact.KindOf(s.verb);
            area.keepView = kind != null ? view : null;
            string panel;
            bool ok;
            actingSpot = s; heldGains.Clear();
            try { panel = area.Act(s, out ok); }
            finally { area.keepView = null; actingSpot = null; }
            var gains = heldGains.ToArray(); heldGains.Clear();
            // Audit #12: the rule owns the outcome. A failed action must not equip a tool or schedule a hit.
            if (leaving) return panel;
            if (!ok)
            {
                if (s.kind != "companion") AfterAction();
                return panel;
            }
            if (area.Id == "town" && IsDoor(s)) DoorAt(s.pos).SwingOpen();

            var (clip, from, hold, tool, impact, reach) = ActionClip(s.verb);
            var m = player ? player.GetComponent<Player.PlayerMover>() : null;
            bool acted = false;
            if (m && clip != null)
            {
                if (s.pos != Vector3.zero)
                {
                    m.FaceTowards(s.pos, immediate: s.kind == "npc");
                    var away = Vector3.ProjectOnPlane(player.position - s.pos, Vector3.up);
                    // Audit #11: the next farm prompt is selected by the hero's foot tile.
                    if (s.kind == "plot") reach = Mathf.Min(reach, World.HomeIslandLayout.TileSize * .45f);
                    if (reach > 0 && away.sqrMagnitude > .01f) m.StepTo(s.pos + away.normalized * reach);
                }
                acted = m.PlayAction(clip, from, hold, tool: tool);
            }
            bool gone = view && area.ViewOf(s) != view;
            if (s.kind == "plot" && s.verb == "收获")
            {
                view = World.Impact.HarvestSprig(s.pos); gone = true;
            }
            // ChestProp owns its release-beat sound. Care rules own happy/eat/levelup.
            bool verbSound = s.kind != "chest" && s.kind != "companion";
            // docs/28 #7: a soft swish on the downswing, just before the tool lands
            if (acted && tool != null && tool != "tool_can" && impact > .15f)
                StartCoroutine(After(impact - .14f, () => Lingmu.UI.GameAudio.Play("swish", .4f, .08f)));
            void Land()
            {
                foreach (var (id, at, n) in gains) ItemGained?.Invoke(id, at, n);
                if (verbSound) Lingmu.UI.GameAudio.Verb(s.verb);
                if (kind == null) return;
                if (acted && m && (kind is "wood" or "stone" or "crystal" or "dirt")) m.HitStop(kind == "dirt" ? .04f : .065f);
                Vector3? spout = null;
                if (kind == "water" && m && m.HeldTool == "tool_can" && m.TryWorkingTip(out var tip)) spout = tip;
                // 12-12 (QT, F5 wiring): grass is cut (blades and a sweep); berries and crops pop with a harvest ring
                if (kind == "leaf")
                {
                    if (s.verb == "割草") World.GameplayFx.Cut(s.pos + Vector3.up * .12f, player ? s.pos - player.position : Vector3.forward);
                    else World.GameplayFx.Harvest(s.pos);
                }
                World.Impact.Hit(view, s.pos, kind, gone, player ? player.position : s.pos, spout);
            }
            if (acted && impact > 0 && (verbSound || kind != null)) StartCoroutine(After(impact, Land));
            else Land();
            if (s.kind != "companion") AfterAction();
            return panel;
        }

        public void EndDay(bool slept) => EndDay(slept, cottageBed: false);
        internal void EndDay(bool slept, bool cottageBed)
        {
            var report = Settlement.Run(S, slept);
            // 12-05 (WP-3C): rain waters the new day's crops after the shared overnight steps.
            Weather.AfterSettlement(S, report);
            Fishing.NewDay(S);
            Clock.Pause("report"); Area?.OnDayEnded();
            if (slept && cottageBed && Area is HouseArea)
            {
                var cosy = Comfort.AfterSleep(S); if (cosy != null) report.lines.Add(cosy);
            }
            Player.PlayerMover.SpeedMultiplier = Cottage.DreamMultiplier(S);
            if (Area is HouseArea room) room.RefreshGift();
            // Audit #09: place the hero before saving so background saves and dismissing the diary agree.
            if (player && Area != null) { var at = Standable(Area.ArrivePoint(S)); player.position = new Vector3(at.x, player.position.y, at.z); }
            Save(); AfterAction(); DayEnded?.Invoke(report);
        }
        public void StartNewDay()
        {
            Clock.Restart(); Clock.Resume("report"); ApplyLight(); Changed?.Invoke();
        }
        public void Faint()
        {
            if (leaving) return;
            var r = Travel.Faint(S, player ? player.position.x * PxPerMeter : 0, player ? -player.position.z * PxPerMeter : 0);
            PendingReport = r.report;
            PendingToast = r.isProtected ? "你晕倒了……新手保护期，东西都还在身上" : r.dropped.Count > 0 ?
                $"你晕倒了……{r.dropped.Count} 样东西掉在岛上，回去还能捡" : "你晕倒了……";
            ReleaseBattleSaveLock(); Store.Save(S); LoadArea("home");
        }
        public void ReturnToTitle()
        {
            if (leaving) return;
            Save(); // audit #06: record the current position before marking this session as leaving.
            LeaveScene("Title");
        }
        public void LoadArea(string area) => LeaveScene(Scenes[area]);
        void LeaveScene(string scene)
        {
            leaving = true; Clock.Pause("travel"); SceneManager.LoadScene(scene);
        }
        public void GoTo(string where, string mode = "new")
        {
            if (leaving) return;
            string origin = S.player.area;
            // Audit #08: a failed destination save must leave the current scene and its live state together.
            var next = S.Clone();
            SettlementReport report = null;
            Res r = where switch
            {
                "expedition" => Travel.Depart(next, mode), "home" when origin == "expedition" => Travel.ReturnHome(next, out report),
                "home" when origin == "town" => Travel.LeaveTown(next), "home" when origin == "house" => Travel.LeaveHouse(next),
                "town" => Travel.GoTown(next), "house" => Travel.EnterHouse(next), _ => Res.No("where")
            };
            if (!r.ok) { Say("现在去不了"); return; }
            if (where == "expedition")
            {
                next.expedition.chartedTrip = next.flags.trips;
                next.expedition.chartedCells = null; // the arrival scene knows the grid size, including on a return visit
            }
            if (!Store.Save(next)) { Say("存档失败，仍在原地"); return; }
            S = shared = next;
            PendingReport = report;
            bool door = origin == "house" || where == "house";
            if (door || origin == "town" || where == "town")
            {
                if (door && Area && player)
                {
                    var spot = actingSpot;
                    if (!IsDoor(spot)) spot = Area.MapSpots().Where(IsDoor).OrderBy(s => (s.pos - player.position).sqrMagnitude).FirstOrDefault();
                    if (!IsDoor(spot)) spot = Area.CurrentSpot(player.position);
                    if (IsDoor(spot)) DoorAt(spot.pos).SwingOpen();
                    else if (Area.Id == "house") DoorAt(Area.ArrivePoint(S)).SwingOpen();
                }
                Sfx("pick"); TravelIris.Cross(Scenes[where], door, player);
            }
            LoadArea(where); // same call stack, including when timeScale == 0
        }

        public bool StartBattle(List<PetInstance> enemies, string wildId, bool ambush)
        {
            if (leaving || Battle != null || resultOpen) return false;
            var party = S.party.Select(S.Pet).Where(p => p != null).ToList();
            if (!Rules.Battle.CanStart(party)) { Say("伙伴们累了，回家休息吧"); return false; }
            // Audit #07: a suspended battle must reload the exploration progress immediately before the encounter.
            if (!TrySave()) { Say("存档失败，暂时无法开始对战"); return false; }
            foreach (var e in enemies) Growth.DexSee(S, e.species);
            Battle = Rules.Battle.Create(party, enemies, S.inventory, null, ambush); battleWild = wildId;
            battleStore = Store; battleStore.Block(BattleSaveLock);
            Clock.Pause("battle"); PlayerMoverEnabled(false); BattleStarted?.Invoke(Battle); return true;
        }
        public bool StartBossBattle()
        {
            if (!(Area is TownArea) || !Lighthouse.CanStart(S)) return false;
            int level = S.party.Select(S.Pet).Where(p => p != null).Select(p => p.level).DefaultIfEmpty().Max();
            // 12-05 (WP-3B): a null island id keeps the town guardian out of expedition collection records.
            return StartBattle(new List<PetInstance> { Gale.BossPet(level) }, null, false);
        }
        void ReleaseBattleSaveLock()
        {
            // audit #06: an unloading session may only release its own lock.
            battleStore?.Unblock(BattleSaveLock);
            battleStore = null;
        }
        public BattleSummary FinishBattle()
        {
            if (Battle == null) return null;
            bool boss = Gale.IsBossBattle(Battle);
            var summary = Rules.Battle.Finish(S, Battle, battleWild); Battle = null;
            // audit #02: commit now, but keep the island paused until the result card closes.
            resultOpen = true; Clock.Pause("battle-result");
            ReleaseBattleSaveLock(); Clock.Resume("battle");
            Area?.OnBattleEnded(battleWild, summary.result);
            EndingReward = null;
            if (boss && Lighthouse.Complete(S, summary.result, out bool stone))
            {
                summary.clover += Lighthouse.RewardClover;
                S.world.endingPhotoDay = S.day;
                EndingReward = stone ? $"{GameData.Item(Lighthouse.RewardItem).name} ×1" : $"背包已满，只领到四叶草 ×{Lighthouse.RewardClover}";
            }
            bool saved = TrySave();
            AfterAction(); BattleFinished?.Invoke(summary);
            if (EndingReward != null && Area is TownArea town) town.ShowEnding(saved);
            return summary;
        }
        public void CloseBattleResult()
        {
            if (!resultOpen) return;
            resultOpen = false; Clock.Resume("battle-result");
            if (I == this && !Clock.Paused) PlayerMoverEnabled(true);
        }
        void PlayerMoverEnabled(bool on)
        {
            var m = player ? player.GetComponent<Player.PlayerMover>() : null; if (m) m.enabled = on;
            Player.PlayerMover.Stick = Vector2.zero;
        }

        public bool Eat(string itemId)
        {
            var r = Survival.Eat(S, itemId); if (r.ok) Sfx("eat");
            if (r.ok && Battle == null && player && !player.GetComponent<Player.PlayerMover>().Acting) HeroAction("eat", 0, 1.2f);
            Say(r.ok ? $"吃了{GameData.Item(itemId).name}：饱食 +{r.hunger}" + (r.hp > 0 ? $"，生命 +{r.hp}" : "") :
                r.reason == "full" ? "已经吃饱了" : r.reason == "not-food" ? "这个不能吃" : "没有了");
            AfterAction(); return r.ok;
        }
        public void Use(string itemId)
        {
            var def = GameData.Item(itemId); if (def == null) return;
            if (def.food != null) { Eat(itemId); return; }
            switch (itemId)
            {
                case "item_torch":
                    if (!Inventory.RemoveItem(S.inventory, "item_torch", 1)) return;
                    Night.LightTorchNow(S); Say("点亮了火把：身边 2 格有光，能烧 3 小时"); break;
                case "item_campfire": if (Area is ExpeditionArea ex) ex.PlaceCampfireNear(); else Say("家园很安全，不需要营火"); break;
                case "item_fox_bell": Say("在伙伴面板选焰尾狐，到「养成」页点「学会化形」"); break;
                case "item_tent": Say("在点着的营火旁按「互动」，就能用帐篷睡觉"); break;
                default:
                    if (def.netMult != null) Say("靠近野生宠物按「扔网」，或者在对战中使用");
                    else if (def.book != null) Say("去伙伴的「技能」页就能学啦");
                    else if (House.IsFurniture(itemId)) Say("进小屋后可以摆放家具"); else Say("这个不能直接使用");
                    break;
            }
            AfterAction();
        }
        public bool Craft(string recipeId)
        {
            var r = Crafting.Craft(S, recipeId); var name = GameData.Item(GameData.Recipe(recipeId).@out).name;
            if (r.ok) Sfx("craft");
            Say(r.ok ? $"做好了：{name}" : r.reason switch { "missing" => "材料不够", "full" => "背包满了", "station" => "要在家园的工作台做",
                "locked" => "还没学会这个做法", _ => "做不了" });
            AfterAction(); return r.ok;
        }
        public int CraftMany(string recipeId, int n)
        {
            var rec = GameData.Recipe(recipeId); int made = 0; string reason = null;
            for (int i = 0; i < n; i++) { var r = Crafting.Craft(S, recipeId); if (!r.ok) { reason = r.reason; break; } made++; }
            if (made > 0) Sfx("craft");
            Say(made > 0 ? $"做好了：{GameData.Item(rec.@out).name} ×{made * Math.Max(1, rec.n)}" + (made < n ? reason == "full" ? "（背包满了）" : "（材料不够了）" : "") :
                reason switch { "missing" => "材料不够", "full" => "背包满了", "station" => "要在家园的工作台做", "locked" => "还没学会这个做法", _ => "做不了" });
            AfterAction(); return made;
        }
        public bool BuySeed(string cropId, int n = 1)
        {
            var r = Farm.BuySeed(S, cropId, n); if (r.ok) Sfx("coin");
            Say(r.ok ? $"买了 {n} 包{GameData.Item(GameData.Crops[cropId].seed).name}（四叶草 −{r.cost}）" : r.reason == "clover" ? "四叶草不够" : "背包满了");
            AfterAction(); return r.ok;
        }
        public bool Buy(string itemId, int n = 1)
        {
            var r = Town.Buy(S, itemId, n); if (r.ok) Sfx("coin");
            Say(r.ok ? $"买了{GameData.Item(itemId).name} ×{n}（四叶草 −{r.cost}）" : r.reason == "clover" ? "四叶草不够" : r.reason == "full" ? "背包满了" : "今天没有卖这个");
            AfterAction(); return r.ok;
        }
        public bool Ship(string itemId, int n = 1)
        {
            var r = Farm.Ship(S, itemId, n); if (r.ok) Sfx("coin");
            Say(r.ok ? $"放进出货箱：{GameData.Item(itemId).name} ×{n}（明早 +{Farm.PriceOf(itemId) * n}）" : "这个不能出货");
            AfterAction(); return r.ok;
        }
        public bool Unship(string itemId) { var r = Farm.Unship(S, itemId); if (!r.ok) Say("背包满了"); AfterAction(); return r.ok; }
        public void DepositAll()
        {
            int n = Explore.DepositAll(S, id => (GameData.Item(id)?.tool ?? false) || GameData.Item(id)?.food != null);
            Say(n > 0 ? $"存进仓库 {n} 格（工具和食物留在身上）" : "没有要存的东西"); AfterAction();
        }
        public void Deposit(string itemId) { var r = Explore.Deposit(S, itemId); if (r.ok) Sfx("pick"); AfterAction(); }
        public void Withdraw(string itemId)
        {
            var r = Explore.Withdraw(S, itemId, Crafting.BagSlots(S)); if (r.ok) Sfx("pick"); else if (r.reason == "full") Say("背包满了");
            AfterAction();
        }
        public void WithdrawAll()
        {
            var (took, left) = Explore.WithdrawAll(S, Crafting.BagSlots(S));
            Say(took > 0 ? $"取回 {took} 格" + (left > 0 ? $"，还有 {left} 格放不下" : "") : "仓库是空的，或者背包满了"); AfterAction();
        }

        public bool Feed(string uid, string food)
        {
            var r = PetCare.Feed(S, uid, food);
            if (r.ok) { Sfx(r.ups > 0 ? "levelup" : "eat"); HomePetRoamer.Celebrate(uid); }
            Say(r.ok ? (r.favourite ? $"最爱吃的！好感 +{r.gain}" : $"好感 +{r.gain}") + $"，经验 +{r.exp}" + (r.ups > 0 ? $"，升到 Lv.{S.Pet(uid).level}！" : "") :
                r.reason switch { "fed" => "今天已经喂过了", "not-food" => "这个不能喂", _ => "没有了" });
            AfterAction(); return r.ok;
        }
        public bool PetPet(string uid)
        {
            var r = PetCare.PetPet(S, uid);
            if (r.ok) { Sfx("happy"); HomePetRoamer.Celebrate(uid); }
            Say(r.ok ? $"摸摸～好感 +{r.gain}" : "今天已经摸过了"); AfterAction(); return r.ok;
        }
        public void JoinParty(string uid)
        {
            var r = Party.Join(S, uid); Say(r.ok ? "加入了队伍" : r.reason switch { "full" => "队伍最多 3 只", "away" => "出门在外，换不了伙伴", _ => "加入不了" }); AfterAction();
        }
        public void LeaveParty(string uid)
        {
            var r = Party.Leave(S, uid);
            Say(r.ok ? "回家休息了" + (r.moved?.Count > 0 ? $"（背包变小，{r.moved.Count} 格放进了仓库）" : "") :
                r.reason switch { "last" => "队伍里至少留 1 只", "away" => "出门在外，换不了伙伴", _ => "做不到" }); AfterAction();
        }
        public void SetLead(string uid) { Party.SetLead(S, uid); AfterAction(); }
        public void SetJob(string uid, bool on)
        {
            var r = PetCare.SetJob(S, uid, on); if (!r.ok) Say(r.reason == "party" ? "队伍里的伙伴不能打工" : "要在家园才能安排打工"); AfterAction();
        }
        public void LearnSkill(string uid, string bookId, int slot)
        {
            var p = S.Pet(uid); string old = slot < p.skills.Count ? GameData.Skill(p.skills[slot]).name : null;
            var r = Growth.LearnSkill(S, uid, bookId, slot); if (r.ok) Sfx("sparkle");
            var learned = GameData.Skill(Growth.BookSkill(bookId)).name;
            Say(r.ok ? old != null ? $"忘掉了「{old}」，学会了「{learned}」！" : $"学会了「{learned}」！" :
                r.reason switch { "element" => "属性不合，学不了", "known" => "已经会这个技能了", "none" => "没有这本技能书了", _ => "学不了" }); AfterAction();
        }
        public void UnlockForm(string uid)
        {
            var r = Growth.UnlockForm(S, uid); if (r.ok) Sfx("sparkle");
            Say(r.ok ? "叮铃——学会化形了！" : "还不能化形：" + string.Join("、", r.missing.Select(m => m switch {
                "evolved" => "要先进化", "affection" => "好感要 100", "bell" => "要化形铃", _ => m }))); AfterAction();
        }
        public void ToggleForm(string uid)
        {
            var r = Growth.ToggleForm(S, uid); if (r.ok) { Sfx("sparkle"); Say(r.form == "human" ? "变成了人形！" : "变回了原形"); } AfterAction();
        }
        public void Evolve(string uid)
        {
            var r = Growth.TryEvolve(S, uid); if (r.ok) Sfx("evolve");
            Say(r.ok ? $"进化成了{PetMath.DisplayName(S.Pet(uid))}！" : "还不能进化：" + string.Join("、", r.missing.Select(m => m switch {
                "level" => $"要 {PetMath.EvolveLevel} 级", "affection" => $"好感要 {PetMath.EvolveAffection}", "stone" => "要进化石", "evolved" => "已经进化过了", _ => m })));
            AfterAction();
        }
    }
}
