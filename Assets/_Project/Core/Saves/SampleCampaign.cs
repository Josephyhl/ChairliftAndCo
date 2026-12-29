using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Companies;

namespace ChairliftCo.Core.Saves
{
    /// <summary>
    /// Made-up saves behind <see cref="ICampaign"/>, for the menus to be built and tested without the simulation or the disk: every kind and condition
    /// of save, in memory. Tasks end at once, or when <see cref="FinishTask"/> is called while <see cref="Hold"/> is on; <see cref="FailNext"/> makes one fail.
    /// </summary>
    public sealed class SampleCampaign : ICampaign
    {
        readonly List<SaveSummary> _saves = new List<SaveSummary>();
        readonly Dictionary<string, byte[]> _pictures = new Dictionary<string, byte[]>();
        Action _finish;
        int _nextId = 1;

        public SampleCampaign(bool atTitle = true)
        {
            AtTitle = atTitle;
            var birch = Company("birch", "Birch Hill Holdings", "Birch Hill", GameDifficulty.Normal);
            Add(birch, "Before the new quad", SaveKind.Manual, new DateTime(2027, 1, 16, 12, 24, 0), 77, 1, 118_250_00, 40_000_00, 78.4, 21_400);
            Add(birch, "Morning", SaveKind.Automatic, new DateTime(2027, 1, 17, 8, 0, 0), 78, 1, 121_930_50, 40_000_00, 81.0, 22_100);
            Add(birch, "Winter 2026–27", SaveKind.SeasonEnd, new DateTime(2027, 3, 31, 18, 0, 0), 151, 1, 402_116_25, 0, 84.2, 41_800, completed: 1);
            var north = Company("north", "North Star Resorts", "Cold Brook", GameDifficulty.Hard);
            Add(north, "First snow", SaveKind.Manual, new DateTime(2031, 11, 21, 21, 40, 0), 21, 1, -1_204_75, 60_000_00, double.NaN, 3_900).Condition = SaveCondition.Recoverable;
            Add(north, "Broken", SaveKind.Manual, new DateTime(2031, 12, 2, 9, 0, 0), 32, 1, 0, 0, double.NaN, 5_000).Condition = SaveCondition.Damaged;
            var later = Add(Company("later", "Tomorrow, Inc.", "Farther Mountain", GameDifficulty.Easy), "From the future", SaveKind.Manual, new DateTime(2028, 2, 1, 10, 0, 0), 244, 2, 990_000_00, 0, 88.0, 90_000, completed: 1);
            later.Condition = SaveCondition.Newer;
            later.GameVersion = "9.0.0";
            later.SchemaVersion = 99;
            var sandbox = Company("sandbox", "Playground", "Anything Goes", GameDifficulty.Sandbox);
            Add(sandbox, "Forty lifts", SaveKind.Manual, new DateTime(2026, 12, 25, 11, 11, 0), 55, 1, 0, 0, 91.5, 7_200).UnlimitedCash = true;
            Current = atTitle ? null : Copy(_saves[1], null);
        }

        public bool Hold { get; set; }
        public SaveProblem? FailNext { get; set; }
        public NewCompany Started { get; private set; }
        public bool HasQuit { get; private set; }

        public void FinishTask()
        {
            var finish = _finish;
            _finish = null;
            finish?.Invoke();
        }

        /// <summary>The player closes the window.</summary>
        public void CloseWindow(SaveTask failed = null) => QuitAsked?.Invoke(failed);

        public bool AtTitle { get; private set; }
        public SaveSummary Current { get; private set; }
        public bool HasUnsavedProgress { get; set; } = true;
        public SaveTask Loading { get; private set; }

        public void StartNew(NewCompany company)
        {
            string problem = company.Problem();
            if (problem != null) throw new ArgumentException(problem, nameof(company));
            Started = company;
            AtTitle = false;
            Current = Company("new", company.CompanyName, company.ResortName, company.Difficulty);
            Current.GameTime = new DateTime(company.Year, 11, 1, 8, 0, 0);
            Current.CashCents = DifficultyPreset.Of(company.Difficulty).StartingCashDollars * 100;
        }

        public void ReturnToTitle()
        {
            AtTitle = true;
            Current = null;
        }

        public void Quit() => HasQuit = true;
        public event Action<SaveTask> QuitAsked;
        public IReadOnlyList<SaveSummary> Saves => _saves.OrderByDescending(s => s.SavedAtUtc).ToList();
        public bool ReadingSaves { get; set; }
        public event Action SavesChanged;
        public SaveSummary Latest => Saves.FirstOrDefault(s => s.Condition == SaveCondition.Good);

        public SaveTask Save(string name)
        {
            string problem = NewCompany.ProblemWithName(name, "save");
            return problem != null ? new SaveTask(SaveTaskKind.Save).Fail(SaveProblem.BadName, problem) : Store(name, SaveKind.Manual, null);
        }

        public SaveTask Overwrite(string id) => Find(id) is SaveSummary s ? Store(s.Name, s.Kind, id) : Missing(SaveTaskKind.Save);
        public SaveTask SaveAutomatically() => Store("On leaving", SaveKind.Automatic, null);

        SaveTask Store(string name, SaveKind kind, string id)
        {
            var task = new SaveTask(SaveTaskKind.Save, kind == SaveKind.Automatic);
            if (Current == null) return task.Fail(SaveProblem.Busy, "There is no game to save.");
            byte[] picture = TakePicture?.Invoke();
            SaveStarted?.Invoke(task);
            return Run(task, () =>
            {
                var save = Copy(Current, id ?? "sample-" + _nextId++);
                save.Name = name;
                save.Kind = kind;
                save.SavedAtUtc = DateTime.UtcNow;
                save.HasPicture = picture != null;
                _saves.RemoveAll(s => s.Id == save.Id);
                _saves.Add(save);
                _pictures[save.Id] = picture;
                HasUnsavedProgress = false;
                return save;
            });
        }

