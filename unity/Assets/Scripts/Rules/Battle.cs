// Shared battle state, wild group generation, field catching / stealth, and post-battle commit
// (docs/02, docs/23; Gale rules in Rules/Gale.cs).
// The battle works on copies of the pets; only Finish() writes results back to the game state (one commit).
using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Core;

namespace Lingmu.Rules
{
    public class Mon
    {
        public string uid, species, name, element, form;
        public int level, maxHp, hp, affection;
        public StatBlock stats;
        public List<string> skills;
        public bool bondUsed;
        public PetInstance src;                     // original instance (needed to keep a caught wild pet)
        public int Stat(string k) => k switch { "hp" => stats.hp, "atk" => stats.atk, "def" => stats.def, "spd" => stats.spd, _ => throw new ArgumentException(k) };
    }

    public class BattleSide { public List<Mon> mons; public int active; }

    public class BattleState
    {
        public Func<double> rng;
        public bool ambush;
        // 12-23 (Claude): the ride of the opening flight. A kind wind, a thin shell, a wild pet that only shivers; it pays one level and
        // leaves the day's first win, the counts of the guide and the purse alone. 建议
        public bool practice;
        public BattleSide me, foe;
        public List<ItemStack> inventory;                                  // copy; the real one changes on finish
        public Dictionary<string, int> used = new Dictionary<string, int>();   // item → count used in this battle
        public Dictionary<string, double> bait = new Dictionary<string, double>();   // foe uid → best bait multiplier
        public Dictionary<string, int> exp = new Dictionary<string, int>();   // my uid → exp earned
        public int clover;
        public List<string> defeated = new List<string>();
        public string caughtUid; public bool caughtFavourite;
        public string over;                                                // win | lose | flee | caught
        public BattleSide Side(string side) => side == "me" ? me : foe;
    }

    public class CaughtInfo { public string uid, name; public bool joined, shiny, duplicate; public int affection, stars; }
    public class BattleSummary
    {
        public string result; public int clover;
        // audit #28: two partners can share a display name, so keep the recipient on each reward row.
        public List<(string uid, string name, int amount)> exp = new List<(string, string, int)>();
        public List<(string uid, string name, int level)> levelUps = new List<(string, string, int)>();
        public CaughtInfo caught;
        public bool firstWin;   // the first battle won today: exp ×2
    }

    public static class Battle
    {
        public const int CloverPerLevel = 3;   // 【建议】 clover per KO = 3 × enemy level
        public const int QuickGap = 3;         // 「一键安抚」 when every wild pet is ≥ 3 levels below your leader

        // days 1–4 → 1, 5–9 → 2, 10+ → 3
        public static int WildGroupSize(int day) => day >= 10 ? 3 : day >= 5 ? 2 : 1;

        // the touched wild pet leads; companions are rolled from the island seed
        public static List<PetInstance> MakeWildGroup(string lead, int level, int islandSeed, int wildIndex, int day, IReadOnlyList<string> pool)
        {
            var r = new Mulberry32((long)islandSeed * 97 + (long)wildIndex * 131 + (long)day * 7);
            Func<double> rng = r.Next;
            var group = new List<PetInstance> { PetMath.CreatePet(lead, level, rng, uid: $"wild-{wildIndex}-0") };
            for (int i = 1; i < WildGroupSize(day); i++)
            {
                var sp = pool[(int)Math.Floor(rng() * pool.Count)];
                group.Add(PetMath.CreatePet(sp, PetMath.WildLevel(day, rng), rng, uid: $"wild-{wildIndex}-{i}"));
            }
            return group;
        }

        static Mon MakeMon(PetInstance inst)
        {
            var stats = PetMath.CalcStats(inst, true);
            var skills = PetMath.BattleSkills(inst);
            return new Mon
            {
                uid = inst.uid, species = inst.species, name = PetMath.DisplayName(inst), element = GameData.Species(inst.species).element, level = inst.level,
                stats = stats, maxHp = stats.hp, hp = inst.hp == null ? stats.hp : Math.Min(inst.hp.Value, stats.hp),
                skills = skills, affection = inst.affection, form = inst.form, src = inst,
            };
        }

