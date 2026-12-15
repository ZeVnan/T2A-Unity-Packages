using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace T2A.Audio
{
    // Setup checks shared by the inspectors, the monitor window and the Validate menu.
    public static class AudioValidation
    {
        private const string AudioManagerPath = "ProjectSettings/AudioManager.asset";

        #region Definitions

        public static IEnumerable<string> CheckDefinition(SoundDefinition definition, string namePrefix)
        {
            if (!string.IsNullOrEmpty(namePrefix) && !definition.name.StartsWith(namePrefix))
            {
                yield return $"Name should start with '{namePrefix}'.";
            }

            if (definition.Layer == null)
            {
                yield return "No layer: plays through no mixer group, channel or layer cap.";
            }

            if (definition.TrackCount == 0)
            {
                yield return "No tracks: this event plays nothing.";
            }

            for (int i = 0; i < definition.TrackCount; i++)
            {
                if (definition.GetTrack(i) == null)
                {
                    yield return $"Track {i} is empty.";
                }
            }

            if (definition.IsLoop && definition.FadeOut <= 0f)
            {
                yield return "A loop with no fade-out cuts off when stopped.";
            }

            if (definition.Playback == SoundPlayback.Playlist && definition.TrackCount < 2)
            {
                yield return "A playlist with one track behaves like a loop with a gap.";
            }
        }

        // The prefix from the project's AudioMixSettings, or empty when there is none.
        public static string FindDefinitionPrefix()
        {
            AudioMixSettings settings = FindSettings();
            return settings != null ? settings.DefinitionNamePrefix : string.Empty;
        }

        public static AudioMixSettings FindSettings()
        {
            string[] guids = AssetDatabase.FindAssets("t:" + nameof(AudioMixSettings));
            return guids.Length > 0 ? AssetDatabase.LoadAssetAtPath<AudioMixSettings>(AssetDatabase.GUIDToAssetPath(guids[0])) : null;
        }

        [MenuItem("Tools/T2A/Audio/Validate Sound Definitions")]
        public static void ValidateAllDefinitions()
        {
            string prefix = FindDefinitionPrefix();
            int problems = 0;
            string[] guids = AssetDatabase.FindAssets("t:" + nameof(SoundDefinition));
            foreach (string guid in guids)
            {
                var definition = AssetDatabase.LoadAssetAtPath<SoundDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                foreach (string problem in CheckDefinition(definition, prefix))
                {
                    Debug.LogWarning($"[T2A Audio] {definition.name}: {problem}", definition);
                    problems++;
                }
            }

            foreach (string problem in CheckSettings(FindSettings()))
            {
                Debug.LogWarning($"[T2A Audio] {problem}");
                problems++;
            }

            foreach (string problem in CheckProjectAudio(FindSettings()))
            {
                Debug.LogWarning($"[T2A Audio] {problem}");
                problems++;
            }

            Debug.Log($"[T2A Audio] Checked {guids.Length} sound definitions: {problems} problem(s).");
        }

        #endregion

        #region Settings and layers

        public static IEnumerable<string> CheckSettings(AudioMixSettings settings)
        {
            if (settings == null)
            {
                yield return "No AudioMixSettings asset in the project.";
                yield break;
            }

            if (settings.MasterChannel == null)
            {
                yield return "AudioMixSettings has no Master channel: the Master slider does nothing.";
            }

            if (settings.Layers.Length == 0)
            {
                yield return "AudioMixSettings lists no layers: the overlay and monitor show none.";
            }

            foreach (AudioLayer layer in settings.Layers)
            {
                if (layer == null)
                {
                    yield return "AudioMixSettings has an empty layer slot.";
                    continue;
                }

                if (layer.MixerGroup == null)
                {
                    yield return $"Layer {layer.name} has no mixer group.";
                }

                if (layer.Channel == null)
                {
                    yield return $"Layer {layer.name} has no volume channel: no settings slider affects it.";
                }
            }
        }

        #endregion

        #region Project audio settings

        // Compares Project Settings > Audio with the values the settings asset recommends.
        public static IEnumerable<string> CheckProjectAudio(AudioMixSettings settings)
        {
            SerializedObject audioManager = settings != null ? LoadAudioManager() : null;
            if (audioManager == null)
            {
                yield break;
            }

            int recommendedReal = settings.RecommendedRealVoices;
            int recommendedVirtual = settings.RecommendedVirtualVoices;
            int recommendedDsp = settings.RecommendedDspBufferSize;

            int real = audioManager.FindProperty("m_RealVoiceCount").intValue;
            int virtualVoices = audioManager.FindProperty("m_VirtualVoiceCount").intValue;
            int dsp = audioManager.FindProperty("m_DSPBufferSize").intValue;
            if (recommendedReal > 0 && real < recommendedReal)
            {
                yield return $"Project Settings > Audio: Max Real Voices is {real}, recommended {recommendedReal}.";
            }

            if (recommendedVirtual > 0 && virtualVoices < recommendedVirtual)
            {
                yield return $"Project Settings > Audio: Max Virtual Voices is {virtualVoices}, recommended {recommendedVirtual}.";
            }

            if (recommendedDsp > 0 && dsp != recommendedDsp)
            {
                yield return $"Project Settings > Audio: DSP buffer size is {dsp}, recommended {recommendedDsp}.";
            }
        }

        public static void ApplyRecommendedProjectAudio(AudioMixSettings settings)
        {
            SerializedObject audioManager = settings != null ? LoadAudioManager() : null;
            if (audioManager == null)
            {
                return;
            }

            SetIfRecommended(audioManager, "m_RealVoiceCount", settings.RecommendedRealVoices);
            SetIfRecommended(audioManager, "m_VirtualVoiceCount", settings.RecommendedVirtualVoices);
            SetIfRecommended(audioManager, "m_DSPBufferSize", settings.RecommendedDspBufferSize);
            audioManager.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        private static void SetIfRecommended(SerializedObject audioManager, string property, int recommended)
        {
            if (recommended > 0)
            {
                audioManager.FindProperty(property).intValue = recommended;
            }
        }

        private static SerializedObject LoadAudioManager()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(AudioManagerPath);
            return assets.Length > 0 ? new SerializedObject(assets[0]) : null;
        }

        #endregion
    }
}
