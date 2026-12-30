using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Saves;
using ChairliftCo.Core.Simulation;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Viewing;
using UnityEngine;
using UnityEngine.SceneManagement;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Simulation
{
    /// <summary>
    /// Starts, saves and loads companies (M12.6–12.8). There is one in every scene: beside the title screen, where no company is, and beside the
    /// <see cref="ResortBusiness"/> of the resort. What a new scene is to begin with is handed over from the old one. The game is written down
    /// between two frames, when every tick is finished; making bytes of it and all work on files is done by the <see cref="SaveLibrary"/>'s worker.
    /// A resort scene that nothing was handed to (played from the editor) has a company of its own that is never saved by itself.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-200)] // before anything asks for the money, the guests or the mountain
    [AddComponentMenu("Chairlift & Co./Campaign")]
    public sealed class Campaign : MonoBehaviour, ICampaign
    {
        public const string TitleScene = "Assets/_Project/Scenes/Title.unity", ResortScene = "Assets/_Project/Scenes/StarterResort.unity";
        const string AutosaveKey = "chairlift.autosave", MinutesKey = "chairlift.autosave-minutes";

        /// <summary>Frames for the pictures of forest, snow and buildings to be drawn before the curtain opens.</summary>
        const int FramesToSettle = 3;

        /// <summary>What the next scene begins with.</summary>
        sealed class Handover
        {
            public NewCompany New;
            public CompanyState Saved;
            public SaveSummary Save;
            public string Print;
            public SaveTask Task;
            public bool Title;
        }

        sealed class Request
        {
            public SaveTask Task;
            public string Name, Id;
            public SaveKind Kind;
        }

        static Handover s_next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => (s_next, DataFolder) = (null, null);

        /// <summary>Where saves are kept; null for the player's own folder. Tests have another one.</summary>
        public static string DataFolder { get; set; }

        readonly Queue<Request> _asked = new Queue<Request>();
        SaveLibrary _library;
        Handover _start;
        ResortBusiness _business;
        DemoResortBuilder _builder;
        CompanyState _company; // names and settings only
        bool _ownCompany, _restored, _ready, _goesOn, _handedOver, _quitting;
        int _frames;
        double _played, _sinceSave;
        CompanyState _saved; // the clock, view and playing time of the last save
        string _savedAs, _savedPrint; // its id and its short name
        (int Entries, int Day, long Ticks, double Hours) _savedMoment;
        SaveTask _leaving;

        // ---- Beginning ----

        void Awake()
        {
            _start = s_next;
            s_next = null;
            _business = GetComponent<ResortBusiness>();
            AtTitle = _business == null || _start?.Title == true;
            Loading = _start?.Task;
            string folder = DataFolder ?? Application.persistentDataPath;
            _library = new SaveLibrary(Path.Combine(folder, "Saves"), Path.Combine(folder, "Shared"), CompanyFile.Problem);
            _library.Changed += () => SavesChanged?.Invoke();
            Application.wantsToQuit += MayQuit;
            if (_business == null) return;

            _builder = _business.Traffic.Terrain.GetComponent<DemoResortBuilder>();
            _ownCompany = _start == null || AtTitle;
            if (_ownCompany)
            {
                _company = CompanyState.Begin(new NewCompany { ResortName = "Starter Resort" }, _business.Guests.Seed);
                return;
            }

            _company = _start.Saved?.Outline() ?? CompanyState.Begin(_start.New, _start.New.Seed ?? Guid.NewGuid().GetHashCode() & int.MaxValue);
            var funds = GetComponent<ResortFunds>();
            funds.Economy = CompanyEconomy.Of(_company.Difficulty, _company.Sandbox, _company.FirstYear);
            funds.StartingCash = funds.Economy.StartingCashDollars;
            funds.Sandbox = _start.Saved?.Finance.Unlimited ?? DifficultyPreset.Of(_company.Difficulty).UnlimitedCash;
            _business.Guests.GameSeed = _company.Seed;
            _business.OpenAtStart = false;
            if (_start.Saved != null && _builder != null) _builder.BuildOnStart = false;
        }

        void OnDestroy()
        {
            Application.wantsToQuit -= MayQuit;
            _library?.Finish();
        }

        void OnApplicationQuit() => _library?.Finish(); // whatever was begun gets onto the disk

        void Update()
        {
            _library.Step();
            if (AtTitle) return;
            if (!_ready)
            {
                Settle();
                return;
            }

            double seconds = Math.Min(Time.unscaledDeltaTime, 1.0);
            _played += seconds;
            _sinceSave += seconds;
        }

        /// <summary>The first frames: puts the saved game into the empty scene, and waits until everything stands.</summary>
        void Settle()
        {
            if (_start?.Saved != null && !_restored)
            {
                try
                {
                    Restore(_start.Saved);
                    _restored = true;
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    _business.enabled = _business.Traffic.enabled = false;
                    Loading.Fail(SaveProblem.Failed, T("This game could not be put back together ({0}). The save is still there, unchanged.", e.Message));
                    Go(new Handover { Title = true, Task = Loading });
                    AtTitle = true;
                    return;
                }
            }

            if (_builder != null && _builder.isActiveAndEnabled && _builder.BuildOnStart && _builder.LastReport == null) return;
            if (++_frames < FramesToSettle) return;
            _ready = true;
            _business.MorningCame += b => SaveByItself("Morning", SaveKind.Automatic);
            _business.PhaseChanged += DayTurned;
            var load = Loading;
            Loading = null;
            if (_restored)
            {
                _business.Clock.SetSpeed(GameSpeeds.All[GameSpeeds.IndexOf(_start.Saved.Clock.Speed)]); // the interface begins a first day at a speed of its own; an older game may have had another
                if (_goesOn) _business.TimePasses = true;
            }

            var save = _start?.Save;
            _start = null;
            load?.Succeed(save);
        }

        void Restore(CompanyState saved)
        {
            _business.Funds.Ledger.Restore(saved.Finance.Ledger);
            _business.Restore(saved.Resorts.First(r => r.Id == saved.ActiveResort));
            _business.Clock.Clock.Restore(saved.Clock);
            _goesOn = _business.TimePasses;
            _business.TimePasses = false; // until everything stands
            var eye = Eye();
            if (eye != null && saved.View.DistanceMeters > 0.0 && eye.EnsureRig())
            {
                var v = saved.View;
                var focus = _business.Traffic.Terrain.HeightField.Frame.MapToWorld(new MapPoint(v.East, v.North), v.HeightMeters);
                eye.Look(new CameraPose(new Vector3d(focus.X, focus.Y, focus.Z), v.YawDegrees, v.PitchDegrees, v.DistanceMeters));
            }

            _played = saved.PlayedSeconds;
            Remember(saved, _start.Save.Id, _start.Print, Moment());
        }

        static OrbitCameraController Eye() => FindAnyObjectByType<OrbitCameraController>();

        // ---- Starting, leaving ----

        public bool AtTitle { get; private set; }
        public SaveTask Loading { get; private set; }

        public void StartNew(NewCompany company)
        {
            string problem = company.Problem();
            if (problem != null) throw new ArgumentException(problem, nameof(company));
            Go(new Handover { New = company, Task = new SaveTask(SaveTaskKind.Load) });
        }

        /// <summary>The same company from its first day, with the same winters. Its saves stay: this is another one. False when it has none of its own.</summary>
        public bool StartAgain()
        {
            if (_company == null || _ownCompany) return false;
            StartNew(_company.ToNewCompany());
            return true;
        }

        public void ReturnToTitle() => Go(new Handover { Title = true });

        void Go(Handover next)
        {
            if (!next.Title) Loading = next.Task;
            s_next = next;
            bool title = next.Title && SceneUtility.GetBuildIndexByScenePath(TitleScene) >= 0;
            SceneManager.LoadScene(title ? TitleScene : ResortScene);
        }

        public SaveTask Load(string id)
        {
            var task = new SaveTask(SaveTaskKind.Load);
            if (Loading is { IsDone: false }) return task.Fail(SaveProblem.Busy, T("A game is being loaded already."));
            Loading = task;
            task.Finished += t =>
            {
                if (!t.Succeeded && !_handedOver) Loading = null; // the running game goes on
            };
            return _library.Load(task, id, Read, (summary, read) =>
            {
                _handedOver = true;
                Go(new Handover { Saved = read.Company, Print = read.Print, Save = summary, Task = task });
            });
        }

        static (CompanyState Company, string Print) Read(SaveSummary summary, byte[] game)
        {
            var company = CompanyFile.Read(game, summary.SchemaVersion);
            if (company.Id != summary.CompanyId || !CompanyFile.IsCurrent(game, summary.SchemaVersion)) // imported beside the company it was made from, or an earlier version's
            {
                company.Id = summary.CompanyId;
                game = CompanyFile.Write(company);
            }

            return (company, CompanyFile.Print(game));
        }

        public void Quit()
        {
            _quitting = true;
            Application.Quit();
        }

        public event Action<SaveTask> QuitAsked;

        /// <summary>The window is being closed. False while there is something to save first, or to ask; the game then ends by itself when that is done.</summary>
        public bool MayQuit()
        {
            if (_quitting || !HasSomethingToLose()) return true;
            if (_leaving != null) return false;
            if (Autosave && !_ownCompany)
            {
                _leaving = SaveAutomatically();
                TakeAsked();
                _leaving.Finished += t =>
                {
                    _leaving = null;
                    if (t.Succeeded) Quit();
                    else AskOrQuit(t);
                };
                return false;
            }

            if (QuitAsked == null) return true;
            QuitAsked(null);
            return false;
        }

        void AskOrQuit(SaveTask failed)
        {
            if (QuitAsked != null) QuitAsked(failed);
            else Quit();
        }

        // ---- Saving ----

        public IReadOnlyList<SaveSummary> Saves => _library.Saves;
        public bool ReadingSaves => _library.Reading;
        public event Action SavesChanged;
        public SaveSummary Latest => _library.Latest;
        public Func<byte[]> TakePicture { get; set; }
        public bool TimeHeld { get; set; }
        public event Action<SaveTask> SaveStarted;

        public bool Autosave
        {
            get => PlayerPrefs.GetInt(AutosaveKey, 1) != 0;
            set => PlayerPrefs.SetInt(AutosaveKey, value ? 1 : 0);
        }

        public int AutosaveMinutes
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(MinutesKey, AutosaveLimits.Default), AutosaveLimits.Least, AutosaveLimits.Most);
            set => PlayerPrefs.SetInt(MinutesKey, Mathf.Clamp(value, AutosaveLimits.Least, AutosaveLimits.Most));
        }

        public SaveTask Save(string name) =>
            NewCompany.ProblemWithName(name, "save") is string problem ? new SaveTask(SaveTaskKind.Save).Fail(SaveProblem.BadName, problem) : Ask(name.Trim(), SaveKind.Manual);

        public SaveTask Overwrite(string id)
        {
            var old = Saves.FirstOrDefault(s => s.Id == id && s.Kind == SaveKind.Manual);
            return old == null ? new SaveTask(SaveTaskKind.Save).Fail(SaveProblem.Missing, T("This save is not there any more.")) : Ask(old.Name, SaveKind.Manual, id);
        }

        public SaveTask SaveAutomatically() => Ask("On leaving", SaveKind.Automatic);

        void DayTurned(ResortBusiness business)
        {
            if (business.Phase != DayPhase.Planning) return;
            if (business.SeasonEnded != null) SaveByItself("Winter " + business.Calendar.NameOf(business.Calendar.SeasonOf(business.Day - 1)), SaveKind.SeasonEnd);
            else SaveByItself("End of the day", SaveKind.Automatic);
        }

        /// <summary>An automatic save, unless one of this frame is waiting already; the later one then has the better name.</summary>
        void SaveByItself(string name, SaveKind kind)
        {
            if (!Autosave || _ownCompany || Loading != null) return;
            var waiting = _asked.FirstOrDefault(r => r.Kind != SaveKind.Manual);
            if (waiting == null) Ask(name, kind);
            else if (waiting.Kind == SaveKind.Automatic) (waiting.Name, waiting.Kind) = (name, kind);
        }

        SaveTask Ask(string name, SaveKind kind, string id = null)
        {
            var task = new SaveTask(SaveTaskKind.Save, kind != SaveKind.Manual);
            if (!_ready || AtTitle) return task.Fail(SaveProblem.Busy, T("There is no game to save."));
            if (Loading != null) return task.Fail(SaveProblem.Busy, T("Another game is being loaded."));
            _asked.Enqueue(new Request { Task = task, Name = name, Kind = kind, Id = id });
            SaveStarted?.Invoke(task);
            return task;
        }

        void LateUpdate()
        {
            if (!_ready || AtTitle) return;
            if (_sinceSave >= AutosaveMinutes * 60.0 && !_library.Busy)
            {
                _sinceSave = 0.0;
                if (HasSomethingToLose()) SaveByItself("During the game", SaveKind.Automatic);
            }

            TakeAsked();
        }

        /// <summary>Writes the game down for all who asked. Called when no tick is half done: after all updates of a frame, or between two.</summary>
        void TakeAsked()
        {
            while (_asked.Count > 0)
            {
                var r = _asked.Dequeue();
                try
                {
                    Write(r);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    r.Task.Fail(SaveProblem.Failed, T("The game could not be saved ({0}). It goes on; try it again.", e.Message));
                }
            }
        }

        void Write(Request r)
        {
            var state = Capture(); // first: whoever was in a building just sold is seen to, and that may be in the books
            var summary = Current;
            (summary.Name, summary.Kind) = (r.Name, r.Kind);
            var books = _business.Funds.Ledger.Capture();
            var moment = Moment();
            string print = null;
            _sinceSave = 0.0;
            _library.Save(r.Task, summary, Picture(), () =>
            {
                state.Finance.Ledger = books.ToState();
                if (CompanyFile.ProblemWith(state) is string problem) throw new SaveException(SaveProblem.Failed, T("The game could not be saved as it is just now: {0}", Retell(problem))); // better told than found out when it is loaded
                byte[] game = CompanyFile.Write(state);
                print = CompanyFile.Print(game);
                return game;
            }, r.Id, done => Remember(state, done.Id, print, moment));
        }

        byte[] Picture()
        {
            try
            {
                return TakePicture?.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return null;
            }
        }

        /// <summary>The company as it is now; the ledger is still missing, which the worker brings into its columns.</summary>
        CompanyState Capture()
        {
            var state = _company.Outline();
            state.PlayedSeconds = _played;
            state.Finance = new CompanyState.FinanceState { Unlimited = _business.Funds.Unlimited };
            state.Clock = _business.Clock.Clock.Capture();
            var resort = _business.Capture();
            (resort.Name, resort.RegionId) = (state.Resorts[0].Name, state.Resorts[0].RegionId);
            state.Resorts[0] = resort;
            if (TimeHeld && resort.Business.Open) state.Clock.Paused = false;
            else if (TimeHeld) resort.Business.Watching = true;
            var eye = Eye();
            if (eye == null || eye.Rig == null) return state;
            var pose = eye.Rig.Pose;
            var focus = _business.Traffic.Terrain.HeightField.Frame.WorldToMap(new WorldPosition(pose.Focus.X, pose.Focus.Y, pose.Focus.Z));
            state.View = new CompanyState.ViewState { East = focus.East, North = focus.North, HeightMeters = pose.Focus.Y, YawDegrees = pose.YawDegrees, PitchDegrees = pose.PitchDegrees, DistanceMeters = pose.Distance };
            return state;
        }

        public SaveSummary Current
        {
            get
            {
                if (AtTitle) return null;
                var region = WorldRegion.Find(_company.Resorts[0].RegionId);
                if (!_ready) // for the signs that are put up meanwhile
                    return _start?.Save ?? new SaveSummary
                    {
                        Name = _company.Resorts[0].Name, CompanyId = _company.Id, CompanyName = _company.Name, ResortName = _company.Resorts[0].Name, WorldName = region.WorldName, RegionName = region.Name,
                        Difficulty = _company.Difficulty, Satisfaction = double.NaN, GameVersion = Application.version, SchemaVersion = SaveSchema.Current,
                    };
                var b = _business;
                var ledger = b.Funds.Ledger;
                bool night = b.Phase == DayPhase.Planning && b.SeasonEnded == null && b.Operations != null;
                int day = night ? b.Operations.Day : b.Today;
                return new SaveSummary
                {
                    Name = _company.Resorts[0].Name, CompanyId = _company.Id, CompanyName = _company.Name, ResortName = _company.Resorts[0].Name, WorldName = region.WorldName, RegionName = region.Name,
                    Difficulty = _company.Difficulty, GameTime = b.Calendar.DateOf(day).AddSeconds(Math.Floor(b.Hour * 3600.0)), Day = day, Season = b.Calendar.SeasonOf(day), SeasonsCompleted = b.Season - 1,
                    CashCents = ledger.CashCents, LoanCents = ledger.DebtCents, UnlimitedCash = b.Funds.Unlimited,
                    Satisfaction = b.Days.LastOrDefault(d => d.Visitors.Admitted > 0)?.Visitors.AverageSatisfaction ?? double.NaN,
                    PlaytimeSeconds = _played, SavedAtUtc = DateTime.UtcNow, GameVersion = Application.version, SchemaVersion = SaveSchema.Current,
                };
            }
        }

        // ---- What would be lost ----

        public bool HasUnsavedProgress => HasSomethingToLose();

        /// <summary>
        /// The time, the day and the money tell it at once when the game went on. When they stand still the player may still have built for nothing,
        /// named or ordered something: then the whole game is compared with what was saved.
        /// </summary>
        bool HasSomethingToLose()
        {
            if (!_ready || AtTitle) return false;
            if (_saved == null || _savedMoment != Moment()) return true;
            var now = Capture();
            now.Finance.Ledger = _business.Funds.Ledger.Capture().ToState();
            (now.View, now.PlayedSeconds, now.Clock.Speed, now.Clock.Paused) = (_saved.View, _saved.PlayedSeconds, _saved.Clock.Speed, _saved.Clock.Paused);
            return CompanyFile.Print(CompanyFile.Write(now)) != _savedPrint;
        }

        void Remember(CompanyState saved, string id, string print, (int, int, long, double) moment)
        {
            _saved = saved.Outline();
            (_saved.View, _saved.PlayedSeconds, _saved.Clock) = (saved.View, saved.PlayedSeconds, saved.Clock);
            (_savedAs, _savedPrint, _savedMoment) = (id, print, moment);
        }

        (int, int, long, double) Moment() => (_business.Funds.Ledger.Entries.Count, _business.Day, _business.Clock.TickCount, _business.Operations?.Hours ?? 0.0);

        // ---- The files ----

        public SaveTask Rename(string id, string name) =>
            NewCompany.ProblemWithName(name, "save") is string problem ? new SaveTask(SaveTaskKind.Rename).Fail(SaveProblem.BadName, problem) : _library.Rename(id, name.Trim());

        public SaveTask Delete(string id) => _library.Delete(id, () =>
        {
            if (id == _savedAs) _saved = null; // the running game is in no file any more
        });

        public SaveTask Recover(string id) => _library.Recover(id);
        public string SharedFolder => _library.SharedFolder;
        public IReadOnlyList<string> FilesToImport() => _library.FilesToImport();
        public SaveTask Export(string id, string path = null) => _library.Export(id, path);
        public SaveTask Import(string path) => _library.Import(path);
        public byte[] PictureOf(string id) => _library.PictureOf(id);
    }
}
