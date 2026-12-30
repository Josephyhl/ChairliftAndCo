namespace ChairliftCo.Core.Randomness
{
    /// <summary>Stream ids, so terrain, guests and weather never share a random sequence.</summary>
    public static class RandomStreams
    {
        public const ulong Terrain = 1;
        public const ulong Guests = 2;
        public const ulong Weather = 3;

        /// <summary>Cosmetic vegetation shapes (Step 2.3); never feeds simulation results.</summary>
        public const ulong Vegetation = 4;

        /// <summary>Tree positions (Step 2.4). Reproducible bit for bit: trails and clearings will depend on them.</summary>
        public const ulong Forest = 5;

        /// <summary>Cosmetic sky: cloud shapes and placement (Step 2.6); never feeds simulation results.</summary>
        public const ulong Sky = 6;

        /// <summary>Cosmetic guest looks: jacket colors (Step 5.1); never feeds simulation results.</summary>
        public const ulong GuestLooks = 7;

        /// <summary>Each guest's turn pattern on a run (Step 5.4): affects the path length and so arrival times.</summary>
        public const ulong GuestTurns = 8;

        /// <summary>Each guest's own pace within its skill's speed limits (Step 5.5): affects arrival times.</summary>
        public const ulong GuestSpeed = 9;

        /// <summary>Each guest's choice of run and forks on a descent (Step 5.9): affects routes and so arrival times.</summary>
        public const ulong GuestRoutes = 10;

        /// <summary>Each guest's choice of which lift to queue for next (Step 6.5): affects queues and so waits.</summary>
        public const ulong GuestLiftChoices = 11;

        /// <summary>Each guest's starting hunger and energy (Step 6.6): affects when it asks for a meal or a rest.</summary>
        public const ulong GuestNeeds = 12;

        /// <summary>Each guest's arrival time in the operating day (Step 6.8): affects when it comes and so everything after.</summary>
        public const ulong GuestArrivals = 13;

        /// <summary>Cosmetic rock outcrops: shapes and places (art pass 2); never feeds simulation results.</summary>
        public const ulong Rocks = 14;

        /// <summary>Each day's own variation in visitors (Step 8.3): affects how many come.</summary>
        public const ulong Demand = 15;

        /// <summary>The seed of each day's guests (Step 8.3): affects who comes after the first day.</summary>
        public const ulong Days = 16;

        /// <summary>Rounding of each day's pass sales and passholder visits (Step 8.4).</summary>
        public const ulong SeasonPasses = 17;

        /// <summary>How much each guest would pay for a meal (Step 8.5).</summary>
        public const ulong MealPrices = 18;

        /// <summary>How far the forecast is off (Step 9.9); nothing else may draw from it.</summary>
        public const ulong ForecastError = 19;

        /// <summary>When each winter's first great snowfall comes and how much it brings (D117).</summary>
        public const ulong FirstStorm = 20;
    }

    /// <summary>
    /// SplitMix64 pseudo-random generator. Implemented here, not via <see cref="System.Random"/>,
    /// because the framework's algorithm has changed between .NET versions; this one produces the
    /// same sequence on every platform and runtime for a given seed and stream.
    /// </summary>
    public sealed class DeterministicRandom
    {
        ulong _state;

        public DeterministicRandom(ulong seed) => _state = seed;

        /// <summary>Independent stream for <paramref name="streamId"/> derived from a game seed.</summary>
        public static DeterministicRandom ForStream(int seed, ulong streamId) =>
            new DeterministicRandom(Mix(unchecked((ulong)(uint)seed) ^ Mix(streamId + 0x9E3779B97F4A7C15UL)));

        /// <summary>
        /// Independent sequence for one item (a guest id, say) of a stream: the same for that item however many
        /// other items were drawn before it or in which order.
        /// </summary>
        public static DeterministicRandom ForItem(int seed, ulong streamId, ulong item) =>
            new DeterministicRandom(Mix(unchecked((ulong)(uint)seed) ^ Mix(streamId + 0x9E3779B97F4A7C15UL)) ^ Mix(item + 0xD1B54A32D192ED03UL));

        /// <summary>The seed of <paramref name="day"/>'s own guests (Step 8.3): the game's seed on day 1, another each day after.</summary>
        public static int DaySeed(int seed, int day) =>
            day <= 1 ? seed : (int)(ForItem(seed, RandomStreams.Days, (ulong)day).NextULong() >> 33);

        /// <summary>The next 64 bits.</summary>
        public ulong NextULong()
        {
            unchecked
            {
                _state += 0x9E3779B97F4A7C15UL;
                return Mix(_state);
            }
        }

        /// <summary>Uniform double in [0, 1) with 53 random bits.</summary>
        public double NextDouble() => (NextULong() >> 11) * (1.0 / (1UL << 53));

        /// <summary>Uniform double in [min, max).</summary>
        public double Range(double min, double max) => min + (max - min) * NextDouble();

        /// <summary>Uniform integer in [minInclusive, maxExclusive).</summary>
        public int Range(int minInclusive, int maxExclusive) =>
            minInclusive + (int)(NextULong() % (ulong)(maxExclusive - minInclusive));

        /// <summary>SplitMix64 finalizer: a fast, well-mixed 64-bit hash.</summary>
        public static ulong Mix(ulong z)
        {
            unchecked
            {
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
    }
}
