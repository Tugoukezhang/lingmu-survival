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

    // something that moves on the arena floor: my pet or a wild pet
    public class GaleBody { public GV p, v; public float r, mass = 1; }

    public class GaleField
    {
        public float radius;                                   // the stone rim: bodies bounce off it
        public List<GaleRock> rocks = new List<GaleRock>();
        public GV wind;                                        // m/s², pushes a moving body along
    }

    public class GaleFoe
    {
        public Mon mon; public GaleBody body; public string temper;   // bold | shy (Stealth.Temper)
        public int calm; public bool rewarded;
        public bool Calm => calm >= Gale.CalmMax;
    }

    public class GaleHit
    {
        public float t; public string kind;                    // rock | rim | body
        public int index;                                      // rock index, or which body (0 = my pet when a wild pet moves)
        public GV at, normal; public float speed;              // contact point, its normal, approach speed (m/s)
        public int banks;                                      // rock / rim bounces before this contact in this shot
        public bool downwind;                                  // moving with the wind when it touched
        public int calm;                                       // calm the wild pet gained (my shots)
        public int vigor;                                      // 活力 my pet lost (a wild pet's charge)
        public bool calmed;                                    // this touch filled the wild pet's calm
    }

    public class GaleShot
    {
        public GaleBody mover; public bool mine;
        public List<GV> path = new List<GV>();                // mover position every step
        public List<List<GV>> others = new List<List<GV>>();  // every other body, every step
        public List<GaleHit> hits = new List<GaleHit>();
        public float duration;
        public GV end;
    }

    public class GaleState
    {
        public BattleState b;
        public GaleField field;
        public GaleBody me;
        public List<GaleFoe> foes = new List<GaleFoe>();
        public int turn;                                       // my shots so far
        public int seed;
        public Mulberry32 rng;
        public string note;                                    // what the last wild turn did (for the hint line)
        public Mon Pet => Battle.Active(b, "me");
        public GaleFoe Foe => foes[0];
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
        public const float CalmBase = 18;
        public const float BankBonus = .4f; public const int BankCap = 3;
        public const float DownwindBonus = 1.3f;
        public const int AmbushCalm = 30;                      // walked into a pet that had not noticed you
        public const int CalmFriendly = 60;                    // from here a wild pet stops charging / running
        public const float ChargeSpeed = 8.5f;
        public const float ChargeSoft = .6f;                   // a charge tires your pet less than a skill used to hurt it
        public const int ShyPatience = 7;                      // a shy pet that is still scared after this many of your shots runs off

        public static int Seed(string foeUid, int day)
        {
            unchecked { int h = day * 7919; foreach (char c in foeUid ?? "") h = h * 31 + c; return h & 0x7fffffff; }
        }

        // a battle made from the ordinary BattleState (party, the wild group, the bag), so finishing it goes through
        // Battle.Finish like before: exp, clover, the caught pet joining, the island remembering the pet is gone
        public static GaleState Create(BattleState b, int seed)
        {
            var rng = new Mulberry32(seed);
            var g = new GaleState { b = b, seed = seed, rng = rng, field = new GaleField { radius = Radius } };
            float a = (float)(rng.Next() * Math.PI * 2);
            g.field.wind = new GV(1, 0).Rotate(a) * (WindMin + (float)rng.Next() * (WindMax - WindMin));
            g.me = new GaleBody { p = new GV(0, -Radius * .58f), r = PetR };
            // phase 1: the wild pet you touched (the group's leader) is the one on the field
            var lead = b.foe.mons[0];
            g.foes.Add(new GaleFoe { mon = lead, temper = Stealth.TemperOf(lead.species), calm = b.ambush ? AmbushCalm : 0,
                body = new GaleBody { p = new GV(0, Radius * .34f), r = FoeR, mass = FoeMass } });
            PlaceRocks(g);
            return g;
        }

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
                if (g.field.rocks.Any(o => (p - o.p).Len < r + o.r + 1.25f)) continue;
                // keep the straight lane from my pet to the wild pet open on the first turn
                var lane = g.foes[0].body.p - g.me.p; float t = Clamp01(GV.Dot(p - g.me.p, lane) / lane.Len2);
                if ((g.me.p + lane * t - p).Len < r + .75f) continue;
                g.field.rocks.Add(new GaleRock { p = p, r = r });
            }
        }

        public static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
        public static GV LaunchVelocity(GV dir, float power) => dir.Norm * (MinLaunch + (MaxLaunch - MinLaunch) * Clamp01(power));

        // ---- the simulation ----
        // Moves `mover` from its place with velocity `launch` until it stops. `others` can be shoved. Works on copies.
        public static GaleShot Simulate(GaleField f, GaleBody mover, IList<GaleBody> others, GV launch, float maxTime = MaxTime)
        {
            var m = new GaleBody { p = mover.p, v = launch, r = mover.r, mass = mover.mass };
            var bodies = others.Select(o => new GaleBody { p = o.p, v = new GV(0, 0), r = o.r, mass = o.mass }).ToList();
            var shot = new GaleShot { mover = m };
            foreach (var _ in bodies) shot.others.Add(new List<GV>());
            int banks = 0; var lastTouch = new float[bodies.Count]; for (int i = 0; i < lastTouch.Length; i++) lastTouch[i] = -9;
            var windDir = f.wind.Norm;
            float t = 0;
            void Record() { shot.path.Add(m.p); for (int i = 0; i < bodies.Count; i++) shot.others[i].Add(bodies[i].p); }
            Record();
            while (t < maxTime)
            {
                t += Dt;
                float speed = m.v.Len;
                var dir = m.v.Norm;
                var acc = f.wind * Clamp01(speed / WindFade) - m.v * Drag - dir * Roll;
                m.v += acc * Dt;
                if (GV.Dot(m.v, dir) <= 0 && speed < 1) m.v = new GV(0, 0);   // friction never pushes it backwards
                m.p += m.v * Dt;
                // shoved bodies slide a little and stop quickly
                foreach (var o in bodies)
                {
                    if (o.v.Len2 < 1e-4f) { o.v = new GV(0, 0); continue; }
                    o.v = o.v * (float)Math.Max(0, 1 - 5.5 * Dt); o.p += o.v * Dt;
                    KeepInside(f, o);
                }
                // rocks
                for (int i = 0; i < f.rocks.Count; i++)
                {
                    var rk = f.rocks[i]; var d = m.p - rk.p; float min = rk.r + m.r;
                    if (d.Len2 >= min * min) continue;
                    var n = d.Norm; m.p = rk.p + n * min;
                    float vn = GV.Dot(m.v, n); if (vn >= 0) continue;
                    shot.hits.Add(new GaleHit { t = t, kind = "rock", index = i, at = rk.p + n * rk.r, normal = n, speed = -vn, banks = banks });
                    m.v -= n * ((1 + RockBounce) * vn); banks++;
                }
                // the rim
                float lim = f.radius - m.r;
                if (m.p.Len2 > lim * lim)
                {
                    var n = -m.p.Norm; m.p = -n * lim;
                    float vn = GV.Dot(m.v, n);
                    if (vn < 0)
                    {
                        shot.hits.Add(new GaleHit { t = t, kind = "rim", at = -n * f.radius, normal = n, speed = -vn, banks = banks });
                        m.v -= n * ((1 + RimBounce) * vn); banks++;
                    }
                }
                // other bodies: a soft elastic bump, the heavier one moves less
                for (int i = 0; i < bodies.Count; i++)
                {
                    var o = bodies[i]; var d = m.p - o.p; float min = o.r + m.r;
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
                }
                Record();
                if (t > .15f && m.v.Len < StopSpeed) break;
            }
            shot.duration = t; shot.end = m.p;
            return shot;
        }

        static void KeepInside(GaleField f, GaleBody o)
        {
            float lim = f.radius - o.r;
            if (o.p.Len2 > lim * lim) { var n = o.p.Norm; o.p = n * lim; float vn = GV.Dot(o.v, n); if (vn > 0) o.v -= n * (2 * vn); }
            foreach (var rk in f.rocks)
            {
                var d = o.p - rk.p; float min = rk.r + o.r;
                if (d.Len2 < min * min) { var n = d.Norm; o.p = rk.p + n * min; float vn = GV.Dot(o.v, n); if (vn < 0) o.v -= n * (2 * vn); }
            }
        }

        // calm from one friendly bump 【建议】
        public static int CalmGain(float speed, int banks, bool downwind, int myLevel, int foeLevel)
        {
            float speedF = .55f + .9f * Clamp01(speed / 9f);
            float bankF = 1 + BankBonus * Math.Min(banks, BankCap);
            float windF = downwind ? DownwindBonus : 1;
            float levelF = Math.Max(.7f, Math.Min(1.5f, (myLevel + 6f) / (foeLevel + 6f)));
            return Math.Max(1, (int)Math.Round(CalmBase * speedF * bankF * windF * levelF));
        }

        // what the aiming line shows: the path up to the first thing it touches, and a little after (to show the bounce)
        public static GaleShot Preview(GaleState g, GV dir, float power) =>
            Simulate(g.field, g.me, g.foes.Select(f => f.body).ToList(), LaunchVelocity(dir, power));

        public static int PreviewCut(GaleShot s, float after = .22f)
        {
            float until = s.hits.Count > 0 ? s.hits[0].t + after : s.duration;
            return Math.Min(s.path.Count - 1, (int)Math.Ceiling(until / Dt));
        }

        // ---- my turn ----
        public static GaleShot Shoot(GaleState g, GV dir, float power)
        {
            if (g.b.over != null) return null;
            var shot = Simulate(g.field, g.me, g.foes.Select(f => f.body).ToList(), LaunchVelocity(dir, power));
            shot.mine = true;
            var pet = g.Pet;
            foreach (var h in shot.hits.Where(h => h.kind == "body"))
            {
                var foe = g.foes[h.index]; if (foe.Calm) continue;
                h.calm = CalmGain(h.speed, h.banks, h.downwind, pet.level, foe.mon.level);
                foe.calm = Math.Min(CalmMax, foe.calm + h.calm);
                if (foe.Calm) { h.calmed = true; Reward(g, foe); }
            }
            g.me.p = shot.end;
            for (int i = 0; i < g.foes.Count; i++) g.foes[i].body.p = shot.others[i][shot.others[i].Count - 1];
            g.turn++;
            return shot;
        }

        // a calmed wild pet counts like a won fight: exp for the pet that calmed it, clover
        static void Reward(GaleState g, GaleFoe foe)
        {
            if (foe.rewarded) return; foe.rewarded = true;
            var pet = g.Pet; int exp = PetMath.ExpForKO(foe.mon.level);
            g.b.exp[pet.uid] = (g.b.exp.TryGetValue(pet.uid, out var e) ? e : 0) + exp;
            g.b.clover += Battle.CloverPerLevel * foe.mon.level;
            if (!g.b.defeated.Contains(foe.mon.uid)) g.b.defeated.Add(foe.mon.uid);
        }

        public static bool AllCalm(GaleState g) => g.foes.All(f => f.Calm);

        // ---- the wild pets' turn ----
        // bold: charges at your pet (the wind bends its run too); shy: hops away from you; calm enough: stays put.
        public class WildTurn { public GaleFoe foe; public string act; public GaleShot shot; public GV from, to; public bool swapped; public string swapName; }

        public static List<WildTurn> WildActs(GaleState g)
        {
            var list = new List<WildTurn>();
            g.note = null;
            if (g.b.over != null) return list;
            foreach (var foe in g.foes)
            {
                if (foe.Calm || foe.calm >= CalmFriendly) { list.Add(new WildTurn { foe = foe, act = foe.Calm ? "sit" : "wait", from = foe.body.p, to = foe.body.p }); continue; }
                if (foe.temper == "shy")
                {
                    if (g.turn >= ShyPatience) { g.b.over = "flee"; g.note = "run"; list.Add(new WildTurn { foe = foe, act = "run", from = foe.body.p, to = foe.body.p }); return list; }
                    var to = HopSpot(g, foe);
                    list.Add(new WildTurn { foe = foe, act = "hop", from = foe.body.p, to = to }); foe.body.p = to;
                    if (g.turn >= ShyPatience - 2) g.note = "restless";
                    continue;
                }
                // bold: a run at my pet, aimed a little off so it can miss behind a rock
                var aim = (g.me.p - foe.body.p).Rotate(((float)g.rng.Next() - .5f) * .18f);
                var shot = Simulate(g.field, foe.body, new List<GaleBody> { g.me }, aim.Norm * ChargeSpeed, 2.2f);
                var pet = g.Pet;
                foreach (var h in shot.hits.Where(h => h.kind == "body"))
                {
                    var foeMon = foe.mon;
                    var skill = foeMon.skills.FirstOrDefault(id => (GameData.Skill(id)?.power ?? 0) > 0) ?? "tackle";
                    int dmg = Math.Max(1, (int)Math.Round(Battle.ExpectedDamage(foeMon, pet, skill) * ChargeSoft));
                    h.vigor = Math.Min(dmg, pet.hp); pet.hp -= h.vigor;
                    break;   // one touch tires your pet once per charge
                }
                foe.body.p = shot.end; g.me.p = shot.others[0][shot.others[0].Count - 1];
                var turn = new WildTurn { foe = foe, act = "charge", shot = shot, from = shot.path[0], to = shot.end };
                list.Add(turn);
                if (pet.hp <= 0) { NextPet(g, turn); if (g.b.over != null) return list; }
            }
            Veer(g);
            return list;
        }

        // my pet is tired: the next healthy one in the party comes out where the first one started; none left → lost
        static void NextPet(GaleState g, WildTurn turn)
        {
            int next = g.b.me.mons.FindIndex(m => m.hp > 0);
            if (next < 0) { g.b.over = "lose"; return; }
            g.b.me.active = next; g.me.p = new GV(0, -Radius * .58f);
            if (Overlaps(g, g.me.p, PetR)) g.me.p = FreeSpot(g, g.me.p, PetR);
            turn.swapped = true; turn.swapName = g.Pet.name;
        }

        static bool Overlaps(GaleState g, GV p, float r) =>
            g.field.rocks.Any(k => (p - k.p).Len < k.r + r + .1f) || g.foes.Any(f => (p - f.body.p).Len < f.body.r + r + .1f);

        static GV FreeSpot(GaleState g, GV near, float r)
        {
            for (int i = 0; i < 60; i++)
            {
                var p = near + new GV(0, .3f + i * .05f).Rotate(i * 2.4f);
                if (p.Len < g.field.radius - r - .2f && !Overlaps(g, p, r)) return p;
            }
            return near;
        }

        // a shy pet's hop: 1.8–2.8 m, away from my pet, inside the rim and clear of rocks
        static GV HopSpot(GaleState g, GaleFoe foe)
        {
            var away = (foe.body.p - g.me.p).Norm; if (away.Len2 < .5f) away = new GV(0, 1);
            GV best = foe.body.p; float bestScore = float.MinValue;
            for (int i = 0; i < 24; i++)
            {
                var d = away.Rotate(((float)g.rng.Next() - .5f) * 2.4f) * (1.8f + (float)g.rng.Next());
                var p = foe.body.p + d;
                if (p.Len > g.field.radius - foe.body.r - .35f) continue;
                if (g.field.rocks.Any(k => (p - k.p).Len < k.r + foe.body.r + .15f)) continue;
                if ((p - g.me.p).Len < foe.body.r + PetR + .8f) continue;
                float score = (p - g.me.p).Len - .3f * p.Len;
                if (score > bestScore) { bestScore = score; best = p; }
            }
            return best;
        }

        // the wind veers a little every round: read the grass again before each shot
        static void Veer(GaleState g)
        {
            float a = ((float)g.rng.Next() - .5f) * 2 * WindTurn;
            float s = g.field.wind.Len + ((float)g.rng.Next() - .5f) * .8f;
            s = Math.Max(WindMin, Math.Min(WindMax, s));
            g.field.wind = g.field.wind.Norm.Rotate(a) * s;
        }

        // ---- endings ----
        public static string NetFor(GaleState g) => Stealth.PickNet(g.b.inventory);

        // a circle drawn round a calm wild pet: one net closes round it (needs a net in the bag)
        public static bool TakeHome(GaleState g, GaleFoe foe)
        {
            if (g.b.over != null || !foe.Calm) return false;
            var net = NetFor(g); if (net == null) return false;
            g.b.used[net] = (g.b.used.TryGetValue(net, out var u) ? u : 0) + 1;
            Inventory.RemoveItem(g.b.inventory, net, 1);
            g.b.caughtUid = foe.mon.uid; g.b.over = "caught";
            return true;
        }

        // let a calm pet go home on its own: a win (exp and clover), no new pet
        public static bool LetGo(GaleState g) { if (g.b.over != null || !AllCalm(g)) return false; g.b.over = "win"; return true; }
        public static void Flee(GaleState g) { if (g.b.over == null) g.b.over = "flee"; }

        // ---- the circle gesture ----
        // Screen points of a finger stroke. True when the stroke winds (almost) all the way round `centre` and keeps at least
        // `minRadius` away from it on average: a loop round the pet, not a scribble on it or a line past it.
        public static bool Encircles(IList<GV> pts, GV centre, float minRadius)
        {
            if (pts == null || pts.Count < 8) return false;
            double wind = 0; float sum = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                var d = pts[i] - centre; sum += d.Len;
                if (i == 0) continue;
                var a = pts[i - 1] - centre;
                if (a.Len2 < 1e-6f || d.Len2 < 1e-6f) continue;
                wind += Math.Atan2(GV.Cross(a, d), GV.Dot(a, d));
            }
            return Math.Abs(wind) >= Math.PI * 2 * .82 && sum / pts.Count >= minRadius;
        }
    }
}
