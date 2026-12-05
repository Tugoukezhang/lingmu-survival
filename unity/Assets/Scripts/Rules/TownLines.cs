// 12-04: what the residents, Granny's basket and the fountain say (Resources/Data/town_lines.json; Antigravity wrote the
// lines, reviewed). A line is picked by the day, so it changes every morning but stays the same within a day, and each
// item has its own measure word (3 条鱼, not 3 个鱼).
using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Lingmu.Rules
{
    public static class TownLines
    {
        static JObject data;
        static JObject D
        {
            get
            {
                if (data != null) return data;
                var ta = Resources.Load<TextAsset>("Data/town_lines");
                return data = ta ? JObject.Parse(ta.text) : new JObject();
            }
        }

        public static string Unit(string itemId) => (string)D["units"]?[itemId] ?? "个";

        // 12-05 (polish): the porch, the plaza and the greeting should agree about when evening starts.
        public static string Period(int clock) => GameTime.PhaseAt(clock) switch
        {
            "night" => "night", "dusk" => "evening",
            _ => (clock % GameTime.Bedtime + GameTime.Bedtime) % GameTime.Bedtime < 12 * 60 ? "morning" : "day"
        };

        public static string Greeting(GameState s, string npc)
        {
            string period = Weather.Of(s, s.day) == "rain" ? "rain" : Period(s.clock);
            if (period == "night") period = "evening";
            string fallback = period switch { "morning" => "早呀！", "evening" => "晚上好呀！", "rain" => "雨天路滑，小心走！", _ => "你好呀！" };
            return Pick(s, $"greetings.{npc}.{period}", fallback);
        }

        // one of the lines under path (e.g. "errands.ali.ask"), or the fallback when the table has none
        public static string Pick(GameState s, string path, string fallback, int salt = 0)
        {
            JToken t = D;
            foreach (var part in path.Split('.')) t = t?[part];
            if (!(t is JArray arr) || arr.Count == 0) return fallback;
            int i = (int)(((long)s.day * 7 + salt) % arr.Count);
            return (string)arr[Math.Max(0, i)] ?? fallback;
        }

        public static string Fill(string line, string itemId = null, int n = 0, int clover = 0) =>
            line.Replace("{item}", itemId != null ? GameData.Item(itemId)?.name ?? itemId : "")
                .Replace("{unit}", itemId != null ? Unit(itemId) : "").Replace("{n}", n.ToString()).Replace("{clover}", clover.ToString());
    }
}
