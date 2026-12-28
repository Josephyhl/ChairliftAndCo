using System;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// What the pointer is on in the world: a guest, a building, a lift or a trail, in that order, so that small things win over the
    /// large ones behind them. It only looks; what a click means is up to the interface.
    /// </summary>
    public sealed class WorldPicker
    {
        const float SlopPixels = 6f, RopePixels = 9f;

        /// <summary>Guests smaller than this on screen are not picked: from afar a click means the lift or the trail.</summary>
        const float SmallestGuestPixels = 6f;

        readonly UiContext _ui;
        ClickTracker _click;
        Vector2 _at;
        float _sinceLook;

        public WorldPicker(UiContext ui) => _ui = ui;

        /// <summary>What is under the pointer; null when nothing is or a panel covers it.</summary>
        public object Hovered { get; private set; }

        /// <summary>Raised for a click on the world with what was hit, or null for bare snow.</summary>
        public event Action<object> Clicked;

        /// <summary>One frame of the pointer. While <paramref name="off"/> (a tool has it) nothing is picked.</summary>
        public void Step(in PointerFrame frame, bool off)
        {
            if (off)
            {
                _click.Cancel();
                Hovered = null;
                return;
            }

            // The world moves under a resting pointer, so look again now and then.
            _sinceLook += Time.unscaledDeltaTime;
            if (!frame.HasPointer || frame.OverUi) Hovered = null;
            else if (frame.Position != _at || _sinceLook > 0.12f || frame.PrimaryPressed || frame.PrimaryReleased)
            {
                _at = frame.Position;
                _sinceLook = 0f;
                Hovered = At(frame.Position);
            }

            if (frame.PrimaryPressed) _click.Press(frame);
            else _click.Track(frame);
            if (frame.PrimaryReleased && _click.Release(frame, SlopPixels)) Clicked?.Invoke(Hovered);
        }

        /// <summary>What is at a screen position (pixels, origin bottom left).</summary>
        public object At(Vector2 screen)
        {
            var ray = _ui.View.ScreenPointToRay(screen);
            var ground = TerrainPointer.Pick(_ui.Terrain, _ui.View, screen);
            float reach = ground.IsValid ? Vector3.Distance(ray.origin, new Vector3((float)ground.World.X, (float)ground.World.Y, (float)ground.World.Z)) : float.PositiveInfinity;
            return (object)GuestAt(screen, reach) ?? BuildingAt(ray, reach) ?? (object)LiftAt(screen, ray, reach) ?? (ground.IsValid ? _ui.Trails.Network.FindAt(ground.Point) : null);
        }

        Guest GuestAt(Vector2 screen, float reach)
        {
            Guest best = null;
            float least = float.PositiveInfinity;
            var view = _ui.View;
            float pixels = view.pixelHeight / (2f * Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad));
            foreach (var guest in _ui.Guests.Roster.Guests)
            {
                if (guest.State == GuestState.InService || !(_ui.Places.Of(guest) is Vector3 feet)) continue;
                var at = view.WorldToScreenPoint(feet + Vector3.up * 0.95f);
                if (at.z <= 0.5f || at.z > reach + 6f) continue;
                float body = 1.9f * pixels / at.z;
                if (body < SmallestGuestPixels) continue;
                float away = Vector2.Distance(at, screen);
                if (away > Mathf.Clamp(body * 0.6f, 8f, 60f) || away >= least) continue;
                best = guest;
                least = away;
            }

            return best;
        }

        FacilitySite BuildingAt(Ray ray, float reach)
        {
            FacilitySite best = null;
            float least = reach + 3f;
            foreach (var site in _ui.Buildings.Plan.Sites)
            {
                var (center, turn, size) = _ui.Places.BoxOf(site);
                var back = Quaternion.Inverse(turn);
                var local = new Ray(back * (ray.origin - center), back * ray.direction);
                if (!new Bounds(Vector3.zero, size).IntersectRay(local, out float distance) || distance > least) continue;
                best = site;
                least = distance;
            }

            return best;
        }

        BuiltLift LiftAt(Vector2 screen, Ray ray, float reach)
        {
            BuiltLift best = null;
            float least = RopePixels;
            foreach (var lift in _ui.Lifts.Lifts.Lifts)
            {
                for (int end = 0; end < 2; end++)
                    if (_ui.Places.StationOf(lift, end == 1).IntersectRay(ray, out float distance) && distance < reach + 3f) return lift;
                var rope = _ui.Places.Of(lift).Left;
                Vector3 a = _ui.View.WorldToScreenPoint(rope[0]);
                for (int i = 1; i < rope.Length; i++)
                {
                    Vector3 b = _ui.View.WorldToScreenPoint(rope[i]);
                    if (a.z > 0.5f && b.z > 0.5f)
                    {
                        float away = Away(screen, a, b, out float along);
                        if (away < least && Mathf.Lerp(a.z, b.z, along) < reach + 12f)
                        {
                            best = lift;
                            least = away;
                        }
                    }

                    a = b;
                }
            }

            return best;
        }

        static float Away(Vector2 p, Vector2 a, Vector2 b, out float along)
        {
            var line = b - a;
            along = line.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, line) / line.sqrMagnitude) : 0f;
            return Vector2.Distance(p, a + line * along);
        }
    }
}
