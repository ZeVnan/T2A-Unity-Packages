using UnityEditor;
using UnityEngine;

namespace T2A.Audio
{
    // AudioMixSettings inspector: setup problems and the project audio settings check.
    [CustomEditor(typeof(AudioMixSettings))]
    public class AudioMixSettingsEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            foreach (string problem in AudioValidation.CheckSettings((AudioMixSettings)target))
            {
                EditorGUILayout.HelpBox(problem, MessageType.Warning);
            }

            bool projectAudioOff = false;
            foreach (string problem in AudioValidation.CheckProjectAudio((AudioMixSettings)target))
            {
                EditorGUILayout.HelpBox(problem, MessageType.Info);
                projectAudioOff = true;
            }

            if (projectAudioOff && GUILayout.Button("Apply recommended Project Settings > Audio"))
            {
                AudioValidation.ApplyRecommendedProjectAudio((AudioMixSettings)target);
            }

            DrawDefaultInspector();

            EditorGUILayout.Space();
            if (GUILayout.Button("Open Audio Monitor"))
            {
                AudioMonitorWindow.Open();
            }
        }
    }
}
