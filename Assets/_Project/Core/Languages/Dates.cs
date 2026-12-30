using System;
using System.Globalization;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Languages
{
    /// <summary>Dates as they are written in the player's language.</summary>
    public static class Dates
    {
        /// <summary>The signs a Chinese date is written with.</summary>
        internal const string Signs = "年月日周一二三四五六";

        /// <summary>What stands between the day and the day of the week in one: closed up in the middle of a sentence.</summary>
        internal const string Gap = "日 周";

        /// <summary>"Nov 28", "11月28日".</summary>
        public static string Day(DateTime date) => IsChinese ? Written(date, "M月d日") : Written(date, "MMM d");

        /// <summary>"Nov 28, 2026", "2026年11月28日".</summary>
        public static string DayAndYear(DateTime date) => IsChinese ? Written(date, "yyyy年M月d日") : Written(date, "MMM d, yyyy");

        /// <summary>"November 28", "11月28日".</summary>
        public static string LongDay(DateTime date) => IsChinese ? Written(date, "M月d日") : Written(date, "MMMM d");

        /// <summary>"November 28, 2026", "2026年11月28日".</summary>
        public static string LongDayAndYear(DateTime date) => IsChinese ? Written(date, "yyyy年M月d日") : Written(date, "MMMM d, yyyy");

        /// <summary>"November", "11月".</summary>
        public static string Month(DateTime date) => IsChinese ? Written(date, "M月") : Written(date, "MMMM");

        /// <summary>"November 2026", "2026年11月".</summary>
        public static string MonthAndYear(DateTime date) => IsChinese ? Written(date, "yyyy年M月") : Written(date, "MMMM yyyy");

        /// <summary>"Sat", "周六".</summary>
        public static string Weekday(DateTime date) => Weekday(date.DayOfWeek);

        public static string Weekday(DayOfWeek day) => IsChinese ? "周" + "日一二三四五六"[(int)day] : day.ToString().Substring(0, 3);

        /// <summary>"Saturday", "周六".</summary>
        public static string LongWeekday(DateTime date) => IsChinese ? Weekday(date) : Written(date, "dddd");

        /// <summary>"Sat, Nov 28", "11月28日 周六"; with the year "Sat, Nov 28, 2026", "2026年11月28日 周六".</summary>
        public static string WeekdayAndDay(DateTime date, bool year = false) =>
            IsChinese ? (year ? DayAndYear(date) : Day(date)) + " " + Weekday(date) : Written(date, year ? "ddd, MMM d, yyyy" : "ddd, MMM d");

        static string Written(DateTime date, string format) => date.ToString(format, CultureInfo.InvariantCulture);
    }
}
