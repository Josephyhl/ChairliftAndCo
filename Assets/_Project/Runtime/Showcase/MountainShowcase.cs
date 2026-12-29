using System.Collections;
using System.Collections.Generic;
using ChairliftCo.Core.Demo;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Winter;
using UnityEngine;

namespace ChairliftCo.Runtime.Showcase
{
    /// <summary>
    /// The living mountain behind the main menu (12B.2): the demo resort built with play money, chairs that go round, people who ski, and a
    /// camera that drifts from one picture to the next. There is no business, no day and no ledger here, nothing of a player's game is read
    /// or written, and it is the same mountain every time.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(80)] // before the menu, which draws the veil between two pictures
    [AddComponentMenu("Chairlift & Co./Mountain Showcase")]
    public sealed class MountainShowcase : MonoBehaviour
    {
        /// <summary>Half of the change from one picture to the next.</summary>
        const float FadeSeconds = 1.1f;

        /// <summary>After a stop, as when the player was in another program, the people go on from where they were instead of catching up.</summary>
        const float LongestFrame = 0.1f;

        /// <summary>The camera never comes nearer to the ground than this.</summary>
        const float LeastHeight = 5f;

        /// <summary>Where in its drift a picture stands still for those who want no motion.</summary>
        const float StillAt = 0.5f;

        static readonly string[] SkiedTrails = { "Birch Run", "Pine Hollow", "Main Street", "Tamarack", "Upper Traverse", "Ridgeline", "Headwall" };

        [SerializeField] TerrainView terrain;
        [SerializeField] LiftPlacementTool lifts;
        [SerializeField] TrailDrawingTool trails;
        [SerializeField] FacilityPlacementTool facilities;
        [SerializeField] DemoResortBuilder builder;
        [SerializeField] WinterStage stage;
        [SerializeField] SimulationClockDriver clock;
        [SerializeField] Camera view;
        [Tooltip("What the skiers are made of (Conifer.mat).")]
        [SerializeField] Material figures;

        ShowcaseMountain _mountain;
        ShowcaseSkiers _skiers;
        bool _moving = true;
        float _into;

        /// <summary>The mountain stands and can be looked at.</summary>
        public bool Ready { get; private set; }

        /// <summary>How much of it is built, 0–1.</summary>
        public float Progress { get; private set; }

        /// <summary>The picture that shows.</summary>
        public int Shot { get; private set; }

        /// <summary>How far the veil between two pictures is closed, 0–1, and whether it is one of dusk.</summary>
        public float Veil { get; private set; }

        public bool Dusk { get; private set; }

        public Camera View => view;

        /// <summary>Falling snow is drawn.</summary>
        public bool ShowsWeather { set => stage.ShowsWeather = value; }

        /// <summary>False: the first picture, and everything in it stands still.</summary>
        public bool Moving
        {
            get => _moving;
            set
            {
                if (_moving == value) return;
                _moving = value;
                if (!Ready) return;
                if (!value) Show(0, StillAt);
                Hold(!value);
            }
        }

        public void Link(TerrainView ground, LiftPlacementTool liftTool, TrailDrawingTool trailTool, FacilityPlacementTool facilityTool, DemoResortBuilder resort, WinterStage winter, SimulationClockDriver time, Camera camera, Material people)
        {
            (terrain, lifts, trails, facilities, builder, stage, clock, view, figures) = (ground, liftTool, trailTool, facilityTool, resort, winter, time, camera, people);
            resort.BuildOnStart = false; // built here, a piece a frame
        }

