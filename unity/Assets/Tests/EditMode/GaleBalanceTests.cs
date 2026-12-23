// Explicit measurement of seeded Gale battles. The Markdown tables are the source for art/raw/balance/gale_balance_v2.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Lingmu.Core;
using Lingmu.Rules;
using NUnit.Framework;

public class GaleBalanceTests
{
    const int Islands = 60, EncountersPerIsland = 4, ShotLimit = 30;
    enum Player { Straight, Aims, Combo }

    // 12-13 (QX, battle 2.0): The simple aimer only values its own direct contacts, including the displayed fog penalty.
    static int AimsScore(GaleShot shot) => shot.hits.Where(h => h.by < 0 && h.kind == "body").Sum(h => h.calm);

    // 12-13 (QX, battle 2.0): Keep the existing lamp weighting. Preview now resolves the same capped, halved and relay gains as a real shot. 建议
    static (int score, bool pickupOrBump, bool lit) ComboScore(GaleState g, GaleShot shot) =>
        (shot.calmTotal + 12 * shot.hits.Count(h => h.kind == "fogbreak"),
            shot.orbs > 0 || shot.relays > 0, g.Boss && g.fog.Count > 0 && shot.litAt.Any(t => t >= 0));

    static GV BestAim(GaleState g, Player player, out float power)
    {
        GV best = g.Foe.body.p - g.me.p;
        power = 1;
        (int, bool, bool) bestScore = (-1, false, false);
        foreach (float pull in new[] { .7f, 1f })
            for (int k = 0; k < 24; k++)
            {
                var dir = new GV(1, 0).Rotate(k * (float)Math.PI * 2 / 24);
                var shot = Gale.Preview(g, dir, pull);
                // 12-13 (QX, battle 2.0): Use the resolved hit values for both strategies.
            var score = player == Player.Combo ? ComboScore(g, shot) : (AimsScore(shot), false, false);
                if (score.CompareTo(bestScore) <= 0) continue;
                bestScore = score;
                best = dir;
                power = pull;
            }
        return best;
    }

    // 12-13 (QX-A r3): Follow the same full-pull example as the HUD, then resume the unchanged grid search. 建议
    internal static GV FollowRoute(GaleState g, out float power)
    {
        power = 1;
        if (g.turn == 0 && Gale.FirstRoute(g, out var dir) != null) return dir;
        return BestAim(g, Player.Combo, out power);
    }
    // 12-13 (QX, battle 2.0): Count rail contacts in the very same per-shot denominator.
    static GaleShot RideTowardNearest(GaleState g)
    {
        var start = g.me.p;
        var target = g.foes.Where(f => !f.Done).OrderBy(f => (f.body.p - start).Len2).First().body.p;
        var stroke = new[] { start, target, target + (target - start).Norm * 4 };
        return Gale.RideRail(g, stroke); // RideRail calls TraceRail to clip length and rim.
    }

    static GaleState Encounter(int? day, int level, int partySize, int island, int wildIndex, IReadOnlyList<string> pool)
    {
        var party = new List<PetInstance> { PetMath.CreateStarter("fox", level, "me-fox") };
        if (partySize > 1) party.Add(PetMath.CreateStarter("acorn", level - 1, "me-acorn"));
        if (partySize > 2) party.Add(PetMath.CreateStarter("pup", level - 1, "me-pup"));
        var bag = new List<ItemStack>();
        if (!day.HasValue)
        {
            var boss = Gale.BossPet(level);
            var battle = Battle.Create(party, new List<PetInstance> { boss }, bag, () => .5);
            int seed = Gale.Seed(boss.uid, 1 + island * EncountersPerIsland + wildIndex);
            return Gale.CreateBoss(battle, seed);
        }

        int d = day.Value;
        var r = new Mulberry32(island * 1013 + wildIndex * 7 + d);
        string lead = pool[(int)Math.Floor(r.Next() * pool.Count)];
        var foes = Battle.MakeWildGroup(lead, PetMath.WildLevel(d, r.Next), 1000 + island, wildIndex, d, pool);
        return Gale.Create(Battle.Create(party, foes, bag, () => .5), Gale.Seed(foes[0].uid, d));
    }

