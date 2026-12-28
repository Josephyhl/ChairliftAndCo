using System.Collections.Generic;

namespace ChairliftCo.Core.Guests
{
    /// <summary>How the guests at the resort feel at one moment (D96): what the interface shows as the mood, and what bothers them most.</summary>
    public readonly struct MoodSummary
    {
        /// <summary>Below this a guest counts as unhappy, from <see cref="HappyFrom"/> as happy.</summary>
        public const double UnhappyBelow = 50.0, HappyFrom = 75.0;

        MoodSummary(int guests, double average, int happy, int unhappy, int hungry, int tired, SatisfactionDriver? complaint)
        {
            Guests = guests;
            Average = average;
            Happy = happy;
            Unhappy = unhappy;
            Hungry = hungry;
            Tired = tired;
            Complaint = complaint;
        }

        /// <summary>Guests at the resort now.</summary>
        public int Guests { get; }

        /// <summary>Their mean satisfaction, 0–100; NaN with nobody here.</summary>
        public double Average { get; }

        public int Happy { get; }
        public int Unhappy { get; }

        /// <summary>Neither.</summary>
        public int Content => Guests - Happy - Unhappy;

        /// <summary>Guests who want a meal, and who want a rest, now.</summary>
        public int Hungry { get; }

        public int Tired { get; }

        /// <summary>What has cost the most satisfaction among those here; null when nothing has.</summary>
        public SatisfactionDriver? Complaint { get; }

        public static MoodSummary Of(IReadOnlyList<Guest> guests)
        {
            int here = 0, happy = 0, unhappy = 0, hungry = 0, tired = 0;
            double sum = 0.0;
            var lost = new double[GuestSatisfaction.DriverCount];
            foreach (var guest in guests)
            {
                if (!GuestNeeds.Present(guest.State)) continue;
                here++;
                double score = guest.Satisfaction.Score;
                sum += score;
                if (score < UnhappyBelow) unhappy++;
                else if (score >= HappyFrom) happy++;
                if (guest.Needs.Hungry) hungry++;
                if (guest.Needs.Tired) tired++;
                for (int d = 0; d < lost.Length; d++)
                {
                    double points = guest.Satisfaction.Total((SatisfactionDriver)d);
                    if (points < 0.0) lost[d] -= points;
                }
            }

            int worst = 0;
            for (int d = 1; d < lost.Length; d++) if (lost[d] > lost[worst]) worst = d;
            return new MoodSummary(here, here > 0 ? sum / here : double.NaN, happy, unhappy, hungry, tired, lost[worst] > 0.0 ? (SatisfactionDriver)worst : (SatisfactionDriver?)null);
        }
    }
}
