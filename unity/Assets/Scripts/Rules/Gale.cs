// 「乘风」 battle rules (docs/23, phase 1 feel prototype): instead of picking skills from a menu, you pull your pet back like a
// slingshot and let go. The island wind bends its path, it bounces off rocks and the arena's stone rim, and every bump into
// the wild pet is a soft, friendly one that raises its 安心 (calm). A wild pet has no HP bar: calm it to 100 and draw a circle
// round it to take it home. Your pet's 活力 is its HP: a bold wild pet charges back and tires it out.
//
// Pure C#, no Unity: a small 2D world on the arena floor (metres; x to the right of the screen, y away from the camera),
// stepped at a fixed rate so the aiming line shows exactly the path the shot will take. The view replays the recorded
// path. Numbers marked 【建议】 are first guesses for the feel test, to be tuned with players.
using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Core;

namespace Lingmu.Rules
{
    public struct GV
    {
        public float x, y;
        public GV(float x, float y) { this.x = x; this.y = y; }
        public static GV operator +(GV a, GV b) => new GV(a.x + b.x, a.y + b.y);
        public static GV operator -(GV a, GV b) => new GV(a.x - b.x, a.y - b.y);
        public static GV operator -(GV a) => new GV(-a.x, -a.y);
        public static GV operator *(GV a, float k) => new GV(a.x * k, a.y * k);
        public static GV operator *(float k, GV a) => new GV(a.x * k, a.y * k);
        public float Len => (float)Math.Sqrt(x * x + y * y);
        public float Len2 => x * x + y * y;
        public GV Norm { get { float l = Len; return l > 1e-6f ? new GV(x / l, y / l) : new GV(0, 0); } }
        public static float Dot(GV a, GV b) => a.x * b.x + a.y * b.y;
        public static float Cross(GV a, GV b) => a.x * b.y - a.y * b.x;
        public GV Rotate(float rad) { float c = (float)Math.Cos(rad), s = (float)Math.Sin(rad); return new GV(x * c - y * s, x * s + y * c); }
        public override string ToString() => $"({x:0.00}, {y:0.00})";
    }

    public class GaleRock { public GV p; public float r; }
    public class GaleOrb { public GV p; }
    public class GaleOrbTake { public float t; public GaleOrb orb; public int heal, by = -1; }

    // something that moves on the arena floor: my pet or a wild pet
    public class GaleBody { public GV p, v; public float r, mass = 1; public string kind; }

    public class GaleField
    {
        public float radius;                                   // the stone rim: bodies bounce off it
        public List<GaleRock> rocks = new List<GaleRock>();
        // 12-13 (QX, battle 2.0): Separate lists keep every seeded rock and its replay index intact.
        public readonly List<GaleRock> bumpers = new List<GaleRock>();
        public readonly List<GV> wisps = new List<GV>();
        public GV wind;                                        // m/s², pushes a moving body along
    }

    public class GaleFoe
    {
        public Mon mon; public GaleBody body; public string temper;   // bold | shy (Stealth.Temper) | boss
        public int calm; public bool rewarded, fled, snacked;
        // 12-13 (QX, battle 2.0): A broken shell postpones the next action, including a shy escape.
        public int shell, shellMax, countdown, skipped;
        public bool dazed;
        internal float aimOffset;
        public bool Calm => calm >= Gale.CalmMax;
        public bool Done => Calm || fled;
    }

    public class GaleHit
    {
        public float t; public string kind;                    // 12-04 (WP-2C): "mate" gets its own replay effect.
        public int index;                                      // 12-04 (WP-2C): mate targets keep their party slot for replay.
        public GV at, normal; public float speed;              // contact point, its normal, approach speed (m/s)
        public int banks;                                      // rock / rim bounces before this contact in this shot
        public bool downwind;                                  // moving with the wind when it touched
        public int calm;                                       // calm the wild pet gained (my shots)
        public float eff = 1;                                  // elemental effectiveness (1.35 / 0.75 / 1)
        public int heal;                                       // passive skill vigor restored on hit
        public int vigor;                                      // 活力 my pet lost (a wild pet's charge)
        public bool bondSaved;                                 // affection >= 100 endured fatal charge at 1 HP
        public string skillNote;                               // passive skill triggered on hit
        public bool calmed;                                    // this touch filled the wild pet's calm
        public int orb;                                        // 12-04 (WP-2C): replay labels the light's share separately.
        public int by = -1;                                    // 12-04 (WP-2C): a partner's contacts keep its party slot.
        public bool combo;
        // 12-13 (QX, battle 2.0): A replay reads the contact, never the already resolved end state.
        public int cracked, shellLeft;
        public bool broke, halved;
        public string element;
        public GV centre;
        public float radius;
        public bool rail;                                      // 12-05 (WP-2C): only the rider earns the rail multiplier.
        public GaleBody fog; public bool blocked;              // 12-05 (WP-3B): replay the shield as it was at contact.
    }

    public class GaleShot
    {
        public GaleBody mover; public bool mine;
        // A drag predicts all bodies at 120 Hz. Reserve the first two seconds without changing the replay length.
        internal const int TraceCapacity = 256;
        public List<GV> path = new List<GV>(TraceCapacity);                // mover position every step
        public List<List<GV>> others = new List<List<GV>>();  // every other body, every step
        public List<List<GV>> partners = new List<List<GV>>(); // 12-04 (WP-2C): party slots stay aligned through replay.
        public List<GaleHit> hits = new List<GaleHit>();
        public List<GaleOrbTake> orbsTaken = new List<GaleOrbTake>();
        public List<GaleOrb> orbsMade = new List<GaleOrb>();
        public float[] litAt;                                  // 12-05 (WP-3B): light belongs to a party slot for this shot.
        public float duration;
        public GV end;
        // 12-13 (QX, battle 2.0): The selected lid stays fixed through every relay of this shot.
        public bool open;
        // 12-13 (QX-A r3): Count paid elemental contacts separately from touches.
        public int combo, banks, cracked, relays, calmTotal, orbs, relayHits;
    }

    public class GaleState
    {
        public BattleState b;
        public GaleField field;
        public List<GaleBody> team = new List<GaleBody>();
        public GaleBody me => team[b.me.active];
        public List<GaleFoe> foes = new List<GaleFoe>();
        public List<GaleOrb> orbs = new List<GaleOrb>();
        public List<GaleBody> fog;
        // 12-13 (QX-A r3): Keep the veil cycle independent of the shell.
        public int bossStep;
        public int refills;   // veils the guardian has put back so far (RefillMax)
        public bool Boss => fog != null;
        public int turn;                                       // my shots so far
        public int bond;
        public int seed;
        public Mulberry32 rng;
        public string note;                                    // what the last wild turn did (for the hint line)
        public Mon Pet => Battle.Active(b, "me");
        public GaleFoe Foe => foes.FirstOrDefault(f => !f.Done) ?? foes.FirstOrDefault(f => !f.fled) ?? foes[0];
    }

    public static class Gale
    {
        // ---- the arena and the feel 【建议】 ----
        public const float Radius = 5.2f;                      // stone rim (m)
        public const float PetR = .56f, FoeR = .6f, FoeMass = 1.6f;   // pets stand ~1.4 m tall on the arena (World/GaleArena)
        public const float Dt = 1f / 120;
        public const float MinLaunch = 3.5f, MaxLaunch = 13.5f; // m/s at no pull / full pull
        public const float Drag = .78f;                        // per second, ∝ speed
        public const float Roll = 1.1f;                        // m/s², constant friction while moving
        public const float WindFade = 3.2f;                    // the wind carries a body fully above this speed, less as it slows
        public const float StopSpeed = .3f, MaxTime = 4.5f;
        public const float RockBounce = .86f, RimBounce = .8f, BodyBounce = .72f;
        public const float WindMin = 2.0f, WindMax = 3.4f;     // m/s²
        public const float WindTurn = .45f;                    // the wind veers up to this many radians between turns

        // ---- calm 【建议】: a typical clever shot (downwind, one bank) gives ~45, a plain straight bump ~20 ----
        public const int CalmMax = 100;
        // 12-13 (QX-A r3): Faster lit tins leave longer openings after a break. Keep a multi-shot calm phase. 建议
        public const float BossR = 1.15f, BossCalmFactor = .30f;
        public const float BeamLength = 4.2f, BeamAngle = 50f;   // 12-05: 3.2 m never reached the centre lane - 12/2160 straight-shot wins (GaleBalanceTests)
        public static readonly GV BeamDir = new GV(1, 1).Norm, BeamApex = -BeamDir * Radius;
        const string BossUid = "lighthouse-starbear";
        public const float CalmBase = 18;
        public const float BankBonus = .4f; public const int BankCap = 3;
        public const float DownwindBonus = 1.3f;
        // 12-13 (QX-A r3): Add an elemental assist to the existing link multiplier. 建议
        public const float RelayBonus = 1.20f, ComboBonus = 1.25f * RelayBonus, RelaySpeed = .6f;
        public const int BondMax = 3;
        public const float RailLength = 9f, RailSpeed = 9f, RailBonus = 1.5f;
        public const float RailStartRadius = 1.2f;
        const float RailMateSpeed = 8f, RailEpsilon = .00001f;
        public const float SuperElementBonus = 1.35f, WeakElementFactor = .75f;
        public const int SnackCalmBase = 25, SnackCalmFavourite = 45;
        public const float PracticeWind = 1.2f;
        public const int AmbushCalm = 30;                      // walked into a pet that had not noticed you
        public const int CalmFriendly = 60;                    // from here a wild pet stops charging / running, vine net works
        public const float ChargeSpeed = 8.5f;
        public const float ChargeSoft = .6f;                   // a charge tires your pet less than a skill used to hurt it
        // 12-13 (QX-A r3): Allow one extra turn per additional foe, excluding skips. 建议
        public const int ShyPatience = 4, VeilMax = 3;
        // 12-13 (QX-A r3): A wary shy pet tolerates short, repeated contacts. Snacks, orbs and team skills bypass this cap. 建议
        public const int ShyContact = 12;

        public const int OrbMax = 2, OrbCalm = 10;
        public const float OrbR = .32f, OrbHeal = .08f, OrbGap = .75f;

        // 12-13 (QX, battle 2.0): Separate entry speed from calm and preserve the original bank cap. 建议
        public const int BoldShell = 3, ShyShell = 2, BreakCalm = 15, ChargeTurns = 2, WispCalm = 4;
        // 12-13 (QX-A r3): Trade a little reach for stronger comfort after breaking the shell. 建议
        public const float OpenSpeed = .96f, OpenCalm = 1.55f, BumperR = .38f, BumperBounce = 1.15f, WispR = .26f, RelayR = 1.45f;

