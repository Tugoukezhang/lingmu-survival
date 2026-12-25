// 12-22 (Claude): photographs and films from a plan file, so that a look at any corner of the game costs no new code.
//   art/raw/shots/plan.txt, one picture a line:
//     name | scene | hour | target | distance yaw pitch fov | flags
//   scene: HomeIsland, Town, Expedition, House, Title. target: hero, pet, an x,y,z, +<library key> (set down in front of the
//   hero), or part of an object's name with #n for the n-th nearest to the hero. yaw 0 looks the target in the face (people
//   and pets) or north; flags: hud, play (the game's own camera), dpi=<n> (pages laid out for a phone's density), lift=<m>, stand=x,z (puts the hero there first), size=WxH, act=<state>, speed=<0..2>, wait=<s>.
//   row, or row:fox,shark = pets side by side, all doing act=, on the ground around from=x,y,z (or in front of the hero);
//   strip=<n> step=<s> = n pictures (name_0 ...) of one act, s seconds apart.
//   battle:<species or boss>: starts a fight there, seen by its own camera; aim=<power> draws the pull, fire=<power> lets go,
//   turn=<degrees> aims past the foe, after=<s> waits before the first picture.
//   screen = the picture as the player has it, HUD included; press=<button name>,<button name> (underscores for blanks) is pressed first.
//   act:<granny|ali|lumi|hero>/<gesture>,<gesture> or /all = that person, set down before the camera, doing each of them (World/Acting.cs); times= seconds
//   into the gesture, one picture each (name_<Gesture>_<n>); act=walk keeps them walking on the spot.
//   talk:<npc> puts the hero before that resident and opens the conversation; evolve:<species> plays the evolution show, pictures at times=<s>,<s>.
//   film:<person>/<course|idle|work|acts...> = a film and the path of every bone (ShowcaseFilm.cs).
//   opening shows the first flight of a new game, pictures at times=<s>,<s> of the story; flag ride plays the battle through (name_ride_...), starter=<species>.
//   do=camp lights a camp fire beside the hero, do=open lifts the lid of the chest that is the target, do=door swings the doors open, do=panel:<name> opens that panel of the game. do=cast fishes from there (distance yaw pitch = the direction x z of the water), do=fish:<kind> shows the hold-up, do=book:<n> fills the album.
// Explicit: runs only when it is named. Unity -runTests -testPlatform PlayMode -testFilter Showcase.Photograph
#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using Lingmu.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

