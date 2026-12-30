#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Languages;
using ChairliftCo.Core.Saves;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Interface;
using ChairliftCo.Runtime.Simulation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>
    /// Goes through the windows, pages and cards of the game in one language and stops at each of them: to take a picture
    /// (<see cref="LanguageGalleryTests"/>), or to read what stands there (<see cref="LanguagePlayModeTests"/>).
    /// </summary>
    sealed class LanguageTour
    {
        const string GamePath = "Assets/_Project/Scenes/StarterResort.unity", TitlePath = "Assets/_Project/Scenes/Title.unity", DemoPath = "Assets/_Project/Scenes/DemoResort.unity";

        readonly Func<string, IEnumerator> _stop;
        readonly Func<string, bool> _wanted;
        UIDocument _document;

        /// <param name="stop">What is done at a stop, which has a name.</param>
        /// <param name="wanted">Whether a stop is made at all.</param>
        public LanguageTour(Language language, Func<string, IEnumerator> stop, Func<string, bool> wanted = null)
        {
            UiOptions.Pinned = language;
            Speech.Speak(language);
            _stop = stop;
            _wanted = wanted ?? (_ => true);
        }

        /// <summary>What the player would see.</summary>
        public RenderTexture Screen { get; private set; }

        public VisualElement Root => _document.rootVisualElement;

        public ResortUi Ui { get; private set; }

        public TitleScreen AtTitle { get; private set; }

        /// <summary>The saves that are listed.</summary>
        public SampleCampaign Campaign { get; private set; }

        /// <summary>Back to what the other tests read.</summary>
        public static void End()
        {
            UiOptions.Pinned = Language.English;
            Speech.Speak(Language.English);
            Speech.Missing = null;
        }

        /// <summary>The title, with saves to load and nothing open.</summary>
        public IEnumerator OpenTitle()
        {
            PlayerPrefs.SetInt("title.moving", 0);
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(TitlePath, new LoadSceneParameters(LoadSceneMode.Single));
            while (!load.isDone) yield return null;
            var title = AtTitle = Object.FindAnyObjectByType<TitleScreen>();
            title.enabled = false;
            title.Campaign = Campaign = Saves(true);
            title.enabled = true;
            _document = title.GetComponent<UIDocument>();
            Draw(title.Showcase.View);
            while (title.Context == null || !title.Showcase.Ready) yield return null;
            PlayerPrefs.DeleteKey("title.moving");
            Draw(title.Showcase.View);
            for (int i = 0; i < 600 && title.Curtain.IsClosed; i++) yield return null;
        }

        /// <summary>The resort that a new game begins with, a few days on, when it can open.</summary>
        public IEnumerator OpenGame() => Open(GamePath, false);

        public IEnumerator Title()
        {
            yield return OpenTitle();
            var title = AtTitle;
            yield return At("title");
            title.Show(0);
            yield return At("new-1-company");
            title.Open.Turn(1);
            yield return At("new-2-level");
            title.Show(1);
            yield return At("saves");
            title.Open.Turn(1);
            yield return At("saves-import");
            title.Show(2);
            for (int page = 0; page < 6; page++)
            {
                title.Open.Turn(page);
                yield return At("settings-" + page);
            }

            title.Show(-1);
            title.Curtain.Close(Speech.T("Waking the mountain"), () => 0.6, true, () => { }); // with something to do behind it, it stays
            yield return At("curtain");
        }

        /// <param name="days">How many days are over before the one that is looked at.</param>
        public IEnumerator Game(int days)
        {
            yield return OpenGame();
            var business = Ui.Context.Business;
            Ui.ShowWelcome();
            yield return At("game-welcome");
            Ui.BeginGuide();
            Ui.Open(MainPanel.Lifts);
            Ui.Open(MainPanel.Lifts);
            yield return At("game-guide");
            for (int i = 1; i < 25 && Ui.Guide.IsOpen; i++)
            {
                Press("guide-pass");
                yield return null;
                if (Ui.Guide.IsOpen) yield return At("game-guide-" + i);
            }

            yield return At("game-planning");
            foreach (var (panel, name) in new[] { (MainPanel.Lifts, "build-lifts"), (MainPanel.Trails, "build-trails"), (MainPanel.Buildings, "build-buildings"), (MainPanel.MapViews, "map-views") })
            {
                Ui.Open(panel);
                yield return At(name);
                Ui.Open(panel);
            }

            foreach (MapView view in Enum.GetValues(typeof(MapView)))
            {
                if (!_wanted("map-" + view)) continue;
                Ui.Open(MainPanel.MapViews);
                Ui.Context.Views.Show(view);
                yield return At("map-" + view);
                Ui.Open(MainPanel.MapViews);
            }

            Ui.Context.Views.Show(MapView.None);
            // Before the first day there is nothing in the books and nobody to see.
            foreach (var stop in Windows("early-")) yield return stop;
            business.OpenSeason();
            for (int day = 0; day < days; day++)
            {
                for (int i = 0; i < 60 && business.Phase == DayPhase.Planning && !business.OpenDay(); i++) business.PassNight(24.0);
                if (business.Phase == DayPhase.Open) business.RunDay();
            }

            yield return At("report");
            Root.Query<Window>().Build().Where(Showing).ToList().ForEach(w => w.Close());
            for (int i = 0; i < 60 && business.Phase == DayPhase.Planning && !business.OpenDay(); i++) business.PassNight(24.0);
            for (int i = 0; i < 130 && business.Phase == DayPhase.Open; i++) business.Traffic.AdvanceTicks(1000);
            yield return At("open-day");
            if (_wanted("world"))
            {
                // The board at the lift speaks the language, the signs at the trails do not.
                Ui.Context.Moves.GoTo(Ui.Context.Traffic.WaitBoards.BoardOf(Ui.Context.Lifts.Lifts.Lifts[0]).transform.position, 55.0);
                yield return For(2f);
                yield return At("world");
                Ui.Context.Moves.Home();
            }

            foreach (var stop in Windows("")) yield return stop;
            foreach (var stop in Cards()) yield return stop;
        }

        /// <summary>The large resort, for long lists and crowds.</summary>
        public IEnumerator Large()
        {
            yield return Open(DemoPath, true);
            var business = Ui.Context.Business;
            business.OpenSeason();
            for (int i = 0; i < 60 && business.Phase == DayPhase.Planning && !business.OpenDay(); i++) business.PassNight(24.0);
            for (int i = 0; i < 100 && business.Phase == DayPhase.Open; i++) business.Traffic.AdvanceTicks(1000);
            yield return At("large");
            foreach (var stop in Windows("large-")) yield return stop;
            foreach (var stop in Cards("large-", 4)) yield return stop;
        }

        IEnumerable<IEnumerator> Windows(string prefix)
        {
            foreach (var (panel, name, pages) in new[] { (MainPanel.Guests, "guests", 3), (MainPanel.Resort, "resort", 3), (MainPanel.Snow, "snow", 4), (MainPanel.Money, "money", 4), (MainPanel.Season, "season", 5) })
                for (int page = 0; page < pages; page++)
                {
                    if (!_wanted(prefix + name + "-" + page)) continue;
                    Ui.OpenAt(panel, page);
                    yield return At(prefix + name + "-" + page);
                    if (Ui.Current == panel) Ui.Open(panel);
                }

            foreach (var (panel, page, name) in new[] { (MainPanel.Menu, -1, "menu"), (MainPanel.SaveGame, -1, "menu-save"), (MainPanel.Settings, 0, "menu-settings"), (MainPanel.Settings, SettingsWindow.Language, "menu-language") })
            {
                if (!_wanted(prefix + name)) continue;
                if (page < 0) Ui.Open(panel);
                else Ui.OpenAt(panel, page);
                yield return At(prefix + name);
                if (Ui.Current == panel) Ui.Open(panel);
            }
        }

        IEnumerable<IEnumerator> Cards(string prefix = "", int most = 99)
        {
            var c = Ui.Context;
            var guests = c.Guests.Roster.Guests;
            int n = 0;
            foreach (var guest in new[]
            {
                guests.FirstOrDefault(g => g.State == GuestState.Skiing), guests.FirstOrDefault(g => g.State == GuestState.Queueing), guests.FirstOrDefault(g => g.State == GuestState.Departed),
                guests.FirstOrDefault(g => g.State == GuestState.InService), guests.OrderBy(g => g.Satisfaction.Score).FirstOrDefault(),
            })
            {
                n++;
                if (guest == null) continue;
                c.Selection.Select(guest);
                yield return At(prefix + "card-guest-" + n);
            }

            n = 0;
            foreach (var lift in c.Lifts.Lifts.Lifts.Take(most))
            {
                c.Selection.Select(lift);
                yield return At(prefix + "card-lift-" + ++n);
            }

            n = 0;
            foreach (var trail in c.Trails.Network.Trails.Take(most))
            {
                c.Selection.Select(trail);
                yield return At(prefix + "card-trail-" + ++n);
            }

            n = 0;
            foreach (var site in c.Buildings.Plan.Sites.Take(most))
            {
                c.Selection.Select(site);
                yield return At(prefix + "card-building-" + ++n);
            }

            c.Selection.Clear();
        }

        // ---- Tools ----

        IEnumerator At(string name)
        {
            if (_wanted(name)) yield return _stop(name);
        }

        /// <summary>Saves without a disk, two of them with names that a player gave.</summary>
        static SampleCampaign Saves(bool atTitle)
        {
            string folder = Path.Combine(Application.dataPath, "_Project/Interface/Pictures");
            var pictures = new[] { "NewEngland.jpg", "LiftLine.jpg" }.Select(f => File.ReadAllBytes(Path.Combine(folder, f))).ToArray();
            var campaign = new SampleCampaign(false);
            int next = 0;
            campaign.TakePicture = () => pictures[next++ % pictures.Length];
            campaign.Save("雪季第一天");
            campaign.Save("Before the very last storm of the winter");
            campaign.TakePicture = null;
            if (atTitle) campaign.ReturnToTitle();
            return campaign;
        }

        IEnumerator Open(string path, bool byPath)
        {
            void Loaded(Scene scene, LoadSceneMode mode)
            {
                Object.FindAnyObjectByType<ResortUi>().Campaign = Campaign = Saves(false);
                var b = Object.FindAnyObjectByType<ResortBusiness>();
                b.Preseason = true;
                b.FixedWeather = day => new DayWeather(-9, -4, snowCm: day < 9 ? 14 : day % 4 == 0 ? 6 : 0, windKmh: 18, gustKmh: 38);
            }

            PlayerPrefs.SetInt("ui.welcomed", 1);
            SceneManager.sceneLoaded += Loaded;
            if (byPath) yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            else SceneManager.LoadScene(path);
            yield return null;
            SceneManager.sceneLoaded -= Loaded;
            Ui = Object.FindAnyObjectByType<ResortUi>();
            while (Ui.Context == null) yield return null;
            _document = Ui.GetComponent<UIDocument>();
            Draw(Ui.Context.View);
            yield return For(4f); // the curtain rises
            var business = Ui.Context.Business;
            for (int i = 0; i < 20 && !business.CanOpenSeason; i++) business.WaitADay();
        }

        public static bool Showing(VisualElement e)
        {
            for (var at = e; at != null; at = at.hierarchy.parent)
                if (at.resolvedStyle.display == DisplayStyle.None || at.resolvedStyle.visibility == Visibility.Hidden || at.resolvedStyle.opacity < 0.05f) return false;
            return true;
        }

        void Press(string name)
        {
            var button = Root.Q<Button>(name);
            if (button == null) return;
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        void Draw(Camera camera)
        {
            if (Screen == null)
            {
                Screen = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Screen.Create();
            }

            camera.targetTexture = Screen;
            if (_document.panelSettings == null) return;
            _document.panelSettings.targetTexture = Screen;
            _document.panelSettings.clearColor = false;
        }

        public static IEnumerator For(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
            yield return null; // not WaitForEndOfFrame: in batch mode it never comes
        }
    }
}
#endif
