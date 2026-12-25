using ChairliftCo.Core.Spatial;
using UnityEngine;

namespace ChairliftCo.Runtime.Spatial
{
    /// <summary>
    /// Bridges Core's double-precision world positions and Unity's float <see cref="Vector3"/>.
    /// The axes are identical (X east, Y up, Z north), so this only changes precision:
    /// near the 1 km map edge a float resolves about 0.06 mm.
    /// </summary>
    public static class SpatialConversions
    {
        public static Vector3 ToVector3(this WorldPosition world) =>
            new Vector3((float)world.X, (float)world.Y, (float)world.Z);

        public static WorldPosition ToWorldPosition(this Vector3 vector) =>
            new WorldPosition(vector.x, vector.y, vector.z);

        public static Vector3 ToVector3(this Vector3d vector) =>
            new Vector3((float)vector.X, (float)vector.Y, (float)vector.Z);

        public static Vector3d ToVector3d(this Vector3 vector) =>
            new Vector3d(vector.x, vector.y, vector.z);
    }
}
