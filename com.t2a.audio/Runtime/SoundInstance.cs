using System;
using UnityEngine;
using UnityEngine.Audio;

namespace T2A.Audio
{
    // One play of an event, from its start until it ends or is stopped. A one-shot always holds a pooled
    // source; a loop may lose its source while out of range (virtual) and get one back later.
    // Read-only outside the package: tools inspect it, AudioOutputView drives it.
    public sealed class SoundInstance
    {
        private readonly FadingValue handleVolume = new FadingValue(1f);
        private readonly FadingValue envelope = new FadingValue(1f);

        private Transform follow;
        private bool hasFollow;
        private bool hasOwner;
        private float baseVolume;
        // Every volume factor outside this instance, as of the last tick.
        private float mix = 1f;
        private int startFrame;
        // Seconds left of the silence between two playlist tracks; negative while a track plays.
        private float gapRemaining = -1f;

        public SoundDefinition Definition { get; private set; }
        public AudioSource Source { get; private set; }
        public Vector3 Position { get; private set; }
        public bool Spatial { get; private set; }
        public float Pan { get; private set; }
        public float StartTime { get; private set; }
        public bool InUse { get; private set; }
        public bool Stopping { get; private set; }
        public bool Paused { get; private set; }
        // Bumped on every release so a handle to an earlier play goes stale.
        public int Generation { get; private set; }

        // Who started it, shown by the debug tools: an object, a label (a slot's name), or the caller's file and line.
        public UnityEngine.Object OwnerObject { get; private set; }
        public string OwnerLabel { get; private set; }
        public string CallerPath { get; private set; }
        public int CallerLine { get; private set; }

        // Set by the loop allocation pass before ranking loops.
        public float ListenerDistance { get; internal set; }
        public float Volume => Source != null ? Source.volume : 0f;
        public AudioResource Track => Source != null ? Source.resource : null;

        public bool IsPlaying => InUse && !Stopping;
        public bool IsVirtual => Source == null;

        #region Lifecycle

        internal void Begin(SoundDefinition definition, Vector3 position, Transform followTarget, bool spatial, float pan, float now,
            UnityEngine.Object ownerObject, string ownerLabel, string callerPath, int callerLine)
        {
            Definition = definition;
            Position = position;
            follow = followTarget;
            hasFollow = followTarget != null;
            Spatial = spatial;
            Pan = pan;
            StartTime = now;
            InUse = true;
            Stopping = false;
            Paused = false;
            OwnerObject = ownerObject != null ? ownerObject : followTarget;
            hasOwner = OwnerObject != null;
            OwnerLabel = ownerLabel;
            CallerPath = callerPath;
            CallerLine = callerLine;
            handleVolume.Set(1f, 0f);
            envelope.Set(definition.FadeIn > 0f ? 0f : 1f, 0f);
            envelope.Set(1f, definition.FadeIn);
        }

        internal void AttachSource(AudioSource source, AudioMixerGroup group, AudioResource track, float currentMix, int sourcePriority)
        {
            mix = currentMix;
            Source = source;
            source.outputAudioMixerGroup = group;
            source.spatialBlend = Spatial ? 1f : 0f;
            source.panStereo = Spatial ? 0f : Pan;
            source.minDistance = Definition.MinDistance;
            source.maxDistance = Definition.MaxDistance;
            source.rolloffMode = Definition.Rolloff;
            source.priority = sourcePriority;
            source.loop = Definition.Playback == SoundPlayback.Loop;
            source.transform.position = Position;
            gapRemaining = -1f;
            StartTrack(track);

            // Several copies of one loop shouldn't play in phase.
            if (source.loop && track is AudioClip clip && clip.length > 0f)
            {
                source.time = UnityEngine.Random.Range(0f, clip.length);
            }
        }

        // Returns the source to the caller's pool; a loop stays registered and silent.
        internal AudioSource DetachSource()
        {
            AudioSource source = Source;
            if (source != null)
            {
                source.Stop();
                source.resource = null;
                Source = null;
            }

            return source;
        }

