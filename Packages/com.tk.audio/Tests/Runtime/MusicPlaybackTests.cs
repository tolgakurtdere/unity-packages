using System.Collections;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TK.Audio.Tests
{
    /// <summary>
    /// Music behaviour that needs real frames and real playback (0.4.2): fades that run over time,
    /// and a clip that ends while no frame runs. EditMode never advances a frame.
    /// </summary>
    public class MusicPlaybackTests
    {
        private AudioService _service;
        private AudioCatalog _catalog;
        private readonly List<AudioClip> _clips = new();

        [TearDown]
        public void TearDown()
        {
            _service?.Dispose();
            _service = null;
            if (_catalog) Object.Destroy(_catalog);
            _catalog = null;
            foreach (var clip in _clips)
            {
                if (clip) Object.Destroy(clip);
            }

            _clips.Clear();
        }

        private AudioClip CreateClip(string name, float seconds)
        {
            var clip = AudioClip.Create(name, Mathf.CeilToInt(44100 * seconds), 1, 44100, false);
            _clips.Add(clip);
            return clip;
        }

        private int MusicSourcesWithClip()
        {
            var count = 0;
            foreach (Transform child in _service.Host)
            {
                if (!child.name.StartsWith("Music")) continue;
                var source = child.GetComponent<AudioSource>();
                if (source && source.clip) count++;
            }

            return count;
        }

        private Dictionary<AudioSource, float> MusicVolumes()
        {
            var volumes = new Dictionary<AudioSource, float>();
            foreach (Transform child in _service.Host)
            {
                if (!child.name.StartsWith("Music")) continue;
                var source = child.GetComponent<AudioSource>();
                if (source && source.clip) volumes[source] = source.volume;
            }

            return volumes;
        }

        [UnityTest]
        public IEnumerator StopMusic_DuringACrossfade_FadesBothTracksOut()
        {
            _service = new AudioService { MusicCrossfadeSeconds = 0.8f };
            _service.PlayMusic(CreateClip("a", 10f));
            yield return new WaitForSecondsRealtime(1f); // the first fade-in is done
            _service.PlayMusic(CreateClip("b", 10f));
            yield return new WaitForSecondsRealtime(0.4f); // half-way through the crossfade
            Assert.AreEqual(2, MusicSourcesWithClip(), "sanity: both tracks are on during the crossfade");
            var atStop = MusicVolumes();
            foreach (var volume in atStop.Values) Assert.Greater(volume, 0.1f, "sanity: both tracks are audible");

            _service.StopMusic();
            yield return new WaitForSecondsRealtime(0.4f); // half-way through the stop's fade

            var midFade = MusicVolumes();
            Assert.AreEqual(2, midFade.Count, "sanity: the stop's fade is still running");
            foreach (var pair in midFade)
                Assert.Less(pair.Value, atStop[pair.Key], $"'{pair.Key.clip.name}' must fade with the other, not hold and cut");

            yield return new WaitForSecondsRealtime(0.8f); // past the stop's fade
            Assert.AreEqual(0, MusicSourcesWithClip(), "the track that was fading out must stop too");
        }

        [UnityTest]
        public IEnumerator ASingleTrack_ThatEndsBetweenTwoFrames_IsCleared()
        {
            _service = new AudioService { MusicCrossfadeSeconds = 0f };
            _service.PlayMusic(CreateClip("short", 0.5f), loop: false);
            yield return null;
            yield return null; // the end monitor is running
            Assert.AreEqual(1, MusicSourcesWithClip(), "sanity: the track is on");

            Thread.Sleep(1000); // the clip plays out on the audio thread while no frame runs
            for (var i = 0; i < 5; i++) yield return null;

            Assert.AreEqual(0, MusicSourcesWithClip(), "a track that ended between two frames must be cleared");
        }

        [UnityTest]
        public IEnumerator ASingleTrack_ThatEndsBeforeItsFirstCheck_IsCleared()
        {
            // A clip shorter than the gap before the monitor's first check is never seen playing there. Its
            // state after the end, not playing and at time 0, is set here at once: no frame runs between.
            _service = new AudioService { MusicCrossfadeSeconds = 0f };
            _service.PlayMusic(CreateClip("short", 5f), loop: false);
            foreach (Transform child in _service.Host)
            {
                var source = child.GetComponent<AudioSource>();
                if (child.name.StartsWith("Music") && source.clip) source.Stop();
            }

            for (var i = 0; i < 5; i++) yield return null;

            Assert.AreEqual(0, MusicSourcesWithClip(), "a track that ended before its first check must be cleared");
        }

        [UnityTest]
        public IEnumerator AMutedTrack_IsNotTakenForEnded()
        {
            // Muted as it starts: paused at time 0, which is also where a track that ended stands.
            _service = new AudioService { MusicCrossfadeSeconds = 0f };
            _service.PushMute();
            _service.PlayMusic(CreateClip("long", 5f), loop: false);
            for (var i = 0; i < 5; i++) yield return null;

            Assert.AreEqual(1, MusicSourcesWithClip(), "an ad's mute must pause the track, not end it");
            _service.PopMute();
        }

        private AudioSource PlayingMusicSource()
        {
            foreach (Transform child in _service.Host)
            {
                var source = child.GetComponent<AudioSource>();
                if (child.name.StartsWith("Music") && source && source.clip) return source;
            }

            return null;
        }

        [UnityTest]
        public IEnumerator ASourcePausedOutsideThePackage_IsNotTakenForEnded()
        {
            _service = new AudioService { MusicCrossfadeSeconds = 0f };
            _service.PlayMusic(CreateClip("long", 10f), loop: false);
            yield return new WaitForSecondsRealtime(0.2f);
            var source = PlayingMusicSource();

            source.Pause(); // as the engine does on a focus loss: playback stops, the position stays
            for (var i = 0; i < 5; i++) yield return null;

            Assert.AreEqual(1, MusicSourcesWithClip(), "a paused track has not ended");
            source.UnPause();
        }

        [UnityTest]
        public IEnumerator AudioListenerPause_IsNotTakenForEnded()
        {
            _service = new AudioService { MusicCrossfadeSeconds = 0f };
            _service.PlayMusic(CreateClip("long", 10f), loop: false);
            try
            {
                AudioListener.pause = true; // the ads mute some games use, set as the track starts
                for (var i = 0; i < 5; i++) yield return null;

                Assert.AreEqual(1, MusicSourcesWithClip(), "a track under AudioListener.pause has not ended");
            }
            finally
            {
                AudioListener.pause = false;
            }
        }

#if UNITY_EDITOR
        // Two 10 s music entries in a looping playlist, set through the serializer as the editor tests do.
        private AudioCatalog BuildPlaylistCatalog()
        {
            var catalog = ScriptableObject.CreateInstance<AudioCatalog>();
            var so = new UnityEditor.SerializedObject(catalog);
            var keys = new[] { "music_a", "music_b" };
            var entries = so.FindProperty("entries");
            entries.arraySize = keys.Length;
            for (var i = 0; i < keys.Length; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("key").stringValue = keys[i];
                entry.FindPropertyRelative("channel").enumValueIndex = (int)AudioChannel.Music;
                entry.FindPropertyRelative("volumeScale").floatValue = 1f;
                var clips = entry.FindPropertyRelative("clips");
                clips.arraySize = 1;
                clips.GetArrayElementAtIndex(0).objectReferenceValue = CreateClip(keys[i], 10f);
            }

            var playlists = so.FindProperty("playlists");
            playlists.arraySize = 1;
            var list = playlists.GetArrayElementAtIndex(0);
            list.FindPropertyRelative("key").stringValue = "list";
            list.FindPropertyRelative("loop").boolValue = true;
            var entryKeys = list.FindPropertyRelative("entryKeys");
            entryKeys.arraySize = keys.Length;
            for (var i = 0; i < keys.Length; i++) entryKeys.GetArrayElementAtIndex(i).stringValue = keys[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return catalog;
        }

        [UnityTest]
        public IEnumerator APlaylistTrack_ThatEnded_AdvancesToTheNext()
        {
            _catalog = BuildPlaylistCatalog();
            _service = new AudioService(_catalog) { MusicCrossfadeSeconds = 0f };
            _service.PlayPlaylist("list");
            Assert.AreEqual("music_a", _service.ActiveMusicKey, "sanity: the first track plays");

            PlayingMusicSource().Stop(); // its state after an end between two frames: stopped at time 0
            for (var i = 0; i < 5; i++) yield return null;

            Assert.AreEqual("music_b", _service.ActiveMusicKey, "the playlist must move on");
        }
#endif

        [UnityTest]
        public IEnumerator AClipThatNeverPlays_IsNotTakenForEnded()
        {
            // As with no audio output: the source never plays, so only its time can tell the end.
            _service = new AudioService { MusicCrossfadeSeconds = 0f };
            foreach (Transform child in _service.Host)
            {
                if (child.name.StartsWith("Music")) child.GetComponent<AudioSource>().enabled = false;
            }

            _service.PlayMusic(CreateClip("long", 5f), loop: false);
            for (var i = 0; i < 5; i++) yield return null;

            Assert.AreEqual(1, MusicSourcesWithClip(), "a source that never played has not ended");
        }
    }
}
