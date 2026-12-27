using System;
using System.Collections.Generic;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Vegetation;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>One boulder or crag: where it stands and how it is turned and sized.</summary>
    public readonly struct PlacedRock
    {
        public PlacedRock(MapPoint position, double elevationMeters, int variant, double yawDegrees, double radiusMeters, double slopeEast, double slopeNorth)
        {
            Position = position;
            ElevationMeters = elevationMeters;
            Variant = variant;
            YawDegrees = yawDegrees;
            RadiusMeters = radiusMeters;
            SlopeEast = slopeEast;
            SlopeNorth = slopeNorth;
        }

        public MapPoint Position { get; }

        /// <summary>Ground elevation at the rock's center.</summary>
        public double ElevationMeters { get; }

        public int Variant { get; }
        public double YawDegrees { get; }

        /// <summary>Half its width.</summary>
        public double RadiusMeters { get; }

        /// <summary>Slope of the ground under it (rise per meter east and north).</summary>
        public double SlopeEast { get; }
        public double SlopeNorth { get; }
    }

    /// <summary>
    /// Rock outcrops breaking through the snow (art pass 2, owner A7): small groups of crags where the mountain is
    /// steep or sharply convex, each with a few boulders fallen below it. They keep off everything the exclusion mask
    /// keeps free (trails, lift lines, starter sites) and off trees. Cosmetic: slopes, routing, costs and trees never
    /// depend on them, and they use their own random stream.
    /// </summary>
    public static class RockOutcrops
    {
        public const int VariantCount = 6;

        /// <summary>One group at most per cell of this size.</summary>
        const double CellMeters = 34.0;

        /// <summary>Grade where groups start to appear, and where they are as common as they get.</summary>
        const double FromGrade = 0.34, FullGrade = 0.62;
        const double MostGroups = 0.72;

        /// <summary>Clear ground kept between a rock's edge and an excluded zone.</summary>
        public const double ClearanceMeters = 3.0;

        public static List<PlacedRock> Generate(TerrainQuery query, int seed, ExclusionMask exclusions, IReadOnlyList<PlacedTree> trees)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            var rocks = new List<PlacedRock>();
            var treeCells = new Dictionary<(int, int), List<MapPoint>>();
            if (trees != null)
            {
                foreach (var tree in trees)
                {
                    var key = TreeCell(tree.Position);
                    if (!treeCells.TryGetValue(key, out var list)) treeCells[key] = list = new List<MapPoint>();
                    list.Add(tree.Position);
                }
            }

            double size = query.Field.Frame.SizeMeters;
            int cells = (int)Math.Floor(size / CellMeters);
            for (int row = 0; row < cells; row++)
            for (int column = 0; column < cells; column++)
            {
                var random = DeterministicRandom.ForItem(seed, RandomStreams.Rocks, (ulong)(row * cells + column));
                var center = new MapPoint((column + random.Range(0.1, 0.9)) * CellMeters, (row + random.Range(0.1, 0.9)) * CellMeters);
                if (Edge(center, size) < 20.0) continue;
                var slope = query.SlopeAt(center, 16.0);
                double convex = Convexity(query, center, 18.0);
                double chance = MostGroups * Smooth((slope.Grade - FromGrade) / (FullGrade - FromGrade)) * (0.45 + 0.55 * Smooth(convex * 9.0 + 0.35))
                    + 0.30 * Smooth((convex - 0.07) / 0.10) * Smooth((slope.Grade - 0.12) / 0.15);
                if (random.NextDouble() >= chance) continue;

                // The crags stand in a row along the contour; boulders lie below them.
                double grade = Math.Max(slope.Grade, 1e-6);
                double downE = -slope.GradientEast / grade, downN = -slope.GradientNorth / grade;
                int crags = random.Range(2, 5), boulders = random.Range(2, 6);
                double reach = random.Range(4.6, 9.5) * (0.75 + 0.5 * Smooth((slope.Grade - 0.35) / 0.3));
                double along = 0.0;
                for (int k = 0; k < crags; k++)
                {
                    double radius = reach * random.Range(0.55, 1.0) * (k == 0 ? 1.0 : 0.8);
                    double side = k == 0 ? 0.0 : (k % 2 == 0 ? along : -along);
                    if (k % 2 == 0) along += radius * random.Range(0.9, 1.4);
                    double below = random.Range(-0.5, 0.5) * radius;
                    TryAdd(new MapPoint(center.East - downN * side + downE * below, center.North + downE * side + downN * below), radius, random);
                }

                for (int k = 0; k < boulders; k++)
                {
                    double side = random.Range(-1.4, 1.4) * reach, below = random.Range(1.0, 3.6) * reach;
                    TryAdd(new MapPoint(center.East - downN * side + downE * below, center.North + downE * side + downN * below), random.Range(0.6, 1.9), random);
                }
            }

            return rocks;

            void TryAdd(MapPoint p, double radius, DeterministicRandom random)
            {
                int variant = random.Range(0, VariantCount);
                double yaw = random.Range(0.0, 360.0);
                if (Edge(p, size) < radius + 6.0) return;
                if (exclusions != null && exclusions.TreeFactorAt(p, radius + ClearanceMeters) <= 0.0) return;
                if (NearTree(treeCells, p, 0.8 * radius + 1.2)) return;
                var ground = query.SlopeAt(p, Math.Max(8.0, radius));
                rocks.Add(new PlacedRock(p, query.HeightAt(p), variant, yaw, radius, ground.GradientEast, ground.GradientNorth));
            }
        }

        /// <summary>Removes the rocks a new clearing would run into; returns how many.</summary>
        public static int Clear(List<PlacedRock> rocks, ExclusionZone zone)
        {
            if (rocks == null) throw new ArgumentNullException(nameof(rocks));
            return rocks.RemoveAll(r => zone.DistanceTo(r.Position, r.RadiusMeters + ClearanceMeters) <= r.RadiusMeters + ClearanceMeters);
        }

        static double Edge(MapPoint p, double size) => Math.Min(Math.Min(p.East, p.North), Math.Min(size - p.East, size - p.North));

        /// <summary>How far the ground stands above the mean of a ring around it, over the ring's radius (crests positive).</summary>
        static double Convexity(TerrainQuery query, MapPoint p, double r)
        {
            double sum = query.HeightAt(new MapPoint(p.East + r, p.North)) + query.HeightAt(new MapPoint(p.East - r, p.North))
                + query.HeightAt(new MapPoint(p.East, p.North + r)) + query.HeightAt(new MapPoint(p.East, p.North - r));
            return (query.HeightAt(p) - sum / 4.0) / r;
        }

        static double Smooth(double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            return t * t * (3.0 - 2.0 * t);
        }

        const double TreeCellMeters = 10.0;
        static (int, int) TreeCell(MapPoint p) => ((int)(p.East / TreeCellMeters), (int)(p.North / TreeCellMeters));

        static bool NearTree(Dictionary<(int, int), List<MapPoint>> cells, MapPoint p, double distance)
        {
            var (x, y) = TreeCell(p);
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                if (!cells.TryGetValue((x + i, y + j), out var list)) continue;
                foreach (var t in list)
                    if ((t.East - p.East) * (t.East - p.East) + (t.North - p.North) * (t.North - p.North) < distance * distance) return true;
            }

            return false;
        }
    }
}
