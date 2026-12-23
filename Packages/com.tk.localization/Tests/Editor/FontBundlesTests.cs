using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TK.Localization.Editor;
using TMPro;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;
using UnityEngine.AddressableAssets;
using static UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema;

namespace TK.Localization.Tests
{
    public sealed class FontBundlesTests
    {
        private const string Folder = "Assets/TKLocalizationTestTemp";

        private readonly List<Object> _made = new();
        private AddressableAssetSettings _addressables;

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.DeleteAsset(Folder); // left by a run that was cut off
            AssetDatabase.CreateFolder("Assets", "TKLocalizationTestTemp");
            _addressables = AddressableAssetSettings.Create(Folder, "Addressables", false, false); // the project's own is not touched
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var made in _made) Object.DestroyImmediate(made);
            _made.Clear();
            Object.DestroyImmediate(_addressables);
            AssetDatabase.DeleteAsset(Folder);
        }

        // The check looks at GUIDs alone, so any asset stands in for a font.
        private static string Asset(string name, string folder = Folder)
        {
            var path = $"{folder}/{name}.mat";
            AssetDatabase.CreateAsset(new Material(Shader.Find("UI/Default")), path);
            return AssetDatabase.AssetPathToGUID(path);
        }

        private AddressableAssetGroup Group(string name, BundlePackingMode mode, params string[] guids)
        {
            var group = _addressables.CreateGroup(name, false, false, false, null, typeof(BundledAssetGroupSchema));
            group.GetSchema<BundledAssetGroupSchema>().BundleMode = mode;
            foreach (var guid in guids) _addressables.CreateOrMoveEntry(guid, group, false, false);
            return group;
        }

        private LocaleFontMap Map(string name, params (string code, string font, string material)[] entries)
        {
            var map = LocaleFontMap.Create(null, null, entries.Select(each => new LocaleFontInfo(each.code,
                new AssetReferenceT<TMP_FontAsset>(each.font),
                each.material == null ? null : new AssetReferenceT<Material>(each.material))).ToArray());
            map.name = name;
            _made.Add(map);
            return map;
        }

        private string Problem(params LocaleFontMap[] maps)
        {
            var problems = FontBundles.FindProblems(_addressables, maps);
            Assert.LessOrEqual(problems.Count, 1, string.Join("\n", problems));
            return problems.FirstOrDefault();
        }

        [Test]
        public void TwoLanguagesInOneBundle_AreFound()
        {
            string ja = Asset("Japanese"), ko = Asset("Korean");
            Group("Fonts", BundlePackingMode.PackTogether, ja, ko);

            var problem = Problem(Map("Title", ("ja", ja, null), ("ko", ko, null)));

            StringAssert.Contains("'Fonts'", problem);
            StringAssert.Contains("ja, ko", problem);
        }

        [Test]
        public void TwoLanguages_PackedSeparately_AreFine()
        {
            string ja = Asset("Japanese"), ko = Asset("Korean");
            Group("Fonts", BundlePackingMode.PackSeparately, ja, ko);

            Assert.IsNull(Problem(Map("Title", ("ja", ja, null), ("ko", ko, null))));
        }

        [Test]
        public void OneLanguagesFontsAndMaterials_MayShareABundle()
        {
            string bold = Asset("Bold"), medium = Asset("Medium"), outline = Asset("Outline");
            Group("Japanese", BundlePackingMode.PackTogether, bold, medium, outline);

            Assert.IsNull(Problem(Map("Title", ("ja", bold, outline)), Map("Body", ("ja", medium, null))));
        }

        [Test]
        public void AFontTwoLanguagesShare_IsFine_ButNotBesideOneOfThemAlone()
        {
            string shared = Asset("East"), title = Asset("Korean title");
            var group = Group("Fonts", BundlePackingMode.PackTogether, shared);
            var body = Map("Body", ("ko", shared, null), ("zh-TW", shared, null));
            Assert.IsNull(Problem(body));

            _addressables.CreateOrMoveEntry(title, group, false, false);

            StringAssert.Contains("ko, zh-TW", Problem(body, Map("Title", ("ko", title, null))));
        }

        [Test]
        public void PackedByLabel_ABundleIsASetOfLabels()
        {
            string ja = Asset("Japanese"), ko = Asset("Korean");
            var group = Group("Fonts", BundlePackingMode.PackTogetherByLabel, ja, ko);
            var map = Map("Title", ("ja", ja, null), ("ko", ko, null));
            StringAssert.Contains("ja, ko", Problem(map));

            group.GetAssetEntry(ja).SetLabel("Japanese", true, true, false);

            Assert.IsNull(Problem(map));
        }

        [Test]
        public void AFolderEntry_IsOneBundle_InEveryMode()
        {
            AssetDatabase.CreateFolder(Folder, "Fonts");
            string ja = Asset("Japanese", Folder + "/Fonts"), ko = Asset("Korean", Folder + "/Fonts");
            Group("Fonts", BundlePackingMode.PackSeparately, AssetDatabase.AssetPathToGUID(Folder + "/Fonts"));

            StringAssert.Contains("ja, ko", Problem(Map("Title", ("ja", ja, null), ("ko", ko, null))));
        }

        [Test]
        public void AFontBesideOtherAssets_IsFound()
        {
            string ja = Asset("Japanese"), screen = Asset("Screen");
            var group = Group("Default Local Group", BundlePackingMode.PackTogether, ja, screen);
            var map = Map("Title", ("ja", ja, null));

            var problem = Problem(map);

            StringAssert.Contains("'Default Local Group'", problem);
            StringAssert.Contains("ja", problem);
            StringAssert.Contains("Screen.mat", problem);
            group.GetSchema<BundledAssetGroupSchema>().BundleMode = BundlePackingMode.PackSeparately;
            Assert.IsNull(Problem(map));
        }

        [Test]
        public void AFontBesideOtherAssets_InAFolderEntry_IsFound()
        {
            AssetDatabase.CreateFolder(Folder, "Fonts");
            var ja = Asset("Japanese", Folder + "/Fonts");
            Group("Fonts", BundlePackingMode.PackSeparately, AssetDatabase.AssetPathToGUID(Folder + "/Fonts"));
            var map = Map("Title", ("ja", ja, null));
            Assert.IsNull(Problem(map));

            Asset("Picture", Folder + "/Fonts");

            StringAssert.Contains("Picture.mat", Problem(map));
        }

        [Test]
        public void AFontThatIsNotInAddressables_IsFound()
        {
            var problem = Problem(Map("Title", ("ja", Asset("Japanese"), null)));

            StringAssert.Contains("'Title'", problem);
            StringAssert.Contains("'ja'", problem);
        }

        [Test]
        public void AProjectWithoutMaps_OrWithoutTheirEntries_IsFine()
        {
            Assert.IsNull(Problem());
            Assert.IsNull(Problem(Map("Title"), null));
        }
    }
}
