using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Trails
{
    /// <summary>How a trail centerline meets the protected station sites.</summary>
    public readonly struct TrailSiteReport
    {
        public TrailSiteReport(string blocker, string startsAt, string endsAt)
        {
            Blocker = blocker;
            StartsAt = startsAt;
            EndsAt = endsAt;
        }

        /// <summary>Why the trail cannot be built here ("runs through the Base pad"), or null.</summary>
        public string Blocker { get; }

        /// <summary>The station site the trail starts in (leaving it), or null.</summary>
        public string StartsAt { get; }

        /// <summary>The station site the trail ends in (arriving at it), or null.</summary>
        public string EndsAt { get; }
    }

    /// <summary>
    /// Protected structures (Step 3.9): a trail may start inside a station site (skiing away from it) or end
    /// inside one (arriving at it) but never pass through one. Station sites are the protected rectangle
    /// zones (base pad, top stations); protected corridors such as a lift line may be crossed, the reservoir may not.
    /// </summary>
    public static class TrailSiteCheck
    {
        public static TrailSiteReport Check(IReadOnlyList<MapPoint> centerline, ExclusionMask mask)
        {
            string startsAt = null, endsAt = null;
            if (mask == null || centerline == null || centerline.Count == 0) return new TrailSiteReport(null, null, null);
            int n = centerline.Count;
            foreach (var zone in mask.Zones)
            {
                if (zone.Name == StarterSites.ReservoirZone)
                    foreach (var point in centerline)
                        if (zone.Contains(point)) return new TrailSiteReport(T("runs into the {0}", zone.Said), null, null);
                if (zone.Kind != ExclusionKind.Protected || zone.IsCorridor || zone.IsPath) continue;
                int firstOut = -1, lastOut = -1;
                bool any = false;
                for (int i = 0; i < n; i++)
                {
                    if (zone.Contains(centerline[i]))
                    {
                        any = true;
                    }
                    else
                    {
                        if (firstOut < 0) firstOut = i;
                        lastOut = i;
                    }
                }

                if (!any) continue;
                if (firstOut < 0) return new TrailSiteReport(T("lies inside the {0}", zone.Said), null, null);
                for (int i = firstOut + 1; i < lastOut; i++)
                    if (zone.Contains(centerline[i])) return new TrailSiteReport(T("runs through the {0}", zone.Said), null, null);
                if (firstOut > 0) startsAt ??= zone.Name;
                if (lastOut < n - 1) endsAt ??= zone.Name;
            }

            return new TrailSiteReport(null, startsAt, endsAt);
        }
    }
}