        // Gives the source away still playing, for the stolen-voice fade.
        internal AudioSource HandOffSource()
        {
            AudioSource source = Source;
            Source = null;
            return source;
        }

        internal void Release()
        {
            InUse = false;
            Stopping = false;
            Paused = false;
            Definition = null;
            follow = null;
            hasFollow = false;
            hasOwner = false;
            OwnerObject = null;
            OwnerLabel = null;
            Generation++;
        }

        #endregion

        #region Control

        internal void SetVolume(float volume, float fadeSeconds)
        {
            handleVolume.Set(Mathf.Clamp01(volume), fadeSeconds);
        }

        // A negative fade uses the event's own fade-out.
        internal void Stop(float fadeSeconds)
        {
            if (!InUse || Stopping)
            {
                return;
            }

            Stopping = true;
            float fade = fadeSeconds < 0f ? Definition.FadeOut : fadeSeconds;
            envelope.Set(0f, fade);
            if (fade <= 0f && Source != null)
            {
                Source.Stop();
            }
        }

        internal void SetPaused(bool paused)
        {
            Paused = paused;
            if (Source == null)
            {
                return;
            }

            if (paused)
            {
                Source.Pause();
            }
            else
            {
                Source.UnPause();
            }
        }

        #endregion

        #region Tick

        // Returns false once it is done and can be released.
        internal bool Tick(float deltaTime, float currentMix, Func<SoundDefinition, AudioResource> pickTrack)
        {
            mix = currentMix;
            if (hasFollow && follow != null)
            {
                Position = follow.position;
            }

            bool ownerLost = (hasOwner && OwnerObject == null) || (hasFollow && follow == null);
            if (ownerLost && Definition.IsLoop && !Stopping)
            {
                Debug.LogWarning($"[T2A Audio] Loop '{Definition.name}' stopped because its owner was destroyed without stopping it.");
                Stop(0f);
            }

            handleVolume.Tick(deltaTime);
            envelope.Tick(deltaTime);
            if (Stopping && envelope.Current <= 0f)
            {
                return false;
            }

            if (Source == null)
            {
                return Definition.IsLoop;
            }

            if (Spatial)
            {
                Source.transform.position = Position;
            }

            ApplyVolume();

            // A source can report not playing on its start frame while a random container schedules.
            if (Paused || Source.isPlaying || Time.frameCount == startFrame)
            {
                return true;
            }

            if (Stopping || !Definition.IsLoop)
            {
                return false;
            }

            if (Definition.Playback == SoundPlayback.Loop)
            {
                StartTrack(Source.resource);
                return true;
            }

            return TickPlaylistGap(deltaTime, pickTrack);
        }

        private bool TickPlaylistGap(float deltaTime, Func<SoundDefinition, AudioResource> pickTrack)
        {
            if (gapRemaining < 0f)
            {
                gapRemaining = Definition.NextPlaylistGap();
            }

            gapRemaining -= deltaTime;
            if (gapRemaining > 0f)
            {
                return true;
            }

            AudioResource track = pickTrack(Definition);
            if (track == null)
            {
                return false;
            }

            gapRemaining = -1f;
            StartTrack(track);
            return true;
        }

        private void StartTrack(AudioResource track)
        {
            baseVolume = Definition.NextVolume();
            Source.resource = track;
            Source.pitch = track is AudioClip ? Definition.NextPitch() : 1f;
            ApplyVolume();
            startFrame = Time.frameCount;
            Source.Play();
        }

        private void ApplyVolume()
        {
            Source.volume = baseVolume * handleVolume.Current * envelope.Current * mix;
        }

        #endregion

        public float DistanceTo(Vector3 listenerPosition)
        {
            return Spatial ? Vector3.Distance(Position, listenerPosition) : 0f;
        }

        internal VoiceInfo ToInfo(Vector3 listenerPosition)
        {
            return new VoiceInfo(Definition, Definition.Layer, Definition.Priority, DistanceTo(listenerPosition), StartTime, Definition.IsLoop);
        }
    }
}