[Explicit, Timeout(1800000)]
public sealed class Showcase
{
    static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "../../art/raw/shots"));
    string oldDir; float oldStep;

    [SetUp] public void Prepare()
    {
        oldDir = GameSession.SaveDirOverride; oldStep = Time.captureDeltaTime;
        Directory.CreateDirectory(Path.Combine(Root, "save")); GameSession.SaveDirOverride = Path.Combine(Root, "save");
        Time.captureDeltaTime = 1f / 30;
    }
    bool large;
    [TearDown] public void Restore() { if (large) Lingmu.UI.Prefs.LargeText = true; Lingmu.UI.UiKit.AuditDpi = null; Time.captureDeltaTime = oldStep; GameSession.ForgetState(); GameSession.SaveDirOverride = oldDir; }

    static float N(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    // "1,2.5,4" or "0:6:.1" (from, to, step)
    static float[] Times(string s) => s.Contains(':') && s.Split(':').Select(N).ToArray() is { Length: 3 } r ? Enumerable.Range(0, Mathf.RoundToInt((r[1] - r[0]) / r[2]) + 1).Select(i => r[0] + i * r[2]).ToArray() : s.Split(',').Select(N).ToArray();

    static GameState Sample(string scene, float hour)
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        s.day = 5; s.clock = (int)(hour * 60);
        if (scene == "HomeIsland")
        {
            // every crop at every stage, the ripe ones in front; the last column is bare earth, dry and watered
            var f = HomeIslandLayout.Generate().FarmRect; var crops = GameData.CropIds;
            for (int i = 0; i < f.w * f.h; i++)
            {
                int col = i % f.w, row = i / f.w; var p = new FarmPlot { tilled = true, watered = (col + row) % 3 == 0 };
                if (col < crops.Count) { int days = GameData.Crops[crops[col]].days; p.crop = crops[col]; p.days = row == 0 ? 0 : row == 1 ? Mathf.Max(1, days / 3) : row == 2 ? days - 1 : days; }
                Farm.Of(s).plots[Farm.PlotKey(f.x + col, f.y + row)] = p;
            }
        }
        else if (scene == "Town")
        {
            Travel.GoTown(s); Guide.Bump(s, "prologue");      // the welcome of the first day has its own pictures (story:prologue)
            if (hour % 1 == .5f) { var w = Progress.Of(s); w.bridge = w.lighthouseLit = w.lighthouseBossDone = true; w.lighthouseStep = Lighthouse.Text.repair_steps.Length; }      // half past: the bridge stands and the tower is lit
        }
        else if (scene == "Expedition") Travel.Depart(s, "new");
        s.clock = (int)(hour * 60);
        return s;
    }

    // A save in which exactly that scene of the town is due.
    internal static GameState Told(string key, float hour, string starter)
    {
        var s = SaveRules.NewGameState(5, starter: starter); s.day = key == "ending" ? 9 : 4; Travel.GoTown(s); s.clock = (int)(hour * 60); var w = Progress.Of(s);
        if (key != "prologue") Guide.Bump(s, "prologue");
        if (key == "bridgePending") w.bridge = true;
        if (key is "bridgePending" or "soupPending") Guide.Bump(s, key);
        if (key is "seaWatch" or "sketch" or "ending")
        {
            w.bridge = w.lighthouseLit = w.lighthouseBossDone = true; w.lighthouseStep = Lighthouse.Text.repair_steps.Length; w.endingPhotoDay = key == "ending" ? s.day : 2;
            if (key != "ending") { w.endingPlayed = true; w.endingPhotoJpeg = new Texture2D(8, 8).EncodeToJPG(); }
        }
        return s;
    }

    // The traveller goes where that scene begins.
    internal static void Attend(string key)
    {
        if (key is "prologue" or "ending" or "bridgePending") return;
        var hero = GameSession.I.player; var place = GameSession.I.Area.MapSpots().First(x => x.kind == "north").pos + new Vector3(-.8f, 0, -2.2f);
        if (key is "soupPending" or "sketch")
        {
            var person = Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None).First(n => n.name.EndsWith(key == "sketch" ? "_lumi" : "_granny")).transform;
            place = Enumerable.Range(0, 12).Select(i => person.position + Quaternion.Euler(0, i * 30, 0) * (person.forward * 1.25f)).FirstOrDefault(p => GameSession.I.Area.CanStand(p));
        }
        hero.position = new Vector3(place.x, hero.position.y, place.z);
    }

    [UnityTest] public IEnumerator Photograph()
    {
        HomeIslandPlayTests.PhoneScreen();   // labels are laid out for the play screen, so it must have the shape of the pictures
        large = Lingmu.UI.Prefs.LargeText; if (large) Lingmu.UI.Prefs.LargeText = false;      // pictures show what a new player sees; the player's own choice comes back in Restore
        string now = null; var missing = new List<string>(); Transform hero = null; OrbitCamera orbit = null; Camera cam = null;
        foreach (var raw in File.ReadAllLines(Path.Combine(Root, "plan.txt")))
        {
            if (raw.Trim().Length == 0 || raw.StartsWith("#")) continue;
            var c = raw.Split('|').Select(x => x.Trim()).ToArray();
            string name = c[0], scene = c[1], target = c[3]; float hour = N(c[2]); var v = c[4].Split(' ').Where(x => x != "").Select(N).ToArray(); string flags = c.Length > 5 ? c[5] : "";
            string Flag(string k) => flags.Split(' ').Where(x => x.StartsWith(k + "=")).Select(x => x.Substring(k.Length + 1)).FirstOrDefault();
            if (target == "opening")
            {
                var born = SaveRules.NewGameState(3, starter: Flag("starter") ?? "fox"); born.flags.opening = true; now = null;
                var shape = (Flag("size") ?? "1600x900").Split('x').Select(int.Parse).ToArray();
                GameSession.ForgetState(); GameSession.UseState(born); SceneManager.LoadScene("HomeIsland");
                for (int i = 0; i < 200 && !(OpeningFlight.I && OpeningFlight.I.Act == "flight"); i++) yield return null;
                if (!OpeningFlight.I) { missing.Add(name + ": no opening"); continue; }
                void See(string word) => HomeIslandPlayTests.Photo(Path.Combine(Root, name + "_" + word + ".jpg"), true, shape[0], shape[1]);
                foreach (float s in (Flag("times") ?? "1,2.6,5,6.6,8.6,9.8,11.3,12.2,12.7").Split(',').Select(N))
                {
                    for (int i = 0; i < 3000 && OpeningFlight.I && OpeningFlight.I.Shown < s - .001f; i++)
                    {
                        if (OpeningFlight.I.Act == "battle") { if (!flags.Contains("ride")) break; yield return HomeIslandPlayTests.RideOn(w => See("ride_" + w)); }
                        yield return null;
                    }
                    See(s.ToString("00.0", CultureInfo.InvariantCulture).Replace('.', '_'));
                }
                for (int i = 0; i < 40; i++) yield return null;
                if (flags.Contains("ride")) { for (int i = 0; i < 400 && OpeningFlight.I; i++) yield return null; for (int i = 0; i < 36; i++) yield return null; See("home"); }
                Debug.Log("[Shots] " + name); continue;
            }
            if (target.StartsWith("story:"))
            {
                // story:<key> = one of the small scenes of the town, or story:ending; times= seconds since its first words
                string key = target.Substring(6); now = null; GameSession.ForgetState(); GameSession.UseState(Told(key, hour, Flag("starter") ?? "fox")); SceneManager.LoadScene("Town");
                for (int i = 0; i < 12; i++) yield return null;
                hero = GameSession.I.player; Attend(key);
                for (int i = 0; i < 600 && !GameObject.Find("ending captions"); i++) yield return null;
                if (!GameObject.Find("ending captions")) { missing.Add(name + ": no story"); continue; }
                float spoken = 0; int nth = 0; var frame = (Flag("size") ?? "1600x900").Split('x').Select(int.Parse).ToArray();
                foreach (float s in Times(Flag("times") ?? ".5,1.8,3.2,4.6,6,7.4,8.8,10.2,11.6"))
                {
                    for (; spoken < s - .001f; spoken += 1f / 30)
                    {
                        if (key == "bridgePending" && GameObject.Find("button 挂上风铃") is { } hang) hang.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                        yield return null;
                    }
                    HomeIslandPlayTests.Photo(Path.Combine(Root, name + "_" + nth++.ToString("00") + ".jpg"), true, frame[0], frame[1]);
                }
                Debug.Log("[Shots] " + name); continue;
            }
            if (now != scene + hour)
            {
                GameSession.ForgetState(); GameSession.UseState(Sample(scene, hour)); SceneManager.LoadScene(scene);
                for (int i = 0; i < 20; i++) yield return null;
                now = scene + hour; cam = Camera.main; orbit = cam.GetComponent<OrbitCamera>(); hero = GameSession.I ? GameSession.I.player : null;
                if (GameSession.I) GameSession.I.timeScale = 0;
                foreach (var w in Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None)) w.cooldown = Time.time + 999;
                if (!File.Exists(Path.Combine(Root, scene + "_objects.txt")))
                    File.WriteAllLines(Path.Combine(Root, scene + "_objects.txt"), Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                        .GroupBy(r => r.transform.parent ? r.transform.parent.name + "/" + r.name : r.name).OrderBy(g => g.Key).Select(g => $"{g.Key} x{g.Count()} at {g.First().bounds.center:F1} size {g.First().bounds.size:F2}"));
            }
            var size = (Flag("size") ?? "1600x900").Split('x').Select(int.Parse).ToArray();
            Lingmu.UI.UiKit.AuditDpi = Flag("dpi") != null ? N(Flag("dpi")) : (float?)null;      // dpi=367 : the pages as on a 6.7" phone (2400x1080 at 440)
            if (Flag("stand") == "bank" && GameSession.I.Area is ExpeditionArea shore)
            {
                var isl = shore.Island; bool stood = false;
                for (int y = 2; y < isl.walk.Length - 3 && !stood; y++) for (int x = 2; x < isl.walk[0].Length - 2 && !stood; x++)
                    if (isl.walk[y][x] && !isl.water[y][x] && isl.water[y + 1][x] && shore.CanStand(HomeIslandLayout.TileToWorld(x, y))) { hero.position = HomeIslandLayout.TileToWorld(x, y) + Vector3.up * hero.position.y; stood = true; }
                if (orbit) orbit.Snap(); yield return null;
            }
            else if (Flag("stand") != null) { var p = Flag("stand").Split(',').Select(N).ToArray(); hero.position = new Vector3(p[0], hero.position.y, p[1]); if (orbit) orbit.Snap(); yield return null; }
            string deed = Flag("do"), hide = Flag("hide");
            if (hide != null) foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.name.Contains(hide.Replace('_', ' '))) r.forceRenderingOff = true;      // which thing is that?
            if (deed == "camp" && GameSession.I.Area is ExpeditionArea wild) { wild.PlaceCampfireNear(); yield return null; }
            if (deed == "door") foreach (var door in Object.FindObjectsByType<DoorProp>(FindObjectsSortMode.None)) door.SwingOpen();
            if (deed != null && deed.StartsWith("book:")) GameSession.I.S.fishBook = FishBook.All.Take((int)N(deed.Substring(5))).ToDictionary(k => k.id, k => new FishNote { n = 3, best = (k.small + k.big) / 2, day = 2 });
            if (deed != null && deed.StartsWith("fish:"))
            {
                // the hold-up, pictures at times= seconds after the pull
                var part = deed.Substring(5).Split(':'); var kind = FishBook.Of(part[0]); bool mark = part.Length > 1 && part[1] == "4"; var mv = hero.GetComponent<PlayerMover>(); var s = GameSession.I;
                s.S.fishBook = FishBook.All.Take(mark ? 4 : 2).ToDictionary(k => k.id, k => new FishNote { n = 1, best = k.small, day = 1 });
                var land = new FishBook.Landed { kind = kind, length = (kind.small + kind.big) / 2, first = true, clover = 12 + (mark ? 40 : 0), mark = mark ? FishBook.Marks[0] : null };
                mv.FaceTowards(hero.position + new Vector3(v[1], 0, v[2]), true); mv.PlayAction("fish_reel", 0, .8f, tool: "tool_rod"); var water = hero.position + new Vector3(v[1], -.35f, v[2]);
                GameplayFx.Splash(water, GameplayFx.Fishing.Catch);
                CatchShow.Play(s, mv, Lingmu.UI.GameUI.FishArt(kind.id), Mathf.Lerp(.34f, .62f, Mathf.InverseLerp(45, 720, land.length)), water, () => s.Landed(land), from => s.Gained("item_fish", from + Vector3.down * .6f, 1, Lingmu.UI.GameUI.FishArt(kind.id)));
                float told = 0; int nth = 0;
                foreach (float t in Times(Flag("times") ?? ".3,.6,1.2,1.8,2.6,3.1")) { for (; told < t - .001f; told += 1f / 30) yield return null; HomeIslandPlayTests.Photo(Path.Combine(Root, name + "_" + nth++ + ".jpg"), true, size[0], size[1]); }
                Debug.Log("[Shots] " + name); now = ""; continue;
            }
            if (deed != null && deed.StartsWith("visit:"))
            {
                // the morning visit as it happens, through the lens of the game; then the talk
                var s = GameSession.I; s.Clock.Resume("menu"); var home = (HomeArea)s.Area; home.Welcome(deed.Substring(6)); float t0 = Time.time; int nth = 0;
                foreach (float t in Times(Flag("times") ?? "1.5,4,7,10,13")) { while (Time.time - t0 < t) yield return null; HomeIslandPlayTests.Photo(Path.Combine(Root, name + "_" + nth++ + ".jpg"), true, size[0], size[1]); }
                var guest = Object.FindAnyObjectByType<NpcIdle>(); if (!guest) { missing.Add(name + ": nobody came"); continue; }
                hero.position = new Vector3(guest.transform.position.x + 1f, hero.position.y, guest.transform.position.z - .3f); if (orbit) orbit.Snap(); yield return null; yield return null;
                Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None).First(x => x.name == "button 互动").onClick.Invoke(); for (float t = Time.unscaledTime; Time.unscaledTime - t < 2.4f;) yield return null;
                HomeIslandPlayTests.Photo(Path.Combine(Root, name + "_talk.jpg"), true, size[0], size[1]); Object.FindAnyObjectByType<Lingmu.UI.GameUI>().Close();
                Debug.Log("[Shots] " + name); now = ""; continue;
            }
            if (deed == "cast")
            {
                // a real cast from where he stands: pictures at times= seconds after it; the last one is of the pull
                Inventory.AddItem(GameSession.I.S.inventory, "item_rod", 1, 99); var mv = hero.GetComponent<PlayerMover>(); mv.FaceTowards(hero.position + new Vector3(v[1], 0, v[2]), true); yield return null;
                var s = GameSession.I; s.Clock.Resume("menu"); var spot = s.CurrentSpot(); if (spot?.kind != "fish") { missing.Add(name + ": no water, but " + spot?.kind); continue; }
                s.Act(spot); float t0 = Time.unscaledTime; int nth = 0;
                foreach (float t in Times(Flag("times") ?? ".6,1,1.4,1.8,2.4")) { while (Time.unscaledTime - t0 < t && s.CurrentSpot()?.label != "!") yield return null; HomeIslandPlayTests.Photo(Path.Combine(Root, name + "_" + nth++ + ".jpg"), true, size[0], size[1]); }
                while (s.CurrentSpot()?.verb == "收竿" && s.CurrentSpot().label != "!") yield return null; yield return null; yield return null;
                HomeIslandPlayTests.Photo(Path.Combine(Root, name + "_bite.jpg"), true, size[0], size[1]); s.Act(s.CurrentSpot());
                for (int i = 0; i < 40; i++) yield return null; HomeIslandPlayTests.Photo(Path.Combine(Root, name + "_held.jpg"), true, size[0], size[1]);
                Debug.Log("[Shots] " + name); now = ""; continue;
            }
            if (deed != null && deed.StartsWith("panel:")) { Object.FindAnyObjectByType<Lingmu.UI.GameUI>().Open(deed.Substring(6)); yield return null; }
            // outcome:<win|caught|lose|flee> = the sheet after a fight, day = the diary of the day that ends, chapter = the last page of the chapter, celebrate = the card for a new star
            if (target is "day" or "chapter" or "celebrate" || target.StartsWith("outcome:"))
            {
                var ui = Object.FindAnyObjectByType<Lingmu.UI.GameUI>(); var s = GameSession.I; Lingmu.UI.BattleOutcomeView sheet = null;
                if (target == "day") s.EndDay(true);
                else if (target == "chapter") ui.ShowChapterEnd(() => ui.CloseEnding());
                else if (target == "celebrate") ui.Celebrate(Lingmu.UI.GameUI.Portrait("fox", true), "升到 2 星！", "焰尾狐成长得更快了");
                else
                {
                    Assert.IsTrue(s.StartBattle(new List<PetInstance> { PetMath.CreateStarter("acorn", 4, "shown-foe") }, null, false)); yield return null;
                    var gale = Object.FindAnyObjectByType<Lingmu.UI.GaleView>(); for (int i = 0; i < 60; i++) yield return null;
                    foreach (Transform part in gale.transform) part.gameObject.SetActive(false);
                    var fight = s.Battle; fight.over = target.Substring(8); if (fight.over == "win") fight.clover = 30; if (fight.over is "win" or "caught") foreach (string uid in s.S.party) fight.exp[uid] = 15;
                    sheet = ui.GetComponentInChildren<Lingmu.UI.BattleOutcomeView>(true); sheet.ShowOutcome(s, fight, null);
                }
                for (float left = N(Flag("wait") ?? "1.6"); left > 0; left -= 1f / 30) yield return null;
                HomeIslandPlayTests.Photo(Path.Combine(Root, name + ".jpg"), true, size[0], size[1]); Debug.Log("[Shots] " + name);
                now = ""; continue;      // the next picture starts from a fresh place
            }
            if (target.StartsWith("evolve:"))
            {
                var grown = PetMath.CreateStarter(target.Substring(7), 12, "shown"); var was = PetMath.CalcStats(grown); grown.evolved = true;
                Lingmu.UI.EvolveCeremony.Play(Object.FindAnyObjectByType<Lingmu.UI.GameUI>().transform, grown, null, (was.hp, was.atk, was.def, was.spd)); yield return null;
                float told = 0; int k = 0;
                foreach (float s in (Flag("times") ?? ".6,1.7,2.6,3.4,4.5,5,5.2,5.5,5.9,7.2").Split(',').Select(N))
                {
                    for (; told < s - .001f; told += 1f / 30) yield return null;
                    HomeIslandPlayTests.Photo(Path.Combine(Root, name + "_" + k++ + ".jpg"), true, size[0], size[1]);
                }
                Object.Destroy(Object.FindAnyObjectByType<Lingmu.UI.EvolveCeremony>().gameObject); Debug.Log("[Shots] " + name); yield return null; yield return null;
                continue;
            }
            if (target.StartsWith("film:"))
            {
                var part = target.Substring(5).Split('/'); yield return ShowcaseFilm.Shoot(Root, name, part[0], part[1], hero, cam, v, Flag); continue;
            }
            if (target.StartsWith("act:"))
            {
                var bits = target.Substring(4).Split('/'); var person = bits[0] == "hero" ? hero : Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None).First(n => n.name.EndsWith("_" + bits[0])).transform;
                var life = person.GetComponentInChildren<CharacterLife>(); life.GetComponent<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (bits[0] != "hero") { person.GetComponent<NpcIdle>().enabled = false; person.SetPositionAndRotation(hero.position + Vector3.back * 1.5f, Quaternion.Euler(0, 180, 0)); }
                else hero.GetComponent<PlayerMover>().FaceTowards(hero.position + Vector3.back, true);
                if (orbit) orbit.enabled = false;
                var turn = Quaternion.LookRotation(Quaternion.Euler(0, v[1], 0) * Vector3.forward) * Quaternion.Euler(v[2], 0, 0); var pinned = cam.gameObject.AddComponent<ShowcaseLens>(); float was = cam.fieldOfView;
                pinned.Set(person.position + Vector3.up * N(Flag("lift") ?? ".64") - turn * Vector3.forward * v[0], turn, v[3]);
                var asked = person.gameObject.AddComponent<ShowcaseActor>(); asked.life = life;
                foreach (var word in bits[1] == "all" ? System.Enum.GetNames(typeof(HandAct)) : bits[1].Split(','))
                {
                    asked.act = HandAct.Rest; for (int i = 0; i < 15; i++) yield return null;
                    asked.act = System.Enum.Parse<HandAct>(word); if (asked.act is HandAct.Point or HandAct.Show) asked.at = person.position + new Vector3(2.6f, 1.9f, -3); else asked.at = null;
                    float told = 0; int k = 0; var stops = (Flag("times") ?? "1").Split(',').Select(N).ToArray();
                    foreach (float s in stops)
                    {
                        for (; told < s - .001f; told += 1f / 30) yield return null;
                        HomeIslandPlayTests.Photo(Path.Combine(Root, name + "_" + word + (stops.Length > 1 ? "_" + k++.ToString("00") : "") + ".jpg"), false, size[0], size[1]);
                    }
                }
                Object.Destroy(asked); Object.Destroy(pinned); if (orbit) orbit.enabled = true; cam.fieldOfView = was; if (bits[0] != "hero") person.GetComponent<NpcIdle>().enabled = true;
                Debug.Log("[Shots] " + name); yield return null; continue;
            }
            if (target.StartsWith("talk:") || target == "screen")
            {
                var ui = Object.FindAnyObjectByType<Lingmu.UI.GameUI>(); string who = target == "screen" ? null : target.Substring(5);
                if (who != null)
                {
                    var person = Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None).First(n => n.name.EndsWith("_" + who)).transform; var mover = hero.GetComponent<PlayerMover>();
                    for (int i = 0; i < 12; i++)
                    {
                        var spot = person.position + Quaternion.Euler(0, i * 30, 0) * (person.forward * 1.25f); spot.y = hero.position.y;
                        if (mover.map && !mover.map.FootFits(spot)) continue;
                        hero.position = spot; break;
                    }
                    mover.FaceTowards(person.position, true); if (orbit) orbit.Snap();
                    for (int i = 0; i < 20; i++) yield return null;
                    ui.OpenNpc(who);
                    // times= : a strip of the conversation, seconds since it opened (for the mouth and the eyes)
                    if (Flag("times") != null)
                    {
                        float told = 0; int k = 0;
                        foreach (float s in Times(Flag("times")))
                        {
                            for (; told < s - .001f; told += 1f / 30) yield return null;
                            HomeIslandPlayTests.Photo(Path.Combine(Root, name + "_" + (k++).ToString("00") + ".jpg"), !flags.Contains("bare"), size[0], size[1]);
                        }
                        Debug.Log("[Shots] " + name); ui.Close(); for (int i = 0; i < 20; i++) yield return null;
                        continue;
                    }
                }
                for (float left = N(Flag("wait") ?? "1.4"); left > 0; left -= 1f / 30) yield return null;
                foreach (var key in (Flag("press") ?? "").Split(',').Where(x => x != ""))
                {
                    var b = Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None).FirstOrDefault(x => x.name == key.Replace('_', ' ') && x.isActiveAndEnabled);
                    if (!b) { missing.Add(name + ": no key " + key); break; }
                    b.onClick.Invoke(); for (int i = 0; i < 24; i++) yield return null;
                }
                HomeIslandPlayTests.Photo(Path.Combine(Root, name + ".jpg"), !flags.Contains("bare"), size[0], size[1]); Debug.Log("[Shots] " + name);
                if (ui && !flags.Contains("keep")) { ui.Close(); for (int i = 0; i < 20; i++) yield return null; }
                continue;
            }
            if (target.StartsWith("flips") || target.StartsWith("fx:"))
            {
                // flips = all sheets in a grid before the hero; flips:<school 0..5> = that school's whole circle, radius 1.9 m; fx:<deed> = what the island shows when the hero does it
                var foot = hero.position + new Vector3(0, .02f, target[1] == 'x' ? -.95f : -4); int strip = int.Parse(Flag("strip") ?? "6"); var f = ToonFlip.World; float t0 = ToonFlip.Now;
                if (target[1] == 'x') Deed(target.Substring(3), foot);
                else if (target.Length > 6) ToonFx.Field(f, t0, int.Parse(target.Substring(6)), foot, 1.9f);
                else for (int k = 0; k < 16; k++)
                {
                    var kind = (Flip)k; var ink = kind switch { Flip.Puff or Flip.Ring => FlipInk.Smoke, Flip.Hit => FlipInk.Blow, Flip.Slash => FlipInk.Air, Flip.Water => FlipInk.Water, Flip.Fire => FlipInk.Fire, Flip.Forest => FlipInk.Wood, Flip.Ice => FlipInk.Frost, Flip.Dark => FlipInk.Night, Flip.Hearts => FlipInk.Love, Flip.Wisp => FlipInk.Mist, _ => FlipInk.Glow };
                    var spot = foot + new Vector3((k % 4 - 1.5f) * 2.3f, kind == Flip.Ring ? .04f : 0, -(k / 4 - 1) * 2.4f); bool rooted = kind is Flip.Water or Flip.Fire or Flip.Ice or Flip.Ring;
                    f.Play(kind, ink, rooted ? spot : spot + Vector3.up * .9f, 2.1f, .66f, t0, flat: kind == Flip.Ring);
                }
                if (orbit) orbit.enabled = false;
                var glance = Quaternion.LookRotation(Quaternion.Euler(0, v[1], 0) * Vector3.back) * Quaternion.Euler(v[2], 0, 0);
                var hold = cam.gameObject.AddComponent<ShowcaseLens>(); hold.Set(foot + Vector3.up * .5f - glance * Vector3.forward * v[0], glance, v[3]); float usual = cam.fieldOfView;
                yield return null;
                for (int k = 0; k < strip; k++)
                {
                    HomeIslandPlayTests.Photo(Path.Combine(Root, name + "_" + k + ".jpg"), flags.Contains("hud"), size[0], size[1]);
                    if (k < strip - 1) for (float left = N(Flag("step") ?? ".1"); left > .001f; left -= 1f / 30) yield return null;
                }
                Object.Destroy(hold); if (orbit) orbit.enabled = true; cam.fieldOfView = usual; Debug.Log("[Shots] " + name); yield return null;
                continue;
            }
            if (target.StartsWith("battle"))
            {
                var fight = Object.FindAnyObjectByType<Lingmu.UI.GaleView>(); string kind = target.Contains(":") ? target.Substring(7) : "shadecat";
                if (!fight)
                {
                    var foe = kind == "boss" ? Gale.BossPet(8) : PetMath.CreateStarter(kind, 5, "shown-wild"); GameSession.I.timeScale = 1;
                    Assert.IsTrue(GameSession.I.StartBattle(new List<PetInstance> { foe }, null, false)); yield return null; fight = Object.FindAnyObjectByType<Lingmu.UI.GaleView>();
                }
                for (int i = 0; i < 900 && fight && fight.Phase != "aim"; i++) yield return null;
                Assert.AreEqual("aim", fight.Phase, name);
                var g = fight.State; var way = (g.Foe.body.p - g.me.p).Rotate(N(Flag("turn") ?? "0") * Mathf.Deg2Rad);
                if (Flag("aim") != null) { fight.Aim(way, N(Flag("aim"))); for (int i = 0; i < 12; i++) yield return null; }
                if (Flag("fire") != null) fight.Fire(way, N(Flag("fire")));
                for (float left = N(Flag("after") ?? "0"); left > .001f; left -= 1f / 30) yield return null;
                int shots = int.Parse(Flag("strip") ?? "1");
                for (int k = 0; k < shots; k++)
                {
                    HomeIslandPlayTests.Photo(Path.Combine(Root, name + (shots > 1 ? "_" + k : "") + ".jpg"), flags.Contains("hud"), size[0], size[1]);
                    if (k < shots - 1) for (float left = N(Flag("step") ?? ".2"); left > .001f; left -= 1f / 30) yield return null;
                }
                Debug.Log("[Shots] " + name); continue;
            }
            GameObject set = null; Vector3 at, face = Vector3.forward; float tall = 0;
            if (target.StartsWith("row"))
            {
                var who = target.Contains(":") ? target.Substring(4).Split(',') : new[] { "fox", "pup", "shadecat", "acorn", "shark", "starbear" };
                var mid = Flag("from") != null ? Flag("from").Split(',').Select(N).ToArray() : new[] { hero.position.x, hero.position.y, hero.position.z - 1.8f };
                set = new GameObject("shown row"); at = new Vector3(mid[0], mid[1], mid[2]); set.transform.position = at; float gap = N(Flag("gap") ?? "1.0");
                for (int i = 0; i < who.Length; i++)
                {
                    string species = who[i].Replace("_evolved", ""), act = Flag("act"); bool grown = who[i] != species;
                    var spot = at + Vector3.left * ((i - (who.Length - 1) * .5f) * gap); if (Physics.Raycast(spot + Vector3.up * 2, Vector3.down, out var hit, 5, ~0, QueryTriggerInteraction.Ignore)) spot.y = hit.point.y;
                    var one = new GameObject(species); one.transform.SetParent(set.transform, false); one.transform.SetPositionAndRotation(spot, Quaternion.Euler(0, 180, 0));
                    var m = ModelLibrary.PlacePet("pet_" + who[i], one.transform, spot, PetClips.Body(species, grown), 180); PetLife.Add(m, species, one.transform, PetClips.Height(species, grown));
                    var an = m.GetComponentInChildren<Animator>(); an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    if (act != null && !PetClips.Play(an, act, 0)) an.Play(act, 0, 0);
                    if (m.GetComponentInChildren<Blink>() is { } eyes) eyes.Hold = act == "sleep";
                }
                face = Vector3.back; at += Vector3.up * .32f;
            }
            else if (target.Contains(",")) { var p = target.Split(',').Select(N).ToArray(); at = new Vector3(p[0], p[1], p[2]); }
            else
            {
                Transform t;
                if (target == "hero") t = hero;
                else if (target == "pet") t = Object.FindObjectsByType<CompanionActor>(FindObjectsSortMode.None).OrderBy(a => (a.transform.position - hero.position).sqrMagnitude).First().transform;
                else if (target.StartsWith("+"))
                {
                    var key = target.Substring(1); string species = key.StartsWith("pet_") ? key.Substring(4).Replace("_evolved", "") : null; bool grown = key.EndsWith("_evolved");
                    set = new GameObject("shown " + key); set.transform.position = hero.position + new Vector3(0, 0, -1.6f); set.transform.rotation = Quaternion.Euler(0, 180, 0);
                    var m = species != null ? ModelLibrary.PlacePet(key, set.transform, set.transform.position, PetClips.Body(species, grown), 180) : ModelLibrary.Place(key, set.transform, set.transform.position, N(Flag("tall") ?? "1.2"), true, 180);
                    if (species != null) PetLife.Add(m, species, set.transform, PetClips.Height(species, grown));
                    var an = m.GetComponentInChildren<Animator>();
                    if (an) { an.cullingMode = AnimatorCullingMode.AlwaysAnimate; if (Flag("speed") != null) an.SetFloat("Speed", N(Flag("speed"))); if (Flag("act") != null) an.Play(Flag("act"), 0, 0); }
                    t = set.transform;
                }
                else
                {
                    var bits = target.Split('#'); int k = bits.Length > 1 ? int.Parse(bits[1]) : 0; var o = hero ? hero.position : Vector3.zero;
                    t = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(x => x.name.ToLowerInvariant().Contains(bits[0].ToLowerInvariant()) && x.GetComponentInChildren<Renderer>()).OrderBy(x => (x.position - o).sqrMagnitude).ElementAtOrDefault(k);
                    // the parts of an island are made at run time and kept out of the search above: "pond" looks at the first corner of its water
                    if (!t && target == "pond" && Object.FindAnyObjectByType<IslandTerrain>()?.transform.Find("Water") is { } pond && pond.GetComponent<MeshFilter>().sharedMesh is { vertexCount: > 0 } wet)
                    {
                        var wetAt = wet.vertices; var near = wetAt.Where(x => (x - wetAt[0]).magnitude < 5).ToArray(); set = new GameObject("shown pond"); set.transform.position = pond.TransformPoint(near.Aggregate(Vector3.zero, (a, b) => a + b) / near.Length); t = set.transform;
                    }
                    if (!t) { missing.Add(name + ": nothing called " + target); continue; }
                }
                at = t.position; face = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized; if (deed == "open") t.GetComponentInParent<ChestProp>()?.Open();
                bool alive = target is "hero" or "pet" || t.GetComponentInChildren<Animator>();
                if (!alive) { face = Vector3.back; var b = new Bounds(t.position, Vector3.zero); foreach (var r in t.GetComponentsInChildren<Renderer>()) if (r is MeshRenderer or SkinnedMeshRenderer) b.Encapsulate(r.bounds); at = b.center; }
                else { var b = ModelLibrary.Bounds(t.gameObject); tall = target == "hero" ? 1.18f : Mathf.Min(b.size.y, 1.4f); at += Vector3.up * (tall * .5f); }
                if (target == "hero" && !flags.Contains("play")) hero.GetComponent<PlayerMover>().FaceTowards(hero.position + Vector3.back, true);
                if (target == "hero") face = Vector3.back;
            }
            at += Vector3.up * N(Flag("lift") ?? "0");
            for (float left = N(Flag("wait") ?? (set ? ".7" : ".25")); left > 0; left -= 1f / 30) yield return null;
            bool own = flags.Contains("play"); float lens = cam.fieldOfView;
            if (!own)
            {
                if (orbit) orbit.enabled = false;
                var look = Quaternion.LookRotation(-(Quaternion.Euler(0, v[1], 0) * face)) * Quaternion.Euler(v[2], 0, 0);
                var pin = cam.gameObject.AddComponent<ShowcaseLens>(); pin.Set(at - look * Vector3.forward * v[0], look, v[3]);
                yield return null; yield return null;
                int strip = int.Parse(Flag("strip") ?? "1");
                for (int k = 0; k < strip; k++)
                {
                    HomeIslandPlayTests.Photo(Path.Combine(Root, name + (strip > 1 ? "_" + k : "") + ".jpg"), flags.Contains("hud"), size[0], size[1]);
                    if (k < strip - 1) for (float left = N(Flag("step") ?? ".2"); left > .001f; left -= 1f / 30) yield return null;
                }
                Object.Destroy(pin); if (orbit) orbit.enabled = true; cam.fieldOfView = lens;
            }
            else { if (orbit) orbit.Snap(); yield return null; HomeIslandPlayTests.Photo(Path.Combine(Root, name + ".jpg"), flags.Contains("hud"), size[0], size[1]); }
            Count(name, cam);
            if (set) Object.Destroy(set);
            yield return null;
            Debug.Log("[Shots] " + name);
        }
        Assert.IsEmpty(missing);
    }

    // What a phone has to draw for this view (one line a picture in counts.txt): the triangles of every mesh whose box touches the lens, and which paint
    // they wear. Instanced grass and the second pass for shadows come on top.
    static void Count(string name, Camera cam)
    {
        var planes = GeometryUtility.CalculateFrustumPlanes(cam); var by = new Dictionary<string, (long faces, int draws)>(); long all = 0; int draws = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (!r.enabled || !r.isVisible && r.forceRenderingOff || r.forceRenderingOff || !r.sharedMaterial || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
            var mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null; if (!mesh) continue;
            long faces = 0; for (int i = 0; i < mesh.subMeshCount; i++) faces += mesh.GetIndexCount(i) / 3;
            var key = r.name == "crown" ? "crowns" : r is SkinnedMeshRenderer ? "bodies" : r.sharedMaterial.shader.name.Replace("Universal Render Pipeline/", "").Replace("Lingmu/", "");
            by.TryGetValue(key, out var was); by[key] = (was.faces + faces, was.draws + mesh.subMeshCount); all += faces; draws += mesh.subMeshCount;
        }
        File.AppendAllText(Path.Combine(Root, "counts.txt"), $"{name}: {all} faces, {draws} draws | " + string.Join(", ", by.OrderByDescending(k => k.Value.faces).Take(9).Select(k => $"{k.Key} {k.Value.faces}/{k.Value.draws}")) + "\n");
    }

    // What the island shows when the hero does something, played on the ground in front of him.
    static void Deed(string what, Vector3 foot)
    {
        var way = Vector3.right; var up = Vector3.up;
        switch (what)
        {
            case "chop": GameplayFx.Chop(foot + up * .62f, way); break;
            case "mine": GameplayFx.Mine(foot + up * .38f, way); break;
            case "crystal": GameplayFx.Mine(foot + up * .38f, way, true); break;
            case "cut": GameplayFx.Cut(foot, way); break;
            case "harvest": GameplayFx.Harvest(foot); break;
            case "hoe": GameplayFx.Hoe(foot, way); break;
            case "water": GameplayFx.Water(foot + new Vector3(-.45f, .62f, 0), foot); break;
            case "row": GameplayFx.RowImpact(foot, "water"); GameplayFx.RowImpact(foot + way * .95f, "dirt"); break;
            case "bite": GameplayFx.Splash(foot, GameplayFx.Fishing.Bite); break;
            case "catch": GameplayFx.Splash(foot, GameplayFx.Fishing.Catch); break;
            case "chest": GameplayFx.Chest(foot); break;
            case "celebrate": GameplayFx.Celebrate(foot + Vector3.forward * .95f); break;
            case "land": GameplayFx.Dust(foot, way, true); break;
            case "joy": GameplayFx.PetJoy(foot, .5f, "木"); break;
            case "poof": ToonFx.Poof(foot, 1.2f); break;
            default: Assert.Fail("no deed called " + what); break;
        }
    }
}

// Asks for one gesture in every frame, as whoever directs a scene does.
public sealed class ShowcaseActor : MonoBehaviour
{
    internal HandAct act; internal Vector3? at; internal CharacterLife life;
    void Update() => life.Perform(act, at);
}

// Holds the lens after every other late update of the frame.
[DefaultExecutionOrder(900)]
public sealed class ShowcaseLens : MonoBehaviour
{
    Vector3 at; Quaternion look; float lens;
    public void Set(Vector3 p, Quaternion q, float f) { at = p; look = q; lens = f; }
    void LateUpdate() { transform.SetPositionAndRotation(at, look); GetComponent<Camera>().fieldOfView = lens; }
}
#endif
