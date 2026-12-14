// Save checks, version upgrades, checksum and the main / backup store (systems/save.js; CLAUDE.md 存档约定).
// Saves are JSON with an 8-hex FNV-1a checksum in front: "1a2b3c4d|{...}".
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Lingmu.Rules
{
    public interface ISaveStorage { string Get(string key); void Set(string key, string value); void Remove(string key); }

    // in-memory storage for tests; FailWrites simulates a full disk
    public class MemoryStorage : ISaveStorage
    {
        public readonly Dictionary<string, string> map = new Dictionary<string, string>();
        public bool FailWrites;
        public string Get(string k) => map.TryGetValue(k, out var v) ? v : null;
        public void Set(string k, string v) { if (FailWrites) throw new System.IO.IOException("full"); map[k] = v; }
        public void Remove(string k) => map.Remove(k);
    }

    public static class SaveCodec
    {
        public const string KeyMain = "lingmu.save.main", KeyBackup = "lingmu.save.backup", KeyFuture = "lingmu.save.future";
        static readonly string[] Areas = { "home", "expedition", "town", "house" };

        static bool ItemOk(ItemStack it) => it != null && it.id != null && GameData.Item(it.id) != null && it.count > 0;

        // a list of problems; empty means the state is usable
        public static List<string> Validate(GameState s)
        {
            var err = new List<string>();
            if (s == null) return new List<string> { "不是对象" };
            if (s.day < 1) err.Add("day");
            if (s.clock < 0 || s.clock > 30 * 60) err.Add("clock");   // may run past 24:00 on expeditions
            if (s.clover < 0) err.Add("clover");
            var p = s.player;
            if (p == null) err.Add("player");
            else
            {
                if (p.hp < 0) err.Add("player.hp"); if (p.hpMax < 0) err.Add("player.hpMax");
                if (p.hunger < 0) err.Add("player.hunger"); if (p.hungerMax < 0) err.Add("player.hungerMax");
                if (p.hp > p.hpMax || p.hunger > p.hungerMax) err.Add("player.上限");
                if ((p.x != null && !IsFinite(p.x.Value)) || (p.y != null && !IsFinite(p.y.Value))) err.Add("player.位置");
            }
            if (s.inventory == null || !s.inventory.All(ItemOk)) err.Add("inventory");
            // 12-13 (QX-S, save/flow): Reject unsafe party and star inputs before any member or stat table lookup.
            if (s.pets == null || !s.pets.All(pet => pet != null && GameData.Pets.Any(d => d.id == pet.species) && !string.IsNullOrEmpty(pet.uid) && pet.level >= 1 && pet.stars >= 1 && pet.stars <= 5 && (pet.hp == null || pet.hp >= 0))) err.Add("pets");
            else if (s.pets.Select(pet => pet.uid).Distinct().Count() != s.pets.Count) err.Add("pets.重复");
            var ex = s.expedition;
            if (ex != null && !(ex.changes != null && ex.changes.collected != null && ex.changes.chests != null && ex.changes.pets != null)) err.Add("expedition");
            if (s.town != null && !(s.town.friend != null && s.town.quests != null && s.town.quests.Values.All(v => v == "active" || v == "done"))) err.Add("town");
            // 12-13 (QX-S, save/flow): Validate items outside the bag too, including unclaimed mail and furniture.
            if (s.house != null && !(s.house.items != null && s.house.items.All(it => it?.id != null && GameData.Item(it.id) != null && (it.rot == 0 || it.rot == 1)))) err.Add("house");
            if (s.mailGifts != null && !s.mailGifts.All(ItemOk)) err.Add("mailGifts");
            if (s.bedsideGift != null && !ItemOk(s.bedsideGift)) err.Add("bedsideGift");
            if (s.storedWelcomeFurniture != null && s.storedWelcomeFurniture.Any(id => id == null || GameData.Item(id) == null)) err.Add("storedWelcomeFurniture");
            if (s.crystals != null && !s.crystals.Values.All(n => n >= 0)) err.Add("crystals");
            // 12-13 (QX-S, save/flow): Keep corrupt steps, unknown crops and missing counter keys out of scene and HUD lookups.
            if (s.flags == null || s.flags.guide?.step < 0) err.Add("flags");
            if (s.daily != null && !(s.daily.tasks != null && s.daily.tasks.All(t => t?.stat != null) && s.daily.@base != null)) err.Add("daily");
            var w = s.world;
            if (w != null && (w.lighthouseStep < 0 || w.lighthouseStep > Lighthouse.StepCount ||
                (!w.bridge && w.lighthouseStep != 0) || w.lighthouseLit != (w.lighthouseStep == Lighthouse.StepCount) ||
                (w.lighthouseBossDone && !w.lighthouseLit))) err.Add("world.lighthouse");
            var fm = s.farm;
            // 12-13 (QX-S, save/flow): An unknown crop would fail on the first ripe check.
            if (fm != null && !(fm.plots != null && fm.shipping != null && fm.shipping.All(ItemOk) && fm.plots.Values.All(pl =>
                pl != null && pl.days >= 0 && (pl.crop == null || GameData.Crops.ContainsKey(pl.crop))))) err.Add("farm");
            if (s.storage != null && !s.storage.All(ItemOk)) err.Add("storage");
            if (ex?.fires != null && !ex.fires.All(f => f != null && f.id != null)) err.Add("expedition.fires");
            var lb = ex?.lostBag;
            if (lb != null && !(IsFinite(lb.x) && IsFinite(lb.y) && lb.items != null && lb.items.All(ItemOk))) err.Add("expedition.lostBag");
            if (p != null && p.area == "expedition" && ex == null) err.Add("player.area");
            if (p != null && !Areas.Contains(p.area)) err.Add("player.area");
            // 12-13 (QX-S, save/flow): A party must point to distinct, existing partners.
            if (s.party == null || s.party.Count == 0 || s.party.Count > SaveRules.PartyMax || s.party.Distinct().Count() != s.party.Count ||
                !s.party.All(uid => s.pets != null && s.pets.Any(pet => pet?.uid == uid))) err.Add("party");
            return err;
        }

        static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        // ---------- migrations ----------
        // Migrations[n] turns a version-n save into version n+1. Add one entry per format change and bump
        // SaveRules.SaveVersion; never edit an old entry.
        public static readonly Dictionary<int, Func<JObject, JObject>> Migrations = new Dictionary<int, Func<JObject, JObject>>
        {
            // 1 → 2 (T11 farming): empty farm, and the hoe, watering can and some carrot seeds
            { 1, d => {
                var inv = (JArray)(d["inventory"] ?? new JArray());
                foreach (var (id, n) in new[] { ("item_hoe", 1), ("item_can", 1), ("item_seed_carrot", 6) })
                    if (!inv.Any(s => (string)s["id"] == id)) inv.Add(new JObject { ["id"] = id, ["count"] = n });
                d["inventory"] = inv; d["farm"] = JObject.Parse("{\"plots\":{},\"shipping\":[]}"); return d; } },
            // 2 → 3 (T13 town): friendship, quests and taught recipes start empty
            { 2, d => { d["town"] = JObject.Parse("{\"friend\":{},\"talkDay\":{},\"giftDay\":{},\"quests\":{}}"); d["recipes"] = new JArray(); return d; } },
            // 3 → 4 (T14): home expansion and the town bridge, both not done yet
            { 3, d => { d["world"] = JObject.Parse("{\"expanded\":false,\"bridge\":false}"); return d; } },
            // 4 → 5 (T15): an empty room in the cottage
            { 4, d => { d["house"] = JObject.Parse("{\"items\":[]}"); return d; } },
        };

        public static JObject Migrate(JObject data, Dictionary<int, Func<JObject, JObject>> migrations = null, int target = SaveRules.SaveVersion)
        {
            migrations ??= Migrations;
            var d = (JObject)data.DeepClone();
            while ((int)d["version"] < target)
            {
                int v = (int)d["version"];
                if (!migrations.TryGetValue(v, out var step)) throw new InvalidOperationException($"没有从版本 {v} 升级的方法");
                d = step(d);
                d["version"] = v + 1;
            }
            return d;
        }

        // ---------- encoding ----------
        // FNV-1a 32-bit over UTF-16 code units: detects accidental damage and casual edits (not anti-cheat)
        public static string Checksum(string str)
        {
            uint h = 0x811c9dc5;
            foreach (char c in str) { h ^= c; h = unchecked(h * 0x01000193); }
            return h.ToString("x8");
        }
        public static string Encode(GameState s) { var json = s.ToJson(); return $"{Checksum(json)}|{json}"; }

        public class Decoded { public bool ok, future; public string reason, detail; public GameState state; }

        // 12-13 (QX-S, save/flow): Preview is opt-in and never turns a future save into a writable local version.
        public static Decoded Decode(string raw, Dictionary<int, Func<JObject, JObject>> migrations = null, int target = SaveRules.SaveVersion, bool preview = false)
        {
            if (raw == null) return new Decoded { reason = "empty" };
            int bar = raw.IndexOf('|');
            if (bar != 8) return new Decoded { reason = "format" };
            string sum = raw.Substring(0, bar), json = raw.Substring(bar + 1);
            if (Checksum(json) != sum) return new Decoded { reason = "checksum" };
            JObject data;
            try { data = JObject.Parse(json); } catch { return new Decoded { reason = "json" }; }
            if (data["version"]?.Type != JTokenType.Integer) return new Decoded { reason = "version" };
            // 12-13 (QX-S, save/flow): Version overflow is also read-only. Upgrade older schemas before checking chapter invariants.
            if (!int.TryParse(data["version"].ToString(), out int version) || (version > target && !preview))
                return new Decoded { reason = "future", future = true };
            if (version < target)
                try { data = Migrate(data, migrations, target); } catch (Exception e) { return new Decoded { reason = "migrate", detail = e.Message }; }
            GameState state;
            try { state = data.ToObject<GameState>(); } catch (Exception e) { return new Decoded { reason = "invalid", detail = e.Message }; }
            var log = new List<string>();
            if (version < target) log.Add($"v{version} → v{target}");
            // 12-13 (QX-S, save/flow): A legacy empty party can be restored without guessing identities or dropping a partner.
            if (state?.party?.Count == 0 && state.pets?.Count > 0 && state.pets[0] != null)
            {
                state.party.Add(state.pets[0].uid);
                state.pets[0].job = false;
                log.Add("空队伍已补入 " + state.pets[0].uid);
            }
            var problems = Validate(state);
            if (problems.Count > 0) return new Decoded { reason = "invalid", detail = string.Join(",", problems) };
            // 12-13 (QX-S, save/flow): Only repair verified local saves. A preview must preserve the future version's inventory.
            // 12-13 (QX-S, save/flow): Old daily cards persisted the former deposit instruction alongside the counter.
            if (version <= target)
            {
                RecoverBell(state, log);
                if (state.daily != null)
                    foreach (var t in state.daily.tasks)
                        if (t.stat == "shipped" && t.text == "往出货箱放价值 60 的东西") t.text = Daily.ShippingText;
            }
            return new Decoded { ok = true, state = state, future = version > target, detail = string.Join("，", log) };
        }

        // 12-13 (QX-S, save/flow): The one-off quest cannot be repeated. Check every historical location before reissuing.
        static void RecoverBell(GameState s, List<string> log)
        {
            const string bell = "item_fox_bell";
            if (s.flags.bellAccounted || s.town == null || Town.QuestState(s, "lumi_wish") != "done") return;
            if (s.pets.Any(p => p.species == "fox" && (p.canTransform || p.form == "human")))
            {
                s.flags.bellAccounted = true;
                return;
            }
            bool Has(IEnumerable<ItemStack> items) => items?.Any(it => it.id == bell) == true;
            if (Has(s.inventory) || Has(s.storage) || Has(s.expedition?.lostBag?.items) || Has(s.farm?.shipping) || Has(s.mailGifts)) return;
            bool bag = Inventory.AddItem(s.inventory, bell, 1, Crafting.BagSlots(s));
            if (!bag) Inventory.AddItem(s.storage ??= new List<ItemStack>(), bell, 1, int.MaxValue);
            s.flags.bellAccounted = true;
            log.Add(bag ? "化形铃已补到背包" : "化形铃已补到仓库");
        }
    }

    public class SaveStore
    {
        readonly ISaveStorage storage;
        readonly Func<long> now;
        readonly Dictionary<int, Func<JObject, JObject>> migrations;
        readonly int target;
        readonly HashSet<string> blocks = new HashSet<string>();
        public string lastError;

        public SaveStore(ISaveStorage storage, Func<long> now = null, Dictionary<int, Func<JObject, JObject>> migrations = null, int target = SaveRules.SaveVersion)
        {
            this.storage = storage;
            this.now = now ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            this.migrations = migrations ?? SaveCodec.Migrations;
            this.target = target;
        }

        public bool Blocked => blocks.Count > 0;
        public void Block(string reason) => blocks.Add(reason);
        public void Unblock(string reason) => blocks.Remove(reason);

        // 12-13 (QX-S, save/flow): A read failure is never an empty slot. Both files must be safe before either can be written.
        public bool ReadOnly { get; private set; }
        public const string FutureMessage = "存档来自更新版本，当前只读。请更新游戏后继续。";
        public class Loaded
        {
            public GameState state;
            public string source, problem, log;
            public string Notice => (problem == "future" ? FutureMessage : problem == "read" ? "读取失败，当前只读。" : "") +
                (source == "backup" ? "已读取备份。" : source == "new" && problem != null ? "没有可用的本地进度。" : "") +
                (string.IsNullOrEmpty(log) ? "" : log);
        }

        public Loaded Load(Func<GameState> makeNew = null)
        {
            makeNew ??= () => SaveRules.NewGameState(now());
            bool failed = false;
            string Read(string key)
            {
                try { return storage.Get(key); }
                catch (Exception) { failed = true; return null; }
            }
            var raw = Read(SaveCodec.KeyMain);
            var other = Read(SaveCodec.KeyBackup);
            var main = SaveCodec.Decode(raw, migrations, target);
            var backup = SaveCodec.Decode(other, migrations, target);
            bool future = main.future || backup.future;
            ReadOnly = failed || future;
            string problem = future ? "future" : failed ? "read" : main.ok ? null : raw != null ? main.reason : other != null ? backup.reason : null;
            if (future)
            {
                // 12-13 (QX-S, save/flow): Retain the original and never overwrite an earlier quarantine copy, even if archiving fails.
                try
                {
                    if (storage.Get(SaveCodec.KeyFuture) == null) storage.Set(SaveCodec.KeyFuture, main.future ? raw : other);
                }
                catch (Exception e) { lastError = "archive: " + e.GetType().Name; }
                if (!main.ok && !backup.ok)
                {
                    if (main.future) main = SaveCodec.Decode(raw, migrations, target, true);
                    else backup = SaveCodec.Decode(other, migrations, target, true);
                }
            }
            var chosen = main.ok ? main : backup.ok ? backup : null;
            return new Loaded { state = chosen?.state ?? makeNew(), source = main.ok ? "main" : backup.ok ? "backup" : "new",
                problem = problem, log = chosen?.detail };
        }

        // 12-13 (QX-S, save/flow): Verify the serialized snapshot separately. The live clock stamp changes only after main reads back.
        public bool Save(GameState s) => Write(s, false);
        public bool StartNew(GameState s) => Write(s, true);

        // 12-13 (QX-S, save/flow): A store may silently truncate a successful write.
        void Put(string key, string value)
        {
            storage.Set(key, value);
            if (storage.Get(key) != value) throw new System.IO.IOException("save readback mismatch");
        }

        // 12-13 (QX-S, save/flow): Apply the write lock equally to automatic saves and explicit restarts.
        bool Write(GameState s, bool restart)
        {
            if (Blocked) { lastError = "blocked"; return false; }
            if (ReadOnly || s?.version > target) { lastError = "read-only"; return false; }
            try
            {
                // 12-13 (QX-S, save/flow): Snapshot bytes must always declare the schema that actually wrote them.
                if (s != null && s.version != target) { lastError = "invalid: version"; return false; }
                var problems = SaveCodec.Validate(s);
                if (problems.Count > 0) { lastError = "invalid: " + string.Join(",", problems); return false; }
                var prev = storage.Get(SaveCodec.KeyMain);
                var oldBackup = storage.Get(SaveCodec.KeyBackup);
                var main = SaveCodec.Decode(prev, migrations, target);
                if (main.future || SaveCodec.Decode(oldBackup, migrations, target).future)
                {
                    ReadOnly = true; lastError = "future"; return false;
                }
                var snapshot = s.ForSave(now());
                string raw = SaveCodec.Encode(snapshot);
                if (restart)
                {
                    // 12-13 (QX-S, save/flow): Verify a separate candidate while both old slots are intact, even for non-file stores.
                    const string candidate = SaveCodec.KeyMain + ".new";
                    Put(candidate, raw);
                    if (!SaveCodec.Decode(storage.Get(candidate), migrations, target).ok) throw new System.IO.IOException("invalid candidate");
                    storage.Remove(candidate);
                }
                else if (main.ok) Put(SaveCodec.KeyBackup, prev);
                // 12-13 (QX-S, save/flow): A failed final readback can leave an uncertain commit. Restore the previous main when possible.
                try { Put(SaveCodec.KeyMain, raw); }
                catch (Exception)
                {
                    if (restart && prev != null)
                    {
                        var current = storage.Get(SaveCodec.KeyMain);
                        if (current != prev && !SaveCodec.Decode(current, migrations, target).future)
                            Put(SaveCodec.KeyMain, prev);
                    }
                    throw;
                }
                s.savedAt = snapshot.savedAt;
                lastError = null;
                // 12-13 (QX-S, save/flow): Once committed, a failed backup refresh cannot undo a successful new game.
                if (restart && (prev != null || oldBackup != null))
                    try { Put(SaveCodec.KeyBackup, raw); }
                    catch (Exception e) { lastError = "backup: " + e.GetType().Name; }
                return true;
            }
            catch (Exception e) { lastError = e.GetType().Name; return false; }
        }

        // 12-13 (QX-S, save/flow): Even a successfully archived newer slot stays read-only under explicit maintenance.
        internal void Wipe()
        {
            if (ReadOnly || SaveCodec.Decode(storage.Get(SaveCodec.KeyMain), migrations, target).future ||
                SaveCodec.Decode(storage.Get(SaveCodec.KeyBackup), migrations, target).future) return;
            storage.Remove(SaveCodec.KeyMain); storage.Remove(SaveCodec.KeyBackup);
        }
    }
}
