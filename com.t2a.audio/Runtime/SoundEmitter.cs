using UnityEngine;

namespace T2A.Audio
{
    // Plays an event while this object is enabled and stops it when the object is disabled or destroyed,
    // so a prefab's loop never outlives it. Derive to change when it plays.
    public class SoundEmitter : MonoBehaviour
    {
        [SerializeField]
        private SoundDefinition definition;
        // Off = 2D, heard the same everywhere.
        [SerializeField]
        private bool spatial = true;
        [SerializeField]
        private bool playOnEnable = true;

        private SoundHandle handle;

        public SoundDefinition Definition
        {
            get => definition;
            set => definition = value;
        }

        public bool IsPlaying => handle.IsPlaying;

        protected virtual void OnEnable()
        {
            if (playOnEnable)
            {
                Play();
            }
        }

        protected virtual void OnDisable()
        {
            Stop();
        }

        public virtual void Play()
        {
            // A loop restarts; a one-shot is left to finish under the new one.
            if (definition != null && definition.IsLoop)
            {
                handle.Stop(0f);
            }

            handle = SoundPlayer.PlayOwned(definition, spatial ? transform : null, this);
        }

        // A negative fade uses the event's own fade-out.
        public virtual void Stop(float fadeSeconds = -1f)
        {
            handle.Stop(fadeSeconds);
            handle = default;
        }

        public void SetVolume(float volume, float fadeSeconds = 0f)
        {
            handle.SetVolume(volume, fadeSeconds);
        }
    }
}
