using System;
using System.Collections.Generic;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;

namespace ChairliftCo.Core.Vegetation
{
    /// <summary>Where trees may grow and how densely. Slopes are grades (rise / run), not degrees.</summary>
    public sealed class ForestSettings
    {
        /// <summary>Side of the placement cells; at most one tree per cell.</summary>
        public double CellMeters { get; set; } = 8.0;

        /// <summary>A tree sits in the middle (1 − 2 × margin) of its cell, so trees are at least 2 × margin × cell apart.</summary>
        public double CellMargin { get; set; } = 0.15;

        /// <summary>Chance of a tree in a cell where nothing limits growth.</summary>
        public double MaxDensity { get; set; } = 0.92;

        /// <summary>Full density up to this grade (0.40 ≈ 21.8°) …</summary>
        public double FullDensityGrade { get; set; } = 0.40;

        /// <summary>… fading to no trees at this grade (0.60 ≈ 31°, below the 32° rock threshold).</summary>
        public double NoTreesGrade { get; set; } = 0.60;

        /// <summary>Full density up to this elevation …</summary>
        public double FullDensityBelowMeters { get; set; } = 720.0;

        /// <summary>… thinning to the treeline, above which nothing grows.</summary>
        public double TreelineMeters { get; set; } = 860.0;

        /// <summary>Size of groves and open meadows (value-noise lattice spacing).</summary>
        public double PatchWavelengthMeters { get; set; } = 240.0;

        /// <summary>Roughly the share of growable land inside groves (0–1).</summary>
        public double PatchCover { get; set; } = 0.5;

        /// <summary>Size of the smaller lobes, bays and islands that break up grove edges (second noise layer).</summary>
        public double PatchDetailWavelengthMeters { get; set; } = 70.0;

        /// <summary>Weight of the detail layer against the large groves (0–1).</summary>
        public double PatchDetailWeight { get; set; } = 0.4;

        /// <summary>Half-width of the grove edge in noise units: small gives dense groves with clean meadows between.</summary>
        public double GroveEdgeSoftness { get; set; } = 0.08;

        /// <summary>Window over which the slope at a tree is measured (as the slope overlay).</summary>
        public double SlopeWindowMeters { get; set; } = 8.0;

        /// <summary>No trunk this close to an exclusion zone, so no canopy overhangs it.</summary>
        public double ExclusionClearanceMeters { get; set; } = 4.0;

