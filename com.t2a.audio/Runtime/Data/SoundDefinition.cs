using System;
using UnityEngine;
using UnityEngine.Audio;

namespace T2A.Audio
{
    public enum SoundPlayback
    {
        // Plays one track and ends.
        OneShot,
        // Repeats one track until stopped.
        Loop,
        // Plays tracks one after another, with an optional silence between them, until stopped.
        Playlist
    }

    public enum TrackOrder
    {
        RandomNoRepeat,
        Random,
        Sequential
    }

    public enum SoundLifetime
    {
        // Stopped when the active scene changes.
        Scene,
        // Keeps playing across scene loads (music, UI).
        Persistent
    }

    // One sound event: its tracks, its layer and how it plays. Code holds this, never a clip.
    // Not sealed: a project may derive it to carry extra data of its own.
    [CreateAssetMenu(fileName = "SD_", menuName = "T2A/Audio/Sound Definition")]
    public class SoundDefinition : ScriptableObject
    {
        #region Tracks and layer

        [SerializeField]
        private AudioLayer layer;
        // Any imported audio file (wav, ogg, mp3, aiff) or an AudioRandomContainer.
        [SerializeField]
        private AudioResource[] tracks = Array.Empty<AudioResource>();
        [SerializeField]
        private TrackOrder trackOrder = TrackOrder.RandomNoRepeat;

        #endregion

        #region Playback

        [SerializeField]
        private SoundPlayback playback = SoundPlayback.OneShot;
        [SerializeField]
        private SoundLifetime lifetime = SoundLifetime.Scene;
        [SerializeField, Min(0f)]
        private float playlistGapMin;
        [SerializeField, Min(0f)]
        private float playlistGapMax;
        [SerializeField, Min(0f)]
        private float fadeIn;
        // Used when a stop call gives no fade of its own.
        [SerializeField, Min(0f)]
        private float fadeOut;

        #endregion

        #region Volume and pitch

        [SerializeField, Range(0f, 1f)]
        private float volume = 1f;
        [SerializeField, Range(0f, 0.5f)]
        private float volumeJitter;
        // Applied to plain clips only; a random container sets its own pitch.
        [SerializeField, Range(0.1f, 3f)]
        private float pitchMin = 0.95f;
        [SerializeField, Range(0.1f, 3f)]
        private float pitchMax = 1.05f;

        #endregion

        #region 3D

        [SerializeField, Min(0f)]
        private float minDistance = 3f;
        // Beyond this a 3D one-shot is never started and a 3D loop gives up its voice until the listener comes back.
        [SerializeField, Min(0f)]
        private float maxDistance = 30f;
        [SerializeField]
        private AudioRolloffMode rolloff = AudioRolloffMode.Logarithmic;

        #endregion

        #region Voice limits

        [SerializeField]
        private SoundPriority priority = SoundPriority.Normal;
        // One-shots: playing at once. Loops: the nearest this many get a voice, the rest wait silently.
        [SerializeField, Min(1)]
        private int maxInstances = 4;
        [SerializeField, Min(0f)]
        private float minGap = 0.05f;

        // Layer whose defaults were last applied, so changing the layer in the inspector re-applies them once.
        [SerializeField, HideInInspector]
        private AudioLayer defaultsAppliedFor;

        #endregion

        public AudioLayer Layer => layer;
        public TrackOrder TrackOrder => trackOrder;
        public int TrackCount => tracks.Length;
        public SoundPlayback Playback => playback;
        public bool IsLoop => playback != SoundPlayback.OneShot;
        public SoundLifetime Lifetime => lifetime;
        public float FadeIn => fadeIn;
        public float FadeOut => fadeOut;
        public float MinDistance => minDistance;
        public float MaxDistance => maxDistance;
        public AudioRolloffMode Rolloff => rolloff;
        public SoundPriority Priority => priority;
        public int MaxInstances => maxInstances;
        public float MinGap => minGap;

        public bool HasTracks
        {
            get
            {
                foreach (AudioResource track in tracks)
                {
                    if (track != null)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public AudioResource GetTrack(int index)
        {
            return index >= 0 && index < tracks.Length ? tracks[index] : null;
        }

        public virtual float NextVolume()
        {
            return Mathf.Clamp01(volume * (1f - UnityEngine.Random.Range(0f, volumeJitter)));
        }

        public virtual float NextPitch()
        {
            return UnityEngine.Random.Range(pitchMin, pitchMax);
        }

        public virtual float NextPlaylistGap()
        {
            return UnityEngine.Random.Range(playlistGapMin, playlistGapMax);
        }

        protected virtual void OnValidate()
        {
            if (layer != defaultsAppliedFor)
            {
                if (layer != null)
                {
                    priority = layer.DefaultPriority;
                    lifetime = layer.DefaultLifetime;
                }

                defaultsAppliedFor = layer;
            }

            maxDistance = Mathf.Max(maxDistance, minDistance);
            pitchMax = Mathf.Max(pitchMax, pitchMin);
            playlistGapMax = Mathf.Max(playlistGapMax, playlistGapMin);
        }

        internal void ConfigureForTests(AudioLayer testLayer, AudioResource[] testTracks, SoundPlayback testPlayback,
            int testMaxInstances, float testMaxDistance, SoundPriority testPriority)
        {
            layer = testLayer;
            tracks = testTracks;
            playback = testPlayback;
            maxInstances = testMaxInstances;
            maxDistance = testMaxDistance;
            priority = testPriority;
            minGap = 0f;
            pitchMin = 1f;
            pitchMax = 1f;
        }
    }
}
