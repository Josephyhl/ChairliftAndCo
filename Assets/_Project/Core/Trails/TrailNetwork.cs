using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Trails
{
    /// <summary>
    /// The resort's built trails (Step 3.9): ids, names, where trails join one another, and which ones can
    /// be removed. Trails connect only at junctions the player made deliberately — a trail that starts or
    /// ends on another's centerline. A trail that merely crosses another stays unconnected. With lifts they join wherever an end
    /// lies near a station (D121).
    /// </summary>
    public sealed partial class TrailNetwork
    {
        readonly List<BuiltTrail> _trails = new List<BuiltTrail>();

        /// <summary>Built trails, oldest first.</summary>
        public IReadOnlyList<BuiltTrail> Trails => _trails;

        public int Count => _trails.Count;

        /// <summary>The id the next trail receives.</summary>
        public int NextId { get; private set; } = 1;

        /// <summary>Raised after a trail is added, removed or renamed, or has gained or lost the lift at one of its ends.</summary>
        public event Action<TrailNetwork> Changed;

        /// <summary>Reserves the next id.</summary>
        public int TakeId() => NextId++;

        public void Add(BuiltTrail trail)
        {
            if (trail == null) throw new ArgumentNullException(nameof(trail));
            if (Find(trail.Id) != null) throw new ArgumentException("A trail with id " + trail.Id + " already exists.", nameof(trail));
            string problem = NameProblem(trail.Name, trail.Id);
            if (problem != null) throw new ArgumentException(problem, nameof(trail));
            foreach (var end in new[] { trail.Start, trail.End })
                if (end.IsJunction && Find(end.TrailId) == null) throw new ArgumentException("It joins trail " + end.TrailId + ", which does not exist.", nameof(trail));
            if (trail.Id >= NextId) NextId = trail.Id + 1;
            _trails.Add(trail);
            Changed?.Invoke(this);
        }

        public BuiltTrail Find(int id)
        {
            foreach (var t in _trails) if (t.Id == id) return t;
            return null;
        }

        public BuiltTrail FindByName(string name)
        {
            foreach (var t in _trails) if (TrailNames.Same(t.Name, name)) return t;
            return null;
        }

        /// <summary>The trail whose surface covers <paramref name="point"/> (the nearest centerline if several), or null.</summary>
        public BuiltTrail FindAt(MapPoint point) => TryNearest(point, out var trail, out _, out _) ? trail : null;

        /// <summary>
        /// A junction for a draft end placed at <paramref name="point"/>: the nearest point on the centerline
        /// of a built trail whose surface covers it. False on open terrain.
        /// </summary>
        public bool TryFindJunction(MapPoint point, out TrailEnd junction)
        {
            junction = default;
            if (!TryNearest(point, out var trail, out var on, out double along)) return false;
            junction = TrailEnd.OnTrail(trail.Id, along, on);
            return true;
        }

        /// <summary>Trails that start from or join the trail <paramref name="id"/>.</summary>
        public List<BuiltTrail> Dependents(int id)
        {
            var result = new List<BuiltTrail>();
            foreach (var t in _trails)
                if (t.Id != id && (t.Start.IsJunction && t.Start.TrailId == id || t.End.IsJunction && t.End.TrailId == id)) result.Add(t);
            return result;
        }

        /// <summary>Why the trail cannot be removed now, or null.</summary>
        public string RemovalBlocker(int id)
        {
            if (Find(id) == null) return T("no such trail");
            var dependents = Dependents(id);
            if (dependents.Count == 0) return null;
            var names = new List<string>();
            foreach (var d in dependents) names.Add(d.Name);
            return dependents.Count == 1 ? T("{0} joins it — remove that first", names[0]) : T("{0} join it — remove those first", InARow(names));
        }

        /// <summary>Removes a trail unless another joins it; false (nothing changed) otherwise.</summary>
        public bool Remove(int id)
        {
            if (RemovalBlocker(id) != null) return false;
            _trails.Remove(Find(id));
            Changed?.Invoke(this);
            return true;
        }

        /// <summary>
        /// A lift was taken down: the trail ends at its stations are in the open from now on, or at the station site they lie in
        /// (<paramref name="siteOf"/> names it for a trail's start and end).
        /// </summary>
        public void LiftRemoved(int liftId, Func<BuiltTrail, (string Start, string End)> siteOf = null)
        {
            bool any = false;
            foreach (var t in _trails)
            {
                var (start, end) = siteOf?.Invoke(t) ?? default;
                any |= t.LeaveLift(liftId, start, end);
            }

            if (any) Changed?.Invoke(this);
        }

        /// <summary>
        /// Joins every trail end that lies near a lift's station and is not joined to anything yet (D121), so it makes no difference whether the lift or
        /// the trail was built first. Ends on other trails keep them; the resort's graph links those to the station besides. True when something changed.
        /// </summary>
        public bool JoinLifts(LiftNetwork lifts)
        {
            bool any = false;
            foreach (var t in _trails) any |= t.JoinLifts(lifts);
            if (any) Changed?.Invoke(this);
            return any;
        }

        /// <summary>Why <paramref name="name"/> cannot name a trail (other than <paramref name="exceptId"/>), or null.</summary>
        public string NameProblem(string name, int exceptId = 0)
        {
            string problem = TrailNames.Problem(name);
            if (problem != null) return problem;
            var other = FindByName(name);
            if (other != null && other.Id != exceptId) return T("another trail is already called {0}", other.Name);
            return null;
        }

        /// <summary>Renames a trail; returns why not (nothing changed), or null.</summary>
        public string Rename(int id, string name)
        {
            var trail = Find(id);
            if (trail == null) return T("no such trail");
            string problem = NameProblem(name, id);
            if (problem != null) return problem;
            string normalized = TrailNames.Normalize(name);
            if (normalized == trail.Name) return null;
            trail.Name = normalized;
            Changed?.Invoke(this);
            return null;
        }

        /// <summary>A free name for the next trail: the first unused suggestion, else "Trail N".</summary>
        public string SuggestName()
        {
            foreach (var s in TrailNames.Suggestions) if (FindByName(s) == null) return s;
            for (int id = NextId; ; id++)
            {
                string n = BuiltTrail.ClearingName(id);
                if (FindByName(n) == null) return n;
            }
        }

        public void Clear()
        {
            if (_trails.Count == 0) return;
            _trails.Clear();
            Changed?.Invoke(this);
        }

        bool TryNearest(MapPoint point, out BuiltTrail best, out MapPoint bestPoint, out double bestAlong)
        {
            best = null;
            bestPoint = default;
            bestAlong = 0.0;
            double bestDistance = double.PositiveInfinity;
            foreach (var t in _trails)
            {
                double d = Project(t.Centerline, point, out var on, out double along);
                if (d <= 0.5 * t.WidthMeters && d < bestDistance)
                {
                    best = t;
                    bestDistance = d;
                    bestPoint = on;
                    bestAlong = along;
                }
            }

            return best != null;
        }

        /// <summary>Distance from a point to a polyline, its nearest point and the horizontal distance along to it.</summary>
        public static double Project(IReadOnlyList<MapPoint> line, MapPoint point, out MapPoint nearest, out double along)
        {
            nearest = line.Count > 0 ? line[0] : point;
            along = 0.0;
            double best = double.PositiveInfinity, walked = 0.0;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                var a = line[i];
                var b = line[i + 1];
                double ex = b.East - a.East, en = b.North - a.North;
                double len2 = ex * ex + en * en, len = Math.Sqrt(len2);
                double t = len2 > 0.0 ? ((point.East - a.East) * ex + (point.North - a.North) * en) / len2 : 0.0;
                t = Math.Max(0.0, Math.Min(1.0, t));
                var p = new MapPoint(a.East + ex * t, a.North + en * t);
                double dx = point.East - p.East, dn = point.North - p.North;
                double d = Math.Sqrt(dx * dx + dn * dn);
                if (d < best)
                {
                    best = d;
                    nearest = p;
                    along = walked + t * len;
                }

                walked += len;
            }

            if (line.Count == 1)
            {
                double dx = point.East - line[0].East, dn = point.North - line[0].North;
                best = Math.Sqrt(dx * dx + dn * dn);
            }

            return best;
        }
    }
}
