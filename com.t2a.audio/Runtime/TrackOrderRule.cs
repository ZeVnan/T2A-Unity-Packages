using UnityEngine;

namespace T2A.Audio
{
    // Which track of an event plays next.
    public static class TrackOrderRule
    {
        // random01 in [0, 1); lastIndex -1 when the event hasn't played yet. Returns -1 for no tracks.
        public static int Next(TrackOrder order, int count, int lastIndex, float random01)
        {
            if (count <= 0)
            {
                return -1;
            }

            if (count == 1)
            {
                return 0;
            }

            switch (order)
            {
                case TrackOrder.Sequential:
                    return (lastIndex + 1) % count;
                case TrackOrder.Random:
                    return Pick(count, random01);
                default:
                    if (lastIndex < 0 || lastIndex >= count)
                    {
                        return Pick(count, random01);
                    }

                    // Pick among the other tracks, skipping over the last one.
                    int index = Pick(count - 1, random01);
                    return index >= lastIndex ? index + 1 : index;
            }
        }

        private static int Pick(int count, float random01)
        {
            return Mathf.Clamp((int)(random01 * count), 0, count - 1);
        }
    }
}