        // 12-13 (QX-A r3): Re-form each mask at its original location. 建议
        static GaleBody Veil(GaleFoe foe, int i) => new GaleBody { kind = "fog", p = foe.body.p +
            new GV(0, 1.9f).Rotate(i * (float)(Math.PI * 2 / VeilMax)), r = .55f, mass = 99 };
        public struct SnackResult { public bool ok, fav, halved; public int calm; public string reason; }

        public static int Seed(string foeUid, int day)
        {
            unchecked { int h = day * 7919; foreach (char c in foeUid ?? "") h = h * 31 + c; return h & 0x7fffffff; }
        }

        // a battle made from the ordinary BattleState (party, the wild group, the bag), so finishing it goes through
        // Battle.Finish like before: exp, clover, the caught pet joining, the island remembering the pet is gone
        public static GaleState Create(BattleState b, int seed) => CreateField(b, seed, false);

        public static PetInstance BossPet(int partyLevel)
        {
            var pet = PetMath.CreateStarter("starbear", partyLevel + 3, BossUid);
            pet.level = partyLevel + 3;   // 12-05 (WP-3B): a level-30 party still meets a level-33 guardian.
            return pet;
        }

        public static bool IsBossBattle(BattleState b) => b?.foe?.mons?.Count == 1 && b.foe.mons[0].uid == BossUid;

        public static GaleState CreateBoss(BattleState b, int seed)
        {
            int level = b.me.mons.Max(m => m.level);
            if (!IsBossBattle(b) || b.foe.mons[0].level != level + 3 || b.foe.mons[0].species != "starbear")
                b.foe = Battle.Create(new List<PetInstance>(), new List<PetInstance> { BossPet(level) }, new List<ItemStack>()).foe;
            b.foe.active = 0; b.foe.mons[0].name = "雾林之主"; b.ambush = false;
            return CreateField(b, seed, true);
        }

        static GaleState CreateField(BattleState b, int seed, bool boss)
        {
            var rng = new Mulberry32(seed);
            var g = new GaleState { b = b, seed = seed, rng = rng, field = new GaleField { radius = Radius } };
            float a = (float)(rng.Next() * Math.PI * 2);
            g.field.wind = new GV(1, 0).Rotate(a) * (WindMin + (float)rng.Next() * (WindMax - WindMin));
            if (b.practice) g.field.wind = new GV(0, PracticeWind);      // from behind, towards the wild pet
            var start = new GV(0, -Radius * .58f); float offset = -1.5f;
            for (int i = 0; i < b.me.mons.Count; i++)
            {
                var p = start;
                if (i != b.me.active) { p += new GV(offset, 0); offset = 1.5f; }
                g.team.Add(new GaleBody { p = p, r = b.me.mons[i].hp > 0 ? PetR : 0 });
            }
            int count = b.foe.mons.Count;
            for (int i = 0; i < count; i++)
            {
                var mon = b.foe.mons[i];
                GV pos = count == 1 ? new GV(0, Radius * .34f)
                    : count == 2 ? new GV(i == 0 ? -1.65f : 1.65f, Radius * .32f)
                    : new GV(0, Radius * .44f).Rotate((i - (count - 1) * .5f) * .85f);
                g.foes.Add(new GaleFoe { mon = mon, temper = Stealth.TemperOf(mon.species), calm = b.ambush ? AmbushCalm : 0,
                    body = new GaleBody { p = pos, r = FoeR, mass = FoeMass } });
            }
            if (boss)
            {
                var foe = g.foes[0]; foe.temper = "boss";
                foe.body.p = new GV(0, Radius * .30f); foe.body.r = BossR; foe.body.mass = 4;
                b.rng = rng.Next; g.fog = new List<GaleBody>();
                // 12-13 (QX-A r3): The first cast follows the player's next shot. 建议
                foe.countdown = 1;
                for (int i = 0; i < VeilMax; i++) g.fog.Add(Veil(foe, i));
            }
            PlaceRocks(g);
            // 12-04 (WP-2C): fitting partners around the finished field keeps every rock draw intact.
            foreach (var mate in g.team)
                if (mate != g.me && mate.r > 0 && Overlaps(g, mate.p, mate.r, mate)) mate.p = FreeSpot(g, mate.p, mate.r, mate);
            // 12-13 (QX, battle 2.0): The guardian uses only lighthouse fog.
            if (!boss) foreach (var foe in g.foes)
            {
                bool shy = foe.temper == "shy";
                foe.shell = foe.shellMax = b.practice ? 1 : shy ? ShyShell : BoldShell;
                foe.countdown = shy ? Patience(g, foe) : ChargeTurns;
            }
            PlaceExtras(g);
            return g;
        }

        // 12-13 (QX, battle 2.0): An independent stream leaves wind, rocks and hops untouched. Keep the opening lane free of caps. 建议
        static void PlaceExtras(GaleState g)
        {
            // 12-13 (QX, battle 2.0): Independent layout salts keep the original day-eight lighthouse firing lane and wind stream free. 建议
            var rng = new Mulberry32(g.seed ^ (g.Boss ? 0x514175 : 0x514158));
            var f = g.field;
            int wisps = g.Boss ? 0 : 3 + (int)(rng.Next() * 3);
            for (int i = 0; i < 2 + wisps; i++)
            {
                bool cap = i < 2;
                float r = cap ? BumperR : WispR;
                for (int attempt = 0; attempt < 512; attempt++)
                {
                    float reach = (float)Math.Sqrt(rng.Next()) * (f.radius - r - .48f);
                    var p = new GV(0, reach).Rotate((float)(rng.Next() * 2 * Math.PI));
                    if (Overlaps(g, p, r + .20f, null) || NearExtra(f, p, r + .36f) ||
                        g.orbs.Any(o => (o.p - p).Len < OrbR + r + .2f)) continue;
                    if (cap && g.foes.Any(foe =>
                    {
                        var lane = foe.body.p - g.me.p;
                        return (g.me.p + lane * Clamp01(GV.Dot(p - g.me.p, lane) / lane.Len2) - p).Len < r + PetR + .22f;
                    })) continue;
                    if (cap) f.bumpers.Add(new GaleRock { p = p, r = r });
                    else f.wisps.Add(p);
                    break;
                }
            }
        }

        // 12-13 (QX, battle 2.0): Apply the same clearance when a new light appears after a bank.
        static bool NearExtra(GaleField f, GV p, float r) =>
            f.bumpers.Any(b => (p - b.p).Len < b.r + r) || f.wisps.Any(w => (p - w).Len < WispR + r);

        // 3–4 rocks, away from the rim, the pets and each other, and never all in one half
        static void PlaceRocks(GaleState g)
        {
            var rng = g.rng; int want = 3 + (int)(rng.Next() * 2);
            for (int tries = 0; tries < 400 && g.field.rocks.Count < want; tries++)
            {
                float r = .42f + (float)rng.Next() * .3f;
                float ang = (float)(rng.Next() * Math.PI * 2), dist = (float)Math.Sqrt(rng.Next()) * (Radius - r - 1.0f);
                var p = new GV(0, dist).Rotate(ang);
                if ((p - g.me.p).Len < r + PetR + 1.3f) continue;
                if (g.foes.Any(f => (p - f.body.p).Len < r + FoeR + 1.2f)) continue;
                if (g.Boss && g.fog.Any(f => (p - f.p).Len < r + f.r + .1f)) continue;
                if (g.field.rocks.Any(o => (p - o.p).Len < r + o.r + 1.25f)) continue;
                // keep the straight lane from my pet to each wild pet open on the first turn
                if (g.foes.Any(f =>
                {
                    var lane = f.body.p - g.me.p; float t = Clamp01(GV.Dot(p - g.me.p, lane) / lane.Len2);
                    return (g.me.p + lane * t - p).Len < r + .75f;
                })) continue;
                g.field.rocks.Add(new GaleRock { p = p, r = r });
            }
        }

        public static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
        public static GV LaunchVelocity(GV dir, float power) => dir.Norm * (MinLaunch + (MaxLaunch - MinLaunch) * Clamp01(power));

        // ---- the simulation ----
        // Moves `mover` from its place with velocity `launch` until it stops. `others` can be shoved. Works on copies.
        // 12-13 (QX, battle 2.0): Keep wild charges on their original friction and soft impulse.
        public static GaleShot Simulate(GaleField f, GaleBody mover, IList<GaleBody> others, GV launch, float maxTime = MaxTime, bool tin = false)
        {
            var m = new GaleBody { p = mover.p, v = launch, r = mover.r, mass = mover.mass };
            var bodies = others.Select(o => new GaleBody { p = o.p, v = new GV(0, 0), r = o.r, mass = o.mass }).ToList();
            var shot = new GaleShot { mover = m };
            foreach (var _ in bodies) shot.others.Add(new List<GV>(GaleShot.TraceCapacity));
            int banks = 0; var lastTouch = new float[bodies.Count]; for (int i = 0; i < lastTouch.Length; i++) lastTouch[i] = -9;
            var windDir = f.wind.Norm;
            float t = 0;
            void Record() { shot.path.Add(m.p); for (int i = 0; i < bodies.Count; i++) shot.others[i].Add(bodies[i].p); }
            Record();
            while (t < maxTime)
            {
                // 12-13 (QX, battle 2.0): Pickups and collisions in one tick share exactly the same timestamp.
                t = shot.path.Count * Dt;
                // 12-13 (QX, battle 2.0): One obstacle solver for solo, relay and charge.
                RollPet(f, m, shot, t, -1, ref banks, tin);
                // shoved bodies slide a little and stop quickly
                foreach (var o in bodies)
                {
                    if (o.v.Len2 < 1e-4f) { o.v = new GV(0, 0); continue; }
                    o.v = o.v * (float)Math.Max(0, 1 - 5.5 * Dt); o.p += o.v * Dt;
                    KeepInside(f, o);
                }
                // other bodies: a soft elastic bump, the heavier one moves less
                for (int i = 0; i < bodies.Count; i++)
                {
                    var o = bodies[i]; if (o.r <= 0) continue;
                    var d = m.p - o.p; float min = o.r + m.r;
                    if (d.Len2 >= min * min) continue;
                    var n = d.Norm; float push = min - d.Len;
                    m.p += n * (push * o.mass / (o.mass + m.mass)); o.p -= n * (push * m.mass / (o.mass + m.mass));
                    float vn = GV.Dot(m.v - o.v, n); if (vn >= 0) continue;
                    if (t - lastTouch[i] < .12f) continue;       // one touch, not a jitter of many
                    lastTouch[i] = t;
                    bool down = f.wind.Len2 > .09f && GV.Dot(m.v.Norm, windDir) > .3f;
                    shot.hits.Add(new GaleHit { t = t, kind = "body", index = i, at = o.p + n * o.r, normal = n, speed = -vn, banks = banks, downwind = down });
                    float j = -(1 + BodyBounce) * vn / (1 / m.mass + 1 / o.mass);
                    m.v += n * (j / m.mass); o.v -= n * (j / o.mass);
                    // 12-13 (QX, battle 2.0): The elastic casing carries the tin back out of a head-on contact.
                    if (tin) Rebound(m, n, vn);
                }
                Record();
                if (t > .15f && m.v.Len < StopSpeed) break;
            }
            shot.duration = t; shot.end = m.p;
            return shot;
        }

