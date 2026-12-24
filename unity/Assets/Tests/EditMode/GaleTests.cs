// 「乘风」 battle rules (Rules/Gale.cs, docs/23 phase 1): the wind bends a shot, rocks and the rim bounce it, bumps raise
// the wild pet's calm (more with the wind and after a bounce), the aiming line is the real path, the circle gesture,
// and a calmed pet finishing through Battle.Finish like a caught one.
using System.Collections.Generic;
using System.Linq;
using Lingmu.Rules;
using NUnit.Framework;

public class GaleTests
{
    static GaleState New(string me = "fox", string foe = "acorn", int seed = 7, int myLevel = 5, int foeLevel = 5, List<ItemStack> inv = null)
    {
        var b = Battle.Create(new List<PetInstance> { Checks.Pet(me, "me", myLevel) }, new List<PetInstance> { Checks.Pet(foe, "w", foeLevel) },
            inv ?? Checks.Inv(("item_net_grass", 2)), Checks.Const(.5));
        return Gale.Create(b, seed);
    }

    // a field with nothing on it but the rim
    static GaleField Empty(GV wind) => new GaleField { radius = Gale.Radius, wind = wind };

    static GaleState Boss(int seed = 7, bool party = false)
    {
        var b = party ? Party(seed: seed).b : New(seed: seed, inv: Checks.Inv(("item_net_grass", 1), ("item_net_vine", 1), ("item_berry", 2))).b;
        return Gale.CreateBoss(b, seed);
    }

    // 12-13 (QX, battle 2.0): Isolate the optical tests from both kinds of deflector.
    static GaleState BossLane(bool party = false)
    {
        var g = Boss(party: party);
        g.field = Empty(default);
        return g;
    }

    [Test] public void 雾林之主独自守塔_满级队伍仍高三级_普通星熊照旧()
    {
        var b = Party(active: 1).b; b.me.mons[2].level = PetMath.MaxLevel; b.ambush = true;
        var g = Gale.CreateBoss(b, 11); var foe = g.Foe;
        Assert.AreEqual(1, g.foes.Count); Assert.AreSame(foe.mon, Battle.Active(b, "foe"));
        Assert.AreEqual(("starbear", PetMath.MaxLevel + 3, "boss", 0), (foe.mon.species, foe.mon.level, foe.temper, foe.calm));
        Assert.AreEqual((1.15f, 4f, new GV(0, Gale.Radius * .30f)), (foe.body.r, foe.body.mass, foe.body.p));
        Assert.AreEqual(3, g.fog.Count); Assert.IsNotEmpty(g.field.rocks);
        foreach (var f in g.fog)
        {
            Assert.AreEqual(("fog", .55f, 99f), (f.kind, f.r, f.mass));
            Assert.AreEqual(1.9f, (f.p - foe.body.p).Len, .0001);
            Assert.IsTrue(g.field.rocks.All(k => (k.p - f.p).Len >= k.r + f.r));
            Assert.IsTrue(g.fog.Where(other => other != f).All(other => System.Math.Abs((other.p - f.p).Len - 1.9 * System.Math.Sqrt(3)) < .0001));
        }
        var wild = New(foe: "starbear", inv: Checks.Inv(("item_net_grass", 1)));
        Assert.IsFalse(wild.Boss); Assert.AreEqual("shy", wild.Foe.temper); Assert.AreEqual(Gale.FoeR, wild.Foe.body.r);
        Assert.AreEqual("hop", Gale.WildActs(wild)[0].act); Assert.AreEqual("item_net_grass", Gale.NetFor(wild));
    }

    [Test] public void 三团雾也给反弹石留下位置()
    {
        for (int seed = 1; seed <= 400; seed++)
        {
            var g = Boss(seed);
            Assert.That(g.field.rocks.Count, Is.InRange(3, 4), $"种子 {seed}");
            Assert.IsTrue(g.field.rocks.All(k => g.fog.All(f => (k.p - f.p).Len >= k.r + f.r)));
        }
    }

    [Test] public void 雾罩挡安心_没沾光会反弹_首领从不移动或逃走()
    {
        // 12-13 (QX, battle 2.0): Use the bare lane for reflection.
        var g = BossLane();
        var at = g.Foe.body.p; g.fog.RemoveRange(1, 2); var fog = g.fog[0]; fog.p = new GV(3, -1);
        g.me.p = at - new GV(0, 2.4f);
        var shot = Gale.Shoot(g, new GV(0, 1), .6f);
        Assert.IsTrue(shot.hits.Any(h => h.kind == "body" && h.blocked && h.calm == 0));
        Assert.IsTrue(shot.others[0].All(p => p.Equals(at))); Assert.AreEqual(0, g.Foe.calm);
        g.me.p = new GV(3, -3); shot = Gale.Shoot(g, new GV(0, 1), .35f);
        var bank = shot.hits.First(h => h.kind == "fog"); Assert.AreEqual(0, bank.banks);
        Assert.IsTrue(shot.end.y < fog.p.y - fog.r); Assert.AreEqual(1, g.fog.Count);
        // 12-13 (QX-A r3): The guardian holds its ground while taking the advertised turn.
        for (int i = 0; i < Gale.ShyPatience + 3; i++)
        {
            var intent = Gale.BossIntent(g);
            g.turn++; Assert.AreEqual(intent, Gale.WildActs(g).Single().act);
        }
        Assert.AreEqual(at, g.Foe.body.p); Assert.IsFalse(g.Foe.fled); Assert.IsNull(g.b.over);
    }

    [Test] public void 光束驱雾_预览不改场面_每步可重放_光只留一发()
    {
        var dir = Gale.BeamDir;
        GaleState Lane()
        {
            // 12-13 (QX, battle 2.0): Isolate the beam crossing.
            var g = BossLane();
            g.me.p = Gale.BeamApex + dir; g.fog[0].p = Gale.BeamApex + dir * 4.1f;
            return g;
        }
        var a = Lane(); var b = Lane();
        var preview = Gale.Preview(a, dir, .8f); Assert.AreEqual(3, a.fog.Count);
        var live = Gale.Shoot(a, dir, .8f); var twin = Gale.Shoot(b, dir, .8f);
        Assert.IsTrue(live.hits.Any(h => h.kind == "fogbreak")); Assert.AreEqual(0f, live.litAt[0]);
        CollectionAssert.AreEqual(preview.path, live.path); CollectionAssert.AreEqual(live.path, twin.path);
        CollectionAssert.AreEqual(live.hits.Select(h => (h.t, h.kind, h.calm, h.at)), twin.hits.Select(h => (h.t, h.kind, h.calm, h.at)));
        Assert.AreEqual(2, a.fog.Count); Assert.AreEqual(a.rng.Next(), b.rng.Next());
        a.me.p = new GV(3, -3); a.fog[0].p = new GV(3, -1);
        Assert.AreEqual("fog", Gale.Shoot(a, new GV(0, 1), .4f).hits[0].kind);
    }

    [Test] public void 光点属于穿过它的队友_风轨也会沾光驱雾()
    {
        // 12-13 (QX, battle 2.0): Use a bare relay lane.
        var g = BossLane(true);
        g.me.p = new GV(0, -4); g.team[1].p = new GV(0, -2.3f); g.team[2].p = new GV(3, -2);
        g.fog.RemoveRange(1, 2); g.fog[0].p = new GV(0, .45f);
        g.orbs.Add(new GaleOrb { p = new GV(0, -.95f) });
        // 12-13 (QX, battle 2.0): The original multiplier test uses the unboosted closed tin.
        var shot = Gale.Shoot(g, new GV(0, 1), 1, false);
        Assert.IsTrue(shot.orbsTaken.Any(o => o.by == 1)); Assert.AreEqual(-1f, shot.litAt[0]);
        Assert.IsTrue(shot.hits.Any(h => h.kind == "fogbreak" && h.by == 1)); Assert.IsEmpty(g.fog);
        var combo = shot.hits.First(h => h.combo && h.calm > 0); var mate = g.b.me.mons[combo.by]; var target = g.Foe.mon;
        int gain = Gale.CalmGain(combo.speed, combo.banks, combo.downwind, mate.level, target.level,
            Gale.ElementFactor(mate.element, target.element), Gale.SkillBonuses(mate, target.element).calmMult);
        Assert.AreEqual(System.Math.Round((System.Math.Round(gain * Gale.ComboBonus) + Gale.OrbCalm) * Gale.BossCalmFactor), combo.calm);
        var rail = Boss(); rail.bond = Gale.BondMax; rail.fog.RemoveRange(1, 2);
        rail.fog[0].p = new GV(0, -.5f); rail.orbs.Add(new GaleOrb { p = rail.me.p });
        // 12-13 (QX, battle 2.0): Hold the original rail speed and multiplier constant.
        shot = Gale.RideRail(rail, new[] { rail.me.p, rail.Foe.body.p }, false);
        Assert.IsTrue(shot.hits.Any(h => h.kind == "fogbreak"));
        var hit = shot.hits.Single(h => h.kind == "body"); var pet = rail.Pet; var foe = rail.Foe.mon;
        var plain = Gale.CalmGain(hit.speed, 0, false, pet.level, foe.level, Gale.ElementFactor(pet.element, foe.element), Gale.SkillBonuses(pet, foe.element).calmMult);
        Assert.AreEqual(System.Math.Round((System.Math.Round(plain * Gale.RailBonus) + Gale.OrbCalm) * Gale.BossCalmFactor), hit.calm);
        Assert.IsNull(rail.b.over); Assert.IsEmpty(rail.fog); Assert.AreEqual(0, rail.bond);
        // 12-13 (QX-A r3): The last veil now stuns the guardian for its next action.
        rail.me.p = new GV(2, -2); Gale.WildActs(rail);
        Assert.IsFalse(rail.Foe.dazed);
        Assert.AreEqual((rail.Foe.body.p - rail.me.p).Norm * Gale.WindMax, rail.field.wind);
    }

    [Test] public void 风轨穿过扇形才沾光_没光撞雾会折返并记一跳反弹()
    {
        // 12-13 (QX, battle 2.0): Isolate the edge of the light cone.
        var g = BossLane(); g.bond = Gale.BondMax;
        var start = g.me.p;
        float L = Gale.BeamLength;   // 12-05: follows the beam length (3.2 -> 4.2 m after the balance study)
        foreach (var (degrees, length, inside) in new[] { (-24f, L - .01f, true), (24f, L - .01f, true), (26f, 2f, false), (-26f, 2f, false), (0f, L + .01f, false) })
        {
            g.me.p = Gale.BeamApex + Gale.BeamDir.Rotate(degrees * (float)System.Math.PI / 180) * length;
            Assert.AreEqual(inside, Gale.Preview(g, Gale.BeamDir, .3f).litAt[0] == 0);
        }
        g.me.p = start;
        g.fog.RemoveRange(1, 2); g.fog[0].p = new GV(-1, .3f);
        var through = Gale.RideRail(g, new[] { g.me.p, Gale.BeamApex + Gale.BeamDir * 2, g.fog[0].p });
        Assert.IsTrue(through.litAt[0] > 0 && through.litAt[0] < through.hits.Single(h => h.kind == "fogbreak").t);
        Assert.IsEmpty(g.fog); Assert.IsEmpty(through.orbsTaken);
        // 12-13 (QX, battle 2.0): Isolate fog rebound.
        g = BossLane(); g.bond = Gale.BondMax;
        g.me.p = new GV(2.8f, -2.8f); g.fog.RemoveRange(1, 2); g.fog[0].p = new GV(2.8f, -.6f);
        g.orbs.Add(new GaleOrb { p = new GV(2.8f, .8f) });
        var bounce = Gale.RideRail(g, new[] { g.me.p, new GV(2.8f, 2) });
        var bank = bounce.hits.First(h => h.kind == "fog");
        Assert.IsTrue(bounce.hits.Any(h => h.t > bank.t && h.kind == "rim" && h.banks == 1));
        Assert.AreEqual(1, g.fog.Count); Assert.AreEqual(1, g.orbs.Count);
    }

