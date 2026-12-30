using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// A built facility (Step 7.1 placed, 7.3 built): a stable id, a name ("Restaurant 2"), where it stands, and whether
    /// it came with the inherited resort (the starter lodge: already paid for, never removed).
    /// </summary>
    public sealed partial class FacilitySite
    {
        public FacilitySite(int id, string name, FacilityFootprint footprint, bool starter = false)
        {
            if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id), "Ids start at 1.");
            Id = id;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Footprint = footprint;
            Starter = starter;
        }

        public int Id { get; }
        public string Name { get; }
        public FacilityFootprint Footprint { get; }
        public FacilityKind Kind => Footprint.Kind;
        public FacilitySpec Spec => Footprint.Spec;

        /// <summary>Inherited with the resort: free and kept.</summary>
        public bool Starter { get; }

        /// <summary>Its size, from 1 (Step 8.7); <see cref="FacilityUpgrades"/> raises it.</summary>
        public int Level { get; private set; } = 1;

        /// <summary>Capacity its upgrades added to what its kind starts with.</summary>
        public FacilityCapacity Added { get; private set; }

        /// <summary>Whether it operates today (Step 8.8): what the owner had chosen when the day opened.</summary>
        public bool IsOpen { get; internal set; } = true;

        /// <summary>The owner's choice, in force from the next opening: a closed building serves nobody and costs only its upkeep.</summary>
        public bool OpensNext { get; internal set; } = true;

        internal void Enlarge(FacilityCapacity adds)
        {
            Level++;
            Added += adds;
        }

        /// <summary>The tree clearing of facility <paramref name="id"/>: "Facility 3 site".</summary>
        public static string ClearingName(int id) => "Facility " + id + " site";

        /// <summary>The ground cleared for it: the body and its approach, as one turned strip.</summary>
        public ExclusionZone Clearing => ExclusionZone.Corridor(ClearingName(Id),
            ExclusionKind.Clearing, Footprint.Body.BackCenter, Footprint.ApproachPoint, Footprint.Spec.WidthMeters, 0.0);
    }

    /// <summary>
    /// The facilities so far (Step 7.1), in placing order. Ids are never reused; names count each kind ("Lodge 1",
    /// "Lodge 2") and are not reused either. Since Step 7.3 a site is a built facility; the starter lodge, if any, comes
    /// first under its own name and is never removed.
    /// </summary>
    public sealed partial class FacilityPlan
    {
        readonly List<FacilitySite> _sites = new List<FacilitySite>();
        readonly int[] _named = new int[FacilityCatalog.Count];
        int _nextId = 1;

        public IReadOnlyList<FacilitySite> Sites => _sites;
        public int Count => _sites.Count;

        /// <summary>Changes whenever a footprint is placed or removed, or a facility enlarged, opened or closed.</summary>
        public int Version { get; private set; }

        /// <summary>The id the next facility placed will get.</summary>
        public int PeekId() => _nextId;

        /// <summary>The name the next facility of <paramref name="kind"/> will get: "Restaurant 2".</summary>
        public string NextName(FacilityKind kind) => FacilityCatalog.Get(kind).Name + " " + (_named[(int)kind] + 1);

        public FacilitySite Place(FacilityFootprint footprint)
        {
            if (footprint.Spec == null) throw new ArgumentException("The footprint has no facility.", nameof(footprint));
            int kind = (int)footprint.Kind;
            var site = new FacilitySite(_nextId++, footprint.Spec.Name + " " + ++_named[kind], footprint);
            _sites.Add(site);
            Version++;
            return site;
        }

        /// <summary>Adds an inherited facility under <paramref name="name"/> (Step 7.3): not counted in the kind's names, never removed.</summary>
        public FacilitySite PlaceStarter(FacilityFootprint footprint, string name)
        {
            if (footprint.Spec == null) throw new ArgumentException("The footprint has no facility.", nameof(footprint));
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A starter facility needs a name.", nameof(name));
            var site = new FacilitySite(_nextId++, name, footprint, starter: true);
            _sites.Add(site);
            Version++;
            return site;
        }

        /// <summary>Removes every facility, starter ones included (a new map).</summary>
        public void Clear()
        {
            if (_sites.Count == 0) return;
            _sites.Clear();
            Version++;
        }

        /// <summary>The facilities with a dining room, in placing order.</summary>
        public IEnumerable<FacilitySite> DiningRooms
        {
            get
            {
                foreach (var s in _sites)
                    if (s.Spec.HasDiningRoom)
                        yield return s;
            }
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

        /// <summary>
        /// Why the owner cannot close a facility (Step 8.8), or null: without a ticket window or a parking lot nobody could come in
        /// at all, so the last of each stays open.
        /// </summary>
        public string ClosingBlocker(FacilitySite site)
        {
            if (site == null || !ReferenceEquals(Find(site.Id), site)) return T("it is not in the resort");
            bool tickets = TicketWindows.SellsTickets(site.Spec), parking = site.Kind == FacilityKind.ParkingLot;
            foreach (var s in _sites)
            {
                if (ReferenceEquals(s, site) || !s.OpensNext) continue;
                tickets &= !TicketWindows.SellsTickets(s.Spec);
                parking &= s.Kind != FacilityKind.ParkingLot;
            }

            return tickets ? T("it is the only place that sells tickets") : parking ? T("it is the only parking lot") : null;
        }

        /// <summary>The owner opens or closes a facility from the next opening on; false when that is not possible.</summary>
        public bool SetOpen(FacilitySite site, bool open)
        {
            if (site == null || !ReferenceEquals(Find(site.Id), site) || !open && ClosingBlocker(site) != null) return false;
            site.OpensNext = open;
            return true;
        }

        /// <summary>A day opens: what the owner chose for each facility comes into force.</summary>
        public void OpenDay()
        {
            bool changed = false;
            foreach (var s in _sites)
            {
                changed |= s.IsOpen != s.OpensNext;
                s.IsOpen = s.OpensNext;
            }

            if (changed) Version++;
        }

        /// <summary>Raises a facility by one size (Step 8.7): it stands where it stood, with <paramref name="adds"/> more capacity. Returns it.</summary>
        internal FacilitySite Enlarge(FacilitySite site, FacilityCapacity adds)
        {
            if (!ReferenceEquals(Find(site.Id), site)) throw new ArgumentException(site.Name + " is not in this plan.", nameof(site));
            if (adds.IsNegative) throw new ArgumentOutOfRangeException(nameof(adds), "An upgrade takes nothing away.");
            site.Enlarge(adds);
            Version++;
            return site;
        }

        /// <summary>Removes the facility with this id; false if there is none or it is a starter facility.</summary>
        public bool Remove(int id)
        {
            for (int i = 0; i < _sites.Count; i++)
            {
                if (_sites[i].Id != id) continue;
                if (_sites[i].Starter) return false;
                _sites.RemoveAt(i);
                Version++;
                return true;
            }

            return false;
        }

        /// <summary>Removes the latest placed facility and returns it; null when there is none or only starter ones are left.</summary>
        public FacilitySite RemoveLast()
        {
            if (_sites.Count == 0 || _sites[_sites.Count - 1].Starter) return null;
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
