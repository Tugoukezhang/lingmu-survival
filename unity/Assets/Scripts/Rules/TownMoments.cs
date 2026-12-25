// 2026-12-23 (Claude): the residents greeted by the hour and the weather only; nothing a player did was ever noticed. Now the first words of a visit
// are about it: a pet that has grown, a harvest, a repaired bridge, an empty stomach. Each is said once for each time it happens, two a day at most.
// At two and at four hearts a resident tells a short memory; the three stories fit together.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Lingmu.Rules
{
    public static class TownMoments
    {
        static JObject data;
        static JObject D => data ??= Resources.Load<TextAsset>("Data/town_moments") is { } t && t ? JObject.Parse(t.text) : new JObject();
        public const int ADay = 2;

        static int Mark(GameState s, string npc, string key) => Guide.Stat(s, $"said.{key}.{npc}");
        static void Mark(GameState s, string npc, string key, int value) => Guide.Stats(s)[$"said.{key}.{npc}"] = value;

        // What there is to talk about, the most pressing first: key, the value to remember, whether it is due.
        static IEnumerable<(string key, int mark, bool due)> Topics(GameState s, string npc)
        {
            var w = s.world ?? new WorldState(); bool dark = !w.lighthouseBossDone; int day = s.day, caught = s.homeCatches + s.expeditionCatches;
            int Said(string key) => Mark(s, npc, key);
            yield return ("hurt", day, s.player.hp * 10 < s.player.hpMax * 4 && Said("hurt") != day);
            yield return ("hungry", day, s.player.hunger * 10 < s.player.hungerMax * 3 && Said("hungry") != day);
            yield return ("lampready", 1, w.lighthouseLit && dark && Said("lampready") == 0);
            yield return ("bridge", 1, w.bridge && dark && !w.lighthouseLit && Said("bridge") == 0);
            yield return ("evolved", Guide.Stat(s, "evolve"), Guide.Stat(s, "evolve") > Said("evolved") && Grown(s) != null);
            yield return ("newpet", s.pets.Count, s.pets.Count > Math.Max(1, Said("newpet")));
            yield return ("away", day, Mark(s, npc, "met") > 0 && day - Mark(s, npc, "met") >= 4);
            yield return ("towerwork", w.lighthouseStep, !w.lighthouseLit && w.lighthouseStep > Said("towerwork"));
            yield return ("nightwick", 1, !w.lighthouseLit && Said("nightwick") == 0 && Inventory.CountOf(s.inventory, "item_foxwick") > 0);
            yield return ("expanded", 1, w.expanded && Said("expanded") == 0);
            yield return ("furnished", 1, Guide.Stat(s, "decorate") > 0 && Said("furnished") == 0);
            yield return ("harvest", Guide.Stat(s, "harvest"), Guide.Stat(s, "harvest") >= Said("harvest") + 6);
            yield return ("newfish", FishBook.Count(s), FishBook.Count(s) >= Said("newfish") + 2);
            yield return ("bigfish", day, s.fishingDay == day && caught >= 6 && (Said("bigfish") == 0 || day - Said("bigfish") >= 4));
            yield return ("rainfield", day, Weather.Of(s, day) == "rain" && Farm.Of(s).plots.Values.Any(p => p.crop != null) && (Said("rainfield") == 0 || day - Said("rainfield") >= 3));
        }
        static PetInstance Grown(GameState s) => s.pets.LastOrDefault(p => p.evolved);

        // The line for this visit, or null for the ordinary greeting. Saying it is what counts it.
        public static string Say(GameState s, string npc)
        {
            string line = null; int day = s.day;
            if (Mark(s, npc, "day") != day) { Mark(s, npc, "day", day); Mark(s, npc, "today", 0); }
            if (Mark(s, npc, "today") < ADay)
                foreach (var (key, mark, due) in Topics(s, npc))
                {
                    if (!due || !(D["moments"]?[key]?[npc] is JArray lines) || lines.Count == 0) continue;
                    var pet = key == "evolved" ? Grown(s) : s.pets.LastOrDefault();
                    line = ((string)lines[(day + npc.Length) % lines.Count]).Replace("{pet}", pet == null ? "小伙伴" : PetMath.DisplayName(pet))
                        .Replace("{fish}", key == "newfish" ? FishBook.All.Where(k => FishBook.Note(s, k.id) != null).OrderBy(k => FishBook.Note(s, k.id).day).Last().name : "");
                    Mark(s, npc, key, mark); Mark(s, npc, "today", Mark(s, npc, "today") + 1);
                    break;
                }
            Mark(s, npc, "met", day);
            return line;
        }

        // A memory that is due at this many hearts, once; null when there is none.
        public static string[] Memory(GameState s, string npc)
        {
            int hearts = Town.Hearts(Town.FriendOf(s, npc)), told = Mark(s, npc, "memory");
            foreach (int step in new[] { 2, 4 })
            {
                if (hearts < step || told >= step || !(D["hearts"]?[npc]?[step.ToString()] is JArray lines)) continue;
                Mark(s, npc, "memory", step); return lines.Select(l => (string)l).ToArray();
            }
            return null;
        }
    }
}