    [Test] public void 同一发先撞首领再破最后的雾_不会补算安心()
    {
        var g = Boss(); g.bond = Gale.BondMax; g.fog.RemoveRange(1, 2); g.fog[0].p = new GV(3, 1.5f);
        g.orbs.Add(new GaleOrb { p = g.me.p });
        var shot = Gale.RideRail(g, new[] { g.me.p, g.Foe.body.p, g.fog[0].p });
        var hit = shot.hits.Single(h => h.kind == "body"); var broken = shot.hits.Single(h => h.kind == "fogbreak");
        Assert.IsTrue(hit.t < broken.t && hit.blocked); Assert.IsEmpty(g.fog); Assert.AreEqual(0, g.Foe.calm);
    }

    [Test] public void 首领只能画圈安抚_网和零食均不消耗()
    {
        // 12-13 (QX, battle 2.0): Only the boss remains on this lane.
        var g = BossLane(); g.fog.Clear();
        g.Foe.calm = Gale.CalmMax - 1;
        Assert.IsNull(Gale.NetFor(g)); Assert.IsFalse(Gale.ThrowVineNet(g, g.Foe));
        Assert.IsFalse(Gale.FeedSnack(g, g.Foe, "item_berry").ok); Assert.IsFalse(Gale.QuickCalm(g));
        var shot = Gale.Shoot(g, g.Foe.body.p - g.me.p, 1);
        Assert.IsTrue(shot.hits.Any(h => h.calmed)); Assert.IsTrue(Gale.AllCalm(g)); Assert.IsNull(g.b.over);
        Assert.IsFalse(Gale.TakeHome(g, g.Foe)); Assert.IsFalse(Gale.LetGo(g));
        var circle = Enumerable.Range(0, 33).Select(i => new GV(2, 0).Rotate(i * (float)System.Math.PI / 16)).ToList();
        Assert.IsFalse(Gale.CloseCircle(g, g.Foe, circle, new GV(5, 0), 1));
        Assert.IsTrue(Gale.CloseCircle(g, g.Foe, circle, default, 1));
        Assert.AreEqual("win", g.b.over); Assert.IsNull(g.b.caughtUid); Assert.IsEmpty(g.b.used); Assert.AreEqual(0, g.b.clover);
    }

    [Test] public void 第八夜从真实开局破雾到画圈_空背包也能完章()
    {
        var party = new List<PetInstance> { PetMath.CreateStarter("fox", 5, "p0") };
        var boss = Gale.BossPet(5);
        var b = Battle.Create(party, new List<PetInstance> { boss }, new List<ItemStack>());
        var g = Gale.CreateBoss(b, Gale.Seed(boss.uid, 8));
        // 12-13 (QX-A r3): Replay the demo and real previews. Wind now pushes the tin off the old five fixed bearings. 建议
        while (!Gale.AllCalm(g) && g.turn < 30)
        {
            var direction = GaleBalanceTests.FollowRoute(g, out float power);
            Gale.Shoot(g, direction, power);
            if (!Gale.AllCalm(g)) Gale.WildActs(g);
        }
        Assert.IsEmpty(g.fog); Assert.AreEqual(Gale.CalmMax, g.Foe.calm); Assert.IsNull(b.over);
        var loop = Enumerable.Range(0, 33).Select(i => new GV(1, 0).Rotate(i * (float)System.Math.PI / 16)).ToList();
        Assert.IsTrue(Gale.CloseCircle(g, g.Foe, loop, default, .5f)); Assert.AreEqual("win", b.over);
        Assert.IsNull(b.caughtUid); Assert.IsEmpty(b.used);
    }

    // 12-13 (QX-A r3): Verify the actual HUD strings, preview order, mode identity and transfer, not just the selected lid. 建议
    [Test] public void 传光提示只在开罐且有伙伴接应时出现()
    {
        Assert.AreEqual("沾光·破罩", Gale.ModeHint(Boss(), true));
        var g = Boss(party: true);
        Assert.AreEqual("传光·破罩", Gale.ModeHint(g, true));
        Assert.AreEqual("沾光·破罩", Gale.ModeHint(g, false));
        foreach (var mate in g.team) if (mate != g.me) mate.r = 0;
        Assert.AreEqual("沾光·破罩", Gale.ModeHint(g, true));
        g.fog.Clear();
        StringAssert.Contains("安心", Gale.ModeHint(g, true));
    }

    [Test] public void 首领按雾罩推荐_首弹示范先沾光再破罩()
    {
        foreach (bool party in new[] { false, true })
        {
            var g = Boss(7, party);
            Assert.IsFalse(Gale.AutoOpen(g));
            StringAssert.Contains("破罩", Gale.ModeHint(g, false));
            StringAssert.Contains("破罩", Gale.ModeHint(g, true));
            var demo = Gale.FirstRoute(g, out var dir);
            Assert.IsNotNull(demo);
            Assert.AreEqual(0, g.turn);
            Assert.AreEqual(Gale.VeilMax, g.fog.Count);
            var shot = Gale.Shoot(g, dir, 1);
            CollectionAssert.AreEqual(demo.path, shot.path);
            var contact = shot.hits.First(h => h.kind == "fogbreak" && h.by < 0);
            Assert.That(shot.litAt[g.b.me.active], Is.InRange(0f, contact.t));
            Assert.IsNull(Gale.FirstRoute(g, out _));
            g.fog.Clear();
            Assert.IsTrue(Gale.AutoOpen(g));
            StringAssert.Contains("安心", Gale.ModeHint(g, true));
        }
    }

    // 12-13 (QX-A r3): Both lids can carry light into a veil, only the open one hands it to a teammate. 建议
    [Test] public void 开罐吸雾传光_关罐保留光点且不吸雾()
    {
        Assert.AreEqual((.96f, 1.55f, .6f, 1.20f, 1.5f),
            (Gale.OpenSpeed, Gale.OpenCalm, Gale.RelaySpeed, Gale.RelayBonus, Gale.ComboBonus));
        foreach (bool open in new[] { false, true })
        {
            var g = BossLane(true);
            // 12-13 (QX-A r3): Keep the receiving teammate outside the cone so only a hand-off lights it. 建议
            g.me.p = new GV(1, -4); g.team[1].p = new GV(1, -2.3f); g.team[2].p = new GV(-3, -2);
            g.fog.RemoveRange(1, 2); g.fog[0].p = new GV(1, .45f);
            g.orbs.Add(new GaleOrb { p = g.me.p });
            var shot = Gale.Shoot(g, new GV(0, 1), 1, open);
            Assert.GreaterOrEqual(shot.litAt[0], 0);
            Assert.AreEqual(open, shot.litAt[1] >= 0);
            Assert.AreEqual(open, shot.hits.Any(h => h.kind == "fogbreak" && h.by == 1));
            var lane = ComboLane();
            lane.field.wisps.Add(lane.me.p);
            var relay = Gale.Shoot(lane, new GV(0, 1), 1, open);
            Assert.AreEqual(open, relay.hits.Any(h => h.kind == "wisp"));
            Assert.AreEqual(open, lane.field.wisps.Count == 0);
            Assert.Greater(relay.relayHits, 0);
        }
    }

    // 12-13 (QX-A r3): Test a full cycle, legal placement, a skipped action and the maximum, independently of graphics. 建议
    [Test] public void 首领预告与行动逐步一致_推罐招雾回补()
    {
        var g = BossLane();
        g.fog.RemoveAt(0);
        var start = g.me.p;
        foreach (string step in new[] { "起风", "招雾", "雾罩回补" })
        {
            Assert.AreEqual(step, Gale.BossIntent(g));
            Assert.AreEqual(1, g.Foe.countdown);
            g.turn++;
            var act = Gale.WildActs(g).Single();
            Assert.AreEqual(step, act.act);
            if (step == "起风")
            {
                Assert.AreEqual(start, act.origins[0]);
                Assert.AreEqual(.6f, (g.me.p - start).Len, .001f);
                Assert.Greater(g.me.p.Len, start.Len);
            }
            if (step == "招雾") Assert.AreEqual(2, g.field.wisps.Count);
            if (step == "雾罩回补") Assert.IsTrue(g.fog.Contains(act.veil));
        }
        Assert.AreEqual(Gale.VeilMax, g.fog.Count);
        g.Foe.dazed = true;
        Assert.AreEqual("dazed", Gale.WildActs(g).Single().act);
        Assert.AreEqual("起风", Gale.BossIntent(g));
        for (int i = 0; i < 3; i++) Gale.WildActs(g);
        Assert.AreEqual(Gale.VeilMax, g.fog.Count);
        Assert.AreEqual(2, g.field.wisps.Count);
        Assert.LessOrEqual(g.me.p.Len, g.field.radius - g.me.r);
    }

    // 12-13 (QX-A r3): Direct contact caps below friendly, including the breaking hit. A bonus orb still belongs to the same tin. 建议
    [Test] public void 胆小警戒只限制直接碰撞_破壳拾光照付()
    {
        var g = New();
        g.field = Empty(default);
        g.me.p = default;
        g.Foe.body.p = new GV(0, 1.6f);
        g.orbs.Add(new GaleOrb { p = default });
        var hit = Gale.Preview(g, new GV(0, 1), 1, false).hits.First(h => h.kind == "body");
        Assert.IsTrue(hit.broke);
        Assert.Greater(RawGain(g, hit), Gale.ShyContact);
        Assert.AreEqual(12 + Gale.BreakCalm + Gale.OrbCalm, hit.calm);
        g.Foe.calm = Gale.CalmFriendly;
        g.Foe.shell = 0;
        g.orbs.Clear();
        var friendly = Gale.Preview(g, new GV(0, 1), 1, false).hits.First(h => h.kind == "body");
        Assert.AreEqual(System.Math.Min(RawGain(g, friendly), Gale.CalmMax - Gale.CalmFriendly), friendly.calm);
        Assert.AreEqual("wait", Gale.WildActs(g).Single().act);
    }

    // 12-13 (QX-A r3): A lit direct pass through the last veil always works. It does not require a teammate or the recommended lid. 建议
    [Test] public void 开关罐都能借光破最后一罩_只跳过一次()
    {
        foreach (bool open in new[] { false, true })
        {
            var g = BossLane();
            g.fog.RemoveRange(1, 2);
            g.fog[0].p = new GV(0, -.6f);
            g.orbs.Add(new GaleOrb { p = g.me.p });
            var shot = Gale.Shoot(g, new GV(0, 1), 1, open);
            Assert.IsTrue(shot.hits.Exists(h => h.kind == "fogbreak"));
            Assert.AreEqual(0, g.fog.Count);
            Assert.IsTrue(g.Foe.dazed);
            Assert.AreEqual("dazed", Gale.WildActs(g).Single().act);
            Assert.AreEqual("起风", Gale.WildActs(g).Single().act);
        }
    }

    // 12-13 (QX-A r3): A skipped action does not consume patience. Existing friendly and snack thresholds stay intact. 建议
    [Test] public void 胆小倒数四至六_最后两次有预警()
    {
        for (int n = 1; n <= 3; n++)
        {
            var list = Enumerable.Range(0, n).Select(i => Checks.Pet("acorn", "s" + i)).ToList();
            var g = Gale.Create(Battle.Create(new List<PetInstance> { Checks.Pet("fox", "lead") }, list, new List<ItemStack>()), 7);
            Assert.AreEqual(n + 3, g.Foe.countdown);
            for (int i = 1; i <= n + 3; i++)
            {
                g.turn++;
                var act = Gale.WildActs(g).First();
                if (i == n + 3) Assert.AreEqual("run", act.act);
                else
                {
                    Assert.AreEqual("hop", act.act);
                    Assert.LessOrEqual((act.to - act.from).Len, .4001f);
                    Assert.AreEqual(i >= n + 1, g.note == "restless");
                }
            }
            Assert.AreEqual("flee", g.b.over);
        }
    }

