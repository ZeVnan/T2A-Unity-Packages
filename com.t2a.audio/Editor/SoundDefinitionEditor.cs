using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace T2A.Audio
{
    // SoundDefinition inspector: authoring warnings and an edit-mode preview.
    [CustomEditor(typeof(SoundDefinition), true)]
    public class SoundDefinitionEditor : Editor
    {
        private static AudioSource previewSource;
        private int previewTrack = -1;
        private string namePrefix;

        private void OnEnable()
        {
            namePrefix = AudioValidation.FindDefinitionPrefix();
        }

        public override void OnInspectorGUI()
        {
            var definition = (SoundDefinition)target;
            foreach (string problem in AudioValidation.CheckDefinition(definition, namePrefix))
            {
                EditorGUILayout.HelpBox(problem, MessageType.Warning);
            }

            DrawDefaultInspector();

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!definition.HasTracks))
                {
                    if (GUILayout.Button("Preview"))
                    {
                        Preview(definition);
                    }
                }

                if (GUILayout.Button("Stop"))
                {
                    StopPreview();
                }
            }
        }

        private void OnDisable()
        {
            StopPreview();
        }

        // 2D, through no mixer group, ignoring runtime volumes and the player's settings.
        private void Preview(SoundDefinition definition)
        {
            if (previewSource == null)
            {
                var previewObject = new GameObject("SoundDefinitionPreview") { hideFlags = HideFlags.HideAndDontSave };
                previewSource = previewObject.AddComponent<AudioSource>();
                previewSource.playOnAwake = false;
            }

            previewTrack = TrackOrderRule.Next(definition.TrackOrder, definition.TrackCount, previewTrack, Random.value);
            AudioResource track = definition.GetTrack(previewTrack);
            if (track == null)
            {
                return;
            }

            previewSource.Stop();
            previewSource.resource = track;
            previewSource.loop = definition.Playback == SoundPlayback.Loop;
            previewSource.volume = definition.NextVolume();
            previewSource.pitch = track is AudioClip ? definition.NextPitch() : 1f;
            previewSource.Play();
        }

        private static void StopPreview()
        {
            if (previewSource != null)
            {
                previewSource.Stop();
            }
        }
    }
}
