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
}