    // 12-13 (QX-A r3): Follow GameSession.FinishBattle's reward order and round-trip v5 with and without the route flag. 建议
    [Test] public void 首领首胜仅画圈后给经验_结算卡与存档一致()
    {
        var s = SaveRules.NewGameState(starter: "fox");
        var world = Progress.Of(s);
        world.bridge = world.lighthouseLit = true;
        world.lighthouseStep = Lighthouse.StepCount;
        var lead = s.pets[0];
        var expected = lead.Clone();
        var g = Gale.CreateBoss(Battle.Create(new List<PetInstance> { lead }, new List<PetInstance> { Gale.BossPet(lead.level) },
            new List<ItemStack>()), 7);
        Assert.IsFalse(SaveCodec.Decode(SaveCodec.Encode(s)).state.flags.galeRouteSeen);
        s.flags.galeRouteSeen = true;
        g.fog.Clear();
        g.Foe.calm = Gale.CalmMax;
        var loop = Enumerable.Range(0, 33).Select(i => new GV(1, 0).Rotate(i * (float)System.Math.PI / 16)).ToList();
        Assert.IsFalse(Gale.CloseCircle(g, g.Foe, new GV[0], default, .5f));
        Assert.IsEmpty(g.b.exp);
        Assert.IsTrue(Gale.CloseCircle(g, g.Foe, loop, default, .5f));
        Assert.IsFalse(Gale.CloseCircle(g, g.Foe, loop, default, .5f));
        int amount = PetMath.ExpForKO(g.Foe.mon.level) * PetMath.FirstWinExpMult;
        PetMath.GainExp(expected, amount);
        var card = Battle.Finish(s, g.b);
        Assert.IsTrue(card.firstWin);
        Assert.AreEqual((lead.uid, amount), (card.exp.Single().uid, card.exp.Single().amount));
        Assert.AreEqual(0, card.clover);
        int cash = s.clover;
        Assert.IsTrue(Lighthouse.Complete(s, card.result, out _));
        Assert.IsFalse(Lighthouse.Complete(s, card.result, out _));
        Assert.AreEqual(cash + Lighthouse.RewardClover, s.clover);
        var loaded = SaveCodec.Decode(SaveCodec.Encode(s)).state;
        Assert.AreEqual(5, loaded.version);
        Assert.IsTrue(loaded.flags.galeRouteSeen);
        Assert.AreEqual(s.flags.bellAccounted, loaded.flags.bellAccounted);
        Assert.AreEqual(world.endingPlayed, Progress.Of(loaded).endingPlayed);
        Assert.AreEqual((expected.level, expected.exp), (loaded.Pet(lead.uid).level, loaded.Pet(lead.uid).exp));
    }

    // 12-13 (QX, battle 2.0): Independent settlement checks for the first hit, including integer rounding. 建议
    static int RawGain(GaleState g, GaleHit h) => Gale.CalmGain(h.speed, h.banks, h.downwind, g.Pet.level,
        g.Foe.mon.level, Gale.ElementFactor(g.Pet.element, g.Foe.mon.element), Gale.SkillBonuses(g.Pet, g.Foe.mon.element).calmMult);

    static int ShellGain(GaleHit h, int gain) =>
        System.Math.Min(Gale.CalmMax, h.halved ? System.Math.Max(1, gain / 2) : gain + (h.broke ? 15 : 0));

    // 12-13 (QX, battle 2.0): Probe both sides of each threshold, the single bank premium, the remaining-piece cap and open mode. 建议
    [TestCase(2.99f, 1, 3, false, 0)]
    [TestCase(3f, 0, 3, false, 1)]
    [TestCase(6.99f, 2, 3, false, 2)]
    [TestCase(7f, 0, 3, false, 2)]
    [TestCase(7f, 1, 3, false, 3)]
    [TestCase(9f, 3, 1, false, 1)]
    [TestCase(9f, 3, 3, true, 0)]
    [TestCase(9f, 3, 0, false, 0)]
    public void 碎片按接近速度与反弹计算(float speed, int banks, int left, bool open, int expected) =>
        Assert.AreEqual(expected, Gale.CrackCount(speed, banks, left, open));

    // 12-13 (QX, battle 2.0): Compare actual and previewed motion without an intervening wall. 建议
    [Test] public void 罐盖自动选择与手动覆盖_预览不消耗雾壳()
    {
        var g = New(foe: "fox"); g.field = Empty(default);
        g.me.p = default; g.Foe.body.p = new GV(0, 1.6f);
        var up = new GV(0, 1);
        Assert.AreEqual((3, 3), (g.Foe.shell, g.Foe.shellMax));
        var shy = New().Foe; Assert.AreEqual((2, 2), (shy.shell, shy.shellMax));
        var boss = Boss(); Assert.AreEqual((0, 0, 3), (boss.Foe.shell, boss.Foe.shellMax, boss.fog.Count));
        var closed = Gale.Preview(g, up, 1);
        var open = Gale.Preview(g, up, 1, true);
        Assert.IsFalse(closed.open); Assert.IsTrue(open.open);
        var fast = closed.hits.First(h => h.kind == "body");
        var soft = open.hits.First(h => h.kind == "body");
        Assert.AreEqual((2, 1, true, false), (fast.cracked, fast.shellLeft, fast.halved, fast.broke));
        Assert.AreEqual(RawGain(g, fast) / 2, fast.calm);
        Assert.AreEqual(0, open.cracked); Assert.IsTrue(soft.halved);
        // 12-13 (QX-A r3): A shell blocks the cuddle multiplier, but opening still changes launch speed.
        Assert.AreEqual(RawGain(g, soft) / 2, soft.calm);
        Assert.AreEqual(Gale.OpenSpeed, open.path[1].Len / closed.path[1].Len, .001f);
        Assert.AreEqual((3, 0, 0), (g.Foe.shell, g.Foe.calm, g.turn));
        var live = Gale.Shoot(g, up, 1, true);
        CollectionAssert.AreEqual(open.path, live.path); Assert.AreEqual(3, g.Foe.shell);
        g.Foe.shell = 0; g.Foe.calm = 0; g.me.p = default; g.Foe.body.p = new GV(0, 1.6f);
        var gentle = Gale.Preview(g, up, 1); var hit = gentle.hits.First(h => h.kind == "body");
        Assert.IsTrue(gentle.open); Assert.IsFalse(hit.halved);
        // 12-13 (QX-A r3): Apply the full uncovered multiplier.
        Assert.AreEqual(System.Math.Round(RawGain(g, hit) * Gale.OpenCalm), hit.calm);
        Assert.IsFalse(Gale.Shoot(g, up, 1, false).open);
    }

    // 12-13 (QX, battle 2.0): Measure speed in the collision step, then exercise a banked three-piece break and its skipped action. 建议
    [Test] public void 弹弹菇加速反弹_一撞破三片_跳过一次行动()
    {
        var g = New(foe: "fox"); g.field = Empty(default);
        g.me.p = default; g.Foe.body.p = new GV(0, -1.38f);
        g.field.bumpers.Add(new GaleRock { p = new GV(0, 1), r = Gale.BumperR });
        var step = Gale.Simulate(g.field, g.me, new GaleBody[0], new GV(0, 10), Gale.Dt);
        var cap = step.hits.Single();
        Assert.AreEqual("bumper", cap.kind);
        Assert.AreEqual(cap.speed * 1.15f, -step.mover.v.y, .0001f);
        var shot = Gale.Shoot(g, new GV(0, 1), 1);
        var body = shot.hits.First(h => h.kind == "body");
        Assert.AreEqual((1, 3, 0, true, false), (body.banks, body.cracked, body.shellLeft, body.broke, body.halved));
        Assert.AreEqual(RawGain(g, body) + 15, body.calm);
        Assert.IsTrue(g.Foe.dazed); Assert.AreEqual(0, g.Foe.shell);
        Assert.AreEqual(3, shot.cracked); Assert.AreEqual(shot.hits.Count(h => h.kind is "rim" or "bumper"), shot.banks);
        Assert.AreEqual(shot.hits.Count, shot.combo); Assert.AreEqual(g.Foe.calm, shot.calmTotal);
        Assert.IsTrue(Gale.Preview(g, new GV(0, 1), 1).open);
        var start = g.Foe.body.p; int countdown = g.Foe.countdown;
        Assert.AreEqual("dazed", Gale.WildActs(g).Single().act);
        Assert.AreEqual((start, countdown, false), (g.Foe.body.p, g.Foe.countdown, g.Foe.dazed));
        Assert.AreNotEqual("dazed", Gale.WildActs(g).Single().act);
    }

    // 12-13 (QX, battle 2.0): Check the separate seed stream, clearances and the boss exception. 建议
    [Test] public void 弹弹菇和雾团不占出生点_同种子逐个相同()
    {
        for (int seed = 1; seed <= 64; seed++)
        {
            var g = Party(seed: seed); var twin = Party(seed: seed); var f = g.field;
            Assert.AreEqual(2, f.bumpers.Count); Assert.That(f.wisps.Count, Is.InRange(3, 5));
            CollectionAssert.AreEqual(f.bumpers.Select(b => b.p), twin.field.bumpers.Select(b => b.p));
            CollectionAssert.AreEqual(f.wisps, twin.field.wisps);
            var all = f.bumpers.Concat(f.wisps.Select(p => new GaleRock { p = p, r = Gale.WispR })).ToList();
            foreach (var o in all)
            {
                Assert.Less(o.p.Len + o.r, f.radius);
                Assert.IsTrue(g.team.Concat(g.foes.Select(v => v.body)).All(b => (b.p - o.p).Len >= b.r + o.r));
                Assert.IsTrue(f.rocks.Concat(all).All(k => k == o || (k.p - o.p).Len >= k.r + o.r));
            }
            var boss = Boss(seed);
            Assert.AreEqual(2, boss.field.bumpers.Count); Assert.IsEmpty(boss.field.wisps);
            Assert.IsTrue(boss.field.bumpers.All(k => boss.fog.All(b => (b.p - k.p).Len >= b.r + k.r)));
        }
    }

    // 12-13 (QX, battle 2.0): Place the wisp outside both paths but inside the touched mate's effect. Count each source once. 建议
    [Test] public void 连携范围戳破雾团_拾光与每次接触都入账()
    {
        var g = ComboLane(); var up = new GV(0, 1);
        var wisp = g.team[1].p + new GV(1.1f, 0);
        g.field.wisps.Add(wisp); g.orbs.Add(new GaleOrb { p = g.me.p });
        // 12-13 (QX-A r3): Only an open relay pops the nearby puff.
        var preview = Gale.Preview(g, up, 1, true);
        Assert.AreEqual((1, 1, 0, 0), (g.field.wisps.Count, g.orbs.Count, g.Foe.calm, g.bond));
        var shot = Gale.Shoot(g, up, 1, true);
        var relay = shot.hits.First(h => h.kind == "mate");
        var pop = shot.hits.Single(h => h.kind == "wisp");
        Assert.AreEqual("fire", relay.element);
        Assert.Less((wisp - relay.centre).Len, relay.radius + Gale.WispR);
        Assert.IsTrue(shot.partners.All(line => line.All(p => (p - wisp).Len > Gale.PetR + Gale.WispR)));
        Assert.AreEqual((relay.t, 1, 2, true), (pop.t, pop.by, pop.calm, pop.halved));
        Assert.IsEmpty(g.field.wisps); Assert.AreEqual(1, g.bond);
        Assert.AreEqual((shot.hits.Count + 1, 1, shot.hits.Count(h => h.kind == "mate"), shot.hits.Sum(h => h.calm)),
            (shot.combo, shot.orbs, shot.relays, shot.calmTotal));
        Assert.AreEqual((preview.combo, preview.calmTotal, preview.cracked), (shot.combo, shot.calmTotal, shot.cracked));
        // 12-13 (QX-A r3): Repeat with an eligible collector to prove the puff is gone.
        Assert.IsFalse(Gale.Shoot(g, up, 1, true).hits.Any(h => h.kind == "wisp"));
    }

    // 12-13 (QX, battle 2.0): Direct contact is transparent to motion. The closer target wins even if another one is selected. 建议
    [Test] public void 雾团给最近的一只安心_不改变弹道()
    {
        var foes = new List<PetInstance> { Checks.Pet("fox", "far"), Checks.Pet("acorn", "near") };
        var g = Gale.Create(Battle.Create(new List<PetInstance> { Checks.Pet("pup", "me") }, foes, new List<ItemStack>()), 9);
        g.field = Empty(default); g.me.p = default;
        g.foes[0].body.p = new GV(-3, -1); g.foes[1].body.p = new GV(2, 1); g.foes[1].shell = 0;
        var up = new GV(0, 1);
        // 12-13 (QX-A r3): Compare like-for-like open trajectories.
        var plain = Gale.Preview(g, up, 0, true); g.field.wisps.Add(up);
        var shot = Gale.Shoot(g, up, 0, true);
        CollectionAssert.AreEqual(plain.path, shot.path);
        Assert.AreEqual(Gale.PreviewCut(plain), Gale.PreviewCut(shot));
        Assert.AreEqual(1, g.bond);
        Assert.AreEqual((0, 4, 1, 4), (g.foes[0].calm, g.foes[1].calm, shot.combo, shot.calmTotal));
        Assert.IsEmpty(g.field.wisps);
    }

