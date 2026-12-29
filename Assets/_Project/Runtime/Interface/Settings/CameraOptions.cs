using ChairliftCo.Runtime.Viewing;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>How the player likes to steer the camera (12B.8). Dragging the map is not in it: the ground stays under the pointer whatever this says.</summary>
    public sealed class CameraOptions
    {
        public const int Slowest = 40, Fastest = 200;

        const string SpeedKey = "camera.speed", ZoomKey = "camera.zoom", TurnedZoomKey = "camera.zoomTurned", TurnedTiltKey = "camera.tiltTurned";

        readonly OrbitCameraController _camera;

        /// <param name="camera">Null in the title, where nobody steers.</param>
        public CameraOptions(OrbitCameraController camera)
        {
            _camera = camera;
            Apply();
        }

        /// <summary>Percent of the usual speed for moving, turning and tilting.</summary>
        public int Speed { get => Get(SpeedKey); set => Set(SpeedKey, Clamp(value)); }

        /// <summary>The same for the wheel and the zoom keys.</summary>
        public int Zoom { get => Get(ZoomKey); set => Set(ZoomKey, Clamp(value)); }

        public bool ZoomTurned { get => PlayerPrefs.GetInt(TurnedZoomKey, 0) != 0; set => Set(TurnedZoomKey, value ? 1 : 0); }
        public bool TiltTurned { get => PlayerPrefs.GetInt(TurnedTiltKey, 0) != 0; set => Set(TurnedTiltKey, value ? 1 : 0); }

        static int Clamp(int percent) => Mathf.Clamp(Mathf.RoundToInt(percent / 20f) * 20, Slowest, Fastest);
        static int Get(string key) => Clamp(PlayerPrefs.GetInt(key, 100));

        void Set(string key, int value)
        {
            PlayerPrefs.SetInt(key, value);
            Apply();
        }

        void Apply()
        {
            if (_camera == null) return;
            _camera.Speed = Speed / 100f;
            _camera.ZoomSpeed = Zoom / 100f;
            _camera.ZoomTurned = ZoomTurned;
            _camera.TiltTurned = TiltTurned;
        }
    }
}