        public static BattleState Create(List<PetInstance> party, List<PetInstance> enemies, List<ItemStack> inventory, Func<double> rng = null, bool ambush = false)
        {
            var mine = party.Select(MakeMon).ToList();
            var rnd = new Random();
            return new BattleState
            {
                rng = rng ?? rnd.NextDouble, ambush = ambush,
                me = new BattleSide { mons = mine, active = mine.FindIndex(m => m.hp > 0) },
                foe = new BattleSide { mons = enemies.Select(MakeMon).ToList(), active = 0 },
                inventory = inventory.Select(st => st.Clone()).ToList(),
            };
        }

        public static bool CanStart(IEnumerable<PetInstance> party) => party.Any(p => p.hp == null || p.hp > 0);
        public static Mon Active(BattleState b, string side) { var s = b.Side(side); return s.mons[s.active]; }

        // damage preview without randomness (used by wild pet charges in Gale)
        public static int ExpectedDamage(Mon attacker, Mon defender, string skillId)
        {
            var s = GameData.Skill(skillId);
            if (s.power == 0) return 0;
            return PetMath.CalcDamage(s.power, attacker.Stat("atk"), defender.Stat("def"), Elements.Multiplier(s.element, defender.element), 1, PetMath.AvgLevel(attacker.level, defender.level));
        }

        // one commit at the end (docs/02 第 4 节 5–6)
        public static BattleSummary Finish(GameState s, BattleState b, string wildId = null)
        {
            if (b.practice) return FinishPractice(s, b);
            var summary = new BattleSummary { result = b.over, clover = b.clover };
            // the first battle won each day: double exp (flags.firstWinDay remembers the day)
            if ((b.over == "win" || b.over == "caught") && s.flags.firstWinDay != s.day) { s.flags.firstWinDay = s.day; summary.firstWin = true; }
            if (b.over != "flee") Guide.Bump(s, "battles");
            if (b.over == "caught") Guide.Bump(s, "catches");
            if (b.over == "win" || b.over == "caught") { Guide.Bump(s, "wins"); PetCare.BondFromBattle(s); }
            foreach (var m in b.me.mons)
            {
                var inst = s.Pet(m.uid);
                if (inst == null) continue;
                inst.hp = m.hp >= m.maxHp ? (int?)null : m.hp;
                int gained = (b.exp.TryGetValue(m.uid, out var g) ? g : 0) * (summary.firstWin ? PetMath.FirstWinExpMult : 1);
                if (gained > 0)
                {
                    int ups = PetMath.GainExp(inst, gained);
                    summary.exp.Add((m.uid, m.name, gained));
                    if (ups > 0) summary.levelUps.Add((m.uid, m.name, inst.level));
                }
            }
            foreach (var kv in b.used) Inventory.RemoveItem(s.inventory, kv.Key, kv.Value);
            s.clover += b.clover;
            if (b.over == "caught" && b.caughtUid != null)
            {
                var mon = b.foe.mons.Find(m => m.uid == b.caughtUid);
                summary.caught = AddCaughtPet(s, mon.src, mon.name, mon.hp >= mon.maxHp ? (int?)null : mon.hp, b.caughtFavourite);
            }
            if ((b.over == "win" || b.over == "caught") && wildId != null && s.expedition != null && !s.expedition.changes.pets.Contains(wildId)) s.expedition.changes.pets.Add(wildId);
            return summary;
        }

