// Popis ulozenia je rovnaky v zozname nacitania aj na obrazovke smrti.
using System;
using StayClose.Game.Save;
using StayClose.Game.World;
using UnityEngine;

namespace StayClose.Game.UI
{
    public static class SaveEntryText
    {
        public static string Describe(SaveEntry entry)
        {
            return Name(entry.Kind) + "\n" + WeekProgression.WeekLabel(entry.Week) + " · " + GameTime(entry.GameHour) + "   |   " + RealTime(entry.SavedAtUtcTicks);
        }

        // the death screen names the checkpoint and when it was made in the real world
        public static string DescribeWithDate(SaveEntry entry)
        {
            string saved = entry.SavedAtUtcTicks <= 0 || entry.SavedAtUtcTicks > DateTime.MaxValue.Ticks ? "čas uloženia neznámy"
                : "Uložené " + new DateTime(entry.SavedAtUtcTicks, DateTimeKind.Utc).ToLocalTime().ToString("d. M. yyyy 'o' HH:mm");
            return Name(entry.Kind) + ", " + WeekProgression.WeekLabel(entry.Week) + ", " + GameTime(entry.GameHour) + "\n" + saved;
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
            // in steps of half an hour, for example "6.00" or "6.30"
            int halfHours = Mathf.FloorToInt(Mathf.Repeat(hour, 24f) * 2f);
            return halfHours / 2 + (halfHours % 2 == 0 ? ".00" : ".30");
        }

        private static string Name(SaveKind kind)
        {
            if (kind == SaveKind.RavineEntrance) return "Roklina - vstup na kmeň";
            if (kind == SaveKind.RavineMidpoint) return "Roklina - stred kmeňa";
            if (kind == SaveKind.RavineTakeoff) return "Roklina - odraz";
            if (kind == SaveKind.Morning) return "Ráno v brlohu";
            if (kind == SaveKind.HunterCabin) return "Pri chatke poľovníka";
            if (kind == SaveKind.LootTheft) return "Začiatok krádeže úlovku";
            if (kind == SaveKind.LootFirstPortion) return "Koniec krádeže 1. porcie úlovku";
            if (kind == SaveKind.LootStolen) return "Po ukradnutí celého úlovku";
            if (kind == SaveKind.Recovery) return "Stav pred posledným načítaním";
            return "Uloženie";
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
