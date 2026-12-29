namespace ChairliftCo.Core.Companies
{
    /// <summary>What the player chooses for a new company (M12.9). It changes nothing until <c>ICampaign.StartNew</c> takes it.</summary>
    public sealed class NewCompany
    {
        public const int LongestName = 40;
        public const int DefaultYear = 2026, FirstYear = 1950, LastYear = 2100;

        public string CompanyName { get; set; } = "Chairlift & Co.";
        public string ResortName { get; set; } = "";
        public string RegionId { get; set; } = WorldRegion.NewEnglandId;
        public GameDifficulty Difficulty { get; set; } = GameDifficulty.Normal;

        /// <summary>The year of the first November 1.</summary>
        public int Year { get; set; } = DefaultYear;

        /// <summary>Only for <see cref="GameDifficulty.Sandbox"/>.</summary>
        public SandboxOptions Sandbox { get; set; } = SandboxOptions.Default;

        /// <summary>Decides weather and guests: the same seed and the same decisions give the same winters. Null: a new one.</summary>
        public int? Seed { get; set; }

        /// <summary>Why a company cannot be started like this, as a sentence for the player; null when it can.</summary>
        public string Problem() =>
            ProblemWithName(CompanyName, "company") ?? ProblemWithName(ResortName, "resort")
            ?? (WorldRegion.Find(RegionId) == null ? "Choose a region." : null)
            ?? (Year < FirstYear || Year > LastYear ? "The first year is between " + FirstYear + " and " + LastYear + "." : null)
            ?? (Difficulty == GameDifficulty.Sandbox ? Sandbox.Problem() : null);

        /// <summary>Why this cannot be the name of a company, a resort or a save, or null.</summary>
        /// <param name="what">"company", "resort", "save".</param>
        public static string ProblemWithName(string name, string what)
        {
            if (string.IsNullOrWhiteSpace(name)) return "The " + what + " needs a name.";
            if (name.Trim().Length > LongestName) return "The name of the " + what + " can have " + LongestName + " letters at most.";
            foreach (char c in name)
                if (char.IsControl(c)) return "The name of the " + what + " has a sign that cannot be shown.";
            return null;
        }
    }
}
