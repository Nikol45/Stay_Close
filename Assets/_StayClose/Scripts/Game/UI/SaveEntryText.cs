// Popis ulozenia je rovnaky v zozname nacitania aj na obrazovke smrti.
using System;
using StayClose.Game.Save;
using StayClose.Game.World;
using UnityEngine;

namespace StayClose.Game.UI
{
    public static class SaveEntryText
    {
        // the index follows display order, with newest manual saves first
        public static string Describe(SaveEntry entry, int index)
        {
            return Name(entry.Kind, index) + "\n" + DayProgression.WeekLabel(entry.Day) + " · " + GameTime(entry.GameHour) + "   |   " + RealTime(entry.SavedAtUtcTicks);
        }

        public static string LoadWarning(SaveEntry entry)
        {
            double minutes = Math.Max(0, (DateTime.UtcNow.Ticks - entry.SavedAtUtcTicks)
                / (double)TimeSpan.TicksPerMinute);
            string age = entry.SavedAtUtcTicks <= 0 ? "Čas uloženia nie je známy."
                : minutes < 1 ? "Uložené pred menej ako minútou."
                : "Uložené pred " + Math.Floor(minutes).ToString("0") + " min.";
            return age + "\nNačítať? Neuložený postup sa stratí.";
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
            if (kind == SaveKind.Morning) return "Checkpoint pri brlohu";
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
            if (ticks <= 0 || ticks > DateTime.MaxValue.Ticks) return "čas uloženia neznámy";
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
