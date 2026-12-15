using UnityEngine;

namespace T2A.Audio
{
    // A player-facing volume slider and mute toggle (Master, Music, SFX...), saved per machine under its key.
    [CreateAssetMenu(fileName = "ACH_", menuName = "T2A/Audio/Audio Channel")]
    public class AudioChannel : ScriptableObject
    {
        [SerializeField]
        private string prefsKey = "audio.channel";
        [SerializeField, Range(0f, 1f)]
        private float defaultVolume = 0.8f;

        public string PrefsKey => prefsKey;
        public float DefaultVolume => defaultVolume;

        internal void ConfigureForTests(string testKey, float testDefaultVolume)
        {
            prefsKey = testKey;
            defaultVolume = testDefaultVolume;
        }
    }
}
