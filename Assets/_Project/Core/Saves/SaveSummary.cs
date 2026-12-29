using System;
using ChairliftCo.Core.Companies;

namespace ChairliftCo.Core.Saves
{
    public enum SaveKind
    {
        /// <summary>Made and named by the player. Never replaced or deleted by itself.</summary>
        Manual,

        /// <summary>One of a company's latest five automatic ones.</summary>
        Automatic,

        /// <summary>Made at the end of a season, and kept.</summary>
        SeasonEnd,
    }

    public enum SaveCondition
    {
        Good,

        /// <summary>Damaged, but the save it replaced is still there and good: <c>ICampaign.Recover</c>.</summary>
        Recoverable,

        /// <summary>Damaged; it cannot be loaded.</summary>
        Damaged,

        /// <summary>Made by a later version of the game, which this one cannot read.</summary>
        Newer,
    }

    /// <summary>
    /// What is known of a saved game without loading it (M12.8). Of a save that is <see cref="SaveCondition.Damaged"/> the texts may be empty and the
    /// figures 0; its <see cref="Id"/>, <see cref="Name"/> and <see cref="SavedAtUtc"/> are always there.
    /// </summary>
    [Serializable]
    public sealed class SaveSummary
    {
        /// <summary>Names the save to every call; null for a game that is not saved.</summary>
        public string Id;

        /// <summary>The player's name for it; automatic ones say what they were made for ("Morning", "End of the day").</summary>
        public string Name = "";

        public SaveKind Kind;
        public SaveCondition Condition;

        /// <summary>One for every company, whatever it is called: groups its saves.</summary>
        public string CompanyId = "";

        public string CompanyName = "";

        /// <summary>The resort the player was at.</summary>
        public string ResortName = "";

        public string WorldName = "";
        public string RegionName = "";
        public GameDifficulty Difficulty;

        /// <summary>Date and time of day in the game.</summary>
        public DateTime GameTime;

        /// <summary>Operating day from 1, and winter from 1.</summary>
        public int Day, Season;

        public int SeasonsCompleted;
        public long CashCents, LoanCents;

        /// <summary>The cash does not matter: a sandbox.</summary>
        public bool UnlimitedCash;

        /// <summary>Of the last operating day with guests, 0–100; NaN when there was none.</summary>
        public double Satisfaction = double.NaN;

        /// <summary>Real time played with this company.</summary>
        public double PlaytimeSeconds;

        public DateTime SavedAtUtc;
        public string GameVersion = "";
        public int SchemaVersion;
        public long SizeBytes;

        /// <summary>There is a picture: <c>ICampaign.PictureOf</c>. That there is none is nothing unusual.</summary>
        public bool HasPicture;
    }
}
