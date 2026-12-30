using System;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Languages;
using ChairliftCo.Core.Saves;
using ChairliftCo.Runtime.Audio;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Showcase;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The first screen of the game (12B.1): its name, going on with the latest save, a new company, the saves, the settings and the way out,
    /// in front of the living mountain. It only asks <see cref="ICampaign"/>; it starts, loads and saves nothing itself.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    [DefaultExecutionOrder(90)]
    [AddComponentMenu("Chairlift & Co./Title Screen")]
    public sealed class TitleScreen : MonoBehaviour
    {
        const float RefreshSeconds = 0.25f;

        /// <summary>Beside the menu, where a window stands while there is room for both.</summary>
        const float WindowLeft = 500f, WindowMargin = 24f;

        static readonly Color SnowVeil = Palette.Hex(0xEEF4FB), DuskVeil = Palette.Hex(0x5E6F98);

        [SerializeField] MountainShowcase showcase;
        [SerializeField] GameSound sound;

        UiContext _ui;
        UIDocument _document;
        PanelSettings _asset, _panelSettings;
        VisualElement _root, _veil, _front, _menu;
        PuffButton _continue, _new, _load, _settings;
        Label _latest;
        Curtain _curtain;
        QuestionBox _question;
        GamePointer _pointer;
        KeyWalk _walk;
        Window _open;
        NewGameWindow _company;
        SavesWindow _saves;
        SettingsWindow _preferences;
        PuffButton _opener;
        Func<Vector2, bool> _covers;
        SaveTask _failed;
        Language _spoken;
        float _sinceRefresh = float.PositiveInfinity;

        public MountainShowcase Showcase { get => showcase; set => showcase = value; }

        /// <summary>Plays the music and the sounds; without one the title is silent.</summary>
        public GameSound Sound { get => sound; set => sound = value; }

        /// <summary>What the menus work with; null until they are up.</summary>
        public UiContext Context => _ui;

        /// <summary>Where the saves are. Without one beside this component, made-up saves are shown so that the menus can be looked at.</summary>
        public ICampaign Campaign { get; set; }

        /// <summary>The window beside the menu, or null.</summary>
        public Window Open => _open;

        public Curtain Curtain => _curtain;

        /// <summary>The languages at the top right.</summary>
        public LanguageSwitch LanguageSwitch { get; private set; }

        void OnDisable() => TakeDown();

        void Update()
        {
            if (_ui == null && !Build()) return;
            if (_spoken != Speech.Spoken) SayAgain();
            float seconds = Time.unscaledDeltaTime;
            _ui.Options.Step(showcase.View.pixelWidth, showcase.View.pixelHeight);
            _root.EnableInClassList("ui--still", _curtain.Calm = _ui.Options.ReducedMotion);
            showcase.Moving = _ui.Options.MovingBackground && !_ui.Options.ReducedMotion;
            showcase.ShowsWeather = _ui.Options.Graphics.Weather;
            if (_curtain.IsClosed && !_curtain.Stays && showcase.Ready && !(_ui.Campaign.Loading is { IsDone: false })) Reveal();
            _curtain.Step(seconds);
            if (sound != null) sound.Mood = _curtain.IsClosed ? (Mood?)null : Mood.Title;
            _veil.style.opacity = showcase.Veil;
            if (showcase.Veil > 0f) _veil.style.backgroundColor = showcase.Dusk ? DuskVeil : SnowVeil;
            UiFocus.IsAsking = true; // the letters that start a tool or steer the camera mean nothing here
            Keys();
            Point();
            _sinceRefresh += seconds;
            if (_sinceRefresh < RefreshSeconds) return;
            _sinceRefresh = 0f;
            Refresh();
        }

        /// <param name="again">The title is put up anew while it shows: no curtain, and what was typed for a new company stays.</param>
        bool Build(NewCompany again = null)
        {
            _document = GetComponent<UIDocument>();
            if (showcase == null || _document.rootVisualElement?.panel == null) return false;
            Campaign ??= GetComponent<ICampaign>();
            _asset = _document.panelSettings;
            _document.panelSettings = _panelSettings = Instantiate(_asset); // the player's size never changes the asset
            _ui = new UiContext { Campaign = Campaign, View = showcase.View, Options = new UiOptions(_panelSettings, null) { Sound = new SoundOptions(sound) } };
            _ui.Options.Graphics.Apply();
            _root = _document.rootVisualElement;
            _root.Clear();
            _root.Class("ui").pickingMode = PickingMode.Ignore;
            if (sound != null) _root.panel.visualTree.RegisterCallback<CueEvent>(e => sound.Ask(e.Cue, e.Step));
            UiFonts.ApplyTo(_root);
            VisualElement windows = Kit.Box("layer"), tips = Kit.Box("layer");
            _ui.Tips = new Tips(tips);
            var toasts = new Toasts();
            _ui.Say = toasts.Say;
            _question = new QuestionBox();
            _ui.Ask = _question.Ask;
            _veil = Kit.Box("layer");
            _veil.style.opacity = 0f;

            _latest = Kit.Text("", "puff__text status__opentext title__latest");
            _continue = new PuffButton(Palette.Green, Continue, 18f, 6f).Tall(78f).Class("title__button title__button--first")
                .Holding(new Icon("play", 40f), Kit.Column(Kit.Text(T("Continue"), "puff__text status__open"), _latest).Margin(left: 14f));
            _company = new NewGameWindow(_ui, Begin, Shut, again);
            _new = Choice("resort", T("New Game"), () => Turn(_company, _new));
            _saves = new SavesWindow(_ui, Load, Shut);
            _load = Choice("history", T("Load Game"), () => Turn(_saves, _load));
            _preferences = new SettingsWindow(_ui, Shut);
            _settings = Choice("settings", T("Settings"), () => Turn(_preferences, _settings));
            _menu = Kit.Column(_continue, _new, _load, _settings, Choice("power", T("Quit"), Campaign.Quit)).Class("title__menu");
            _front = Kit.Box("layer", new TitleSign(), _menu, LanguageSwitch = new LanguageSwitch(_ui.Options), new Plate(PlateLook.Night, 13f, false, 3).Class("title__version").With(Kit.Text(T("Version {0}", Application.version), "night-soft small")));
            _curtain = new Curtain();
            _root.With(_veil, _front, windows.With(_company, _saves, _preferences, toasts, _question), tips, _curtain);
            _root.RegisterCallback<GeometryChangedEvent>(e => Arrange());
            _pointer = new GamePointer(_ui, _root, null);
            _walk = new KeyWalk(_root, Scope);
            UiFocus.Covers = _covers = at => true;
            Campaign.SavesChanged += Read;
            _spoken = Speech.Spoken;
            if (again != null)
            {
                Read();
                return true;
            }

            if (Campaign.Loading is { IsDone: false } load) _curtain.Close(T("Loading"), () => load.Progress, true);
            else _curtain.Close(T("Waking the mountain"), () => showcase.Progress, true);
            _failed = Campaign.Loading is { IsDone: true, Succeeded: false } failed ? failed : null; // when the old game was gone already
            Read();
            return true;
        }

        /// <summary>Another language was chosen: the title is put up anew in it, with the window that was open and its page. The mountain behind it goes on.</summary>
        void SayAgain()
        {
            int open = _open == null ? -1 : _open == _company ? 0 : _open == _saves ? 1 : 2, page = _open?.Current ?? 0;
            var choice = _company.Choice;
            TakeDown();
            if (!Build(choice) || open < 0) return;
            Show(open);
            _open.Turn(Mathf.Max(0, page));
        }

        /// <summary>The mountain stands. Why a game could not be loaded is said now, when it can be read.</summary>
        void Reveal()
        {
            _curtain.Open();
            if (_failed != null) _ui.Say(SaveWords.Done(_failed), ToastKind.Bad);
            _failed = null;
        }

        void TakeDown()
        {
            if (_ui == null) return;
            if (UiFocus.Covers == _covers) UiFocus.Covers = null;
            UiFocus.IsTyping = UiFocus.IsAsking = false;
            Campaign.SavesChanged -= Read;
            _open?.Close();
            _pointer.Dispose();
            _root?.Clear();
            if (_document != null) _document.panelSettings = _asset;
            if (_panelSettings != null) Destroy(_panelSettings);
            if (Application.isEditor) GraphicsOptions.Restore();
            _ui = null;
            _open = null;
        }

        static PuffButton Choice(string icon, string text, Action click) => new PuffButton(Palette.Night, click, 16f, 5f).Tall(62f).Class("title__button")
            .Holding(new Icon(icon, 32f), Kit.Text(text, "puff__text title__choice").Margin(left: 16f));

        /// <summary>The saves are other ones now.</summary>
        void Read()
        {
            UiFonts.Learn(_root, SaveWords.Names(Campaign.Saves));
            Refresh();
        }

        /// <summary>The first thing to do is green: going on where there is something to go on with, else a new company.</summary>
        void Refresh()
        {
            if (_ui == null) return;
            var latest = Campaign.Latest;
            bool reading = latest == null && Campaign.ReadingSaves;
            _continue.Show(latest != null || reading);
            _continue.Blocked = reading ? T("Your saves are still being read.") : null;
            _latest.text = latest != null ? latest.ResortName + " · " + Dates.DayAndYear(latest.GameTime) : T("Reading your saves…");
            _new.Tone = latest != null || reading ? Palette.Night : Palette.Green;
            if (_open != null) _open.Refresh();
            _ui.Tips.Refresh();
        }

        void Continue()
        {
            if (Campaign.Latest is SaveSummary save) Load(save);
        }

        /// <summary>Loads a save behind the curtain. If it fails the title is still here and says why.</summary>
        public void Load(SaveSummary save)
        {
            _root.Sound(Cue.Start);
            _curtain.Follow(T("Opening {0}", save.ResortName), () => Campaign.Load(save.Id), t =>
            {
                if (!t.Succeeded) _ui?.Say(SaveWords.Done(t), ToastKind.Bad);
            });
        }

        /// <summary>Starts a company behind the curtain; the next scene takes over from there.</summary>
        void Begin(NewCompany company)
        {
            company.CompanyName = company.CompanyName.Trim();
            company.ResortName = company.ResortName.Trim();
            _root.Sound(Cue.Start);
            _curtain.Close(T("Opening {0}", company.ResortName), then: () => Campaign.StartNew(company));
        }

        // ---- Windows ----

        /// <summary>Opens a window beside the menu, or puts it away when it is the one that shows.</summary>
        void Turn(Window window, PuffButton opener)
        {
            bool again = _open == window;
            Shut();
            if (again) return;
            _open = window;
            _opener = opener;
            opener.Selected = true;
            window.Open();
            Arrange();
        }

        /// <summary>Opens the first, second or third window of the menu, or none.</summary>
        public void Show(int window)
        {
            Shut();
            if (window == 0) Turn(_company, _new);
            else if (window == 1) Turn(_saves, _load);
            else if (window == 2) Turn(_preferences, _settings);
        }

        void Shut()
        {
            if (_open == null) return;
            _open.Close();
            _opener.Selected = false;
            _open = null;
            if (_walk.Walking) _walk.Put(_opener);
            Arrange();
        }

        /// <summary>A window stands beside the menu; where there is no room for both the menu gives way.</summary>
        void Arrange()
        {
            if (_open == null || !(_root.layout.width > 0f))
            {
                _front.Show(true);
                return;
            }

            float wide = _open.style.width.value.value;
            bool room = WindowLeft + wide + WindowMargin <= _root.layout.width;
            _front.Show(room);
            _open.style.left = room ? WindowLeft + 0.5f * Mathf.Max(0f, _root.layout.width - WindowLeft - WindowMargin - wide) * 0.6f : Mathf.Max(0f, 0.5f * (_root.layout.width - wide));
            _open.style.marginLeft = 0f;
        }

        // ---- Keys and pointer ----

        VisualElement Scope() => _curtain.IsClosed ? null : _question.IsOpen ? _question : _open != null ? _open : _menu;

        void Keys()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !Application.isFocused || _curtain.IsClosed || Typing.Composes) return;
            if (_question.IsOpen && !_walk.OnButton && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)) _question.Enter();
            if (!keyboard.escapeKey.wasPressedThisFrame) return;
            if (_question.IsOpen) _question.Close();
            else if (_open == _company) _company.Back();
            else Shut();
        }

        void Point()
        {
            var mouse = Mouse.current;
            _pointer.Step(new PointerFrame { Position = mouse != null ? mouse.position.ReadValue() : default, HasPointer = mouse != null && Application.isFocused, OverUi = true });
        }
    }
}
