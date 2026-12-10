using System;
using NUnit.Framework;
using TK.Core.App;

namespace TK.Core.Tests
{
    [TestFixture]
    public class LevelProgressServiceTests
    {
        private FakeSaveSystem _saveSystem;

        [SetUp]
        public void SetUp()
        {
            _saveSystem = new FakeSaveSystem();
        }

        // ── Constructor ──────────────────────────────────────────────

        [Test]
        public void Constructor_NoSavedProgress_MaxUnlockedStartsAtZero()
        {
            var svc = CreateService(levelCount: 5);

            Assert.AreEqual(0, svc.MaxUnlockedIndex);
        }

        [Test]
        public void Constructor_WithSavedProgress_RestoresMaxUnlocked()
        {
            _saveSystem.Save("level_progress", 3);

            var svc = CreateService(levelCount: 5);

            Assert.AreEqual(3, svc.MaxUnlockedIndex);
        }

        [Test]
        public void Constructor_WithSavedProgress_CurrentStartsAtFrontier()
        {
            _saveSystem.Save("level_progress", 2);

            var svc = CreateService(levelCount: 5);

            Assert.AreEqual(2, svc.CurrentLevelIndex);
            Assert.AreEqual(2, svc.MaxUnlockedIndex);
        }

        [Test]
        public void Constructor_ZeroLevels_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = CreateService(levelCount: 0));
        }

        [Test]
        public void Constructor_SavedProgressBeyondLevelCount_IsClamped()
        {
            _saveSystem.Save("level_progress", 99);

            var svc = CreateService(levelCount: 3);

            Assert.AreEqual(2, svc.MaxUnlockedIndex);
        }

        // ── SetLevelIndex ────────────────────────────────────────────

        [Test]
        public void SetLevelIndex_DoesNotPersist()
        {
            _saveSystem.Save("level_progress", 2);
            var svc = CreateService(levelCount: 5);

            svc.SetLevelIndex(0);

            Assert.AreEqual(2, _saveSystem.Load<int>("level_progress", -1), "Persisted value must remain at 2 (MaxUnlockedIndex).");
        }

        [Test]
        public void SetLevelIndex_DoesNotLowerMaxUnlockedIndex()
        {
            _saveSystem.Save("level_progress", 3);
            var svc = CreateService(levelCount: 5);

            svc.SetLevelIndex(1);

            Assert.AreEqual(1, svc.CurrentLevelIndex);
            Assert.AreEqual(3, svc.MaxUnlockedIndex);
        }

        [Test]
        public void SetLevelIndex_ClampsToValidRange()
        {
            var svc = CreateService(levelCount: 3);

            svc.SetLevelIndex(99);
            Assert.AreEqual(2, svc.CurrentLevelIndex);

            svc.SetLevelIndex(-5);
            Assert.AreEqual(0, svc.CurrentLevelIndex);
        }

        // ── AdvanceToNextLevel ───────────────────────────────────────

        [Test]
        public void AdvanceToNextLevel_AtFrontier_IncreasesMaxUnlocked()
        {
            _saveSystem.Save("level_progress", 2);
            var svc = CreateService(levelCount: 5);

            svc.SetLevelIndex(2); // simulate playing the frontier level

            Assert.AreEqual(3, svc.AdvanceToNextLevel());
            Assert.AreEqual(3, svc.CurrentLevelIndex);
            Assert.AreEqual(3, svc.MaxUnlockedIndex);
            Assert.AreEqual(3, _saveSystem.Load<int>("level_progress", -1));
        }

        [Test]
        public void AdvanceToNextLevel_BelowFrontier_DoesNotChangeMaxUnlocked()
        {
            _saveSystem.Save("level_progress", 3);
            var svc = CreateService(levelCount: 5);

            svc.SetLevelIndex(1); // replaying level 1

            Assert.AreEqual(2, svc.AdvanceToNextLevel());
            Assert.AreEqual(2, svc.CurrentLevelIndex);
            Assert.AreEqual(3, svc.MaxUnlockedIndex, "MaxUnlockedIndex must not decrease when advancing from a replayed level.");
            Assert.AreEqual(3, _saveSystem.Load<int>("level_progress", -1));
        }

        [Test]
        public void AdvanceToNextLevel_WrapAround_DoesNotLowerMax()
        {
            _saveSystem.Save("level_progress", 2);
            var svc = CreateService(levelCount: 3); // indices 0,1,2

            svc.SetLevelIndex(2); // simulate playing the frontier level

            Assert.AreEqual(0, svc.AdvanceToNextLevel());
            Assert.AreEqual(0, svc.CurrentLevelIndex);
            Assert.AreEqual(2, svc.MaxUnlockedIndex, "MaxUnlockedIndex must not decrease on wrap-around.");
        }

        // ── Where a looping game resumes (0.11.0) ─────────────────────

        private LevelProgressService Reopen(int levelCount, LevelAdvancePolicy policy = null) =>
            new(_saveSystem, levelCount, advancePolicy: policy);

        [Test]
        public void AfterAWrap_ANewSessionResumesWhereTheLoopIs()
        {
            var svc = Reopen(levelCount: 3);
            svc.AdvanceToNextLevel();
            svc.AdvanceToNextLevel(); // on the last level
            svc.AdvanceToNextLevel(); // wrapped to 0
            svc.AdvanceToNextLevel(); // on 1

            Assert.AreEqual(1, Reopen(levelCount: 3).CurrentLevelIndex, "not the last level, where the frontier is");
        }

        [Test]
        public void TheWrapItself_IsWhereTheNextSessionResumes()
        {
            var svc = Reopen(levelCount: 3);
            svc.AdvanceToNextLevel();
            svc.AdvanceToNextLevel();
            svc.AdvanceToNextLevel(); // wrapped to 0

            Assert.AreEqual(0, Reopen(levelCount: 3).CurrentLevelIndex);
        }

        [Test]
        public void BeforeAnyWrap_ANewSessionResumesAtTheFrontier()
        {
            var svc = Reopen(levelCount: 5);
            svc.AdvanceToNextLevel();
            svc.AdvanceToNextLevel(); // frontier 2
            svc.SetLevelIndex(0);     // replays an earlier level
            svc.AdvanceToNextLevel(); // on 1

            Assert.AreEqual(2, Reopen(levelCount: 5).CurrentLevelIndex, "a replay does not move where the game resumes");
        }

        [Test]
        public void TheClampPolicy_AlwaysResumesAtTheFrontier()
        {
            var svc = Reopen(levelCount: 3, LevelAdvancePolicies.Clamp);
            svc.AdvanceToNextLevel();
            svc.AdvanceToNextLevel(); // on the last level
            svc.AdvanceToNextLevel(); // stays there: an advance to the same index is no wrap
            svc.SetLevelIndex(0);
            svc.AdvanceToNextLevel(); // on 1

            Assert.AreEqual(2, Reopen(levelCount: 3, LevelAdvancePolicies.Clamp).CurrentLevelIndex);
        }

        [Test]
        public void ASavedLoopPosition_BeyondTheLevelCount_IsClamped()
        {
            var svc = Reopen(levelCount: 5);
            for (var i = 0; i < 4; i++) svc.AdvanceToNextLevel();
            svc.AdvanceToNextLevel(); // wrapped to 0
            for (var i = 0; i < 4; i++) svc.AdvanceToNextLevel(); // on 4

            Assert.AreEqual(2, Reopen(levelCount: 3).CurrentLevelIndex, "an update that removes levels must not resume past the end");
        }

        private LevelProgressService WrapThreeLevelsAndStopAtOne()
        {
            var svc = Reopen(levelCount: 3);
            for (var i = 0; i < 4; i++) svc.AdvanceToNextLevel(); // 1, 2, wrap to 0, 1
            return svc;
        }

        [Test]
        public void AProgressResetByDeletingItsKey_DoesNotResumeTheOldLoop()
        {
            WrapThreeLevelsAndStopAtOne();

            _saveSystem.Delete("level_progress"); // how a game reset its progress before ResetProgress

            var svc = Reopen(levelCount: 3);
            Assert.AreEqual(0, svc.MaxUnlockedIndex);
            Assert.AreEqual(0, svc.CurrentLevelIndex, "a reset game starts at the first level");

            svc.AdvanceToNextLevel();
            svc.AdvanceToNextLevel(); // frontier 2, no wrap since the reset
            svc.SetLevelIndex(0);
            svc.AdvanceToNextLevel();
            Assert.AreEqual(2, Reopen(levelCount: 3).CurrentLevelIndex, "the old loop left nothing behind");
        }

        [Test]
        public void AResetByKey_WithTheLoopAtTheFirstLevel_StartsBeforeTheLoopAgain()
        {
            var old = Reopen(levelCount: 3);
            for (var i = 0; i < 3; i++) old.AdvanceToNextLevel(); // 1, 2, wrap to 0
            _saveSystem.Delete("level_progress");

            var svc = Reopen(levelCount: 3);
            svc.AdvanceToNextLevel();
            svc.AdvanceToNextLevel();
            svc.SetLevelIndex(0);
            svc.AdvanceToNextLevel();

            Assert.AreEqual(2, Reopen(levelCount: 3).CurrentLevelIndex, "a loop position with no frontier is a leftover too");
        }

        [Test]
        public void ANegativeLoopPosition_IsDropped()
        {
            _saveSystem.Save("level_progress", 2);
            _saveSystem.Save("level_progress.position", -1);

            Assert.AreEqual(2, Reopen(levelCount: 3).CurrentLevelIndex);
        }

        [Test]
        public void AFrontierWrittenBelowTheLoopPosition_ResumesAtTheFrontier()
        {
            WrapThreeLevelsAndStopAtOne();

            _saveSystem.Save("level_progress", 0);

            Assert.AreEqual(0, Reopen(levelCount: 3).CurrentLevelIndex, "a position past the frontier is a leftover");
        }

        [Test]
        public void ResetProgress_StartsOverAndForgetsTheLoop()
        {
            var svc = WrapThreeLevelsAndStopAtOne();

            svc.ResetProgress();

            Assert.AreEqual(0, svc.MaxUnlockedIndex);
            Assert.AreEqual(0, svc.CurrentLevelIndex);
            Assert.IsFalse(_saveSystem.HasKey("level_progress"), "the frontier is gone from the save");
            Assert.IsFalse(_saveSystem.HasKey("level_progress.position"), "and so is the loop position");

            svc.AdvanceToNextLevel();
            svc.AdvanceToNextLevel(); // frontier 2, no wrap since the reset
            svc.SetLevelIndex(0);
            svc.AdvanceToNextLevel();
            Assert.AreEqual(2, Reopen(levelCount: 3).CurrentLevelIndex, "before a new wrap, the frontier again");
        }

        [Test]
        public void TwoTracks_KeepTheirOwnLoopPositions()
        {
            var main = new LevelProgressService(_saveSystem, 2, "main");
            var daily = new LevelProgressService(_saveSystem, 2, "daily");
            main.AdvanceToNextLevel();
            main.AdvanceToNextLevel(); // main wrapped to 0
            daily.AdvanceToNextLevel(); // daily on its last level, no wrap

            Assert.AreEqual(0, new LevelProgressService(_saveSystem, 2, "main").CurrentLevelIndex);
            Assert.AreEqual(1, new LevelProgressService(_saveSystem, 2, "daily").CurrentLevelIndex);
        }

        // ── Save key ─────────────────────────────────────────────────

        [Test]
        public void Constructor_CustomSaveKey_ReadsFromThatKey()
        {
            _saveSystem.Save("track_master", 4);

            var svc = new LevelProgressService(_saveSystem, 10, "track_master");

            Assert.AreEqual(4, svc.MaxUnlockedIndex);
        }

        [Test]
        public void Constructor_DefaultKey_IsLevelProgress()
        {
            // Guards save compatibility: the default key must stay "level_progress".
            var svc = CreateService(levelCount: 5);
            svc.SetLevelIndex(0);

            svc.AdvanceToNextLevel();

            Assert.AreEqual(1, _saveSystem.Load<int>("level_progress", -1));
        }

        [Test]
        public void TwoInstances_DistinctSaveKeys_TrackIndependently()
        {
            var main = new LevelProgressService(_saveSystem, 10, "track_main");
            var master = new LevelProgressService(_saveSystem, 10, "track_master");

            main.AdvanceToNextLevel();
            main.AdvanceToNextLevel();

            Assert.AreEqual(2, main.MaxUnlockedIndex);
            Assert.AreEqual(0, master.MaxUnlockedIndex, "The other track must not see main's progress.");
            Assert.AreEqual(2, _saveSystem.Load<int>("track_main", -1));
            Assert.IsFalse(_saveSystem.HasKey("track_master"), "No progress was made on the master track.");
        }

        [Test]
        public void Constructor_EmptySaveKey_Throws()
        {
            Assert.Throws<ArgumentException>(() => _ = new LevelProgressService(_saveSystem, 5, ""));
            Assert.Throws<ArgumentException>(() => _ = new LevelProgressService(_saveSystem, 5, "   "));
            Assert.Throws<ArgumentException>(() => _ = new LevelProgressService(_saveSystem, 5, null));
        }

        // ── Advance policy ───────────────────────────────────────────

        [Test]
        public void AdvanceToNextLevel_ClampPolicy_StaysOnLastLevel()
        {
            _saveSystem.Save("level_progress", 2);
            var svc = new LevelProgressService(_saveSystem, 3, advancePolicy: LevelAdvancePolicies.Clamp);

            svc.SetLevelIndex(2); // playing the last level

            Assert.AreEqual(2, svc.AdvanceToNextLevel(), "Clamp must stay on the last level instead of wrapping.");
            Assert.AreEqual(2, svc.MaxUnlockedIndex);
        }

        [Test]
        public void AdvanceToNextLevel_CustomPolicy_ResultIsClampedToValidRange()
        {
            var svc = new LevelProgressService(_saveSystem, 3, advancePolicy: (completed, count) => 99);

            Assert.AreEqual(2, svc.AdvanceToNextLevel(), "Out-of-range policy results must be clamped.");
        }

        // ── Full replay scenario ─────────────────────────────────────

        [Test]
        public void FullReplayScenario_ProgressionSurvivesReplay()
        {
            var svc = CreateService(levelCount: 5);

            // Complete level 0 → advance to 1
            svc.SetLevelIndex(0);
            svc.AdvanceToNextLevel();
            Assert.AreEqual(1, svc.MaxUnlockedIndex);

            // Complete level 1 → advance to 2
            svc.AdvanceToNextLevel();
            Assert.AreEqual(2, svc.MaxUnlockedIndex);

            // Replay level 0 via level select (SetLevelIndex)
            svc.SetLevelIndex(0);
            Assert.AreEqual(0, svc.CurrentLevelIndex);
            Assert.AreEqual(2, svc.MaxUnlockedIndex, "Replay must not affect progression.");

            // Exit → Play button targets frontier directly
            Assert.AreEqual(2, svc.MaxUnlockedIndex);
        }

        // ── Helpers ──────────────────────────────────────────────────

        private LevelProgressService CreateService(int levelCount)
        {
            return new LevelProgressService(_saveSystem, levelCount);
        }
    }
}