    // 12-13 (QX, battle 2.0): Report mean contacts rather than counting a relay as a whole extra turn. 建议
    static (string result, int shots, int bondUses, int contacts) Play(GaleState g, Player player)
    {
        int bondUses = 0, contacts = 0;
        while (g.b.over == null && !Gale.AllCalm(g) && g.turn < ShotLimit)
        {
            var shot = player == Player.Combo && g.bond == Gale.BondMax ? RideTowardNearest(g) : null;
            if (shot != null) bondUses++;
            else
            {
                float power = 1;
                var dir = player == Player.Straight ? g.Foe.body.p - g.me.p : BestAim(g, player, out power);
                shot = Gale.Shoot(g, dir, power);
            }
            contacts += shot.combo;
            if (g.b.over == null && !Gale.AllCalm(g)) Gale.WildActs(g);
        }
        return (Gale.AllCalm(g) ? "win" : g.b.over ?? "unfinished", g.turn, bondUses, contacts);
    }

    // 12-13 (QX, battle 2.0): Small deterministic guard separate from the explicit long-running table. Sample a full arc, not just the opening lane. 建议
    [Test] public void 同级普通遭遇_直射不能普遍一弹过关_新手可以安抚()
    {
        int instant = 0, wins = 0, contacts = 0;
        const int seeds = 24, bearings = 12;
        for (int i = 1; i <= seeds; i++)
        {
            var b = Battle.Create(new List<PetInstance> { PetMath.CreateStarter("fox", 5, "me") },
                new List<PetInstance> { PetMath.CreateStarter("fox", 5, "wild") }, new List<ItemStack>(), () => .5);
            var g = Gale.Create(b, i);
            for (int k = 0; k < bearings; k++)
            {
                var shot = Gale.Preview(g, new GV(0, 1).Rotate(k * (float)Math.PI * 2 / bearings), 1);
                contacts += shot.combo;
                if (k == 0 && shot.calmTotal == Gale.CalmMax) instant++;
            }
            if (Play(g, Player.Straight).result == "win") wins++;
        }
        // 12-13 (QX, battle 2.0): Require a majority of novice wins, fewer than one in ten opening straight clears and four contacts per pull. 建议
        Assert.Less(instant * 10, seeds);
        Assert.Greater(wins * 2, seeds);
        Assert.GreaterOrEqual(contacts, seeds * bearings * 4);
    }

    // 12-13 (QX, battle 2.0): Keep the original encounter sample, with a small worker cap on the shared machine. 建议
    static string MeasureRow(int? day, int level, int party, Player player, IReadOnlyList<string> pool)
    {
        var results = new (string result, int shots, int bondUses, int contacts)[Islands * EncountersPerIsland];
        Parallel.For(0, Islands, new ParallelOptions { MaxDegreeOfParallelism = 2 }, island =>
        {
            for (int w = 0; w < EncountersPerIsland; w++)
                results[island * EncountersPerIsland + w] = Play(Encounter(day, level, party, island, w, pool), player);
        });
        var wins = results.Where(x => x.result == "win").Select(x => x.shots).OrderBy(n => n).ToArray();
        int Count(string result) => results.Count(x => x.result == result);
        string winStats = wins.Length == 0 ? "— | — | —" : FormattableString.Invariant(
            $"{wins[wins.Length / 2]} | {wins.Average():F2} | {100.0 * wins.Count(n => n <= 3) / wins.Length:F1}%");
        string stage = day.HasValue ? $"第 {day} 天" : "雾林之主";
        // 12-13 (QX, battle 2.0): Weight by actual shot count so small wins cannot dominate the contact average. 建议
        double meanCombo = results.Sum(r => r.contacts) / (double)Math.Max(1, results.Sum(r => r.shots));
        return FormattableString.Invariant($"| {stage} | {level} | {party} | {wins.Length} | {Count("lose")} | {Count("flee")} | {Count("unfinished")} | {winStats} | {results.Average(x => x.bondUses):F3} | {meanCombo:F2} | {results.Length} |");
    }

