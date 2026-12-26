using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Trails
{
    /// <summary>
    /// A trail the player confirmed (Step 3.6): its control points, smoothed centerline and width, frozen
    /// at confirmation, the clearing that removed its trees, its profile (3.7) and difficulty (3.8). Cost,
    /// removal and graph edges join it in 3.9 and M6.
    /// </summary>
    public sealed class BuiltTrail
    {
        public BuiltTrail(int id, IReadOnlyList<MapPoint> controlPoints, IReadOnlyList<MapPoint> centerline, double widthMeters, ExclusionZone clearing, int treesCleared, TrailProfile profile = default, DifficultyRating difficulty = default)
        {
            if (controlPoints == null) throw new ArgumentNullException(nameof(controlPoints));
            if (centerline == null) throw new ArgumentNullException(nameof(centerline));
            if (centerline.Count < 2) throw new ArgumentException("A built trail needs a centerline of at least two points.", nameof(centerline));
            Id = id;
            ControlPoints = Copy(controlPoints);
            Centerline = Copy(centerline);
            WidthMeters = widthMeters;
            Clearing = clearing;
            TreesCleared = treesCleared;
            Profile = profile;
            Difficulty = difficulty;
        }

        public int Id { get; }
        public string Name => ClearingName(Id);
        public IReadOnlyList<MapPoint> ControlPoints { get; }
        public IReadOnlyList<MapPoint> Centerline { get; }
        public double WidthMeters { get; }

        /// <summary>The hard-edged path clearing (kind <see cref="ExclusionKind.Clearing"/>) along the centerline.</summary>
        public ExclusionZone Clearing { get; }

        public int TreesCleared { get; }

        /// <summary>Length, drop and pitch at confirmation.</summary>
        public TrailProfile Profile { get; }

        /// <summary>Difficulty at confirmation, with its deciding factor.</summary>
        public DifficultyRating Difficulty { get; }

        /// <summary>Name of a trail's clearing (and the land it shows as when inspected).</summary>
        public static string ClearingName(int id) => "Trail " + id;

        static MapPoint[] Copy(IReadOnlyList<MapPoint> points)
        {
            var copy = new MapPoint[points.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = points[i];
            return copy;
        }
    }
}
