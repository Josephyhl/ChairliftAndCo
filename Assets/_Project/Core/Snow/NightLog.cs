using System.Collections.Generic;

namespace ChairliftCo.Core.Snow
{
    /// <summary>What was done to the snow since the last evening: the figures of "last night" (Steps 10.5–10.8). Plain fields, stored as they are.</summary>
    public sealed class NightLog
    {
        /// <summary>Fresh snow at the base, centimeters.</summary>
        public double SnowfallCm;

        public double WaterCubicMeters;

        /// <summary>What the snowcats that went out cost.</summary>
        public double GroomingCents;

        /// <summary>Hours in which the guns were held back, by <see cref="SnowmakingLimit"/>.</summary>
        public int[] LimitedHours = new int[5];

        /// <summary>Snow made, by trail id.</summary>
        public SortedDictionary<int, SnowBill> Snow = new SortedDictionary<int, SnowBill>();

        /// <summary>Trails a snowcat has finished with.</summary>
        public List<int> Groomed = new List<int>();

        /// <summary>Trails that had enough snow in the evening and no longer have, and the other way round.</summary>
        public List<int> Lost = new List<int>(), Gained = new List<int>();

        public double CubicMeters
        {
            get
            {
                double sum = 0.0;
                foreach (var bill in Snow.Values) sum += bill.CubicMeters;
                return sum;
            }
        }

        public double Cents(SnowmakingSettings s)
        {
            double sum = 0.0;
            foreach (var bill in Snow.Values) sum += bill.Cents(s);
            return sum;
        }

        internal void Made(int trailId, double cubicMeters, double unitCost, double water)
        {
            Snow.TryGetValue(trailId, out var bill);
            bill.Add(cubicMeters, unitCost);
            Snow[trailId] = bill;
            WaterCubicMeters += water;
        }

        internal void Turned(int trailId, bool enoughSnow)
        {
            if (!(enoughSnow ? Lost : Gained).Remove(trailId)) (enoughSnow ? Gained : Lost).Add(trailId);
        }

        internal void Limited(SnowmakingLimit by)
        {
            if (by != SnowmakingLimit.None) LimitedHours[(int)by]++;
        }
    }
}
