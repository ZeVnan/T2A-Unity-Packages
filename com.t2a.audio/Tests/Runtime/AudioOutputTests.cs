using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;

namespace T2A.Audio
{
    public class AudioOutputTests
    {
        private readonly List<Object> created = new List<Object>();
        private AudioChannel channel;
        private AudioLayer sfxLayer;
        private AudioLayer musicLayer;
        private AudioLayer alertLayer;
        private AudioClip clip;
        private AudioOutput output;

        #region Setup

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            channel = Make<AudioChannel>("ACH_Test");
            channel.ConfigureForTests("t2a.tests.channel", 1f);
            musicLayer = MakeLayer("AL_TestMusic", 0, null);
            sfxLayer = MakeLayer("AL_TestSfx", 0, null);
            alertLayer = MakeLayer("AL_TestAlert", 0, new[] { musicLayer });

            var settings = Make<AudioMixSettings>("TestMixSettings");
            settings.ConfigureForTests(new[] { musicLayer, sfxLayer, alertLayer }, channel, 8);

            clip = AudioClip.Create("TestTone", 4410, 1, 44100, false);
            created.Add(clip);

            var root = new GameObject("TestAudioRoot");
            root.SetActive(false);
            output = root.AddComponent<AudioOutput>();
            output.ConfigureForTests(settings);
            root.SetActive(true);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (output != null)
            {
                Object.Destroy(output.gameObject);
            }

            foreach (Object asset in created)
            {
                Object.Destroy(asset);
            }

            created.Clear();
            yield return null;
        }

        private T Make<T>(string name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            asset.name = name;
            created.Add(asset);
            return asset;
        }

        private AudioLayer MakeLayer(string name, int maxVoices, AudioLayer[] ducks)
        {
            AudioLayer layer = Make<AudioLayer>(name);
            layer.ConfigureForTests(channel, maxVoices, ducks);
            return layer;
        }

        private SoundDefinition MakeDefinition(AudioLayer layer, SoundPlayback playback, int maxInstances = 4,
            SoundPriority priority = SoundPriority.Normal)
        {
            SoundDefinition definition = Make<SoundDefinition>("SD_Test");
            definition.ConfigureForTests(layer, new AudioResource[] { clip }, playback, maxInstances, 30f, priority);
            return definition;
        }

        private int CountOf(SoundDefinition definition, bool realOnly)
        {
            int count = 0;
            foreach (SoundInstance instance in output.Instances)
            {
                if (instance.Definition == definition && instance.IsPlaying && (!realOnly || !instance.IsVirtual))
                {
                    count++;
                }
            }

            return count;
        }

        #endregion

        #region One-shots and caps

        [UnityTest]
        public IEnumerator OneShot_EndsWhenTheClipEnds()
        {
            SoundHandle handle = SoundPlayer.Play(MakeDefinition(sfxLayer, SoundPlayback.OneShot));
            Assert.IsTrue(handle.IsPlaying);

            yield return new WaitForSecondsRealtime(0.4f);

            Assert.IsFalse(handle.IsPlaying);
        }

        [Test]
        public void DefinitionCap_ThirdPlayStealsTheOldest()
        {
            SoundDefinition definition = MakeDefinition(sfxLayer, SoundPlayback.OneShot, maxInstances: 2);
            SoundHandle first = SoundPlayer.Play(definition);
            SoundPlayer.Play(definition);
            SoundHandle third = SoundPlayer.Play(definition);

            Assert.IsFalse(first.IsPlaying);
            Assert.IsTrue(third.IsPlaying);
            Assert.AreEqual(2, CountOf(definition, true));
        }

        [Test]
        public void Budget_NeverExceedsVoiceCount()
        {
            for (int i = 0; i < 12; i++)
            {
                SoundPlayer.Play(MakeDefinition(sfxLayer, SoundPlayback.OneShot));
            }

            Assert.AreEqual(8, output.RealVoiceCount);
            Assert.LessOrEqual(output.Instances.Count, 8);
        }

        [UnityTest]
        public IEnumerator StolenVoice_FadesOutThenReturnsToThePool()
        {
            SoundDefinition definition = MakeDefinition(sfxLayer, SoundPlayback.OneShot, maxInstances: 1);
            SoundHandle first = SoundPlayer.Play(definition);
            SoundPlayer.Play(definition);

            Assert.IsFalse(first.IsPlaying);
            Assert.AreEqual(1, output.FadingVoiceCount);

            yield return new WaitForSecondsRealtime(0.15f);

            Assert.AreEqual(0, output.FadingVoiceCount);
        }

        #endregion

        #region Loops

        [Test]
        public void Loops_OverCapWaitVirtuallyWithValidHandles()
        {
            SoundDefinition loop = MakeDefinition(sfxLayer, SoundPlayback.Loop, maxInstances: 2);
            var handles = new List<SoundHandle>();
            for (int i = 0; i < 4; i++)
            {
                handles.Add(SoundPlayer.Play(loop));
            }

            Assert.AreEqual(2, CountOf(loop, true));
            Assert.AreEqual(4, CountOf(loop, false));
            Assert.IsTrue(handles.TrueForAll(handle => handle.IsPlaying));
        }

