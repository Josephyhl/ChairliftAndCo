using System;
using System.Collections.Generic;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>
    /// Every snow gun of the resort (M10 art, 10.3), instanced: a full model near the camera, a plain one far away, a fan that turns
    /// and a green lamp while it works, a tarpaulin and a red lamp when it is out of use. Guns are told apart by id and only placed
    /// again when they move; what they do is read from <see cref="SnowmakerView"/> every frame.
    /// </summary>
    public sealed class SnowGunFleet
    {
        const float Near = 280f, MostTilt = 10f;

        /// <summary>One mesh and where its copies stand.</summary>
        sealed class Batch
        {
            public Mesh Mesh;
            public bool Shadows;
            public readonly List<Matrix4x4> Places = new List<Matrix4x4>();
        }

        struct Stand
        {
            public MapPoint Position;
            public double Direction;
            public Matrix4x4 Place;
            public float Turned;
        }

        readonly Batch[] _bodies = new Batch[3], _far = new Batch[3], _fans = new Batch[3], _covers = new Batch[3];
        readonly Batch _on = new Batch(), _off = new Batch();
        readonly List<Batch> _all = new List<Batch>();
        readonly Dictionary<int, Stand> _stands = new Dictionary<int, Stand>();
        Bounds _bounds;

        /// <summary>Guns shown and guns at work.</summary>
        public int Count { get; private set; }

        public int Running { get; private set; }

        public SnowGunFleet()
        {
            for (int i = 0; i < 3; i++)
            {
                _all.Add(_bodies[i] = new Batch { Shadows = true });
                _all.Add(_far[i] = new Batch { Shadows = true });
                _all.Add(_fans[i] = new Batch());
                _all.Add(_covers[i] = new Batch { Shadows = true });
            }

            _all.Add(_on);
            _all.Add(_off);
        }

        void Meshes()
        {
            if (_on.Mesh != null) return;
            for (int i = 0; i < 3; i++)
            {
                _bodies[i].Mesh = EquipmentMeshes.GunBody(i + 1);
                _far[i].Mesh = EquipmentMeshes.GunFar(i + 1);
                _fans[i].Mesh = EquipmentMeshes.GunFan(i + 1);
                _covers[i].Mesh = EquipmentMeshes.GunCover(i + 1);
            }

            _on.Mesh = EquipmentMeshes.GunLamp(true);
            _off.Mesh = EquipmentMeshes.GunLamp(false);
        }

        /// <param name="outOfUse">Which guns are broken or shut down for good; null for none.</param>
        public void Show(IReadOnlyList<SnowmakerView> guns, TerrainView terrain, Camera camera, SnowMist mist, Func<SnowmakerView, bool> outOfUse, float seconds)
        {
            Meshes();
            foreach (var batch in _all) batch.Places.Clear();
            Count = guns.Count;
            Running = 0;
            if (_stands.Count > 2 * Count + 16) _stands.Clear(); // most of them have been sold
            var eye = camera != null ? camera.transform.position : Vector3.zero;
            for (int i = 0; i < guns.Count; i++)
            {
                var gun = guns[i];
                if (!_stands.TryGetValue(gun.Id, out var stand) || !stand.Position.Equals(gun.Position) || stand.Direction != gun.DirectionDegrees)
                    stand = new Stand { Position = gun.Position, Direction = gun.DirectionDegrees, Place = Place(terrain, gun.Position, (float)gun.DirectionDegrees), Turned = 77f * gun.Id % 360f };
                int tier = Mathf.Clamp(gun.Level, 1, 3) - 1;
                var shape = EquipmentMeshes.Gun(gun.Level);
                bool broken = outOfUse != null && outOfUse(gun), running = gun.IsRunning && !broken;
                Vector3 at = stand.Place.GetColumn(3);
                if (i == 0) _bounds = new Bounds(at, Vector3.one * 16f);
                else _bounds.Encapsulate(new Bounds(at, Vector3.one * 16f));
                bool near = (at - eye).sqrMagnitude < Near * Near;
                (near ? _bodies : _far)[tier].Places.Add(stand.Place);
                if (broken) _covers[tier].Places.Add(stand.Place);
                if (running || broken) (running ? _on : _off).Places.Add(stand.Place * Matrix4x4.TRS(shape.Head + shape.Aim * new Vector3(0f, shape.Radius + 0.42f, -0.2f * shape.Length), Quaternion.identity, Vector3.one * (0.7f + 0.3f * gun.Level)));
                if (near && !broken) _fans[tier].Places.Add(stand.Place * Matrix4x4.TRS(shape.Head, shape.Aim * Quaternion.Euler(0f, 0f, stand.Turned), Vector3.one));
                if (running)
                {
                    Running++;
                    stand.Turned = (stand.Turned + 900f * Mathf.Min(seconds, 0.1f)) % 360f;
                    float output = Mathf.Clamp01((float)gun.Output), far = EquipmentMeshes.GunScale * shape.ThrowMeters, reach = far * (0.6f + 0.4f * output);
                    mist.Add(stand.Place.MultiplyPoint3x4(shape.Mouth), stand.Place.MultiplyVector(shape.Aim * Vector3.forward).normalized, 0.45f + 0.55f * output, reach, 0.17f * far,
                        EquipmentMeshes.GunScale * shape.Mouth.y + 0.55f * reach * Mathf.Sin(shape.Pitch * Mathf.Deg2Rad), 3.2f + 0.7f * gun.Level);
                }

                _stands[gun.Id] = stand;
            }
        }

        /// <summary>On the lowest ground under its feet, leaning a little with the slope, never more than a crew would accept.</summary>
        public static Matrix4x4 Place(TerrainView terrain, MapPoint at, float direction)
        {
            float lowest = float.PositiveInfinity;
            for (int k = 0; k < 4; k++) lowest = Mathf.Min(lowest, (float)terrain.Query.HeightAt(new MapPoint(at.East + (k < 2 ? -0.6 : 0.6), at.North + (k % 2 == 0 ? -0.6 : 0.6))));
            var up = Vector3.RotateTowards(Vector3.up, terrain.Query.SurfaceNormalAt(at).ToVector3(), MostTilt * Mathf.Deg2Rad, 0f);
            var foot = terrain.HeightField.Frame.MapToWorld(at, lowest + 0.5f * ((float)terrain.Query.HeightAt(at) - lowest)).ToVector3();
            return terrain.transform.localToWorldMatrix * Matrix4x4.TRS(foot, Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, direction, 0f), Vector3.one * EquipmentMeshes.GunScale);
        }

        public void Draw(Material material, Camera camera, int layer)
        {
            if (material == null || Count == 0) return;
            foreach (var batch in _all)
            {
                if (batch.Places.Count == 0) continue;
                var parameters = new RenderParams(material) { camera = camera, layer = layer, worldBounds = _bounds, shadowCastingMode = batch.Shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true };
                for (int from = 0; from < batch.Places.Count; from += 1000) Graphics.RenderMeshInstanced(parameters, batch.Mesh, 0, batch.Places, Mathf.Min(1000, batch.Places.Count - from), from);
            }
        }
    }
}
