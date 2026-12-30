using System.Diagnostics;

namespace ChairliftCo.Core.Simulation
{
    /// <summary>
    /// Where the time of a simulation tick goes (Step 13.1). Counts only in players built by <c>tools/benchmark.sh</c>: everywhere else the
    /// compiler leaves the calls out.
    /// </summary>
    public static class TickLaps
    {
        public static readonly string[] Names = { "mountain", "lifts", "restaurants", "arrivals", "services", "speeds", "places", "neighbours", "headings", "spacing", "moves", "arrived", "needs" };
        static readonly long[] Counted = new long[Names.Length];
        static long _last;

        [Conditional("CHAIRLIFT_BENCHMARK")]
        public static void Start() => _last = Stopwatch.GetTimestamp();

        /// <summary>The time since the last call went into this part.</summary>
        [Conditional("CHAIRLIFT_BENCHMARK")]
        public static void Lap(int part)
        {
            long now = Stopwatch.GetTimestamp();
            Counted[part] += now - _last;
            _last = now;
        }

        [Conditional("CHAIRLIFT_BENCHMARK")]
        public static void Clear() => System.Array.Clear(Counted, 0, Counted.Length);

        public static double Milliseconds(int part) => 1000.0 * Counted[part] / Stopwatch.Frequency;
    }
}