        public SaveTask Load(string id) => On(id, SaveTaskKind.Load, s =>
        {
            AtTitle = false;
            Current = Copy(s, null);
        }, needsGood: true);

        public SaveTask Rename(string id, string name) =>
            NewCompany.ProblemWithName(name, "save") is string problem ? new SaveTask(SaveTaskKind.Rename).Fail(SaveProblem.BadName, problem) : On(id, SaveTaskKind.Rename, s => s.Name = name);

        public SaveTask Delete(string id) => On(id, SaveTaskKind.Delete, s => _saves.Remove(s));
        public SaveTask Recover(string id) => On(id, SaveTaskKind.Recover, s => s.Condition = SaveCondition.Good);
        public string SharedFolder => "/Shared";
        public IReadOnlyList<string> FilesToImport() => new[] { SharedFolder + "/Birch Hill.chairlift" };
        public SaveTask Export(string id, string path = null) => On(id, SaveTaskKind.Export, s => { }, needsGood: true);

        public SaveTask Import(string path) => Run(new SaveTask(SaveTaskKind.Import), () =>
        {
            var save = Copy(_saves[0], "sample-" + _nextId++);
            save.CompanyId = save.Id;
            save.SavedAtUtc = DateTime.UtcNow;
            _saves.Add(save);
            return save;
        });

        public byte[] PictureOf(string id) => id != null && _pictures.TryGetValue(id, out var picture) ? picture : null;
        public Func<byte[]> TakePicture { get; set; }
        public bool TimeHeld { get; set; }
        public bool Autosave { get; set; } = true;
        public int AutosaveMinutes { get; set; } = AutosaveLimits.Default;
        public event Action<SaveTask> SaveStarted;

        SaveSummary Find(string id) => _saves.Find(s => s.Id == id);
        static SaveTask Missing(SaveTaskKind kind) => new SaveTask(kind).Fail(SaveProblem.Missing, "This save is not there any more.");

        SaveTask On(string id, SaveTaskKind kind, Action<SaveSummary> act, bool needsGood = false)
        {
            var save = Find(id);
            if (save == null) return Missing(kind);
            if (needsGood && save.Condition != SaveCondition.Good)
                return new SaveTask(kind).Fail(save.Condition == SaveCondition.Newer ? SaveProblem.NewerVersion : SaveProblem.Damaged, save.Condition == SaveCondition.Newer ? "This save comes from a later version of the game." : "This save is damaged.");
            var task = new SaveTask(kind);
            if (kind == SaveTaskKind.Load) Loading = task;
            return Run(task, () =>
            {
                act(save);
                return save;
            });
        }

        SaveTask Run(SaveTask task, Func<SaveSummary> act)
        {
            void Finish()
            {
                var problem = FailNext;
                FailNext = null;
                Loading = null;
                if (problem.HasValue)
                {
                    task.Fail(problem.Value, "It did not work: " + problem.Value + ".");
                    return;
                }

                var save = act();
                SavesChanged?.Invoke();
                task.Succeed(save, task.Kind == SaveTaskKind.Export ? SharedFolder + "/" + save.Name + ".chairlift" : null);
            }

            if (Hold) _finish = Finish;
            else Finish();
            return task;
        }

        static SaveSummary Company(string id, string company, string resort, GameDifficulty difficulty)
        {
            var region = WorldRegion.All[0];
            return new SaveSummary { CompanyId = id, CompanyName = company, ResortName = resort, WorldName = region.WorldName, RegionName = region.Name, Difficulty = difficulty, Day = 1, Season = 1, GameVersion = "0.2.0", SchemaVersion = 1 };
        }

        SaveSummary Add(SaveSummary company, string name, SaveKind kind, DateTime time, int day, int season, long cash, long loan, double satisfaction, double playtime, int completed = 0)
        {
            var save = Copy(company, "sample-" + _nextId++);
            save.Name = name;
            save.Kind = kind;
            save.GameTime = time;
            save.Day = day;
            save.Season = season;
            save.SeasonsCompleted = completed;
            save.CashCents = cash;
            save.LoanCents = loan;
            save.Satisfaction = satisfaction;
            save.PlaytimeSeconds = playtime;
            save.SavedAtUtc = new DateTime(2026, 12, 28, 20, 0, 0, DateTimeKind.Utc).AddHours(-5 * _saves.Count);
            save.SizeBytes = 900_000;
            _saves.Add(save);
            return save;
        }

        static SaveSummary Copy(SaveSummary s, string id) => new SaveSummary
        {
            Id = id, Name = s.Name, Kind = s.Kind, Condition = s.Condition, CompanyId = s.CompanyId, CompanyName = s.CompanyName, ResortName = s.ResortName, WorldName = s.WorldName,
            RegionName = s.RegionName, Difficulty = s.Difficulty, GameTime = s.GameTime, Day = s.Day, Season = s.Season, SeasonsCompleted = s.SeasonsCompleted, CashCents = s.CashCents,
            LoanCents = s.LoanCents, UnlimitedCash = s.UnlimitedCash, Satisfaction = s.Satisfaction, PlaytimeSeconds = s.PlaytimeSeconds, SavedAtUtc = s.SavedAtUtc, GameVersion = s.GameVersion,
            SchemaVersion = s.SchemaVersion, SizeBytes = s.SizeBytes, HasPicture = s.HasPicture,
        };
    }
}
