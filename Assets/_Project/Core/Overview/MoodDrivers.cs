using System;
using System.Collections.Generic;
using ChairliftCo.Core.Guests;

namespace ChairliftCo.Core.Overview
{
    /// <summary>What one thing has done to the mood of a group of guests.</summary>
    public readonly struct MoodDriver
    {
        public MoodDriver(SatisfactionDriver driver, double points, int guests)
        {
            Driver = driver;
            Points = points;
            Guests = guests;
        }

        public SatisfactionDriver Driver { get; }

        /// <summary>Points of satisfaction it gave or took, on average over the whole group.</summary>
        public double Points { get; }

        /// <summary>How many of them it touched.</summary>
        public int Guests { get; }
    }

    /// <summary>
    /// What pleases and what bothers the guests (D96): the points every driver gave or took, averaged over the group, so that they
    /// explain the way from the mood guests arrive with to the one they are in now.
    /// </summary>
    public static class MoodDrivers
    {
        /// <summary>The drivers that did anything, the strongest first; only guests <paramref name="counts"/> accepts (null: those at the resort).</summary>
        public static List<MoodDriver> Of(IReadOnlyList<Guest> guests, Func<Guest, bool> counts = null)
        {
            int n = 0;
            var points = new double[GuestSatisfaction.DriverCount];
            var touched = new int[GuestSatisfaction.DriverCount];
            foreach (var guest in guests)
            {
                if (!(counts?.Invoke(guest) ?? GuestNeeds.Present(guest.State))) continue;
                n++;
                for (int d = 0; d < points.Length; d++)
                {
                    var driver = (SatisfactionDriver)d;
                    if (guest.Satisfaction.Count(driver) == 0) continue;
                    points[d] += guest.Satisfaction.Total(driver);
                    touched[d]++;
                }
            }

            var found = new List<MoodDriver>();
            for (int d = 0; d < points.Length; d++)
                if (touched[d] > 0) found.Add(new MoodDriver((SatisfactionDriver)d, points[d] / n, touched[d]));
            found.Sort((a, b) => Math.Abs(a.Points) != Math.Abs(b.Points) ? Math.Abs(b.Points).CompareTo(Math.Abs(a.Points)) : a.Driver.CompareTo(b.Driver));
            return found;
        }
    }
}
