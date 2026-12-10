using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;

namespace TK.Toolbar.Editor.Tests
{
    /// <summary>
    /// The toolbar's callbacks, driven by reflection (they are private and fire from the editor UI and play-mode
    /// changes). The toolbar reads in-memory test settings through its loader seam, so a project's own
    /// ToolbarSettings is never read or touched. One unrelated asset, under a folder TearDown deletes, shows
    /// whether a project-wide save ran.
    /// </summary>
    public sealed class EditorToolbarTests
    {
        private const string Folder = "Assets/TKToolbarTestTemp";

        private ToolbarSettings _settings;
        private PhysicsMaterial _otherAsset;
        private float _timeScale;
        private System.Func<ToolbarSettings> _loader;

        [SetUp]
        public void SetUp()
        {
            _timeScale = Time.timeScale;
            _loader = EditorToolbar.SettingsLoader;

            _settings = ScriptableObject.CreateInstance<ToolbarSettings>();
            _settings.minTimeScale = 0f;
            _settings.maxTimeScale = 2f;
            _settings.defaultTimeScale = 1.5f; // not the 1 the toolbar falls back to without settings
            _settings.lastKnownTimeScale = 0.25f;
            EditorUtility.ClearDirty(_settings); // a new object starts dirty; only a later SetDirty should show
            EditorToolbar.SettingsLoader = () => _settings;

            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "TKToolbarTestTemp");
            _otherAsset = new PhysicsMaterial("Other");
            AssetDatabase.CreateAsset(_otherAsset, Folder + "/Other.asset");

            Assert.IsFalse(EditorUtility.IsDirty(_settings), "sanity: the settings start clean");
        }

        [TearDown]
        public void TearDown()
        {
            EditorToolbar.SettingsLoader = _loader;
            Time.timeScale = _timeScale;
            AssetDatabase.DeleteAsset(Folder);
            Object.DestroyImmediate(_settings);
            MainToolbar.Refresh(EditorToolbar.k_ElementPath); // the open editor's toolbar shows its own state again
        }

        private static void Invoke(System.Type type, string method, params object[] args) =>
            type.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);

        private static System.Type PlayModeHandler =>
            typeof(EditorToolbar).Assembly.GetType("TK.Toolbar.Editor.EditorToolbarPlayModeHandler");

        [Test]
        public void MovingTheSlider_SetsTimeScale_AndLeavesTheSettingsAlone()
        {
            Invoke(typeof(EditorToolbar), "OnSliderValueChanged", 0.5f);

            Assert.AreEqual(0.5f, Time.timeScale);
            Assert.IsFalse(EditorUtility.IsDirty(_settings), "a slider drag is not a change to the shared asset");
            Assert.AreEqual(0.25f, _settings.lastKnownTimeScale);
        }

        [Test]
        public void Reset_RestoresTheConfiguredDefault_AndLeavesTheSettingsAlone()
        {
            Invoke(typeof(EditorToolbar), "OnSliderValueChanged", 0.5f);

            Invoke(typeof(EditorToolbar), "OnResetClicked");

            Assert.AreEqual(1.5f, Time.timeScale);
            Assert.IsFalse(EditorUtility.IsDirty(_settings));
            Assert.AreEqual(0.25f, _settings.lastKnownTimeScale);
        }

        [Test]
        public void EnteringPlayMode_KeepsTheSliderValue()
        {
            Invoke(typeof(EditorToolbar), "OnSliderValueChanged", 0.5f);

            Invoke(PlayModeHandler, "OnPlayModeChanged", PlayModeStateChange.EnteredPlayMode);

            Assert.AreEqual(0.5f, Time.timeScale, "only leaving Play mode resets it");
        }

        [Test]
        public void LeavingPlayMode_RestoresTheConfiguredDefault_AndSavesNothing()
        {
            Invoke(typeof(EditorToolbar), "OnSliderValueChanged", 0.5f);
            _otherAsset.bounciness = 0.7f;
            EditorUtility.SetDirty(_otherAsset); // an unrelated unsaved change in the project

            Invoke(PlayModeHandler, "OnPlayModeChanged", PlayModeStateChange.EnteredEditMode);

            Assert.AreEqual(1.5f, Time.timeScale);
            Assert.IsTrue(EditorUtility.IsDirty(_otherAsset), "a project-wide save wrote an unrelated asset");
            Assert.IsFalse(EditorUtility.IsDirty(_settings));
            Assert.AreEqual(0.25f, _settings.lastKnownTimeScale);
        }
    }
}
