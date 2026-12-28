using System;
using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Guests;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The interface's pictures of lifts, buildings and guests: photographs of the game's own models, one taken a frame so that
    /// nothing stutters. A picture that is not there yet is null.
    /// </summary>
    public sealed class ResortPictures : IDisposable
    {
        readonly Func<Material> _material;
        readonly LiftPictures _lifts = new LiftPictures();
        readonly Dictionary<FacilityKind, Texture2D> _buildings = new Dictionary<FacilityKind, Texture2D>();
        readonly Dictionary<(GuestEquipment, int), Texture2D> _guests = new Dictionary<(GuestEquipment, int), Texture2D>();

        public ResortPictures(Func<Material> material) => _material = material;

        public Texture2D Of(LiftPreset preset) => _lifts.Find(preset);

        public Texture2D Of(FacilityKind kind) => _buildings.TryGetValue(kind, out var picture) ? picture : null;

        /// <summary>A guest's portrait, taken at once when it is the first in that jacket.</summary>
        public Texture2D Of(Guest guest)
        {
            int jacket = ((guest.Jacket % GuestFigureFactory.Jackets.Length) + GuestFigureFactory.Jackets.Length) % GuestFigureFactory.Jackets.Length;
            var key = (guest.Equipment, jacket);
            if (_guests.TryGetValue(key, out var picture) && picture != null) return picture;
            var material = _material();
            if (material == null) return null;
            using var studio = new ModelStudio(material, 38f);
            studio.Ground(120f, 6f, 26f);
            studio.Trees(150, 55f, 1f, (x, z) => z > -9f || Mathf.Abs(x) < 3f && z > -18f);
            bool board = guest.Equipment == GuestEquipment.Snowboard;
            studio.Add(GuestFigureFactory.Create(guest.Equipment, jacket), Vector3.zero, Quaternion.Euler(0f, board ? -78f : 0f, 0f));
            return _guests[key] = studio.Photograph(new Vector3(0f, 1.26f, 0.06f), 24f, 3f, 3.5f, 21f, 256, 256, "Guest portrait");
        }

        /// <summary>Takes the next missing picture of a lift or building; false when all are there.</summary>
        public bool TakeNext()
        {
            var material = _material();
            if (material == null) return false;
            if (_lifts.TakeNext(material)) return true;
            foreach (var spec in FacilityCatalog.All)
            {
                if (Of(spec.Kind) != null) continue;
                _buildings[spec.Kind] = Building(spec, material);
                return true;
            }

            return false;
        }

        static Texture2D Building(FacilitySpec spec, Material material)
        {
            using var studio = new ModelStudio(material, -34f);
            float w = (float)spec.WidthMeters, d = (float)spec.DepthMeters, size = Mathf.Max(w, d * 0.9f);
            bool lot = spec.Kind == FacilityKind.ParkingLot;
            studio.Ground(size * (lot ? 5f : 11f), size * (lot ? 0.9f : 1.1f), size * (lot ? 0.35f : 1.5f));
            studio.Trees(lot ? 420 : 170, size * (lot ? 1.6f : 3.4f), 1f, (x, z) => Mathf.Abs(x) < w * 0.5f + 7f && Mathf.Abs(z) < d * 0.5f + 7f || !lot && z > -d * 0.5f - 2f && x > -w - 6f - 1.1f * Mathf.Max(0f, z) || lot && z > 0f && x < 0f);
            var parts = FacilityMeshes.Create(spec.Kind);
            var up = lot ? new Vector3(0f, 0.25f, 0f) : Vector3.zero;
            studio.Add(parts.Solid, up, Quaternion.identity);
            studio.Add(parts.Detail, up, Quaternion.identity);
            studio.Add(parts.Yard, up, Quaternion.identity);
            if (!lot)
            {
                float height = parts.Solid.bounds.max.y;
                return studio.Photograph(new Vector3(0f, height * 0.36f, 0f), -32f, 13f, Mathf.Max(size, height * 1.5f) * 1.95f + 5f, 27f, LiftPictures.Width, LiftPictures.Height, spec.Name);
            }

            var cars = new Dictionary<int, Mesh>();
            var stalls = FacilityMeshes.Stalls();
            for (int i = 0; i < stalls.Count; i++)
            {
                if (Paint.Noise(5, i, 0, 1) > 0.62f) continue;
                int kind = Mathf.Min(BuildingProps.CarKinds - 1, (int)(Paint.Noise(5, i, 0, 2) * BuildingProps.CarKinds));
                if (!cars.TryGetValue(kind, out var mesh)) cars[kind] = mesh = FacilityMeshes.CreateCar(kind);
                studio.Add(mesh, new Vector3(stalls[i].X, 0.34f, stalls[i].Z), Quaternion.Euler(0f, stalls[i].Yaw, 0f));
            }

            return studio.Photograph(new Vector3(0f, 0f, d * 0.30f), -33f, 19f, 96f, 27f, LiftPictures.Width, LiftPictures.Height, spec.Name);
        }

        public void Dispose()
        {
            _lifts.Dispose();
            foreach (var picture in _buildings.Values) Release(picture);
            foreach (var picture in _guests.Values) Release(picture);
            _buildings.Clear();
            _guests.Clear();
        }

        static void Release(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
