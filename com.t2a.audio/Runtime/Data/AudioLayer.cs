using System;
using UnityEngine;
using UnityEngine.Audio;

namespace T2A.Audio
{
    // A category of sound events: its mixer group, its volume channel, its share of the voice budget, the
    // layers it ducks while it plays, and the defaults a new event on it starts with. Stopped, paused and
    // turned down as a unit.
    [CreateAssetMenu(fileName = "AL_", menuName = "T2A/Audio/Audio Layer")]
    public class AudioLayer : ScriptableObject
    {
        [SerializeField]
        private AudioMixerGroup mixerGroup;
        [SerializeField]
        private AudioChannel channel;
        // Voices this layer may hold at once, so one busy layer can't starve the others; 0 = no cap.
        [SerializeField, Min(0)]
        private int maxVoices;

        [Header("Ducking")]
        // Layers turned down while a sound of this layer plays.
        [SerializeField]
        private AudioLayer[] ducks = Array.Empty<AudioLayer>();
        // 0.5 ≈ −6 dB.
        [SerializeField, Range(0f, 1f)]
        private float duckVolume = 0.5f;
        [SerializeField, Min(0f)]
        private float duckAttack = 0.1f;
        [SerializeField, Min(0f)]
        private float duckRelease = 0.6f;

        [Header("Defaults for new events")]
        [SerializeField]
        private SoundPriority defaultPriority = SoundPriority.Normal;
        [SerializeField]
        private SoundLifetime defaultLifetime = SoundLifetime.Scene;

        public AudioMixerGroup MixerGroup => mixerGroup;
        public AudioChannel Channel => channel;
        public int MaxVoices => maxVoices;
        public AudioLayer[] Ducks => ducks;
        public bool DucksAny => ducks.Length > 0;
        public float DuckVolume => duckVolume;
        public float DuckAttack => duckAttack;
        public float DuckRelease => duckRelease;
        public SoundPriority DefaultPriority => defaultPriority;
        public SoundLifetime DefaultLifetime => defaultLifetime;

        internal void ConfigureForTests(AudioChannel testChannel, int testMaxVoices, AudioLayer[] testDucks)
        {
            channel = testChannel;
            maxVoices = testMaxVoices;
            ducks = testDucks ?? Array.Empty<AudioLayer>();
        }
    }
}