    // 12-13 (QX, battle 2.0): Forecast from both current and post-shot positions without eating the wisp or consuming RNG. 建议
    [Test] public void 扑击倒数和预警逐帧一致_胆小跳过不扣耐心()
    {
        var g = New(foe: "fox"); g.field = Empty(default); g.field.wisps.Add(g.Foe.body.p);
        Assert.AreEqual(2, g.Foe.countdown); Assert.IsNull(Gale.PredictCharge(g, g.Foe));
        Assert.AreEqual("ready", Gale.WildActs(g).Single().act);
        Assert.AreEqual(1, g.Foe.countdown);
        var after = Gale.Preview(g, new GV(1, 0), 0);
        var projected = Gale.PredictCharge(g, g.Foe, after);
        Gale.Shoot(g, new GV(1, 0), 0);
        var line = Gale.PredictCharge(g, g.Foe);
        CollectionAssert.AreEqual(projected.path, line.path);
        var charge = Gale.WildActs(g).Single();
        Assert.AreEqual("charge", charge.act); Assert.AreEqual(2, g.Foe.countdown);
        CollectionAssert.AreEqual(line.path, charge.shot.path);
        Assert.AreEqual(1, g.field.wisps.Count);
        var s = New(); Assert.AreEqual(Gale.ShyPatience, s.Foe.countdown);
        s.turn++; s.Foe.dazed = true;
        Assert.AreEqual("dazed", Gale.WildActs(s).Single().act);
        Assert.AreEqual(Gale.ShyPatience, s.Foe.countdown);
        s.turn++; Gale.WildActs(s);
        Assert.AreEqual(Gale.ShyPatience - 1, s.Foe.countdown);
    }

    // 12-13 (QX, battle 2.0): Relay carries a shot's break premium, not its previous hitter's personal calm multiplier. 建议
    [Test] public void 先反弹再接力_额外敲一片但不转移个人倍率()
    {
        var g = Party(foe: "fox"); g.field = Empty(default);
        g.me.p = default; g.team[1].p = new GV(0, -1.5f); g.team[2].p = new GV(-3, 0);
        g.Foe.body.p = new GV(0, -3.2f);
        g.field.bumpers.Add(new GaleRock { p = new GV(0, 1.2f), r = Gale.BumperR });
        var shot = Gale.Shoot(g, new GV(0, 1), 1);
        var body = shot.hits.First(h => h.kind == "body");
        Assert.AreEqual("bumper", shot.hits[0].kind);
        Assert.AreEqual((1, 0, 3, true), (body.by, body.banks, body.cracked, body.broke));
    }

    // 12-13 (QX, battle 2.0): Drawing the same rail with an open lid trades speed and cracking for calm. 建议
    [Test] public void 开罐风轨不破雾_路程相同而速度下降()
    {
        var g = New(); g.field = Empty(default); g.bond = Gale.BondMax;
        var stroke = new[] { g.me.p, g.Foe.body.p };
        var shot = Gale.RideRail(g, stroke, true);
        var hit = shot.hits.Single(h => h.kind == "body");
        Assert.IsTrue(shot.open && hit.rail && hit.halved);
        Assert.AreEqual(0, shot.cracked); Assert.AreEqual(2, g.Foe.shell);
        // 12-13 (QX-A r3): Open rail and ordinary launches use the same ratio.
        Assert.AreEqual(Gale.RailSpeed * Gale.OpenSpeed, hit.speed, .0001f);
        Assert.Less((stroke[1] - shot.end).Len, .001f);
    }

    [Test] public void 风把弹道吹弯()
    {
        var c = new Checks();
        var start = new GaleBody { p = new GV(0, -3), r = Gale.PetR };
        var still = Gale.Simulate(Empty(new GV(0, 0)), start, new List<GaleBody>(), new GV(0, 6));
        var windy = Gale.Simulate(Empty(new GV(3, 0)), start, new List<GaleBody>(), new GV(0, 6));
        c.Ok("无风：直着走", System.Math.Abs(still.end.x) < .01f, still.end.ToString());
        c.Ok("有风（往右）：落点往右偏 1 米以上", windy.end.x > 1f, windy.end.ToString());
        c.Ok("会停下来（不会被风一直吹走）", windy.duration < Gale.MaxTime, windy.duration.ToString());
        var weak = Gale.Simulate(Empty(new GV(0, 0)), start, new List<GaleBody>(), Gale.LaunchVelocity(new GV(0, 1), 0));
        var strong = Gale.Simulate(Empty(new GV(0, 0)), start, new List<GaleBody>(), Gale.LaunchVelocity(new GV(0, 1), 1));
        c.Ok("拉满比轻拉走得远", (strong.path.Max(p => p.y) - start.p.y) > 2 * (weak.end.y - start.p.y));
        c.Done();
    }

    [Test] public void 撞石头和石边会反弹()
    {
        var c = new Checks();
        var f = Empty(new GV(0, 0)); f.rocks.Add(new GaleRock { p = new GV(0, 0), r = .6f });
        var shot = Gale.Simulate(f, new GaleBody { p = new GV(0, -3), r = Gale.PetR }, new List<GaleBody>(), new GV(0, 9));
        var first = shot.hits.FirstOrDefault();
        c.Eq("先撞到石头", first?.kind, "rock");
        c.Ok("被弹回来（往下走）", shot.end.y < -1.1f, shot.end.ToString());
        var rim = Gale.Simulate(Empty(new GV(0, 0)), new GaleBody { p = new GV(0, 0), r = Gale.PetR }, new List<GaleBody>(), new GV(13, 0));
        c.Ok("撞到石边", rim.hits.Any(h => h.kind == "rim"));
        c.Ok("一直在场地里", rim.path.All(p => p.Len <= Gale.Radius - Gale.PetR + .001f));
        // the bank count rises with every bounce before a bump
        var f2 = Empty(new GV(0, 0)); f2.rocks.Add(new GaleRock { p = new GV(0, 2), r = .6f });
        var foe = new GaleBody { p = new GV(0, -1.2f), r = Gale.FoeR, mass = Gale.FoeMass };
        var bank = Gale.Simulate(f2, new GaleBody { p = new GV(0, -.1f), r = Gale.PetR }, new List<GaleBody> { foe }, new GV(0, 8));
        var bump = bank.hits.FirstOrDefault(h => h.kind == "body");
        c.Ok("先撞石头再撞野生宠物：记一次反弹", bump != null && bump.banks == 1, bump == null ? "没撞到" : bump.banks.ToString());
        c.Done();
    }

    [Test] public void 光点_反弹留下_穿过回复并加安心()
    {
        var c = new Checks();
        GaleState Bank()
        {
            var g = New(); g.field = Empty(new GV(0, 0));
            g.me.p = new GV(-1.4f, 4.4f);
            g.field.rocks.Add(new GaleRock { p = new GV(0, 4.4f), r = .6f });
            return g;
        }
        var bank = Bank(); var across = new GV(1, 0);
        var shot = Gale.Shoot(bank, across, .35f);
        var rockHit = shot.hits.FirstOrDefault();
        c.Eq("先撞到石头", rockHit?.kind, "rock");
        c.Eq("一次反弹留一个光点", bank.orbs.Count, 1);
        c.Ok("出手记下的就是场上的光点", shot.orbsMade.SequenceEqual(bank.orbs));
        if (rockHit?.kind == "rock" && bank.orbs.Count == 1)
        {
            var rock = bank.field.rocks[rockHit.index]; var p = rock.p + rockHit.normal * (rock.r + Gale.OrbGap);
            c.Ok("贴边反弹需要往里收一点", p.Len > Gale.Radius - .7f);
            c.Near("光点沿法线落在石边以内", (bank.orbs[0].p - p.Norm * (Gale.Radius - .7f)).Len, 0, .0001f);
        }
        var twin = Bank(); Gale.Shoot(twin, across, .35f);
        c.Ok("相同的出手留下相同的光点", bank.orbs.Select(o => o.p).SequenceEqual(twin.orbs.Select(o => o.p)));
        var full = Bank();
        full.orbs.Add(new GaleOrb { p = new GV(-1, -2) }); full.orbs.Add(new GaleOrb { p = new GV(1, -2) });
        var capped = Gale.Shoot(full, across, .35f);
        c.Eq("场上不超过光点上限", full.orbs.Count, Gale.OrbMax);
        c.Eq("满场不再留新光点", capped.orbsMade.Count, 0);

        // 12-04 (WP-2C): keep passive skill healing out of the comparison.
        GaleState Lane()
        {
            var pet = Checks.Pet("fox", "me", 5); pet.skills = new List<string> { "tackle" };
            var b = Battle.Create(new List<PetInstance> { pet }, new List<PetInstance> { Checks.Pet("acorn", "w", 5) },
                new List<ItemStack>(), Checks.Const(.5));
            var g = Gale.Create(b, 7); g.field = Empty(new GV(0, 0)); g.Pet.hp = g.Pet.maxHp / 2;
            return g;
        }
        var lane = Lane(); var plain = Lane(); var forward = new GV(0, 1);
        var orb = new GaleOrb { p = (lane.me.p + lane.Foe.body.p) * .5f }; lane.orbs.Add(orb);
        int hp = lane.Pet.hp, heal = (int)System.Math.Round(lane.Pet.maxHp * Gale.OrbHeal);
        var lit = Gale.Shoot(lane, forward, .8f); var unlit = Gale.Shoot(plain, forward, .8f);
        var take = lit.orbsTaken.FirstOrDefault();
        int i = lit.path.FindIndex(p => (p - orb.p).Len < Gale.PetR + Gale.OrbR);
        c.Ok("只捡一次，场上拿走", lit.orbsTaken.Count == 1 && take?.orb == orb && lane.orbs.Count == 0);
        // a float stored in the take vs the same product evaluated in the test can differ in the last bit
        c.Ok("在第一次经过时捡到", i >= 0 && take != null && System.Math.Abs(take.t - i * Gale.Dt) < 1e-5f, $"i {i}, t {take?.t}");
        c.Eq("光点记下回复量", take?.heal ?? -1, heal);
        c.Eq("穿过光点回活力", lane.Pet.hp - hp, heal);
        var bump = lit.hits.FirstOrDefault(h => h.kind == "body"); var bare = unlit.hits.FirstOrDefault(h => h.kind == "body");
        c.Eq("下一撞用掉光点", bump?.orb ?? -1, Gale.OrbCalm);
        c.Ok("这一撞刚好多一份安心", bump != null && bare != null && bump.calm == bare.calm + Gale.OrbCalm);
        c.Eq("光点计入野生宠物的安心", lane.Foe.calm, plain.Foe.calm + Gale.OrbCalm);

        var wild = New(foe: "fox"); wild.field = Empty(new GV(0, 0));
        wild.Foe.body.p = new GV(0, -3); wild.me.p = new GV(0, 3);
        wild.field.rocks.Add(new GaleRock { p = new GV(0, 0), r = .6f });
        var waiting = new GaleOrb { p = wild.Foe.body.p }; wild.orbs.Add(waiting);
        // 12-13 (QX, battle 2.0): This fixture starts on the actual charge turn. 建议
        wild.Foe.countdown = 1;
        var charge = Gale.WildActs(wild)[0].shot;
        c.Ok("野生宠物扑过光点撞石也不捡不留", charge != null && charge.hits.Any(h => h.kind == "rock") && charge.orbsTaken.Count == 0 && charge.orbsMade.Count == 0);
        c.Ok("野生回合后光点还在原地", wild.orbs.Count == 1 && wild.orbs[0] == waiting && (waiting.p - new GV(0, -3)).Len2 == 0);
        c.Done();
    }