        // One level, up to the one that brings the third skill: something to look at on the card, and worth nothing the second time.
        static BattleSummary FinishPractice(GameState s, BattleState b)
        {
            var summary = new BattleSummary { result = b.over };
            foreach (var m in b.me.mons)
            {
                var inst = s.Pet(m.uid); if (inst == null || b.over != "win" || inst.level >= PetMath.Skill3Level) continue;
                int gained = Math.Max(0, PetMath.ExpToNext(inst.level) - inst.exp);
                int ups = PetMath.GainExp(inst, gained); summary.exp.Add((m.uid, m.name, gained));
                if (ups > 0) summary.levelUps.Add((m.uid, m.name, inst.level));
            }
            return summary;
        }

        // a caught wild pet joins the player: new uid, dex, party if there is room
        public static CaughtInfo AddCaughtPet(GameState s, PetInstance src, string name = null, int? hp = null, bool favourite = false)
        {
            int n = s.pets.Count; string uid;
            do uid = $"pet-{src.species}-{ToBase36(n++)}"; while (s.pets.Any(p => p.uid == uid));
            var inst = src.Clone();
            inst.uid = uid; inst.hp = hp; inst.affection = PetMath.AffectionOnCatch(favourite);
            s.pets.Add(inst);
            bool duplicate = s.pets.Any(p => p.species == src.species && p.uid != uid);
            Growth.DexCatch(s, inst);
            bool joined = s.party.Count < SaveRules.PartyMax;
            if (joined) s.party.Add(uid);
            return new CaughtInfo { uid = uid, name = name ?? PetMath.DisplayName(inst), joined = joined, affection = inst.affection, stars = inst.stars, shiny = inst.shiny, duplicate = duplicate };
        }

        public static string ToBase36(int n)
        {
            const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
            if (n == 0) return "0";
            var sb = new System.Text.StringBuilder();
            while (n > 0) { sb.Insert(0, digits[n % 36]); n /= 36; }
            return sb.ToString();
        }

        // ---------- field catch (T45): throw a net without a battle ----------
        public class FieldCatchResult : Res { public bool caught; public double rate; public BattleSummary summary; }

        // the very first catch of a save always works (docs/20: the first net of the tutorial never fails)
        public static double FieldRate(GameState s, string species, string netId, string stealth) => Guide.Stat(s, "catches") == 0 ? 1
            : Math.Min(PetMath.CatchCap, Stealth.FieldCatchRate(species, netId, stealth) + MissBonus(s, species));
        // 12-23 (Claude, numbers review): a full-health pet behind a grass net is a 26-38% throw even from the back, and a miss gave nothing. Every miss
        // on a species makes the next throw at it 12 points better, four times at most; a catch starts over. The rate on the button shows it.
        public const double MissStep = .12; public const int MissMax = 4;
        public static double MissBonus(GameState s, string species) => MissStep * Math.Min(MissMax, Guide.Stat(s, "miss." + species));

        // stealth: seen | unaware | back. One net is used whether it works or not; the leader gets the catch exp.
        public static FieldCatchResult FieldCatch(GameState s, PetInstance wild, string netId, string stealth, double roll, string wildId = null)
        {
            if (GameData.Item(netId)?.netMult == null || Inventory.CountOf(s.inventory, netId) < 1) return new FieldCatchResult { reason = "no-net" };
            Inventory.RemoveItem(s.inventory, netId, 1);
            Growth.DexSee(s, wild.species);
            Guide.Bump(s, "throws");
            double rate = FieldRate(s, wild.species, netId, stealth);
            if (!PetMath.CatchSucceeds(rate, roll))
            {
                if (Guide.Stat(s, "miss." + wild.species) < MissMax) Guide.Bump(s, "miss." + wild.species);
                return new FieldCatchResult { ok = true, caught = false, rate = rate };
            }
            Guide.Stats(s).Remove("miss." + wild.species);
            Guide.Bump(s, "catches");
            Guide.Bump(s, "fieldCatches");
            if (stealth == "back") Guide.Bump(s, "backCatches");
            var summary = new BattleSummary { result = "caught" };
            var lead = s.party.Count > 0 ? s.Pet(s.party[0]) : null;
            if (lead != null)
            {
                int amount = PetMath.ExpForKO(wild.level);
                int ups = PetMath.GainExp(lead, amount);
                summary.exp.Add((lead.uid, PetMath.DisplayName(lead), amount));
                if (ups > 0) summary.levelUps.Add((lead.uid, PetMath.DisplayName(lead), lead.level));
            }
            summary.caught = AddCaughtPet(s, wild, null, null, false);
            if (wildId != null && s.expedition != null && !s.expedition.changes.pets.Contains(wildId)) s.expedition.changes.pets.Add(wildId);
            return new FieldCatchResult { ok = true, caught = true, rate = rate, summary = summary };
        }
    }