        // 12-04 (WP-2C): team indices identify the hitter even when the active pet is in the middle.
        public static GaleShot Simulate(GaleField f, GaleBody mover, IList<GaleBody> others, IList<GaleBody> team, GV launch, float maxTime = MaxTime) =>
            SimulateParty(f, mover, others, team, launch, maxTime, null);

        // 12-13 (QX, battle 2.0): A drawn rail keeps its length even with the slower open lid.
        // 12-13 (QX-A r3): A null lid denotes a raw physics or enemy simulation.
        static GaleShot SimulateParty(GaleField f, GaleBody mover, IList<GaleBody> others, IList<GaleBody> team, GV launch, float maxTime,
            List<GV> rail, GaleState boss = null, bool tin = false, float railSpeed = RailSpeed, bool? lid = null)
        {
            int active = team.IndexOf(mover);
            if (boss == null && rail == null && (team.Count == 0 || (team.Count == 1 && active == 0)))
            {
                // 12-13 (QX, battle 2.0): Solo and team previews use the same tin.
                var solo = Simulate(f, mover, others, launch, maxTime, tin);
                if (active == 0) solo.partners.Add(solo.path);
                return solo;
            }
            var m = new GaleBody { p = mover.p, v = launch, r = mover.r, mass = mover.mass };
            var shot = new GaleShot { mover = m };
            var pets = new List<GaleBody>();
            foreach (var pet in team)
            {
                pets.Add(pet == mover ? m : new GaleBody { p = pet.p, r = pet.r });
                shot.partners.Add(pet == mover ? shot.path : new List<GV>(GaleShot.TraceCapacity));
            }
            if (active < 0) { active = pets.Count; pets.Add(m); }
            var foes = others.Select(o => new GaleBody { p = o.p, r = o.r, mass = o.mass }).ToArray();
            foreach (var _ in foes) shot.others.Add(new List<GV>(GaleShot.TraceCapacity));
            var banks = new int[pets.Count]; var lastTouch = new float[pets.Count, pets.Count + foes.Length];
            var windDir = f.wind.Norm;
            int nextRail = 1;
            var launched = rail == null ? null : new bool[pets.Count];
            var brushed = rail == null ? null : new bool[foes.Length];
            bool riding = rail != null;
            // 12-05 (WP-3B): previews can break several clouds without spending anything in the live field.
            var fog = boss?.fog.ToList(); var orbs = boss?.orbs.ToList();
            if (boss != null) shot.litAt = Enumerable.Repeat(-1f, pets.Count).ToArray();
            void Record()
            {
                shot.path.Add(m.p);
                for (int i = 0; i < team.Count; i++) if (i != active) shot.partners[i].Add(pets[i].p);
                for (int i = 0; i < foes.Length; i++) shot.others[i].Add(foes[i].p);
            }
            float t = 0; Record();
            if (boss != null) LightAlong(active, m.p, default, 0);
            while (t < maxTime)
            {
                // 12-13 (QX, battle 2.0): Match solo and rail timestamps.
                t = shot.path.Count * Dt;
                for (int i = 0; i < pets.Count; i++)
                    if ((!riding || i != active) && pets[i].r > 0 && pets[i].v.Len2 > 0)
                    {
                        var pet = pets[i]; var from = pet.p;
                        // 12-13 (QX, battle 2.0): Only the active tin gains rolling distance. Relays keep their old speed.
                        RollPet(f, pet, shot, t, i == active ? -1 : i, ref banks[i], tin && i == active);
                        if (boss != null)
                        {
                            var d = pet.p - from; var dir = d.Norm; float travel = d.Len;
                            var cloud = FirstFog(i, from, dir, ref travel);
                            LightAlong(i, from, dir, travel);
                            if (cloud != null && !TouchFog(i, cloud, from + dir * travel, dir))
                                LightAlong(i, from + dir * travel, dir, d.Len - travel);
                        }
                    }
                foreach (var o in foes)
                {
                    if (o.r <= 0 || o.v.Len2 < 1e-4f) { o.v = default; continue; }
                    o.v = o.v * (float)Math.Max(0, 1 - 5.5 * Dt); o.p += o.v * Dt;
                    KeepInside(f, o);
                }
                if (riding && nextRail < rail.Count) RideStep();
                // 12-04 (WP-2C): solve a pair once; the pet moving into the contact gets the credit.
                for (int i = 0; i < pets.Count; i++)
                {
                    if (pets[i].r <= 0 || (riding && i == active)) continue;
                    for (int j = i + 1; j < pets.Count; j++)
                    {
                        if (pets[j].r <= 0 || (riding && j == active)) continue;
                        var toward = pets[j].p - pets[i].p;
                        bool fromJ = GV.Dot(pets[j].v, -toward) > GV.Dot(pets[i].v, toward);
                        int from = fromJ ? j : i, to = fromJ ? i : j;
                        Bump(pets[from], pets[to], "mate", to < team.Count ? to : -1, from == active ? -1 : from, banks[from], ref lastTouch[i, j]);
                    }
                }
                bool moving = rail != null && (nextRail < rail.Count || foes.Any(o => o.v.Len >= StopSpeed));
                for (int i = 0; i < pets.Count; i++)
                {
                    var pet = pets[i]; if (pet.r <= 0 || (riding && i == active)) continue;
                    for (int j = 0; j < foes.Length; j++)
                        if (foes[j].r > 0) Bump(pet, foes[j], "body", j, i == active ? -1 : i, banks[i], ref lastTouch[i, pets.Count + j]);
                    if ((rail != null || t > .15f) && pet.v.Len < StopSpeed) pet.v = default;
                    else moving = true;
                }
                Record();
                if (!moving && (rail != null || t > .15f)) break;
            }
            shot.duration = t; shot.end = m.p;
            return shot;

            // 12-05 (WP-2C): spend the rest of a tick around a corner, with each launch using its own segment's tangent.
            void RideStep()
            {
                // 12-13 (QX, battle 2.0): Advance by the selected mode's rail speed.
                float left = railSpeed * Dt;
                while (left > 0 && nextRail < rail.Count)
                {
                    var target = rail[nextRail]; var d = target - m.p; float len = d.Len; var dir = d.Norm;
                    bool reached = len <= left + RailEpsilon;
                    float travel = reached ? len : left;
                    var cloud = boss == null ? null : FirstFog(active, m.p, dir, ref travel);
                    if (boss != null) LightAlong(active, m.p, dir, travel);
                    for (int i = 0; i < pets.Count; i++)
                        // 12-13 (QX-A r3): Pass light once per rail contact, never on subsequent overlaps.
                        if (i != active)
                        {
                            bool already = launched[i];
                            RailContact(m, pets[i], dir, travel, true, i, launched, shot, t, railSpeed);
                            if (!already && launched[i]) PassLight(active, i);
                        }
                    for (int i = 0; i < foes.Length; i++) RailContact(m, foes[i], dir, travel, false, i, brushed, shot, t, railSpeed, boss != null, fog?.Count > 0);
                    if (cloud != null)
                    {
                        m.p += dir * travel; m.v = dir * railSpeed; left -= travel;
                        if (TouchFog(active, cloud, m.p, dir)) { riding = false; nextRail = rail.Count; return; }
                        continue;
                    }
                    m.p = reached ? target : m.p + dir * travel;
                    if (reached) nextRail++;
                    m.v = nextRail < rail.Count ? dir * railSpeed : default;
                    left -= travel;
                }
            }

            GaleBody FirstFog(int slot, GV from, GV dir, ref float travel)
            {
                GaleBody first = null;
                foreach (var cloud in fog)
                {
                    var offset = from - cloud.p;
                    if (shot.litAt[slot] < 0 && offset.Len2 > 0 && GV.Dot(offset, dir) >= 0) continue;
                    float entry = CircleEntry(offset, dir, pets[slot].r + cloud.r);
                    if (entry <= travel) { first = cloud; travel = entry; }
                }
                return first;
            }

            void LightAlong(int slot, GV from, GV dir, float travel)
            {
                if (shot.litAt[slot] < 0 && CrossesBeam(from, dir, travel)) shot.litAt[slot] = t;
                for (int k = 0; k < orbs.Count;)
                {
                    var orb = orbs[k];
                    if (CircleEntry(from - orb.p, dir, pets[slot].r + OrbR) > travel) { k++; continue; }
                    if (shot.litAt[slot] < 0) shot.litAt[slot] = t;
                    shot.orbsTaken.Add(new GaleOrbTake { t = t, orb = orb, by = slot == active ? -1 : slot });
                    orbs.RemoveAt(k);
                }
            }

            bool TouchFog(int slot, GaleBody cloud, GV at, GV dir)
            {
                var pet = pets[slot]; var n = (at - cloud.p).Norm; if (n.Len2 == 0) n = -dir;
                bool lit = shot.litAt[slot] >= 0; float vn = GV.Dot(pet.v, n);
                if (!lit && vn >= 0) return false;
                shot.hits.Add(new GaleHit { t = t, kind = lit ? "fogbreak" : "fog", fog = cloud, by = slot == active ? -1 : slot,
                    at = cloud.p + n * cloud.r, normal = n, speed = Math.Abs(vn), banks = banks[slot] });
                if (lit) { fog.Remove(cloud); return false; }
                pet.p = cloud.p + n * (cloud.r + pet.r); pet.v -= n * ((1 + RockBounce) * vn); banks[slot]++;
                return true;
            }

            // 12-13 (QX-A r3): An open tin passes the lamp's light on contact. It lasts for this shot only. 建议
            void PassLight(int from, int to)
            {
                if (lid == true && shot.litAt != null && shot.litAt[from] >= 0 && shot.litAt[to] < 0)
                    shot.litAt[to] = t;
            }

            void Bump(GaleBody pet, GaleBody other, string kind, int index, int by, int count, ref float last)
            {
                var d = pet.p - other.p; float min = pet.r + other.r;
                if (d.Len2 >= min * min) return;
                var n = d.Norm; float push = min - d.Len;
                bool anchored = boss != null && kind == "body";
                if (anchored) { if (n.Len2 == 0) n = -pet.v.Norm; pet.p += n * push; }
                else { pet.p += n * (push * other.mass / (other.mass + pet.mass)); other.p -= n * (push * pet.mass / (other.mass + pet.mass)); }
                float vn = GV.Dot(pet.v - other.v, n);
                if (vn >= 0 || (last > 0 && t - last < .12f)) return;
                last = t;
                // 12-04 (WP-2C): a shoved foe can wake a resting pet without earning it a combo.
                // 12-13 (QX-A r3): Keep the incoming motion predicate for the post-impulse hand-off. 建议
                bool recorded = pet.v.Len2 > 0;
                if (recorded)
                {
                    bool down = f.wind.Len2 > .09f && GV.Dot(pet.v.Norm, windDir) > .3f;
                    shot.hits.Add(new GaleHit { t = t, kind = kind, index = index, by = by, at = other.p + n * other.r, normal = n,
                        speed = -vn, banks = count, downwind = down, blocked = anchored && fog.Count > 0 });
                }
                float impulse = BodyImpulse(pet, other, vn);
                pet.v += n * (impulse / pet.mass); if (!anchored) other.v -= n * (impulse / other.mass);
                // 12-13 (QX-A r3): Boost only a recorded pass to the outgoing teammate. 建议
                if (kind == "mate" && lid.HasValue && index >= 0 && recorded)
                {
                    other.v += other.v.Norm * RelaySpeed;
                    PassLight(by < 0 ? active : by, index);
                }
                if (tin && pet == m && kind == "body") Rebound(pet, n, vn);
            }
        }

