using System.Collections.Generic;
using ChairliftCo.Core.Guests;

namespace ChairliftCo.Core.Overview
{
    /// <summary>A group of the day's guests and where its members are. Every one of them counts in exactly one place.</summary>
    public sealed class GuestSegment
    {
        double _mood;
        int _asked;

        /// <summary>Still on their way.</summary>
        public int Expected { get; private set; }

        /// <summary>At the resort now.</summary>
        public int Here { get; private set; }

        /// <summary>Went home on their own.</summary>
        public int GoneHome { get; private set; }

        /// <summary>Came and were not let in.</summary>
        public int TurnedAway { get; private set; }

        /// <summary>Brought back to the base by staff.</summary>
        public int BroughtDown { get; private set; }

        public int All => Expected + Here + GoneHome + TurnedAway + BroughtDown;

        /// <summary>Mean satisfaction, 0–100, of those here and those who went home after their visit; NaN when there is none.</summary>
        public double Mood => _asked > 0 ? _mood / _asked : double.NaN;

        internal void Add(Guest guest, DepartureKind? departed)
        {
            if (guest.State == GuestState.Expected) Expected++;
            else if (guest.State != GuestState.Departed) Here++;
            else if (departed == DepartureKind.TurnedAway) TurnedAway++;
            else if (departed == DepartureKind.Recovered) BroughtDown++;
            else GoneHome++;
            if (guest.State == GuestState.Expected || departed == DepartureKind.TurnedAway) return;
            _mood += guest.Satisfaction.Score;
            _asked++;
        }
    }

    /// <summary>
    /// The day's guests by kind and by skill (Step 11.4, D96). Both ways of cutting the crowd hold the same guests, so each adds up
    /// to <see cref="Everyone"/>, and that to the day's <see cref="GuestAccount"/>.
    /// </summary>
    public sealed class GuestSegments
    {
        readonly GuestSegment[] _profiles = Empty(GuestMix.ProfileCount), _skills = Empty(GuestMix.SkillCount);

        public GuestSegment Everyone { get; } = new GuestSegment();

        public GuestSegment this[GuestProfileKind profile] => _profiles[(int)profile];

        public GuestSegment this[GuestSkill skill] => _skills[(int)skill];

        public static GuestSegments Of(IReadOnlyList<Guest> guests, IReadOnlyList<GuestDeparture> departures)
        {
            var kinds = new Dictionary<int, DepartureKind>();
            foreach (var d in departures) kinds[d.GuestId] = d.Kind;
            var s = new GuestSegments();
            foreach (var guest in guests)
            {
                DepartureKind? kind = guest.State == GuestState.Departed && kinds.TryGetValue(guest.Id, out var k) ? k : (DepartureKind?)null;
                s.Everyone.Add(guest, kind);
                s._profiles[(int)guest.Profile].Add(guest, kind);
                s._skills[(int)guest.Skill].Add(guest, kind);
            }

            return s;
        }

        static GuestSegment[] Empty(int count)
        {
            var all = new GuestSegment[count];
            for (int i = 0; i < count; i++) all[i] = new GuestSegment();
            return all;
        }
    }
}
