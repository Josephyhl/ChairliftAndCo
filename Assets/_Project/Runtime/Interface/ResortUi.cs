using System;
using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Languages;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Overview;
using ChairliftCo.Core.Saves;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Simulation;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Audio;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Viewing;
using ChairliftCo.Runtime.Winter;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The player's interface (M11, D96): puts its parts together over the mountain, keeps their figures current and hands clicks on
    /// the world to them. It shows the simulation and calls the same methods as the developer panels; it holds no game state.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    [DefaultExecutionOrder(90)] // after the simulation, before the camera and the tools
    [AddComponentMenu("Chairlift & Co./Resort Interface")]
    public sealed class ResortUi : MonoBehaviour
    {
        const float RefreshSeconds = 0.2f;

        /// <summary>After so long a new owner is welcomed, until the welcome was read once on this computer.</summary>
        const float WelcomeSeconds = 0.7f;

        const string WelcomedKey = "ui.welcomed";

        /// <summary>On a screen lower than this (in the interface's own pixels) the guide and a building panel do not fit under the resort's sign.</summary>
        const float LowScreen = 1000f;

        /// <summary>The strip at the left the guide stands in, with a gap; windows leave it free while it is open. As wide as the style sheet makes it.</summary>
        const float GuideRoom = 26f + 350f + 12f;

        /// <summary>In between it is dark on the mountain, and the music with it. The evening before that is for the plans.</summary>
        const double DarkFromHour = 18.0, LightFromHour = 6.0;

        [SerializeField] ResortBusiness business;
        [SerializeField] GuestTraffic traffic;
        [SerializeField] OrbitCameraController cameraController;
        [Tooltip("The readouts for development; the interface hides them unless the menu asks for them.")]
        [SerializeField] TerrainInspectionPanel inspectionPanel;
        [SerializeField] BusinessPanel businessPanel;
        [SerializeField] GameSound sound;

        UiContext _ui;
        VisualElement _root;
        MainBar _bar;
        StatusPanel _status;
        GoalCard _goal;
        ResortSign _sign;
        AlertFeed _alerts;
        Toasts _toasts;
        BuildPanel[] _builders;
        MapPanel _map;
        Dictionary<MainPanel, Window> _windows;
        MoneyWindow _money;
        DayReportWindow _report;
        SeasonReportWindow _winter;
        WelcomeWindow _welcome;
        GuideCard _guide;
        Beacon _beacon;
        VisualElement _side;
        UiOptions _options;
        GameMenus _menus;
        WinterStage _winterStage;
        UIDocument _document;
        PanelSettings _asset, _panelSettings;
        DraftCard _draft;
        CursorTag _cursor;
        HoverTag _hover;
        InspectorCard[] _cards;
        CameraButtons _camera;
        QuestionBox _question;
        WorldMarks _marks;
        WorldPicker _picker;
        ToolSounds _toolSounds;
        GamePointer _pointer;
        AfterCamera _after;
        MainPanel _panel, _shown;
        Func<Vector2, bool> _covers;
        float _sinceRefresh = float.PositiveInfinity, _untilWelcome = WelcomeSeconds;
        bool _pausedByMenu;
        Language _spoken;

        public ResortBusiness Business { get => business; set => business = value; }
        public GuestTraffic Traffic { get => traffic; set => traffic = value; }
        public OrbitCameraController CameraController { get => cameraController; set => cameraController = value; }
        public TerrainInspectionPanel InspectionPanel { get => inspectionPanel; set => inspectionPanel = value; }
        public BusinessPanel BusinessPanel { get => businessPanel; set => businessPanel = value; }

        /// <summary>The first steps at the player's side; null until the interface is up.</summary>
        public GuideCard Guide => _guide;

        /// <summary>Plays the music and the sounds; without one the game is silent.</summary>
        public GameSound Sound { get => sound; set => sound = value; }

        /// <summary>Saves and loading; the component beside the business unless a test brings its own. Null in a scene without.</summary>
        public ICampaign Campaign { get; set; }

        /// <summary>The menu, what it leads to and the curtain; null until the interface is up.</summary>
        public GameMenus Menus => _menus;

        /// <summary>What the parts work with; null until the interface is up.</summary>
        public UiContext Context => _ui;

        /// <summary>The game's own pointer; null until the interface is up.</summary>
        public GamePointer Pointer => _pointer;

        /// <summary>The main button whose panel is open.</summary>
        public MainPanel Current => _panel;

        bool ToolActive => _ui.Lifts.IsActive || _ui.Trails.IsActive || _ui.Buildings.IsActive;

        void OnDisable() => TakeDown();

        void Update()
        {
            if (_ui == null && !Build()) return;
            if (_spoken != Speech.Spoken) SayAgain();
            var pixels = _ui.View.pixelRect;
            _options.Step(pixels.width, pixels.height);
            _menus.Step(Time.unscaledDeltaTime);
            _root.EnableInClassList("ui--still", _options.ReducedMotion);
            if (_winterStage != null) _winterStage.ShowsWeather = _options.Graphics.Weather;
            if (sound != null) sound.Mood = _menus.Curtain.IsClosed ? (Mood?)null : MoodNow();
            Welcome();
            UiFocus.IsAsking = _question.IsOpen || _menus.IsOpen || _menus.Curtain.IsClosed; // no letter or drag goes through them
            bool reading = _report.IsOpen || _winter.IsOpen || _welcome.IsOpen; // before a key puts it away
            Keys();
            if (reading && ToolActive) UiFocus.IsAsking = true; // no key goes through the report to what is drawn behind it
            _ui.Moves.Step(Time.unscaledDeltaTime);
            _ui.Pictures.TakeNext();
            FollowTools();
            Point(PointerInput.Read(_ui.View, null));
            _cursor.Step();
            _sinceRefresh += Time.unscaledDeltaTime;
            if (_sinceRefresh < RefreshSeconds) return;
            _sinceRefresh = 0f;
            Refresh();
        }

        /// <summary>One frame of the pointer: what it is on in the world, and how it looks there.</summary>
        public void Point(in PointerFrame frame)
        {
            _picker.Step(frame, ToolActive || _question.IsOpen || _menus.IsOpen || _menus.Curtain.IsClosed);
            _marks.Hovered = _picker.Hovered;
            _hover.Show(_picker.Hovered, frame.Position);
            _pointer.Step(frame);
        }

        /// <param name="known">The alerts of the interface before this one, when it is put up anew in the middle of a game.</param>
        bool Build(AlertBoard known = null)
        {
            var document = GetComponent<UIDocument>();
            if (business == null || traffic == null || cameraController == null || document.rootVisualElement == null) return false;
            var ui = new UiContext
            {
                Business = business, Traffic = traffic, Clock = traffic.Clock, Guests = traffic.Guests,
                Trails = traffic.TrailTool, Lifts = traffic.LiftTool, Buildings = traffic.FacilityTool, Terrain = traffic.Terrain,
                Controller = cameraController, View = cameraController.GetComponent<Camera>(),
            };
            if (!ui.Ready) return false;
            _ui = ui;
            // A copy, so that the player's size never changes the asset.
            _document = document;
            _asset = document.panelSettings;
            document.panelSettings = _panelSettings = Instantiate(_asset);
            ui.Campaign = Campaign ??= business.GetComponent<ICampaign>();
            ui.Options = _options = new UiOptions(_panelSettings, inspectionPanel != null || businessPanel != null ? ShowReadouts : (System.Action<bool>)null);
            _options.Camera = new CameraOptions(cameraController);
            _options.Sound = new SoundOptions(sound);
            _options.Graphics.Apply();
            _winterStage = FindAnyObjectByType<WinterStage>();
            _root = document.rootVisualElement;
            _root.Clear();
            _root.AddToClassList("ui");
            _root.pickingMode = PickingMode.Ignore;
            if (sound != null) _root.panel.visualTree.RegisterCallback<CueEvent>(e => sound.Ask(e.Cue, e.Step));
            UiFonts.ApplyTo(_root);
            LearnNames();
            VisualElement hud = Kit.Box("layer"), tips = Kit.Box("layer");
            ui.Selection = new Selection();
            ui.Moves = new CameraMoves(cameraController);
            ui.Pictures = new ResortPictures(() => ui.Lifts.LiftMaterial);
            ui.Places = new Places(ui);
            ui.Views = new MapViews(ui);
            ui.Tips = new Tips(tips);
            ui.Open = Open;
            ui.OpenAt = OpenAt;
            ui.Visit = Visit;
            ui.OpenSnow = trail =>
            {
                if (trail != null && ui.Operations?.Snow.Of(trail.Id) is TrailSnow snow) ((SnowWindow)_windows[MainPanel.Snow]).Work.On(snow);
                OpenAt(MainPanel.Snow, SnowWindow.Overview);
            };
            _toasts = new Toasts();
            ui.Say = _toasts.Say;
            _question = new QuestionBox();
            ui.Ask = _question.Ask;

            _marks = new WorldMarks(ui, ui.Views);
            _picker = new WorldPicker(ui);
            _picker.Clicked += ui.Selection.Select;
            _pointer = new GamePointer(ui, _root, _picker);
            _bar = new MainBar(ui.Tips, Open);
            _bar[MainPanel.Snow].Show(ui.Business.SimulateSnow);
            _status = new StatusPanel(ui, () => OpenAt(MainPanel.Money, MoneyWindow.Overview), () => Open(MainPanel.Guests), () => OpenAt(MainPanel.Money, MoneyWindow.Prices), () => OpenAt(MainPanel.Season, SeasonWindow.Calendar), ShowWinter);
            _status.RegisterCallback<GeometryChangedEvent>(e => KeepClear(e.newRect.height));
            _status.TimeChosen += () => HeldByMenu(false); // what the player sets stays as it is when the menu goes
            _status.TimeChosen += () => _guide.ChosePace();
            _goal = new GoalCard(ui);
            _sign = new ResortSign(ui);
            _alerts = new AlertFeed(ui, ShowAlert, known);
            _beacon = new Beacon(() => _options.ReducedMotion);
            _guide = new GuideCard(ui, new GuidePlaces(this), _beacon);
            _guide.Ended += GuideEnded;
            _side = Kit.Box("left-side", _guide, _alerts);
            _builders = new BuildPanel[] { new LiftBuildPanel(ui), new TrailBuildPanel(ui), new FacilityBuildPanel(ui) };
            _draft = new DraftCard(ui);
            _cursor = new CursorTag(ui);
            _hover = new HoverTag(ui);
            _cards = new InspectorCard[] { new GuestCard(ui), new LiftCard(ui), new TrailCard(ui), new BuildingCard(ui) };
            _map = new MapPanel(ui, () => Shut(MainPanel.MapViews));
            _money = new MoneyWindow(ui, () => Shut(MainPanel.Money));
            _windows = new Dictionary<MainPanel, Window>
            {
                [MainPanel.Guests] = new GuestsWindow(ui, () => Shut(MainPanel.Guests)),
                [MainPanel.Resort] = new ResortWindow(ui, () => Shut(MainPanel.Resort)),
                [MainPanel.Snow] = new SnowWindow(ui, () => Shut(MainPanel.Snow)),
                [MainPanel.Money] = _money,
                [MainPanel.Season] = new SeasonWindow(ui, () => Shut(MainPanel.Season)),
            };
            _menus = new GameMenus(ui, _root, Open, Shut, ShowWelcome, () => _question.IsOpen ? _question : null, known != null);
            _report = new DayReportWindow(ui, () => _report.Close(), NextDay, ShowAccounts);
            _report.Read += () => _guide.SawReport();
            _winter = new SeasonReportWindow(ui, () => _winter.Close(), () => ShowAccounts(0), NextWinter);
            _welcome = new WelcomeWindow(ui, EndWelcome, BeginGuide);
            hud.With(_cursor, _hover, _sign, _side, _goal, _draft).With(_cards).With(_bar, _camera = new CameraButtons(ui), _status).With(_builders).With(_map);
            foreach (var window in _windows.Values) hud.Add(window);
            hud.Add(_beacon); // over the windows: it may be about one of their pages
            _menus.AddTo(hud);
            foreach (var menu in _menus.Windows) _windows.Add(menu.Key, menu.Value);
            hud.With(_report, _winter, _welcome, _toasts, _question);
            _root.With(_marks, hud, tips, _menus.Curtain);

            ui.Selection.Changed += Picked;
            ui.Lifts.LiftBuilt += Built;
            ui.Lifts.LiftRemoved += Gone;
            ui.Trails.TrailBuilt += Built;
            ui.Trails.TrailRemoved += Gone;
            business.PhaseChanged += DayTurned;
            business.MorningCame += TellTheNight;
            ui.Buildings.AskToSell = site => BuildingCard.AskToSell(ui, site);
            _toolSounds = new ToolSounds(ui, _root);
            _after = gameObject.AddComponent<AfterCamera>();
            _after.Step = _marks.Step;
            UiFocus.Covers = _covers = Covers;
            ShowReadouts(false);
            TakeLetters(true);
            if (business.Days.Count == 0 && known == null) ui.Clock.SetSpeed(GameSpeeds.All[GameSpeeds.Start]);
            _spoken = Speech.Spoken;
            _guide.Resume();
            MakeRoom();
            Refresh();
            return true;
        }

        /// <summary>Names that players gave are drawn as clearly as the game's own words.</summary>
        void LearnNames()
        {
            string names = Campaign == null ? "" : Campaign.Current?.ResortName + Campaign.Current?.CompanyName + SaveWords.Names(Campaign.Saves);
            foreach (var trail in _ui.Trails.Network.Trails) names += trail.Name;
            UiFonts.Learn(_root, names);
        }

        /// <summary>
        /// Another language was chosen: the whole interface is put up anew in it and goes on where it was, with the window that was open and its page,
        /// what was picked, the colored map, the tour and what was put away. Time stands still as long as the settings are open.
        /// </summary>
        void SayAgain()
        {
            var panel = _panel;
            int page = _windows.TryGetValue(panel, out var window) ? Mathf.Max(0, window.Current) : 0;
            object picked = _ui.Selection.Guest ?? _ui.Selection.Lift ?? _ui.Selection.Trail ?? (object)_ui.Selection.Building;
            var step = _guide.Steps?.Current;
            var map = _ui.Views.Current;
            bool following = _ui.Moves.Following, readouts = _options.Readouts, folded = _goal.Folded;
            var known = _alerts.Board;
            TakeDown();
            if (!Build(known)) return;
            _goal.Fold(folded);
            if (step.HasValue && !_guide.IsOpen) _guide.Begin(step.Value); // a game that is not saved
            _ui.Views.Show(map);
            _ui.Selection.Select(picked);
            if (following && picked is Guest guest) _ui.Moves.Follow(() => _ui.Places.Of(guest), Places.GuestDistance);
            if (readouts) _options.Readouts = true;
            if (_windows.ContainsKey(panel)) OpenAt(panel, page);
            else if (panel != MainPanel.None) Open(panel);
            MakeRoom();
        }

        void TakeDown()
        {
            if (_ui == null) return;
            if (UiFocus.Covers == _covers) UiFocus.Covers = null;
            UiFocus.IsTyping = UiFocus.IsAsking = false;
            if (_ui.Lifts != null)
            {
                _ui.Lifts.LiftBuilt -= Built;
                _ui.Lifts.LiftRemoved -= Gone;
            }

            if (_ui.Trails != null)
            {
                _ui.Trails.TrailBuilt -= Built;
                _ui.Trails.TrailRemoved -= Gone;
            }

            _toolSounds.Dispose();
            if (_ui.Buildings != null) _ui.Buildings.AskToSell = null;
            if (business != null)
            {
                business.PhaseChanged -= DayTurned;
                business.MorningCame -= TellTheNight;
            }

            if (_after != null)
            {
                _after.Step = null; // it is gone only at the end of the frame
                Destroy(_after);
            }

            ShowReadouts(true);
            TakeLetters(false);
            _menus.Dispose();
            _menus = null;
            _ui.Pictures.Dispose();
            _pointer.Dispose();
            _pointer = null;
            _root?.Clear();
            if (_document != null) _document.panelSettings = _asset;
            if (_panelSettings != null) Destroy(_panelSettings);
            if (Application.isEditor) GraphicsOptions.Restore();
            _ui = null;
            _panel = _shown = MainPanel.None;
        }

        /// <summary>Whether the letters open this interface's panels; the readouts for development use some of them otherwise.</summary>
        void TakeLetters(bool take)
        {
            if (inspectionPanel != null) inspectionPanel.LettersTaken = take;
            if (businessPanel != null) businessPanel.LettersTaken = take;
        }

        /// <summary>The readouts and marks for development.</summary>
        public void ShowReadouts(bool show)
        {
            if (inspectionPanel != null) inspectionPanel.enabled = show;
            if (businessPanel != null) businessPanel.enabled = show;
            if (traffic != null && traffic.LiftTool != null && traffic.LiftTool.Picking != null) traffic.LiftTool.Picking.ShowMarkers = show;
        }

        void Refresh()
        {
            _status.Refresh();
            _goal.Refresh();
            _sign.Refresh();
            _alerts.Refresh();
            _guide.Refresh();
            foreach (var panel in _builders) if (panel.IsOpen) panel.Refresh();
            if (_map.IsOpen) _map.Refresh();
            foreach (var window in _windows.Values) if (window.IsOpen) window.Refresh();
            if (_report.IsOpen) _report.Refresh();
            if (_draft.IsOpen) _draft.Refresh(Mouse.current?.position.ReadValue());
            foreach (var card in _cards) if (card.IsOpen) card.Refresh();
            _ui.Views.Refresh();
            _ui.Tips.Refresh();
        }

        void Keys()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !Application.isFocused || Typing.Composes) return;
            if (_question.IsOpen)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) _question.Close();
                else if (_menus.EnterPressed(keyboard)) _question.Enter();
                return;
            }

            if (_menus.Curtain.IsClosed) return;
            if (_menus.IsOpen)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) Back();
                return; // time stands still, and the letters are for what is written there
            }

            if (UiFocus.IsTyping) return;
            if (keyboard.escapeKey.wasPressedThisFrame) Back();
            if (keyboard.spaceKey.wasPressedThisFrame) _status.TogglePause();
            for (int i = 0; i < GameSpeeds.All.Count; i++)
                if (keyboard[Key.Digit1 + i].wasPressedThisFrame && (!_ui.Planning || _ui.Business.IsNight)) _status.SetSpeed(i);
            if (keyboard.digit5Key.wasPressedThisFrame) _status.Skip(SkipTo.Evening);
            if (keyboard.pKey.wasPressedThisFrame) _status.SkipToMorning();
            if (keyboard.nKey.wasPressedThisFrame && _ui.Planning) NextDay();
            if (keyboard.gKey.wasPressedThisFrame) Open(MainPanel.Guests);
            if (keyboard.oKey.wasPressedThisFrame) Open(MainPanel.Resort);
            if (keyboard.jKey.wasPressedThisFrame && _ui.Business.SimulateSnow) Open(MainPanel.Snow);
            if (keyboard.mKey.wasPressedThisFrame) Open(MainPanel.Money);
            if (keyboard.vKey.wasPressedThisFrame) Open(MainPanel.MapViews);
            if (keyboard.kKey.wasPressedThisFrame) Open(MainPanel.Season);
        }

        /// <summary>Esc: puts away the nearest thing; with nothing open it opens the menu.</summary>
        void Back()
        {
            if (_welcome.IsOpen) EndWelcome();
            else if (_report.IsOpen) _report.Close();
            else if (_winter.IsOpen) _winter.Close();
            else if (ToolActive)
            {
                // With something drawn the tool itself takes Esc and clears it.
                bool drawn = _ui.Lifts.IsActive && _ui.Lifts.Proposal != null && !_ui.Lifts.Proposal.IsEmpty || _ui.Trails.IsActive && _ui.Trails.Draft != null && !_ui.Trails.Draft.IsEmpty;
                if (!drawn) Shut(_panel);
            }
            else if (_panel > MainPanel.Menu) Open(MainPanel.Menu); // one step back
            else if (_windows.ContainsKey(_panel)) Shut(_panel);
            else if (!_ui.Selection.IsEmpty) _ui.Selection.Clear();
            else if (_panel != MainPanel.None) Shut(_panel);
            else Open(MainPanel.Menu);
        }

        static bool IsTool(MainPanel panel) => panel == MainPanel.Lifts || panel == MainPanel.Trails || panel == MainPanel.Buildings;

        /// <summary>Opens what a main button stands for, or puts it away when it is open.</summary>
        public void Open(MainPanel panel)
        {
            bool open = _panel != panel;
            if (ToolActive && (!open || !IsTool(panel)))
            {
                _ui.Lifts.Deactivate();
                _ui.Trails.Deactivate();
                _ui.Buildings.Deactivate();
            }

            if (open && panel == MainPanel.Lifts) _ui.Lifts.Activate();
            else if (open && panel == MainPanel.Trails) _ui.Trails.Activate();
            else if (open && panel == MainPanel.Buildings) _ui.Buildings.Activate();
            _panel = open ? panel : MainPanel.None;
            FollowTools();
        }

        void Shut(MainPanel panel)
        {
            if (_panel == panel && panel != MainPanel.None) Open(panel);
        }

        /// <summary>Opens a window at one of its pages.</summary>
        public void OpenAt(MainPanel panel, int page)
        {
            _windows[panel].Turn(page);
            if (_panel != panel) Open(panel);
        }

        /// <summary>The accounts of a day, or with 0 of the winter.</summary>
        void ShowAccounts(int day)
        {
            _report.Close();
            _winter.Close();
            if (day > 0) _money.ShowDay(day);
            else _money.ShowSeason();
            if (_panel != MainPanel.Money) Open(MainPanel.Money);
        }

        /// <summary>Opens the next day; after a winter's last one its look back comes first.</summary>
        void NextDay()
        {
            if (business.SeasonEnded != null) ShowWinter();
            else _status.OpenDay();
        }

        void ShowWinter()
        {
            if (business.SeasonEnded == null || _winter.IsOpen) return;
            Shut(_panel);
            _report.Close();
            _winter.Tell();
            _winter.Open();
        }

        void NextWinter()
        {
            if (!business.ContinueToNextSeason()) return;
            _root.Sound(Cue.NewWinter);
            _winter.Close();
            string winter = business.Calendar.NameOf(business.Season), day = _ui.DateName(business.Day);
            _ui.Say(business.Preparing ? T("Winter {0}: {1}. Get ready, then open when you like.", winter, day) : T("Winter {0}: {1}. Plan it, then open the resort.", winter, day), ToastKind.Good);
            Refresh();
        }

        /// <summary>Shows what belongs to the panel that is open: that of the tool that is on, however it was turned on, or the one chosen.</summary>
        void FollowTools()
        {
            bool lifts = _ui.Lifts.IsActive, trails = _ui.Trails.IsActive, buildings = _ui.Buildings.IsActive, any = lifts || trails || buildings;
            if (any) _panel = lifts ? MainPanel.Lifts : trails ? MainPanel.Trails : MainPanel.Buildings;
            else if (IsTool(_panel)) _panel = MainPanel.None;
            if (_panel == _shown) return;
            _shown = _panel;
            if (any) _ui.Selection.Clear();
            if (_panel != MainPanel.None)
            {
                _report.Close();
                _winter.Close();
                EndWelcome();
            }

            _builders[0].Open(lifts);
            _builders[1].Open(trails);
            _builders[2].Open(buildings);
            _map.Open(_panel == MainPanel.MapViews);
            foreach (var pair in _windows)
                if (pair.Key == _panel) pair.Value.Open();
                else pair.Value.Close();
            _menus.Show(_panel);
            HoldTime(_menus.IsOpen);
            _draft.Opened();
            _draft.Open(any);
            _bar.Mark(_menus.IsOpen ? MainPanel.Menu : _panel);
            MakeRoom();
            Refresh();
        }

        /// <summary>Time stands still while the menu is open.</summary>
        void HoldTime(bool hold)
        {
            if (hold && !_pausedByMenu && _ui.Business.TimePasses)
            {
                HeldByMenu(true);
                _ui.Business.TimePasses = false;
            }
            else if (!hold && _pausedByMenu)
            {
                HeldByMenu(false);
                _ui.Business.TimePasses = true;
            }
        }

        void HeldByMenu(bool held)
        {
            _pausedByMenu = held;
            if (Campaign != null) Campaign.TimeHeld = held;
        }

        /// <summary>A day closed: its report comes up, or a short word when the next one opens by itself. A day opened: what was read before it goes.</summary>
        void DayTurned(ResortBusiness b)
        {
            if (b.Phase == DayPhase.Open)
            {
                _root.Sound(Cue.DayOpen);
                _report.Close();
                _winter.Close();
                EndWelcome();
                if (_menus.IsOpen) Shut(_panel); // there time stands still
                return;
            }

            var day = b.LastDay;
            if (day == null) return;
            EndWelcome(); // a storm on the very first day leaves no morning to end it
            if (day.Closure == Core.Economy.DayClosure.Preseason)
            {
                Refresh(); // nobody came: there is nothing to report
                return;
            }

            if (!b.Waits || b.Bankrupt) // a day the player lets go by has no tune but that of its morning
                _root.Sound(b.Bankrupt ? Cue.Bankrupt : b.GoalMetOnDay == day.Day ? Cue.Goal : day.Report.OperatingProfitCents < 0 ? Cue.DayBad : Cue.DayGood);
            if (b.Waits)
            {
                _report.Close(); // that of a day before; for one the player lets go by a word will do
                _ui.Say(T("{0}: {1}, {2}.", _ui.DateName(day.Day), Kit.Change(day.Report.OperatingProfitCents), WindWords.ClosedBy(day)), ToastKind.Info);
                return;
            }

            _ui.Selection.Clear();
            if (b.OpensByItself)
            {
                long profit = day.Report.OperatingProfitCents;
                var said = new List<string> { Kit.Change(profit) };
                if (day.Closed) said.Add(WindWords.ClosedBy(day));
                said.Add(Kit.Count(day.Visitors.Admitted, "guest"));
                if (!double.IsNaN(day.Visitors.AverageSatisfaction)) said.Add(T("mood {0}", Kit.Number(day.Visitors.AverageSatisfaction)));
                _ui.Say(T("{0}: {1}.", _ui.DateName(day.Day), Clauses(said)), profit < 0 ? ToastKind.Bad : ToastKind.Good);
                return;
            }

            if (_windows.ContainsKey(_panel)) Shut(_panel);
            _report.Tell();
            _report.Open();
            if (b.Skipping == SkipTo.Morning && StatusPanel.MustPay(_ui)) _ui.Say(b.CashWarning(), ToastKind.Bad); // the night waits for the money
            Refresh();
        }

        /// <summary>What the music goes with.</summary>
        Mood MoodNow() => business.Phase == DayPhase.Open ? Mood.Day : business.IsNight && (business.Hour >= DarkFromHour || business.Hour < LightFromHour) ? Mood.Night : Mood.Planning;

        /// <summary>What the night has brought, in a word; the Snow panel has the rest.</summary>
        void TellTheNight(ResortBusiness b)
        {
            _root.Sound(Cue.Morning);
            _ui.Say(T("{0}, {1}. {2}", _ui.DateName(b.Day), Kit.TimeOfDay(b.Hour), SnowWords.Night(b)), ToastKind.Info);
            Refresh();
        }

        void Welcome()
        {
            if (_untilWelcome <= 0f || _menus.Curtain.IsClosed) return;
            _untilWelcome -= Time.unscaledDeltaTime;
            if (_untilWelcome > 0f || !_ui.Planning || business.Days.Count > 0 || _panel != MainPanel.None || PlayerPrefs.GetInt(WelcomedKey, 0) != 0) return;
            ShowWelcome();
        }

        void EndWelcome()
        {
            if (!_welcome.IsOpen) return;
            _welcome.Close();
            PlayerPrefs.SetInt(WelcomedKey, 1);
        }

        /// <summary>How the game is played, in three steps.</summary>
        public void ShowWelcome()
        {
            Shut(_panel);
            _report.Close();
            _winter.Close();
            _welcome.Tell();
            _welcome.Open();
        }

        /// <summary>The goal gives way while a card is open at the right edge.</summary>
        void MakeRoom()
        {
            _goal.EnableInClassList("goal-place--aside", _draft.IsOpen || !_ui.Selection.IsEmpty);
            _alerts.Tight = _guide.IsOpen || IsTool(_panel) || _panel == MainPanel.MapViews;
            _side.EnableInClassList("left-side--high", _guide.IsOpen && IsTool(_panel) && _root.layout.height < LowScreen);
            _sign.Show(!_side.ClassListContains("left-side--high"));
            float clear = _guide.IsOpen ? GuideRoom : 0f; // it tells what the open window is for
            foreach (var window in _windows.Values) window.ClearLeft = clear;
            _report.ClearLeft = clear;
        }

        /// <summary>Takes a new owner through the first session, one step at a time (Step 14.7). The goal waits folded until then.</summary>
        public void BeginGuide()
        {
            _goal.Fold(true);
            _guide.Begin();
            MakeRoom();
        }

        void GuideEnded(bool through)
        {
            _goal.Fold(false);
            MakeRoom();
            if (through) _root.Sound(Cue.Goal);
            _ui.Say(!through ? T("The tour is over. You find it again in the menu, under How to Play.") : business.GoalCounts && business.GoalMetOnDay == 0 ? T("You know the ropes! Your first goal is at the top right: a good week.") : T("You know the ropes! The mountain is yours."), through ? ToastKind.Good : ToastKind.Info);
        }

        /// <summary>Tells the guide where things are.</summary>
        sealed class GuidePlaces : GuideCard.IPlaces
        {
            readonly ResortUi _of;

            public GuidePlaces(ResortUi of) => _of = of;

            /// <summary>The panel a step is about and the page of its window, −1 for any.</summary>
            static (MainPanel Panel, int Page) Of(FirstStep step) => step switch
            {
                FirstStep.LookAtLifts => (MainPanel.Lifts, -1),
                FirstStep.LookAtTrails => (MainPanel.Trails, -1),
                FirstStep.LookAtBuildings => (MainPanel.Buildings, -1),
                FirstStep.LookAtMoney => (MainPanel.Money, -1),
                FirstStep.LookAtTheTrailsSnow => (MainPanel.Snow, SnowWindow.Overview),
                FirstStep.LookAtSnowGuns => (MainPanel.Snow, SnowWindow.Guns),
                FirstStep.TurnOnTheSnowGuns => (MainPanel.Snow, SnowWindow.Guns),
                FirstStep.LookAtSnowcats => (MainPanel.Snow, SnowWindow.Cats),
                FirstStep.LookAtTheReservoir => (MainPanel.Snow, SnowWindow.Water),
                _ => (MainPanel.None, -1),
            };

            public bool IsOpen(FirstStep step)
            {
                var (panel, page) = Of(step);
                return panel != MainPanel.None && _of._panel == panel && (page < 0 || _of._windows[panel].Current == page);
            }

            public void Open(FirstStep step)
            {
                var (panel, page) = Of(step);
                if (step == FirstStep.TurnOnTheSnowGuns) Snow.Work.OnGuns(_of._ui.Operations);
                if (page >= 0) _of.OpenAt(panel, page);
                else if (panel != MainPanel.None && _of._panel != panel) _of.Open(panel);
            }

            SnowWindow Snow => (SnowWindow)_of._windows[MainPanel.Snow];

            public void Leave() => _of.Shut(_of._panel);

            public VisualElement ButtonOf(FirstStep step)
            {
                if (_of._menus.IsOpen || _of._question.IsOpen) return null; // under what is on top of everything
                if (step == FirstStep.TurnOnTheSnowGuns && IsOpen(step)) return Snow.Depths;
                var (panel, page) = Of(step);
                if (panel != MainPanel.None) return page >= 0 && _of._panel == panel ? _of._windows[panel].TabOf(page) : _of._bar[panel];
                return step switch
                {
                    FirstStep.LookAround => _of._camera,
                    FirstStep.WaitForSnow => _of._status.OpenButton,
                    FirstStep.OpenTheSeason => _of._status.OpenButton,
                    FirstStep.SetThePace => _of._status.FasterButton,
                    FirstStep.ReadTheEvening => _of._status.EveningButton,
                    FirstStep.MakeItBetter => _of._bar[MainPanel.Buildings],
                    _ => null,
                };
            }
        }

        void Picked(Selection selection)
        {
            if (!selection.IsEmpty) _root.Sound(Cue.Pick);
            _guide.Saw(selection);
            if (!selection.IsEmpty && ToolActive) Shut(_panel);
            _ui.Moves.Stop();
            foreach (var card in _cards) card.Open(card.Take(selection));
            MakeRoom();
        }

        /// <summary>Shows the card of a guest, lift, trail or building and takes the camera there; with a guest it stays until the player steers.</summary>
        void Visit(object target)
        {
            if (target == null) return;
            if (_windows.ContainsKey(_panel)) Shut(_panel);
            _report.Close();
            _winter.Close();
            _ui.Selection.Select(target);
            if (target is Guest guest) _ui.Moves.Follow(() => _ui.Places.Of(guest), Places.GuestDistance);
            else if (_ui.Places.View(target) is (Vector3, double) view) _ui.Moves.GoTo(view.Item1, view.Item2);
        }

        void Built(LiftPlacementTool tool, BuiltLift lift) =>
            _ui.Say(LiftLoops.Find(lift, _ui.Trails.Network, _ui.Traffic.Graph) != null ? T("{0} is up and running.", Named(lift.Name)) : T("{0} is up and running. Now give it a trail back down.", Named(lift.Name)), ToastKind.Good);

        void Built(TrailDrawingTool tool, BuiltTrail trail) => _ui.Say(T("{0} is groomed and ready.", trail.Name), ToastKind.Good);

        void Gone(LiftPlacementTool tool, BuiltLift lift)
        {
            _ui.Places.Forget(lift);
            if (_ui.Selection.Lift == lift) _ui.Selection.Clear();
        }

        void Gone(TrailDrawingTool tool, BuiltTrail trail)
        {
            _ui.Places.Forget(trail);
            if (_ui.Selection.Trail == trail) _ui.Selection.Clear();
        }

        /// <summary>The camera buttons stand on the status panel, however tall it is (the weather in it unfolds), and the cards on the right end above them.</summary>
        void KeepClear(float statusHeight)
        {
            const float Below = 20f, Snow = 18f, Buttons = 54f; // the panel's distance from the edge, the snow on it, and the buttons with some air
            _camera.style.bottom = Below + statusHeight + Snow;
            foreach (var card in _cards) card.style.bottom = Below + statusHeight + Snow + Buttons;
            _draft.style.bottom = Below + statusHeight + Snow + Buttons;
        }

        void ShowAlert(Alert alert)
        {
            switch (alert.Target)
            {
                case AlertTarget.Lift: Visit(_ui.Lifts.Lifts.Find(alert.TargetId)); break;
                case AlertTarget.Trail: Visit(_ui.Trails.Network.Find(alert.TargetId)); break;
                case AlertTarget.Facility: Visit(_ui.Buildings.Plan.Find(alert.TargetId)); break;
                case AlertTarget.Lifts: OpenAt(MainPanel.Resort, ResortWindow.Lifts); break;
                case AlertTarget.BuildBuilding: if (_panel != MainPanel.Buildings) Open(MainPanel.Buildings); break;
                case AlertTarget.Snow: OpenAt(MainPanel.Snow, alert.TargetId); break;
                case AlertTarget.Season: OpenAt(MainPanel.Season, SeasonWindow.Winter); break;
                case AlertTarget.Guest: OpenAt(MainPanel.Guests, 0); break;
                case AlertTarget.Money: OpenAt(MainPanel.Money, MoneyWindow.Bank); break;
                case AlertTarget.Prices: OpenAt(MainPanel.Money, MoneyWindow.Prices); break;
                case AlertTarget.BuildLift: if (_panel != MainPanel.Lifts) Open(MainPanel.Lifts); break;
                case AlertTarget.BuildTrail: if (_panel != MainPanel.Trails) Open(MainPanel.Trails); break;
            }
        }

        /// <summary>Whether a screen position (pixels, origin bottom left) is on one of the interface's own surfaces.</summary>
        public bool Covers(Vector2 screenPosition)
        {
            if (_ui == null || _root?.panel == null || !(_root.layout.width > 0f) || _ui.View.pixelRect.width <= 0f) return false;
            return _root.panel.Pick(_ui.OnInterface(screenPosition, _root)) != null;
        }
    }
}
