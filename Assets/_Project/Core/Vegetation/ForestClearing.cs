using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Vegetation
{
    /// <summary>
    /// Which placed trees a hard-edged clearing removes (Step 3.6). A clearing with no feather sets the
    /// tree factor of <see cref="ExclusionMask.TreeFactorAt"/> to 0 within the clearance of its edge and
    /// leaves it 1 elsewhere, and placement only ever removes trees for a lower factor; so removing these
    /// trees from a forest gives exactly the forest <see cref="ForestLayout.Generate"/> would place with
    /// the clearing added, without placing it again.
    /// </summary>
    public static class ForestClearing
    {
        /// <summary>
        /// Indices (ascending) of the trees within <paramref name="clearanceMeters"/> of the zone's edge or
        /// inside it. Clears and fills <paramref name="result"/>; allocates nothing once it has grown.
        /// </summary>
        public static void FindCleared(IReadOnlyList<PlacedTree> trees, ExclusionZone zone, double clearanceMeters, List<int> result)
        {
            if (trees == null) throw new ArgumentNullException(nameof(trees));
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (zone.FeatherMeters != 0.0) throw new ArgumentException("Only hard-edged clearings (no feather) remove an exact set of trees.", nameof(zone));
            if (!(clearanceMeters >= 0.0)) throw new ArgumentOutOfRangeException(nameof(clearanceMeters), clearanceMeters, "Must be ≥ 0.");
            result.Clear();
            for (int i = 0; i < trees.Count; i++)
            {
                // Same test as TreeFactorAt with no feather: distance − clearance ≤ 0 means factor 0.
                if (zone.DistanceTo(trees[i].Position, clearanceMeters) - clearanceMeters <= 0.0) result.Add(i);
            }
        }

        /// <summary>
        /// The same set for a path clearing of <paramref name="widthMeters"/> along <paramref name="path"/>
        /// (as <see cref="ExclusionZone.Path"/> would make it), without creating the zone: for previews.
        /// </summary>
        public static void FindCleared(IReadOnlyList<PlacedTree> trees, IReadOnlyList<MapPoint> path, double widthMeters, double clearanceMeters, List<int> result)
        {
            if (trees == null) throw new ArgumentNullException(nameof(trees));
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (!(clearanceMeters >= 0.0)) throw new ArgumentOutOfRangeException(nameof(clearanceMeters), clearanceMeters, "Must be ≥ 0.");
            result.Clear();
            if (path.Count == 0) return;
            double half = 0.5 * widthMeters;
            var bounds = ExclusionZone.PathBounds(path, half);
            for (int i = 0; i < trees.Count; i++)
            {
                if (ExclusionZone.PathEdgeDistance(path, bounds, half, trees[i].Position, clearanceMeters) - clearanceMeters <= 0.0) result.Add(i);
            }
        }
    }
}
