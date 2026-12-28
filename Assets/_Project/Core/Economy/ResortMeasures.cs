using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Economy
{
    /// <summary>A lift guests can use, with the trails that lead down from its top.</summary>
    public readonly struct LiftTerrain
    {
        public LiftTerrain(BuiltLift lift, IReadOnlyCollection<int> trailIds)
        {
            Lift = lift;
            TrailIds = trailIds;
        }

        public BuiltLift Lift { get; }
        public IReadOnlyCollection<int> TrailIds { get; }
    }

    /// <summary>
    /// What a resort really has to offer, measured (Step 9.6, D101): ground is counted once however many runs lie on it, a stub of a run
    /// counts for little, and a lift counts as part of the network only as far as it opens runs no other lift does. Only what
    /// guests can get to is measured, so what stands apart from the rest adds nothing.
    /// </summary>
    public sealed class ResortMeasures
    {
        /// <summary>Side of the squares in which ground is counted.</summary>
        public const double CellMeters = 8.0;

        /// <summary>A run up to this long adds nothing; from <see cref="FullRunMeters"/> on it counts in full.</summary>
        public const double StubMeters = 100.0;

        public const double FullRunMeters = 400.0;

        /// <summary>Ground for runs, hectares.</summary>
        public double Hectares { get; set; }

        /// <summary>Length of the runs, kilometers, as far as they have ground of their own.</summary>
        public double Kilometers { get; set; }

        /// <summary>From the lowest boarding point to the highest top, meters.</summary>
        public double VerticalMeters { get; set; }

        /// <summary>Hectares by <see cref="DifficultyLevel"/>.</summary>
        public double[] LevelHectares { get; set; } = new double[4];

        /// <summary>Riders per hour of all lifts together.</summary>
        public double RidersPerHour { get; set; }

        /// <summary>Lifts, each as far as it opens ground of its own (0–1).</summary>
        public double Network { get; set; }

        public int Lifts { get; set; }
        public int Runs { get; set; }

        /// <summary>Ticket windows and machines.</summary>
        public int TicketServers { get; set; }

        /// <summary>Seats in lodges and restaurants.</summary>
        public int Seats { get; set; }

        public int RentalSets { get; set; }
        public int ParkingSpaces { get; set; }

        /// <summary>Hectares a difficulty or a lift needs to count in full.</summary>
        public const double FullHectares = 1.0;

        /// <summary>How many difficulties there are, each as far as it has ground (0–4).</summary>
        public double Levels => LevelHectares.Sum(h => Math.Min(1.0, h / FullHectares));

        public bool Skiable => Lifts > 0 && Runs > 0;

        public ResortMeasures Copy()
        {
            var copy = (ResortMeasures)MemberwiseClone();
            copy.LevelHectares = (double[])LevelHectares.Clone();
            return copy;
        }

        /// <summary>Measures what <paramref name="lifts"/> give access to and the buildings at <paramref name="sites"/>. Connectors join runs and are none themselves.</summary>
        public static ResortMeasures Of(IEnumerable<LiftTerrain> lifts, TrailNetwork trails, IEnumerable<FacilitySite> sites, FacilityOperationsSettings operations = null, RestaurantSettings food = null)
        {
            var m = new ResortMeasures();
            var order = lifts.OrderBy(l => l.Lift.Id).ToList();
            var ground = new Dictionary<int, double>(); // trail id -> hectares nobody has counted before it
            var taken = new HashSet<long>();
            foreach (int id in order.SelectMany(l => l.TrailIds).Distinct().OrderBy(id => id))
            {
                var trail = trails?.Find(id);
                if (trail == null || trail.IsConnector) continue;
                double length = trail.Profile.SurfaceLengthMeters;
                double counts = Math.Clamp((length - StubMeters) / (FullRunMeters - StubMeters), 0.0, 1.0);
                var (own, all) = Cover(trail.Centerline, trail.WidthMeters, taken);
                double hectares = own * CellMeters * CellMeters / 10_000.0 * counts;
                ground[id] = hectares;
                m.Runs++;
                m.Hectares += hectares;
                m.Kilometers += all > 0 ? length / 1000.0 * counts * own / all : 0.0;
                m.LevelHectares[(int)trail.Difficulty.Level] += hectares;
            }

            var opened = new HashSet<int>();
            double lowest = double.PositiveInfinity, highest = double.NegativeInfinity;
            foreach (var lift in order)
            {
                double own = 0.0;
                foreach (int id in lift.TrailIds)
                    if (opened.Add(id) && ground.TryGetValue(id, out double hectares)) own += hectares;
                m.Network += Math.Min(1.0, own / FullHectares);
                m.Lifts++;
                m.RidersPerHour += lift.Lift.Capacity.IdealRidersPerHour;
                lowest = Math.Min(lowest, lift.Lift.Report.Alignment.Value.LowerElevationMeters);
                highest = Math.Max(highest, lift.Lift.Report.Alignment.Value.UpperElevationMeters);
            }

            if (m.Lifts > 0) m.VerticalMeters = Math.Max(0.0, highest - lowest);
            foreach (var site in sites ?? Enumerable.Empty<FacilitySite>())
            {
                var capacity = FacilityLevels.Of(site, operations, food);
                m.TicketServers += capacity.TicketServers;
                m.Seats += capacity.Seats;
                m.RentalSets += capacity.RentalSets;
                m.ParkingSpaces += capacity.ParkingSpaces;
            }

            return m;
        }

        /// <summary>Takes the squares a run covers; returns how many nobody had taken before, and how many it covers.</summary>
        static (int Own, int All) Cover(IReadOnlyList<MapPoint> line, double width, HashSet<long> taken)
        {
            var covered = new HashSet<long>();
            double half = width / 2.0;
            for (int s = 0; s + 1 < line.Count; s++)
            {
                var a = line[s];
                var b = line[s + 1];
                double de = b.East - a.East, dn = b.North - a.North, squared = de * de + dn * dn;
                int x0 = Cell(Math.Min(a.East, b.East) - half), x1 = Cell(Math.Max(a.East, b.East) + half), y0 = Cell(Math.Min(a.North, b.North) - half), y1 = Cell(Math.Max(a.North, b.North) + half);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    double pe = (x + 0.5) * CellMeters - a.East, pn = (y + 0.5) * CellMeters - a.North;
                    double t = squared > 0.0 ? Math.Clamp((pe * de + pn * dn) / squared, 0.0, 1.0) : 0.0;
                    double oe = pe - t * de, on = pn - t * dn;
                    if (oe * oe + on * on <= half * half) covered.Add(((long)y << 32) | (uint)x);
                }
            }

            int own = 0;
            foreach (long cell in covered)
                if (taken.Add(cell)) own++;
            return (own, covered.Count);
        }

        static int Cell(double meters) => (int)Math.Floor(meters / CellMeters);
    }
}