        static float BodyImpulse(GaleBody pet, GaleBody other, float vn) => -(1 + BodyBounce) * vn / (1 / pet.mass + 1 / other.mass);

        // 12-05 (WP-2C): sweep the short segment so even a grazing touch between replay frames counts once.
        // 12-13 (QX, battle 2.0): Use the recorded ride speed for calm, shell and impulse.
        static void RailContact(GaleBody rider, GaleBody other, GV dir, float travel, bool mate, int index, bool[] touched, GaleShot shot, float t, float railSpeed, bool anchored = false, bool blocked = false)
        {
            if (touched[index] || other.r <= 0) return;
            var offset = rider.p - other.p; float contact = CircleEntry(offset, dir, rider.r + other.r);
            if (contact > travel) return;
            touched[index] = true;
            var n = (offset + dir * contact).Norm; if (n.Len2 == 0) n = -dir;
            shot.hits.Add(new GaleHit { t = t, kind = mate ? "mate" : "body", index = index, rail = !mate,
                at = other.p + n * other.r, normal = n, speed = railSpeed, blocked = blocked });
            // 12-13 (QX-A r3): A rail launches a partner with the same assist.
            if (mate) { other.v = dir * (RailMateSpeed + RelaySpeed); return; }
            if (anchored) return;
            float vn = GV.Dot(dir * railSpeed - other.v, n);
            if (vn < 0) other.v -= n * (BodyImpulse(rider, other, vn) / other.mass);
        }

        static float CircleEntry(GV offset, GV dir, float radius)
        {
            float gap = offset.Len2 - radius * radius;
            if (gap <= 0) return 0;
            float along = -GV.Dot(offset, dir), disc = along * along - gap;
            return along < 0 || disc < 0 ? float.PositiveInfinity : along - (float)Math.Sqrt(disc);
        }

        static readonly GV beamRight = BeamDir.Rotate(-BeamAngle * (float)Math.PI / 360);
        static readonly GV beamLeft = BeamDir.Rotate(BeamAngle * (float)Math.PI / 360);
        // 12-05 (WP-3B): clip the travelled segment to both edges so a grazing rail lights up between ticks.
        static bool CrossesBeam(GV from, GV dir, float travel)
        {
            var d = from - BeamApex; float lo = 0, hi = travel;
            bool Clip(float start, float rate)
            {
                if (rate == 0) return start >= 0;
                float crossing = -start / rate;
                if (rate > 0) lo = Math.Max(lo, crossing); else hi = Math.Min(hi, crossing);
                return lo <= hi;
            }
            if (!Clip(GV.Cross(beamRight, d), GV.Cross(beamRight, dir)) || !Clip(GV.Cross(d, beamLeft), GV.Cross(dir, beamLeft))) return false;
            float nearest = Math.Max(lo, Math.Min(hi, -GV.Dot(d, dir)));
            return (d + dir * nearest).Len2 <= BeamLength * BeamLength;
        }

        // 12-13 (QX, battle 2.0): Return part of the normal speed without injecting energy from a moving foe. 建议
        static void Rebound(GaleBody pet, GV n, float vn)
        {
            float extra = -.64f * vn - GV.Dot(pet.v, n);
            if (extra > 0) pet.v += n * extra;
        }

        // 12-13 (QX, battle 2.0): A rolling tin coasts farther at speed. Keep low-speed braking so gusts cannot trap it. 建议
        static void RollPet(GaleField f, GaleBody pet, GaleShot shot, float t, int by, ref int banks, bool tin)
        {
            float speed = pet.v.Len; var dir = pet.v.Norm;
            float drag = tin ? Drag - .35f * Clamp01((speed - WindFade) / WindFade) : Drag;
            var acc = f.wind * Clamp01(speed / WindFade) - pet.v * drag - dir * Roll;
            pet.v += acc * Dt;
            if (GV.Dot(pet.v, dir) <= 0 && speed < 1) pet.v = default;
            pet.p += pet.v * Dt;
            // 12-13 (QX, battle 2.0): Caps use the same normal as rocks but spring back faster.
            for (int k = 0; k < f.rocks.Count + f.bumpers.Count; k++)
            {
                bool cap = k >= f.rocks.Count;
                int i = cap ? k - f.rocks.Count : k;
                var rk = cap ? f.bumpers[i] : f.rocks[i]; var d = pet.p - rk.p; float min = rk.r + pet.r;
                if (d.Len2 >= min * min) continue;
                var n = d.Norm; pet.p = rk.p + n * min;
                float vn = GV.Dot(pet.v, n); if (vn >= 0) continue;
                // 12-13 (QX, battle 2.0): Continuous pressure against a wall is a single contact.
                string kind = cap ? "bumper" : "rock";
                if (Pressing(shot, t, by, kind, i, -vn)) { pet.v -= n * vn; continue; }
                shot.hits.Add(new GaleHit { t = t, kind = kind, by = by, index = i, at = rk.p + n * rk.r, normal = n, speed = -vn, banks = banks });
                pet.v -= n * ((1 + (cap ? BumperBounce : RockBounce)) * vn); banks++;
            }
            float lim = f.radius - pet.r;
            if (pet.p.Len2 <= lim * lim) return;
            var rim = -pet.p.Norm; pet.p = -rim * lim;
            float inward = GV.Dot(pet.v, rim); if (inward >= 0) return;
            // 12-13 (QX, battle 2.0): Do not farm banks by sliding along the lip.
            if (Pressing(shot, t, by, "rim", 0, -inward)) { pet.v -= rim * inward; return; }
            shot.hits.Add(new GaleHit { t = t, kind = "rim", by = by, at = -rim * f.radius, normal = rim, speed = -inward, banks = banks });
            pet.v -= rim * ((1 + RimBounce) * inward); banks++;
        }

        // 12-13 (QX, battle 2.0): Match the body cooldown, allowing an intervening bounce even in a tight lane. 建议
        static bool Pressing(GaleShot shot, float t, int by, string kind, int index, float speed)
        {
            // 12-13 (QX, battle 2.0): Ignore alternating pinches at the rim, but allow a real fast return via a second collider. 建议
            for (int i = shot.hits.Count - 1; i >= 0 && t - shot.hits[i].t < .12f; i--)
            {
                var h = shot.hits[i];
                if (h.by != by) continue;
                if (h.kind == kind && h.index == index) return true;
                if (speed >= 1.5f) return false;
            }
            return false;
        }

        static void KeepInside(GaleField f, GaleBody o)
        {
            float lim = f.radius - o.r;
            if (o.p.Len2 > lim * lim) { var n = o.p.Norm; o.p = n * lim; float vn = GV.Dot(o.v, n); if (vn > 0) o.v -= n * (2 * vn); }
            // 12-13 (QX, battle 2.0): A shoved body cannot end up inside a cap.
            for (int i = 0; i < f.rocks.Count + f.bumpers.Count; i++)
            {
                var rk = i < f.rocks.Count ? f.rocks[i] : f.bumpers[i - f.rocks.Count];
                var d = o.p - rk.p; float min = rk.r + o.r;
                if (d.Len2 < min * min) { var n = d.Norm; o.p = rk.p + n * min; float vn = GV.Dot(o.v, n); if (vn < 0) o.v -= n * (2 * vn); }
            }
        }

        // elemental effectiveness: super ×1.35, weak ×0.75, neutral ×1
        public static float ElementFactor(string atkElement, string defElement)
        {
            double m = Elements.Multiplier(atkElement, defElement);
            return m > 1.05 ? SuperElementBonus : m < 0.95 ? WeakElementFactor : 1f;
        }

        // passive bonuses from learned skills (high-power elemental boost, healing sustain, guard aura)
        public static (float calmMult, int healOnHit, float damageTakenMult, string note) SkillBonuses(Mon pet, string foeElement)
        {
            if (pet?.skills == null) return (1f, 0, 1f, null);
            float calmMult = 1f, dmgMult = 1f; int healOnHit = 0; string note = null;
            foreach (var id in pet.skills)
            {
                var sk = GameData.Skill(id); if (sk == null) continue;
                if (sk.power >= 70 && (string.IsNullOrEmpty(sk.element) || sk.element == pet.element))
                {
                    calmMult += ElementFactor(sk.element ?? pet.element, foeElement) > 1.05f ? .18f : .12f;
                    note ??= sk.name;
                }
                if (sk.effects == null) continue;
                foreach (var ef in sk.effects)
                {
                    if (ef.type == "heal" && healOnHit == 0)
                    {
                        healOnHit = Math.Max(1, (int)Math.Round(pet.maxHp * ef.pct * .2f));
                        note ??= sk.name;
                    }
                    else if (ef.type == "stat") dmgMult = Math.Min(dmgMult, .85f);
                }
            }
            return (calmMult, healOnHit, dmgMult, note);
        }

