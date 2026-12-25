// 12-13 (QX-S, save/flow): EditMode regressions use in-memory saves only. No real player files or scene loads. 建议
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lingmu.Game;
using Lingmu.Rules;
using Lingmu.UI;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class QxS_SaveFlowTests
{
    const string Bell = "item_fox_bell", Fish = "item_fish_roast";
    static GameState New(string starter = "fox") => SaveRules.NewGameState(1, starter: starter);
    static GameState RoundTrip(GameState s)
    {
        var result = SaveCodec.Decode(SaveCodec.Encode(s));
        Assert.IsTrue(result.ok, result.reason + " " + result.detail);
        return result.state;
    }

    static GameState Tower()
    {
        var s = New();
        s.player.area = "town";
        s.world.bridge = s.world.lighthouseLit = true;
        s.world.lighthouseStep = Lighthouse.StepCount;
        return s;
    }

    // 12-13 (QX-S, save/flow): Repeated failures, a successful retry, a pending photo and a cold load must not duplicate the prize. 建议
    [Test] public void QxS_S01_RetryDoesNotRepeatReward()
    {
        var disk = new MemoryStorage();
        var store = new SaveStore(disk);
        var s = Tower();
        int before = s.clover;
        Assert.IsTrue(store.Save(s));
        Assert.IsTrue(Lighthouse.Complete(s, "win", out _));
        disk.FailWrites = true;
        var gate = new TownArea.EndingWrite(() => store.Save(s));
        for (int i = 0; i < 10; i++)
        {
            gate.Retry();
            Assert.IsTrue(gate.Waiting);
            Assert.IsFalse(Lighthouse.Complete(s, "win", out _));
        }
        Assert.IsFalse(new SaveStore(disk).Load().state.world.lighthouseBossDone);
        disk.FailWrites = false;
        gate.Retry(); gate.Retry(); gate.Leave();
        Assert.IsTrue(gate.Saved && !gate.Keep && !gate.Waiting);
        s = new SaveStore(disk).Load().state;
        Assert.AreEqual(s.day, s.world.endingPhotoDay);
        Assert.IsFalse(s.world.endingPlayed);
        Assert.IsNull(s.world.endingPhotoJpeg);
        Assert.IsFalse(Lighthouse.Complete(s, "win", out _));
        Assert.AreEqual(before + Lighthouse.RewardClover, s.clover);
        Assert.AreEqual(1, Checks.Count(s.inventory, Lighthouse.RewardItem));
    }

    // 12-13 (QX-S, save/flow): Either failure panel can return to town and must ignore a late retry. 建议
    [TestCase(false), TestCase(true)]
    public void QxS_S01_KeepAndResume(bool photo)
    {
        var disk = new MemoryStorage();
        var store = new SaveStore(disk);
        var s = Tower();
        Assert.IsTrue(Lighthouse.Complete(s, "win", out _));
        if (photo)
        {
            Assert.IsTrue(store.Save(s));
            s.world.endingPlayed = true;
            s.world.endingPhotoJpeg = new byte[] { 1, 2, 3 };
        }
        disk.FailWrites = true;
        int writes = 0;
        var gate = new TownArea.EndingWrite(() => { writes++; return store.Save(s); });
        gate.Retry(); gate.Leave(); gate.Retry();
        Assert.IsTrue(gate.Keep && !gate.Waiting && !gate.Saved);
        Assert.AreEqual(1, writes);
        var clock = new GameClock();
        clock.Pause("ending setup"); clock.Pause("menu");
        GameSession.ReleaseEndingPauses(clock);
        Assert.IsFalse(clock.Paused);
        disk.FailWrites = false;
        Assert.IsTrue(store.Save(s));
        var back = store.Load().state;
        Assert.IsTrue(back.world.lighthouseBossDone);
        Assert.AreEqual(photo, back.world.endingPlayed);
        Assert.AreEqual(photo, back.world.endingPhotoJpeg != null);
    }

    // 12-13 (QX-S, save/flow): Interrupt every file operation, including readback, backup, marker switch and missing-file moves. 建议
    sealed class FaultFiles : FileSaveStorage
    {
        readonly Dictionary<string, string> files;
        readonly bool replace;
        internal int calls, cut = int.MaxValue;
        internal bool tear;
        internal FaultFiles(bool replace, Dictionary<string, string> files) : base("ram")
        {
            this.replace = replace; this.files = files;
        }
        void Step() { if (++calls >= cut) throw new IOException("power lost"); }
        internal override string ReadFile(string path)
        {
            Step(); return files.TryGetValue(path, out string text) ? text : null;
        }
        internal override void WriteFile(string path, string value)
        {
            Step(); files[path] = tear ? value.Substring(0, value.Length / 2) : value;
        }
        internal override void DeleteFile(string path) { Step(); files.Remove(path); }
        internal override void MoveFile(string from, string to)
        {
            Step(); files.Add(to, files[from]); files.Remove(from);
        }
        internal override void ReplaceFile(string from, string to)
        {
            Step();
            if (!replace) throw new PlatformNotSupportedException();
            Assert.IsTrue(files.ContainsKey(to));
            files[to] = files[from]; files.Remove(from);
        }
    }

    // 12-13 (QX-S, save/flow): Treat a power cut as a cold process, never reuse the in-memory state to decide which slot won. 建议
    [TestCase(true, true), TestCase(false, true), TestCase(true, false), TestCase(false, false)]
    public void QxS_S02_ColdBootAtEveryFileStep(bool replace, bool restart)
    {
        var baseline = new Dictionary<string, string>();
        var disk = new FaultFiles(replace, baseline);
        var first = New("acorn"); var old = New("shark");
        disk.Set(SaveCodec.KeyBackup, SaveCodec.Encode(first));
        disk.Set(SaveCodec.KeyMain, SaveCodec.Encode(old));
        int operations = 0;
        for (int cut = 0; cut <= operations; cut++)
        {
            var files = new Dictionary<string, string>(baseline);
            var io = new FaultFiles(replace, files);
            if (cut > 0) io.cut = cut;
            var store = new SaveStore(io, () => 42);
            var fresh = New();
            bool saved = restart ? store.StartNew(fresh) : store.Save(fresh);
            if (cut == 0) { Assert.IsTrue(saved); operations = io.calls; }
            Assert.AreEqual(saved ? 42 : 0, fresh.savedAt, "stamp " + cut);
            var cold = new FaultFiles(replace, files);
            var slot = new SaveStore(cold).Load(() => null);
            Assert.AreEqual("main", slot.source, "cut " + cut);
            Assert.IsTrue(slot.state.flags.starter == "shark" || slot.state.flags.starter == "fox");
            if (saved) Assert.AreEqual("fox", slot.state.flags.starter);
            if (restart && slot.state.flags.starter == "shark")
                Assert.AreEqual(SaveCodec.Encode(first), cold.Get(SaveCodec.KeyBackup));
            Assert.IsTrue(SaveCodec.Decode(cold.Get(SaveCodec.KeyBackup)).ok);
        }
        Assert.Greater(operations, 0);
    }

    // 12-13 (QX-S, save/flow): A bad candidate or an interrupted inactive slot leaves the previous pair accessible. 建议
    [TestCase(true), TestCase(false)]
    public void QxS_S02_TornWritePreservesPair(bool replace)
    {
        var disk = new FaultFiles(replace, new Dictionary<string, string>());
        var store = new SaveStore(disk);
        Assert.IsTrue(store.Save(New("acorn")));
        Assert.IsTrue(store.Save(New("shark")));
        string main = disk.Get(SaveCodec.KeyMain), backup = disk.Get(SaveCodec.KeyBackup);
        disk.tear = true;
        Assert.IsFalse(store.StartNew(New()));
        Assert.AreEqual(main, disk.Get(SaveCodec.KeyMain));
        Assert.AreEqual(backup, disk.Get(SaveCodec.KeyBackup));
        disk.tear = false;
        Assert.IsTrue(store.Save(New()));
        Assert.AreEqual(main, disk.Get(SaveCodec.KeyBackup));
        Assert.AreEqual("fox", new SaveStore(disk).Load().state.flags.starter);
    }

    // 12-13 (QX-S, save/flow): Simulate a damaged marker and a failed read. Neither may be mistaken for an empty save. 建议
    [Test] public void QxS_S02_MarkerAndUnreadableSlot()
    {
        var files = new Dictionary<string, string>();
        var disk = new FaultFiles(false, files);
        disk.Set(SaveCodec.KeyMain, SaveCodec.Encode(New("shark")));
        disk.Set(SaveCodec.KeyMain, SaveCodec.Encode(New("acorn")));
        Assert.AreEqual("acorn", new SaveStore(disk).Load().state.flags.starter);
        string marker = files.Keys.Single(k => k.EndsWith(".ok"));
        files[marker] = "torn";
        Assert.AreEqual("shark", new SaveStore(disk).Load().state.flags.starter);
        var unreadable = new SaveStore(new FaultFiles(false, files) { cut = 1 });
        Assert.AreEqual("read", unreadable.Load(() => null).problem);
        Assert.IsTrue(unreadable.ReadOnly);
        Assert.IsFalse(unreadable.StartNew(New()));
        Assert.AreEqual("shark", new SaveStore(disk).Load().state.flags.starter);
    }

    // 12-13 (QX-S, save/flow): Even a failed quarantine and a fresh store that skipped Load must leave newer bytes intact. 建议
    [TestCase(true), TestCase(false)]
    public void QxS_S03_FutureLocksBothSlots(bool newerMain)
    {
        var disk = new MemoryStorage();
        var future = New(); future.version++;
        string key = newerMain ? SaveCodec.KeyMain : SaveCodec.KeyBackup;
        disk.Set(key, SaveCodec.Encode(future));
        disk.Set(newerMain ? SaveCodec.KeyBackup : SaveCodec.KeyMain, SaveCodec.Encode(New("shark")));
        var store = new SaveStore(disk);
        disk.FailWrites = true;
        var loaded = store.Load();
        // 12-13 (QX-S, save/flow): The read-only lock covers explicit cleanup as well as normal writes.
        store.Wipe(); Assert.AreEqual(SaveCodec.Encode(future), disk.Get(key));
        Assert.AreEqual("future", loaded.problem);
        StringAssert.Contains("只读", loaded.Notice);
        Assert.AreEqual("shark", loaded.state.flags.starter);
        Assert.AreEqual(newerMain ? "backup" : "main", loaded.source);
        disk.FailWrites = false;
        Assert.IsTrue(store.ReadOnly);
        Assert.IsFalse(store.Save(loaded.state));
        Assert.IsFalse(store.StartNew(New()));
        Assert.IsFalse(new SaveStore(disk).Save(New()));
        Assert.AreEqual(SaveCodec.Encode(future), disk.Get(key));
        Assert.AreEqual(0, loaded.state.savedAt);
    }

    // 12-13 (QX-S, save/flow): A compatible projection is for inspection only. Another archived version stays untouched. 建议
    [Test] public void QxS_S03_PreviewAndTimestamp()
    {
        var disk = new MemoryStorage();
        var newer = New(); newer.version++;
        disk.Set(SaveCodec.KeyMain, SaveCodec.Encode(newer));
        disk.Set(SaveCodec.KeyFuture, "earlier archive");
        var store = new SaveStore(disk, () => 77);
        var loaded = store.Load(() => null);
        Assert.AreEqual(newer.version, loaded.state.version);
        Assert.IsTrue(store.ReadOnly);
        Assert.IsFalse(store.Save(loaded.state));
        Assert.AreEqual("earlier archive", disk.Get(SaveCodec.KeyFuture));
        var other = new MemoryStorage { FailWrites = true };
        store = new SaveStore(other, () => 77);
        var s = New(); s.savedAt = 23;
        Assert.IsFalse(store.Save(s)); Assert.AreEqual(23, s.savedAt);
        other.FailWrites = false;
        Assert.IsTrue(store.Save(s)); Assert.AreEqual(77, s.savedAt);
        Assert.AreEqual(77, store.Load().state.savedAt);
    }

    // 12-13 (QX-S, save/flow): Migrate each genuine historical shape and check that the upgraded snapshot loads twice. 建议
    [TestCase(1), TestCase(2), TestCase(3), TestCase(4)]
    public void QxS_S04_Upgrade(int version)
    {
        var data = Checks.AsJson(New()); data["version"] = version;
        data.Remove("house");
        if (version < 4) data.Remove("world");
        if (version < 3) { data.Remove("town"); data.Remove("recipes"); }
        if (version < 2) { data.Remove("farm"); data["inventory"] = new JArray(); }
        var decoded = SaveCodec.Decode(Checks.Raw(data));
        Assert.IsTrue(decoded.ok, decoded.detail);
        StringAssert.Contains("v" + version, decoded.detail);
        var s = RoundTrip(decoded.state);
        Assert.AreEqual(SaveRules.SaveVersion, s.version);
        Assert.IsNotNull(s.house); Assert.IsNotNull(s.world); Assert.IsNotNull(s.town); Assert.IsNotNull(s.farm);
        Assert.AreEqual(1, Checks.Count(s.inventory, "item_hoe"));
        Assert.AreEqual("pet-fox", s.party.Single());
    }

    // 12-13 (QX-S, save/flow): Recompute checksums on semantically corrupt saves. No out-of-range step can reach a scene. 建议
    [Test] public void QxS_S04_SemanticFallbackAndDoubleCorruption()
    {
        var disk = new MemoryStorage();
        var store = new SaveStore(disk);
        disk.Set(SaveCodec.KeyBackup, SaveCodec.Encode(New("shark")));
        foreach (Action<GameState> breakSave in new Action<GameState>[] {
            s => s.world.lighthouseStep = 6, s => s.world.lighthouseStep = -1,
            s => s.world.lighthouseStep = 1, s => s.world.lighthouseLit = true,
            s => s.world.lighthouseBossDone = true, s => { s.world.bridge = true; s.world.lighthouseStep = 3; },
            s => s.party.Add(s.party[0]), s => s.pets[0].stars = 0, s => s.pets[0].stars = 6,
            s => s.farm.plots["0,0"] = new FarmPlot { crop = "missing" },
            s => s.inventory.Add(new ItemStack("unknown", 1)), s => s.storage = Checks.Inv(("unknown", 1)),
            s => s.mailGifts = Checks.Inv(("unknown", 1)) })
        {
            var s = New(); breakSave(s);
            Assert.IsNotEmpty(SaveCodec.Validate(s));
            disk.Set(SaveCodec.KeyMain, SaveCodec.Encode(s));
            var back = store.Load();
            Assert.AreEqual("backup", back.source); Assert.AreEqual("shark", back.state.flags.starter);
            Assert.IsFalse(store.Save(s));
        }
        disk.Set(SaveCodec.KeyMain, "torn"); disk.Set(SaveCodec.KeyBackup, "broken");
        Assert.AreEqual("new", store.Load().source); Assert.IsNull(store.Load(() => null).state);
        var empty = New(); empty.party.Clear();
        var repaired = SaveCodec.Decode(SaveCodec.Encode(empty));
        Assert.AreEqual("pet-fox", repaired.state.party.Single()); StringAssert.Contains("空队伍", repaired.detail);
    }

    // 12-13 (QX-S, save/flow): Bound items survive ordinary loss, replacing an older lost bag and abandoning the island. 建议
    [Test] public void QxS_S05_BoundItemsAndLostBags()
    {
        var s = New(); s.day = 4;
        s.inventory = Checks.Inv((Bell, 1), ("item_wood", 1));
        Assert.IsFalse(Town.Giftable(Bell));
        Assert.AreEqual("not-giftable", Town.Gift(s, "granny", Bell).reason);
        Assert.IsFalse(Farm.Ship(s, Bell).ok);
        Assert.AreEqual(0, Town.FriendOf(s, "granny"));
        Assert.IsTrue(Travel.Depart(s, "new").ok);
        var faint = Travel.Faint(s, 1, 1);
        Assert.AreEqual(1, Checks.Count(s.inventory, Bell));
        Assert.AreEqual(0, Checks.Count(faint.dropped, Bell));
        Assert.AreEqual(1, Checks.Count(faint.dropped, "item_wood"));
        foreach (bool swap in new[] { false, true })
        {
            var legacy = New(); legacy.day = 4;
            legacy.expedition = new ExpeditionState { lostBag = new LostBag { items = Checks.Inv((Bell, 1)) } };
            Assert.IsTrue(Travel.Depart(legacy, swap ? "new" : "last").ok);
            if (!swap) Travel.Faint(legacy, 1, 2);
            Assert.AreEqual(1, Checks.Count(RoundTrip(legacy).storage, Bell));
        }
    }

    // 12-13 (QX-S, save/flow): Exercise the general flag on a normally priced item, restoring the shared definition after the test. 建议
    [Test] public void QxS_S05_FlaggedPricedItem()
    {
        var s = New(); s.day = 4;
        string id = Errands.BasketCrop(s);
        var item = GameData.Item(id); bool wasUnique = item.unique;
        try
        {
            item.unique = true;
            s.inventory = Checks.Inv((id, 1));
            Assert.IsFalse(Farm.Shippable(id)); Assert.IsFalse(Town.Giftable(id));
            Assert.IsFalse(Errands.SellToBasket(s).ok);
            Travel.Depart(s, "new"); Travel.Faint(s, 0, 0);
            Assert.AreEqual(1, Checks.Count(s.inventory, id));
            s.farm.shipping.Add(new ItemStack(id, 1));
            int before = s.clover; Farm.SettleShipping(s);
            Assert.AreEqual(before, s.clover); Assert.AreEqual(1, Checks.Count(s.storage, id));
        }
        finally { item.unique = wasUnique; }
    }

    // 12-13 (QX-S, save/flow): The completed quest is necessary but not sufficient for compensation. Check all old locations. 建议
    [Test] public void QxS_S05_BellRecoveryExactlyOnce()
    {
        var s = New();
        Assert.AreEqual(0, Checks.Count(RoundTrip(s).inventory, Bell));
        s.town.quests["lumi_wish"] = "done";
        var fixedSave = RoundTrip(s);
        Assert.AreEqual(1, Checks.Count(fixedSave.inventory, Bell));
        Inventory.RemoveItem(fixedSave.inventory, Bell);
        Assert.AreEqual(0, Checks.Count(RoundTrip(fixedSave).inventory, Bell));
        var full = s.Clone();
        full.inventory = GameData.Items.Keys.Where(id => id != Bell && id != "item_bigbag")
            .Take(Inventory.BagSlots).Select(id => new ItemStack(id, 1)).ToList();
        Assert.AreEqual(1, Checks.Count(RoundTrip(full).storage, Bell));
        var bag = s.Clone(); Inventory.AddItem(bag.inventory, Bell);
        Assert.AreEqual(1, Checks.Count(RoundTrip(bag).inventory, Bell));
        var stored = s.Clone(); stored.storage = Checks.Inv((Bell, 1));
        Assert.AreEqual(0, Checks.Count(RoundTrip(stored).inventory, Bell));
        var lost = s.Clone();
        lost.expedition = new ExpeditionState { lostBag = new LostBag { items = Checks.Inv((Bell, 1)) } };
        Assert.AreEqual(0, Checks.Count(RoundTrip(lost).inventory, Bell));
        s.pets[0].canTransform = true; s.pets.Add(Checks.Pet("fox"));
        var used = RoundTrip(s);
        Assert.AreEqual(0, Checks.Count(used.inventory, Bell));
        var review = new Growth.ReleaseReview(used, "pet-fox"); review.Review();
        Assert.AreEqual("bound", review.Confirm(used).reason);
        Assert.IsNotNull(used.Pet("pet-fox"));
    }

    // 12-13 (QX-S, save/flow): Each protected category independently needs a fresh review. A stale callback cannot switch individuals. 建议
    [TestCase("starter"), TestCase("shiny"), TestCase("evolved"), TestCase("book"), TestCase("stars")]
    public void QxS_S06_ReviewCancelDoubleTapAndReload(string kind)
    {
        var s = New();
        string uid = kind == "starter" ? "pet-fox" : "fox-copy";
        var copy = Checks.Pet("fox", "copy"); s.pets.Add(copy);
        if (kind == "shiny") copy.shiny = true;
        if (kind == "evolved") copy.evolved = true;
        if (kind == "book")
        {
            Inventory.AddItem(s.inventory, "item_book_heal");
            Assert.IsTrue(Growth.LearnSkill(s, uid, "item_book_heal", 0).ok);
        }
        if (kind == "stars")
        {
            s.crystals = new Dictionary<string, int> { ["fox"] = Growth.StarCost(copy.stars) };
            Assert.IsTrue(Growth.StarUp(s, uid).ok);
        }
        s.party.Add(copy.uid);
        s = RoundTrip(s);
        string before = s.ToJson();
        Assert.AreEqual("confirm", Growth.ConvertToCrystal(s, uid).reason);
        var review = new Growth.ReleaseReview(s, uid);
        StringAssert.Contains(PetMath.DisplayName(s.Pet(uid)), review.Summary);
        StringAssert.Contains(uid, review.Summary);
        StringAssert.Contains("好感", review.Summary);
        // 12-13 (QX-S, save/flow): The warning must name the real investment even after saving and reloading. 建议
        if (kind == "book")
        {
            StringAssert.Contains(GameData.Skill(Growth.BookSkill("item_book_heal")).name, review.Summary);
            StringAssert.Contains("技能书 ×1", review.Summary);
        }
        if (kind == "stars") StringAssert.Contains($"结晶 ×{Growth.StarCost(copy.stars - 1)}", review.Summary);
        if (kind == "evolved") StringAssert.Contains(GameData.Item(GameData.Species(copy.species).evolution.stone).name, review.Summary);
        Assert.IsFalse(review.Confirm(s).ok);
        review.Review(); review.Review(); review.Cancel();
        Assert.IsFalse(review.Confirm(s).ok);
        Assert.AreEqual(before, s.ToJson());
        var stale = new Growth.ReleaseReview(s, uid); stale.Review();
        s = RoundTrip(s); Assert.IsFalse(stale.Confirm(s).ok);
        int stars = s.Pet(uid).stars;
        var current = new Growth.ReleaseReview(s, uid); current.Review();
        Assert.IsTrue(current.Confirm(s).ok);
        Assert.IsFalse(current.Confirm(s).ok);
        Assert.AreEqual(stars, Growth.CrystalsOf(s, "fox"));
        Assert.IsNull(s.Pet(uid));
        Assert.AreEqual(1, RoundTrip(s).party.Count);
    }

    // 12-13 (QX-S, save/flow): Exercise a full bag and a slot beyond the default capacity, including bridge gifts. 建议
    [TestCase(false), TestCase(true)]
    public void QxS_S07_OverflowDestination(bool extended)
    {
        var s = Tower();
        s.inventory = GameData.Items.Keys.Where(id => id != Lighthouse.RewardItem && id != "item_bigbag" && !id.StartsWith("item_seed_"))
            .Take(Inventory.BagSlots).Select(id => new ItemStack(id, 1)).ToList();
        if (extended) s.inventory[0].id = "item_bigbag";
        Assert.IsTrue(Lighthouse.Complete(s, "win", out bool inBag));
        Assert.AreEqual(extended, inBag);
        var gift = Progress.ClaimBridgeGift(s);
        Assert.IsNotNull(gift.seed); Assert.AreEqual(!extended, gift.stored);
        s = RoundTrip(s);
        var destination = extended ? s.inventory : s.storage;
        Assert.AreEqual(1, Checks.Count(destination, Lighthouse.RewardItem));
        Assert.AreEqual(1, Checks.Count(destination, gift.seed));
        Assert.IsFalse(Lighthouse.Complete(s, "win", out _));
        Assert.IsNull(Progress.ClaimBridgeGift(s));
    }

    // 12-13 (QX-S, save/flow): Pin the outgoing task and attendance reward independently of random daily task selection. 建议
    static DailyTask Task(GameState s, string stat, int n)
    {
        var task = new DailyTask { id = stat, stat = stat, n = n, text = "测试任务" };
        s.daily = new DailyState { day = s.day, tasks = new List<DailyTask> { task } };
        return task;
    }

    // 12-13 (QX-S, save/flow): One fish can be taken back repeatedly. Only net goods and the previous day's seed qualify. 建议
    [TestCase(3), TestCase(7), TestCase(8), TestCase(12)]
    public void QxS_S10_NetShipmentAndAttendance(int day)
    {
        var s = New(); s.day = day;
        var task = Task(s, "shipped", 60);
        int before = s.clover;
        for (int i = 0; i < 3; i++)
        {
            Assert.IsTrue(Farm.Ship(s, Fish).ok); Assert.IsEmpty(Daily.Check(s).done);
            Assert.IsTrue(Farm.Unship(s, Fish).ok); Assert.AreEqual(0, Daily.Progress(s, task));
        }
        Guide.Bump(s, "shipped", 60);
        var cancelled = RoundTrip(s);
        Settlement.Run(cancelled);
        Assert.AreEqual(before, cancelled.clover);
        Assert.AreEqual(1, Checks.Count(cancelled.inventory, Fish));
        Inventory.AddItem(s.inventory, Fish, 2);
        Assert.IsTrue(Farm.Ship(s, Fish, 3).ok); Assert.AreEqual(60, Daily.Progress(s, task));
        Assert.IsEmpty(Daily.Check(s).done);
        Farm.Unship(s, Fish); Farm.Ship(s, Fish, 2);
        Assert.AreEqual(40, Daily.Progress(s, task)); Farm.Ship(s, Fish);
        Assert.AreEqual(60, Daily.Progress(s, task)); Assert.AreEqual(before, s.clover);
        var seed = GameData.Crops[GameData.CropIds[(day * 3) % GameData.CropIds.Count]].seed;
        int seeds = Checks.Count(s.inventory, seed), pay = Daily.Reward(s) + Daily.Bonus(s);
        var report = Settlement.Run(s);
        Assert.IsTrue(task.done && s.daily.bonus);
        Assert.AreEqual(before + 60 + pay, s.clover);
        Assert.AreEqual(seeds + 1, Checks.Count(s.inventory, seed));
        Assert.AreEqual(1, report.lines.Count(line => line.Contains("全勤")));
        Assert.AreEqual(0, Farm.ShippingValue(s));
        int paid = s.clover; Daily.Check(s); Settlement.Run(s);
        Assert.AreEqual(paid, s.clover);
    }

    // 12-13 (QX-S, save/flow): Basket revenue and a real box shipment add together without re-paying the basket. 建议
    [Test] public void QxS_S10_BasketAndBox()
    {
        var s = New(); s.day = 3;
        string crop = Errands.BasketCrop(s);
        s.inventory = Checks.Inv((crop, 1), (Fish, 1));
        var task = Task(s, "shipped", Errands.BasketPrice(s) + Farm.PriceOf(Fish).Value);
        int before = s.clover;
        Assert.IsTrue(Errands.SellToBasket(s).ok);
        Assert.IsTrue(Farm.Ship(s, Fish).ok);
        Assert.AreEqual(task.n, Daily.Progress(s, task));
        Assert.IsEmpty(Daily.Check(s).done);
        int pay = Daily.Reward(s) + Daily.Bonus(s); Settlement.Run(s);
        Assert.AreEqual(before + task.n + pay, s.clover);
    }

    // 12-13 (QX-S, save/flow): Retained counters beat the stale step baseline for all starters, including camping before the catch. 建议
    [TestCase("fox"), TestCase("acorn"), TestCase("shark")]
    public void QxS_S11_EarlyActionsAndChapterEnd(string starter)
    {
        var s = New(starter);
        Travel.Depart(s, "new"); Guide.Check(s);
        Guide.Bump(s, "gather", 2); Guide.Bump(s, "catches"); Guide.Check(s);
        var view = Goals.Pick(s, null);
        Assert.AreEqual("guide:gather", view.id);
        Assert.AreEqual(2, view.have); Assert.AreEqual(3, view.need);
        Assert.AreEqual(Guide.Progress(s, Guide.Current(s)), view.have);
        Guide.Bump(s, "gather"); Guide.Check(s);
        Assert.AreEqual("axe", Guide.Current(s).id);
        s = New(starter);
        Guide.SetOff(s, true);
        // 12-13 (QX-S, save/flow): Plant at home before the trip and camp with the guide disabled. 建议
        Assert.IsTrue(Farm.Till(s, "0,0").ok);
        Assert.IsTrue(Farm.Plant(s, "0,0", "item_seed_carrot").ok);
        Travel.Depart(s, "new");
        Guide.Bump(s, "gather", 3); Guide.Bump(s, "campSleeps"); Settlement.Run(s);
        Inventory.AddItem(s.inventory, "item_axe");
        Guide.Bump(s, "catches");
        Assert.IsNull(Guide.Check(s)); Assert.AreEqual(0, Guide.State(s).step);
        Guide.SetOff(s, false); Guide.Check(s);
        Assert.AreEqual("water", Guide.Current(s).id);
        s.world.bridge = s.world.lighthouseLit = true; s.world.lighthouseStep = Lighthouse.StepCount;
        Guide.State(s).step = Array.FindIndex(Guide.Goals, g => g.id == "till");
        Assert.IsTrue(Lighthouse.Complete(s, "win", out _));
        s = RoundTrip(s);
        Assert.IsTrue(Guide.Done(s)); Assert.IsNull(Guide.Current(s));
        Assert.AreEqual("main:explore", Goals.Pick(s, "guide:till").id);
    }

    // 12-13 (QX-S, save/flow): Default decor never counts as player input. 建议
    [Test] public void QxS_S11_WelcomeNeedsManualPlacement()
    {
        var s = New();
        Guide.State(s).step = Array.FindIndex(Guide.Goals, g => g.id == "decorate");
        Assert.IsTrue(Cottage.Welcome(s)); Assert.IsNull(Guide.Check(s));
        var item = s.house.items[0];
        Assert.IsTrue(House.PickUp(s, 0).ok);
        Assert.IsTrue(House.Place(s, item.id, item.x, item.y, item.rot).ok);
        Assert.AreEqual("decorate", Guide.Check(s).id);
        Assert.IsTrue(Guide.Done(s));
    }

    // 12-13 (QX-S, save/flow): A heart gift and a daily attendance payout must survive in one string, with no second payout. 建议
    [Test] public void QxS_S14_OneReceiptForGiftHeartAndDaily()
    {
        var s = New(); Task(s, "talk", 1);
        int before = s.town.friend["granny"] = 59;
        var talk = Town.Talk(s, "granny");
        Assert.IsNotNull(talk.present); Assert.IsFalse(talk.present.full);
        var action = GameUI.ResidentReceipt(s, "granny", before, null, talk.present);
        string text = GameSession.Receipt(s, action, out bool celebrate);
        Assert.IsTrue(celebrate);
        foreach (string id in talk.present.items.Keys) StringAssert.Contains(GameData.Item(id).name, text);
        foreach (var part in new[] { "好感 +1", "达到 3 心", "每日完成", "全勤" }) StringAssert.Contains(part, text);
        int paid = s.clover;
        Assert.IsNull(GameSession.Receipt(s, null, out _));
        Assert.AreEqual(paid, s.clover);
    }

    // 12-13 (QX-S, save/flow): Deliver a real loved item. A combined receipt must keep both friendship and the handed-over item. 建议
    [Test] public void QxS_S14_GiftAndFriendship()
    {
        var s = New();
        var npc = GameData.Npcs["granny"];
        string item = npc.loves.First(Town.Giftable);
        Inventory.AddItem(s.inventory, item);
        int before = Town.FriendOf(s, "granny");
        var r = Town.Gift(s, "granny", item);
        Assert.IsTrue(r.ok);
        var action = GameUI.ResidentReceipt(s, "granny", before, "送出" + GameData.Item(item).name);
        string text = GameSession.Receipt(s, action, out _);
        StringAssert.Contains(GameData.Item(item).name, text);
        StringAssert.Contains("好感 +" + r.gain, text);
    }

    // 12-13 (QX-S, save/flow): Only actual friendship survives the cap. Quest rewards remain alongside the attendance bonus. 建议
    [Test] public void QxS_S14_QuestAtFriendCap()
    {
        var s = New(); Task(s, "quests", 1);
        s.town.friend["granny"] = 99;
        Inventory.AddItem(s.inventory, "item_carrot", 3);
        Assert.IsTrue(Town.Accept(s, "granny_carrot").ok);
        var result = Town.Complete(s, "granny_carrot");
        Assert.IsTrue(result.ok);
        // 12-13 (QX-S, save/flow): Exercise the same formatter the hand-in button uses. 建议
        var action = GameUI.ResidentReceipt(s, "granny", 99, GameData.Quest("granny_carrot").title + " " + GameUI.QuestRewards(result.reward, false));
        string text = GameSession.Receipt(s, action, out _);
        foreach (var part in new[] { "萝卜汤", "四叶草 +60", "好感 +1", "每日完成", "全勤" }) StringAssert.Contains(part, text);
        StringAssert.DoesNotContain("好感 +10", text);
    }
}
