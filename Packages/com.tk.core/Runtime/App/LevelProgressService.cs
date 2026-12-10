using TK.Core.Save;
using UnityEngine;

namespace TK.Core.App
{
    /// <summary>
    /// Decides the next current index after completing <paramref name="completedIndex"/>.
    /// See <see cref="LevelAdvancePolicies"/> for the built-ins; results are clamped to the
    /// valid index range by the service.
    /// </summary>
    public delegate int LevelAdvancePolicy(int completedIndex, int levelCount);

    /// <summary>Built-in advance policies for <see cref="LevelProgressService"/>.</summary>
    public static class LevelAdvancePolicies
    {
        /// <summary>Next index, wrapping to 0 after the last level (the default).</summary>
        public static int Wrap(int completedIndex, int levelCount)
        {
            return completedIndex + 1 >= levelCount ? 0 : completedIndex + 1;
        }

        /// <summary>Next index, staying on the last level once it is reached.</summary>
        public static int Clamp(int completedIndex, int levelCount)
        {
            return Mathf.Min(completedIndex + 1, levelCount - 1);
        }
    }

    /// <summary>
    /// Tracks level progression by index: MaxUnlockedIndex (persisted) vs CurrentLevelIndex
    /// (transient). Level CONTENT loading is the game's job — this service only owns indices,
    /// so it works with any level source (JSON, scenes, prefabs, remote).
    /// Advancing wraps to 0 after the last level by default; pass a LevelAdvancePolicy (e.g.
    /// LevelAdvancePolicies.Clamp) to change that. Multiple instances can track separate
    /// progressions (Main + Master + Category tracks, ...) via distinct saveKey values.
    /// A new session starts at the frontier, except once an advance has wrapped to a lower index:
    /// from then on the current index is saved too (under <c>saveKey + ".position"</c>) and a new
    /// session resumes there, so a looping game does not restart at its last level every launch.
    /// </summary>
    public class LevelProgressService
    {
        private const string PROGRESS_KEY = "level_progress";
        private const string POSITION_SUFFIX = ".position";

        private readonly ISaveSystem _saveSystem;
        private readonly string _saveKey;
        private readonly string _positionKey;
        private readonly LevelAdvancePolicy _advancePolicy;

        public int LevelCount { get; }

        /// <summary>
        /// The level currently being played. Not persisted until an advance has wrapped (see the
        /// class summary); before that, a new session starts at <see cref="MaxUnlockedIndex"/>.
        /// </summary>
        public int CurrentLevelIndex { get; private set; }

        /// <summary>The highest unlocked level (progression frontier). Persisted.</summary>
        public int MaxUnlockedIndex { get; private set; }

        public LevelProgressService(ISaveSystem saveSystem, int levelCount,
            string saveKey = PROGRESS_KEY, LevelAdvancePolicy advancePolicy = null)
        {
            if (saveSystem == null) throw new System.ArgumentNullException(nameof(saveSystem));
            if (levelCount < 1) throw new System.ArgumentOutOfRangeException(nameof(levelCount), "At least one level is required.");
            if (string.IsNullOrWhiteSpace(saveKey)) throw new System.ArgumentException("A non-empty save key is required.", nameof(saveKey));

            _saveSystem = saveSystem;
            _saveKey = saveKey;
            _positionKey = saveKey + POSITION_SUFFIX;
            _advancePolicy = advancePolicy ?? LevelAdvancePolicies.Wrap;
            LevelCount = levelCount;
            MaxUnlockedIndex = LoadProgress();
            CurrentLevelIndex = LoadPosition() ?? MaxUnlockedIndex;
        }

        /// <summary>
        /// Starts the progression over: the frontier and the loop position are deleted from the save
        /// and both indices go back to 0. Use this rather than deleting the save key yourself.
        /// </summary>
        public void ResetProgress()
        {
            _saveSystem.Delete(_saveKey);
            _saveSystem.Delete(_positionKey);
            MaxUnlockedIndex = 0;
            CurrentLevelIndex = 0;
        }

        /// <summary>Sets the active level index (e.g. from level select) without affecting progression.</summary>
        public void SetLevelIndex(int index)
        {
            CurrentLevelIndex = Mathf.Clamp(index, 0, LevelCount - 1);
        }

        /// <summary>
        /// Advances to the next level per the advance policy (default: wrap after the last). If
        /// the new index passes MaxUnlockedIndex, the frontier is updated and persisted. Once an
        /// advance has wrapped to a lower index, the new index is persisted too, as where the next
        /// session resumes. Returns the new current index.
        /// </summary>
        public int AdvanceToNextLevel()
        {
            var completed = CurrentLevelIndex;
            CurrentLevelIndex = Mathf.Clamp(_advancePolicy(completed, LevelCount), 0, LevelCount - 1);

            if (CurrentLevelIndex > MaxUnlockedIndex)
            {
                MaxUnlockedIndex = CurrentLevelIndex;
                SaveProgress();
            }

            if (CurrentLevelIndex < completed || _saveSystem.HasKey(_positionKey))
                _saveSystem.Save(_positionKey, CurrentLevelIndex);

            return CurrentLevelIndex;
        }

        private int LoadProgress()
        {
            if (!_saveSystem.HasKey(_saveKey)) return 0;

            var index = _saveSystem.Load<int>(_saveKey, 0);
            return Mathf.Clamp(index, 0, LevelCount - 1);
        }

        // The loop position, if one is saved and still fits: a position without a frontier, or past it,
        // is what a progress reset left behind (a real one never passes the frontier), and is dropped.
        private int? LoadPosition()
        {
            if (!_saveSystem.HasKey(_positionKey)) return null;

            var position = _saveSystem.Load<int>(_positionKey, 0);
            if (!_saveSystem.HasKey(_saveKey) || position < 0 || position > MaxUnlockedIndex)
            {
                _saveSystem.Delete(_positionKey);
                return null;
            }

            return position;
        }

        private void SaveProgress()
        {
            _saveSystem.Save(_saveKey, MaxUnlockedIndex);
        }
    }
}
