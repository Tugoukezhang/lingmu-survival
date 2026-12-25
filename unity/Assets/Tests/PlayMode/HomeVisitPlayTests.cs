// 2026-12-25 (Claude): the morning visit in the real scene: walks in, is met, says it, gives it, goes home, and is never in two places.
using System.Collections;
using System.Linq;
using Lingmu.Game;
using Lingmu.Rules;
using Lingmu.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class HomeVisitPlayTests
{
    [TearDown] public void Rest() { Time.captureDeltaTime = 0; }

    static IEnumerator Open(GameState st, string scene)
    {
        GameSession.ForgetState(); GameSession.UseState(st); SceneManager.LoadScene(scene);
        for (int i = 0; i < 12; i++) yield return null;
    }
    static GameState Morning(string who)
    {
        var st = SaveRules.NewGameState(starter: "fox"); Guide.Stats(st)["prologue"] = 1; st.flags.opening = false;
        st.day = Enumerable.Range(3, 40).First(d => HomeVisits.Due(st, d) == who); st.clock = 6 * 60 + 5; return st;
    }

    [UnityTest, Timeout(300000)] public IEnumerator 居民早上来串门([Values("granny", "ali", "lumi")] string key)
    {
        yield return Open(Morning(key), "HomeIsland");
        var s = GameSession.I; NpcIdle who = null;
        for (int i = 0; i < 200 && !who; i++) { who = Object.FindAnyObjectByType<NpcIdle>(); yield return null; }
        Assert.IsTrue(who, "有人来了"); Assert.AreEqual("visitor_" + key, who.name);
        Time.captureDeltaTime = 1 / 20f;
        var from = who.transform.position; float still = 0; var last = from;
        for (int i = 0; i < 700 && still < 1; i++)
        {
            yield return null; var now = who.transform.position; still = i > 40 && (now - last).sqrMagnitude < 1e-7f ? still + 1 / 20f : 0; last = now;
            Assert.IsTrue(s.Area.CanStand(now), "一路都走在路上");
        }
        float walked = Vector3.Distance(from, last); Assert.That(walked, Is.InRange(3.5f, 7.6f), "从画面外走到营火边");
        s.player.position = new Vector3(last.x + 1f, s.player.position.y, last.z - .25f); yield return null; yield return null;
        var spot = s.CurrentSpot(); Assert.AreEqual("npc", spot?.kind, "站在他身边，按钮是聊天，不是营火"); Assert.AreEqual(key, spot.key);
        int Bag() => s.S.inventory.Sum(x => x.count); int before = Bag(), friend = Town.FriendOf(s.S, key);
        Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None).First(x => x.name == "button 互动").onClick.Invoke(); for (int i = 0; i < 40; i++) yield return null;
        var ui = Object.FindAnyObjectByType<GameUI>(); Assert.AreEqual("npc:" + key, ui.OpenPanel);
        Assert.Greater(Bag(), before, "带了东西来"); Assert.Greater(Town.FriendOf(s.S, key), friend); Assert.IsTrue(HomeVisits.Received(s.S));
        ui.Close(); s.S.clock = HomeVisits.Leaves;
        for (int i = 0; i < 1500 && who; i++) yield return null;
        Assert.IsFalse(who, "十一点回镇上了"); Assert.IsFalse(s.Area.MapSpots().Any(p => p.kind == "npc"));
    }

    [UnityTest, Timeout(300000)] public IEnumerator 在镇上见过就不会又在家园()
    {
        var st = Morning("granny"); yield return Open(st, "Town");
        for (int i = 0; i < 10; i++) yield return null;
        Assert.IsNull(HomeVisits.Guest(GameSession.I.S)); Assert.IsNotNull(HomeVisits.Due(GameSession.I.S, GameSession.I.S.day));
    }
}
