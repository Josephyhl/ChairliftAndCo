using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Saves;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Trails;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Companies
{
    /// <summary>
    /// A company from the bytes of a save and back (M12.2, M12.7). What is read is brought up to today's version and looked through before anybody
    /// gives up a running game for it: a file may come from anywhere.
    /// </summary>
    public static class CompanyFile
    {
        /// <summary>From version n + 1 to n + 2: what a change of meaning asks of a state that was read. Empty until there is a second version.</summary>
        static readonly Action<CompanyState>[] Upgrades = { };

        const int MostTrails = 2_000, MostLifts = 500, MostPoints = 20_000, MostGuests = 50_000, MostSites = 2_000, MostSnowcats = 50, MostAdded = 100_000, MostAtWork = 1_000;
        const double FarthestMeters = 100_000.0, DaySeconds = 86_400.0;
        const long MostTicks = 10_000_000_000, DayNanos = 86_400L * Simulation.SimulationClock.NanosecondsPerSecond;

        public static byte[] Write(CompanyState company) => StateFormat.Write(company);

        /// <summary>A short name for these bytes: two games with the same are the same.</summary>
        public static string Print(byte[] game)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(game));
        }

        /// <summary>Whether today's game would write the same company in the same bytes; an earlier version's have other fields.</summary>
        public static bool IsCurrent(byte[] game, int schemaVersion) => schemaVersion == SaveSchema.Current && StateFormat.IsCurrent<CompanyState>(game);

        /// <summary>Throws <see cref="SaveException"/> with a sentence for the player when this is no game that can be played.</summary>
        public static CompanyState Read(byte[] game, int schemaVersion)
        {
            CompanyState company;
            try
            {
                company = StateFormat.Read<CompanyState>(game);
                for (int version = schemaVersion; version < SaveSchema.Current; version++) Upgrades[version - 1](company);
            }
            catch (SaveFormatException e)
            {
                throw new SaveException(SaveProblem.NotASave, T("This is no game of Chairlift & Co. ({0})", Retell(e.Message)), e);
            }

            string problem = ProblemWith(company);
            if (problem != null) throw new SaveException(SaveProblem.NotASave, T("This game cannot be played: {0}", Retell(problem)));
            return company;
        }

        /// <summary>Why bytes are no game, or null.</summary>
        public static string Problem(byte[] game, int schemaVersion)
        {
            try
            {
                Read(game, schemaVersion);
                return null;
            }
            catch (SaveException e)
            {
                return e.Message;
            }
        }

        /// <summary>What cannot be in a company, or null: names, ids that point at nothing, figures no game comes to.</summary>
        public static string ProblemWith(CompanyState c)
        {
            try
            {
                return Unreal(c, "It") ?? General(c) ?? c.Resorts.Select(r => WithResort(c, r)).FirstOrDefault(p => p != null);
            }
            catch (Exception e) when (e is NullReferenceException || e is ArgumentException || e is InvalidOperationException || e is IndexOutOfRangeException || e is OverflowException)
            {
                return "something is missing in it.";
            }
        }

        static string General(CompanyState c)
        {
            if (NewCompany.ProblemWithName(c.Name, "company") is string name) return name;
            if (c.Difficulty == GameDifficulty.Sandbox && c.Sandbox.Problem() is string sandbox) return sandbox;
            if (c.FirstYear < NewCompany.FirstYear || c.FirstYear > NewCompany.LastYear) return "it begins in the year " + c.FirstYear + ".";
            if (!(c.PlayedSeconds >= 0.0)) return "its playing time is wrong.";
            if (c.World.Regions.Length == 0 || c.World.Regions.Any(r => WorldRegion.Find(r.Id) == null)) return "it is in a region this version does not have.";
            if (c.Resorts.Length != 1) return "it has " + c.Resorts.Length + " resorts, and this version can only show one.";
            if (c.Resorts.All(r => r.Id != c.ActiveResort)) return "nobody knows which resort it is at.";
            if (c.Clock.Ticks < 0 || c.Clock.Ticks > MostTicks || c.Clock.PendingNanos < 0 || c.Clock.PendingNanos > DayNanos || !(c.Clock.Speed > 0.0 && c.Clock.Speed <= Simulation.SimulationClock.MaxSpeed)) return "its clock is wrong.";
            var books = c.Finance.Ledger;
            new Ledger().Restore(books); // all that a ledger can be asked: columns, days in order, keys, sums
            return books.Day < 1 || books.Day > 1_000_000 ? "its calendar is wrong." : null;
        }

        static string WithResort(CompanyState c, ResortState r)
        {
            if (r.Id < 1 || NewCompany.ProblemWithName(r.Name, "resort") != null) return "its resort has no proper name.";
            if (c.World.Regions.All(region => region.Id != r.RegionId || !region.Owned)) return "its resort is in a region the company does not have.";

            var trails = r.Trails.Trails;
            var lifts = r.Lifts.Lines;
            if (trails.Length > MostTrails || lifts.Length > MostLifts || r.Clearings.Length > 10 * MostTrails) return "it has more trails and lifts than there is room for.";
            var trailIds = new HashSet<int>();
            foreach (var t in trails)
            {
                if (t.Id < 1 || t.Id >= r.Trails.NextId || t.Points.Length < 2 || t.Points.Length > MostPoints || !t.Points.All(OnMap) || !(t.WidthMeters >= TrailDraft.MinWidthMeters && t.WidthMeters <= TrailDraft.MaxWidthMeters))
                    return "the trail " + t.Name + " cannot be drawn.";
                foreach (var end in new[] { t.Start, t.End })
                    if (end.Kind == TrailEndKind.Trail && !trailIds.Contains(end.TrailId) || end.Kind == TrailEndKind.Lift && lifts.All(l => l.Id != end.LiftId)) return "the trail " + t.Name + " joins something that is not there.";
                if (!trailIds.Add(t.Id)) return "two trails have the same number.";
            }

            foreach (var l in lifts)
            {
                if (l.Id < 1 || l.Id >= r.Lifts.NextId || LiftPreset.All.All(p => p.Id != l.Preset)) return "the lift " + l.Name + " is of a kind this version does not have.";
                if (!OnMap((l.LowerEast, l.LowerNorth)) || !OnMap((l.UpperEast, l.UpperNorth)) || Math.Abs(l.LowerEast - l.UpperEast) + Math.Abs(l.LowerNorth - l.UpperNorth) < 10.0) return "the lift " + l.Name + " cannot stand there.";
            }

            if (lifts.Select(l => l.Id).Distinct().Count() != lifts.Length) return "two lifts have the same number.";
            if (r.Clearings.Any(z => z.Points.Length < (z.Shape == Spatial.ClearingShape.Path ? 1 : 2) || z.Points.Length > MostPoints || !z.Points.All(OnMap))) return "a clearing is off the map.";
            if (r.Buildings.Sites.Length > MostSites || r.Buildings.Former.Length > MostSites) return "it has more buildings than there is room for.";
            if (r.Buildings.Sites.Concat(r.Buildings.Former).Any(s => new[] { s.Seats, s.RentalSets, s.ParkingSpaces }.Any(n => n < 0 || n > MostAdded) || new[] { s.KitchenStations, s.TicketServers, s.RentalCounters }.Any(n => n < 0 || n > MostAtWork))) return "a building is larger than one can be.";
            if (r.Buildings.Sites.Any(s => s.Id < 1 || s.Id >= r.Buildings.NextId || !OnMap((s.East, s.North))) || r.Buildings.Sites.Select(s => s.Id).Distinct().Count() != r.Buildings.Sites.Length) return "a building cannot stand where it is.";
            if (r.Mountain is MountainState mountain)
            {
                if (mountain.Trails.Any(t => !trailIds.Contains(t.TrailId))) return "there is snow on a trail that is not there.";
                if (!(Math.Abs(mountain.Hours / 24.0 - c.Finance.Ledger.Day) < 10.0) || Math.Abs(mountain.WorkedHours - mountain.Hours) > 2.0) return "its mountain is in another time."; // it would work through all the hours between
                if (mountain.Fleet.Length > MostSnowcats) return "it has more snowcats than there is room for.";
            }

            var b = r.Business;
            if (b.OpenedOn < 0 || b.OpenedOn > c.Finance.Ledger.Day || b.Economy.Days.Length > c.Finance.Ledger.Day || b.Economy.Days.Any(d => d.Day < 1 || d.Day > c.Finance.Ledger.Day)) return "its days are not in order.";
            if (!(b.Economy.Reputation >= 0.0 && b.Economy.Reputation <= 100.0) || !(b.Economy.Demand >= 0.0 && b.Economy.Demand < 1e6)) return "its guests think something impossible of it.";
            if (new[] { b.Economy.Prices.Ticket, b.Economy.Prices.Pass, b.Economy.Prices.Rental, b.Economy.Prices.Meal, b.Economy.Prices.Parking }.Any(p => p < 0 || p > 1_000_000)) return "its prices are wrong.";

            var day = r.Traffic;
            var people = day.Guests.People;
            if (new Array[] { people, day.Movers, day.Descents, day.Trips, day.Meals, day.FormerLifts }.Any(a => a.Length > MostGuests) || day.Routes.Length > 20 * MostGuests) return "it has more guests than there is room for.";
            var guests = new HashSet<int>(people.Select(p => p.Id));
            var liftIds = new HashSet<int>(lifts.Select(l => l.Id).Concat(day.FormerLifts.Select(f => f.Item1))) { 0 };
            var siteIds = new HashSet<int>(r.Buildings.Sites.Select(s => s.Id)) { 0 };
            bool Lift(int id) => liftIds.Contains(id);
            bool Route(int at) => at >= 0 && at < day.Routes.Length;
            if (guests.Count != people.Length || day.Ticks < 0) return "two guests have the same number.";
            if (day.Routes.Any(way => way.Points.Length < 2 || way.Points.Length > MostPoints || !way.Points.All(OnMap))) return "a guest is on its way off the map.";
            if (day.Movers.Any(m => !guests.Contains(m.Id) || !Route(m.Route))) return "somebody is under way who is not there.";
            if (day.Descents.Any(d => !Route(d.Route) || !Lift(d.FromLift) || !Lift(d.ToLift) || d.Legs.Any(leg => !trailIds.Contains(leg.Item1)))) return "a run leads over something that is not there.";
            if (day.Trips.Any(t => !Route(t.Route) || !Lift(t.ToLift) || t.At < 0 || t.At >= t.Legs.Length || t.Legs.Any(leg => !Route(leg.Route)))) return "a way leads to something that is not there.";
            if (day.Meals.Any(m => !guests.Contains(m.GuestId) || !Lift(m.TopLift) || !siteIds.Contains(m.Restaurant))) return "somebody eats where nothing is.";
            double now = day.LiftTimeOffset + day.Ticks * Simulation.SimulationClock.DefaultTickDurationSeconds;
            if (b.Open && (!day.LiftTimeSet || !(now >= 0.0 && now <= DaySeconds) || lifts.Any(l => !(l.Operation.Seconds >= 0.0)))) return "its lifts run in another time."; // they would make up for it chair by chair
            if (lifts.Any(l => l.Operation.Seats.Any(s => s > 0 && !guests.Contains(s)) || l.Operation.Queue.Any(q => !guests.Contains(q.Item1)))) return "somebody rides a lift who is not there.";
            return null;
        }

        /// <summary>
        /// What time, movement and money are worked out from: with a figure here that is none, a day would never end or a bill never be right.
        /// Elsewhere "never", "nobody yet" and "without end" are written as such figures, and rightly.
        /// </summary>
        static readonly HashSet<string> Driving = new HashSet<string>
        {
            "TrafficState.OpenedAtHours", "TrafficState.LiftTimeOffset", "TrafficState.ServiceSeconds", "RouteState.WidthMeters",
            "MoverState.Distance", "MoverState.Previous", "MoverState.Speed", "MoverState.Current", "MoverState.Shift", "MoverState.PreviousShift",
            "OperationState.Occupancy", "OperationState.Seconds", "OperationState.TravelMeters", "OperationState.ReducedSpeed", "LineState.BuiltAtSeconds",
            "NeedsState.Hunger", "NeedsState.Energy", "PersonState.PatienceSeconds", "PersonState.ArrivalSeconds", "RestaurantsState.Now",
            "MountainState.Hours", "MountainState.WaterCubicMeters", "MountainState.SpentCents", "MountainState.GroomingOwedCents", "MountainState.NightGroomingCents", "MountainState.LeftOverSquareMeters",
            "EconomyState.Reputation", "EconomyState.Demand", "ClockState.CarryNanos", "CompanyState.PlayedSeconds",
        };

        static readonly ConcurrentDictionary<Type, (FieldInfo Field, string Name)[]> Fields = new ConcurrentDictionary<Type, (FieldInfo, string)[]>();

        /// <summary>Which of these figures is none, or null.</summary>
        static string Unreal(object value, string name)
        {
            switch (value)
            {
                case null: case string: case DateTime: case int[]: case long[]: case byte[]: case double[]: case float[]: return null;
                case double d: return IsFinite(d) || !Driving.Contains(name) ? null : name + " is no figure.";
                case Array all:
                    foreach (object one in all)
                        if (Unreal(one, name) is string wrong) return wrong;
                    return null;
            }

            var type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || type.IsGenericType) return null;
            foreach (var (field, full) in Fields.GetOrAdd(type, t => t.GetFields(BindingFlags.Public | BindingFlags.Instance).Select(f => (f, t.Name + "." + f.Name)).ToArray()))
                if (Unreal(field.GetValue(value), full) is string wrong) return wrong;
            return null;
        }

        static bool IsFinite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);

        static bool OnMap((double, double) p) => Math.Abs(p.Item1) <= FarthestMeters && Math.Abs(p.Item2) <= FarthestMeters; // false for NaN too
    }
}