        IEnumerator Start()
        {
            stage.enabled = false; // it would paint the snow anew for every trail
            while (terrain.Mountain == null) yield return null;
            var money = new Funds(Funds.DefaultStartingCash, unlimited: true);
            var plan = DemoResortPlan.Plan;
            int pieces = plan.Lifts.Count + plan.Trails.Count + 2, done = 0;
            void Done() => Progress = (float)++done / pieces;
            Done();
            yield return null;
            foreach (var lift in plan.Lifts)
            {
                Build(new ResortPlan(lift.Name, new[] { lift }, new DemoTrail[0]), money);
                Done();
                yield return null;
            }

            foreach (var trail in plan.Trails)
            {
                Build(new ResortPlan(trail.Name, new DemoLift[0], new[] { trail }), money);
                Done();
                yield return null;
            }

            var skied = new List<BuiltTrail>();
            foreach (string name in SkiedTrails)
                foreach (var trail in trails.Network.Trails)
                    if (trail.Name == name) skied.Add(trail);
            _skiers = new ShowcaseSkiers(terrain.Query, skied, facilities.Plan.Sites.Count > 0 ? facilities.Plan.Sites[0] : null, figures, terrain.transform);
            stage.Conditions = _mountain = new ShowcaseMountain(trails.Network);
            Show(0, _moving ? 0f : StillAt);
            stage.enabled = true;
            _skiers.Step(0.0);
            Ready = true;
            Hold(!_moving);
            Done();
        }

        void Build(ResortPlan piece, Funds money)
        {
            var report = builder.Build(piece, money);
            if (!report.Complete) Debug.LogWarning("[Showcase] " + report);
        }

        void OnDestroy() => _skiers?.Destroy();

        void Update()
        {
            if (!Ready || !_moving) return;
            Step(Mathf.Min(Time.unscaledDeltaTime, LongestFrame));
        }

        /// <summary>One frame of the drift and of the people.</summary>
        public void Step(float seconds)
        {
            _skiers.Step(seconds);
            var shot = ShowcaseShot.All[Shot];
            _into += seconds;
            if (_into >= shot.Seconds) Show((Shot + 1) % ShowcaseShot.All.Length, 0f);
            else Place();
            Veil = Mathf.SmoothStep(1f, 0f, Mathf.Min(_into, ShowcaseShot.All[Shot].Seconds - _into) / FadeSeconds);
            Dusk = ShowcaseShot.All[Shot].Evening || _into > 0.5f * ShowcaseShot.All[Shot].Seconds && ShowcaseShot.All[(Shot + 1) % ShowcaseShot.All.Length].Evening
                   || _into < FadeSeconds && ShowcaseShot.All[(Shot + ShowcaseShot.All.Length - 1) % ShowcaseShot.All.Length].Evening;
        }

        /// <summary>Goes to a picture, that far into its drift, and shows its hour and weather at once.</summary>
        public void Show(int shot, float share)
        {
            Shot = shot;
            var now = ShowcaseShot.All[shot];
            _into = share * now.Seconds;
            Veil = 0f;
            _mountain.HourOfDay = now.Hour;
            _mountain.Weather = now.Weather;
            Place();
            stage.Settle();
        }

        void Hold(bool still)
        {
            if (still) clock.Pause();
            else clock.Resume();
        }

        void Place()
        {
            var shot = ShowcaseShot.All[Shot];
            var at = ShowcaseView.Lerp(shot.From, shot.To, _into / shot.Seconds);
            var focus = Ground(at.East, at.North) + Vector3.up * at.Up;
            var turn = Quaternion.Euler(at.Pitch, at.Yaw, 0f);
            var eye = focus - turn * Vector3.forward * at.Distance;
            var map = terrain.HeightField.Frame.WorldToMap(terrain.transform.InverseTransformPoint(eye).ToWorldPosition());
            if (terrain.HeightField.Frame.Contains(map)) eye.y = Mathf.Max(eye.y, Ground((float)map.East, (float)map.North).y + LeastHeight);
            view.transform.SetPositionAndRotation(eye, turn);
        }

        Vector3 Ground(float east, float north)
        {
            var at = new MapPoint(east, north);
            return terrain.transform.TransformPoint(terrain.HeightField.Frame.MapToWorld(at, terrain.Query.HeightAt(at)).ToVector3());
        }
    }
}
