using System;
using UnityEngine;
using UnityEngine.Audio;

namespace T2A.Audio
{
    // The project's audio setup: its layers, the Master channel, the voice budget and every tunable the
    // package uses. Field values are only defaults; each project sets its own. Referenced by the AudioOutputView.
    [CreateAssetMenu(fileName = "AudioMixSettings", menuName = "T2A/Audio/Audio Mix Settings")]
    public class AudioMixSettings : ScriptableObject
    {
        // Kept for reference and the setup check; routing comes from each layer's group.
        [SerializeField]
        private AudioMixer mixer;
        // Every layer of the project, in display order (overlay, monitor). A layer missing here still plays.
        [SerializeField]
        private AudioLayer[] layers = Array.Empty<AudioLayer>();
        [SerializeField]
        private AudioChannel masterChannel;
        // Sounds playing at once, loops included; also the size of the pre-created source pool.
        [SerializeField, Min(1)]
        private int voiceBudget = 48;
        // How often registered loops are re-ranked to decide which hold a voice.
        [SerializeField, Range(0.05f, 2f)]
        private float loopAllocationInterval = 0.25f;
        [SerializeField, Range(0f, 5f)]
        private float dopplerLevel;
        // A stolen voice fades out over this instead of cutting with a click; 0 cuts.
        [SerializeField, Range(0f, 0.5f)]
        private float stealFadeOut = 0.03f;
        // Extra sources beyond the budget that let stolen voices finish their fade; when all are busy, a steal cuts.
        [SerializeField, Range(0, 32)]
        private int stealFadeVoices = 8;

        [Header("AudioSource priority per SoundPriority (0 = highest, 256 = lowest)")]
        [SerializeField, Range(0, 256)]
        private int sourcePriorityCritical;
        [SerializeField, Range(0, 256)]
        private int sourcePriorityHigh = 64;
        [SerializeField, Range(0, 256)]
        private int sourcePriorityNormal = 128;
        [SerializeField, Range(0, 256)]
        private int sourcePriorityLow = 192;

        [Header("Player settings")]
        [SerializeField]
        private string muteInBackgroundKey = "audio.muteInBackground";
        [SerializeField]
        private bool muteInBackgroundDefault = true;
        // Slider value 0-1 is raised to this power before use, so the slider feels even to the ear; 1 = linear.
        [SerializeField, Range(1f, 4f)]
        private float volumeCurveExponent = 2f;

        [Header("Debug")]
        // Latest events kept for the monitor window.
        [SerializeField, Min(16)]
        private int eventLogCapacity = 256;

        [Header("Editor")]
        // Sound definitions are expected to start with this; empty = no check.
        [SerializeField]
        private string definitionNamePrefix = "SD_";
        // Project Settings > Audio values the setup check expects; 0 skips that check.
        [SerializeField, Min(0)]
        private int recommendedRealVoices = 64;
        [SerializeField, Min(0)]
        private int recommendedVirtualVoices = 512;
        // 1024 = DSP Buffer Size "Best performance".
        [SerializeField, Min(0)]
        private int recommendedDspBufferSize = 1024;

        public AudioMixer Mixer => mixer;
        public AudioLayer[] Layers => layers;
        public AudioChannel MasterChannel => masterChannel;
        public int VoiceBudget => voiceBudget;
        public float LoopAllocationInterval => loopAllocationInterval;
        public float DopplerLevel => dopplerLevel;
        public float StealFadeOut => stealFadeOut;
        public int StealFadeVoices => stealFadeVoices;
        public float VolumeCurveExponent => volumeCurveExponent;
        public string MuteInBackgroundKey => muteInBackgroundKey;
        public bool MuteInBackgroundDefault => muteInBackgroundDefault;
        public int EventLogCapacity => eventLogCapacity;
        public string DefinitionNamePrefix => definitionNamePrefix;
        public int RecommendedRealVoices => recommendedRealVoices;
        public int RecommendedVirtualVoices => recommendedVirtualVoices;
        public int RecommendedDspBufferSize => recommendedDspBufferSize;

        public int SourcePriorityOf(SoundPriority priority)
        {
            switch (priority)
            {
                case SoundPriority.Critical: return sourcePriorityCritical;
                case SoundPriority.High: return sourcePriorityHigh;
                case SoundPriority.Normal: return sourcePriorityNormal;
                default: return sourcePriorityLow;
            }
        }

        internal void ConfigureForTests(AudioLayer[] testLayers, AudioChannel testMaster, int testBudget)
        {
            layers = testLayers;
            masterChannel = testMaster;
            voiceBudget = testBudget;
        }
    }
}
