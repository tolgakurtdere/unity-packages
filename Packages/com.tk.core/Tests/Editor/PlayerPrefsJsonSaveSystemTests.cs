using System.Text.RegularExpressions;
using NUnit.Framework;
using TK.Core.Save;
using UnityEngine;
using UnityEngine.TestTools;

namespace TK.Core.Tests
{
    [TestFixture]
    public class PlayerPrefsJsonSaveSystemTests
    {
        private const string KeyPrefix = "tk_core_tests_";
        private PlayerPrefsJsonSaveSystem _save;

        [SetUp]
        public void SetUp() => _save = new PlayerPrefsJsonSaveSystem();

        [TearDown]
        public void TearDown()
        {
            _save.Delete(KeyPrefix + "obj");
            _save.Delete(KeyPrefix + "int");
            _save.Delete(KeyPrefix + "corrupt");
            _save.Delete(KeyPrefix + "corrupt" + PlayerPrefsJsonSaveSystem.CorruptSuffix);
            _save.Delete(KeyPrefix + "obj" + PlayerPrefsJsonSaveSystem.CorruptSuffix);
        }

        private class Payload
        {
            public int Number;
            public string Text;
        }

        [Test]
        public void SaveLoad_RoundTripsComplexType()
        {
            _save.Save(KeyPrefix + "obj", new Payload { Number = 42, Text = "hello" });

            var loaded = _save.Load<Payload>(KeyPrefix + "obj");

            Assert.IsNotNull(loaded);
            Assert.AreEqual(42, loaded.Number);
            Assert.AreEqual("hello", loaded.Text);
        }

        [Test]
        public void Load_MissingKey_ReturnsDefault()
        {
            Assert.AreEqual(7, _save.Load(KeyPrefix + "missing", 7));
        }

        [Test]
        public void Load_CorruptJson_ReturnsDefault_KeepsItsTextAndLogsAnError()
        {
            // B-29: the caller saves its default over an unreadable save at once; its text must survive that.
            PlayerPrefs.SetString(KeyPrefix + "corrupt", "{not valid json");
            LogAssert.Expect(LogType.Error, new Regex(
                @"^\[SaveSystem\] Failed to deserialize key 'tk_core_tests_corrupt' .*Kept its text under 'tk_core_tests_corrupt\.corrupt'",
                RegexOptions.Singleline));

            var loaded = _save.Load<Payload>(KeyPrefix + "corrupt");

            Assert.IsNull(loaded);
            Assert.AreEqual("{not valid json", PlayerPrefs.GetString(KeyPrefix + "corrupt" + PlayerPrefsJsonSaveSystem.CorruptSuffix));
            Assert.AreEqual("{not valid json", PlayerPrefs.GetString(KeyPrefix + "corrupt"), "Load itself overwrites nothing.");
        }

        [Test]
        public void ACorruptCopy_SurvivesTheNextSaveAndADelete()
        {
            LoadUnreadable("{not valid json");

            _save.Save(KeyPrefix + "corrupt", new Payload { Number = 1 });
            _save.Delete(KeyPrefix + "corrupt");

            Assert.AreEqual("{not valid json", PlayerPrefs.GetString(KeyPrefix + "corrupt" + PlayerPrefsJsonSaveSystem.CorruptSuffix));
        }

        [Test]
        public void ALaterUnreadableText_ReplacesTheCopy()
        {
            LoadUnreadable("{first");
            LoadUnreadable("{second");

            Assert.AreEqual("{second", PlayerPrefs.GetString(KeyPrefix + "corrupt" + PlayerPrefsJsonSaveSystem.CorruptSuffix));
        }

        private void LoadUnreadable(string text)
        {
            PlayerPrefs.SetString(KeyPrefix + "corrupt", text);
            LogAssert.Expect(LogType.Error, new Regex(@"^\[SaveSystem\] Failed to deserialize key 'tk_core_tests_corrupt'"));
            _save.Load<Payload>(KeyPrefix + "corrupt");
        }

        [Test]
        public void Load_ReadableJson_KeepsNoCopy()
        {
            _save.Save(KeyPrefix + "obj", new Payload { Number = 1 });

            _save.Load<Payload>(KeyPrefix + "obj");

            Assert.IsFalse(PlayerPrefs.HasKey(KeyPrefix + "obj" + PlayerPrefsJsonSaveSystem.CorruptSuffix));
        }

        [Test]
        public void HasKey_And_Delete_Work()
        {
            _save.Save(KeyPrefix + "int", 1);
            Assert.IsTrue(_save.HasKey(KeyPrefix + "int"));

            _save.Delete(KeyPrefix + "int");
            Assert.IsFalse(_save.HasKey(KeyPrefix + "int"));
        }
    }
}