    [Test] public void 安心值_顺风与反弹加成()
    {
        var c = new Checks();
        int plain = Gale.CalmGain(9, 0, false, 5, 5), wind = Gale.CalmGain(9, 0, true, 5, 5), bank = Gale.CalmGain(9, 1, false, 5, 5);
        c.Ok("顺风 ×1.3", wind > plain && System.Math.Abs(wind - plain * 1.3) <= 1, $"{plain} → {wind}");
        c.Ok("一次反弹 ×1.4", System.Math.Abs(bank - plain * 1.4) <= 1, $"{plain} → {bank}");
        c.Ok("反弹最多算 3 次", Gale.CalmGain(9, 3, false, 5, 5) == Gale.CalmGain(9, 7, false, 5, 5));
        c.Ok("撞得越快越多", Gale.CalmGain(9, 0, false, 5, 5) > Gale.CalmGain(3, 0, false, 5, 5));
        c.Ok("等级比它低：少一些", Gale.CalmGain(9, 0, false, 2, 10) < plain);
        // 【建议】 pacing: a clever shot (wind + one bank) ~40–55, a plain straight bump ~15–25
        int clever = Gale.CalmGain(8, 1, true, 5, 5), dull = Gale.CalmGain(5, 0, false, 5, 5);
        c.Ok("巧妙一击约 40–55", clever >= 40 && clever <= 55, clever.ToString());
        c.Ok("平平一撞约 15–25", dull >= 15 && dull <= 25, dull.ToString());
        c.Done();
    }

    [Test] public void 瞄准线就是实际弹道()
    {
        var c = new Checks();
        var g = New();
        var dir = (g.Foe.body.p - g.me.p).Rotate(.3f);
        var preview = Gale.Preview(g, dir, .8f);
        var shot = Gale.Shoot(g, dir, .8f);
        c.Eq("同样的步数", shot.path.Count, preview.path.Count);
        c.Ok("同样的落点", (shot.end - preview.end).Len < 1e-4f);
        c.Ok("预览只画到第一次碰撞后一点", Gale.PreviewCut(preview) <= preview.path.Count - 1);
        c.Done();
    }

    [Test] public void 开局布置()
    {
        var c = new Checks();
        for (int seed = 1; seed < 40; seed++)
        {
            var g = New(seed: seed);
            c.Ok($"种子 {seed}：3–4 块石头", g.field.rocks.Count is >= 3 and <= 4, g.field.rocks.Count.ToString());
            c.Ok($"种子 {seed}：石头不挡在两只宠物之间", g.field.rocks.All(r =>
            {
                var lane = g.Foe.body.p - g.me.p; float t = Gale.Clamp01(GV.Dot(r.p - g.me.p, lane) / lane.Len2);
                return (g.me.p + lane * t - r.p).Len >= r.r + .7f;
            }));
            c.Ok($"种子 {seed}：风力在范围内", g.field.wind.Len >= Gale.WindMin - .01f && g.field.wind.Len <= Gale.WindMax + .01f);
        }
        var b = Battle.Create(new List<PetInstance> { Checks.Pet("fox", "me") }, new List<PetInstance> { Checks.Pet("acorn", "w") }, new List<ItemStack>(), Checks.Const(.5), true);
        c.Eq("悄悄靠近：开局带 30 安心", Gale.Create(b, 3).Foe.calm, Gale.AmbushCalm);
        c.Done();
    }

    [Test] public void 安抚到满_画圈带回家()
    {
        var c = new Checks();
        var g = New(foe: "acorn");
        int shots = 0;
        while (!g.Foe.Calm && shots < 30 && g.b.over == null)
        {
            Gale.Shoot(g, g.Foe.body.p - g.me.p, 1); shots++;
            if (!g.Foe.Calm) Gale.WildActs(g);
        }
        c.Ok("直直地撞也能安抚满（不超过 10 下）", g.Foe.Calm && shots <= 10, $"{shots} 下，安心 {g.Foe.calm}，结果 {g.b.over}");
        c.Ok("安抚满：经验和四叶草记下", g.b.exp.Values.Sum() > 0 && g.b.clover > 0);
        c.Ok("画圈前要满", !Gale.TakeHome(New(), New().Foe));
        c.Ok("带回家", Gale.TakeHome(g, g.Foe));
        c.Eq("结果是抓到", g.b.over, "caught");
        c.Eq("用掉一张网", g.b.used.TryGetValue("item_net_grass", out var u) ? u : 0, 1);
        var st = SaveRules.NewGameState(starter: "fox");
        st.pets[0].uid = g.Pet.uid; st.party = new List<string> { g.Pet.uid };
        st.inventory = Checks.Inv(("item_net_grass", 2));
        int before = st.pets.Count;
        var sum = Battle.Finish(st, g.b);
        c.Ok("加入伙伴", st.pets.Count == before + 1 && sum.caught != null);
        c.Eq("背包里少一张网", Checks.Count(st.inventory, "item_net_grass"), 1);
        // no net: you can only let it go
        var poor = New(inv: new List<ItemStack>()); poor.Foe.calm = Gale.CalmMax;
        c.Ok("没有网：带不走", !Gale.TakeHome(poor, poor.Foe));
        c.Ok("没有网：可以让它回去（算赢）", Gale.LetGo(poor) && poor.b.over == "win");
        c.Done();
    }

    [Test] public void 野生宠物的回合()
    {
        var c = new Checks();
        // bold: charges, and a hit tires my pet
        var g = New(foe: "fox", seed: 11);
        c.Eq("焰尾狐好斗", g.Foe.temper, "bold");
        int hp = g.Pet.hp, charges = 0;
        for (int i = 0; i < 6 && g.b.over == null; i++) { var acts = Gale.WildActs(g); if (acts[0].act == "charge") charges++; }
        c.Ok("好斗的会扑过来", charges > 0);
        c.Ok("扑中了会掉活力", g.Pet.hp < hp, $"{hp} → {g.Pet.hp}");
        // shy: hops away, and runs off when it stays scared too long
        var s = New(foe: "acorn", seed: 5);
        c.Eq("橡果刺猬胆小", s.Foe.temper, "shy");
        var from = s.Foe.body.p; var a = Gale.WildActs(s)[0];
        c.Ok("胆小的会跳开，离我更远", a.act == "hop" && (s.Foe.body.p - s.me.p).Len > (from - s.me.p).Len - .01f);
        s.turn = Gale.ShyPatience; Gale.WildActs(s);
        c.Eq("一直害怕：跑掉", s.b.over, "flee");
        // calm enough: stops charging
        var calm = New(foe: "fox", seed: 11); calm.Foe.calm = Gale.CalmFriendly;
        c.Eq("安心 60 以上就不扑了", Gale.WildActs(calm)[0].act, "wait");
        // the wind veers between turns, within its range
        var w = New(foe: "fox", seed: 3); var before = w.field.wind; Gale.WildActs(w);
        c.Ok("风向每回合会变一点", (w.field.wind - before).Len > 1e-4f && w.field.wind.Len >= Gale.WindMin - .01f && w.field.wind.Len <= Gale.WindMax + .01f);
        // tired out with nobody left: lost
        var tired = New(foe: "fox", seed: 11, myLevel: 1, foeLevel: 20);
        for (int i = 0; i < 60 && tired.b.over == null; i++) Gale.WildActs(tired);
        c.Eq("伙伴都累了：输（玩累了）", tired.b.over, "lose");
        c.Done();
    }

    [Test] public void 画圈手势()
    {
        var c = new Checks();
        var centre = new GV(500, 400);
        List<GV> Loop(float r, float turns, float squash = 1)
        {
            var l = new List<GV>();
            for (int i = 0; i <= 48; i++) { float a = i / 48f * turns * 6.2832f; l.Add(centre + new GV((float)System.Math.Cos(a) * r, (float)System.Math.Sin(a) * r * squash)); }
            return l;
        }
        Assert.AreEqual(Gale.CircleStatus.TooShort, Gale.CheckCircle(Loop(100, 1).Take(7).ToList(), centre, 40));
        Assert.AreEqual(Gale.CircleStatus.TooSmall, Gale.CheckCircle(Loop(10, 1), centre, 40));
        Assert.AreEqual(Gale.CircleStatus.Open, Gale.CheckCircle(Loop(100, .8f), centre, 40));
        Assert.AreEqual(Gale.CircleStatus.Complete, Gale.CheckCircle(Loop(100, .84f), centre, 40));
        c.Ok("一整圈：算", Gale.Encircles(Loop(120, 1), centre, 40));
        c.Ok("扁一点的圈也算", Gale.Encircles(Loop(120, 1, .55f), centre, 40));
        c.Ok("反着画也算", Gale.Encircles(Loop(120, 1).AsEnumerable().Reverse().ToList(), centre, 40));
        c.Ok("只画了半圈：不算", !Gale.Encircles(Loop(120, .5f), centre, 40));
        c.Ok("在它身上乱涂（太小）：不算", !Gale.Encircles(Loop(10, 1), centre, 40));
        var line = Enumerable.Range(0, 30).Select(i => new GV(300 + i * 15, 300)).ToList();
        c.Ok("划一条线：不算", !Gale.Encircles(line, centre, 40));
        var off = Loop(80, 1).Select(p => p + new GV(400, 0)).ToList();
        c.Ok("圈画在别处：不算", !Gale.Encircles(off, centre, 40));
        c.Done();
    }

    [Test] public void 群战生成_1到3只野生宠物()
    {
        var c = new Checks();
        foreach (int count in new[] { 1, 2, 3 })
        {
            var foes = Enumerable.Range(0, count).Select(i => Checks.Pet(i % 2 == 0 ? "acorn" : "fox", $"w{i}", 5)).ToList();
            var b = Battle.Create(new List<PetInstance> { Checks.Pet("fox", "me", 6) }, foes, Checks.Inv(("item_net_grass", 2)), Checks.Const(.5));
            var g = Gale.Create(b, 13 + count);
            c.Eq($"{count} 只遇敌生成对应数量", g.foes.Count, count);
            for (int i = 0; i < g.foes.Count; i++)
                for (int j = i + 1; j < g.foes.Count; j++)
                    c.Ok($"{count} 只：彼此不重叠 ({i},{j})", (g.foes[i].body.p - g.foes[j].body.p).Len >= Gale.FoeR * 2 + .2f);
            c.Ok($"{count} 只：全员未满时不算 AllCalm", !Gale.AllCalm(g));
            g.foes[0].calm = Gale.CalmMax;
            if (count > 1) c.Eq($"{count} 只：首只满后自动聚焦下一只", g.Foe, g.foes[1]);
        }
        c.Done();
    }

    [Test] public void 属性克制与技能被动()
    {
        var c = new Checks();
        c.Ok("水克火 ×1.35", System.Math.Abs(Gale.ElementFactor("水", "火") - 1.35f) < .001f);
        c.Ok("火打水 ×0.75", System.Math.Abs(Gale.ElementFactor("火", "水") - .75f) < .001f);
        c.Eq("无克制 ×1", Gale.ElementFactor("火", "普通"), 1f);

        int neutral = Gale.CalmGain(8, 0, false, 5, 5, 1f);
        int super = Gale.CalmGain(8, 0, false, 5, 5, Gale.SuperElementBonus);
        int weak = Gale.CalmGain(8, 0, false, 5, 5, Gale.WeakElementFactor);
        c.Ok("克制安心高于平打", super > neutral && System.Math.Abs(super - neutral * 1.35) <= 1.5, $"{neutral} → {super}");
        c.Ok("微弱安心低于平打", weak < neutral && System.Math.Abs(weak - neutral * .75) <= 1.5, $"{neutral} → {weak}");

        // passive skill bonuses: blaze (+calm), heal (vigor restore on bump), shell (less charge damage)
        var skilledPet = Checks.Pet("fox", "me", 6);
        skilledPet.skills = new List<string> { "tackle", "ember", "blaze", "heal", "shell" };
        var mon = Battle.Create(new List<PetInstance> { skilledPet }, new List<PetInstance> { Checks.Pet("acorn", "w", 5) },
            new List<ItemStack>(), Checks.Const(.5)).me.mons[0];
        var (calmMult, healOnHit, dmgMult, note) = Gale.SkillBonuses(mon, "森");
        c.Ok("高威力技能提升安心倍率", calmMult > 1.15f, calmMult.ToString("0.00"));
        c.Ok("治疗技能命中时回活力", healOnHit > 0 && note != null, $"{healOnHit} ({note})");
        c.Ok("防御技能降低被扑伤害", dmgMult < .9f, dmgMult.ToString("0.00"));

        var gHeal = Gale.Create(Battle.Create(new List<PetInstance> { skilledPet }, new List<PetInstance> { Checks.Pet("acorn", "w", 5) },
            new List<ItemStack>(), Checks.Const(.5)), 7);
        gHeal.Pet.hp = System.Math.Max(1, gHeal.Pet.maxHp - 5);
        int hpBefore = gHeal.Pet.hp;
        var shot = Gale.Shoot(gHeal, gHeal.Foe.body.p - gHeal.me.p, 1);
        var bodyHit = shot.hits.FirstOrDefault(h => h.kind == "body");
        c.Ok("实弹撞击火克森记录 eff=1.35 并回血", bodyHit != null && System.Math.Abs(bodyHit.eff - 1.35f) < .01f && gHeal.Pet.hp > hpBefore);
        c.Done();
    }

