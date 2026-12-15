using System.IO;
using System.Text;
using UnityEngine;

namespace T2A.Audio
{
    // An on-screen overlay of what audio is doing: budget use, voices per layer, steals and rejects, and every
    // registered loop with who started it. Put it next to the AudioOutputView; toggle with Visible or AudioCheats.
    public class AudioDebugView : MonoBehaviour
    {
        public static bool Visible { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Visible = false;
        }

        [SerializeField]
        private Vector2 position = new Vector2(10f, 10f);
        [SerializeField]
        private float width = 480f;
        [SerializeField, Min(1)]
        private int maxLoopRows = 20;

        private readonly StringBuilder text = new StringBuilder();
        private GUIStyle style;

        protected virtual void OnGUI()
        {
            AudioOutputView output = AudioOutputView.Current;
            if (!Visible || output == null)
            {
                return;
            }

            if (style == null)
            {
                style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 12, richText = false };
            }

            text.Clear();
            AppendStatus(text, output);
            AppendLoops(text, output, maxLoopRows);
            float height = style.CalcHeight(new GUIContent(text.ToString()), width);
            GUI.Box(new Rect(position.x, position.y, width, height), text.ToString(), style);
        }

        // Budget, steals/rejects and one line per layer; shared with AudioCheats.Status.
        public static void AppendStatus(StringBuilder builder, AudioOutputView output)
        {
            AudioMixSettings settings = output.Settings;
            int budget = settings.VoiceBudget;
            builder.Append("Voices ").Append(output.RealVoiceCount).Append('/').Append(budget)
                .Append(" (+").Append(output.FadingVoiceCount).Append(" fading)")
                .Append("   steals/s ").Append(output.StealsPerSecond)
                .Append("   rejects/s ").Append(output.RejectsPerSecond);
            if (output.SoloLayer != null)
            {
                builder.Append("   SOLO ").Append(output.SoloLayer.name);
            }

            builder.AppendLine();
            foreach (AudioLayer layer in settings.Layers)
            {
                if (layer == null)
                {
                    continue;
                }

                int real = 0;
                int waiting = 0;
                foreach (SoundInstance instance in output.Instances)
                {
                    if (instance.Definition.Layer != layer)
                    {
                        continue;
                    }

                    if (instance.IsVirtual)
                    {
                        waiting++;
                    }
                    else
                    {
                        real++;
                    }
                }

                builder.Append(layer.name.PadRight(14)).Append(real);
                if (layer.MaxVoices > 0)
                {
                    builder.Append('/').Append(layer.MaxVoices);
                }

                if (waiting > 0)
                {
                    builder.Append("  +").Append(waiting).Append(" waiting");
                }

                float volume = output.GetLayerVolume(layer);
                if (volume < 1f)
                {
                    builder.Append("  vol ").Append(volume.ToString("0.00"));
                }

                float duck = output.GetLayerDuck(layer);
                if (duck < 0.99f)
                {
                    builder.Append("  duck ").Append(duck.ToString("0.00"));
                }

                if (output.IsLayerPaused(layer))
                {
                    builder.Append("  PAUSED");
                }

                if (output.IsDebugMuted(layer))
                {
                    builder.Append("  MUTED");
                }

                builder.AppendLine();
            }
        }

        // Every registered loop, its distance and its owner; shared with AudioCheats.Loops.
        public static void AppendLoops(StringBuilder builder, AudioOutputView output, int maxRows = 20)
        {
            builder.AppendLine("Loops:");
            Vector3 listenerPosition = output.ListenerPosition;
            int rows = 0;
            foreach (SoundInstance instance in output.Instances)
            {
                if (!instance.Definition.IsLoop || !instance.IsPlaying)
                {
                    continue;
                }

                if (rows++ == maxRows)
                {
                    builder.AppendLine("  ...");
                    break;
                }

                builder.Append(instance.IsVirtual ? "  (wait) " : "  ").Append(instance.Definition.name);
                if (instance.Spatial)
                {
                    builder.Append("  ").Append(instance.DistanceTo(listenerPosition).ToString("0")).Append('m');
                }

                builder.Append("  <- ").AppendLine(OwnerLabel(instance));
            }
        }

        public static string OwnerLabel(SoundInstance instance)
        {
            if (instance.OwnerObject != null)
            {
                return instance.OwnerObject.name;
            }

            if (!string.IsNullOrEmpty(instance.OwnerLabel))
            {
                return instance.OwnerLabel;
            }

            return string.IsNullOrEmpty(instance.CallerPath)
                ? "?"
                : $"{Path.GetFileNameWithoutExtension(instance.CallerPath)}:{instance.CallerLine}";
        }
    }
}
