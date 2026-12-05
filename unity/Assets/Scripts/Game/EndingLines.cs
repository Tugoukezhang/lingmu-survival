using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace Lingmu.Game
{
    public sealed class EndingLines
    {
        public sealed class Card { public string title; public string[] lines; }
        public sealed class Chapter { public string title, teaser; }
        public string[] celebration, guardian, night_beam;
        public Dictionary<string, string[]> residents;
        public Card photo_card;
        public Chapter chapter_end;

        static EndingLines text;
        public static EndingLines Text
        {
            get
            {
                if (text != null) return text;
                var asset = Resources.Load<TextAsset>("Data/ending_lines");
                if (!asset) throw new InvalidOperationException("Missing Resources/Data/ending_lines.json");
                return text = JsonConvert.DeserializeObject<EndingLines>(asset.text);
            }
        }
        // Stable for this photograph, even after reopening the save on another day.
        public static string Pick(string[] lines, int day) => lines[(Math.Max(day, 1) - 1) % lines.Length];
    }
}