    [Test] public void 喂零食与藤网捕捉()
    {
        var c = new Checks();
        var inv = Checks.Inv(("item_pumpkin", 2), ("item_berry", 2), ("item_net_vine", 1));
        var b = Battle.Create(new List<PetInstance> { Checks.Pet("acorn", "me", 5) }, new List<PetInstance> { Checks.Pet("fox", "w", 5) },
            inv, Checks.Const(.5));
        var g = Gale.Create(b, 9);

        // favourite snack (pumpkin for fox)
        var fav = Gale.FeedSnack(g, g.Foe, "item_pumpkin");
        // 12-13 (QX, battle 2.0): Every gain goes through intact fog, while food preference and consumption stay unchanged. 建议
        c.Ok("最爱零食隔雾取整", fav.ok && fav.fav && fav.halved && fav.calm == Gale.SnackCalmFavourite / 2);
        var clear = New(foe: "fox", inv: Checks.Inv(("item_pumpkin", 1))); clear.Foe.shell = 0;
        c.Eq("雾散后最爱仍给全量", Gale.FeedSnack(clear, clear.Foe, "item_pumpkin").calm, Gale.SnackCalmFavourite);
        c.Eq("消耗 1 个南瓜", Checks.Count(g.b.inventory, "item_pumpkin"), 1);
        c.Ok("同只不能重复喂零食", !Gale.FeedSnack(g, g.Foe, "item_berry").ok);

        // vine net requires calm >= 60
        // 12-13 (QX, battle 2.0): The friendly threshold stays the same.
        c.Ok("安心未满门槛不能扔藤网", !Gale.ThrowVineNet(g, g.Foe));
        g.Foe.calm = Gale.CalmFriendly;
        c.Ok("安心 >= 60：藤网直接抓走", Gale.ThrowVineNet(g, g.Foe));
        c.Eq("结果是 caught", g.b.over, "caught");
        c.Eq("消耗 1 个藤编网", Checks.Count(g.b.inventory, "item_net_vine"), 0);
        c.Ok("记录了最爱零食加分", g.b.caughtFavourite);

        var st = SaveRules.NewGameState(starter: "acorn");
        st.pets[0].uid = g.Pet.uid; st.party = new List<string> { g.Pet.uid };
        st.inventory = Checks.Inv(("item_pumpkin", 2), ("item_berry", 2), ("item_net_vine", 1));
        var sum = Battle.Finish(st, g.b);
        c.Eq("最爱零食后抓到初始好感为 20", sum.caught.affection, 20);
        c.Done();
    }

    [Test] public void 等级压制_一键安抚()
    {
        var c = new Checks();
        var bLow = Battle.Create(new List<PetInstance> { Checks.Pet("fox", "me", 6) },
            new List<PetInstance> { Checks.Pet("acorn", "w1", 4), Checks.Pet("fox", "w2", 5) },
            Checks.Inv(("item_net_grass", 1)), Checks.Const(.5));
        var gLow = Gale.Create(bLow, 5);
        c.Ok("只高 1–2 级：不能一键安抚", !Gale.CanQuickCalm(gLow) && !Gale.QuickCalm(gLow));

        var bHigh = Battle.Create(new List<PetInstance> { Checks.Pet("fox", "me", 8) },
            new List<PetInstance> { Checks.Pet("acorn", "w1", 4), Checks.Pet("fox", "w2", 5) },
            Checks.Inv(("item_net_grass", 1)), Checks.Const(.5));
        var gHigh = Gale.Create(bHigh, 5);
        c.Ok("高出全员 >= 3 级：可一键安抚", Gale.CanQuickCalm(gHigh));
        c.Ok("执行一键安抚：全员满安心且拿满奖励", Gale.QuickCalm(gHigh) && Gale.AllCalm(gHigh) && gHigh.b.clover > 0 && gHigh.b.defeated.Count == 2);
        c.Done();
    }

    [Test] public void 群战部分逃跑与高好感撑住()
    {
        var c = new Checks();
        // 2 foes: one already calm bold foe, one shy foe that flees at patience -> battle moves to calm instead of flee
        var b = Battle.Create(new List<PetInstance> { Checks.Pet("fox", "me", 5) },
            new List<PetInstance> { Checks.Pet("fox", "calmFoe", 5), Checks.Pet("acorn", "shyFoe", 5) },
            Checks.Inv(("item_net_grass", 1)), Checks.Const(.5));
        var g = Gale.Create(b, 5);
        g.foes[0].calm = Gale.CalmMax;
        g.turn = Gale.ShyPatience + 3;
        var acts = Gale.WildActs(g);
        c.Ok("胆小怪跑掉但己方已安抚另一只：不算战败逃走", g.foes[1].fled && g.b.over == null && Gale.AllCalm(g) && acts.Any(a => a.act == "run"));

        // 100-affection bond survives once at 1 HP
        var highAff = Checks.Pet("acorn", "me", 1); highAff.affection = 100;
        var bBond = Battle.Create(new List<PetInstance> { highAff }, new List<PetInstance> { Checks.Pet("fox", "big", 20) },
            new List<ItemStack>(), Checks.Const(.5));
        var gBond = Gale.Create(bBond, 11);
        bool survived = false;
        for (int i = 0; i < 30 && !survived && gBond.b.over == null; i++)
        {
            Gale.WildActs(gBond);
            if (gBond.Pet.bondUsed && gBond.Pet.hp == 1) survived = true;
        }
        c.Ok("好感 100 被扑致死时撑住 1 血", survived);
        c.Done();
    }

    [Test] public void 单宠五回合逐步对照旧弹道与结算()
    {
        var c = new Checks(); var g = New(foe: "fox", seed: 11);
        int Bits(float v) => System.BitConverter.SingleToInt32Bits(v);
        (int, int) Point(GV p) => (Bits(p.x), Bits(p.y));
        var rng = new Lingmu.Core.Mulberry32(11);
        float angle = (float)(rng.Next() * System.Math.PI * 2);
        var field = Empty(new GV(1, 0).Rotate(angle) * (Gale.WindMin + (float)rng.Next() * (Gale.WindMax - Gale.WindMin)));
        rng.Next();
        // 12-04 (WP-2C): the old seed accepted these four draws; use local trig for exact comparisons on each platform.
        for (int i = 0; i <= 46; i++)
        {
            float r = .42f + (float)rng.Next() * .3f;
            float a = (float)(rng.Next() * System.Math.PI * 2), d = (float)System.Math.Sqrt(rng.Next()) * (Gale.Radius - r - 1f);
            if (i is 3 or 7 or 8 or 46) field.rocks.Add(new GaleRock { p = new GV(0, d).Rotate(a), r = r });
        }
        c.Ok("旧种子的风和每块石头完全相同", Point(field.wind) == Point(g.field.wind)
            && field.rocks.Select(r => (Point(r.p), Bits(r.r))).SequenceEqual(g.field.rocks.Select(r => (Point(r.p), Bits(r.r)))));
        // 12-13 (QX, battle 2.0): The rock oracle stays bit-exact. Isolate it from new pickups while exercising the tin trajectory. 建议
        g.field.bumpers.Clear(); g.field.wisps.Clear();
        var me = new GaleBody { p = new GV(0, -Gale.Radius * .58f), r = Gale.PetR };
        var foe = new GaleBody { p = new GV(0, Gale.Radius * .34f), r = Gale.FoeR, mass = Gale.FoeMass };
        var dirs = new[] { new GV(0, 1), new GV(1, 0), new GV(-1, 1), new GV(0, -1), new GV(1, 1) };
        int calm = 0, hp = g.Pet.hp;
        float offset = 0;
        void SameShot(GaleShot live, GaleShot old)
        {
            c.Ok("主线和被撞者的每一步完全相同", live.path.Select(Point).SequenceEqual(old.path.Select(Point))
                && live.others[0].Select(Point).SequenceEqual(old.others[0].Select(Point)));
            c.Ok("每次碰撞的顺序、位置与力度完全相同",
                live.hits.Select(h => (h.kind, h.index, Bits(h.t), Point(h.at), Point(h.normal), Bits(h.speed), h.banks, h.downwind))
                    .SequenceEqual(old.hits.Select(h => (h.kind, h.index, Bits(h.t), Point(h.at), Point(h.normal), Bits(h.speed), h.banks, h.downwind))));
        }
        for (int i = 0; i < dirs.Length; i++)
        {
            // 12-13 (QX, battle 2.0): Default speed now depends on the shell. Charge spread is drawn on the preceding warning turn. 建议
            bool open = g.Foe.shell == 0;
            var old = Gale.Simulate(field, me, new[] { foe }, Gale.LaunchVelocity(dirs[i], .8f) * (open ? Gale.OpenSpeed : 1), tin: true);
            var shot = Gale.Shoot(g, dirs[i], .8f);
            SameShot(shot, old);
            me.p = old.end; foe.p = old.others[0].Last();
            foreach (var h in shot.hits.Where(h => h.kind == "body" && calm < Gale.CalmMax))
            {
                int gain = RawGain(g, h) + h.orb;
                if (open) gain = (int)System.Math.Round(gain * Gale.OpenCalm);
                calm = System.Math.Min(Gale.CalmMax, calm + ShellGain(h, gain));
                hp += h.heal;
            }
            var action = g.Foe.dazed ? "dazed" : calm >= Gale.CalmMax ? "sit" : calm >= Gale.CalmFriendly ? "wait" :
                g.Foe.countdown == 1 ? "charge" : "ready";
            var act = Gale.WildActs(g)[0];
            c.Eq("按预告或晕眩行动", act.act, action);
            if (action == "ready") offset = ((float)rng.Next() - .5f) * .18f;
            if (action == "charge")
            {
                var aim = (me.p - foe.p).Rotate(offset);
                var charge = Gale.Simulate(field, foe, new[] { me }, aim.Norm * Gale.ChargeSpeed, 2.2f);
                SameShot(act.shot, charge);
                foe.p = charge.end; me.p = charge.others[0].Last();
                hp -= act.shot.hits.Sum(h => h.vigor);
            }
            hp += shot.orbsTaken.Sum(o => o.heal);
            float a = ((float)rng.Next() - .5f) * 2 * Gale.WindTurn;
            float speed = field.wind.Len + ((float)rng.Next() - .5f) * .8f;
            field.wind = field.wind.Norm.Rotate(a) * System.Math.Max(Gale.WindMin, System.Math.Min(Gale.WindMax, speed));
            c.Ok($"第 {i + 1} 回合的位置和风完全相同", Point(me.p) == Point(g.me.p) && Point(foe.p) == Point(g.Foe.body.p) && Point(field.wind) == Point(g.field.wind));
            // 12-13 (QX, battle 2.0): Compare each turn with independently accumulated calm and vigor.
            c.Eq("逐次结算安心", g.Foe.calm, calm);
            c.Eq("逐次结算活力", g.Pet.hp, hp);
        }
        c.Eq("下一次随机数也相同", g.rng.Next(), rng.Next());
        c.Done();
    }

    static GaleState Party(int active = 0, string foe = "acorn", int seed = 11)
    {
        var party = new List<PetInstance> { Checks.Pet("pup", "a", 3), Checks.Pet("fox", "b", 8), Checks.Pet("acorn", "c", 5) };
        var b = Battle.Create(party, new List<PetInstance> { Checks.Pet(foe, "w", 5) }, new List<ItemStack>(), Checks.Const(.5));
        b.me.active = active;
        return Gale.Create(b, seed);
    }

