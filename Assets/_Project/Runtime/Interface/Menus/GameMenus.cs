using System;
using System.Collections.Generic;
using ChairliftCo.Core.Saves;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// Everything of the running game that has to do with its menus (12B.6, 12B.7): the menu and what it leads to, the veil that keeps clicks from the
    /// mountain meanwhile, the pictures and the news of saves, and the curtain on the way in and out. <see cref="ResortUi"/> opens and closes them
    /// like its other panels. Without <see cref="ICampaign"/> there is only the menu and its settings.
    /// </summary>
    public sealed class GameMenus : IDisposable
    {
        /// <summary>Frames the mountain is drawn behind the curtain before it opens: the first ones are long.</summary>
        const int FramesToStand = 3;

        readonly UiContext _ui;
        readonly Dictionary<MainPanel, Window> _windows = new Dictionary<MainPanel, Window>();
        readonly VisualElement _veil;
        readonly SaveSign _sign;
        readonly Departure _departure;
        readonly MenuWindow _menu;
        readonly KeyWalk _walk;
        readonly Func<byte[]> _takePicture;
        SaveTask _loading;
        int _frames;

        /// <param name="again">The interface is put up anew in the middle of a game, so no curtain hides it.</param>
        public GameMenus(UiContext ui, VisualElement root, Action<MainPanel> open, Action<MainPanel> shut, Action help, Func<VisualElement> ahead, bool again = false)
        {
            _ui = ui;
            Curtain = new Curtain();
            _departure = new Departure(ui, Curtain);
            _veil = Kit.Box("veil veil--menu");
            _veil.pickingMode = PickingMode.Position;
            _veil.Show(false);
            _sign = new SaveSign();
            void Back() => open(MainPanel.Menu);
            _windows[MainPanel.Menu] = _menu = new MenuWindow(ui, _departure, open, help, () => shut(MainPanel.Menu));
            _windows[MainPanel.Settings] = new SettingsWindow(ui, Back);
            _walk = new KeyWalk(root, () => Curtain.IsClosed ? null : ahead() ?? (IsOpen ? _windows[Panel] : null));
            if (ui.Campaign == null) return;
            var picture = new GamePicture(ui.View);
            _windows[MainPanel.SaveGame] = new SaveGameWindow(ui, picture, Back);
            _windows[MainPanel.LoadGame] = new SavesWindow(ui, _departure.Load, Back);
            ui.Campaign.TakePicture = _takePicture = picture.AsJpeg;
            ui.Campaign.SaveStarted += Saving;
            ui.Campaign.SavesChanged += _menu.AskAgain;
            ui.Campaign.QuitAsked += _departure.Quit;
            if (again) return;
            _loading = ui.Campaign.Loading;
            Curtain.Close(T("Opening {0}", ui.Campaign.Current?.ResortName), () => _loading?.Progress ?? double.NaN, true);
        }

        public IReadOnlyDictionary<MainPanel, Window> Windows => _windows;
        public Curtain Curtain { get; }
        public KeyWalk Walk => _walk;

        /// <summary>The menu or what it leads to: there time stands still, and nothing behind it can be clicked.</summary>
        public static bool IsMenu(MainPanel panel) => panel >= MainPanel.Menu;

        /// <summary>The one that is open, or none.</summary>
        public MainPanel Panel { get; private set; }

        public bool IsOpen => Panel != MainPanel.None;

        /// <summary>Puts the menus on the screen, in front of the panels and behind what is asked.</summary>
        public void AddTo(VisualElement hud)
        {
            hud.With(_sign, _veil);
            foreach (var window in _windows.Values) hud.Add(window);
        }

        /// <summary>Tells which panel shows now.</summary>
        public void Show(MainPanel panel)
        {
            Panel = IsMenu(panel) ? panel : MainPanel.None;
            _veil.Show(IsOpen);
            if (!IsOpen) _walk.Forget();
        }

        /// <summary>Every frame, by real time.</summary>
        public void Step(float seconds)
        {
            Curtain.Calm = _ui.Options.ReducedMotion;
            if (Curtain.IsClosed && !Curtain.Stays && !(_loading is { IsDone: false }) && ++_frames > FramesToStand) Curtain.Open();
            Curtain.Step(seconds);
        }

        /// <summary>Whether Enter was pressed and is not for a button that the keys have walked to.</summary>
        public bool EnterPressed(Keyboard keyboard) => !_walk.OnButton && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame);

        /// <summary>A save that the game makes by itself is only a small sign, unless it fails.</summary>
        void Saving(SaveTask task)
        {
            if (!task.Automatic || Curtain.IsClosed) return;
            _sign.Follow(task);
            task.Finished += t =>
            {
                if (!t.Succeeded) _ui.Say(SaveWords.Done(t), ToastKind.Bad);
            };
        }

        public void Dispose()
        {
            foreach (var window in _windows.Values) window.Close();
            if (_ui.Campaign == null) return;
            if (_ui.Campaign.TakePicture == _takePicture) _ui.Campaign.TakePicture = null;
            _ui.Campaign.SaveStarted -= Saving;
            _ui.Campaign.SavesChanged -= _menu.AskAgain;
            _ui.Campaign.QuitAsked -= _departure.Quit;
        }
    }
}
