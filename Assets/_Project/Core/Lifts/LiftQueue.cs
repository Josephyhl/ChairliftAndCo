using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>One guest waiting in a lift's queue and when they joined it.</summary>
    public readonly struct QueuedGuest
    {
        public QueuedGuest(int guestId, double joinedSeconds)
        {
            GuestId = guestId;
            JoinedSeconds = joinedSeconds;
        }

        public int GuestId { get; }
        public double JoinedSeconds { get; }
    }

    /// <summary>
    /// The boarding queue at a lift's lower station (Step 5.7): first in, first out. Guests join at the back
    /// and board from the front, so nobody boards before anyone who joined earlier; a guest is in the queue
    /// at most once. Keeps the waits of everyone who boarded (for the panel and, in M6, wait estimates).
    /// </summary>
    public sealed partial class LiftQueue
    {
        readonly List<QueuedGuest> _line = new List<QueuedGuest>();
        readonly HashSet<int> _waiting = new HashSet<int>();
        int _head; // index of the front in _line; the part before it has boarded

        /// <summary>Guests waiting now.</summary>
        public int Count => _line.Count - _head;

        /// <summary>The guest <paramref name="index"/> places from the front (0 = next to board).</summary>
        public QueuedGuest this[int index]
        {
            get
            {
                if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index), index, "No guest at that place in the queue.");
                return _line[_head + index];
            }
        }

        public int TotalJoined { get; private set; }
        public int TotalBoarded { get; private set; }

        /// <summary>Sum of the waits of everyone who boarded, seconds.</summary>
        public double TotalWaitSeconds { get; private set; }

        /// <summary>Longest wait of anyone who boarded, seconds.</summary>
        public double LongestWaitSeconds { get; private set; }

        /// <summary>Mean wait of everyone who boarded (0 before the first).</summary>
        public double MeanWaitSeconds => TotalBoarded > 0 ? TotalWaitSeconds / TotalBoarded : 0.0;

        public bool Contains(int guestId) => _waiting.Contains(guestId);

        /// <summary>Places from the front (0 = next to board), or −1 when not in the queue.</summary>
        public int PositionOf(int guestId)
        {
            if (!_waiting.Contains(guestId)) return -1;
            for (int i = _head; i < _line.Count; i++)
                if (_line[i].GuestId == guestId) return i - _head;
            return -1;
        }

        /// <summary>How long the guest at the front has waited at <paramref name="seconds"/> (0 when empty).</summary>
        public double FrontWaitSeconds(double seconds) => Count > 0 ? Math.Max(0.0, seconds - _line[_head].JoinedSeconds) : 0.0;

        /// <summary>Joins <paramref name="guestId"/> at the back; false (nothing changes) when already queued.</summary>
        public bool Join(int guestId, double seconds)
        {
            if (guestId <= 0) throw new ArgumentOutOfRangeException(nameof(guestId), guestId, "Guest ids start at 1.");
            if (!_waiting.Add(guestId)) return false;
            _line.Add(new QueuedGuest(guestId, seconds));
            TotalJoined++;
            return true;
        }

        /// <summary>Takes the guest out of the queue without boarding (closures, M6.8); false when not queued.</summary>
        public bool Leave(int guestId)
        {
            int at = PositionOf(guestId);
            if (at < 0) return false;
            _line.RemoveAt(_head + at);
            _waiting.Remove(guestId);
            return true;
        }

        /// <summary>
        /// Takes up to <paramref name="max"/> guests from the front at <paramref name="seconds"/>, in queue order,
        /// adding their ids to <paramref name="into"/>; returns how many.
        /// </summary>
        public int TakeFront(int max, double seconds, List<int> into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            int n = Math.Min(Math.Max(0, max), Count);
            for (int i = 0; i < n; i++)
            {
                var q = _line[_head++];
                _waiting.Remove(q.GuestId);
                double wait = Math.Max(0.0, seconds - q.JoinedSeconds);
                TotalWaitSeconds += wait;
                if (wait > LongestWaitSeconds) LongestWaitSeconds = wait;
                TotalBoarded++;
                into.Add(q.GuestId);
            }

            if (_head > 64 && _head * 2 > _line.Count)
            {
                _line.RemoveRange(0, _head);
                _head = 0;
            }

            return n;
        }

        /// <summary>A new operating day (Step 8.3): nobody in line and the day's figures at zero.</summary>
        public void StartDay()
        {
            Clear();
            TotalJoined = TotalBoarded = 0;
            TotalWaitSeconds = LongestWaitSeconds = 0.0;
        }

        /// <summary>Takes everyone out (the lift was removed); their ids go to <paramref name="into"/> in queue order.</summary>
        public void Clear(List<int> into = null)
        {
            for (int i = _head; i < _line.Count; i++) into?.Add(_line[i].GuestId);
            _line.Clear();
            _waiting.Clear();
            _head = 0;
        }
    }
}
