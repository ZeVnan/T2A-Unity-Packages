using System.Collections.Generic;

namespace T2A.Audio
{
    public enum VoiceDecision
    {
        Play,
        Steal,
        Reject
    }

    // Which limit decided a Steal or Reject.
    public enum VoiceLimit
    {
        None,
        Definition,
        Layer,
        Budget
    }

    public readonly struct VoiceRequest
    {
        public readonly object Definition;
        public readonly object Layer;
        public readonly SoundPriority Priority;
        public readonly float Distance;
        // One-shots of this definition allowed at once; loops pass int.MaxValue (they are capped elsewhere).
        public readonly int MaxInstances;
        // 0 = no layer cap.
        public readonly int LayerCap;

        public VoiceRequest(object definition, object layer, SoundPriority priority, float distance, int maxInstances, int layerCap)
        {
            Definition = definition;
            Layer = layer;
            Priority = priority;
            Distance = distance;
            MaxInstances = maxInstances;
            LayerCap = layerCap;
        }
    }

    public readonly struct VoiceInfo
    {
        public readonly object Definition;
        public readonly object Layer;
        public readonly SoundPriority Priority;
        public readonly float Distance;
        public readonly float StartTime;
        // A registered loop or playlist: never stolen and never counted against a definition's one-shot cap.
        public readonly bool IsLoop;

        public VoiceInfo(object definition, object layer, SoundPriority priority, float distance, float startTime, bool isLoop)
        {
            Definition = definition;
            Layer = layer;
            Priority = priority;
            Distance = distance;
            StartTime = startTime;
            IsLoop = isLoop;
        }
    }

    // Whether a new sound gets a voice, takes one from a weaker sound, or is dropped.
    // Checked in order: the definition's cap, the layer's cap, then the whole budget.
    public static class VoiceLimitRule
    {
        public static VoiceDecision Decide(in VoiceRequest request, IReadOnlyList<VoiceInfo> active, int budget,
            out int stealIndex, out VoiceLimit limit)
        {
            stealIndex = -1;
            limit = VoiceLimit.None;

            int sameCount = 0;
            int layerCount = 0;
            int sameCandidate = -1;
            for (int i = 0; i < active.Count; i++)
            {
                VoiceInfo voice = active[i];
                if (request.Layer != null && ReferenceEquals(voice.Layer, request.Layer))
                {
                    layerCount++;
                }

                if (voice.IsLoop || !ReferenceEquals(voice.Definition, request.Definition))
                {
                    continue;
                }

                sameCount++;
                if (sameCandidate < 0 || IsFartherOrOlder(voice, active[sameCandidate]))
                {
                    sameCandidate = i;
                }
            }

            // Too many of one event: a nearer play replaces the farthest (then oldest) one; a farther play
            // is dropped. A Critical sound never cuts another copy of itself.
            if (sameCount >= request.MaxInstances)
            {
                limit = VoiceLimit.Definition;
                if (request.Priority == SoundPriority.Critical || active[sameCandidate].Distance < request.Distance)
                {
                    return VoiceDecision.Reject;
                }

                stealIndex = sameCandidate;
                return VoiceDecision.Steal;
            }

            if (request.LayerCap > 0 && layerCount >= request.LayerCap)
            {
                limit = VoiceLimit.Layer;
                return StealWeakerOrReject(request, active, request.Layer, out stealIndex);
            }

            if (active.Count < budget)
            {
                return VoiceDecision.Play;
            }

            limit = VoiceLimit.Budget;
            return StealWeakerOrReject(request, active, null, out stealIndex);
        }

        private static VoiceDecision StealWeakerOrReject(in VoiceRequest request, IReadOnlyList<VoiceInfo> active, object layer, out int stealIndex)
        {
            stealIndex = -1;
            int candidate = FindStealCandidate(active, layer);
            if (candidate < 0)
            {
                return VoiceDecision.Reject;
            }

            VoiceInfo weakest = active[candidate];
            bool ranksBelow = weakest.Priority < request.Priority
                || (weakest.Priority == request.Priority && weakest.Distance > request.Distance);
            if (!ranksBelow)
            {
                return VoiceDecision.Reject;
            }

            stealIndex = candidate;
            return VoiceDecision.Steal;
        }

        // Lowest priority, then farthest, then oldest; loops and Critical voices are never candidates.
        // A null layer searches every layer.
        private static int FindStealCandidate(IReadOnlyList<VoiceInfo> active, object layer)
        {
            int candidate = -1;
            for (int i = 0; i < active.Count; i++)
            {
                VoiceInfo voice = active[i];
                if (voice.IsLoop || voice.Priority == SoundPriority.Critical || (layer != null && !ReferenceEquals(voice.Layer, layer)))
                {
                    continue;
                }

                if (candidate < 0 || IsWeaker(voice, active[candidate]))
                {
                    candidate = i;
                }
            }

            return candidate;
        }

        private static bool IsWeaker(in VoiceInfo a, in VoiceInfo b)
        {
            if (a.Priority != b.Priority)
            {
                return a.Priority < b.Priority;
            }

            return IsFartherOrOlder(a, b);
        }

        private static bool IsFartherOrOlder(in VoiceInfo a, in VoiceInfo b)
        {
            if (a.Distance != b.Distance)
            {
                return a.Distance > b.Distance;
            }

            return a.StartTime < b.StartTime;
        }
    }
}
