using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

[assembly: InternalsVisibleTo("TK.Localization.Tests")]

namespace TK.Localization.Editor
{
    /// <summary>
    /// Finds the Addressables bundles that hold a language's fonts with another language's, or with anything else. A font
    /// leaves memory only as its bundle does, and the bundle stays while any asset in it is in use. It changes nothing.
    /// </summary>
    public static class FontBundles
    {
        private const string Menu = "Tools/TK/Localization/Check Font Bundles";

        /// <summary>What is wrong with the fonts of every <see cref="LocaleFontMap"/> in the project, a line each.</summary>
        public static IReadOnlyList<string> FindProblems() => FindProblems(AddressableAssetSettingsDefaultObject.Settings,
            AssetDatabase.FindAssets("t:" + nameof(LocaleFontMap)).Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<LocaleFontMap>));

        [MenuItem(Menu)]
        private static void Check()
        {
            var problems = FindProblems();
            foreach (var problem in problems) Debug.LogWarning("[TK.Localization] " + problem);
            if (problems.Count == 0) Debug.Log("[TK.Localization] Every language's fonts are in bundles of their own.");
        }

        internal static List<string> FindProblems(AddressableAssetSettings addressables, IEnumerable<LocaleFontMap> maps)
        {
            var problems = new List<string>();
            var languages = new Dictionary<string, SortedSet<string>>(); // of each font and material, by GUID
            foreach (var map in maps)
            {
                if (!map) continue;
                foreach (var entry in map.Entries)
                {
                    if (entry == null || !entry.HasFont) continue;
                    Add(entry.Font.AssetGUID);
                    if (entry.HasMaterial) Add(entry.Material.AssetGUID);

                    void Add(string guid)
                    {
                        if (!addressables || addressables.FindAssetEntry(guid, true) == null)
                        {
                            problems.Add($"The font or material '{AssetDatabase.GUIDToAssetPath(guid)}' of '{map.name}' for " +
                                         $"'{entry.LocaleCode}' is not in Addressables, so the language cannot load it.");
                            return;
                        }

                        if (!languages.TryGetValue(guid, out var codes)) languages[guid] = codes = new SortedSet<string>(StringComparer.Ordinal);
                        codes.Add(entry.LocaleCode);
                    }
                }
            }

            var groups = languages.Keys.Select(guid => addressables.FindAssetEntry(guid, true).parentGroup).Distinct();
            foreach (var group in groups)
            {
                var schema = group.GetSchema<BundledAssetGroupSchema>();
                if (!schema) continue; // not packed into bundles at all
                foreach (var bundle in group.entries.GroupBy(entry => BundleOf(entry, schema.BundleMode)))
                {
                    var problem = ProblemOf(bundle, languages);
                    if (problem != null) problems.Add($"The Addressables group '{group.Name}' packs {problem}");
                }
            }

            return problems;
        }

        private static string ProblemOf(IEnumerable<AddressableAssetEntry> bundle, IReadOnlyDictionary<string, SortedSet<string>> languages)
        {
            var assets = new List<AddressableAssetEntry>(); // a folder entry is one entry with all that is in it
            foreach (var entry in bundle) entry.GatherAllAssets(assets, true, true, false);
            var fonts = assets.Where(each => languages.ContainsKey(each.guid)).ToList();
            if (fonts.Count == 0) return null;

            const string advice = "Set the group to Pack Separately, or give each language a group of its own.";
            // Fonts of the very same languages may share a bundle: they come and go together.
            if (fonts.Select(each => string.Join(", ", languages[each.guid])).Distinct().Count() > 1)
            {
                var codes = fonts.SelectMany(each => languages[each.guid]).Distinct().OrderBy(each => each, StringComparer.Ordinal);
                return $"fonts of different languages ({string.Join(", ", codes)}) into one bundle, so one's font stays in " +
                       "memory while another is in force. " + advice;
            }

            var others = assets.Where(each => !languages.ContainsKey(each.guid))
                .Select(each => Path.GetFileName(each.AssetPath)).ToList();
            if (others.Count == 0) return null;
            return $"the fonts of {string.Join(", ", languages[fonts[0].guid])} into one bundle with other assets " +
                   $"({string.Join(", ", others.Take(3))}{(others.Count > 3 ? ", …" : "")}), so they stay in memory as long as any of " +
                   "those does. " + advice;
        }

        // As Addressables packs a group's entries (BuildScriptPackedMode): all together, by their labels, or each apart.
        private static string BundleOf(AddressableAssetEntry entry, BundledAssetGroupSchema.BundlePackingMode mode) => mode switch
        {
            BundledAssetGroupSchema.BundlePackingMode.PackTogether => "",
            BundledAssetGroupSchema.BundlePackingMode.PackTogetherByLabel => string.Concat(entry.labels),
            _ => entry.guid
        };

        // A warning, not an error: the game works, and holds more in memory than it has to.
        private sealed class BeforeABuild : IPreprocessBuildWithReport
        {
            public int callbackOrder => 0;

            public void OnPreprocessBuild(BuildReport report)
            {
                foreach (var problem in FindProblems()) Debug.LogWarning("[TK.Localization] " + problem);
            }
        }
    }
}
