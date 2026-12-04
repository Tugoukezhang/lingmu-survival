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
        c.Ok("最爱零食：成功 +45 安心", fav.ok && fav.fav && fav.calm == Gale.SnackCalmFavourite);
        c.Eq("消耗 1 个南瓜", Checks.Count(g.b.inventory, "item_pumpkin"), 1);
        c.Ok("同只不能重复喂零食", !Gale.FeedSnack(g, g.Foe, "item_berry").ok);

        // vine net requires calm >= 60
        c.Ok("安心 45 < 60：不能扔藤网", !Gale.ThrowVineNet(g, g.Foe));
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
}
