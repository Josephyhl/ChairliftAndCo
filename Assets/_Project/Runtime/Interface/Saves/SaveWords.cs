using System;
using System.Globalization;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Saves;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>What a save is called and how its figures read, the same in every menu.</summary>
    public static class SaveWords
    {
        public static string Kind(SaveKind kind) => kind == SaveKind.Manual ? "Saved by you" : kind == SaveKind.Automatic ? "Automatic" : "Season end";
        public static string IconOf(SaveKind kind) => kind == SaveKind.Manual ? "pencil" : kind == SaveKind.Automatic ? "clock" : "trophy";
        public static Tone ToneOf(SaveKind kind) => kind == SaveKind.Manual ? Palette.Blue : kind == SaveKind.Automatic ? Palette.Slate : Palette.Gold;

        /// <summary>One or two words for what is wrong with it, or null.</summary>
        public static string Mark(SaveCondition condition) =>
            condition == SaveCondition.Recoverable ? "Backup found" : condition == SaveCondition.Damaged ? "Damaged" : condition == SaveCondition.Newer ? "Newer version" : null;

        /// <summary>What is wrong with it and what can be done, or null.</summary>
        public static string Trouble(SaveSummary save) => save.Condition switch
        {
            SaveCondition.Recoverable => "This save is damaged, but the one it replaced is still there. You can bring that one back.",
            SaveCondition.Damaged => "This save is damaged and cannot be loaded. Your other saves are not affected.",
            SaveCondition.Newer => "This save was made with version " + save.GameVersion + ". Update the game to load it.",
            _ => null,
        };

        public static string Company(SaveSummary save) => string.IsNullOrWhiteSpace(save.CompanyName) ? "Unknown company" : save.CompanyName;
        public static string GameDate(SaveSummary save) => save.GameTime.Year < NewCompany.FirstYear ? "" : save.GameTime.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
        public static string GameTime(SaveSummary save) => GameDate(save) + ", " + Kit.TimeOfDay(save.GameTime.TimeOfDay.TotalHours);
        public static string Cash(SaveSummary save) => save.UnlimitedCash ? "no limit" : Kit.Dollars(save.CashCents);
        public static string Loans(SaveSummary save) => save.LoanCents == 0 ? "none" : Kit.Dollars(save.LoanCents);
        public static string Mood(SaveSummary save) => double.IsNaN(save.Satisfaction) ? "none yet" : Kit.Number(save.Satisfaction) + " of 100";

        /// <summary>"5 h 57 min" of real time.</summary>
        public static string Played(double seconds)
        {
            int minutes = (int)Math.Max(0.0, seconds / 60.0);
            return minutes < 60 ? minutes + " min" : minutes / 60 + " h " + minutes % 60 + " min";
        }

        /// <summary>When it was saved, as people say it.</summary>
        public static string Ago(DateTime utc, DateTime nowUtc)
        {
            double minutes = (nowUtc - utc).TotalMinutes;
            if (minutes < -5.0) return When(utc); // the computer's clock was changed
            if (minutes < 1.0) return "just now";
            if (minutes < 60.0) return Kit.Count((int)minutes, "minute") + " ago";
            var day = utc.ToLocalTime().Date;
            var today = nowUtc.ToLocalTime().Date;
            if (day == today || minutes < 6.0 * 60.0) return Kit.Count((int)(minutes / 60.0), "hour") + " ago";
            if (day == today.AddDays(-1)) return "yesterday";
            return day > today.AddDays(-7) ? Kit.Count((today - day).Days, "day") + " ago" : utc.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
        }

        /// <summary>When the running game was last saved.</summary>
        public static string Last(SaveSummary save) => save == null ? "Not saved yet" : "Last saved " + Ago(save.SavedAtUtc, DateTime.UtcNow);

        /// <summary>Date and time on the player's own clock.</summary>
        public static string When(DateTime utc)
        {
            var at = utc.ToLocalTime();
            return at.ToString("MMM d, yyyy", CultureInfo.InvariantCulture) + ", " + Kit.TimeOfDay(at.TimeOfDay.TotalHours);
        }

        public static string Doing(SaveTaskKind kind) => kind switch
        {
            SaveTaskKind.Save => "Saving…",
            SaveTaskKind.Load => "Loading…",
            SaveTaskKind.Rename => "Renaming…",
            SaveTaskKind.Delete => "Deleting…",
            SaveTaskKind.Export => "Exporting…",
            SaveTaskKind.Import => "Importing…",
            _ => "Bringing the backup back…",
        };

        /// <summary>What is said when it is over: the good news, or the message of what went wrong.</summary>
        public static string Done(SaveTask task)
        {
            string name = task.Save?.Name;
            if (!task.Succeeded) return Failed(task.Kind) + ": " + task.Message;
            return task.Kind switch
            {
                SaveTaskKind.Save => "Game saved: " + name,
                SaveTaskKind.Rename => "The save is called " + name + " now.",
                SaveTaskKind.Delete => "The save was deleted.",
                SaveTaskKind.Export => "Export complete: " + System.IO.Path.GetFileName(task.Path),
                SaveTaskKind.Import => "Import complete: " + name,
                SaveTaskKind.Recover => "Backup recovered: " + name,
                _ => "",
            };
        }

        static string Failed(SaveTaskKind kind) => kind switch
        {
            SaveTaskKind.Save => "Save failed",
            SaveTaskKind.Load => "Loading failed",
            SaveTaskKind.Rename => "Not renamed",
            SaveTaskKind.Delete => "Not deleted",
            SaveTaskKind.Export => "Export failed",
            SaveTaskKind.Import => "Import failed",
            _ => "Not recovered",
        };
    }
}