    static void WriteTables(string tables)
    {
        const string begin = "<!-- gale-tables -->", end = "<!-- /gale-tables -->";
        // 12-13 (QX, battle 2.0): Keep this pass's check reports inside the worktree.
        string folder = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "../../art/raw/qxa_check"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "gale_balance_v2.md");
        string report = File.Exists(path) ? File.ReadAllText(path) : "# 乘风战斗平衡复测\n";
        string block = begin + "\n\n" + tables.Replace("\r\n", "\n") + "\n\n" + end;
        int first = report.IndexOf(begin, StringComparison.Ordinal), last = report.IndexOf(end, StringComparison.Ordinal);
        // Refresh the measured rows while preserving the notes written around them.
        string updated = first >= 0 && last > first
            ? report.Substring(0, first) + block + report.Substring(last + end.Length)
            : report.TrimEnd() + "\n\n" + block + "\n";
        if (updated != report) File.WriteAllText(path, updated);
    }

    [Test, Explicit] public void 乘风难度统计()
    {
        // Load Unity resources on the calling thread before running independent islands in parallel.
        var pool = GameData.Pets.Select(p => p.id).ToList();
        var stages = new[] { (1, 4, 1), (3, 5, 1), (5, 4, 1), (5, 5, 2), (5, 6, 1), (5, 6, 2),
            (8, 6, 3), (8, 7, 2), (10, 8, 2), (10, 8, 3), (12, 10, 3) };
        var table = new StringBuilder();
        foreach (var player in new[] { Player.Straight, Player.Aims, Player.Combo })
        {
            table.AppendLine($"## {player.ToString().ToLowerInvariant()}");
            table.AppendLine();
            // 12-13 (QX, battle 2.0): Expose contacts per shot alongside the unchanged turn-count columns.
            table.AppendLine("| 关卡 | 主宠 Lv | 出战宠数 | 胜 | 负 | 逃 | 未完 | 胜局中位发数 | 胜局平均发数 | ≤3 发占胜局 | 场均羁绊次数 | 每弹连击 | 场数 |");
            table.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
            foreach (var (day, level, party) in stages)
                table.AppendLine(MeasureRow(day, level, party, player, pool));
            if (player != Player.Aims)
                foreach (int level in new[] { 6, 8, 10 })
                    for (int party = 1; party <= 3; party++)
                        table.AppendLine(MeasureRow(null, level, party, player, pool));
            table.AppendLine();
        }
        string tables = table.ToString().TrimEnd();
        WriteTables(tables);
        UnityEngine.Debug.Log(tables);
    }

    // 12-13 (QX-A r3): Paired seeds share levels, starting positions and aim errors. Only the selected lid or strategy varies. 建议
    static GaleState Trial(int seed, string wild, bool relay = false)
    {
        var party = new List<PetInstance> { PetMath.CreateStarter("fox", 5, "lead") };
        if (relay) party.Add(PetMath.CreateStarter("fox", 5, "friend"));
        var b = Battle.Create(party, new List<PetInstance> { PetMath.CreateStarter(wild, 5, "wild") }, new List<ItemStack>(), () => .5);
        var g = Gale.Create(b, seed);
        if (relay)
        {
            // 12-13 (QX-A r3): The fixed pass lane measures the second tin's benefit, without credit for a direct hit. 建议
            g.field = new GaleField { radius = Gale.Radius, wind = g.field.wind };
            g.me.p = new GV(0, -3);
            g.team[1].p = new GV(0, -1);
            g.Foe.body.p = new GV(0, 1);
        }
        return g;
    }

    // 12-13 (QX-A r3): Every pull uses the shipped Preview, Shoot and WildActs. Failures are counted separately from winning turns. 建议
    static (int wins, int fled, double shots, double first) Batch(string row, int n = 200)
    {
        int wins = 0, fled = 0, shots = 0, first = 0;
        for (int i = 1; i <= n; i++)
        {
            bool shy = row.StartsWith("shy"), boss = row.StartsWith("boss");
            var g = boss ? Encounter(null, 5, 1, (i - 1) / 4, (i - 1) % 4, null) : Trial(i, shy ? "acorn" : "fox", row == "relay");
            if (row.StartsWith("clear")) g.Foe.shell = 0;
            var noise = new Mulberry32(61213 + i);
            bool? lid = row.EndsWith("closed") ? false : row.EndsWith("open") ? true : (bool?)null;
            int dry = 0; bool coached = false;
            while (g.turn < ShotLimit && g.b.over == null && !Gale.AllCalm(g))
            {
                float power = 1;
                GV dir = g.Foe.body.p - g.me.p;
                if (row == "relay" && g.turn == 0) dir = g.team[1].p - g.me.p;
                if (row == "shy-noise")
                {
                    dir = dir.Rotate((float)((noise.Next() * 2 - 1) * Math.PI / 15));
                    power = Gale.Clamp01(.85f * (.8f + .4f * (float)noise.Next()));
                }
                // 12-13 (QX-A r3): Keep the unaided search and first-route demo in separate cohorts.
                else if (row == "boss-ghost") dir = FollowRoute(g, out power);
                // Aims straight at the guardian and follows the dots, four degrees off at most, whenever the game shows them.
                else if (row == "boss-coached")
                {
                    coached |= dry >= Gale.HelpAfter;
                    if ((g.turn == 0 || coached) && (Gale.BreakRoute(g, out var shown) ?? Gale.WayRound(g, out shown)) != null) dir = shown;
                    dir = dir.Rotate((float)((noise.Next() * 2 - 1) * Math.PI / 45));
                }
                else if (row.EndsWith("route"))
                    dir = BestAim(g, Player.Combo, out power);
                var shot = Gale.Shoot(g, dir, power, lid);
                if (g.turn == 1) first += shot.calmTotal;
                dry = shot.calmTotal == 0 && !shot.hits.Exists(h => h.kind == "fogbreak") ? dry + 1 : 0;
                if (!Gale.AllCalm(g)) Gale.WildActs(g);
            }
            if (Gale.AllCalm(g)) { wins++; shots += g.turn; }
            if (g.b.over == "flee") fled++;
        }
        return (wins, fled, shots / (double)Math.Max(1, wins), first / (double)n);
    }

    // 12-13 (QX-A r3): Reproduce the director's two hundred ordinary and twenty route runs without a second battle implementation. 建议
    // 2026-12-23 (Claude): somebody who knows nothing but "aim at it" and follows the dots has to get through the fog lord.
    [Test] public void 雾主_只会直瞄的新手跟着光点也能通关()
    {
        var a = Batch("boss-coached", 40);
        UnityEngine.Debug.Log(FormattableString.Invariant($"[Shots] boss-coached n=40 win={a.wins} flee={a.fled} shots={a.shots:F3}"));
        Assert.GreaterOrEqual(a.wins, 36);
        Assert.LessOrEqual(a.shots, 20);
    }

    [Test, Explicit] public void 乘风第三轮实跑()
    {
        // 12-13 (QX-A r3): Pin the release targets to the same seed ranges and full episodes, including failures. 建议
        var runs = new Dictionary<string, (int wins, int fled, double shots, double first)>();
        foreach (var row in new[] { "shell-closed", "shell-open", "shell-auto", "clear-closed", "clear-open", "relay", "shy-noise", "shy-route", "boss-direct", "boss-route", "boss-ghost" })
        {
            int n = row == "boss-direct" ? 60 : row.StartsWith("boss") ? 20 : 200;
            var a = Batch(row, n);
            runs[row] = a;
            UnityEngine.Debug.Log(FormattableString.Invariant($"{row} n={n} win={a.wins} flee={a.fled} shots={a.shots:F3} first={a.first:F3}"));
        }
        // 12-13 (QX-A r3): Prevent a false improvement from counting only the survivors. 建议
        foreach (var row in new[] { "shell-closed", "shell-open", "shell-auto", "clear-closed", "clear-open", "relay" })
            Assert.AreEqual(200, runs[row].wins, row);
        Assert.Less(runs["shell-closed"].shots, runs["shell-open"].shots);
        Assert.GreaterOrEqual(runs["shell-closed"].shots - runs["shell-auto"].shots, .5);
        Assert.LessOrEqual(runs["clear-open"].shots, .85 * runs["clear-closed"].shots);
        Assert.That(runs["shy-noise"].fled, Is.InRange(20, 30));
        Assert.AreEqual(200, runs["shy-route"].wins);
        Assert.AreEqual(0, runs["boss-direct"].wins);
        Assert.GreaterOrEqual(runs["boss-route"].wins, 18);
        Assert.GreaterOrEqual(runs["boss-ghost"].wins, 18);
        Assert.That(runs["boss-ghost"].shots, Is.InRange(12d, 18d));
    }
}
