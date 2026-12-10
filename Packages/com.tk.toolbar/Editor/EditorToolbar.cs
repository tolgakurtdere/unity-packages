// TKToolbar — Unity 6.3 LTS official MainToolbar API
// Adds Time Scale slider, Reset button, and scene-switch buttons to the main editor toolbar.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Toolbars;
using UnityEngine;

[assembly: InternalsVisibleTo("TK.Toolbar.Editor.Tests")]

namespace TK.Toolbar.Editor
{
    public static class EditorToolbar
    {
        internal const string k_ElementPath = "TK Toolbar/TimeTweaker";

        /// <summary>Finds the settings asset. A test seam: tests point it at their own settings.</summary>
        internal static Func<ToolbarSettings> SettingsLoader = FindSettings;

        // ──────────────────────────────────────────────
        // Main toolbar element entry point
        // ──────────────────────────────────────────────

        [MainToolbarElement(k_ElementPath, defaultDockPosition = MainToolbarDockPosition.Left)]
        static IEnumerable<MainToolbarElement> CreateToolbar()
        {
            var settings = LoadSettings();
            float min = settings ? settings.minTimeScale : 0f;
            float max = settings ? settings.maxTimeScale : 2f;
            float def = settings ? settings.defaultTimeScale : 1f;

            // 1) Label
            yield return new MainToolbarLabel(
                new MainToolbarContent(ToolbarText.SliderLabel, "Current Time Scale"));

            // 2) Slider — shows the real Time.timeScale (native editor state: it survives domain reloads, such as
            // entering Play mode). Nothing is kept in the settings asset: a drag is not a change to it.
            float currentValue = Time.timeScale;
            yield return new MainToolbarSlider(
                new MainToolbarContent("Time Scale", "Drag to change Time Scale"),
                Mathf.Clamp(currentValue, min, max),
                min,
                max,
                OnSliderValueChanged);


            // 4) Reset button
            yield return new MainToolbarButton(
                new MainToolbarContent(ToolbarText.ResetButton, "Reset Time Scale to default"),
                OnResetClicked);

            // Scene buttons — one per configured scene
            var sceneAssets = settings ? settings.scenes : null;
            if (sceneAssets != null)
            {
                for (var i = 0; i < sceneAssets.Length; i++)
                {
                    var sceneAsset = sceneAssets[i];
                    if (!sceneAsset) continue;

                    var scenePath = AssetDatabase.GetAssetPath(sceneAsset);
                    yield return new MainToolbarButton(
                        new MainToolbarContent($"🎬{i + 1}", scenePath),
                        () => TryOpenScene(scenePath))
                    {
                        enabled = !EditorApplication.isPlaying
                    };
                }
            }
        }

        // ──────────────────────────────────────────────
        // Callbacks
        // ──────────────────────────────────────────────

        private static void OnSliderValueChanged(float newValue)
        {
            Time.timeScale = newValue;
            MainToolbar.Refresh(k_ElementPath);
        }

        private static void OnResetClicked() => ResetTimeScale();

        /// <summary>Sets Time.timeScale and the slider back to the configured default.</summary>
        internal static void ResetTimeScale()
        {
            var settings = LoadSettings();
            float def = settings ? settings.defaultTimeScale : 1f;

            Time.timeScale = def;
            MainToolbar.Refresh(k_ElementPath);
        }

        // ──────────────────────────────────────────────
        // Scene buttons
        // ──────────────────────────────────────────────

        private static void TryOpenScene(string scenePath)
        {
            if (string.IsNullOrEmpty(scenePath)) return;

            if (EditorApplication.isPlaying)
                EditorApplication.isPlaying = false;

            EditorApplication.delayCall += () =>
            {
                if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    EditorSceneManager.OpenScene(scenePath);
                }
            };
        }

        // ──────────────────────────────────────────────
        // Helpers
        // ──────────────────────────────────────────────

        internal static ToolbarSettings LoadSettings() => SettingsLoader();

        private static ToolbarSettings FindSettings()
        {
            return AssetDatabase.FindAssets("t:ToolbarSettings")
                .Select(guid => AssetDatabase.LoadAssetAtPath<ToolbarSettings>(AssetDatabase.GUIDToAssetPath(guid)))
                .FirstOrDefault();
        }
    }

    // ──────────────────────────────────────────────
    // Play mode listener — resets timeScale on exit
    // ──────────────────────────────────────────────

    [InitializeOnLoad]
    static class EditorToolbarPlayModeHandler
    {
        static EditorToolbarPlayModeHandler()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        // Restores the default without touching any asset: it used to dirty the settings asset and call the
        // project-wide AssetDatabase.SaveAssets(), which wrote every unsaved asset on each Play exit.
        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode) return;
            EditorToolbar.ResetTimeScale();
        }
    }
}