        internal void Validate()
        {
            if (!(CellMeters >= 4.0 && CellMeters <= 100.0)) throw new ArgumentOutOfRangeException(nameof(CellMeters), CellMeters, "Must be 4–100 m.");
            if (!(CellMargin >= 0.0 && CellMargin < 0.5)) throw new ArgumentOutOfRangeException(nameof(CellMargin), CellMargin, "Must be in [0, 0.5).");
            if (!(MaxDensity >= 0.0 && MaxDensity <= 1.0)) throw new ArgumentOutOfRangeException(nameof(MaxDensity), MaxDensity, "Must be 0–1.");
            if (!(FullDensityGrade >= 0.0 && FullDensityGrade < NoTreesGrade)) throw new ArgumentOutOfRangeException(nameof(FullDensityGrade), FullDensityGrade, "Must be ≥ 0 and below NoTreesGrade.");
            if (!(FullDensityBelowMeters < TreelineMeters)) throw new ArgumentOutOfRangeException(nameof(FullDensityBelowMeters), FullDensityBelowMeters, "Must be below the treeline.");
            if (!(PatchWavelengthMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(PatchWavelengthMeters), PatchWavelengthMeters, "Must be positive.");
            if (!(PatchCover >= 0.0 && PatchCover <= 1.0)) throw new ArgumentOutOfRangeException(nameof(PatchCover), PatchCover, "Must be 0–1.");
            if (!(PatchDetailWavelengthMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(PatchDetailWavelengthMeters), PatchDetailWavelengthMeters, "Must be positive.");
            if (!(PatchDetailWeight >= 0.0 && PatchDetailWeight <= 1.0)) throw new ArgumentOutOfRangeException(nameof(PatchDetailWeight), PatchDetailWeight, "Must be 0–1.");
            if (!(GroveEdgeSoftness > 0.0 && GroveEdgeSoftness <= 1.0)) throw new ArgumentOutOfRangeException(nameof(GroveEdgeSoftness), GroveEdgeSoftness, "Must be in (0, 1].");
            if (!(SlopeWindowMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(SlopeWindowMeters), SlopeWindowMeters, "Must be positive.");
            if (!(ExclusionClearanceMeters >= 0.0 && ExclusionClearanceMeters <= 20.0)) throw new ArgumentOutOfRangeException(nameof(ExclusionClearanceMeters), ExclusionClearanceMeters, "Must be 0–20 m.");
        }
    }

    /// <summary>One placed tree.</summary>
    public readonly struct PlacedTree
    {
        public PlacedTree(MapPoint position, double elevationMeters, int variant, double yawDegrees, double scale)
        {
            Position = position;
            ElevationMeters = elevationMeters;
            Variant = variant;
            YawDegrees = yawDegrees;
            Scale = scale;
        }

        public MapPoint Position { get; }

        /// <summary>Terrain height at <see cref="Position"/> (on the rendered triangles).</summary>
        public double ElevationMeters { get; }

        /// <summary>Index into <see cref="ConiferGenerator.StandardVariations"/>.</summary>
        public int Variant { get; }

        public double YawDegrees { get; }
        public double Scale { get; }
    }

    /// <summary>
    /// Places trees from the seed: one candidate per cell of a square grid at a random point in the cell's
    /// middle, kept with a probability set by slope, elevation and grove patches. Uses only IEEE-exact
    /// arithmetic (no trig or exp), the terrain's own height interpolation and the
    /// <see cref="RandomStreams.Forest"/> stream, so a seed gives the same trees bit for bit on every
    /// runtime. Every cell draws the same number of random values whether or not it gets a tree, so a
    /// local change (e.g. terrain edited later) never shifts trees elsewhere. An
    /// <see cref="ExclusionMask"/> scales the keep probability, so clearings and protected sites only ever
    /// remove trees from the unmasked forest.
    /// </summary>
    public static class ForestLayout
    {
        /// <summary>Increase when the placement rule changes on purpose (and update the golden checksum).</summary>
        public const int Version = 3; // 2: denser forest for the M2 gate (10 m cells, 0.9, 65 % groves); 3: ski-area look — dense groves with clean meadows (8 m cells, two-scale groves, sharp edges, 50 %)

        public static IReadOnlyList<PlacedTree> Generate(TerrainQuery query, int seed, ForestSettings settings = null, ExclusionMask exclusions = null)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            settings ??= new ForestSettings();
            settings.Validate();

            var frame = query.Field.Frame;
            double size = frame.SizeMeters;
            int cells = (int)Math.Floor(size / settings.CellMeters);
            double cell = settings.CellMeters;
            double margin = settings.CellMargin;
            double halfWindow = 0.5 * settings.SlopeWindowMeters;

            var random = DeterministicRandom.ForStream(seed, RandomStreams.Forest);
            var patches = new ValueNoise(random.NextULong());
            var patchDetail = new ValueNoise(random.NextULong());
            double minElevation = double.MaxValue;
            for (int i = 0; i < query.Field.SampleCount; i++) minElevation = Math.Min(minElevation, query.Field.GetAtIndex(i));

            var trees = new List<PlacedTree>();
            for (int row = 0; row < cells; row++)
            for (int column = 0; column < cells; column++)
            {
                // Fixed draws per cell: position (2), keep (1), form (1), pair (1), yaw (1), scale (1).
                double east = (column + margin + (1.0 - 2.0 * margin) * random.NextDouble()) * cell;
                double north = (row + margin + (1.0 - 2.0 * margin) * random.NextDouble()) * cell;
                double keep = random.NextDouble();
                double formRoll = random.NextDouble();
                double pairRoll = random.NextDouble();
                double yaw = 360.0 * random.NextDouble();
                double scale = 0.8 + 0.4 * random.NextDouble();

                // Slope is measured over a window that must stay on the map.
                if (east < halfWindow || north < halfWindow || east > size - halfWindow || north > size - halfWindow) continue;

                var point = new MapPoint(east, north);
                double elevation = query.HeightAt(point);
                double grade = query.SlopeAt(point, settings.SlopeWindowMeters).Grade;
                double patch = (1.0 - settings.PatchDetailWeight) * patches.Sample(east / settings.PatchWavelengthMeters, north / settings.PatchWavelengthMeters)
                    + settings.PatchDetailWeight * patchDetail.Sample(east / settings.PatchDetailWavelengthMeters, north / settings.PatchDetailWavelengthMeters);
                double density = DensityAt(settings, grade, elevation, patch);
                if (exclusions != null && density > 0.0) density *= exclusions.TreeFactorAt(point, settings.ExclusionClearanceMeters);
                if (!(keep < density)) continue;

                var form = PickForm(formRoll, (elevation - minElevation) / (settings.TreelineMeters - minElevation));
                int variant = (int)form + 3 * (pairRoll < 0.5 ? 0 : 1);
                trees.Add(new PlacedTree(point, elevation, variant, yaw, scale));
            }

            return trees;
        }

        /// <summary>
        /// Chance (0–1) of a tree: <see cref="ForestSettings.MaxDensity"/> × slope factor × elevation factor
        /// × grove factor, each a smoothstep between its limits. <paramref name="patch"/> is grove noise in [−1, 1].
        /// </summary>
        public static double DensityAt(ForestSettings settings, double grade, double elevationMeters, double patch)
        {
            double slope = 1.0 - SmoothStep(settings.FullDensityGrade, settings.NoTreesGrade, grade);
            double height = 1.0 - SmoothStep(settings.FullDensityBelowMeters, settings.TreelineMeters, elevationMeters);
            // Patch noise is roughly symmetric around 0; shift it so about PatchCover of the land is in groves.
            double edge = 1.0 - 2.0 * settings.PatchCover;
            double grove = SmoothStep(edge - settings.GroveEdgeSoftness, edge + settings.GroveEdgeSoftness, patch);
            return settings.MaxDensity * slope * height * grove;
        }

        /// <summary>Low trees are mostly broad, mid-slope slender, near the treeline windswept.</summary>
        static ConiferForm PickForm(double roll, double heightFraction)
        {
            double t = heightFraction < 0.0 ? 0.0 : heightFraction > 1.0 ? 1.0 : heightFraction;
            double windswept = 0.05 + 0.75 * t * t;
            double broad = (1.0 - windswept) * (0.6 - 0.4 * t);
            if (roll < windswept) return ConiferForm.Windswept;
            if (roll < windswept + broad) return ConiferForm.Broad;
            return ConiferForm.Slender;
        }

        /// <summary>FNV-1a 64 over every tree's position, elevation, variant, yaw and scale bits.</summary>
        public static ulong ComputeChecksum(IReadOnlyList<PlacedTree> trees)
        {
            ulong hash = 14695981039346656037UL;
            void Add(ulong value)
            {
                for (int i = 0; i < 8; i++)
                {
                    hash ^= (value >> (8 * i)) & 0xFF;
                    hash *= 1099511628211UL;
                }
            }

            foreach (var t in trees)
            {
                Add((ulong)BitConverter.DoubleToInt64Bits(t.Position.East));
                Add((ulong)BitConverter.DoubleToInt64Bits(t.Position.North));
                Add((ulong)BitConverter.DoubleToInt64Bits(t.ElevationMeters));
                Add((ulong)t.Variant);
                Add((ulong)BitConverter.DoubleToInt64Bits(t.YawDegrees));
                Add((ulong)BitConverter.DoubleToInt64Bits(t.Scale));
            }

            return hash;
        }

        static double SmoothStep(double edge0, double edge1, double x)
        {
            double t = (x - edge0) / (edge1 - edge0);
            if (t <= 0.0) return 0.0;
            if (t >= 1.0) return 1.0;
            return t * t * (3.0 - 2.0 * t);
        }
    }
}
