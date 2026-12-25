// The whole game state, one object, saved as JSON (web version: game/src/systems/save.js newGameState).
// Field names follow the web save so the two stay comparable. Unknown fields are kept ([JsonExtensionData])
// instead of being lost.
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Lingmu.Rules
{
    public class ItemStack
    {
        public string id; public int count;
        public ItemStack() { }
        public ItemStack(string id, int count) { this.id = id; this.count = count; }
        public ItemStack Clone() => new ItemStack(id, count);
    }

    public class PlayerState
    {
        public string area = "home";
        public double? x, y;                      // null = arrive at the default spot
        public int hp = 100, hpMax = 100, hunger = 100, hungerMax = 100;
        public int? hungerAcc;                    // minutes towards the next −1 fullness
        public int? torchUntil;                   // absolute game minute
        [JsonExtensionData] public IDictionary<string, JToken> extra;
    }

    public class BondState { public int day, battle, trip; }

    public class PetInstance
    {
        public string uid, species, nature = "gentle", form = "animal";
        public int level = 1, exp, stars = 3, affection;
        public bool shiny, evolved, canTransform;
        public List<string> skills = new List<string>();
        public Dictionary<string, string> cosmetics = new Dictionary<string, string>();
        public int? hp;                           // null = full
        public bool job;                          // working at home
        public int? fedDay, pettedDay;
        // 12-13 (QX-S, save/flow): Record only actual spending. Old saves cannot tell us how many books were replaced.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public int booksUsed, crystalsSpent;
        public BondState bond;
        [JsonExtensionData] public IDictionary<string, JToken> extra;
        public PetInstance Clone() => JsonConvert.DeserializeObject<PetInstance>(JsonConvert.SerializeObject(this));
    }

    public class GuideState { public int step; public Dictionary<string, int> @base = new Dictionary<string, int>(); public bool off; }

    public class Flags
    {
        public Dictionary<string, int> stats;
        public GuideState guide;
        public Dictionary<string, bool> tips;
        public string starter, arriveAt;
        public int? trips;
        public int? firstWinDay;   // day of the last first-win-of-the-day exp bonus
        // 12-13 (QX-S, save/flow): Persist bell use or replacement even if the owner's roster later changes.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool bellAccounted;
        // 12-13 (QX-A r3): Old v5 saves still get one working lighthouse route. 建议
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool galeRouteSeen;
        // 12-23 (Claude): a new game from the title still has its first flight and first ride on the wind before it (Game/OpeningFlight). Old saves never do.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool opening;
        [JsonExtensionData] public IDictionary<string, JToken> extra;
    }

    public class FarmPlot
    {
        public bool tilled; public string crop; public int days; public bool watered;
        public FarmPlot Clone() => (FarmPlot)MemberwiseClone();
    }
    public class FarmState { public Dictionary<string, FarmPlot> plots = new Dictionary<string, FarmPlot>(); public List<ItemStack> shipping = new List<ItemStack>(); }

    public class GiftWeek { public int week, n; }
    public class TownState
    {
        public Dictionary<string, int> friend = new Dictionary<string, int>(), talkDay = new Dictionary<string, int>(), giftDay = new Dictionary<string, int>();
        public Dictionary<string, string> quests = new Dictionary<string, string>();   // id → active | done
        public Dictionary<string, GiftWeek> giftWeek;
        public Dictionary<string, List<int>> heartGifts;
        // 11-29 (WP-2A): the day each resident's small request was done, Granny's basket today, the fountain wish
        public Dictionary<string, int> errandDay;
        public int basketDay, basketSold, wishDay;
    }

    public class WorldState
    {
        public bool expanded, bridge; public int bridgeGiftDay;
        // 12-05 (WP-3B): absent fields in an old save start the lighthouse at its first repair.
        public int lighthouseStep; public bool lighthouseLit, lighthouseBossDone;
        // Day zero means no photograph. A saved day without pixels resumes the sitting in town after interruption.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public int endingPhotoDay, lastBeamNight;
        // 12-13 (QX-S, save/flow): Keep the ceremony separate from the one-time reward and a still-missing photograph.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool endingPlayed;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public byte[] endingPhotoJpeg;
    }
    public class HouseItem
    {
        public string id; public int x, y, rot; public bool lampOn;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool smallWelcome;
    }
    public class HouseState { public List<HouseItem> items = new List<HouseItem>(); }

    public class IslandChanges
    {
        public List<string> collected = new List<string>(), chests = new List<string>(), pets = new List<string>(), thorns = new List<string>();
    }
    public class Campfire { public string id; public int tx, ty, until; }
    public class LostBag { public double x, y; public List<ItemStack> items = new List<ItemStack>(); }
    public class ExpeditionState
    {
        public int seed; public string biome = "mistwood";
        public IslandChanges changes = new IslandChanges();
        public int? wickDay;
        public List<int> wickTiles; // remaining tile indices on this island for wickDay; absent in old saves
        public int? chartedTrip; // flags.trips includes return visits to the same island; missing in older saves
        public byte[] chartedCells; // one bit per map cell, row-major; Json.NET writes byte[] as base64
        public LostBag lostBag;
        public List<Campfire> fires;
        [JsonExtensionData] public IDictionary<string, JToken> extra;
    }

    public class DexEntry { public bool seen, caught, shiny; }
    public class DailyTask { public string id, stat, text; public int n; public bool done; }
    public class DailyState { public int day; public List<DailyTask> tasks = new List<DailyTask>(); public Dictionary<string, int> @base = new Dictionary<string, int>(); public bool bonus; }

    public class GameState
    {
        public int version;
        public long createdAt, savedAt;
        public int seed, day = 1, clock = 6 * 60, clover = 120;
        // 12-05 (WP-3C): the dock and all expedition shores have separate daily catch limits.
        public int fishingDay, homeCatches, expeditionCatches, fishingAttempts, bottlesOpened;
        public int lastMailDay;
        public List<ItemStack> mailGifts;
        // 12-05 (polish): re-entering a room or reloading a morning must keep its gifts and switches.
        public bool cottageWelcomed;
        public int teaDay, dreamDay, dreamUntil;
        public float dreamSpeed = 1f;
        public ItemStack bedsideGift;
        public PlayerState player = new PlayerState();
        public List<ItemStack> inventory = new List<ItemStack>();
        public List<ItemStack> storage;                                // home storage (pet work, overflow)
        public FarmState farm;
        public TownState town;
        public HomeWildState homeWild;   // 11-29 WP-2B: trees and rocks round the home island (Rules/HomeWild.cs)
        public List<string> toolUps;     // 11-29 WP-2B: copper hoe / can bought at Ali's workbench (Rules/ToolUpgrades.cs)
        public WorldState world;
        public HouseState house;
        public ExpeditionState expedition;
        public List<string> recipes = new List<string>();
        public List<PetInstance> pets = new List<PetInstance>();
        public List<string> party = new List<string>();
        public Dictionary<string, int> crystals;
        public Dictionary<string, DexEntry> dex;
        public DailyState daily;
        public Flags flags = new Flags();
        [JsonExtensionData] public IDictionary<string, JToken> extra;

        public PetInstance Pet(string uid) => pets.Find(p => p.uid == uid);

        static readonly JsonSerializerSettings Json = new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore };
        public string ToJson() => JsonConvert.SerializeObject(this, Formatting.None, Json);
        public static GameState FromJson(string json) => JsonConvert.DeserializeObject<GameState>(json);
        public GameState Clone() => FromJson(ToJson());
        // 12-13 (QX-S, save/flow): Serialization is synchronous. Copy just the top-level timestamp without duplicating the photo.
        internal GameState ForSave(long stamp)
        {
            var copy = (GameState)MemberwiseClone();
            copy.savedAt = stamp;
            return copy;
        }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public int digSpotsDay;
        public List<int> digTiles;
        public List<string> storedWelcomeFurniture;
        public Dictionary<string, FishNote> fishBook;      // 12-25: the kinds of fish met so far (Rules/FishBook.cs)
    }
}
