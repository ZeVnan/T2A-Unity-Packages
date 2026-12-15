using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace T2A.Audio
{
    // Play-mode view of the audio output: voice budget, per-layer state with debug mute/solo, live instances and the event log.
    public class AudioMonitorWindow : EditorWindow
    {
        private readonly List<AudioEvent> events = new List<AudioEvent>();
        private Vector2 instanceScroll;
        private Vector2 eventScroll;
        private bool showPlays = true;
        private bool showSteals = true;
        private bool showRejects = true;
        private bool showStops;
        private bool showVirtual;
        private string definitionFilter = string.Empty;
        private string packageVersion;

        [MenuItem("Window/T2A/Audio Monitor")]
        public static void Open()
        {
            GetWindow<AudioMonitorWindow>("Audio Monitor");
        }

        private void OnEnable()
        {
            PackageInfo package = PackageInfo.FindForAssembly(typeof(AudioOutputView).Assembly);
            packageVersion = package != null ? package.version : "?";
        }

        private void OnInspectorUpdate()
        {
            if (Application.isPlaying)
            {
                Repaint();
            }
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField($"T2A Audio {packageVersion}", EditorStyles.miniLabel);
            AudioOutputView output = AudioOutputView.Current;
            if (!Application.isPlaying || output == null)
            {
                EditorGUILayout.HelpBox("Enter Play Mode with an AudioOutputView in the scene.", MessageType.Info);
                return;
            }

            DrawSummary(output);
            DrawLayers(output);
            DrawInstances(output);
            DrawEvents(output);
        }

        #region Summary and layers

        private static void DrawSummary(AudioOutputView output)
        {
            int budget = output.Settings.VoiceBudget;
            int used = output.RealVoiceCount;
            Rect bar = EditorGUILayout.GetControlRect(false, 18f);
            EditorGUI.ProgressBar(bar, budget > 0 ? (float)used / budget : 0f, $"Voices {used}/{budget}  (+{output.FadingVoiceCount} fading)");
            EditorGUILayout.LabelField($"Instances {output.Instances.Count}   Steals/s {output.StealsPerSecond}   Rejects/s {output.RejectsPerSecond}");
        }

        private static void DrawLayers(AudioOutputView output)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Layers", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Layer", GUILayout.Width(110));
                GUILayout.Label("Voices", GUILayout.Width(60));
                GUILayout.Label("Vol", GUILayout.Width(40));
                GUILayout.Label("Duck", GUILayout.Width(40));
                GUILayout.Label("Paused", GUILayout.Width(50));
                GUILayout.Label("Mute", GUILayout.Width(40));
                GUILayout.Label("Solo", GUILayout.Width(40));
            }

            foreach (AudioLayer layer in output.Settings.Layers)
            {
                if (layer == null)
                {
                    continue;
                }

                int real = 0;
                foreach (SoundInstance instance in output.Instances)
                {
                    if (instance.Definition.Layer == layer && !instance.IsVirtual)
                    {
                        real++;
                    }
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(layer.name, GUILayout.Width(110));
                    GUILayout.Label(layer.MaxVoices > 0 ? $"{real}/{layer.MaxVoices}" : real.ToString(), GUILayout.Width(60));
                    GUILayout.Label(output.GetLayerVolume(layer).ToString("0.00"), GUILayout.Width(40));
                    GUILayout.Label(output.GetLayerDuck(layer).ToString("0.00"), GUILayout.Width(40));
                    GUILayout.Label(output.IsLayerPaused(layer) ? "yes" : "", GUILayout.Width(50));

                    bool muted = GUILayout.Toggle(output.IsDebugMuted(layer), GUIContent.none, GUILayout.Width(40));
                    if (muted != output.IsDebugMuted(layer))
                    {
                        output.SetDebugMuted(layer, muted);
                    }

                    bool solo = GUILayout.Toggle(output.SoloLayer == layer, GUIContent.none, GUILayout.Width(40));
                    if (solo != (output.SoloLayer == layer))
                    {
                        output.SetSoloLayer(solo ? layer : null);
                    }
                }
            }

            if (GUILayout.Button("Clear mute/solo", GUILayout.Width(120)))
            {
                output.ClearDebugMutes();
            }
        }

        #endregion

        #region Instances

        private void DrawInstances(AudioOutputView output)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Instances", EditorStyles.boldLabel);
            instanceScroll = EditorGUILayout.BeginScrollView(instanceScroll, GUILayout.MinHeight(120));
            foreach (SoundInstance instance in output.Instances)
            {
                if (!PassesFilter(instance.Definition))
                {
                    continue;
                }

                string state = instance.Stopping ? "stopping" : instance.Paused ? "paused" : instance.IsVirtual ? "virtual" : "real";
                string where = instance.Spatial ? $"{instance.ListenerDistance:0.0}m" : "2D";
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(instance.Definition.name, EditorStyles.linkLabel, GUILayout.Width(180)))
                    {
                        EditorGUIUtility.PingObject(instance.Definition);
                    }

                    GUILayout.Label(state, GUILayout.Width(60));
                    GUILayout.Label(where, GUILayout.Width(50));
                    GUILayout.Label(instance.Volume.ToString("0.00"), GUILayout.Width(40));
                    GUILayout.Label(AudioDebugView.OwnerLabel(instance));
                    if (GUILayout.Button("Stop", GUILayout.Width(40)))
                    {
                        new SoundHandle(instance).Stop();
                    }
                }
            }

            EditorGUILayout.EndScrollView();
        }

        #endregion

        #region Event log

        private void DrawEvents(AudioOutputView output)
        {
            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Events", EditorStyles.boldLabel, GUILayout.Width(50));
                showPlays = GUILayout.Toggle(showPlays, "Play", EditorStyles.toolbarButton);
                showSteals = GUILayout.Toggle(showSteals, "Steal", EditorStyles.toolbarButton);
                showRejects = GUILayout.Toggle(showRejects, "Reject", EditorStyles.toolbarButton);
                showStops = GUILayout.Toggle(showStops, "Stop", EditorStyles.toolbarButton);
                showVirtual = GUILayout.Toggle(showVirtual, "Virtual", EditorStyles.toolbarButton);
                definitionFilter = EditorGUILayout.TextField(definitionFilter, EditorStyles.toolbarSearchField);
                if (GUILayout.Button("Clear", EditorStyles.toolbarButton, GUILayout.Width(45)))
                {
                    output.EventLog.Clear();
                }
            }

            output.EventLog.CopyTo(events);
            eventScroll = EditorGUILayout.BeginScrollView(eventScroll, GUILayout.MinHeight(140));
            for (int i = events.Count - 1; i >= 0; i--)
            {
                AudioEvent audioEvent = events[i];
                if (!PassesType(audioEvent.Type) || !PassesFilter(audioEvent.Definition))
                {
                    continue;
                }

                string name = audioEvent.Definition != null ? audioEvent.Definition.name : "(destroyed)";
                string detail = audioEvent.Type == AudioEventType.Steal && audioEvent.Victim != null
                    ? $"from {audioEvent.Victim.name} ({audioEvent.Reason})"
                    : audioEvent.Reason != RejectReason.None ? audioEvent.Reason.ToString() : string.Empty;
                EditorGUILayout.LabelField($"{audioEvent.Time,8:0.00}  {audioEvent.Type,-10} {name}  {detail}");
            }

            EditorGUILayout.EndScrollView();
        }

        private bool PassesType(AudioEventType type)
        {
            switch (type)
            {
                case AudioEventType.Play: return showPlays;
                case AudioEventType.Steal: return showSteals;
                case AudioEventType.Reject: return showRejects;
                case AudioEventType.Stop: return showStops;
                default: return showVirtual;
            }
        }

        private bool PassesFilter(SoundDefinition definition)
        {
            return string.IsNullOrEmpty(definitionFilter)
                || (definition != null && definition.name.IndexOf(definitionFilter, System.StringComparison.OrdinalIgnoreCase) >= 0);
        }

        #endregion
    }
}
