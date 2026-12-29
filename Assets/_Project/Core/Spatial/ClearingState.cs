using System;
using System.Linq;

namespace ChairliftCo.Core.Spatial
{
    /// <summary>
    /// Ground on which the trees were felled for good (Step 12.3). Kept by itself, since a clearing outlives the trail or lift it was cut
    /// for; the forest around it grows from its seed again.
    /// </summary>
    [Serializable]
    public struct ClearingState
    {
        public ClearingShape Shape;
        public string Name;

        /// <summary>East and north: two corners of a rectangle, both ends of a line, or all points of a path.</summary>
        public (double, double)[] Points;

        public double WidthMeters, FeatherMeters;

        public static ClearingState Of(ExclusionZone zone)
        {
            var bounds = zone.Bounds;
            return new ClearingState
            {
                Shape = zone.IsPath ? ClearingShape.Path : zone.IsCorridor ? ClearingShape.Line : ClearingShape.Rectangle,
                Name = zone.Name,
                WidthMeters = zone.WidthMeters,
                FeatherMeters = zone.FeatherMeters,
                Points = zone.IsPath ? zone.PathPoints.Select(p => (p.East, p.North)).ToArray()
                    : zone.IsCorridor ? new[] { (zone.Start.East, zone.Start.North), (zone.End.East, zone.End.North) }
                    : new[] { (bounds.MinEast, bounds.MinNorth), (bounds.MaxEast, bounds.MaxNorth) },
            };
        }

        public ExclusionZone ToZone()
        {
            var points = Points.Select(p => new MapPoint(p.Item1, p.Item2)).ToArray();
            return Shape switch
            {
                ClearingShape.Path => ExclusionZone.Path(Name, ExclusionKind.Clearing, points, WidthMeters, FeatherMeters),
                ClearingShape.Line => ExclusionZone.Corridor(Name, ExclusionKind.Clearing, points[0], points[1], WidthMeters, FeatherMeters),
                _ => ExclusionZone.Rect(Name, ExclusionKind.Clearing, new MapRect(points[0].East, points[0].North, points[1].East, points[1].North), FeatherMeters),
            };
        }
    }

    public enum ClearingShape
    {
        Rectangle,
        Line,
        Path,
    }
}
