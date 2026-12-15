namespace T2A.Audio
{
    // One play of an event; turns invalid once it ends, is stopped or loses its voice to another sound.
    // A loop's handle stays valid while the loop waits silently out of range.
    public readonly struct SoundHandle
    {
        private readonly SoundInstance instance;
        private readonly int generation;

        internal SoundHandle(SoundInstance instance)
        {
            this.instance = instance;
            generation = instance.Generation;
        }

        public bool IsPlaying => instance != null && instance.Generation == generation && instance.IsPlaying;

        public SoundDefinition Definition => IsPlaying ? instance.Definition : null;

        // Runtime volume of this play only, 0-1, on top of the event's own volume.
        public void SetVolume(float volume, float fadeSeconds = 0f)
        {
            if (IsPlaying)
            {
                instance.SetVolume(volume, fadeSeconds);
            }
        }

        // A negative fade uses the event's own fade-out.
        public void Stop(float fadeSeconds = -1f)
        {
            if (IsPlaying)
            {
                instance.Stop(fadeSeconds);
            }
        }
    }
}
