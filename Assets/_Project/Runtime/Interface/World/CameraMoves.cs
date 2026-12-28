using System;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Viewing;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// Camera movements the interface makes for the player: gliding to a place, staying with a guest, and turning and zooming while
    /// a button is held. The player's own steering always wins and ends them.
    /// </summary>
    public sealed class CameraMoves
    {
        const double GlideSeconds = 0.55;

        readonly OrbitCameraController _controller;
        Func<Vector3?> _follow;
        Vector3 _target;
        double _distance, _left;
        float _turn, _zoom;

        public CameraMoves(OrbitCameraController controller) => _controller = controller;

        public bool Following => _follow != null;

        /// <summary>Glides so that the camera looks at a place from a distance; from closer it keeps its distance.</summary>
        public void GoTo(Vector3 place, double distance)
        {
            if (!_controller.EnsureRig()) return;
            _follow = null;
            _target = place;
            _distance = distance;
            _left = GlideSeconds * 3.0;
        }

        /// <summary>Stays with something that moves until it is gone or the player steers.</summary>
        public void Follow(Func<Vector3?> place, double distance)
        {
            if (place() is not Vector3 at) return;
            GoTo(at, distance);
            _follow = place;
        }

        public void Stop()
        {
            _follow = null;
            _left = 0.0;
        }

        /// <summary>Held camera buttons: turn −1 left to 1 right, zoom −1 in to 1 out.</summary>
        public void Hold(float turn, float zoom)
        {
            _turn = turn;
            _zoom = zoom;
            if (turn != 0f || zoom < 0f) _left = 0.0;
        }

        public void Home()
        {
            Stop();
            if (_controller.EnsureRig()) _controller.Apply(new CameraInput { Reset = true });
        }

        /// <summary>One frame, before the camera controller's own.</summary>
        public void Step(float dt)
        {
            if (!_controller.EnsureRig() || dt <= 0f) return;
            if (_controller.Steered) Stop();
            var input = new CameraInput();
            if (_turn != 0f) input.YawDegrees = _turn * 80f * dt;
            if (_zoom != 0f) input.ZoomFactor = Math.Exp(_zoom * 1.3 * dt);
            if (_follow != null)
            {
                if (_follow() is Vector3 at)
                {
                    _target = at;
                    if (_left <= 0.0) _left = dt * 0.5;
                }
                else Stop();
            }

            if (_left > 0.0)
            {
                var pose = _controller.Rig.Pose;
                var rig = _controller.Rig;
                // Most of the way that is left in every glide time, so a moving target is met without a jolt.
                double dx = _target.x - pose.Focus.X, dz = _target.z - pose.Focus.Z;
                double share = 1.0 - Math.Exp(-dt * 4.2 / GlideSeconds);
                // The farther a guest gets ahead, as at the highest speeds, the harder the camera pulls.
                if (_follow != null && _left <= dt) share = 1.0 - Math.Exp(-dt * (9.0 + 40.0 * Math.Min(1.5, Math.Sqrt(dx * dx + dz * dz) / Math.Max(10.0, pose.Distance))));
                Vector3d right = rig.GroundRight, forward = rig.GroundForward;
                input.PanRightMeters = (dx * right.X + dz * right.Z) * share;
                input.PanForwardMeters = (dx * forward.X + dz * forward.Z) * share;
                if (_distance > 0.0 && pose.Distance > _distance && _zoom == 0f) input.ZoomFactor = Math.Pow(_distance / pose.Distance, share);
                _left -= dt;
            }

            if (!input.IsEmpty) _controller.Apply(input);
        }
    }
}