        // calm from one friendly bump 【建议】
        public static int CalmGain(float speed, int banks, bool downwind, int myLevel, int foeLevel) =>
            CalmGain(speed, banks, downwind, myLevel, foeLevel, 1f, 1f);

        public static int CalmGain(float speed, int banks, bool downwind, int myLevel, int foeLevel, float elementMult, float skillMult = 1f)
        {
            float speedF = .55f + .9f * Clamp01(speed / 9f);
            float bankF = 1 + BankBonus * Math.Min(banks, BankCap);
            float windF = downwind ? DownwindBonus : 1;
            float levelF = Math.Max(.7f, Math.Min(1.5f, (myLevel + 6f) / (foeLevel + 6f)));
            return Math.Max(1, (int)Math.Round(CalmBase * speedF * bankF * windF * levelF * elementMult * skillMult));
        }

        // 12-13 (QX-A r3): The lamp lights either lid. Prefer reach until every veil is gone. 建议
        public static bool AutoOpen(GaleState g, GaleFoe target = null) =>
            g.Boss ? g.fog.Count == 0 : (target ?? g.Foe).shell == 0;

        // 12-13 (QX-A r3): Share the explanation with the HUD, including manual overrides. 建议
        public static string ModeHint(GaleState g, bool open, GaleFoe target = null)
        {
            // An open tin can pass its light only to a teammate still on the field.
            bool relay = false;
            if (open)
                foreach (var mate in g.team)
                    if (mate != g.me && mate.r > 0) { relay = true; break; }
            if (g.Boss && g.fog.Count > 0) return relay ? "传光·破罩" : "沾光·破罩";
            if (!open) return g.Boss ? "弹得远" : "弹远·破壳";
            if (AutoOpen(g, target)) return $"安心×{OpenCalm:0.##}";
            return relay ? "吸雾·传光" : "吸雾团";
        }

        public static GaleShot Preview(GaleState g, GV dir, float power, bool? open = null)
        {
            // 12-13 (QX-A r3): Resolve the lid before simulating any transfers.
            bool lid = open ?? AutoOpen(g);
            var shot = SimulateParty(g.field, g.me, g.foes.Select(f => f.body).ToList(), g.team,
                // 12-13 (QX-A r3): The same tin coasts and rebounds in both arenas. Preview and live share this call.
                LaunchVelocity(dir, power) * (lid ? OpenSpeed : 1), MaxTime, null, g.Boss ? g : null, true, lid: lid);
            Evaluate(g, shot, lid);
            return shot;
        }

        public static int PreviewCut(GaleShot s, float after = .22f)
        {
            // 12-13 (QX, battle 2.0): Crossing a transparent pickup must not shorten the trajectory guide.
            var obstacle = s.hits.Find(h => h.kind != "wisp" && h.kind != "fogbreak");
            float until = obstacle != null ? obstacle.t + after : s.duration;
            return Math.Min(s.path.Count - 1, (int)Math.Ceiling(until / Dt));
        }

        // ---- my turn ----
        public static bool RailStart(GaleState g, GV point) => (point - g.me.p).Len2 <= RailStartRadius * RailStartRadius;

        // 12-05 (WP-2C): snap the first point to the pet's feet; the ribbon and the ride stop at the same cut.
        public static bool TraceRail(GaleState g, IList<GV> stroke, List<GV> path)
        {
            path.Clear();
            if (stroke == null || stroke.Count == 0 || !RailStart(g, stroke[0])) return false;
            path.Add(g.me.p);
            float left = RailLength, rim = g.field.radius - g.me.r;
            for (int i = 1; i < stroke.Count; i++)
            {
                if ((stroke[i] - stroke[i - 1]).Len2 == 0) continue;
                var from = path[path.Count - 1]; var d = stroke[i] - from; float len = d.Len;
                if (float.IsNaN(len) || float.IsInfinity(len)) { path.Clear(); return false; }
                if (len < RailEpsilon) continue;
                var dir = d.Norm;
                bool outside = stroke[i].Len2 > rim * rim;
                float travel = Math.Min(len, left);
                if (outside)
                {
                    float along = GV.Dot(from, dir);
                    float edge = (float)Math.Sqrt(Math.Max(0, along * along + rim * rim - from.Len2)) - along;
                    travel = Math.Min(travel, edge);
                }
                if (travel >= RailEpsilon) path.Add(travel == len ? stroke[i] : from + dir * travel);
                left -= travel;
                if (outside || left <= 0) return true;
            }
            return false;
        }

        // 12-13 (QX, battle 2.0): Use the same lid selection and hit ledger on the rail.
        public static GaleShot RideRail(GaleState g, IList<GV> stroke, bool? open = null)
        {
            if (g == null || g.b.over != null || g.bond != BondMax || g.me.r <= 0) return null;
            var path = new List<GV>(); TraceRail(g, stroke, path);
            if (path.Count < 2) return null;
            // 12-13 (QX-A r3): Apply the same lid logic to drawn routes.
            bool lid = open ?? AutoOpen(g);
            float speed = RailSpeed * (lid ? OpenSpeed : 1);
            var shot = SimulateParty(g.field, g.me, g.foes.Select(f => f.body).ToList(), g.team, default, MaxTime + RailLength / speed, path, g.Boss ? g : null, false, speed, lid);
            Evaluate(g, shot, lid);
            FinishShot(g, shot);
            g.bond = 0;
            return shot;
        }

        // 12-13 (QX, battle 2.0): A wisp, combo or light can award the single bond pip for this shot. 建议
        public static GaleShot Shoot(GaleState g, GV dir, float power, bool? open = null)
        {
            if (g.b.over != null) return null;
            var shot = Preview(g, dir, power, open);
            FinishShot(g, shot);
            if (shot.orbs > 0 || shot.hits.Exists(h => h.combo || h.kind == "wisp")) g.bond = Math.Min(BondMax, g.bond + 1);
            return shot;
        }

        // 12-13 (QX, battle 2.0): A bank improves a real crack, never a slow graze. 建议
        public static int CrackCount(float speed, int banks, int shell, bool open) =>
            open || speed < 3 ? 0 : Math.Min(shell, (speed >= 7 ? 2 : 1) + (banks > 0 ? 1 : 0));

        // 12-13 (QX, battle 2.0): The last fragment falls before calm is calculated. 建议
        static int ThroughShell(int gain, int left) => left > 0 ? Math.Max(1, gain / 2) : gain;

        // 12-13 (QX, battle 2.0): Merge non-blocking pickups by first crossing, preserving contact order on ties.
        static void Pickups(GaleState g, GaleShot shot)
        {
            foreach (var h in shot.hits)
            {
                if (h.kind is "rock" or "rim" or "bumper" or "fog") shot.banks++;
                if (h.kind != "mate") continue;
                // 12-13 (QX, battle 2.0): The wolf shares water stats with the shark, but its relay is an ice wave.
                var mate = g.b.me.mons[h.index];
                h.element = mate.species == "pup" ? "ice" : mate.element switch
                {
                    "火" => "fire", "森" => "grass", "水" => "water", "光" => "light", "暗" => "dark", _ => mate.element
                };
                h.radius = RelayR;
                h.centre = h.at - h.normal * PetR;
                shot.relays++;
            }
            if (!g.Boss) foreach (var orb in g.orbs)
            {
                int i = shot.path.FindIndex(p => (p - orb.p).Len < PetR + OrbR);
                if (i >= 0) shot.orbsTaken.Add(new GaleOrbTake { t = i * Dt, orb = orb });
            }
            // 12-13 (QX-A r3): Closed tins pass through puffs without collecting them, including relay splashes.
            if (shot.open) foreach (var w in g.field.wisps)
            {
                int first = shot.path.Count, by = -1;
                foreach (var hit in shot.hits)
                {
                    if (hit.kind != "mate" || (w - hit.centre).Len > hit.radius + WispR) continue;
                    first = (int)Math.Round(hit.t / Dt); by = hit.index; break;
                }
                for (int slot = 0; slot < shot.partners.Count; slot++)
                {
                    if (g.team[slot].r <= 0) continue;
                    var path = shot.partners[slot];
                    for (int i = 0; i < first; i++)
                    {
                        if (slot != g.b.me.active && (i == 0 || (path[i] - path[i - 1]).Len2 == 0)) continue;
                        if ((path[i] - w).Len2 > (PetR + WispR) * (PetR + WispR)) continue;
                        first = i; by = slot == g.b.me.active ? -1 : slot; break;
                    }
                }
                if (first >= shot.path.Count) continue;
                var pop = new GaleHit { t = first * Dt, at = w, by = by, kind = "wisp" };
                int pos = shot.hits.Count;
                while (pos > 0 && shot.hits[pos - 1].t > pop.t) pos--;
                shot.hits.Insert(pos, pop);
            }
            shot.orbs = shot.orbsTaken.Count;
            shot.combo = shot.hits.Count + shot.orbs;
        }

