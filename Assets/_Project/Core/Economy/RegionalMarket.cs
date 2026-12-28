using System;

namespace ChairliftCo.Core.Economy
{
    /// <summary>
    /// How many skiers a map's surroundings have to give (Step 9.4, D99). Demand here is potential demand: how many people want to come.
    /// Whether they get in is up to the parking lots, ticket windows and rental desks. Gameplay defaults, one set for each map; this one
    /// is a hill in southern New Hampshire like Crotched Mountain.
    /// </summary>
    public sealed class RegionalMarket
    {
        /// <summary>
        /// Guests a day, passholders included, who want to come to the resort as the player takes it over: on an ordinary day at the
        /// reference prices and a neutral reputation. An average to grow from, not a promise.
        /// </summary>
        public double StartingDemand { get; set; } = 250.0;

        /// <summary>What an ordinary day gives the best resort there could be here. Demand comes ever closer to it and never reaches it.</summary>
        public double MatureDemand { get; set; } = 1_500.0;

        /// <summary>
        /// How steeply demand grows with what is built (Step 9.6). At 1.6 the inherited resort stands near the steepest part of the curve, so
        /// what is built from there on brings less and less.
        /// </summary>
        public double Growth { get; set; } = 1.6;

        /// <summary>No day brings more than this, whatever the holiday, the snow, the price and the reputation.</summary>
        public int DailyCap { get; set; } = 3_000;

        public void Validate()
        {
            if (!(StartingDemand > 0.0) || !(MatureDemand > StartingDemand) || double.IsInfinity(MatureDemand)) throw new ArgumentException("A market needs 0 < starting demand < mature demand.");
            if (!(Growth >= 1.0 && Growth <= 4.0)) throw new ArgumentException("The growth is in 1–4.");
            if (DailyCap < MatureDemand) throw new ArgumentException("The daily cap must not be below the mature demand.");
        }

        /// <summary>
        /// Guests a day a resort draws that is <paramref name="strength"/> times as attractive as the one the player took over (1 =
        /// <see cref="StartingDemand"/>): a smooth curve that flattens toward <see cref="MatureDemand"/>.
        /// </summary>
        public double DemandAt(double strength)
        {
            if (!(strength > 0.0)) return 0.0;
            double grown = Math.Pow(strength, Growth);
            return MatureDemand * grown / (grown + MatureDemand / StartingDemand - 1.0);
        }

        /// <summary>The share of what the region could give (0–1) that <paramref name="demand"/> is.</summary>
        public double Penetration(double demand) => Math.Clamp(demand / MatureDemand, 0.0, 1.0);
    }
}
