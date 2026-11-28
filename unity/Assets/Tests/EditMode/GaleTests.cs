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
}
