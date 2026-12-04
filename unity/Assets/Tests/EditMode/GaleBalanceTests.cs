// 12-04: how a 乘风 battle goes at each stage of the game, played out by the rules alone - a measurement, not a
// pass/fail check. Two kinds of player: one who always shoots straight at the wild pet at full pull, and one who tries
// 24 directions x 2 pulls on the aiming preview and takes the shot that would give the most 安心.
// The 11-29 PlayMode flake ("结果 lose" after 4-5 straight shots on day 5) is what started this.
// Run on its own:  -runTests -testPlatform EditMode -testFilter GaleBalanceTests  -> D:/ClaudeTools/review/gale_balance.txt
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Lingmu.Core;
using Lingmu.Rules;
using NUnit.Framework;

public class GaleBalanceTests
{
    static GV BestAim(GaleState g, out float power)
    {
        GV best = g.Foe.body.p - g.me.p; power = 1; int bestScore = -1;
        foreach (float pw in new[] { .7f, 1f })
            for (int k = 0; k < 24; k++)
            {
                var dir = new GV(1, 0).Rotate(k * (float)Math.PI * 2 / 24);
                var shot = Gale.Preview(g, dir, pw);
                int score = 0;
                foreach (var h in shot.hits.Where(h => h.kind == "body"))
                {
                    var foe = g.foes[h.index]; if (foe.fled || foe.Calm) continue;
                    score += Gale.CalmGain(h.speed, h.banks, h.downwind, g.Pet.level, foe.mon.level, Gale.ElementFactor(g.Pet.element, foe.mon.element));
                }
                if (score > bestScore) { bestScore = score; best = dir; power = pw; }
            }
        return best;
    }

    static (string result, int shots) Play(int day, int myLevel, int partySize, int island, int wildIndex, bool smart)
    {
        var pool = GameData.Pets.Select(p => p.id).ToList();
        var r = new Mulberry32(island * 1013 + wildIndex * 7 + day);
        string lead = pool[(int)Math.Floor(r.Next() * pool.Count)];
        var foes = Battle.MakeWildGroup(lead, PetMath.WildLevel(day, r.Next), 1000 + island, wildIndex, day, pool);
        var party = new List<PetInstance> { PetMath.CreateStarter("fox", myLevel, "me-fox") };
        if (partySize > 1) party.Add(PetMath.CreateStarter("acorn", myLevel - 1, "me-acorn"));
        if (partySize > 2) party.Add(PetMath.CreateStarter("pup", myLevel - 1, "me-pup"));
        var b = Battle.Create(party, foes, new List<ItemStack>(), () => .5);
        var g = Gale.Create(b, Gale.Seed(foes[0].uid, day));
        int shots = 0;
        while (g.b.over == null && !Gale.AllCalm(g) && shots < 30)
        {
            float power = 1;
            var dir = smart ? BestAim(g, out power) : g.Foe.body.p - g.me.p;
            Gale.Shoot(g, dir, power); shots++;
            if (g.b.over != null || Gale.AllCalm(g)) break;
            Gale.WildActs(g);
        }
        return (Gale.AllCalm(g) ? "win" : g.b.over ?? "unfinished", shots);
    }

    [Test, Explicit] public void 乘风难度统计()
    {
        var sb = new StringBuilder("day  my-level party  player    win  lose  flee  unfinished  median-shots-to-win  (n per row)\n");
        foreach (var (day, lv, party) in new[] { (1, 4, 1), (3, 5, 1), (5, 4, 1), (5, 6, 1), (5, 6, 2), (8, 7, 2), (10, 8, 2), (12, 10, 3) })
            foreach (bool smart in new[] { false, true })
            {
                var res = new List<(string result, int shots)>();
                for (int island = 0; island < 60; island++)
                    for (int w = 0; w < 4; w++) res.Add(Play(day, lv, party, island, w, smart));
                var wins = res.Where(x => x.result == "win").Select(x => x.shots).OrderBy(x => x).ToList();
                int Count(string k) => res.Count(x => x.result == k);
                sb.AppendLine($"{day,3}  Lv{lv,-3}     {party}      {(smart ? "aims" : "straight"),-8}  {Count("win"),4}  {Count("lose"),4}  {Count("flee"),4}  {Count("unfinished"),6}      {(wins.Count > 0 ? wins[wins.Count / 2] : 0),4}   ({res.Count})");
            }
        Directory.CreateDirectory("D:/ClaudeTools/review");
        File.WriteAllText("D:/ClaudeTools/review/gale_balance.txt", sb.ToString());
        UnityEngine.Debug.Log(sb.ToString());
    }
}
