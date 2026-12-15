using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace T2A.Audio
{
    // Owns the source pool and every playing instance. One-shots get a voice when they start or are dropped;
    // loops stay registered and are given voices by a periodic pass (nearest first). Survives scene loads; a
    // second copy (a scene loaded later) destroys itself. Code plays through SoundPlayer; a project may
    // derive this component to add its own wiring and react to sounds starting and ending.
    public class AudioOutputView : MonoBehaviour
    {
        private sealed class LayerState
        {
            public readonly FadingValue Volume = new FadingValue(1f);
            public readonly FadingValue Duck = new FadingValue(1f);
            public float DuckTarget = 1f;
            public float DuckRelease;
            public bool Paused;
            public bool DebugMuted;
        }

        private struct FadingVoice
        {
            public AudioSource Source;
            public float StartVolume;
            public float Remaining;
        }

        public static AudioOutputView Current { get; private set; }

        [SerializeField]
        private AudioMixSettings audioMixSettings;
        [SerializeField]
        private bool drawGizmos = true;

        private readonly Stack<AudioSource> freeSources = new Stack<AudioSource>();
        private readonly Stack<SoundInstance> instancePool = new Stack<SoundInstance>();
        private readonly List<SoundInstance> instances = new List<SoundInstance>();
        private readonly List<SoundInstance> realInstances = new List<SoundInstance>();
        private readonly List<FadingVoice> fadingVoices = new List<FadingVoice>();
        private readonly List<VoiceInfo> activeInfos = new List<VoiceInfo>();
        private readonly List<SoundInstance> loopCandidates = new List<SoundInstance>();
        private readonly List<SoundInstance> loopsWanting = new List<SoundInstance>();
        private readonly Dictionary<SoundDefinition, int> loopCounts = new Dictionary<SoundDefinition, int>();
        private readonly Dictionary<SoundDefinition, float> lastPlayTimes = new Dictionary<SoundDefinition, float>();
        private readonly Dictionary<SoundDefinition, int> lastTrackIndices = new Dictionary<SoundDefinition, int>();
        private readonly Dictionary<SoundDefinition, FadingValue> eventVolumes = new Dictionary<SoundDefinition, FadingValue>();
        private readonly Dictionary<AudioLayer, LayerState> layerStates = new Dictionary<AudioLayer, LayerState>();
        private readonly Dictionary<AudioLayer, float> duckTargets = new Dictionary<AudioLayer, float>();
        private readonly Dictionary<AudioLayer, AudioLayer> duckSources = new Dictionary<AudioLayer, AudioLayer>();
        private readonly LayerState noLayerState = new LayerState();

        private AudioEventLog eventLog;
        private Func<SoundDefinition, AudioResource> pickTrack;
        private Comparison<SoundInstance> compareLoopRank;
        private float masterVolume = 1f;
        private float loopAllocationTimer;
        private AudioListener listener;
        private bool inBackground;
        private AudioLayer soloLayer;

        private float statsWindowStart;
        private int stealsInWindow;
        private int rejectsInWindow;

        #region Lifecycle

        // Without Domain Reload, Current would still point at the previous session's destroyed root.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Current = null;
        }

        protected virtual void Awake()
        {
            if (Current != null && Current != this)
            {
                Destroy(gameObject);
                return;
            }

            if (audioMixSettings == null)
            {
                Debug.LogError("[T2A Audio] AudioOutputView has no AudioMixSettings; audio is disabled.", this);
                enabled = false;
                return;
            }

            Current = this;
            DontDestroyOnLoad(gameObject);
            pickTrack = PickTrack;
            compareLoopRank = CompareLoopRank;
            eventLog = new AudioEventLog(audioMixSettings.EventLogCapacity);
            AudioVolumeState.Configure(audioMixSettings);
            CreatePool();

            Application.focusChanged += OnFocusChanged;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
        }

        protected virtual void OnDestroy()
        {
            if (Current != this)
            {
                return;
            }

            Application.focusChanged -= OnFocusChanged;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            Current = null;
        }

        protected virtual void Update()
        {
            float deltaTime = Time.unscaledDeltaTime;
            TickVolumes(deltaTime);

            for (int i = instances.Count - 1; i >= 0; i--)
            {
                SoundInstance instance = instances[i];
                if (!instance.Tick(deltaTime, MixFor(instance.Definition), pickTrack))
                {
                    ReleaseAt(i);
                }
            }

            TickFadingVoices(deltaTime);
            loopAllocationTimer -= deltaTime;
            if (loopAllocationTimer <= 0f)
            {
                loopAllocationTimer = audioMixSettings.LoopAllocationInterval;
                AllocateLoops();
            }

            if (Time.unscaledTime - statsWindowStart >= 1f)
            {
                StealsPerSecond = stealsInWindow;
                RejectsPerSecond = rejectsInWindow;
                stealsInWindow = 0;
                rejectsInWindow = 0;
                statsWindowStart = Time.unscaledTime;
            }
        }

        private void OnFocusChanged(bool hasFocus)
        {
            inBackground = !hasFocus;
        }

        private void OnActiveSceneChanged(Scene previous, Scene next)
        {
            StopSceneScoped();
        }

        internal void StopSceneScoped()
        {
            foreach (SoundInstance instance in instances)
            {
                if (instance.Definition.Lifetime == SoundLifetime.Scene)
                {
                    instance.Stop(0f);
                }
            }
        }

        private void CreatePool()
        {
            int poolSize = audioMixSettings.VoiceBudget + audioMixSettings.StealFadeVoices;
            for (int i = 0; i < poolSize; i++)
            {
                var voiceObject = new GameObject($"Voice_{i:00}");
                voiceObject.transform.SetParent(transform, false);
                var source = voiceObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.dopplerLevel = audioMixSettings.DopplerLevel;
                freeSources.Push(source);
            }
        }

        // Hooks for a derived component (metrics, project-specific reactions).
        protected virtual void OnSoundStarted(SoundInstance instance)
        {
        }

        protected virtual void OnSoundEnded(SoundInstance instance)
        {
        }

        #endregion

        #region Play

        // spatial false = 2D; pan only applies to 2D.
        internal SoundHandle Play(SoundDefinition definition, Vector3 position, Transform follow, bool spatial, float pan,
            UnityEngine.Object ownerObject, string ownerLabel, string callerPath, int callerLine)
        {
            if (definition == null)
            {
                return default;
            }

            if (!definition.HasTracks)
            {
                return Reject(definition, RejectReason.NoTracks);
            }

            float now = Time.unscaledTime;
            if (lastPlayTimes.TryGetValue(definition, out float lastTime) && now - lastTime < definition.MinGap)
            {
                return Reject(definition, RejectReason.MinGap);
            }

            SoundInstance instance;
            LayerState layerState = GetLayerState(definition.Layer);
            if (definition.IsLoop)
            {
                instance = TakeInstance();
                instance.Begin(definition, position, follow, spatial, pan, now, ownerObject, ownerLabel, callerPath, callerLine);
                instance.SetPaused(layerState.Paused);
                instances.Add(instance);
                lastPlayTimes[definition] = now;
                Log(AudioEventType.Play, definition);
                OnSoundStarted(instance);
                AllocateLoops();
                return new SoundHandle(instance);
            }

            if (layerState.Paused)
            {
                return Reject(definition, RejectReason.LayerPaused);
            }

            Vector3 listenerPosition = ListenerPosition;
            float distance = spatial ? Vector3.Distance(position, listenerPosition) : 0f;
            if (distance > definition.MaxDistance)
            {
                return Reject(definition, RejectReason.OutOfRange);
            }

            var request = new VoiceRequest(definition, definition.Layer, definition.Priority, distance,
                definition.MaxInstances, MaxVoicesOf(definition.Layer));
            if (!ClaimVoice(request, definition, listenerPosition))
            {
                return default;
            }

            AudioResource track = PickTrack(definition);
            if (track == null)
            {
                return Reject(definition, RejectReason.NoTracks);
            }

            instance = TakeInstance();
            instance.Begin(definition, position, follow, spatial, pan, now, ownerObject, ownerLabel, callerPath, callerLine);
            instance.AttachSource(freeSources.Pop(), GroupOf(definition.Layer), track, MixFor(definition),
                audioMixSettings.SourcePriorityOf(definition.Priority));
            instances.Add(instance);
            lastPlayTimes[definition] = now;
            Log(AudioEventType.Play, definition);
            OnSoundStarted(instance);
            return new SoundHandle(instance);
        }

        // Makes sure a free source exists for the request, stealing a weaker one-shot if needed.
        private bool ClaimVoice(in VoiceRequest request, SoundDefinition definition, Vector3 listenerPosition)
        {
            realInstances.Clear();
            activeInfos.Clear();
            foreach (SoundInstance active in instances)
            {
                if (!active.IsVirtual)
                {
                    realInstances.Add(active);
                    activeInfos.Add(active.ToInfo(listenerPosition));
                }
            }

            VoiceDecision decision = VoiceLimitRule.Decide(request, activeInfos, audioMixSettings.VoiceBudget,
                out int stealIndex, out VoiceLimit limit);
            if (decision == VoiceDecision.Reject)
            {
                Reject(definition, ToReason(limit));
                return false;
            }

            if (decision == VoiceDecision.Steal)
            {
                stealsInWindow++;
                SoundInstance victim = realInstances[stealIndex];
                eventLog.Add(new AudioEvent(Time.unscaledTime, AudioEventType.Steal, definition, ToReason(limit), victim.Definition));
                Steal(victim);
            }

            return freeSources.Count > 0;
        }

        // The victim's handle ends now; its source keeps sounding through a short fade if a spare source is left
        // for the new sound, otherwise it cuts.
        private void Steal(SoundInstance victim)
        {
            float fade = audioMixSettings.StealFadeOut;
            if (fade > 0f && freeSources.Count > 0 && victim.Source != null)
            {
                AudioSource source = victim.HandOffSource();
                fadingVoices.Add(new FadingVoice { Source = source, StartVolume = source.volume, Remaining = fade });
            }

            ReleaseInstance(victim);
        }

        private void TickFadingVoices(float deltaTime)
        {
            float fade = audioMixSettings.StealFadeOut;
            for (int i = fadingVoices.Count - 1; i >= 0; i--)
            {
                FadingVoice voice = fadingVoices[i];
                voice.Remaining -= deltaTime;
                if (voice.Remaining <= 0f || fade <= 0f)
                {
                    voice.Source.Stop();
                    voice.Source.resource = null;
                    freeSources.Push(voice.Source);
                    fadingVoices.RemoveAt(i);
                    continue;
                }

                voice.Source.volume = voice.StartVolume * voice.Remaining / fade;
                fadingVoices[i] = voice;
            }
        }

        private SoundHandle Reject(SoundDefinition definition, RejectReason reason)
        {
            rejectsInWindow++;
            eventLog.Add(new AudioEvent(Time.unscaledTime, AudioEventType.Reject, definition, reason, null));
            return default;
        }

        private AudioResource PickTrack(SoundDefinition definition)
        {
            int last = lastTrackIndices.TryGetValue(definition, out int index) ? index : -1;
            int next = TrackOrderRule.Next(definition.TrackOrder, definition.TrackCount, last, UnityEngine.Random.value);
            lastTrackIndices[definition] = next;
            return definition.GetTrack(next);
        }

        private static RejectReason ToReason(VoiceLimit limit)
        {
            switch (limit)
            {
                case VoiceLimit.Definition: return RejectReason.DefinitionCap;
                case VoiceLimit.Layer: return RejectReason.LayerCap;
                case VoiceLimit.Budget: return RejectReason.Budget;
                default: return RejectReason.None;
            }
        }

        #endregion

        #region Loop allocation

        // Per event, the nearest MaxInstances audible loops get voices (higher priority first); the rest
        // give theirs back and wait silently. Loops on a paused layer are left as they are.
        private void AllocateLoops()
        {
            Vector3 listenerPosition = ListenerPosition;
            loopCandidates.Clear();
            foreach (SoundInstance instance in instances)
            {
                if (instance.Definition.IsLoop && !instance.Stopping && !GetLayerState(instance.Definition.Layer).Paused)
                {
                    instance.ListenerDistance = instance.DistanceTo(listenerPosition);
                    loopCandidates.Add(instance);
                }
            }

            loopCandidates.Sort(compareLoopRank);
            loopCounts.Clear();
            loopsWanting.Clear();
            foreach (SoundInstance loop in loopCandidates)
            {
                SoundDefinition definition = loop.Definition;
                loopCounts.TryGetValue(definition, out int count);
                bool audible = !loop.Spatial || loop.ListenerDistance <= definition.MaxDistance;
                bool wanted = audible && count < definition.MaxInstances;
                if (wanted)
                {
                    loopCounts[definition] = count + 1;
                    if (loop.IsVirtual)
                    {
                        loopsWanting.Add(loop);
                    }
                }
                else if (!loop.IsVirtual)
                {
                    freeSources.Push(loop.DetachSource());
                    Log(AudioEventType.Virtualize, definition);
                }
            }

            foreach (SoundInstance loop in loopsWanting)
            {
                SoundDefinition definition = loop.Definition;
                var request = new VoiceRequest(definition, definition.Layer, definition.Priority, loop.ListenerDistance,
                    int.MaxValue, MaxVoicesOf(definition.Layer));
                AudioResource track = ClaimVoice(request, definition, listenerPosition) ? PickTrack(definition) : null;
                if (track != null)
                {
                    loop.AttachSource(freeSources.Pop(), GroupOf(definition.Layer), track, MixFor(definition),
                audioMixSettings.SourcePriorityOf(definition.Priority));
                    Log(AudioEventType.Realize, definition);
                }
            }
        }

        private static int CompareLoopRank(SoundInstance a, SoundInstance b)
        {
            int byPriority = b.Definition.Priority.CompareTo(a.Definition.Priority);
            return byPriority != 0 ? byPriority : a.ListenerDistance.CompareTo(b.ListenerDistance);
        }

        #endregion

        #region Stop, pause and query

        internal void Stop(SoundDefinition definition, float fadeSeconds)
        {
            foreach (SoundInstance instance in instances)
            {
                if (instance.Definition == definition)
                {
                    instance.Stop(fadeSeconds);
                }
            }
        }

        internal void StopLayer(AudioLayer layer, float fadeSeconds)
        {
            foreach (SoundInstance instance in instances)
            {
                if (instance.Definition.Layer == layer)
                {
                    instance.Stop(fadeSeconds);
                }
            }
        }

        internal void StopAll(float fadeSeconds)
        {
            foreach (SoundInstance instance in instances)
            {
                instance.Stop(fadeSeconds);
            }
        }

        // A paused layer drops new one-shots; its loops hold their place and resume where they were.
        internal void SetLayerPaused(AudioLayer layer, bool paused)
        {
            GetLayerState(layer).Paused = paused;
            foreach (SoundInstance instance in instances)
            {
                if (instance.Definition.Layer == layer)
                {
                    instance.SetPaused(paused);
                }
            }

            if (!paused)
            {
                loopAllocationTimer = 0f;
            }
        }

        public bool IsLayerPaused(AudioLayer layer)
        {
            return GetLayerState(layer).Paused;
        }

        internal bool IsPlaying(SoundDefinition definition)
        {
            foreach (SoundInstance instance in instances)
            {
                if (instance.Definition == definition && instance.IsPlaying)
                {
                    return true;
                }
            }

            return false;
        }

        internal void GetActiveLoops(List<SoundDefinition> results)
        {
            foreach (SoundInstance instance in instances)
            {
                if (instance.Definition.IsLoop && instance.IsPlaying)
                {
                    results.Add(instance.Definition);
                }
            }
        }

        #endregion

        #region Volume

        internal void SetEventVolume(SoundDefinition definition, float volume, float fadeSeconds)
        {
            if (definition == null)
            {
                return;
            }

            if (!eventVolumes.TryGetValue(definition, out FadingValue eventVolume))
            {
                eventVolume = new FadingValue(1f);
                eventVolumes.Add(definition, eventVolume);
            }

            eventVolume.Set(Mathf.Clamp01(volume), fadeSeconds);
        }

        public float GetEventVolume(SoundDefinition definition)
        {
            return definition != null && eventVolumes.TryGetValue(definition, out FadingValue eventVolume) ? eventVolume.Target : 1f;
        }

        internal void SetLayerVolume(AudioLayer layer, float volume, float fadeSeconds)
        {
            GetLayerState(layer).Volume.Set(Mathf.Clamp01(volume), fadeSeconds);
        }

        public float GetLayerVolume(AudioLayer layer)
        {
            return GetLayerState(layer).Volume.Target;
        }

        // Current duck factor applied to a layer (1 = not ducked).
        public float GetLayerDuck(AudioLayer layer)
        {
            return GetLayerState(layer).Duck.Current;
        }

        private void TickVolumes(float deltaTime)
        {
            noLayerState.Volume.Tick(deltaTime);
            foreach (LayerState state in layerStates.Values)
            {
                state.Volume.Tick(deltaTime);
            }

            foreach (FadingValue eventVolume in eventVolumes.Values)
            {
                eventVolume.Tick(deltaTime);
            }

            TickDucking(deltaTime);
            masterVolume = inBackground && AudioVolumeState.MuteInBackground
                ? 0f
                : AudioVolumeState.GetEffective(audioMixSettings.MasterChannel);
        }

        // While a sound of a ducking layer plays, every layer it ducks moves to the lowest requested duck volume.
        private void TickDucking(float deltaTime)
        {
            duckTargets.Clear();
            duckSources.Clear();
            foreach (SoundInstance instance in instances)
            {
                AudioLayer ducker = instance.Definition.Layer;
                if (ducker == null || !ducker.DucksAny || !instance.IsPlaying || instance.IsVirtual || instance.Paused)
                {
                    continue;
                }

                foreach (AudioLayer ducked in ducker.Ducks)
                {
                    if (ducked == null)
                    {
                        continue;
                    }

                    if (!duckTargets.TryGetValue(ducked, out float current) || ducker.DuckVolume < current)
                    {
                        duckTargets[ducked] = ducker.DuckVolume;
                        duckSources[ducked] = ducker;
                    }
                }
            }

            foreach (KeyValuePair<AudioLayer, float> pair in duckTargets)
            {
                GetLayerState(pair.Key);
            }

            foreach (KeyValuePair<AudioLayer, LayerState> pair in layerStates)
            {
                LayerState state = pair.Value;
                float target = duckTargets.TryGetValue(pair.Key, out float duckVolume) ? duckVolume : 1f;
                if (!Mathf.Approximately(target, state.DuckTarget))
                {
                    if (target < state.DuckTarget)
                    {
                        AudioLayer ducker = duckSources[pair.Key];
                        state.DuckRelease = ducker.DuckRelease;
                        state.Duck.Set(target, ducker.DuckAttack);
                    }
                    else
                    {
                        state.Duck.Set(target, state.DuckRelease);
                    }

                    state.DuckTarget = target;
                }

                state.Duck.Tick(deltaTime);
            }
        }

        // Event × layer × duck × debug mute/solo × the player's channel setting × Master.
        private float MixFor(SoundDefinition definition)
        {
            AudioLayer layer = definition.Layer;
            LayerState state = GetLayerState(layer);
            if (state.DebugMuted || (soloLayer != null && layer != soloLayer))
            {
                return 0f;
            }

            float eventVolume = eventVolumes.TryGetValue(definition, out FadingValue value) ? value.Current : 1f;
            return eventVolume
                * state.Volume.Current
                * state.Duck.Current
                * AudioVolumeState.GetEffective(layer != null ? layer.Channel : null)
                * masterVolume;
        }

        #endregion

        #region Debug controls

        // Silences a layer for listening tests; separate from the player's settings and from SetLayerVolume.
        public void SetDebugMuted(AudioLayer layer, bool muted)
        {
            GetLayerState(layer).DebugMuted = muted;
        }

        public bool IsDebugMuted(AudioLayer layer)
        {
            return GetLayerState(layer).DebugMuted;
        }

        // Only this layer is heard; null hears every layer again.
        public void SetSoloLayer(AudioLayer layer)
        {
            soloLayer = layer;
        }

        public AudioLayer SoloLayer => soloLayer;

        public void ClearDebugMutes()
        {
            soloLayer = null;
            noLayerState.DebugMuted = false;
            foreach (LayerState state in layerStates.Values)
            {
                state.DebugMuted = false;
            }
        }

        #endregion

        #region Pools and layer state

        private LayerState GetLayerState(AudioLayer layer)
        {
            if (layer == null)
            {
                return noLayerState;
            }

            if (!layerStates.TryGetValue(layer, out LayerState state))
            {
                state = new LayerState();
                layerStates.Add(layer, state);
            }

            return state;
        }

        private static AudioMixerGroup GroupOf(AudioLayer layer) => layer != null ? layer.MixerGroup : null;

        private static int MaxVoicesOf(AudioLayer layer) => layer != null ? layer.MaxVoices : 0;

        private SoundInstance TakeInstance()
        {
            return instancePool.Count > 0 ? instancePool.Pop() : new SoundInstance();
        }

        private void ReleaseAt(int index)
        {
            SoundInstance instance = instances[index];
            instances.RemoveAt(index);
            Recycle(instance);
        }

        private void ReleaseInstance(SoundInstance instance)
        {
            instances.Remove(instance);
            Recycle(instance);
        }

        private void Recycle(SoundInstance instance)
        {
            OnSoundEnded(instance);
            if (instance.Stopping)
            {
                Log(AudioEventType.Stop, instance.Definition);
            }

            AudioSource source = instance.DetachSource();
            if (source != null)
            {
                freeSources.Push(source);
            }

            instance.Release();
            instancePool.Push(instance);
        }

        private void Log(AudioEventType type, SoundDefinition definition)
        {
            eventLog.Add(new AudioEvent(Time.unscaledTime, type, definition, RejectReason.None, null));
        }

        #endregion

        #region Listener and monitoring data

        // The scene's listener changes with each scene load, so it is looked up again once lost.
        public Vector3 ListenerPosition
        {
            get
            {
                if (listener == null || !listener.isActiveAndEnabled)
                {
                    listener = FindAnyObjectByType<AudioListener>();
                }

                return listener != null ? listener.transform.position : transform.position;
            }
        }

        public AudioMixSettings Settings => audioMixSettings;
        public IReadOnlyList<SoundInstance> Instances => instances;
        public AudioEventLog EventLog => eventLog;
        // Sounds holding a voice; at most the voice budget.
        public int RealVoiceCount
        {
            get
            {
                int count = 0;
                foreach (SoundInstance instance in instances)
                {
                    if (!instance.IsVirtual)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        // Stolen voices still fading out, on top of the budget.
        public int FadingVoiceCount => fadingVoices.Count;
        public int StealsPerSecond { get; private set; }
        public int RejectsPerSecond { get; private set; }

        internal void ConfigureForTests(AudioMixSettings settings)
        {
            audioMixSettings = settings;
        }

        #endregion

        #region Gizmos

        // Scene view: each 3D sound's min/max distance; green = holds a voice, grey = waiting.
        private void OnDrawGizmos()
        {
            if (!drawGizmos || !Application.isPlaying)
            {
                return;
            }

            foreach (SoundInstance instance in instances)
            {
                if (!instance.Spatial)
                {
                    continue;
                }

                Gizmos.color = instance.IsVirtual ? new Color(0.6f, 0.6f, 0.6f, 0.5f) : new Color(0.2f, 1f, 0.3f, 0.8f);
                Gizmos.DrawWireSphere(instance.Position, instance.Definition.MinDistance);
                Gizmos.color *= new Color(1f, 1f, 1f, 0.3f);
                Gizmos.DrawWireSphere(instance.Position, instance.Definition.MaxDistance);
            }
        }

        #endregion
    }
}
