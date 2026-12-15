using UnityEngine;

namespace T2A.Audio
{
    // Lets animation clips trigger sounds: add an Animation Event that calls PlaySound with a SoundDefinition as
    // its Object parameter. Sits on the GameObject with the Animator. One-shots only; loops belong to SoundEmitter.
    public class SoundAnimationEvents : MonoBehaviour
    {
        // Off = 2D, heard the same everywhere (e.g. the local player's own swing).
        [SerializeField]
        private bool spatial = true;
        // Where 3D sounds play from and follow; empty = this object. A hand or weapon bone fits here.
        [SerializeField]
        private Transform soundSource;
        // During an Animator crossfade both clips fire their events; a clip blended in below this weight is ignored.
        [SerializeField, Range(0f, 1f)]
        private float minClipWeight = 0.5f;

        public bool Spatial
        {
            get => spatial;
            set => spatial = value;
        }

        public virtual void PlaySound(AnimationEvent animationEvent)
        {
            if (animationEvent.isFiredByAnimator && animationEvent.animatorClipInfo.weight < minClipWeight)
            {
                return;
            }

            if (!(animationEvent.objectReferenceParameter is SoundDefinition definition))
            {
                Debug.LogWarning($"[T2A Audio] Animation event PlaySound on '{name}' has no SoundDefinition as its object.", this);
                return;
            }

            if (definition.IsLoop)
            {
                Debug.LogWarning($"[T2A Audio] Animation event on '{name}' tried to start loop '{definition.name}'; use a SoundEmitter for loops.", this);
                return;
            }

            SoundPlayer.PlayOwned(definition, spatial ? (soundSource != null ? soundSource : transform) : null, this);
        }
    }
}
