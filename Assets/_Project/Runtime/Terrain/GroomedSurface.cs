using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using UnityEngine;

namespace ChairliftCo.Runtime.Terrain
{
    /// <summary>
    /// The groomed parts of a <see cref="TerrainView"/>'s snow: construction tools add trails and packed areas by
    /// name, and the terrain shader paints them (see <see cref="GroomedSurfaceMap"/>). The map and its texture are
    /// made only when something is drawn with a material that can show them, and refreshed only after a change, so
    /// building many trails in one frame costs one upload.
    /// </summary>
    public sealed class GroomedSurface
    {
        abstract class Shape { public abstract void Paint(GroomedSurfaceMap map); }

        sealed class TrailShape : Shape
        {
            public IReadOnlyList<MapPoint> Centerline;
            public double Width;
            public override void Paint(GroomedSurfaceMap map) => map.AddTrail(Centerline, Width);
        }

        sealed class AreaShape : Shape
        {
            public MapPoint Center;
            public double East, North, Length, Width, Corner;
            public override void Paint(GroomedSurfaceMap map) => map.AddArea(Center, East, North, Length, Width, Corner);
        }

        readonly List<string> _names = new List<string>();
        readonly List<Shape> _shapes = new List<Shape>();
        readonly double _mapSize;
        GroomedSurfaceMap _map;
        int _painted; // shapes already in the map, in order
        bool _uploaded;

        public GroomedSurface(double mapSizeMeters) => _mapSize = mapSizeMeters;

        /// <summary>Names of the shapes, in the order they were added.</summary>
        public IReadOnlyList<string> Names => _names;

        /// <summary>The painted texture; null until <see cref="Refresh"/> first had something to show.</summary>
        public Texture2D Texture { get; private set; }

        /// <summary>The painted map behind <see cref="Texture"/>; null until the first refresh.</summary>
        public GroomedSurfaceMap Map => _map;

        /// <summary>Adds (or replaces) a trail.</summary>
        public void SetTrail(string name, IReadOnlyList<MapPoint> centerline, double widthMeters) =>
            Set(name, new TrailShape { Centerline = new List<MapPoint>(centerline), Width = widthMeters });

        /// <summary>Adds (or replaces) a packed rectangle with rounded corners, its length along the given direction.</summary>
        public void SetArea(string name, MapPoint center, double directionEast, double directionNorth, double lengthMeters, double widthMeters, double cornerMeters) =>
            Set(name, new AreaShape { Center = center, East = directionEast, North = directionNorth, Length = lengthMeters, Width = widthMeters, Corner = cornerMeters });

        void Set(string name, Shape shape)
        {
            Remove(name);
            _names.Add(name);
            _shapes.Add(shape);
            _uploaded = false;
        }

        /// <summary>Removes a shape; false if there is none of that name. The snow there returns to natural.</summary>
        public bool Remove(string name)
        {
            int index = _names.IndexOf(name);
            if (index < 0) return false;
            _names.RemoveAt(index);
            _shapes.RemoveAt(index);
            if (index < _painted) _painted = -1; // it is in the map: paint everything again
            _uploaded = false;
            return true;
        }

        /// <summary>Paints and uploads what changed since the last call. Returns true if the texture is new (bind it again).</summary>
        public bool Refresh()
        {
            if (_uploaded) return false;
            _uploaded = true;
            if (_shapes.Count == 0 && _map == null) return false;
            _map ??= new GroomedSurfaceMap(_mapSize);
            if (_painted < 0)
            {
                _map.Clear();
                _painted = 0;
            }

            for (; _painted < _shapes.Count; _painted++) _shapes[_painted].Paint(_map);

            bool created = Texture == null;
            if (created)
            {
                Texture = new Texture2D(_map.Size, _map.Size, TextureFormat.RGBA64_SIGNED, mipChain: false, linear: true)
                {
                    name = "Groomed Snow",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave,
                };
            }

            Texture.SetPixelData(_map.Texels, 0);
            Texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return created;
        }

        public void Destroy()
        {
            if (Texture == null) return;
            if (Application.isPlaying) Object.Destroy(Texture);
            else Object.DestroyImmediate(Texture);
            Texture = null;
        }
    }
}