        // 12-13 (QX, battle 2.0): Preview and live play share the same chronological ledger without touching the save or RNG. 建议
        static void Evaluate(GaleState g, GaleShot shot, bool open)
        {
            shot.open = open;
            Pickups(g, shot);
            var left = g.foes.Select(f => f.shell).ToArray();
            var calm = g.foes.Select(f => f.calm).ToArray();
            // 12-13 (QX-A r3): A collected light can be passed on, but its calm can only be spent once. 建议
            int veils = g.fog?.Count ?? 0, nextOrb = 0;
            var carried = new int[g.team.Count];
            if (shot.orbsTaken.Count > 1) shot.orbsTaken.Sort((a, b) => a.t.CompareTo(b.t));
            // 12-13 (QX, battle 2.0): The crack premium carries through a relay. Ordinary calm multipliers still use each hitter's own banks. 建议
            int reflected = 0;
            foreach (var h in shot.hits)
            {
                // 12-13 (QX-A r3): Pickups precede a same-frame impact, matching the replay. 建议
                while (nextOrb < shot.orbsTaken.Count && shot.orbsTaken[nextOrb].t <= h.t)
                {
                    var take = shot.orbsTaken[nextOrb++];
                    carried[take.by < 0 ? g.b.me.active : take.by] += OrbCalm;
                }
                if (open && h.kind == "mate")
                {
                    int from = h.by < 0 ? g.b.me.active : h.by;
                    carried[h.index] += carried[from];
                    carried[from] = 0;
                }
                if (h.kind == "fogbreak") veils--;
                if (h.kind is "rim" or "rock" or "bumper") reflected++;
                bool wisp = h.kind == "wisp";
                if (!wisp && h.kind != "body") continue;
                if (wisp)
                {
                    // 12-13 (QX-A r3): Puffs cannot bypass the guardian's veil. 建议
                    if (veils > 0) continue;
                    int frame = (int)Math.Round(h.t / Dt);
                    float best = float.MaxValue;
                    for (int i = 0; i < g.foes.Count; i++)
                    {
                        if (g.foes[i].fled || calm[i] >= CalmMax) continue;
                        float d = (shot.others[i][frame] - h.at).Len2;
                        if (d < best) { best = d; h.index = i; }
                    }
                    if (best == float.MaxValue) continue;
                }
                h.combo = !wisp && h.by >= 0;
                int target = h.index;
                var foe = g.foes[target];
                if (h.blocked || foe.fled || calm[target] >= CalmMax) continue;
                int gain = WispCalm;
                if (!wisp)
                {
                    int slot = h.by < 0 ? g.b.me.active : h.by;
                    var pet = g.b.me.mons[slot];
                    h.eff = ElementFactor(pet.element, foe.mon.element);
                    var (mult, heal, _, note) = SkillBonuses(pet, foe.mon.element);
                    h.heal = heal;
                    if (mult > 1.001f || heal > 0) h.skillNote = note;
                    gain = CalmGain(h.speed, h.banks, h.downwind, pet.level, foe.mon.level, h.eff, mult);
                    // 12-13 (QX-A r3): Cap only ordinary base contact, before bonuses. Friendly pets still wait at the existing threshold.
                    if (foe.temper == "shy" && !g.b.practice && !h.combo && !h.rail && calm[target] < CalmFriendly) gain = Math.Min(gain, ShyContact);
                    // 12-13 (QX-A r3): Use the mate's own element and count paid contacts. 建议
                    if (h.combo) { gain = (int)Math.Round(gain * ComboBonus); shot.relayHits++; }
                    else if (h.rail) gain = (int)Math.Round(gain * RailBonus);
                    h.orb = carried[slot];
                    carried[slot] = 0;
                    gain += h.orb;
                    if (g.Boss)
                    {
                        gain = (int)Math.Round(gain * BossCalmFactor);
                        h.orb = (int)Math.Round(h.orb * BossCalmFactor);
                    }
                    // 12-13 (QX-A r3): The stronger cuddle needs direct contact after the shell is gone. 建议
                    if (open && left[target] == 0) gain = (int)Math.Round(gain * OpenCalm);
                    h.cracked = CrackCount(h.speed, reflected, left[target], open);
                    left[target] -= h.cracked;
                    shot.cracked += h.cracked;
                    h.broke = h.cracked > 0 && left[target] == 0;
                    if (h.broke) gain += BreakCalm;
                }
                h.shellLeft = left[target];
                h.halved = h.shellLeft > 0;
                h.calm = Math.Min(CalmMax - calm[target], ThroughShell(gain, h.shellLeft));
                calm[target] += h.calm;
                h.calmed = calm[target] >= CalmMax;
                shot.calmTotal += h.calm;
            }
        }

        // 12-13 (QX, battle 2.0): Spend each pickup and reward each pet only when the player commits.
        static void FinishShot(GaleState g, GaleShot shot)
        {
            shot.mine = true;
            var healed = new bool[g.team.Count];
            foreach (var take in shot.orbsTaken)
            {
                take.heal = HealOrb(g.b.me.mons[take.by < 0 ? g.b.me.active : take.by]);
                g.orbs.Remove(take.orb);
            }
            foreach (var h in shot.hits)
            {
                // 12-13 (QX-A r3): Breaking the last mask interrupts the next cast. 建议
                if (h.kind == "fogbreak" && g.fog.Remove(h.fog) && g.fog.Count == 0) g.Foe.dazed = true;
                if (h.kind == "wisp") g.field.wisps.Remove(h.at);
                if (h.calm <= 0) continue;
                var foe = g.foes[h.index];
                int slot = h.by < 0 ? g.b.me.active : h.by;
                var pet = g.b.me.mons[slot];
                foe.shell = h.shellLeft;
                if (h.broke) foe.dazed = true;
                foe.calm += h.calm;
                h.heal = healed[slot] ? 0 : Math.Min(h.heal, Math.Max(0, pet.maxHp - pet.hp));
                if (h.heal > 0) { pet.hp += h.heal; healed[slot] = true; }
                if (foe.Calm && !g.Boss) Reward(g, foe, pet);
            }
            for (int i = 0; i < g.team.Count; i++)
                if (g.team[i].r > 0) g.team[i].p = shot.partners[i][shot.path.Count - 1];
            MakeOrbs(g, shot);
            for (int i = 0; i < g.foes.Count; i++)
                if (!g.foes[i].fled) g.foes[i].body.p = shot.others[i][shot.others[i].Count - 1];
            g.turn++;
            if (g.Boss && g.fog.Count == 0) Tailwind(g);
        }

        static int HealOrb(Mon pet)
        {
            int heal = Math.Max(0, Math.Min((int)Math.Round(pet.maxHp * OrbHeal), pet.maxHp - pet.hp));
            pet.hp += heal; return heal;
        }

        // 12-04 (WP-2C): leave a target for later, not a free pickup under the resting pet.
        static void MakeOrbs(GaleState g, GaleShot shot)
        {
            foreach (var h in shot.hits)
            {
                if (g.orbs.Count >= OrbMax) break;
                if (h.kind != "rock") continue;
                var rock = g.field.rocks[h.index];
                var p = rock.p + h.normal * (rock.r + OrbGap);
                if (p.Len > Radius - .7f) p = p.Norm * (Radius - .7f);
                if ((p - shot.end).Len < PetR + OrbR + .1f || g.orbs.Any(o => (p - o.p).Len < .9f)) continue;
                if (g.team.Any(pet => pet != g.me && pet.r > 0 && (p - pet.p).Len < pet.r + OrbR + .1f)) continue;
                // 12-13 (QX, battle 2.0): A light must not be buried in a cap or hidden by a wisp. 建议
                if (NearExtra(g.field, p, OrbR + .1f)) continue;
                var orb = new GaleOrb { p = p };
                g.orbs.Add(orb); shot.orbsMade.Add(orb);
            }
        }

        // feed a snack in the arena: +25 calm (+45 if favourite), sets bait bonus for initial affection 20 on catch
        public static SnackResult FeedSnack(GaleState g, GaleFoe target, string itemId)
        {
            if (g == null || g.Boss || g.b.over != null || target == null || target.fled || target.Calm) return new SnackResult { reason = "invalid" };
            if (target.snacked) return new SnackResult { reason = "already" };
            if (string.IsNullOrEmpty(itemId) || !PetCare.IsPetFood(itemId) || Inventory.CountOf(g.b.inventory, itemId) <= 0)
                return new SnackResult { reason = "no-item" };
            Inventory.RemoveItem(g.b.inventory, itemId, 1);
            g.b.used[itemId] = (g.b.used.TryGetValue(itemId, out var u) ? u : 0) + 1;
            double mult = PetMath.BaitMultiplier(target.mon.species, itemId);
            bool fav = mult >= 1.49;
            g.b.bait[target.mon.uid] = g.b.bait.TryGetValue(target.mon.uid, out var prev) ? Math.Max(prev, mult) : mult;
            // 12-13 (QX, battle 2.0): Fog reduces calm only. Bait, favourite and once-per-foe rules stay intact.
            int gain = ThroughShell(fav ? SnackCalmFavourite : SnackCalmBase, target.shell);
            int before = target.calm;
            target.calm = Math.Min(CalmMax, target.calm + gain);
            target.snacked = true;
            if (target.Calm) Reward(g, target);
            // 12-13 (QX, battle 2.0): Explain a reduced snack on the card.
            return new SnackResult { ok = true, fav = fav, halved = target.shell > 0, calm = target.calm - before };
        }

        // a calmed wild pet counts like a won fight: exp for the pet that calmed it, clover
        static void Reward(GaleState g, GaleFoe foe, Mon pet = null)
        {
            if (foe.rewarded) return; foe.rewarded = true;
            pet ??= g.Pet; int exp = PetMath.ExpForKO(foe.mon.level);
            g.b.exp[pet.uid] = (g.b.exp.TryGetValue(pet.uid, out var e) ? e : 0) + exp;
            // 12-13 (QX-A r3): Lighthouse.Complete owns the boss clover and stone rewards.
            if (!g.Boss) g.b.clover += Battle.CloverPerLevel * foe.mon.level;
            if (!g.b.defeated.Contains(foe.mon.uid)) g.b.defeated.Add(foe.mon.uid);
        }

        public static bool AllCalm(GaleState g) => g.foes.Any(f => !f.fled) && g.foes.Where(f => !f.fled).All(f => f.Calm);

        public static bool CanQuickCalm(GaleState g) =>
            g != null && !g.Boss && g.b.over == null && g.Pet != null
            && g.foes.Any(f => !f.fled && !f.Calm)
            && g.foes.Where(f => !f.fled).All(f => g.Pet.level - f.mon.level >= Battle.QuickGap);

        public static bool QuickCalm(GaleState g)
        {
            if (!CanQuickCalm(g)) return false;
            // 12-13 (QX, battle 2.0): Quick calm also clears the visible shell.
            foreach (var foe in g.foes) if (!foe.fled) { foe.shell = 0; foe.calm = CalmMax; Reward(g, foe); }
            return true;
        }

        // ---- the wild pets' turn ----
        // bold: charges at your pet (the wind bends its run too); shy: hops away from you; calm enough: stays put.
        // 12-13 (QX-A r3): Store the original positions and any new mask for replay.
        public class WildTurn { public GaleFoe foe; public string act; public GaleShot shot; public GV from, to; public int target; public bool tired, swapped; public string swapName; public GV[] origins; public GaleBody veil; public GaleOrb spark; }

        public static int NearestPet(GaleState g, GV p)
        {
            int nearest = g.b.me.active; float best = (g.me.p - p).Len2;
            for (int i = 0; i < g.team.Count; i++)
            {
                if (g.team[i].r <= 0) continue;
                float d = (g.team[i].p - p).Len2;
                if (d < best) { nearest = i; best = d; }
            }
            return nearest;
        }

