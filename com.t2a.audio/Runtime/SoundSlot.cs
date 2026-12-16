namespace T2A.Audio
{
    // A place that plays one 2D event at a time, such as the music or one ambience bed. Setting another
    // event stops the current one with its fade-out and starts the new one with its fade-in, which gives the
    // crossfade; setting the same event again changes nothing, and an event with no tracks yet is tried once,
    // not on every call. Derive to add rules (stingers, cooldowns).
    public class SoundSlot
    {
        private SoundHandle handle;
        private float volume = 1f;

        public SoundSlot(string name)
        {
            Name = name;
        }

        public string Name { get; }
        public SoundDefinition Current { get; private set; }
        public bool IsPlaying => handle.IsPlaying;

        // A negative fade uses the current event's own fade-out. Null stops the slot.
        public virtual void Set(SoundDefinition definition, float fadeOutSeconds = -1f)
        {
            if (definition == Current && (definition == null || handle.IsPlaying || !definition.HasTracks))
            {
                return;
            }

            handle.Stop(fadeOutSeconds);
            Current = definition;
            handle = definition != null ? SoundPlayer.PlayOwned(definition, null, null, Name) : default;
            handle.SetVolume(volume);
        }

        public virtual void Stop(float fadeOutSeconds = -1f)
        {
            Set(null, fadeOutSeconds);
        }

        // Kept for the events set later too.
        public void SetVolume(float slotVolume, float fadeSeconds = 0f)
        {
            volume = slotVolume;
            handle.SetVolume(slotVolume, fadeSeconds);
        }
    }
}
