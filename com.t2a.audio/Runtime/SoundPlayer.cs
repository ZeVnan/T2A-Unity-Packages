using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace T2A.Audio
{
    // The one entry point for playing, stopping and turning down sound events, callable from anywhere.
    // A loop or playlist keeps playing until it is stopped through its handle, its event, its layer or StopAll
    // (SoundEmitter and SoundSlot do this for you). A negative fade means the event's own fade-out.
    // The caller's file and line are recorded for the debug tools. Does nothing until an AudioOutputView exists.
    public static class SoundPlayer
    {
        private static bool missingWarned;

        #region Play

        // 2D: same loudness everywhere (UI, the local player's own actions, music).
        public static SoundHandle Play(SoundDefinition definition,
            [CallerFilePath] string callerPath = "", [CallerLineNumber] int callerLine = 0)
        {
            AudioOutputView output = Output;
            return output != null
                ? output.Play(definition, output.ListenerPosition, null, false, 0f, null, null, callerPath, callerLine)
                : default;
        }

        // 2D, panned left (-1) to right (1), for a sound whose source is off screen.
        public static SoundHandle PlayPanned(SoundDefinition definition, float pan,
            [CallerFilePath] string callerPath = "", [CallerLineNumber] int callerLine = 0)
        {
            AudioOutputView output = Output;
            return output != null
                ? output.Play(definition, output.ListenerPosition, null, false, Mathf.Clamp(pan, -1f, 1f), null, null, callerPath, callerLine)
                : default;
        }

        // 3D at a fixed world position.
        public static SoundHandle Play(SoundDefinition definition, Vector3 position,
            [CallerFilePath] string callerPath = "", [CallerLineNumber] int callerLine = 0)
        {
            AudioOutputView output = Output;
            return output != null
                ? output.Play(definition, position, null, true, 0f, null, null, callerPath, callerLine)
                : default;
        }

        // 3D following a moving object; a loop stops (with a warning) if the object is destroyed first.
        public static SoundHandle Play(SoundDefinition definition, Transform follow,
            [CallerFilePath] string callerPath = "", [CallerLineNumber] int callerLine = 0)
        {
            AudioOutputView output = Output;
            return output != null && follow != null
                ? output.Play(definition, follow.position, follow, true, 0f, null, null, callerPath, callerLine)
                : default;
        }

        // 3D when follow is set, otherwise 2D; the owner object or label is what the debug tools show.
        public static SoundHandle PlayOwned(SoundDefinition definition, Transform follow, Object ownerObject, string ownerLabel = null)
        {
            AudioOutputView output = Output;
            if (output == null)
            {
                return default;
            }

            return follow != null
                ? output.Play(definition, follow.position, follow, true, 0f, ownerObject, ownerLabel, null, 0)
                : output.Play(definition, output.ListenerPosition, null, false, 0f, ownerObject, ownerLabel, null, 0);
        }

        // Loads a definition's clips now, so the first play doesn't load them mid-game.
        // AudioRandomContainer exposes no element list, so only plain clips are preloaded.
        public static void Preload(SoundDefinition definition)
        {
            if (definition == null)
            {
                return;
            }

            for (int i = 0; i < definition.TrackCount; i++)
            {
                if (definition.GetTrack(i) is AudioClip clip && clip.loadState == AudioDataLoadState.Unloaded)
                {
                    clip.LoadAudioData();
                }
            }
        }

        #endregion

        #region Stop and pause

        public static void Stop(SoundHandle handle, float fadeSeconds = -1f)
        {
            handle.Stop(fadeSeconds);
        }

        // Every playing instance of this event.
        public static void Stop(SoundDefinition definition, float fadeSeconds = -1f)
        {
            AudioOutputView output = Output;
            if (output != null)
            {
                output.Stop(definition, fadeSeconds);
            }
        }

        public static void StopLayer(AudioLayer layer, float fadeSeconds = -1f)
        {
            AudioOutputView output = Output;
            if (output != null)
            {
                output.StopLayer(layer, fadeSeconds);
            }
        }

        public static void StopAll(float fadeSeconds = -1f)
        {
            AudioOutputView output = Output;
            if (output != null)
            {
                output.StopAll(fadeSeconds);
            }
        }

        // A paused layer drops new one-shots; its loops resume where they were.
        public static void PauseLayer(AudioLayer layer)
        {
            AudioOutputView output = Output;
            if (output != null)
            {
                output.SetLayerPaused(layer, true);
            }
        }

        public static void ResumeLayer(AudioLayer layer)
        {
            AudioOutputView output = Output;
            if (output != null)
            {
                output.SetLayerPaused(layer, false);
            }
        }

        public static bool IsLayerPaused(AudioLayer layer)
        {
            AudioOutputView output = Output;
            return output != null && output.IsLayerPaused(layer);
        }

        public static bool IsPlaying(SoundDefinition definition)
        {
            AudioOutputView output = Output;
            return output != null && output.IsPlaying(definition);
        }

        // Every loop and playlist still registered, to check each one is stopped by its owner.
        public static void GetActiveLoops(List<SoundDefinition> results)
        {
            results.Clear();
            AudioOutputView output = Output;
            if (output != null)
            {
                output.GetActiveLoops(results);
            }
        }

        #endregion

        #region Runtime volume

        // 0-1 on top of the event's own volume, for every instance of the event, now and later.
        public static void SetEventVolume(SoundDefinition definition, float volume, float fadeSeconds = 0f)
        {
            AudioOutputView output = Output;
            if (output != null)
            {
                output.SetEventVolume(definition, volume, fadeSeconds);
            }
        }

        public static float GetEventVolume(SoundDefinition definition)
        {
            AudioOutputView output = Output;
            return output != null ? output.GetEventVolume(definition) : 1f;
        }

        // 0-1 for a whole layer, on top of the player's settings (e.g. music lowered during a dialog).
        public static void SetLayerVolume(AudioLayer layer, float volume, float fadeSeconds = 0f)
        {
            AudioOutputView output = Output;
            if (output != null)
            {
                output.SetLayerVolume(layer, volume, fadeSeconds);
            }
        }

        public static float GetLayerVolume(AudioLayer layer)
        {
            AudioOutputView output = Output;
            return output != null ? output.GetLayerVolume(layer) : 1f;
        }

        #endregion

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            missingWarned = false;
        }

        private static AudioOutputView Output
        {
            get
            {
                AudioOutputView output = AudioOutputView.Current;
                if (output == null && !missingWarned)
                {
                    missingWarned = true;
                    Debug.LogWarning("[T2A Audio] No AudioOutputView in the scene; sounds are skipped.");
                }

                return output;
            }
        }
    }
}
