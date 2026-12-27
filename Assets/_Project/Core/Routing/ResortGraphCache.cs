using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Routing
{
    /// <summary>
    /// Keeps one <see cref="ResortGraph"/> and rebuilds it only when a trail or lift is added or removed (their
    /// counts or next ids change) or the base pad moves, so callers can ask for it every frame.
    /// </summary>
    public sealed class ResortGraphCache
    {
        ResortGraph _graph;
        (int, int, int, int, MapRect?) _key;

        /// <summary>Goes up by one at every rebuild, so callers can drop what they derived from an older graph.</summary>
        public int Version { get; private set; }

        public ResortGraph Get(TrailNetwork trails, LiftNetwork lifts, MapRect? basePad)
        {
            var key = (trails?.Count ?? 0, trails?.NextId ?? 0, lifts?.Count ?? 0, lifts?.PeekId() ?? 0, basePad);
            if (_graph == null || key != _key)
            {
                _graph = ResortGraph.Build(trails, lifts, basePad);
                _key = key;
                Version++;
            }

            return _graph;
        }

        public void Clear() => _graph = null;
    }
}
