using System;
using System.Globalization;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Saves;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Viewing;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// What every part of the interface works with: the resort it shows and acts on, and the shared parts of the interface. In the title there is
    /// no resort; the windows used in both places ask for <see cref="Business"/> before they use it.
    /// </summary>
    public sealed class UiContext
    {
        public ResortBusiness Business;
        public SimulationClockDriver Clock;
        public GuestTraffic Traffic;
        public ResortGuests Guests;
        public TrailDrawingTool Trails;
        public LiftPlacementTool Lifts;
        public FacilityPlacementTool Buildings;
        public TerrainView Terrain;
        public OrbitCameraController Controller;
        public Camera View;

        /// <summary>Saves, loading and new companies (M12, D112); null in a scene without.</summary>
        public ICampaign Campaign;

        /// <summary>What the player has set for the game on this computer.</summary>
        public UiOptions Options;

        public Tips Tips;
        public Selection Selection;
        public CameraMoves Moves;
        public ResortPictures Pictures;

        public Places Places;
        public MapViews Views;

        /// <summary>Asks before something that cannot be taken back.</summary>
        public Action<Question> Ask;

        /// <summary>Opens one of the main panels.</summary>
        public Action<MainPanel> Open;

        /// <summary>Opens one of the windows at a page (a number the window gives its pages).</summary>
        public Action<MainPanel, int> OpenAt;

        /// <summary>Opens the snow panel with a trail chosen.</summary>
        public Action<Core.Trails.BuiltTrail> OpenSnow; // with null just the panel

        /// <summary>Glides the camera to a guest, lift, trail or building and shows its card.</summary>
        public Action<object> Visit;

        /// <summary>Says something in passing at the top of the screen.</summary>
        public Action<string, ToastKind> Say;

        public Funds Funds => Business.Funds;

        /// <summary>The snow and all that is done to it (M10); null in a game without.</summary>
        public MountainOperations Operations => Business.Operations;

        public bool Planning => Business.Phase == DayPhase.Planning;

        /// <summary>Seconds since the lifts opened.</summary>
        public double Now => Traffic.LiftSeconds;

        /// <summary>"Sat, Nov 28": what the player calls an operating day; with the year when it is not of the winter being played.</summary>
        public string DateName(int day) => Business.Calendar.Describe(day, Business.Calendar.SeasonOf(day) != (Business.SeasonEnded?.Season ?? Business.Season));

        /// <summary>"Nov 26 – Dec 1", with the years when it is more than one winter.</summary>
        public string DateRange(int from, int to)
        {
            var calendar = Business.Calendar;
            string format = calendar.SeasonOf(from) == calendar.SeasonOf(to) ? "MMM d" : "MMM d, yyyy";
            return calendar.DateOf(from).ToString(format, CultureInfo.InvariantCulture) + " – " + calendar.DateOf(to).ToString(format, CultureInfo.InvariantCulture);
        }

        public string NameOf(Guest guest) => GuestNames.Of(Guests.Seed, guest.Id);

        /// <summary>Where a screen position (pixels, origin bottom left) is on the interface, which <paramref name="whole"/> fills.</summary>
        public Vector2 OnInterface(Vector2 screen, VisualElement whole)
        {
            var pixels = View.pixelRect;
            return new Vector2((screen.x - pixels.x) / pixels.width * whole.layout.width, (1f - (screen.y - pixels.y) / pixels.height) * whole.layout.height);
        }

        /// <summary>Whether the simulated resort is there to be shown.</summary>
        public bool Ready => Business != null && Traffic != null && Clock != null && Guests != null && Trails != null && Lifts != null && Buildings != null &&
                             Business.Funds != null && Terrain != null && Terrain.Query != null && Controller != null && Controller.EnsureRig();
    }

    /// <summary>What the player has picked in the world or in a list: one guest, lift, trail or building, or nothing.</summary>
    public sealed class Selection
    {
        public Guest Guest { get; private set; }
        public BuiltLift Lift { get; private set; }
        public BuiltTrail Trail { get; private set; }
        public FacilitySite Building { get; private set; }

        public bool IsEmpty => Guest == null && Lift == null && Trail == null && Building == null;

        public event Action<Selection> Changed;

        public void Select(object target)
        {
            if (target is null ? IsEmpty : ReferenceEquals(target, Guest) || ReferenceEquals(target, Lift) || ReferenceEquals(target, Trail) || ReferenceEquals(target, Building)) return;
            Guest = target as Guest;
            Lift = target as BuiltLift;
            Trail = target as BuiltTrail;
            Building = target as FacilitySite;
            Changed?.Invoke(this);
        }

        public void Clear() => Select(null);
    }

    public enum ToastKind
    {
        Info,
        Good,
        Bad,
    }
}
