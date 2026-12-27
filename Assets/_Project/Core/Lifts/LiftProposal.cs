using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>
    /// A chairlift being proposed (Step 4.1): plain data — the lower and upper terminal points, placed in
    /// that order. Nothing in the world changes because of it; later steps confirm it into a built lift.
    /// </summary>
    public sealed class LiftProposal
    {
        MapPoint _lower, _upper;

        public LiftProposal(MapFrame frame)
        {
            Frame = frame ?? throw new ArgumentNullException(nameof(frame));
        }

        public MapFrame Frame { get; }

        public bool HasLower { get; private set; }
        public bool HasUpper { get; private set; }

        /// <summary>Both terminals placed.</summary>
        public bool IsComplete => HasLower && HasUpper;

        public bool IsEmpty => !HasLower;

        /// <summary>Terminals placed: 0, 1 (lower) or 2.</summary>
        public int Count => (HasLower ? 1 : 0) + (HasUpper ? 1 : 0);

        public MapPoint Lower => HasLower ? _lower : throw new InvalidOperationException("No lower terminal yet.");
        public MapPoint Upper => HasUpper ? _upper : throw new InvalidOperationException("No upper terminal yet.");

        /// <summary>Changes whenever a terminal is placed, moved or removed.</summary>
        public int Version { get; private set; }

        /// <summary>The terminal the next placement sets (lower, then upper); null when complete.</summary>
        public TerminalEnd? Next => !HasLower ? TerminalEnd.Lower : !HasUpper ? TerminalEnd.Upper : (TerminalEnd?)null;

        /// <summary>Places the next terminal. False (nothing changed) when complete or off the map.</summary>
        public bool Place(MapPoint point)
        {
            var next = Next;
            if (!next.HasValue || !Frame.Contains(point)) return false;
            if (next == TerminalEnd.Lower)
            {
                _lower = point;
                HasLower = true;
            }
            else
            {
                _upper = point;
                HasUpper = true;
            }

            Version++;
            return true;
        }

        /// <summary>Moves a placed terminal. False (nothing changed) if it is not placed or the point is off the map.</summary>
        public bool Move(TerminalEnd end, MapPoint point)
        {
            if (!Frame.Contains(point)) return false;
            if (end == TerminalEnd.Lower)
            {
                if (!HasLower) return false;
                if (_lower.Equals(point)) return true;
                _lower = point;
            }
            else
            {
                if (!HasUpper) return false;
                if (_upper.Equals(point)) return true;
                _upper = point;
            }

            Version++;
            return true;
        }

        public MapPoint PointOf(TerminalEnd end) => end == TerminalEnd.Lower ? Lower : Upper;
        public bool Has(TerminalEnd end) => end == TerminalEnd.Lower ? HasLower : HasUpper;

        /// <summary>Removes the most recently placed terminal (upper, then lower). False if empty.</summary>
        public bool RemoveLast()
        {
            if (HasUpper) HasUpper = false;
            else if (HasLower) HasLower = false;
            else return false;
            Version++;
            return true;
        }

        public void Clear()
        {
            if (IsEmpty) return;
            HasLower = HasUpper = false;
            Version++;
        }
    }
}
