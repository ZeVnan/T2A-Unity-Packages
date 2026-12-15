using System.Collections.Generic;
using System.Text;

namespace T2A.Audio
{
    // Debug commands for any in-game console or cheat menu: each returns a line to print. Layers are found by
    // asset name (case-insensitive) among the settings' layers, so a console can pass plain text.
    public static class AudioCheats
    {
        private const string NoOutput = "No AudioOutputView in the scene.";

        public static string ToggleOverlay()
        {
            AudioDebugView.Visible = !AudioDebugView.Visible;
            return AudioDebugView.Visible ? "Audio overlay on." : "Audio overlay off.";
        }

        public static string Status()
        {
            AudioOutputView output = AudioOutputView.Current;
            if (output == null)
            {
                return NoOutput;
            }

            var builder = new StringBuilder();
            AudioDebugView.AppendStatus(builder, output);
            return builder.ToString().TrimEnd();
        }

        public static string Loops()
        {
            AudioOutputView output = AudioOutputView.Current;
            if (output == null)
            {
                return NoOutput;
            }

            var builder = new StringBuilder();
            AudioDebugView.AppendLoops(builder, output);
            return builder.ToString().TrimEnd();
        }

        // "all" mutes every layer, "none" clears every debug mute and solo.
        public static string Mute(string layerName)
        {
            AudioOutputView output = AudioOutputView.Current;
            if (output == null)
            {
                return NoOutput;
            }

            if (Is(layerName, "none"))
            {
                output.ClearDebugMutes();
                return "Every layer audible.";
            }

            if (Is(layerName, "all"))
            {
                foreach (AudioLayer layer in output.Settings.Layers)
                {
                    output.SetDebugMuted(layer, true);
                }

                return "Every layer muted.";
            }

            AudioLayer found = FindLayer(output, layerName);
            if (found == null)
            {
                return UnknownLayer(output, layerName);
            }

            bool muted = !output.IsDebugMuted(found);
            output.SetDebugMuted(found, muted);
            return $"{found.name} {(muted ? "muted" : "audible")}.";
        }

        // "none" hears every layer again.
        public static string Solo(string layerName)
        {
            AudioOutputView output = AudioOutputView.Current;
            if (output == null)
            {
                return NoOutput;
            }

            if (Is(layerName, "none"))
            {
                output.SetSoloLayer(null);
                return "Solo off.";
            }

            AudioLayer found = FindLayer(output, layerName);
            if (found == null)
            {
                return UnknownLayer(output, layerName);
            }

            output.SetSoloLayer(found);
            return $"Only {found.name} is heard.";
        }

        public static string StopAll()
        {
            if (AudioOutputView.Current == null)
            {
                return NoOutput;
            }

            SoundPlayer.StopAll(0f);
            return "Every sound stopped.";
        }

        // Names accepted by Mute and Solo, for a console's autocomplete.
        public static IEnumerable<string> LayerNames()
        {
            AudioOutputView output = AudioOutputView.Current;
            if (output == null)
            {
                yield break;
            }

            foreach (AudioLayer layer in output.Settings.Layers)
            {
                if (layer != null)
                {
                    yield return layer.name;
                }
            }
        }

        private static AudioLayer FindLayer(AudioOutputView output, string layerName)
        {
            foreach (AudioLayer layer in output.Settings.Layers)
            {
                if (layer != null && Is(layer.name, layerName))
                {
                    return layer;
                }
            }

            return null;
        }

        private static string UnknownLayer(AudioOutputView output, string layerName)
        {
            return $"Unknown layer '{layerName}'. Layers: {string.Join(", ", LayerNames())}.";
        }

        private static bool Is(string a, string b) => string.Equals(a, b, System.StringComparison.OrdinalIgnoreCase);
    }
}