    [Test] public void 三只伙伴按队序站在主宠两侧()
    {
        var c = new Checks();
        for (int active = 0; active < 3; active++)
            for (int seed = 1; seed <= 20; seed++)
            {
                var g = Party(active, seed: seed);
                c.Eq("每只宠物都有自己的位置", g.team.Count, 3);
                c.Ok("主宠就是队伍里的同一个身体", g.me == g.team[active]);
                c.Eq("主宠仍在原起点", g.me.p, new GV(0, -Gale.Radius * .58f));
                float offset = -1.5f;
                for (int k = 0; k < g.team.Count; k++)
                {
                    if (k == active) continue;
                    var mate = g.team[k]; var spot = g.me.p + new GV(offset, 0); offset = 1.5f;
                    c.Ok("起点空着就站在原位", g.field.rocks.Any(r => (spot - r.p).Len < r.r + Gale.PetR + .1f) || mate.p.Equals(spot));
                    c.Ok("伙伴站在场内，避开石头和其他宠物", mate.r == Gale.PetR && mate.p.Len < g.field.radius - mate.r
                        && g.field.rocks.All(r => (mate.p - r.p).Len >= mate.r + r.r)
                        && g.foes.All(f => (mate.p - f.body.p).Len >= mate.r + f.body.r)
                        && g.team.All(p => p == mate || (mate.p - p.p).Len >= mate.r + p.r));
                }
            }
        var tired = Checks.Pet("pup", "a"); tired.hp = 0;
        var b = Battle.Create(new List<PetInstance> { tired, Checks.Pet("fox", "b"), Checks.Pet("acorn", "c") },
            new List<PetInstance> { Checks.Pet("acorn", "w") }, new List<ItemStack>(), Checks.Const(.5));
        var start = Gale.Create(b, 11);
        c.Ok("开局就玩累的队员保留槽位，下一只领头", start.team.Count == 3 && start.team[0].r == 0 && start.me == start.team[1]);
        c.Done();
    }

    static GaleState ComboLane()
    {
        var g = Party(2); g.field = Empty(new GV(0, 2));
        g.me.p = new GV(0, -3.2f); g.team[0].p = new GV(-3, 0); g.team[1].p = new GV(0, -1.4f);
        g.Foe.body.p = new GV(0, 1.3f);
        var mate = g.b.me.mons[1]; mate.skills = new List<string> { "blaze", "heal" }; mate.hp -= 5;
        return g;
    }

    [Test] public void 伙伴接力用自己的速度属性与技能()
    {
        var c = new Checks(); var g = ComboLane(); var mate = g.b.me.mons[1];
        var orb = new GaleOrb { p = g.Foe.body.p }; g.orbs.Add(orb);
        var start = g.team[1].p; int hp = mate.hp;
        var shot = Gale.Shoot(g, new GV(0, 1), 1);
        c.Ok("主宠先把队友撞出去", shot.hits.Any(h => h.kind == "mate" && h.by == -1 && h.index == 1));
        c.Ok("逐步记录队友，直到它停下", shot.partners[1].Count == shot.path.Count && shot.partners[1].First().Equals(start)
            && shot.partners[1].Last().Equals(g.team[1].p) && (g.team[1].p - start).Len > 1);
        var hit = shot.hits.FirstOrDefault(h => h.kind == "body");
        c.Ok("野生宠物被这位队友连携撞到", hit != null && hit.by == 1 && hit.combo && hit.downwind && hit.banks == 0);
        if (hit != null)
        {
            var (mult, heal, _, _) = Gale.SkillBonuses(mate, g.Foe.mon.element);
            int plain = Gale.CalmGain(hit.speed, 0, true, mate.level, g.Foe.mon.level, Gale.SuperElementBonus, mult);
            // 12-13 (QX, battle 2.0): Apply the shell only after the original relay multiplier. 建议
            // 12-13 (QX-A r3): Relay's own element now carries the extra contact bonus.
            c.Eq("伙伴属性技能和连携结算后过雾壳", hit.calm, ShellGain(hit, (int)System.Math.Round(plain * Gale.ComboBonus)));
            c.Eq("安心加在撞到的野生宠物身上", g.Foe.calm, System.Math.Min(Gale.CalmMax, shot.hits.Sum(h => h.calm)));
            c.Eq("治疗回到出力的伙伴身上", mate.hp - hp, System.Math.Min(heal, 5));
        }
        c.Ok("只有队友经过的光点还在", g.orbs.Contains(orb) && shot.orbsTaken.Count == 0);
        c.Done();
    }

    [Test] public void 连撞两位伙伴后反弹算在最后出力的伙伴身上()
    {
        var c = new Checks(); var g = Party(2); g.field = Empty(new GV(0, 0));
        g.me.p = new GV(0, -4); g.team[0].p = new GV(0, -2.5f); g.team[1].p = new GV(0, -1);
        g.field.rocks.Add(new GaleRock { p = new GV(.82f, 1.2f), r = .6f }); g.Foe.body.p = new GV(-2, .52f);
        var shot = Gale.Shoot(g, new GV(0, 1), 1);
        c.Ok("第二次接力来自第一位伙伴", shot.hits.Any(h => h.kind == "mate" && h.by == 0 && h.index == 1));
        c.Ok("第二位伙伴先撞石头", shot.hits.Any(h => h.kind == "rock" && h.by == 1 && h.banks == 0));
        c.Ok("它再次撞到野生宠物时已有一次反弹", shot.hits.Any(h => h.kind == "body" && h.by == 1 && h.combo && h.banks == 1 && h.calm > 0));
        c.Done();
    }

    static GaleState ChargeLane()
    {
        var g = Party(foe: "fox"); g.field = Empty(new GV(0, 0));
        g.me.p = new GV(3, -2); g.team[1].p = new GV(0, 1.4f); g.team[2].p = new GV(-3, -2);
        // 12-13 (QX, battle 2.0): Start on the attack turn for targeting and retirement tests. 建议
        g.Foe.body.p = new GV(0, 0); g.Foe.countdown = 1;
        return g;
    }

    [Test] public void 野生宠物扑向最近的健康伙伴()
    {
        var c = new Checks(); var g = ChargeLane();
        var hp = g.b.me.mons.Select(m => m.hp).ToArray();
        var act = Gale.WildActs(g)[0];
        c.Ok("冲撞瞄准队友", act.act == "charge" && act.target == 1);
        c.Ok("只有最近的队友扣活力", g.Pet.hp == hp[0] && g.b.me.mons[1].hp < hp[1] && g.b.me.mons[2].hp == hp[2]);
        var swap = ChargeLane(); swap.b.me.active = 1; swap.Pet.hp = 1;
        var next = swap.team[0]; var pos = next.p;
        var change = Gale.WildActs(swap)[0];
        c.Ok("主宠累了，下一只在自己原来的位置接手", change.swapped && swap.me == next && swap.me.p.Equals(pos) && swap.team[1].r == 0);
        var shy = ChargeLane(); shy.Foe.temper = "shy";
        var hop = Gale.WildActs(shy)[0];
        // 12-13 (QX-A r3): A shy step is now short and bounded, with no teleport for clearance. 建议
        c.Ok("胆小的会背向最近的队友跳，落点避开整队", hop.act == "hop" && hop.to.y < 0
            && System.Math.Abs((hop.to - hop.from).Len - .4f) < .001f
            && shy.team.All(p => (p.p - hop.to).Len >= p.r + shy.Foe.body.r));
        c.Done();
    }

    [Test] public void 玩累的伙伴离场后不再被撞()
    {
        var c = new Checks(); var g = ChargeLane(); g.b.me.mons[1].hp = 1;
        var act = Gale.WildActs(g)[0]; var retired = g.team[1]; var pos = retired.p;
        c.Ok("队友玩累了，主宠继续出手", act.target == 1 && !act.swapped && retired.r == 0 && g.b.me.active == 0);
        g.field.wind = new GV(0, 0); g.me.p = pos - new GV(0, 2); g.Foe.body.p = new GV(3, -1);
        var shot = Gale.Shoot(g, new GV(0, 1), 1);
        c.Ok("主宠穿过它原来的位置", shot.path.Any(p => (p - pos).Len < .25f));
        c.Ok("离场的队友不再参与碰撞", shot.hits.All(h => h.by != 1 && !(h.kind == "mate" && h.index == 1)) && retired.p.Equals(pos));
        // 12-13 (QX, battle 2.0): Wait for the warning before checking the actual target. 建议
        c.Eq("先预告", Gale.WildActs(g)[0].act, "ready");
        var next = Gale.WildActs(g)[0];
        c.Ok("下次冲撞也会换目标", next.act == "charge" && next.target != 1);
        c.Done();
    }

    [Test] public void 连携预览与两次实弹逐步相同()
    {
        var c = new Checks(); var a = ComboLane(); var b = ComboLane(); var dir = new GV(0, 1);
        var preview = Gale.Preview(a, dir, 1); var shot = Gale.Shoot(a, dir, 1); var twin = Gale.Shoot(b, dir, 1);
        for (int i = 0; i < a.team.Count; i++)
        {
            c.Ok($"队员 {i} 的每一步都相同", preview.partners[i].SequenceEqual(shot.partners[i]) && shot.partners[i].SequenceEqual(twin.partners[i]));
            c.Eq($"队员 {i} 的落点相同", a.team[i].p, b.team[i].p);
        }
        c.Ok("野生宠物的落点与安心相同", a.Foe.body.p.Equals(b.Foe.body.p) && a.Foe.calm == b.Foe.calm);
        c.Done();
    }

    [Test] public void 羁绊只算自己的连携或拾光_每次一格()
    {
        var c = new Checks(); var up = new GV(0, 1);
        var g = New(); g.field = Empty(default);
        var plain = Gale.Shoot(g, up, 1);
        c.Ok("普通命中不加羁绊", plain.hits.Any(h => h.calm > 0) && g.bond == 0);
        for (int i = 1; i <= 4; i++)
        {
            g.orbs.Add(new GaleOrb { p = g.me.p });
            var lit = Gale.Shoot(g, up, .3f);
            c.Ok($"第 {i} 次拾光，上限三格", lit.orbsTaken.Count > 0 && g.bond == System.Math.Min(i, 3));
        }
        var combo = ComboLane();
        Gale.Preview(combo, up, 1); c.Eq("预览不加羁绊", combo.bond, 0);
        c.Ok("只连携也加一格", Gale.Shoot(combo, up, 1).hits.Any(h => h.combo) && combo.bond == 1);
        var both = ComboLane();
        both.orbs.Add(new GaleOrb { p = both.me.p }); both.orbs.Add(new GaleOrb { p = both.me.p + up * .4f });
        var shot = Gale.Shoot(both, up, 1);
        c.Ok("同一发连携又捡两个光点，仍只加一格", shot.orbsTaken.Count == 2 && shot.hits.Any(h => h.combo) && both.bond == 1);
        var mateOnly = ComboLane(); mateOnly.Foe.body.p = new GV(4, 0);
        var pass = Gale.Shoot(mateOnly, up, 1);
        c.Ok("只撞队友不算连携命中", pass.hits.Any(h => h.kind == "mate") && !pass.hits.Any(h => h.combo) && mateOnly.bond == 0);
        var wild = ChargeLane(); wild.orbs.Add(new GaleOrb { p = wild.Foe.body.p });
        Gale.WildActs(wild); c.Eq("野生回合不加羁绊", wild.bond, 0);
        c.Done();
    }

    [Test] public void 风轨要满格且从脚下起笔_画错不消耗()
    {
        var c = new Checks(); var g = New(); var at = g.me.p; var end = new GV(0, 1);
        g.bond = Gale.BondMax - 1;
        c.Ok("未满不能出手", Gale.RideRail(g, new[] { at, end }) == null && g.bond == 2);
        g.bond = Gale.BondMax; g.orbs.Add(new GaleOrb { p = at });
        c.Ok("远处起笔无效", Gale.RideRail(g, new[] { at + new GV(1.21f, 0), at, end }) == null);
        var near = at + new GV(1.2f, 0);
        c.Ok("空笔、点一下或原地重复都无效", Gale.RideRail(g, null) == null && Gale.RideRail(g, new[] { at }) == null
            && Gale.RideRail(g, new[] { near, near }) == null);
        c.Ok("画错保留位置、光点、回合和羁绊", g.me.p.Equals(at) && g.orbs.Count == 1 && g.turn == 0 && g.bond == 3);
        var valid = Gale.RideRail(g, new[] { near, end });
        c.Ok("起笔在边界上也能从脚下出发", valid != null && valid.path[0].Equals(at));
        c.Ok("用完不能再放", g.bond == 0 && g.turn == 1 && Gale.RideRail(g, new[] { g.me.p, at }) == null);
        g.bond = 3; Gale.Flee(g);
        c.Ok("对战结束不能出手", Gale.RideRail(g, new[] { g.me.p, at }) == null && g.bond == 3);
        c.Done();
    }

