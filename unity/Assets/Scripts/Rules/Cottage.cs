using System;
using System.Collections.Generic;
using Lingmu.Core;

namespace Lingmu.Rules
{
    public static class Cottage
    {
        // 12-05 (polish): fixed alternatives keep Granny's furniture near its landmark in an older room.
        static readonly (string id, int rot, (int x, int y)[] spots)[] WelcomePieces = {
            ("item_furn_rug",   0, new[] { (3, 0), (3, 1), (9, 1) }),
            ("item_furn_lamp",  0, new[] { (2, 0), (2, 1), (2, 2) }),
            ("item_furn_plant", 0, new[] { (10, 0), (9, 0), (10, 1), (0, 4) }),
            ("item_furn_table", 0, new[] { (3, 0), (3, 1) }),
            ("item_furn_chair", 0, new[] { (4, 1), (3, 1), (4, 2) }),
            ("item_furn_shelf", 1, new[] { (11, 3), (11, 4), (11, 1) })
        };

        public static bool Welcome(GameState s)
        {
            if (s.cottageWelcomed) return false;
            s.cottageWelcomed = true;
            var items = House.Of(s).items;
            // An older room that already has Granny's rug, lamp or plant keeps its own look. Otherwise each piece comes
            // unless the room already has one of its kind.
            if (items.Exists(it => it.id is "item_furn_rug" or "item_furn_lamp" or "item_furn_plant")) return false;
            int before = items.Count;
            foreach (var (id, rot, spots) in WelcomePieces)
            {
                if (items.Exists(it => it.id == id)) continue;
                // 12-05 (polish): Place spends one item. Granny supplies that one even if the bag is full.
                Inventory.AddItem(s.inventory, id, 1, int.MaxValue);
                bool placed = false;
                foreach (var (x, y) in spots)
                {
                    // 12-13 (QX-S, save/flow): The automatic welcome layout cannot complete the player's decorating goal.
                    var result = House.Place(s, id, x, y, rot, welcome: true);
                    if (!result.ok) continue;
                    // 12-05 (P11): Granny's spare table, stool and shelf dress the room but add no comfort, so the
                    // welcome set stays at 温馨 (9) and a pet bed lifts it to 舒适 (13) as before.
                    items[result.index].smallWelcome = id is "item_furn_table" or "item_furn_chair" or "item_furn_shelf";
                    placed = true; break;
                }
                if (!placed) Inventory.RemoveItem(s.inventory, id, 1);
            }
            return items.Count > before;
        }

        // The inventory stacks by item ID. Remember the two small models while they are in storage.
        public static Res PickUp(GameState s, int index)
        {
            var items = House.Of(s).items;
            var item = index >= 0 && index < items.Count ? items[index] : null;
            var result = House.PickUp(s, index);
            if (result.ok && item.smallWelcome)
                (s.storedWelcomeFurniture ??= new List<string>()).Add(item.id);
            return result;
        }

        public static House.PlaceResult Place(GameState s, string id, int x, int y, Func<(int x, int y), bool> underfoot = null)
        {
            var result = House.Place(s, id, x, y, underfoot: underfoot);
            if (result.ok && s.storedWelcomeFurniture?.Remove(id) == true)
                House.Of(s).items[result.index].smallWelcome = true;
            return result;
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
