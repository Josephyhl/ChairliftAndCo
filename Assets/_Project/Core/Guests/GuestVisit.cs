using System.Collections.Generic;
using System.Globalization;

namespace ChairliftCo.Core.Guests
{
    /// <summary>One stage of a guest's visit (Step 7.8): the M7 gate follows a guest through them.</summary>
    public enum GuestVisitStage
    {
        Arrived,
        Parked,
        Ticket,
        Pass,
        Rental,
        Boarded,
        Run,
        Meal,
        Returned,
        GaveUp,
        Departed,
    }

    /// <summary>What happened at one stage of a visit, when and where.</summary>
    public readonly struct GuestVisitStep
    {
        public GuestVisitStep(GuestVisitStage stage, double seconds, string detail)
        {
            Stage = stage;
            Seconds = seconds;
            Detail = detail ?? "";
        }

        public GuestVisitStage Stage { get; }
        public double Seconds { get; }

        /// <summary>"Base Lot", "Base Lodge (waited 1 min, $75)", "Lift 1".</summary>
        public string Detail { get; }

        public override string ToString() => Detail.Length == 0 ? Stage.ToString().ToLowerInvariant() : Stage.ToString().ToLowerInvariant() + " " + Detail;
    }

    /// <summary>A guest's visit in order (Step 7.8): arrival, parking, ticket, rental, rides, runs, meals, return, departure.</summary>
    public sealed class GuestVisit
    {
        readonly List<GuestVisitStep> _steps = new List<GuestVisitStep>();

        public IReadOnlyList<GuestVisitStep> Steps => _steps;

        public void Add(GuestVisitStage stage, double seconds, string detail = null) => _steps.Add(new GuestVisitStep(stage, seconds, detail));

        public int Count(GuestVisitStage stage)
        {
            int n = 0;
            foreach (var s in _steps)
                if (s.Stage == stage)
                    n++;
            return n;
        }

        /// <summary>The first step of <paramref name="stage"/>, its index in the visit (−1 when none).</summary>
        public int IndexOf(GuestVisitStage stage) => _steps.FindIndex(s => s.Stage == stage);

        /// <summary>
        /// "arrived · parked Base Lot · ticket Base Lodge (waited 0 s, $75) · 3 rides, 3 runs · meal Base Lodge · returned …": the
        /// rides and runs folded into one count where the first ride was.
        /// </summary>
        public string Describe()
        {
            var parts = new List<string>();
            bool folded = false;
            foreach (var s in _steps)
            {
                if (s.Stage == GuestVisitStage.Boarded || s.Stage == GuestVisitStage.Run)
                {
                    if (folded) continue;
                    folded = true;
                    parts.Add(string.Format(CultureInfo.InvariantCulture, "{0} rides, {1} runs", Count(GuestVisitStage.Boarded), Count(GuestVisitStage.Run)));
                    continue;
                }

                parts.Add(s.ToString());
            }

            return string.Join(" · ", parts);
        }
    }
}
