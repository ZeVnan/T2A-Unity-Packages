using System.Collections.Generic;

namespace T2A.Audio
{
    public enum AudioEventType
    {
        Play,
        Steal,
        Reject,
        Stop,
        Virtualize,
        Realize
    }

    // Why a play was dropped.
    public enum RejectReason
    {
        None,
        NoTracks,
        MinGap,
        OutOfRange,
        LayerPaused,
        DefinitionCap,
        LayerCap,
        Budget
    }

    public readonly struct AudioEvent
    {
        public readonly float Time;
        public readonly AudioEventType Type;
        public readonly SoundDefinition Definition;
        public readonly RejectReason Reason;
        // For a Steal: the definition whose voice was taken.
        public readonly SoundDefinition Victim;

        public AudioEvent(float time, AudioEventType type, SoundDefinition definition, RejectReason reason, SoundDefinition victim)
        {
            Time = time;
            Type = type;
            Definition = definition;
            Reason = reason;
            Victim = victim;
        }
    }

    // The latest audio events, newest last, for the monitor window and custom tools. Fixed size, no allocation per event.
    public sealed class AudioEventLog
    {
        private readonly AudioEvent[] buffer;
        private int start;

        public AudioEventLog(int capacity)
        {
            buffer = new AudioEvent[capacity];
        }

        public int Count { get; private set; }
        // Total events ever added, so a reader can tell new entries arrived.
        public int Version { get; private set; }

        public AudioEvent this[int index] => buffer[(start + index) % buffer.Length];

        public void Add(in AudioEvent audioEvent)
        {
            if (Count < buffer.Length)
            {
                buffer[(start + Count) % buffer.Length] = audioEvent;
                Count++;
            }
            else
            {
                buffer[start] = audioEvent;
                start = (start + 1) % buffer.Length;
            }

            Version++;
        }

        public void Clear()
        {
            start = 0;
            Count = 0;
            Version++;
        }

        public void CopyTo(List<AudioEvent> results)
        {
            results.Clear();
            for (int i = 0; i < Count; i++)
            {
                results.Add(this[i]);
            }
        }
    }
}
