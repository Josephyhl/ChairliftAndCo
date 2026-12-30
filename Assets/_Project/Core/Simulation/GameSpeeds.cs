using System;
using System.Collections.Generic;
using System.Globalization;

namespace ChairliftCo.Core.Simulation
{
    /// <summary>
    /// The speeds the player can choose (Step 9.2, D96): real time to watch the skiing, and three faster ones to run the business; at the last a
    /// day from opening to closing takes a minute (D120).
    /// Speed never changes a result, only how soon it comes: the clock runs the same ticks.
    /// </summary>
    public static class GameSpeeds
    {
        public static IReadOnlyList<double> All { get; } = new[] { 1.0, 10.0, 30.0, 420.0 };

        /// <summary>The speed a new game starts with.</summary>
        public const int Start = 1;

        public static string Name(int index) => index switch
        {
            0 => "Real time",
            1 => "Easy pace",
            2 => "Fast",
            _ => "Very fast",
        };

        /// <summary>The choice nearest to a clock's speed.</summary>
        public static int IndexOf(double speed)
        {
            int best = 0;
            for (int i = 1; i < All.Count; i++)
                if (Math.Abs(Math.Log(All[i] / Math.Max(1e-6, speed))) < Math.Abs(Math.Log(All[best] / Math.Max(1e-6, speed))))
                    best = i;
            return best;
        }

        /// <summary>"10× · a day of skiing takes about 42 min".</summary>
        public static string Describe(int index, double daySeconds)
        {
            double minutes = daySeconds / All[index] / 60.0;
            string length = minutes < 90.0
                ? minutes.ToString("0", CultureInfo.InvariantCulture) + " min"
                : (minutes / 60.0).ToString("0.#", CultureInfo.InvariantCulture) + " hours";
            return All[index].ToString("0", CultureInfo.InvariantCulture) + "× · a day of skiing takes about " + length;
        }
    }
}