        [UnityTest]
        public IEnumerator StopLayer_StopsOnlyThatLayer()
        {
            SoundDefinition music = MakeDefinition(musicLayer, SoundPlayback.Loop);
            SoundDefinition sfx = MakeDefinition(sfxLayer, SoundPlayback.Loop);
            SoundHandle musicHandle = SoundPlayer.Play(music);
            SoundHandle sfxHandle = SoundPlayer.Play(sfx);

            SoundPlayer.StopLayer(sfxLayer, 0f);
            yield return null;

            Assert.IsTrue(musicHandle.IsPlaying);
            Assert.IsFalse(sfxHandle.IsPlaying);
        }

        [Test]
        public void SceneChange_StopsSceneScopedLoops()
        {
            SoundHandle handle = SoundPlayer.Play(MakeDefinition(sfxLayer, SoundPlayback.Loop));

            output.StopSceneScoped();

            Assert.IsFalse(handle.IsPlaying);
        }

        [UnityTest]
        public IEnumerator DestroyedOwner_StopsItsLoopWithAWarning()
        {
            var owner = new GameObject("LoopOwner");
            SoundHandle handle = SoundPlayer.PlayOwned(MakeDefinition(sfxLayer, SoundPlayback.Loop), null, owner);
            Object.Destroy(owner);
            LogAssert.Expect(LogType.Warning, new Regex("owner was destroyed"));

            yield return null;
            yield return null;

            Assert.IsFalse(handle.IsPlaying);
        }

        [Test]
        public void AnimationEvent_PlaysOneShotsAndRefusesLoops()
        {
            var animated = new GameObject("Animated");
            created.Add(animated);
            var events = animated.AddComponent<SoundAnimationEvents>();
            SoundDefinition hit = MakeDefinition(sfxLayer, SoundPlayback.OneShot);
            SoundDefinition loop = MakeDefinition(sfxLayer, SoundPlayback.Loop);

            events.PlaySound(new AnimationEvent { objectReferenceParameter = hit });
            LogAssert.Expect(LogType.Warning, new Regex("use a SoundEmitter for loops"));
            events.PlaySound(new AnimationEvent { objectReferenceParameter = loop });

            Assert.AreEqual(1, CountOf(hit, false));
            Assert.AreEqual(0, CountOf(loop, false));
        }

        #endregion

        #region Pause, duck and slots

        [Test]
        public void PausedLayer_RejectsOneShots()
        {
            SoundPlayer.PauseLayer(sfxLayer);
            SoundHandle handle = SoundPlayer.Play(MakeDefinition(sfxLayer, SoundPlayback.OneShot));
            SoundPlayer.ResumeLayer(sfxLayer);

            Assert.IsFalse(handle.IsPlaying);
            AudioEvent last = output.EventLog[output.EventLog.Count - 1];
            Assert.AreEqual(AudioEventType.Reject, last.Type);
            Assert.AreEqual(RejectReason.LayerPaused, last.Reason);
        }

        [UnityTest]
        public IEnumerator AlertLoop_DucksTheLayersItLists()
        {
            SoundPlayer.Play(MakeDefinition(alertLayer, SoundPlayback.Loop, priority: SoundPriority.Critical));

            yield return new WaitForSecondsRealtime(0.3f);

            Assert.Less(output.GetLayerDuck(musicLayer), 1f);
            Assert.AreEqual(1f, output.GetLayerDuck(sfxLayer));
        }

        [Test]
        public void SoundSlot_SwitchStopsThePreviousEvent()
        {
            SoundDefinition calm = MakeDefinition(musicLayer, SoundPlayback.Loop);
            SoundDefinition battle = MakeDefinition(musicLayer, SoundPlayback.Loop);
            var slot = new SoundSlot("Music");

            slot.Set(calm);
            slot.Set(calm);
            Assert.AreEqual(1, CountOf(calm, false));

            slot.Set(battle, 0f);
            Assert.AreEqual(battle, slot.Current);
            Assert.AreEqual(0, CountOf(calm, false));
            Assert.AreEqual(1, CountOf(battle, false));
        }

        [Test]
        public void SoundSlot_EventWithNoTracksIsTriedOnce()
        {
            SoundDefinition empty = Make<SoundDefinition>("SD_Empty");
            empty.ConfigureForTests(musicLayer, new AudioResource[0], SoundPlayback.Loop, 1, 30f, SoundPriority.Normal);
            var slot = new SoundSlot("Ambience");

            slot.Set(empty);
            int rejects = output.EventLog.Count;
            slot.Set(empty);
            slot.Set(empty);

            Assert.AreEqual(empty, slot.Current);
            Assert.AreEqual(rejects, output.EventLog.Count);
        }

        [Test]
        public void VolumeSlider_FollowsTheLoudnessCurve()
        {
            AudioVolumeState.SetVolume(channel, 0.5f);

            Assert.AreEqual(0.5f, AudioVolumeState.GetVolume(channel));
            Assert.AreEqual(0.25f, AudioVolumeState.GetEffective(channel), 0.0001f);
        }

        #endregion
    }
}