        // 12-13 (QX-A r3): One to three foes get four to six actual wild turns. 建议
        static int Patience(GaleState g, GaleFoe foe) => ShyPatience + Math.Min(2, g.foes.Count - 1) + foe.skipped;

        // 12-13 (QX, battle 2.0): The small aim error is chosen on wind-up. Reading intent consumes no random numbers. 建议
        public static GaleShot PredictCharge(GaleState g, GaleFoe foe, GaleShot after = null)
        {
            if (foe.temper != "bold" || foe.countdown != 1 || foe.dazed || foe.fled || foe.calm >= CalmFriendly) return null;
            var body = foe.body;
            var team = g.team;
            int target = NearestPet(g, body.p);
            if (after != null)
            {
                int index = g.foes.IndexOf(foe);
                int calm = foe.calm;
                foreach (var hit in after.hits)
                    if (hit.index == index && (hit.broke || (calm += hit.calm) >= CalmFriendly)) return null;
                body = new GaleBody { p = after.others[index].Last(), r = body.r, mass = body.mass };
                team = new List<GaleBody>();
                for (int i = 0; i < g.team.Count; i++)
                    team.Add(new GaleBody { p = after.partners[i].Last(), r = g.team[i].r, mass = g.team[i].mass });
                target = g.b.me.active;
                for (int i = 0; i < team.Count; i++)
                    if (team[i].r > 0 && (team[i].p - body.p).Len2 < (team[target].p - body.p).Len2) target = i;
            }
            var aim = (team[target].p - body.p).Rotate(foe.aimOffset);
            return Simulate(g.field, body, team, aim.Norm * ChargeSpeed, 2.2f);
        }

        public static List<WildTurn> WildActs(GaleState g)
        {
            var list = new List<WildTurn>();
            g.note = null;
            if (g.b.over != null) return list;
            // 12-13 (QX-A r3): Telegraph and resolve the same guardian action.
            if (g.Boss) { var act = BossAct(g); act.spark = LampSpark(g); list.Add(act); return list; }
            // 12-13 (QX, battle 2.0): Resolve daze before friendliness, so a break always has a visible skip.
            foreach (var foe in g.foes)
            {
                if (foe.fled) continue;
                // 12-23 (Claude): a lost pup on the first flight neither charges nor runs, and the wind stays as it is.
                if (g.b.practice)
                {
                    list.Add(new WildTurn { foe = foe, act = foe.dazed ? "dazed" : foe.calm >= CalmFriendly ? "wait" : "timid", from = foe.body.p, to = foe.body.p }); foe.dazed = false;
                    continue;
                }
                if (foe.dazed)
                {
                    foe.dazed = false;
                    foe.skipped++;
                    list.Add(new WildTurn { foe = foe, act = "dazed", from = foe.body.p, to = foe.body.p });
                    continue;
                }
                if (foe.Calm || foe.calm >= CalmFriendly) { list.Add(new WildTurn { foe = foe, act = foe.Calm ? "sit" : "wait", from = foe.body.p, to = foe.body.p }); continue; }
                int target = NearestPet(g, foe.body.p);
                if (foe.temper == "shy")
                {
                    // 12-13 (QX, battle 2.0): The bubble counts down to the same turn as the escape check.
                    int patience = Patience(g, foe);
                    foe.countdown = Math.Max(0, patience - g.turn);
                    if (g.turn >= patience)
                    {
                        foe.fled = true; foe.body.r = 0;
                        list.Add(new WildTurn { foe = foe, act = "run", target = target, from = foe.body.p, to = foe.body.p });
                        if (g.foes.All(f => f.fled)) { g.b.over = "flee"; g.note = "run"; return list; }
                        continue;
                    }
                    // 12-13 (QX-A r3): A readable retreat from the nearest tin replaces the long random hop. 建议
                    var to = Drift(g, foe.body, (foe.body.p - g.team[target].p).Norm, .4f);
                    list.Add(new WildTurn { foe = foe, act = "hop", from = foe.body.p, to = to }); foe.body.p = to;
                    if (g.turn >= patience - 2) g.note = "restless";
                    continue;
                }
                // 12-13 (QX, battle 2.0): Telegraph for one full shot, then reuse that exact simulation. 建议
                if (foe.countdown > 1)
                {
                    foe.countdown--;
                    if (foe.countdown == 1) foe.aimOffset = ((float)g.rng.Next() - .5f) * .18f;
                    list.Add(new WildTurn { foe = foe, act = "ready", target = target, from = foe.body.p, to = foe.body.p });
                    continue;
                }
                var shot = PredictCharge(g, foe);
                foe.countdown = ChargeTurns;
                var pet = g.b.me.mons[target];
                foreach (var h in shot.hits.Where(h => h.kind == "body" && h.index == target))
                {
                    var foeMon = foe.mon;
                    var skill = foeMon.skills.FirstOrDefault(id => (GameData.Skill(id)?.power ?? 0) > 0) ?? "tackle";
                    var (_, _, dmgMult, _) = SkillBonuses(pet, foeMon.element);
                    int dmg = Math.Max(1, (int)Math.Round(Battle.ExpectedDamage(foeMon, pet, skill) * ChargeSoft * dmgMult));
                    if (dmg >= pet.hp && pet.affection >= 100 && !pet.bondUsed)
                    {
                        pet.bondUsed = true;
                        h.vigor = Math.Max(0, pet.hp - 1);
                        h.bondSaved = true;
                    }
                    else h.vigor = Math.Min(dmg, pet.hp);
                    pet.hp -= h.vigor;
                    break;   // one touch tires your pet once per charge
                }
                foe.body.p = shot.end;
                for (int i = 0; i < g.team.Count; i++)
                    if (g.team[i].r > 0) g.team[i].p = shot.others[i][shot.path.Count - 1];
                var turn = new WildTurn { foe = foe, act = "charge", shot = shot, target = target, from = shot.path[0], to = shot.end };
                list.Add(turn);
                if (pet.hp <= 0)
                {
                    turn.tired = true; g.team[target].r = 0;
                    if (target == g.b.me.active) NextPet(g, turn);
                    if (g.b.over != null) return list;
                }
            }
            if (!g.b.practice) Veer(g);
            return list;
        }

        // 12-04 (WP-2C): the next healthy pet can shoot from where it already stands.
        static void NextPet(GaleState g, WildTurn turn)
        {
            int next = g.b.me.mons.FindIndex(m => m.hp > 0);
            if (next < 0) { g.b.over = "lose"; return; }
            g.b.me.active = next;
            turn.swapped = true; turn.swapName = g.Pet.name;
        }

        static bool Overlaps(GaleState g, GV p, float r, GaleBody self) =>
            g.field.rocks.Any(k => (p - k.p).Len < k.r + r + .1f) || g.foes.Any(f => !f.fled && (p - f.body.p).Len < f.body.r + r + .1f)
            || (g.Boss && g.fog.Any(f => (p - f.p).Len < f.r + r + .1f))
            || g.team.Any(pet => pet != self && pet.r > 0 && (p - pet.p).Len < pet.r + r + .1f);

        static GV FreeSpot(GaleState g, GV near, float r, GaleBody self)
        {
            for (int i = 0; i < 60; i++)
            {
                var p = near + new GV(0, .3f + i * .05f).Rotate(i * 2.4f);
                if (p.Len < g.field.radius - r - .2f && !Overlaps(g, p, r, self)) return p;
            }
            return near;
        }

        // 12-13 (QX-A r3): The label and the resolved action share one three-step clock. An interrupted cast does not advance it. 建议
        public static string BossIntent(GaleState g) => g.bossStep switch { 0 => "起风", 2 when g.refills < RefillMax => "雾罩回补", _ => "招雾" };

        // 12-13 (QX-A r3): Move only along a legal segment. Never teleport through a rock or end inside another tin. 建议
        static GV Drift(GaleState g, GaleBody body, GV dir, float distance)
        {
            var p = body.p;
            for (int i = 1; i <= 12; ++i)
            {
                var next = body.p + dir * (distance * i / 12);
                if (next.Len > g.field.radius - body.r ||
                    g.field.rocks.Any(k => (next - k.p).Len < body.r + k.r) ||
                    g.field.bumpers.Any(k => (next - k.p).Len < body.r + k.r) ||
                    g.foes.Any(f => !f.fled && f.body != body && (next - f.body.p).Len < body.r + f.body.r) ||
                    g.team.Any(t => t != body && t.r > 0 && (next - t.p).Len < body.r + t.r) ||
                    (g.Boss && g.fog.Any(f => (next - f.p).Len < body.r + f.r))) break;
                p = next;
            }
            return p;
        }

        // 12-13 (QX-A r3): Reuse spawn clearances for the two fresh puffs. Retire the previous pair to bound clutter. 建议
        static WildTurn BossAct(GaleState g)
        {
            var foe = g.Foe;
            var a = new WildTurn { foe = foe, from = foe.body.p, to = foe.body.p };
            if (foe.dazed)
            {
                foe.dazed = false;
                // 12-13 (QX-A r3): Restore the exposed guardian's tailwind even on the skipped turn.
                if (g.fog.Count == 0) Tailwind(g);
                a.act = "dazed";
                return a;
            }
            a.act = BossIntent(g);
            if (g.bossStep == 0)
            {
                a.origins = g.team.Select(t => t.p).ToArray();
                foreach (var tin in g.team)
                    if (tin.r > 0) tin.p = Drift(g, tin, tin.p.Len2 == 0 ? -BeamDir : tin.p.Norm, .6f);
            }
            else if (a.act == "招雾")
            {
                g.field.wisps.Clear();
                for (int i = 0; i < 96 && g.field.wisps.Count < 2; i++)
                {
                    var p = new GV(0, 1.3f + i % 9 * .35f).Rotate(i * 2.4f + g.turn);
                    if (!Overlaps(g, p, WispR, null) && !NearExtra(g.field, p, WispR + .24f) &&
                        !g.orbs.Any(o => (p - o.p).Len < OrbR + WispR + .1f)) g.field.wisps.Add(p);
                }
            }
            else if (g.fog.Count < VeilMax)
            {
                // 12-13 (QX-A r3): Restore a vacant spoke only. A tin parked on a spoke blocks that refill. 建议
                for (int i = 0; i < VeilMax; i++)
                {
                    var veil = Veil(foe, i);
                    if (Overlaps(g, veil.p, veil.r, null) || NearExtra(g.field, veil.p, veil.r)) continue;
                    g.fog.Add(veil); g.refills++;
                    a.veil = veil;
                    break;
                }
            }
            g.bossStep = (g.bossStep + 1) % 3;
            if (g.fog.Count == 0) Tailwind(g); else Veer(g);
            return a;
        }

