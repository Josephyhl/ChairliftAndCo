using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Vegetation
{
    /// <summary>One instanced draw: trees of one variant inside one batch cell.</summary>
    public sealed class TreeBatch
    {
        internal TreeBatch(int variant, int cellColumn, int cellRow, int[] trees)
        {
            Variant = variant;
            CellColumn = cellColumn;
            CellRow = cellRow;
            Trees = trees;
        }

        public int Variant { get; }
        public int CellColumn { get; }
        public int CellRow { get; }

        /// <summary>Indices into the tree list, in placement order.</summary>
        public IReadOnlyList<int> Trees { get; }
    }

    /// <summary>
    /// Groups placed trees into instanced draws (Step 2.7): by square cell, so each draw covers a compact
    /// area that the camera can cull, then by variant, so a draw uses one mesh, split so no draw exceeds
    /// <see cref="MaxInstancesPerDraw"/> (the instanced-drawing limit of one call).
    /// </summary>
    public static class ForestBatching
    {
        public const int MaxInstancesPerDraw = 1023;

        /// <summary>Default batch cell: 4 × 4 cells over the 2 km map.</summary>
        public const double DefaultCellMeters = 500.0;

        /// <summary>
        /// The cell a map of this size is drawn in (Step 13.4): small enough for near and far trees to be told apart, 16 × 16 cells at most, so
        /// that a larger map does not take more draws than a graphics driver likes.
        /// </summary>
        public static double CellMetersFor(double mapSizeMeters) => Math.Max(250.0, mapSizeMeters / 16.0);

        public static IReadOnlyList<TreeBatch> Group(IReadOnlyList<PlacedTree> trees, double cellMeters = DefaultCellMeters, int maxPerDraw = MaxInstancesPerDraw)
        {
            if (trees == null) throw new ArgumentNullException(nameof(trees));
            if (!(cellMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(cellMeters), cellMeters, "Must be positive.");
            if (maxPerDraw < 1) throw new ArgumentOutOfRangeException(nameof(maxPerDraw), maxPerDraw, "Must be at least 1.");

            var groups = new SortedDictionary<(int row, int column, int variant), List<int>>();
            for (int i = 0; i < trees.Count; i++)
            {
                var t = trees[i];
                var key = ((int)Math.Floor(t.Position.North / cellMeters), (int)Math.Floor(t.Position.East / cellMeters), t.Variant);
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<int>();
                list.Add(i);
            }

            var batches = new List<TreeBatch>();
            foreach (var pair in groups)
            {
                var list = pair.Value;
                for (int start = 0; start < list.Count; start += maxPerDraw)
                {
                    int count = Math.Min(maxPerDraw, list.Count - start);
                    batches.Add(new TreeBatch(pair.Key.variant, pair.Key.column, pair.Key.row, list.GetRange(start, count).ToArray()));
                }
            }

            return batches;
        }
    }
}
