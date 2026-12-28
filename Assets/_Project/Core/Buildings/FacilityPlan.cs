using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>A placed facility footprint (Step 7.1): a stable id, a name ("Restaurant 2") and where it stands.</summary>
    public sealed class FacilitySite
    {
        public FacilitySite(int id, string name, FacilityFootprint footprint)
        {
            if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id), "Ids start at 1.");
            Id = id;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Footprint = footprint;
        }

        public int Id { get; }
        public string Name { get; }
        public FacilityFootprint Footprint { get; }
        public FacilityKind Kind => Footprint.Kind;
    }

    /// <summary>
    /// The facility footprints placed so far (Step 7.1), in placing order. Ids are never reused; names count each kind
    /// ("Lodge 1", "Lodge 2") and are not reused either. Placing only records the footprint: checks of ground, overlap
    /// and entrances come with Step 7.2, buildings and services with 7.3 onwards.
    /// </summary>
    public sealed class FacilityPlan
    {
        readonly List<FacilitySite> _sites = new List<FacilitySite>();
        readonly int[] _named = new int[FacilityCatalog.Count];
        int _nextId = 1;

        public IReadOnlyList<FacilitySite> Sites => _sites;
        public int Count => _sites.Count;

        /// <summary>Changes whenever a footprint is placed or removed.</summary>
        public int Version { get; private set; }

        public FacilitySite Place(FacilityFootprint footprint)
        {
            if (footprint.Spec == null) throw new ArgumentException("The footprint has no facility.", nameof(footprint));
            int kind = (int)footprint.Kind;
            var site = new FacilitySite(_nextId++, footprint.Spec.Name + " " + ++_named[kind], footprint);
            _sites.Add(site);
            Version++;
            return site;
        }

        public FacilitySite Find(int id)
        {
            foreach (var s in _sites)
                if (s.Id == id)
                    return s;
            return null;
        }

        /// <summary>The latest placed footprint whose body contains the point; null if none.</summary>
        public FacilitySite SiteAt(MapPoint point)
        {
            for (int i = _sites.Count - 1; i >= 0; i--)
                if (_sites[i].Footprint.Contains(point))
                    return _sites[i];
            return null;
        }

        public bool Remove(int id)
        {
            for (int i = 0; i < _sites.Count; i++)
            {
                if (_sites[i].Id != id) continue;
                _sites.RemoveAt(i);
                Version++;
                return true;
            }

            return false;
        }

        /// <summary>Removes the latest placed footprint and returns it; null when there is none.</summary>
        public FacilitySite RemoveLast()
        {
            if (_sites.Count == 0) return null;
            var last = _sites[_sites.Count - 1];
            _sites.RemoveAt(_sites.Count - 1);
            Version++;
            return last;
        }

        public int CountOf(FacilityKind kind)
        {
            int n = 0;
            foreach (var s in _sites)
                if (s.Kind == kind)
                    n++;
            return n;
        }
    }

    /// <summary>
    /// What the facility tool will place next (Step 7.1): a kind and a facing, kept between placements so a row of
    /// facilities can face the same way. Starts with the lodge facing south (downhill on the generated maps).
    /// </summary>
    public sealed class FacilityDraft
    {
        public const double DefaultFacingDegrees = 180.0;

        public FacilityDraft(FacilityKind kind = FacilityKind.Lodge, double facingDegrees = DefaultFacingDegrees)
        {
            FacilityCatalog.Get(kind);
            Kind = kind;
            FacingDegrees = FacilityFootprint.NormalizeDegrees(facingDegrees);
        }

        public FacilityKind Kind { get; private set; }
        public FacilitySpec Spec => FacilityCatalog.Get(Kind);
        public double FacingDegrees { get; private set; }

        /// <summary>Changes whenever the kind or facing changes.</summary>
        public int Version { get; private set; }

        /// <summary>The next (or, for negative steps, previous) kind in the catalog, wrapping around.</summary>
        public void CycleKind(int step = 1)
        {
            int n = FacilityCatalog.Count;
            Kind = (FacilityKind)((((int)Kind + step) % n + n) % n);
            Version++;
        }

        public void SetKind(FacilityKind kind)
        {
            FacilityCatalog.Get(kind);
            if (kind == Kind) return;
            Kind = kind;
            Version++;
        }

        /// <summary>Turns by <paramref name="steps"/> × 15° (positive clockwise).</summary>
        public void Rotate(int steps)
        {
            if (steps == 0) return;
            FacingDegrees = FacilityFootprint.NormalizeDegrees(FacingDegrees + steps * FacilityFootprint.RotationStepDegrees);
            Version++;
        }

        public void SetFacing(double degrees)
        {
            double d = FacilityFootprint.NormalizeDegrees(degrees);
            if (d == FacingDegrees) return;
            FacingDegrees = d;
            Version++;
        }

        /// <summary>The footprint this draft would place at <paramref name="center"/>.</summary>
        public FacilityFootprint At(MapPoint center) => new FacilityFootprint(Spec, center, FacingDegrees);

        /// <summary>
        /// The footprint this draft would place at <paramref name="center"/> on a map with a reserved base: a parking lot
        /// anywhere over the place reserved for it takes exactly that place, its gate toward the square by the lodge (owner A12).
        /// </summary>
        public FacilityFootprint At(MapPoint center, BaseSite site) =>
            Kind == FacilityKind.ParkingLot && site != null && site.ParkingLot.Contains(center)
                ? new FacilityFootprint(Spec, site.ParkingLot.Center, ReservedLotFacingDegrees)
                : At(center);

        /// <summary>East: the reserved lot lies west of the square.</summary>
        public const double ReservedLotFacingDegrees = 90.0;
    }
}
