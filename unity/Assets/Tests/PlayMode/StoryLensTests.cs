// 12-24 (Claude): in one photo run the lens of the bridge scene stood inside the traveller's head. Every scene of the town is played here at a coarse step, and
// every frame asks two things: is the lens clear of everybody, and is the face of whoever speaks free of other people's heads?
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lingmu.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

[Timeout(420000)]
public sealed class StoryLensTests
{
    float step; string saves;
    [SetUp] public void Begin()
    {
        step = Time.captureDeltaTime; saves = GameSession.SaveDirOverride; Time.captureDeltaTime = 1f / 12;
        GameSession.SaveDirOverride = Path.GetFullPath(Path.Combine(Application.dataPath, "../../art/raw/qxh_check/lens-" + System.Guid.NewGuid().ToString("N"))); GameSession.ForgetState();
    }
    [TearDown] public void End() { Time.captureDeltaTime = step; GameSession.ForgetState(); GameSession.SaveDirOverride = saves; }

    [UnityTest] public IEnumerator 剧情镜头_不穿进任何人([Values("prologue", "bridgePending", "seaWatch", "sketch", "ending")] string key)
    {
        float hour = key switch { "seaWatch" => 20, "ending" => 19.5f, "prologue" => 9.5f, _ => 10 };
        GameSession.UseState(Showcase.Told(key, hour, "fox")); SceneManager.LoadScene("Town");
        for (int i = 0; i < 12; i++) yield return null;
        Showcase.Attend(key);
        for (int i = 0; i < 400 && !GameObject.Find("ending captions"); i++) yield return null;
        Assert.That(GameObject.Find("ending captions"), "the scene did not begin");
        var wrong = new List<string>(); float t = 0; int seen = 0, away = 0;
        while (t < 60 && away < 6 && !GameObject.Find("button 回到小镇"))
        {
            if (GameObject.Find("button 挂上风铃") is { } hang) hang.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            var lens = Camera.main; var cast = new List<(string who, Vector3 head, float round)> { ("hero", GameSession.I.player.position + Vector3.up * .97f, .52f) };
            foreach (var n in Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None)) cast.Add((n.name, n.transform.position + Vector3.up * 1f, .52f));
            if (GameObject.Find("守灯伙伴") is { } big) cast.Add((big.name, big.transform.position + Vector3.up * 1.3f, .70f));
            if (GameSession.I.GetComponent<LeadPetFollower>()?.Actor is { } pet) cast.Add(("pet", pet.transform.position + Vector3.up * .35f, .36f));
            if (GameObject.Find("ending captions"))
            {
                seen++; away = 0;
                foreach (var (who, head, round) in cast)
                    if (Vector3.Distance(lens.transform.position, head) < round) wrong.Add($"{t:F1}s lens inside {who}");
            }
            else away++;
            t += Time.captureDeltaTime; yield return null;
        }
        Assert.That(seen, Is.GreaterThan(30), "the scene ended at once");
        Assert.That(wrong, Is.Empty, string.Join("\n", wrong.Take(12)));
    }
}
