using System;

namespace ChairliftCo.Core.Snow
{
    /// <summary>How deep snow is made on a trail (Step 10.5).</summary>
    public enum SnowTarget
    {
        Off,
        Maintenance,
        Standard,
        Maximum,
        Custom,
    }

    /// <summary>Who comes first when water, money or snowcats do not suffice for everyone.</summary>
    public enum CarePriority
    {
        High,
        Normal,
        Low,
    }

    /// <summary>How often a trail is groomed (Step 10.7).</summary>
    public enum GroomingPolicy
    {
        Daily,
        EverySecondDay,
        EveryThirdDay,

        /// <summary>When those who ski it would like it better groomed.</summary>
        Automatic,
        Never,
    }

    /// <summary>What the player has decided for the snow of one trail. Plain fields, stored as they are.</summary>
    [Serializable]
    public sealed class TrailCare
    {
        /// <summary>The level of the snow gun at each stretch from the top, 0 for none.</summary>
        public int[] Guns = Array.Empty<int>();

        /// <summary>At first what <see cref="SnowmakingSettings.AtFirst"/> says.</summary>
        public SnowTarget Target = SnowTarget.Off;
        public double CustomCm = 50.0;
        public CarePriority Snowmaking = CarePriority.Normal;
        public GroomingPolicy Grooming = GroomingPolicy.Automatic;
        public CarePriority Groomers = CarePriority.Normal;

        /// <summary>Kept closed by the player, whatever the snow; it opens again only when they say so.</summary>
        public bool Closed;

        /// <summary>The last night a snowcat was here, counted from the first of the game; negative for never.</summary>
        public int GroomedNight = -1000;

        internal TrailCare Copy()
        {
            var copy = (TrailCare)MemberwiseClone();
            copy.Guns = (int[])Guns.Clone();
            return copy;
        }

        /// <summary>Guns stand here and the player has left them off.</summary>
        public bool GunsAreOff => Target == SnowTarget.Off && HasGuns;

        public bool HasGuns
        {
            get
            {
                foreach (int level in Guns) if (level > 0) return true;
                return false;
            }
        }
    }
}
