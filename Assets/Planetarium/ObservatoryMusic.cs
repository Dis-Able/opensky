using System;
using UnityEngine;

namespace Planetarium
{
    internal sealed class ObservatoryMusic : IDisposable
    {
        internal const string Preference = "Planetarium.Music";
        private const string DefaultTrack = "CosmicNavigation";
        private const float Volume = 0.24f;
        private const float FadePerSecond = 0.85f;
        internal static readonly (string Key, string Name, string Credit)[] Tracks =
        {
            ("Off", "关闭音乐", ""),
            (DefaultTrack, "星际航行", "Cosmic Navigation · Synth-thetic"),
            ("OuterSpace", "深空回响", "Outer Space Loop · wipics"),
            ("GatesToInfinity", "无垠之门", "Gates to Infinity · Tsorthan Grove")
        };

        private readonly AudioSource source;
        private int playing;
        internal int Selection { get; private set; }

        internal ObservatoryMusic(Transform owner)
        {
            var audio = new GameObject("Observatory music", typeof(AudioSource));
            audio.transform.SetParent(owner, false);
            source = audio.GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;
            string saved = PlayerPrefs.GetString(Preference, DefaultTrack);
            Selection = Mathf.Max(0, Array.FindIndex(Tracks, track => track.Key == saved));
        }

        internal void Choose(int track)
        {
            if (track < 0 || track >= Tracks.Length || track == Selection)
                return;
            Selection = track;
            PlayerPrefs.SetString(Preference, Tracks[track].Key);
            PlayerPrefs.Save();
        }

        internal void Update(float deltaTime)
        {
            bool continuing = playing != 0 && playing == Selection;
            source.volume = Mathf.MoveTowards(source.volume, continuing ? Volume : 0f, deltaTime * FadePerSecond);
            if (playing == Selection || source.volume > 0f)
                return;

            source.Stop();
            source.clip = null;
            playing = Selection;
            if (playing == 0)
                return;

            source.clip = Resources.Load<AudioClip>($"Music/{Tracks[playing].Key}");
            if (source.clip)
                source.Play();
            else
                Debug.LogError($"Missing observatory music clip: {Tracks[playing].Key}");
        }

        internal void Pause() => source.Pause();
        internal void Resume()
        {
            source.UnPause();
            // Deactivating the parent can stop a looping AudioSource entirely.
            if (!source.isPlaying && source.clip && playing == Selection && Selection != 0)
                source.Play();
        }

        public void Dispose()
        {
            source.Stop();
            UnityEngine.Object.Destroy(source.gameObject);
        }
    }
}
