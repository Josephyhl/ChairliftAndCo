using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>Screen-space entry to the shared terrain picker (D30): camera ray in, <see cref="TerrainPick"/> out.</summary>
    public static class TerrainPointer
    {
        /// <summary>Picks the terrain under a screen position (pixels, origin bottom-left).</summary>
        /// <returns>An invalid pick (<see cref="PickFailure.NoTerrain"/>) without a camera or a built terrain.</returns>
        public static TerrainPick Pick(TerrainView terrain, Camera camera, Vector2 screenPosition, ExclusionMask exclusions = null)
        {
            if (camera == null || terrain == null || terrain.Picker == null) return TerrainPick.Invalid(PickFailure.NoTerrain);
            var ray = camera.ScreenPointToRay(screenPosition);
            return terrain.Picker.Pick(ray.origin.ToVector3d(), ray.direction.ToVector3d(), camera.farClipPlane, exclusions);
        }
    }
}
