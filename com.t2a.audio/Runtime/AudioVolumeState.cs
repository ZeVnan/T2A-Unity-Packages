using System;
using System.Collections.Generic;
using UnityEngine;

namespace T2A.Audio
{
    // The player's audio settings on this machine: a volume and a mute toggle per channel asset, and mute
    // while the window is in the background. Changes apply at once; Save() keeps them across launches.
    public static class AudioVolumeState
    {
        private sealed class Entry
        {
            public float Volume;
            public bool Muted;
        }

        private static readonly Dictionary<AudioChannel, Entry> entries = new Dictionary<AudioChannel, Entry>();
        private static string muteInBackgroundKey = "audio.muteInBackground";
        private static bool muteInBackgroundDefault = true;
        private static float volumeCurveExponent = 2f;
        private static bool muteInBackground = true;
        private static bool muteInBackgroundLoaded;

        // Raised after any setting changes, for settings screens that mirror them.
        public static event Action Changed;

        // Static state otherwise survives into the next Play session when the project disables Domain Reload.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            entries.Clear();
            muteInBackgroundKey = "audio.muteInBackground";
            muteInBackgroundDefault = true;
            volumeCurveExponent = 2f;
            muteInBackground = true;
            muteInBackgroundLoaded = false;
            Changed = null;
        }

        // Called by AudioOutputView on start; before it, the package defaults are used.
        public static void Configure(AudioMixSettings settings)
        {
            volumeCurveExponent = settings.VolumeCurveExponent;
            if (settings.MuteInBackgroundDefault != muteInBackgroundDefault)
            {
                muteInBackgroundDefault = settings.MuteInBackgroundDefault;
                muteInBackgroundLoaded = false;
            }

            string backgroundKey = settings.MuteInBackgroundKey;
            if (!string.IsNullOrEmpty(backgroundKey) && backgroundKey != muteInBackgroundKey)
            {
                muteInBackgroundKey = backgroundKey;
                muteInBackgroundLoaded = false;
            }
        }

        public static bool MuteInBackground
        {
            get
            {
                EnsureMuteInBackgroundLoaded();
                return muteInBackground;
            }
            set
            {
                EnsureMuteInBackgroundLoaded();
                muteInBackground = value;
                Changed?.Invoke();
            }
        }

        // The slider value as stored, before the loudness curve.
        public static float GetVolume(AudioChannel channel)
        {
            return channel != null ? GetEntry(channel).Volume : 1f;
        }

        public static void SetVolume(AudioChannel channel, float volume)
        {
            if (channel == null)
            {
                return;
            }

            GetEntry(channel).Volume = Mathf.Clamp01(volume);
            Changed?.Invoke();
        }

        public static bool IsMuted(AudioChannel channel)
        {
            return channel != null && GetEntry(channel).Muted;
        }

        public static void SetMuted(AudioChannel channel, bool muted)
        {
            if (channel == null)
            {
                return;
            }

            GetEntry(channel).Muted = muted;
            Changed?.Invoke();
        }

        // Gain the mix uses: the slider value through the loudness curve, 0 when muted, 1 for no channel.
        public static float GetEffective(AudioChannel channel)
        {
            if (channel == null)
            {
                return 1f;
            }

            Entry entry = GetEntry(channel);
            return entry.Muted ? 0f : ToGain(entry.Volume);
        }

        // Slider value 0-1 → linear gain.
        public static float ToGain(float sliderValue)
        {
            return Mathf.Pow(Mathf.Clamp01(sliderValue), volumeCurveExponent);
        }

        // Writes every channel read or changed this session.
        public static void Save()
        {
            foreach (KeyValuePair<AudioChannel, Entry> pair in entries)
            {
                if (pair.Key == null)
                {
                    continue;
                }

                PlayerPrefs.SetFloat(pair.Key.PrefsKey, pair.Value.Volume);
                PlayerPrefs.SetInt(MutedKey(pair.Key), pair.Value.Muted ? 1 : 0);
            }

            EnsureMuteInBackgroundLoaded();
            PlayerPrefs.SetInt(muteInBackgroundKey, muteInBackground ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void ResetToDefaults(IEnumerable<AudioChannel> channels)
        {
            foreach (AudioChannel channel in channels)
            {
                if (channel == null)
                {
                    continue;
                }

                Entry entry = GetEntry(channel);
                entry.Volume = channel.DefaultVolume;
                entry.Muted = false;
            }

            muteInBackground = muteInBackgroundDefault;
            muteInBackgroundLoaded = true;
            Changed?.Invoke();
        }

        private static Entry GetEntry(AudioChannel channel)
        {
            if (!entries.TryGetValue(channel, out Entry entry))
            {
                entry = new Entry
                {
                    Volume = PlayerPrefs.GetFloat(channel.PrefsKey, channel.DefaultVolume),
                    Muted = PlayerPrefs.GetInt(MutedKey(channel), 0) == 1
                };
                entries.Add(channel, entry);
            }

            return entry;
        }

        private static void EnsureMuteInBackgroundLoaded()
        {
            if (!muteInBackgroundLoaded)
            {
                muteInBackground = PlayerPrefs.GetInt(muteInBackgroundKey, muteInBackgroundDefault ? 1 : 0) == 1;
                muteInBackgroundLoaded = true;
            }
        }

        private static string MutedKey(AudioChannel channel) => channel.PrefsKey + ".muted";
    }
}
