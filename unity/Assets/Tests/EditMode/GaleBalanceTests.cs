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

    static int AimsScore(GaleState g, GaleShot shot)
    {
        // Keep the original preview player's estimate, including its use of the active pet for every body hit.
        int score = 0;
        foreach (var h in shot.hits.Where(h => h.kind == "body"))
        {
            var foe = g.foes[h.index];
            if (foe.Done) continue;
            score += Gale.CalmGain(h.speed, h.banks, h.downwind, g.Pet.level, foe.mon.level,
                Gale.ElementFactor(g.Pet.element, foe.mon.element));
        }
        return score;
    }

    static (int score, bool pickupOrBump, bool lit) ComboScore(GaleState g, GaleShot shot)
    {
        // Boss previews record each slot's pickups. In ordinary battles TakeOrbs checks the mover's sampled path.
        var pickups = shot.orbsTaken;
        if (!g.Boss && g.orbs.Count > 0)
        {
            pickups = new List<GaleOrbTake>();
            foreach (var orb in g.orbs)
            {
                int frame = shot.path.FindIndex(p => (p - orb.p).Len < Gale.PetR + Gale.OrbR);
                if (frame >= 0) pickups.Add(new GaleOrbTake { t = frame * Gale.Dt, orb = orb });
            }
        }

        var missing = g.foes.Select(f => f.Done ? 0 : Gale.CalmMax - f.calm).ToArray();
        var spentThrough = Enumerable.Repeat(-1f, g.team.Count).ToArray();
        int score = 0;
        foreach (var h in shot.hits)
        {
            if (h.kind == "fogbreak") { score += 12; continue; }
            if (h.kind != "body" || h.blocked || missing[h.index] == 0) continue;

            // FinishShot sets h.combo from h.by after the preview. Attribute the hit to the same pet here.
            bool combo = h.by >= 0;
            int slot = combo ? h.by : g.b.me.active;
            var pet = g.b.me.mons[slot];
            var foe = g.foes[h.index].mon;
            int gain = Gale.CalmGain(h.speed, h.banks, h.downwind, pet.level, foe.level,
                Gale.ElementFactor(pet.element, foe.element), Gale.SkillBonuses(pet, foe.element).calmMult);
            if (combo) gain = (int)Math.Round(gain * Gale.ComboBonus);
            foreach (var take in pickups)
                if (take.by == h.by && take.t > spentThrough[slot] && take.t <= h.t) gain += Gale.OrbCalm;
            spentThrough[slot] = h.t;
            if (g.Boss) gain = (int)Math.Round(gain * Gale.BossCalmFactor);

            gain = Math.Min(gain, missing[h.index]);
            missing[h.index] -= gain;
            score += gain;
        }
        return (score, pickups.Count > 0 || shot.hits.Any(h => h.kind == "mate"),
            g.Boss && g.fog.Count > 0 && shot.litAt.Any(t => t >= 0));
    }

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
                var score = player == Player.Combo ? ComboScore(g, shot) : (AimsScore(g, shot), false, false);
                if (score.CompareTo(bestScore) <= 0) continue;
                bestScore = score;
                best = dir;
                power = pull;
            }
        return best;
    }

    static bool RideTowardNearest(GaleState g)
    {
        var start = g.me.p;
        var target = g.foes.Where(f => !f.Done).OrderBy(f => (f.body.p - start).Len2).First().body.p;
        var stroke = new[] { start, target, target + (target - start).Norm * 4 };
        return Gale.RideRail(g, stroke) != null; // RideRail calls TraceRail to clip length and rim.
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

    static (string result, int shots, int bondUses) Play(GaleState g, Player player)
    {
        int bondUses = 0;
        while (g.b.over == null && !Gale.AllCalm(g) && g.turn < ShotLimit)
        {
            if (player == Player.Combo && g.bond == Gale.BondMax && RideTowardNearest(g))
                bondUses++;
            else
            {
                float power = 1;
                var dir = player == Player.Straight ? g.Foe.body.p - g.me.p : BestAim(g, player, out power);
                Gale.Shoot(g, dir, power);
            }
            if (g.b.over == null && !Gale.AllCalm(g)) Gale.WildActs(g);
        }
        return (Gale.AllCalm(g) ? "win" : g.b.over ?? "unfinished", g.turn, bondUses);
    }

    static string MeasureRow(int? day, int level, int party, Player player, IReadOnlyList<string> pool)
    {
        var results = new (string result, int shots, int bondUses)[Islands * EncountersPerIsland];
        Parallel.For(0, Islands, island =>
        {
            for (int w = 0; w < EncountersPerIsland; w++)
                results[island * EncountersPerIsland + w] = Play(Encounter(day, level, party, island, w, pool), player);
        });
        var wins = results.Where(x => x.result == "win").Select(x => x.shots).OrderBy(n => n).ToArray();
        int Count(string result) => results.Count(x => x.result == result);
        string winStats = wins.Length == 0 ? "— | — | —" : FormattableString.Invariant(
            $"{wins[wins.Length / 2]} | {wins.Average():F2} | {100.0 * wins.Count(n => n <= 3) / wins.Length:F1}%");
        string stage = day.HasValue ? $"第 {day} 天" : "雾林之主";
        return FormattableString.Invariant($"| {stage} | {level} | {party} | {wins.Length} | {Count("lose")} | {Count("flee")} | {Count("unfinished")} | {winStats} | {results.Average(x => x.bondUses):F3} | {results.Length} |");
    }

    static void WriteTables(string tables)
    {
        const string begin = "<!-- gale-tables -->", end = "<!-- /gale-tables -->";
        string folder = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "../../art/raw/balance"));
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
            table.AppendLine("| 关卡 | 主宠 Lv | 出战宠数 | 胜 | 负 | 逃 | 未完 | 胜局中位发数 | 胜局平均发数 | ≤3 发占胜局 | 场均羁绊次数 | 场数 |");
            table.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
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
