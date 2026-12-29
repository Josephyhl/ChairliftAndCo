using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// The seats of one facility's dining room (Step 7.3): how many, where they are, and who sits where. Seats are the
    /// restaurant's real limit (owner, 2026-12-27): a full room sends guests elsewhere (Step 7.4). One seat per guest;
    /// taking and giving back always balance.
    /// </summary>
    public sealed partial class DiningRoom
    {
        /// <summary>Seats keep this far inside the walls.</summary>
        public const double WallMarginMeters = 2.0;

        int[] _guestAt;
        readonly Dictionary<int, int> _seatOf = new Dictionary<int, int>();
        MapPoint[] _points;

        public DiningRoom(FacilitySite site)
        {
            Site = site ?? throw new ArgumentNullException(nameof(site));
            if (!site.Spec.HasDiningRoom) throw new ArgumentException(site.Name + " has no dining room.", nameof(site));
            Seats = site.Spec.Seats + site.Added.Seats;
            _guestAt = new int[Seats];
            _points = Layout(site.Footprint, Seats);
        }

        /// <summary>More seats in the same room (Step 8.7), closer together; everyone seated keeps the seat they have.</summary>
        internal void Enlarge(int seats)
        {
            if (seats <= Seats) return;
            Array.Resize(ref _guestAt, seats);
            _points = Layout(Site.Footprint, seats);
            Seats = seats;
            Version++;
        }

        public FacilitySite Site { get; }
        public int Seats { get; private set; }
        public int InUse => _seatOf.Count;
        public int Free => Seats - InUse;
        public bool IsFull => InUse >= Seats;

        /// <summary>Changes whenever a seat is taken or given back.</summary>
        public int Version { get; private set; }

        /// <summary>Where seat <paramref name="seat"/> is: rows of seats filling the room, front row first.</summary>
        public MapPoint SeatPoint(int seat)
        {
            if (seat < 0 || seat >= Seats) throw new ArgumentOutOfRangeException(nameof(seat));
            return _points[seat];
        }

        /// <summary>The guest in seat <paramref name="seat"/>, or 0.</summary>
        public int GuestAt(int seat)
        {
            if (seat < 0 || seat >= Seats) throw new ArgumentOutOfRangeException(nameof(seat));
            return _guestAt[seat];
        }

        /// <summary>The seat a guest holds, or -1.</summary>
        public int SeatOf(int guestId) => _seatOf.TryGetValue(guestId, out int seat) ? seat : -1;

        /// <summary>Gives the guest the first free seat (or the one they already hold); -1 when the room is full.</summary>
        public int Take(int guestId)
        {
            if (guestId <= 0) throw new ArgumentOutOfRangeException(nameof(guestId), "Guest ids start at 1.");
            if (_seatOf.TryGetValue(guestId, out int held)) return held;
            for (int i = 0; i < Seats; i++)
            {
                if (_guestAt[i] != 0) continue;
                _guestAt[i] = guestId;
                _seatOf[guestId] = i;
                Version++;
                return i;
            }

            return -1;
        }

        /// <summary>Frees the guest's seat; false if they held none.</summary>
        public bool Release(int guestId)
        {
            if (!_seatOf.TryGetValue(guestId, out int seat)) return false;
            _seatOf.Remove(guestId);
            _guestAt[seat] = 0;
            Version++;
            return true;
        }

        /// <summary>"Seats     96 · 12 in use"</summary>
        public string Describe() => Seats + " seats · " + InUse + " in use";

        /// <summary>A grid of <paramref name="seats"/> points over the room inside the wall margin, rows from the entrance side back.</summary>
        static MapPoint[] Layout(FacilityFootprint footprint, int seats)
        {
            var body = footprint.Body;
            double length = Math.Max(0.0, body.LengthMeters - 2 * WallMarginMeters); // along the facing (depth)
            double width = Math.Max(0.0, body.WidthMeters - 2 * WallMarginMeters);
            // Columns and rows in proportion to the room, enough for every seat.
            int cols = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(seats * Math.Max(width, 1e-6) / Math.Max(length, 1e-6))));
            int rows = Math.Max(1, (int)Math.Ceiling(seats / (double)cols));
            var points = new MapPoint[seats];
            for (int i = 0; i < seats; i++)
            {
                int row = i / cols, col = i % cols;
                double rowFrac = rows == 1 ? 0.5 : row / (double)(rows - 1); // 0 = the front (entrance) row
                double colFrac = cols == 1 ? 0.5 : col / (double)(cols - 1);
                points[i] = body.At(length / 2 - length * rowFrac, width * colFrac - width / 2);
            }

            return points;
        }
    }

    /// <summary>The dining rooms of a plan's facilities (Step 7.3), kept in step with it: a room for each facility with seats.</summary>
    public sealed partial class DiningRoomSet
    {
        readonly List<DiningRoom> _rooms = new List<DiningRoom>();
        int _planVersion = -1;
        FacilityPlan _plan;

        public IReadOnlyList<DiningRoom> Rooms => _rooms;

        public int Seats
        {
            get
            {
                int n = 0;
                foreach (var r in _rooms) n += r.Seats;
                return n;
            }
        }

        public DiningRoom Of(int siteId)
        {
            foreach (var r in _rooms)
                if (r.Site.Id == siteId)
                    return r;
            return null;
        }

        /// <summary>Adds rooms for new facilities with seats and drops those of removed ones; kept rooms keep their guests.</summary>
        public void Sync(FacilityPlan plan)
        {
            if (ReferenceEquals(plan, _plan) && plan != null && plan.Version == _planVersion) return;
            _plan = plan;
            _planVersion = plan != null ? plan.Version : -1;
            var keep = new List<DiningRoom>();
            if (plan != null)
            {
                foreach (var site in plan.DiningRooms)
                {
                    DiningRoom room = null;
                    foreach (var r in _rooms)
                        if (ReferenceEquals(r.Site, site))
                            room = r;
                    room ??= new DiningRoom(site);
                    room.Enlarge(site.Spec.Seats + site.Added.Seats);
                    keep.Add(room);
                }
            }

            _rooms.Clear();
            _rooms.AddRange(keep);
        }
    }
}
