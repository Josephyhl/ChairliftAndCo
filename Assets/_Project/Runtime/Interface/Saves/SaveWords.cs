using System;
using System.Collections.Generic;
using System.Text;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Languages;
using ChairliftCo.Core.Saves;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>What a save is called and how its figures read, the same in every menu.</summary>
    public static class SaveWords
    {
        public static string Kind(SaveKind kind) => kind == SaveKind.Manual ? T("Saved by you") : kind == SaveKind.Automatic ? T("Automatic|a save") : T("Season end|a save");
        public static string IconOf(SaveKind kind) => kind == SaveKind.Manual ? "pencil" : kind == SaveKind.Automatic ? "clock" : "trophy";
        public static Tone ToneOf(SaveKind kind) => kind == SaveKind.Manual ? Palette.Blue : kind == SaveKind.Automatic ? Palette.Slate : Palette.Gold;

        /// <summary>One or two words for what is wrong with it, or null.</summary>
        public static string Mark(SaveCondition condition) =>
            condition == SaveCondition.Recoverable ? T("Backup found") : condition == SaveCondition.Damaged ? T("Damaged") : condition == SaveCondition.Newer ? T("Newer version") : null;

        /// <summary>What is wrong with it and what can be done, or null.</summary>
        public static string Trouble(SaveSummary save) => save.Condition switch
        {
            SaveCondition.Recoverable => T("This save is damaged, but the one it replaced is still there. You can bring that one back."),
            SaveCondition.Damaged => T("This save is damaged and cannot be loaded. Your other saves are not affected."),
            SaveCondition.Newer => T("This save was made with version {0}. Update the game to load it.", save.GameVersion),
            _ => null,
        };

        /// <summary>What it is called: as the player named it. The names the game gives are in the save in English and are said in the player's language.</summary>
        public static string NameOf(SaveSummary save) =>
            save.Kind != SaveKind.Manual || save.Name == SaveStore.UnreadableName || save.Name == SaveStore.ImportedName ? Retell(save.Name) : save.Name;

        /// <summary>Every name that players gave to these saves and to what is in them, for the font (<see cref="UiFonts.Learn"/>).</summary>
        public static string Names(IEnumerable<SaveSummary> saves)
        {
            var names = new StringBuilder();
            foreach (var save in saves) names.Append(save.Name).Append(save.CompanyName).Append(save.ResortName);
            return names.ToString();
        }

        public static string Company(SaveSummary save) => string.IsNullOrWhiteSpace(save.CompanyName) ? T("Unknown company") : save.CompanyName;
        public static string GameDate(SaveSummary save) => save.GameTime.Year < NewCompany.FirstYear ? "" : Dates.DayAndYear(save.GameTime);
        public static string GameTime(SaveSummary save) => T("{0}, {1}|a date, a time", GameDate(save), Kit.TimeOfDay(save.GameTime.TimeOfDay.TotalHours));
        public static string Cash(SaveSummary save) => save.UnlimitedCash ? T("no limit") : Kit.Dollars(save.CashCents);
        public static string Loans(SaveSummary save) => save.LoanCents == 0 ? T("none") : Kit.Dollars(save.LoanCents);
        public static string Mood(SaveSummary save) => double.IsNaN(save.Satisfaction) ? T("none yet") : T("{0} of 100", Kit.Number(save.Satisfaction));

        /// <summary>"5 h 57 min" of real time.</summary>
        public static string Played(double seconds)
        {
            int minutes = (int)Math.Max(0.0, seconds / 60.0);
            return minutes < 60 ? T("{0} min", minutes) : T("{0} h {1} min", minutes / 60, minutes % 60);
        }

        /// <summary>When it was saved, as people say it.</summary>
        public static string Ago(DateTime utc, DateTime nowUtc)
        {
            double minutes = (nowUtc - utc).TotalMinutes;
            if (minutes < -5.0) return When(utc); // the computer's clock was changed
            if (minutes < 1.0) return T("just now");
            if (minutes < 60.0) return T("{0} ago", Kit.Count((int)minutes, "minute"));
            var day = utc.ToLocalTime().Date;
            var today = nowUtc.ToLocalTime().Date;
            if (day == today || minutes < 6.0 * 60.0) return T("{0} ago", Kit.Count((int)(minutes / 60.0), "hour"));
            if (day == today.AddDays(-1)) return T("yesterday");
            return day > today.AddDays(-7) ? T("{0} ago", Kit.Count((today - day).Days, "day")) : Dates.DayAndYear(utc.ToLocalTime());
        }

        /// <summary>When the running game was last saved.</summary>
        public static string Last(SaveSummary save) => save == null ? T("Not saved yet") : T("Last saved {0}", Ago(save.SavedAtUtc, DateTime.UtcNow));

        /// <summary>Date and time on the player's own clock.</summary>
        public static string When(DateTime utc)
        {
            var at = utc.ToLocalTime();
            return T("{0}, {1}|a date, a time", Dates.DayAndYear(at), Kit.TimeOfDay(at.TimeOfDay.TotalHours));
        }

        public static string Doing(SaveTaskKind kind) => kind switch
        {
            SaveTaskKind.Save => T("Saving…"),
            SaveTaskKind.Load => T("Loading…"),
            SaveTaskKind.Rename => T("Renaming…"),
            SaveTaskKind.Delete => T("Deleting…"),
            SaveTaskKind.Export => T("Exporting…"),
            SaveTaskKind.Import => T("Importing…"),
            _ => T("Bringing the backup back…"),
        };

        /// <summary>What is said when it is over: the good news, or the message of what went wrong.</summary>
        public static string Done(SaveTask task)
        {
            string name = task.Save == null ? null : NameOf(task.Save);
            if (!task.Succeeded) return T("{0}: {1}", Failed(task.Kind), task.Message);
            return task.Kind switch
            {
                SaveTaskKind.Save => T("Game saved: {0}", name),
                SaveTaskKind.Rename => T("The save is called {0} now.", name),
                SaveTaskKind.Delete => T("The save was deleted."),
                SaveTaskKind.Export => T("Export complete: {0}", System.IO.Path.GetFileName(task.Path)),
                SaveTaskKind.Import => T("Import complete: {0}", name),
                SaveTaskKind.Recover => T("Backup recovered: {0}", name),
                _ => "",
            };
        }

        static string Failed(SaveTaskKind kind) => kind switch
        {
            SaveTaskKind.Save => T("Save failed"),
            SaveTaskKind.Load => T("Loading failed"),
            SaveTaskKind.Rename => T("Not renamed"),
            SaveTaskKind.Delete => T("Not deleted"),
            SaveTaskKind.Export => T("Export failed"),
            SaveTaskKind.Import => T("Import failed"),
            _ => T("Not recovered"),
        };
    }
}