        // 12-13 (QX-A r3): One full-power bearing from the actual opening. Search the lit side first. No preview consumes RNG. 建议
        public static GaleShot FirstRoute(GaleState g, out GV direction)
        {
            direction = default;
            return g.turn == 0 ? BreakRoute(g, out direction) : null;
        }

        // 2026-12-23 (Claude): the opening lesson was the only time the way through the lamp was ever shown; a player who then aimed straight at the
        // guardian never broke another veil (0 wins of 60). After HelpAfter shots without a result the view asks for the route again, from where the tin stands.
        public const int HelpAfter = 2;
        // It may put back two veils in a fight. Without an end to it a player who needs two shots for a veil stood still for ever: the fight could neither be won nor lost.
        public const int RefillMax = 2;
        public static GaleShot BreakRoute(GaleState g, out GV direction)
        {
            direction = default;
            if (!g.Boss || g.fog.Count == 0) return null;
            // A full turn in steps of five degrees. The middle of the widest run of bearings that all break a veil forgives an unsteady finger
            // (the first bearing found worked for only six in ten shots that were four degrees off). Of equal runs the one nearest the lit side wins.
            const int Round = Bearings; var good = new bool[Round];
            for (int i = 0; i < Round; i++) good[i] = Breaks(g, Bearing(i));
            int best = -1, wide = 0; float turn = 0;
            for (int i = 0; i < Round; i++)
            {
                if (!good[i] || good[(i + Round - 1) % Round]) continue;
                int n = 1; while (n < Round && good[(i + n) % Round]) n++;
                float mid = i + (n - 1) * .5f, off = Math.Min(mid % Round, Round - mid % Round);
                if (n < wide || n == wide && off >= turn) continue;
                best = i + (n - 1) / 2; wide = n; turn = off;
            }
            if (best < 0) return null;
            direction = Bearing(best);
            return Preview(g, direction, 1, false);
        }
        const int Bearings = 72;
        static GV Bearing(int i) => new GV(0, 1).Rotate(i * (float)Math.PI * 2 / Bearings);
        static bool Breaks(GaleState g, GV dir) => Preview(g, dir, 1, false).hits.Exists(h => h.kind == "fogbreak" && h.by < 0);

        // The last veil stands behind the guardian and nothing reaches it: the full pull that comes to rest nearest to a veil with an open line to it.
        public static GaleShot WayRound(GaleState g, out GV direction)
        {
            direction = default; GaleShot way = null; float least = float.MaxValue;
            if (!g.Boss || g.fog.Count == 0) return null;
            for (int i = 0; i < Bearings; i += 2)
            {
                var shot = Preview(g, Bearing(i), 1, false);
                foreach (var veil in g.fog)
                {
                    var line = veil.p - shot.end; float far = line.Len; if (far >= least || Hides(g.Foe.body.p, g.Foe.body.r) || g.field.rocks.Any(k => Hides(k.p, k.r))) continue;
                    least = far; way = shot; direction = Bearing(i);
                    bool Hides(GV p, float r) { float along = GV.Dot(p - shot.end, line.Norm); return along > 0 && along < far && Math.Abs(GV.Cross(line.Norm, p - shot.end)) < r + PetR; }
                }
            }
            return way;
        }

        // From about a third of the places where a tin can come to rest no shot at all reached a veil with light on it: the player had no answer.
        // The lighthouse then throws one spark onto the floor between the tin and a veil. It is an ordinary light to pick up; nothing else changes.
        static GaleOrb LampSpark(GaleState g)
        {
            if (g.b.over != null || g.fog.Count == 0) return null;
            for (int i = 0; i < Bearings; i++) if (Breaks(g, Bearing(i))) return null;
            var kept = g.orbs.ToList(); if (g.orbs.Count >= OrbMax) g.orbs.RemoveAt(0);
            // first a free place on the way, then, for a tin that lies close to the veil, right in front of it
            foreach (bool close in new[] { false, true })
            foreach (var veil in g.fog.OrderBy(f => (f.p - g.me.p).Len2))
            {
                var to = veil.p - g.me.p;
                foreach (float bend in new[] { 0f, .10f, -.10f, .22f, -.22f })
                {
                    var dir = to.Norm.Rotate(bend);
                    for (float far = close ? PetR : PetR + OrbR + .15f; far < (close ? PetR + .1f : to.Len - veil.r - OrbR); far += .3f)
                    {
                        var p = g.me.p + dir * far;
                        if (p.Len > Radius - .3f || g.orbs.Any(o => (p - o.p).Len < .7f)) continue;
                        if (!close && (p.Len > Radius - .7f || Overlaps(g, p, OrbR, g.me) || NearExtra(g.field, p, OrbR + .1f))) continue;
                        var orb = new GaleOrb { p = p }; g.orbs.Add(orb);
                        if (Breaks(g, dir)) return orb;
                        g.orbs.Remove(orb);
                    }
                }
            }
            g.orbs.Clear(); g.orbs.AddRange(kept); return null;
        }

        // the wind veers a little every round: read the grass again before each shot
        static void Veer(GaleState g)
        {
            float a = ((float)g.rng.Next() - .5f) * 2 * WindTurn;
            float s = g.field.wind.Len + ((float)g.rng.Next() - .5f) * .8f;
            s = Math.Max(WindMin, Math.Min(WindMax, s));
            g.field.wind = g.field.wind.Norm.Rotate(a) * s;
        }

        static void Tailwind(GaleState g)
        {
            var dir = (g.Foe.body.p - g.me.p).Norm;
            // 12-05 (WP-3B): a rail may end exactly on the guardian. Keep a full wind there too.
            if (dir.Len2 == 0) dir = g.field.wind.Len2 > 0 ? g.field.wind.Norm : new GV(0, 1);
            g.field.wind = dir * WindMax;
        }

        // ---- endings ----
        public static string NetFor(GaleState g) => g.Boss ? null : Stealth.PickNet(g.b.inventory);

        static bool IsFavouriteBait(GaleState g, GaleFoe foe) =>
            g.b.bait.TryGetValue(foe.mon.uid, out var bm) && bm >= 1.49;

        // a circle drawn round a calm wild pet: one net closes round it (needs a net in the bag)
        public static bool TakeHome(GaleState g, GaleFoe foe)
        {
            if (g.b.over != null || foe == null || foe.fled || !foe.Calm) return false;
            var net = NetFor(g); if (net == null) return false;
            g.b.used[net] = (g.b.used.TryGetValue(net, out var u) ? u : 0) + 1;
            Inventory.RemoveItem(g.b.inventory, net, 1);
            Reward(g, foe);
            g.b.caughtUid = foe.mon.uid; g.b.caughtFavourite = IsFavouriteBait(g, foe); g.b.over = "caught";
            return true;
        }

        // ThrowVineNet is deterministic. Favourite food changes affection on capture, not these odds.
        public static int VineNetPercent(GaleState g, GaleFoe foe)
        {
            if (g == null || g.Boss || g.b.over != null || foe == null || foe.fled || foe.calm < CalmFriendly) return 0;
            return Inventory.CountOf(g.b.inventory, "item_net_vine") > 0 ? 100 : 0;
        }

        // a vine net can catch a friendly wild pet directly once calm >= 60 (CalmFriendly)
        public static bool ThrowVineNet(GaleState g, GaleFoe foe)
        {
            if (g == null || g.Boss || g.b.over != null || foe == null || foe.fled || foe.calm < CalmFriendly) return false;
            if (Inventory.CountOf(g.b.inventory, "item_net_vine") <= 0) return false;
            g.b.used["item_net_vine"] = (g.b.used.TryGetValue("item_net_vine", out var u) ? u : 0) + 1;
            Inventory.RemoveItem(g.b.inventory, "item_net_vine", 1);
            foe.calm = CalmMax; Reward(g, foe);
            g.b.caughtUid = foe.mon.uid; g.b.caughtFavourite = IsFavouriteBait(g, foe); g.b.over = "caught";
            return true;
        }

        // let a calm pet go home on its own: a win (exp and clover), no new pet
        public static bool LetGo(GaleState g) { if (g.Boss || g.b.over != null || !AllCalm(g)) return false; g.b.over = "win"; return true; }
        public static void Flee(GaleState g) { if (g.b.over == null) g.b.over = "flee"; }

        // ---- the circle gesture ----
        public static bool CloseCircle(GaleState g, GaleFoe foe, IList<GV> pts, GV centre, float minRadius)
        {
            if (g == null || g.b.over != null || foe == null || !foe.Calm || foe.fled || !g.foes.Contains(foe) || !Encircles(pts, centre, minRadius)) return false;
            if (g.b.practice) { g.b.over = "win"; return true; }        // a hug, no net
            if (!g.Boss) return TakeHome(g, foe);
            // 12-13 (QX-A r3): Book XP exactly once at circle success. Battle.Finish owns the daily multiplier.
            Reward(g, foe);
            g.b.over = "win"; return true;
        }

        // Screen points of a finger stroke. True when the stroke winds (almost) all the way round `centre` and keeps at least
        // `minRadius` away from it on average: a loop round the pet, not a scribble on it or a line past it.
        public static bool Encircles(IList<GV> pts, GV centre, float minRadius)
        {
            return CheckCircle(pts, centre, minRadius) == CircleStatus.Complete;
        }

        public enum CircleStatus { TooShort, Open, TooSmall, Complete }

        // Keep UI feedback and capture on the same winding and radius thresholds.
        public static CircleStatus CheckCircle(IList<GV> pts, GV centre, float minRadius)
        {
            if (pts == null || pts.Count < 8) return CircleStatus.TooShort;
            double wind = 0; float sum = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                var d = pts[i] - centre; sum += d.Len;
                if (i == 0) continue;
                var a = pts[i - 1] - centre;
                if (a.Len2 < 1e-6f || d.Len2 < 1e-6f) continue;
                wind += Math.Atan2(GV.Cross(a, d), GV.Dot(a, d));
            }
            if (!(Math.Abs(wind) >= Math.PI * 2 * .82)) return CircleStatus.Open;
            return sum / pts.Count >= minRadius ? CircleStatus.Complete : CircleStatus.TooSmall;
        }
    }
}
