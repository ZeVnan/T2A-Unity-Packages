using UnityEngine;

namespace T2A.Audio.Samples
{
    // On-screen buttons for the Basic Setup scene: a 2D one-shot, a 3D loop that orbits the listener,
    // a crossfading music slot, stop by layer, the volume sliders and the debug overlay.
    public class AudioSampleDemo : MonoBehaviour
    {
        [SerializeField]
        private SoundDefinition click;
        [SerializeField]
        private SoundDefinition hum;
        [SerializeField]
        private SoundDefinition musicA;
        [SerializeField]
        private SoundDefinition musicB;
        [SerializeField]
        private AudioLayer sfxLayer;
        [SerializeField]
        private AudioChannel[] channels;
        [SerializeField]
        private Transform orbiter;
        [SerializeField]
        private float orbitRadius = 8f;

        private readonly SoundSlot music = new SoundSlot("Music");
        private SoundHandle humHandle;

        private void Update()
        {
            if (orbiter != null)
            {
                float angle = Time.time * 0.8f;
                orbiter.position = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * orbitRadius;
            }
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(Screen.width - 260f, 10f, 250f, Screen.height - 20f), GUI.skin.box);
            if (GUILayout.Button("Click (2D one-shot)"))
            {
                SoundPlayer.Play(click);
            }

            if (GUILayout.Button(humHandle.IsPlaying ? "Stop hum (3D loop)" : "Start hum (3D loop)"))
            {
                if (humHandle.IsPlaying)
                {
                    humHandle.Stop();
                }
                else
                {
                    humHandle = SoundPlayer.Play(hum, orbiter != null ? orbiter : transform);
                }
            }

            if (GUILayout.Button("Music A"))
            {
                music.Set(musicA);
            }

            if (GUILayout.Button("Music B (crossfade)"))
            {
                music.Set(musicB);
            }

            if (GUILayout.Button("Stop SFX layer"))
            {
                SoundPlayer.StopLayer(sfxLayer);
            }

            if (GUILayout.Button("Toggle overlay"))
            {
                AudioCheats.ToggleOverlay();
            }

            foreach (AudioChannel channel in channels)
            {
                if (channel == null)
                {
                    continue;
                }

                GUILayout.Label($"{channel.name}  {AudioVolumeState.GetVolume(channel):0.00}");
                float volume = GUILayout.HorizontalSlider(AudioVolumeState.GetVolume(channel), 0f, 1f);
                if (!Mathf.Approximately(volume, AudioVolumeState.GetVolume(channel)))
                {
                    AudioVolumeState.SetVolume(channel, volume);
                }
            }

            GUILayout.EndArea();
        }
    }
}
