// Popis ulozenia je rovnaky v zozname nacitania aj na obrazovke smrti.
using System;
using StayClose.Game.Save;
using UnityEngine;

namespace StayClose.Game.UI
{
    public static class SaveEntryText
    {
        // the index follows display order, with newest manual saves first
        public static string Describe(SaveEntry entry, int index)
        {
            return Name(entry.Kind, index) + "\nDeň " + entry.Day + " · " + GameTime(entry.GameHour) + "   |   " + RealTime(entry.SavedAtUtcTicks);
        }

        public static string GameTime(float hour)
        {
            int minutes = Mathf.FloorToInt(Mathf.Repeat(hour, 24f) * 60);
            return (minutes / 60).ToString("00") + ":" + (minutes % 60).ToString("00");
        }

        private static string Name(SaveKind kind, int index)
        {
            if (kind == SaveKind.RavineEntrance) return "Roklina - vstup na kmeň";
            if (kind == SaveKind.RavineMidpoint) return "Roklina - stred kmeňa";
            if (kind == SaveKind.RavineTakeoff) return "Roklina - odraz";
            if (kind == SaveKind.Morning) return "Začiatok posledného dňa";
            if (kind == SaveKind.Recovery) return "Stav pred posledným načítaním";
            return index switch
            {
                0 => "Posledné uloženie",
                1 => "Predchádzajúce uloženie",
                _ => "Staršie uloženie"
            };
        }

        private static string RealTime(long ticks)
        {
            var time = new DateTime(ticks, DateTimeKind.Utc).ToLocalTime();
            DateTime today = DateTime.Today;
            string day;
            if (time.Date == today) day = "dnes";
            else if (time.Date == today.AddDays(-1)) day = "včera";
            else day = time.ToString("d. M.");
            return day + " " + time.ToString("HH:mm");
        }
    }
}
