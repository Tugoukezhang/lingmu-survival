using System;
using Lingmu.Core;

namespace Lingmu.Rules
{
    public static class Cottage
    {
        // 12-05 (polish): fixed alternatives keep Granny's furniture near its landmark in an older room.
        static readonly (string id, (int x, int y)[] spots)[] WelcomePieces = {
            ("item_furn_rug", new[] { (5, 3), (4, 3), (6, 3) }),
            ("item_furn_lamp", new[] { (2, 0), (2, 1), (2, 2), (3, 1) }),
            ("item_furn_plant", new[] { (10, 0), (9, 0), (10, 1), (0, 4) })
        };

        public static bool Welcome(GameState s)
        {
            if (s.cottageWelcomed) return false;
            s.cottageWelcomed = true;
            var items = House.Of(s).items;
            if (items.Exists(it => it.id is "item_furn_rug" or "item_furn_lamp" or "item_furn_plant")) return false;
            int before = items.Count;
            foreach (var (id, spots) in WelcomePieces)
            {
                // 12-05 (polish): Place spends one item. Granny supplies that one even if the bag is full.
                Inventory.AddItem(s.inventory, id, 1, int.MaxValue);
                bool placed = false;
                foreach (var (x, y) in spots)
                    if (House.Place(s, id, x, y).ok) { placed = true; break; }
                if (!placed) Inventory.RemoveItem(s.inventory, id, 1);
            }
            return items.Count > before;
        }

        public static bool DrinkTea(GameState s)
        {
            if (s.teaDay == s.day) return false;
            s.teaDay = s.day;
            s.player.hunger = Math.Min(s.player.hungerMax, s.player.hunger + 3);
            return true;
        }

        public static float DreamMultiplier(GameState s)
        {
            if (s.dreamDay == s.day && s.clock < s.dreamUntil) return s.dreamSpeed;
            if (s.dreamDay != s.day) s.bedsideGift = null;
            s.dreamUntil = 0; s.dreamSpeed = 1f;
            return 1f;
        }

        internal static ItemStack MorningGift(GameState s)
        {
            if (s.inventory.Count >= Crafting.BagSlots(s)) return null;
            var rng = new Mulberry32((long)s.seed * 31 + (long)s.day * 1000003 + 1205);
            var crops = GameData.CropIds;
            return rng.Next() < .5 ? new ItemStack("item_berry", 3) :
                new ItemStack(GameData.Crops[crops[(int)(rng.Next() * crops.Count)]].seed, 1);
        }

        public static ItemStack TakeGift(GameState s)
        {
            var gift = s.bedsideGift; s.bedsideGift = null;
            if (s.dreamDay != s.day || gift == null) return null;
            int slots = Crafting.BagSlots(s);
            return s.inventory.Count < slots && Inventory.AddItem(s.inventory, gift.id, gift.count, slots) ? gift : null;
        }
    }
}
