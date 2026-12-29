using System;
using System.Collections.Generic;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Snow
{
    /// <summary>Where a stretch of trail is: nothing about it changes while the trail stands.</summary>
    public readonly struct SnowSegment
    {
        internal SnowSegment(int index, double fromMeters, double toMeters, MapPoint middle, double elevationMeters, double slopeDegrees, double exposure, double lengthMeters, double areaSquareMeters)
        {
            Index = index;
            FromMeters = fromMeters;
            ToMeters = toMeters;
            Middle = middle;
            ElevationMeters = elevationMeters;
            SlopeDegrees = slopeDegrees;
            Exposure = exposure;
            LengthMeters = lengthMeters;
            AreaSquareMeters = areaSquareMeters;
        }

        /// <summary>From 0 at the top.</summary>
        public int Index { get; }

        /// <summary>Along the centerline from the trail's start, horizontal: the measure junctions and routes use.</summary>
        public double FromMeters { get; }

        public double ToMeters { get; }
        public MapPoint Middle { get; }
        public double ElevationMeters { get; }
        public double SlopeDegrees { get; }

        /// <summary>How it faces the sun (<see cref="SnowPack.Weather"/>).</summary>
        public double Exposure { get; }

        /// <summary>Along the ground.</summary>
        public double LengthMeters { get; }

        public double AreaSquareMeters { get; }

        /// <summary>How ground of this slope and aspect faces the sun: steep to the south 1, level 0, steep to the north -1.</summary>
        public static double ExposureOf(SlopeSample slope) =>
            slope.HasAspect ? Math.Clamp(-1.8 * Math.Sin(slope.InclinationDegrees * Math.PI / 180.0) * Math.Cos(slope.AspectDegrees * Math.PI / 180.0), -1.0, 1.0) : 0.0;
    }

    /// <summary>The snow of one trail, stretch by stretch from the top (Step 10.1), with who skied it and when it was groomed.</summary>
    public sealed class TrailSnow
    {
        /// <summary>Not groomed yet this winter.</summary>
        public const double Never = -1.0;

        const double SlopeWindowMeters = 20.0;

        readonly SnowSegment[] _segments;
        internal readonly SnowPack[] Packs;
        internal readonly int[] Runs;
        internal readonly double[] GroomedAt;

        /// <summary>How hard the gun of each stretch ran in the last hour, 0–1.</summary>
        internal readonly double[] Making;

        /// <summary>Stretches a snowcat has finished this night.</summary>
        internal readonly bool[] Groomed;

        internal TrailSnow(BuiltTrail trail, TerrainQuery terrain, SnowSettings settings)
        {
            Trail = trail;
            Need = settings.NeedOf(trail.Difficulty.Level);
            var line = trail.Centerline;
            double length = ResortGraph.Length(line);
            int n = Math.Max(1, (int)Math.Round(length / settings.SegmentMeters));
            _segments = new SnowSegment[n];
            Packs = new SnowPack[n];
            Runs = new int[n];
            GroomedAt = new double[n];
            Making = new double[n];
            Groomed = new bool[n];
            Care.Guns = new int[n];
            for (int i = 0; i < n; i++) Care.Guns[i] = trail.InheritedSnowGuns;
            double[] along = new double[n];
            double ground = 0.0;
            for (int i = 0; i < n; i++)
            {
                double a = terrain.HeightAt(ResortGraph.PointAlong(line, length * i / n)), b = terrain.HeightAt(ResortGraph.PointAlong(line, length * (i + 1) / n));
                ground += along[i] = Math.Sqrt(length / n * (length / n) + (a - b) * (a - b));
            }

            // The stretches add up to the surface the trail was quoted with: what it cost to build is what is groomed and covered.
            double surface = trail.Profile.SurfaceLengthMeters > 0.0 ? trail.Profile.SurfaceLengthMeters : ground;
            for (int i = 0; i < n; i++)
            {
                double from = length * i / n, to = length * (i + 1) / n, meters = along[i] * surface / ground;
                var middle = ResortGraph.PointAlong(line, 0.5 * (from + to));
                var slope = terrain.SlopeAt(middle, SlopeWindowMeters);
                _segments[i] = new SnowSegment(i, from, to, middle, terrain.HeightAt(middle), slope.InclinationDegrees, SnowSegment.ExposureOf(slope), meters, meters * trail.WidthMeters);
                GroomedAt[i] = Never;
                AreaSquareMeters += _segments[i].AreaSquareMeters;
            }
        }

        public BuiltTrail Trail { get; }
        public IReadOnlyList<SnowSegment> Segments => _segments;

        /// <summary>What the player has decided about it: guns, targets, grooming, closure.</summary>
        public TrailCare Care { get; internal set; } = new TrailCare();

        /// <summary>What its difficulty asks for.</summary>
        public SnowNeed Need { get; }

        public double AreaSquareMeters { get; }

        /// <summary>The snow of a stretch as it is; a copy.</summary>
        public SnowPack this[int index] => Packs[index];

        /// <summary>Lays this snow on a stretch in place of what is there (a stored game, a trial).</summary>
        public void Put(int index, SnowPack pack) => Packs[index] = pack;

        /// <summary>The hour a stretch was last groomed, or <see cref="Never"/>.</summary>
        public double LastGroomed(int index) => GroomedAt[index];

        /// <summary>Runs over a stretch since the last step of the snow.</summary>
        public int RunsWaiting(int index) => Runs[index];

        public SnowCondition ConditionOf(int index, SnowSettings settings) => Packs[index].Condition(Need.FairCm, settings);

        /// <summary>Whether it had enough snow when that was last looked at, once an hour: below its minimum a trail closes by itself, and opens again (Step 10.9).</summary>
        public bool HasSnowToOpen { get; internal set; }

        /// <summary>Whether guests may ski it.</summary>
        public bool IsOpen => HasSnowToOpen && !Care.Closed;

        /// <summary>The thinnest stretch: what decides whether the trail may open.</summary>
        public double ThinnestCm
        {
            get
            {
                double least = double.PositiveInfinity;
                foreach (var pack in Packs) least = Math.Min(least, pack.DepthCm);
                return least;
            }
        }

        public double DeepestCm
        {
            get
            {
                double most = 0.0;
                foreach (var pack in Packs) most = Math.Max(most, pack.DepthCm);
                return most;
            }
        }

        public double AverageCm
        {
            get
            {
                double sum = 0.0;
                for (int i = 0; i < Packs.Length; i++) sum += Packs[i].DepthCm * _segments[i].AreaSquareMeters;
                return sum / AreaSquareMeters;
            }
        }

        /// <summary>The condition most of the trail has.</summary>
        public SnowCondition MainCondition(SnowSettings settings)
        {
            var area = new double[7];
            for (int i = 0; i < Packs.Length; i++) area[(int)ConditionOf(i, settings)] += _segments[i].AreaSquareMeters;
            int main = 0;
            for (int i = 1; i < area.Length; i++) if (area[i] > area[main]) main = i;
            return (SnowCondition)main;
        }

        /// <summary>Snow in the trail as water, cubic meters.</summary>
        public double WaterCubicMeters(SnowSettings settings)
        {
            double sum = 0.0;
            for (int i = 0; i < Packs.Length; i++) sum += Packs[i].WaterMm(settings) * _segments[i].AreaSquareMeters / 1000.0;
            return sum;
        }

        /// <summary>A guest has skied from one place along the centerline to another: every stretch at least half of which it crossed counts a run.</summary>
        internal void Ski(double fromMeters, double toMeters)
        {
            for (int i = 0; i < _segments.Length; i++)
            {
                double middle = 0.5 * (_segments[i].FromMeters + _segments[i].ToMeters);
                if (middle >= fromMeters && middle < toMeters) Runs[i]++;
            }
        }
    }
}
