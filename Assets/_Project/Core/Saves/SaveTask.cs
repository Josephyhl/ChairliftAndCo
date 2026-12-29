using System;

namespace ChairliftCo.Core.Saves
{
    public enum SaveTaskKind
    {
        Save,
        Load,
        Rename,
        Delete,
        Export,
        Import,
        Recover,
    }

    /// <summary>Why something did not work, for what the game does about it. <see cref="SaveTask.Message"/> says it to the player.</summary>
    public enum SaveProblem
    {
        None,

        /// <summary>Another save or load is under way, or this is no moment for it.</summary>
        Busy,
        BadName,

        /// <summary>The save or file is not there (any more).</summary>
        Missing,
        Damaged,
        NewerVersion,

        /// <summary>The file is no saved game, or has something in it that no saved game has.</summary>
        NotASave,

        /// <summary>The disk could not be read or written: full, locked, no permission.</summary>
        Disk,

        /// <summary>A fault of the game itself.</summary>
        Failed,
    }

    /// <summary>
    /// One thing done with saves (M12.8). It always ends, once, either well or with a <see cref="Problem"/> and a sentence for the player.
    /// Short ones may have ended when the call returns; <see cref="Finished"/> is raised on the main thread and right away for whoever listens later.
    /// </summary>
    public sealed class SaveTask
    {
        Action<SaveTask> _finished;

        public SaveTask(SaveTaskKind kind, bool automatic = false)
        {
            Kind = kind;
            Automatic = automatic;
        }

        public SaveTaskKind Kind { get; }

        /// <summary>The game did it by itself; a player need only be told when it failed.</summary>
        public bool Automatic { get; }

        public bool IsDone { get; private set; }
        public bool Succeeded => IsDone && Problem == SaveProblem.None;

        /// <summary>0–1, or NaN when nobody knows.</summary>
        public double Progress { get; private set; } = double.NaN;

        public SaveProblem Problem { get; private set; }

        /// <summary>What went wrong and what can be done, for the player; null when nothing did.</summary>
        public string Message { get; private set; }

        /// <summary>The save that was made, loaded, renamed, brought in or recovered.</summary>
        public SaveSummary Save { get; private set; }

        /// <summary>The file that was written, of an export.</summary>
        public string Path { get; private set; }

        public event Action<SaveTask> Finished
        {
            add
            {
                if (IsDone) value(this);
                else _finished += value;
            }
            remove => _finished -= value;
        }

        public void Report(double progress) => Progress = progress;

        public SaveTask Succeed(SaveSummary save = null, string path = null)
        {
            Save = save;
            Path = path;
            Progress = 1.0;
            return End();
        }

        public SaveTask Fail(SaveProblem problem, string message)
        {
            if (problem == SaveProblem.None) throw new ArgumentException("A failure needs a problem.", nameof(problem));
            Problem = problem;
            Message = message ?? throw new ArgumentNullException(nameof(message));
            return End();
        }

        SaveTask End()
        {
            if (IsDone) throw new InvalidOperationException("This task has ended already.");
            IsDone = true;
            var finished = _finished;
            _finished = null;
            finished?.Invoke(this);
            return this;
        }
    }
}
