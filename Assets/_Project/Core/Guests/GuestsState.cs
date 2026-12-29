using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Guests
{
    /// <summary>
    /// Everyone who came today (Step 12.5): who they are, what they need, think, did and decided. They are written down, not drawn from the
    /// seed again, so that they are the same people in a later version of the game too.
    /// </summary>
    [Serializable]
    public sealed class GuestsState
    {
        public int Seed, NextId;
        public PersonState[] People;

        /// <summary>What they asked for, in the order they did.</summary>
        public RequestState[] Requests;

        [Serializable]
        public struct PersonState
        {
            public int Id, Jacket;
            public GuestProfileKind Profile;
            public GuestSkill Skill;
            public GuestEquipment Equipment;
            public GuestAdmission Admission;
            public GuestState State;
            public bool OwnsGear;
            public long Budget;
            public double PatienceSeconds, Variety, ArrivalSeconds;
            public NeedsState Needs;
            public MoodState Mood;
            public HistoryState History;
        }

        [Serializable]
        public struct NeedsState
        {
            public double LunchSeconds, MealWorth, StartHunger, StartEnergy, Hunger, Energy, ArrivedSeconds;
            public bool HadLunch, Arrived, WantsMeal, WantsRest;
            public long IntendedSpend, Spent;
        }

        [Serializable]
        public struct MoodState
        {
            public double Start, Sum, HungrySeconds, TiredSeconds;
            public int RunsEnjoyed;

            /// <summary>Driver, points, seconds, reason. The totals by driver follow from them.</summary>
            public (SatisfactionDriver, double, double, string)[] Events;
        }

        [Serializable]
        public struct HistoryState
        {
            /// <summary>Trail or lift, how often.</summary>
            public (int, int)[] Runs, Lifts;

            public int Descents, ForcedDescents, LiftChoices, LeftForAnotherLift, ImpatientChoices;
            public double WalkedMeters, WaitedSeconds;
            public GuestDecision LastDecision;
            public RunChoiceState LastRun;
            public LiftChoiceState LastLift;
        }

        [Serializable]
        public struct RequestState
        {
            public int GuestId;
            public GuestRequestKind Kind;
            public GuestRequestStatus Status;
            public double Seconds;
            public long Dollars;
        }

        [Serializable]
        public struct DepartureState
        {
            public int GuestId, Runs;
            public DepartureKind Kind;
            public string Reason, Where;
            public double Seconds, Satisfaction, WaitedSeconds;
            public long IntendedSpend;
            public SatisfactionDriver? MainDeduction;
        }

        /// <summary>Someone under way on a route, by its number in the list of routes.</summary>
        [Serializable]
        public struct MoverState
        {
            public int Id, Route;
            public double Distance, Previous, Speed, Current, Shift, PreviousShift;
            public bool GivingWay, Turns, Pace;
        }

        public static GuestsState Of(GuestRoster roster, IReadOnlyList<GuestRequest> requests) => new GuestsState
        {
            Seed = roster.Seed, NextId = roster.NextId, People = roster.Guests.Select(g => g.Capture()).ToArray(),
            Requests = requests.Select(r => new RequestState { GuestId = r.GuestId, Kind = r.Kind, Status = r.Status, Seconds = r.Seconds, Dollars = r.Dollars }).ToArray(),
        };
    }

    public sealed partial class Guest
    {
        internal GuestsState.PersonState Capture() => new GuestsState.PersonState
        {
            Id = Id, Jacket = Jacket, Profile = Profile, Skill = Skill, Equipment = Equipment, Admission = Admission, State = State, OwnsGear = OwnsGear, Budget = Budget, PatienceSeconds = PatienceSeconds,
            Variety = Variety, ArrivalSeconds = ArrivalSeconds, Needs = Needs.Capture(), Mood = Satisfaction.Capture(), History = History.Capture(),
        };

        internal static Guest Of(GuestsState.PersonState s, TrailNetwork trails)
        {
            var guest = new Guest(s.Id, s.Profile, s.Skill, s.Equipment, s.Admission, s.OwnsGear, s.Budget, s.PatienceSeconds, s.Variety, s.Jacket, s.Needs.StartHunger, s.Needs.StartEnergy,
                s.Mood.Start, s.ArrivalSeconds, s.Needs.LunchSeconds, s.Needs.MealWorth) { State = s.State };
            guest.Needs.Restore(s.Needs);
            guest.Satisfaction.Restore(s.Mood);
            guest.History.Restore(s.History, s.Id, trails);
            return guest;
        }
    }

    public sealed partial class GuestRoster
    {
        /// <summary>The people of a save instead of drawn ones; <paramref name="requests"/> gets what they asked for. The roster must be empty.</summary>
        public void Restore(GuestsState s, TrailNetwork trails, List<GuestRequest> requests)
        {
            if (_guests.Count > 0) throw new InvalidOperationException("There are guests already.");
            foreach (var person in s.People)
            {
                if (person.Id < 1 || person.Id >= s.NextId) throw new ArgumentException("There cannot be a guest " + person.Id + ".");
                var guest = Guest.Of(person, trails);
                _guests.Add(guest);
                _byId.Add(guest.Id, guest);
                _counts[(int)guest.State]++;
            }

            NextId = s.NextId;
            foreach (var r in s.Requests) requests.Add((Find(r.GuestId) ?? throw new ArgumentException("Nobody is guest " + r.GuestId + ".")).Needs.Restore(r));
        }
    }

    public sealed partial class GuestNeeds
    {
        internal GuestsState.NeedsState Capture() => new GuestsState.NeedsState
        {
            LunchSeconds = LunchSeconds, MealWorth = MealWorth, StartHunger = StartHunger, StartEnergy = StartEnergy, Hunger = Hunger, Energy = Energy, ArrivedSeconds = ArrivedSeconds,
            HadLunch = HadLunch, Arrived = Arrived, WantsMeal = _wantsMeal, WantsRest = _wantsRest, IntendedSpend = IntendedSpend, Spent = Spent,
        };

        internal void Restore(GuestsState.NeedsState s)
        {
            (Hunger, Energy, ArrivedSeconds, HadLunch, Arrived) = (s.Hunger, s.Energy, s.ArrivedSeconds, s.HadLunch, s.Arrived);
            (_wantsMeal, _wantsRest, IntendedSpend, Spent) = (s.WantsMeal, s.WantsRest, s.IntendedSpend, s.Spent);
        }

        internal GuestRequest Restore(GuestsState.RequestState s)
        {
            var request = new GuestRequest(s.GuestId, s.Kind, s.Seconds, s.Dollars, s.Status);
            _requests.Add(request);
            return request;
        }
    }

    public sealed partial class GuestSatisfaction
    {
        internal GuestsState.MoodState Capture() => new GuestsState.MoodState
        {
            Start = Start, Sum = _sum, HungrySeconds = _hungrySeconds, TiredSeconds = _tiredSeconds, RunsEnjoyed = RunsEnjoyed, Events = _events.Select(e => (e.Driver, e.Points, e.Seconds, e.Reason)).ToArray(),
        };

        internal void Restore(GuestsState.MoodState s)
        {
            foreach (var (driver, points, seconds, reason) in s.Events) Add(driver, points, seconds, reason);
            (_sum, _hungrySeconds, _tiredSeconds, RunsEnjoyed) = (s.Sum, s.HungrySeconds, s.TiredSeconds, s.RunsEnjoyed);
        }
    }

    public sealed partial class GuestHistory
    {
        static (int, int)[] Rows(Dictionary<int, int> table) => table.OrderBy(row => row.Key).Select(row => (row.Key, row.Value)).ToArray();

        internal GuestsState.HistoryState Capture() => new GuestsState.HistoryState
        {
            Runs = Rows(_runs), Lifts = Rows(_lifts), Descents = Descents, ForcedDescents = ForcedDescents, LiftChoices = LiftChoices, LeftForAnotherLift = LeftForAnotherLift, ImpatientChoices = ImpatientChoices,
            WalkedMeters = WalkedMeters, WaitedSeconds = WaitedSeconds, LastDecision = LastDecision, LastRun = LastChoice?.Capture(), LastLift = LastLiftChoice?.Capture(),
        };

        internal void Restore(GuestsState.HistoryState s, int guestId, TrailNetwork trails)
        {
            foreach (var (trail, runs) in s.Runs) _runs.Add(trail, runs);
            foreach (var (lift, rides) in s.Lifts) _lifts.Add(lift, rides);
            (Descents, ForcedDescents, LiftChoices, LeftForAnotherLift, ImpatientChoices) = (s.Descents, s.ForcedDescents, s.LiftChoices, s.LeftForAnotherLift, s.ImpatientChoices);
            (WalkedMeters, WaitedSeconds, LastDecision) = (s.WalkedMeters, s.WaitedSeconds, s.LastDecision);
            (LastChoice, LastLiftChoice) = (RunChoice.Of(s.LastRun, guestId, trails), LiftChoice.Of(s.LastLift, guestId, trails));
        }
    }

    public sealed partial class GuestDeparture
    {
        GuestDeparture(GuestsState.DepartureState s)
        {
            (GuestId, Seconds, Kind, Reason, Where) = (s.GuestId, s.Seconds, s.Kind, s.Reason, s.Where);
            (Satisfaction, IntendedSpend, Runs, WaitedSeconds, MainDeduction) = (s.Satisfaction, s.IntendedSpend, s.Runs, s.WaitedSeconds, s.MainDeduction);
        }

        public GuestsState.DepartureState Capture() => new GuestsState.DepartureState
        {
            GuestId = GuestId, Seconds = Seconds, Kind = Kind, Reason = Reason, Where = Where, Satisfaction = Satisfaction, IntendedSpend = IntendedSpend, Runs = Runs, WaitedSeconds = WaitedSeconds, MainDeduction = MainDeduction,
        };

        public static GuestDeparture Of(GuestsState.DepartureState s) => new GuestDeparture(s);
    }

    public sealed partial class GuestMovement
    {
        public GuestsState.MoverState[] Capture(Func<GuestRoute, int> route) => _movers.Select(m => new GuestsState.MoverState
        {
            Id = m.Id, Route = route(m.Route), Distance = m.Distance, Previous = m.Previous, Speed = m.Speed, Current = m.Current, Shift = m.Shift, PreviousShift = m.PreviousShift,
            GivingWay = m.GivingWay, Turns = !ReferenceEquals(m.Turns, GuestTurns.None), Pace = m.Pace != null,
        }).ToArray();

        /// <summary>Everyone where they were, at the tick it was; turns and pace are the guest's own and follow from who it is.</summary>
        public void Restore(long tickCount, GuestsState.MoverState[] movers, IReadOnlyList<GuestRoute> routes, GuestRoster roster)
        {
            TickCount = tickCount;
            _movers.Clear();
            foreach (var s in movers)
            {
                var guest = roster.Find(s.Id) ?? throw new ArgumentException("Nobody is guest " + s.Id + ".");
                if (_movers.Count > 0 && _movers[_movers.Count - 1].Id >= s.Id) throw new ArgumentException("Guest " + s.Id + " is out of order.");
                var route = routes[s.Route];
                if (!(s.Distance >= 0.0 && s.Distance <= route.LengthMeters && s.Previous >= 0.0 && s.Previous <= route.LengthMeters)) throw new ArgumentException("Guest " + s.Id + " is beside its route.");
                ValidateSpeed(s.Speed);
                _movers.Add(new Mover
                {
                    Id = s.Id, Route = route, Distance = s.Distance, Previous = s.Previous, Speed = s.Speed, Current = s.Current, Shift = s.Shift, PreviousShift = s.PreviousShift, GivingWay = s.GivingWay,
                    Turns = s.Turns ? GuestTurns.For(roster.Seed, s.Id, guest.Skill, route.WidthMeters) : GuestTurns.None, Pace = s.Pace ? GuestPace.For(roster.Seed, s.Id, guest.Skill) : null,
                });
            }
        }
    }
}