    // sneaking up on wild pets (stealth.js). Distances in web px (1 tile = 48 px) so the numbers match the docs.
    public static class Stealth
    {
        public static readonly Dictionary<string, string> Temper = new Dictionary<string, string> { { "acorn", "shy" }, { "shark", "bold" }, { "pup", "shy" }, { "fox", "bold" }, { "starbear", "shy" }, { "shadecat", "shy" } };
        public static string TemperOf(string sp) => Temper.TryGetValue(sp, out var t) ? t : "shy";

        public const double Radius = 168, Front = 0.6, Side = 0.3, Back = 0.12, Sneak = 0.45, Cover = 0.5, Night = 0.7, Decay = 0.3, Look = 0.5;
        public const double FrontAngle = Math.PI / 3, BackAngle = Math.PI * 2 / 3;
        public const double ThrowRange = 120, CoverRange = 34, SneakPush = 0.6;
        public static readonly Dictionary<string, double> StealthMult = new Dictionary<string, double> { { "seen", 1 }, { "unaware", 1.5 }, { "back", 2.5 } };
        public static readonly Dictionary<string, string> StealthNames = new Dictionary<string, string> { { "seen", "发现你了" }, { "unaware", "没发现你" }, { "back", "背对着你" } };

        // angle (0..π) between where the pet faces and the direction from the pet to the player
        public static double AngleFromFacing(double fx, double fy, double dx, double dy)
        {
            double fl = Math.Sqrt(fx * fx + fy * fy), dl = Math.Sqrt(dx * dx + dy * dy);
            if (fl == 0) fl = 1; if (dl == 0) dl = 1;
            double cos = (fx * dx + fy * dy) / (fl * dl);
            return Math.Acos(Math.Max(-1, Math.Min(1, cos)));
        }

        // one update of the notice meter (0–1)
        public static double NoticeStep(double meter, double dist, double angle, double dt, bool sneaking = false, bool covered = false, bool dark = false)
        {
            if (dist > Radius) return Math.Max(0, meter - Decay * dt);
            double rate = angle < FrontAngle ? Front : angle <= BackAngle ? Side : Back;
            rate *= 1 + (Radius - dist) / Radius;     // ×1 at the edge … ×2 right next to it
            if (sneaking) rate *= Sneak;
            if (covered) rate *= Cover;
            if (dark) rate *= Night;
            return Math.Min(1, meter + rate * dt);
        }

        public static string StealthOf(double meter, double angle) => meter >= 1 ? "seen" : angle > BackAngle ? "back" : "unaware";

        // the pet is at full health, so only the net and stealth help
        public static double FieldCatchRate(string speciesId, string netId, string stealth)
        {
            double b = PetMath.CatchRate(GameData.Species(speciesId).catchRate, 1, 1, GameData.Item(netId)?.netMult ?? 0);
            return Math.Min(PetMath.CatchCap, b * (StealthMult.TryGetValue(stealth, out var m) ? m : 1));
        }

        public static string PickNet(List<ItemStack> inv) => new[] { "item_net_grass", "item_net_vine" }.FirstOrDefault(id => inv.Any(st => st.id == id && st.count > 0));
    }
}
