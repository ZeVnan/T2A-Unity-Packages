using UnityEngine;

namespace T2A.Audio
{
    // A volume factor that moves linearly toward its target over a set time.
    public sealed class FadingValue
    {
        private float target;
        private float speed;

        public float Current { get; private set; }
        public float Target => target;

        public FadingValue(float value)
        {
            Current = value;
            target = value;
        }

        public void Set(float value, float seconds)
        {
            target = value;
            if (seconds <= 0f)
            {
                Current = value;
                speed = 0f;
                return;
            }

            speed = Mathf.Abs(value - Current) / seconds;
        }

        public void Tick(float deltaTime)
        {
            if (Current != target)
            {
                Current = Mathf.MoveTowards(Current, target, speed * deltaTime);
            }
        }
    }
}