    [Test] public void 风轨穿石拾光_每只野生宠物只结算一次()
    {
        var c = new Checks(); var pet = Checks.Pet("fox", "me", 7);
        pet.skills = new List<string> { "blaze" };
        var b = Battle.Create(new List<PetInstance> { pet }, new List<PetInstance> { Checks.Pet("acorn", "a", 5), Checks.Pet("fox", "b", 6) },
            new List<ItemStack>(), Checks.Const(.5));
        var g = Gale.Create(b, 7); g.bond = 3; g.field = Empty(new GV(0, 3)); g.me.p = new GV(0, -3);
        g.foes[0].body.p = new GV(0, -.5f); g.foes[1].body.p = new GV(2, 1);
        var starts = g.foes.Select(f => f.body.p).ToArray();
        g.field.rocks.Add(new GaleRock { p = new GV(0, -1.8f), r = .55f });
        g.orbs.Add(new GaleOrb { p = new GV(0, -2.4f) }); g.Pet.hp -= 8; int hp = g.Pet.hp;
        var end = new GV(.8f, 1);
        var shot = Gale.RideRail(g, new[] { g.me.p, new GV(0, 1), new GV(2.8f, 1), end });
        c.Ok("越过石头按笔迹落地", shot.mine && (shot.end - end).Len < .0001f && !shot.hits.Any(h => h.kind == "rock"));
        c.Ok("光点正常回复，出手后归零并过一回合", shot.orbsTaken.Count == 1 && g.orbs.Count == 0
            && shot.orbsTaken[0].heal > 0 && g.Pet.hp == hp + shot.orbsTaken[0].heal && g.bond == 0 && g.turn == 1);
        for (int i = 0; i < g.foes.Count; i++)
        {
            var hits = shot.hits.Where(h => h.kind == "body" && h.index == i).ToList(); var foe = g.foes[i];
            c.Eq("折返也只撞一次", hits.Count, 1); if (hits.Count == 0) continue;
            var h = hits[0]; var mult = Gale.SkillBonuses(g.Pet, foe.mon.element).calmMult;
            int plain = Gale.CalmGain(9, 0, false, g.Pet.level, foe.mon.level, Gale.ElementFactor(g.Pet.element, foe.mon.element), mult);
            int light = i == 0 ? Gale.OrbCalm : 0;
            c.Ok("主宠按轨速撞开野生宠物", h.by == -1 && !h.combo && h.speed == 9 && !h.downwind && h.banks == 0 && (foe.body.p - starts[i]).Len > .05f);
            // 12-13 (QX, battle 2.0): Fog affects the combined rail and pickup gain. 建议
            c.Eq("先算属性技能和风轨倍率，再加拾光和雾壳", h.calm, ShellGain(h, (int)System.Math.Round(plain * 1.5f) + light));
            c.Eq("安心给对应目标", foe.calm, h.calm);
        }
        c.Done();
    }

    [Test] public void 风轨拐弯后沿当地的方向送出队友接力()
    {
        var c = new Checks(); var g = ComboLane(); g.bond = 3;
        g.me.p = new GV(-2.4f, -2); g.team[1].p = new GV(0, .1f); g.Foe.body.p = new GV(0, 2.4f);
        // 12-13 (QX-A r3): The outgoing teammate gets the same extra launch speed on a rail.
        var firstStep = Gale.Simulate(g.field, g.team[1], new GaleBody[0], new GV(0, 8 + Gale.RelaySpeed)).path[1];
        var shot = Gale.RideRail(g, new[] { g.me.p, new GV(0, -2), new GV(0, -.6f) });
        var launch = shot.hits.Single(h => h.kind == "mate" && h.index == 1 && h.by == -1);
        int frame = (int)System.Math.Round(launch.t / Gale.Dt);
        // 12-13 (QX-A r3): Include the new outgoing boost in the step check.
        c.Near("转弯处的队友加速后向上起步", (shot.partners[1][frame + 1] - firstStep).Len, 0, .0001f);
        c.Ok("伙伴和野生宠物都逐步回放", shot.partners.All(p => p.Count == shot.path.Count) && shot.others.All(p => p.Count == shot.path.Count));
        var hit = shot.hits.First(h => h.kind == "body"); var mate = g.b.me.mons[1]; var foe = g.Foe.mon;
        int plain = Gale.CalmGain(hit.speed, hit.banks, hit.downwind, mate.level, foe.level,
            Gale.ElementFactor(mate.element, foe.element), Gale.SkillBonuses(mate, foe.element).calmMult);
        // 12-13 (QX, battle 2.0): A rail-launched teammate can also break the last piece. 建议
        c.Ok("队友用自己的属性技能，按连携倍率结算", hit.by == 1 && hit.combo && hit.calm == ShellGain(hit, (int)System.Math.Round(plain * Gale.ComboBonus)));
        c.Eq("绝招里的连携不返还羁绊", g.bond, 0);
        c.Done();
    }

    [Test] public void 风轨按固定步长走满九米_在场边截断()
    {
        var c = new Checks(); var g = New(); g.bond = 3; g.me.p = new GV(0, -3); g.Foe.body.p = new GV(-4, 0);
        var turn = new GV(0, 3);
        var shot = Gale.RideRail(g, new[] { g.me.p, turn, new GV(3.5f, 3), new GV(2, -1) });
        c.Near("九米用时一秒", shot.duration, 1, .0001f);
        c.Near("沿折线累计，转弯后三米到头", (shot.end - new GV(3, 3)).Len, 0, .0001f);
        c.Ok("稀疏手势也每一步向前九米每秒", shot.path.Skip(1).Select((p, i) => (p - shot.path[i]).Len)
            .All(d => System.Math.Abs(d - 9 * Gale.Dt) < .0001f));
        g.bond = 3; g.me.p = default;
        var rim = Gale.RideRail(g, new[] { g.me.p, new GV(10, 0) });
        c.Near("落点在石边内侧", rim.end.x, g.field.radius - g.me.r, .0001f);
        c.Ok("整条风轨都在场内", rim.path.All(p => p.Len <= g.field.radius - g.me.r + .0001f));
        g.bond = 3; g.me.p = rim.end - new GV(.000001f, 0);
        c.Ok("贴着石边只往外画，没有可走的路线就保留羁绊", Gale.RideRail(g, new[] { g.me.p, new GV(10, 0) }) == null && g.bond == 3);
        c.Done();
    }

    [Test] public void 风轨同种子逐步相同_满格也能照常弹射()
    {
        var c = new Checks();
        foreach (bool rail in new[] { false, true })
        {
            var a = ComboLane(); var b = ComboLane(); a.bond = 3; b.bond = rail ? 3 : 0;
            GaleShot Fire(GaleState g) => rail ? Gale.RideRail(g, new[] { g.me.p, new GV(0, 1), new GV(2, 1) }) : Gale.Shoot(g, new GV(0, 1), 1);
            var shot = Fire(a); var twin = Fire(b);
            c.Ok("出手逐步相同", shot.path.SequenceEqual(twin.path) && shot.partners.SelectMany(p => p).SequenceEqual(twin.partners.SelectMany(p => p))
                && shot.others.SelectMany(p => p).SequenceEqual(twin.others.SelectMany(p => p)));
            c.Ok("碰撞与安心相同", shot.hits.Select(h => (h.t, h.kind, h.by, h.index, h.at, h.speed, h.calm, h.combo))
                .SequenceEqual(twin.hits.Select(h => (h.t, h.kind, h.by, h.index, h.at, h.speed, h.calm, h.combo))) && a.Foe.calm == b.Foe.calm);
            var wild = Gale.WildActs(a)[0]; var other = Gale.WildActs(b)[0];
            c.Ok("后续野生行动、风向与随机数相同", wild.act == other.act && wild.to.Equals(other.to) && a.field.wind.Equals(b.field.wind) && a.rng.Next() == b.rng.Next());
            c.Eq("只有使用风轨才会花掉三格", a.bond, rail ? 0 : 3);
        }
        c.Done();
    }

    // 12-23 (Claude): the first ride on the wind of a new game. It teaches, so it cannot be lost, and it takes nothing away that the island gives later.
    [TestCase("fox")] [TestCase("acorn")] [TestCase("shark")]
    public void 开场练习战_几弹就安心_不会输也不占首胜(string starter)
    {
        var shots = new List<int>();
        for (int i = 0; i < 40; i++)
        {
            var s = SaveRules.NewGameState(seed: 100 + i, starter: starter); var pet = s.Pet(s.party[0]); int clover = s.clover;
            var b = Battle.Create(new List<PetInstance> { pet }, new List<PetInstance> { PetMath.CreateStarter("pup", 2, "opening-pup") }, new List<ItemStack>()); b.practice = true;
            var g = Gale.Create(b, 1 + i); var hand = new Lingmu.Core.Mulberry32(50 + i); int k = 0;
            Assert.AreEqual(1, g.Foe.shellMax);
            for (; k < 30 && !Gale.AllCalm(g); k++)
            {
                float off = (float)(hand.Next() + hand.Next() + hand.Next() - 1.5) / 1.5f * 14 * (float)System.Math.PI / 180;      // a first try: up to 14 degrees off
                Gale.Shoot(g, (g.Foe.body.p - g.me.p).Rotate(off), .35f + .65f * (float)hand.Next(), null);
                if (!Gale.AllCalm(g)) foreach (var w in Gale.WildActs(g)) Assert.IsTrue(w.act is "dazed" or "wait" or "timid", "小狼不冲撞也不逃跑：" + w.act);
            }
            shots.Add(k); Assert.AreEqual(g.Pet.maxHp, g.Pet.hp, "伙伴不会受伤");
            Assert.IsTrue(Gale.LetGo(g)); Assert.AreEqual("win", b.over);
            var sum = Battle.Finish(s, b);
            Assert.AreEqual("win", sum.result); Assert.IsFalse(sum.firstWin); Assert.IsNull(s.flags.firstWinDay); Assert.AreEqual(clover, s.clover);
            Assert.AreEqual(5, pet.level); Assert.AreEqual(3, pet.skills.Count, "刚好学会第三招");
        }
        shots.Sort(); Assert.LessOrEqual(shots[20], 4, "一般三弹左右"); Assert.LessOrEqual(shots[36], 8);
    }

    [TestCase(59, 1, false, false, false, 0)]
    [TestCase(60, 1, false, false, false, 100)]
    [TestCase(100, 1, false, false, false, 100)]
    [TestCase(80, 0, false, false, false, 0)]
    [TestCase(80, 1, true, false, false, 0)]
    [TestCase(80, 1, false, true, false, 0)]
    [TestCase(80, 1, false, false, true, 0)]
    public void 藤网预估与实际捕获一致_查看不消耗(int calm, int nets, bool boss, bool fled, bool over, int percent)
    {
        var g = boss ? Boss() : New(inv: Checks.Inv(("item_net_vine", nets)));
        var foe = g.Foe;
        foe.calm = calm; foe.fled = fled;
        if (over) g.b.over = "flee";
        int count = Inventory.CountOf(g.b.inventory, "item_net_vine");
        Assert.AreEqual(percent, Gale.VineNetPercent(g, foe));
        Assert.AreEqual(percent, Gale.VineNetPercent(g, foe));
        Assert.AreEqual(count, Inventory.CountOf(g.b.inventory, "item_net_vine"));
        Assert.AreEqual(calm, foe.calm);
        Assert.AreEqual(over ? "flee" : null, g.b.over);
        Assert.AreEqual(percent == 100, Gale.ThrowVineNet(g, foe));
    }
}
