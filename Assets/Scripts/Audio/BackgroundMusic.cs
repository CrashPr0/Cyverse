using UnityEngine;
using Cyverse.Settings;

namespace Cyverse.Audio
{
    /// <summary>
    /// Soft background music (survey: players asked for music they can set
    /// apart from the rest of the sound). A slow, warm loop is synthesized
    /// once at start-up like every other sound in the game: a four-chord pad
    /// with a sparse, low mallet line on top. It keeps playing across scene
    /// loads, and Settings → Audio → Music sets its volume or turns it off.
    /// Kept quiet under narration and effects on purpose.
    /// </summary>
    public sealed class BackgroundMusic : MonoBehaviour
    {
        public static BackgroundMusic Instance { get; private set; }

        /// <summary>Loudness of the music at 100% on the Music slider, before
        /// the master volume. The pad sits well under voice and effects.</summary>
        public const float BaseVolume = 0.16f;

        private AudioSource source;
        private float shownVolume = -1f;

        /// <summary>Makes sure the music player exists (once per run).</summary>
        public static void Ensure()
        {
            if (Instance != null) return;
            var go = new GameObject("BackgroundMusic");
            DontDestroyOnLoad(go);
            go.AddComponent<BackgroundMusic>();
        }

        /// <summary>The volume the source is set to now (for tests).</summary>
        public float CurrentVolume => source != null ? source.volume : 0f;
        public bool IsPlaying => source != null && source.isPlaying;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            source = gameObject.AddComponent<AudioSource>();
            source.clip = MusicLoop();
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.priority = 200; // voices and effects win if channels run out
        }

        void Update()
        {
            AccessibilitySettings s = AccessibilitySettings.Instance;
            bool on = s == null || s.MusicOn;
            float target = on ? BaseVolume * (s != null ? s.MusicVolume : AccessibilitySettings.DefaultMusicVolume) : 0f;

            // Ease volume changes so the slider and the switch never click.
            float v = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime * 0.25f);
            if (!Mathf.Approximately(v, shownVolume)) { source.volume = v; shownVolume = v; }

            if (target > 0f && !source.isPlaying) source.Play();
            else if (target <= 0f && v <= 0f && source.isPlaying) source.Pause();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ---- Synthesis ----------------------------------------------------------

        private const int Rate = 22050;          // plenty for a soft, low pad
        private const float ChordSeconds = 8f;

        // Cmaj7, Am7, Fmaj7, G6: calm, unresolved enough to loop forever.
        private static readonly float[][] Chords =
        {
            new[] { 130.81f, 164.81f, 196.00f, 246.94f },
            new[] { 110.00f, 164.81f, 196.00f, 261.63f },
            new[] { 87.31f, 174.61f, 220.00f, 261.63f },
            new[] { 98.00f, 146.83f, 196.00f, 246.94f },
        };

        /// <summary>A 32-second seamless loop.</summary>
        public static AudioClip MusicLoop()
        {
            int chordLen = (int)(Rate * ChordSeconds);
            int len = chordLen * Chords.Length;
            var data = new float[len];

            for (int c = 0; c < Chords.Length; c++)
            {
                int start = c * chordLen;
                // Each chord swells in and overlaps the next by a second, and
                // the last wraps onto the first so the loop has no seam.
                int voiceLen = chordLen + Rate;
                for (int n = 0; n < Chords[c].Length; n++)
                {
                    float f = Chords[c][n];
                    float amp = n == 0 ? 0.30f : 0.20f;
                    for (int i = 0; i < voiceLen; i++)
                    {
                        float t = (float)i / Rate;
                        float env = Mathf.Min(1f, t / 2.5f) * Mathf.Min(1f, (voiceLen - i) / (float)(Rate * 2.5f));
                        float w = 2f * Mathf.PI * t;
                        // Two slightly detuned sines make a soft chorus.
                        float s = Mathf.Sin(w * f) + 0.7f * Mathf.Sin(w * f * 1.003f) +
                                  0.12f * Mathf.Sin(w * f * 2f);
                        data[(start + i) % len] += s * amp * env;
                    }
                }

                // A few low mallet notes from the chord, a beat apart.
                float[] chord = Chords[c];
                int[] pattern = { 1, 2, 3, 2, 1, 3 };
                for (int k = 0; k < pattern.Length; k++)
                {
                    float noteStart = 1f + k * 1.1f;
                    AddMallet(data, start + (int)(noteStart * Rate), chord[pattern[k]] * 2f, 0.16f);
                }
            }

            SmoothLowPass(data, 1800f);
            Normalize(data, 0.7f);
            var clip = AudioClip.Create("music_loop", len, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void AddMallet(float[] d, int start, float freq, float amp)
        {
            int noteLen = Rate * 3;
            for (int i = 0; i < noteLen; i++)
            {
                float t = (float)i / Rate;
                float attack = Mathf.Min(1f, t / 0.012f);
                float v = Mathf.Sin(2f * Mathf.PI * freq * t) * Mathf.Exp(-t * 1.8f) +
                          0.08f * Mathf.Sin(2f * Mathf.PI * freq * 3.98f * t) * Mathf.Exp(-t * 6f);
                d[(start + i) % d.Length] += v * amp * attack;
            }
        }

        private static void SmoothLowPass(float[] d, float cutoff)
        {
            // Run twice over the loop so the filter state wraps cleanly.
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / Rate);
            float y = 0f;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < d.Length; i++)
                {
                    y += a * (d[i] - y);
                    if (pass == 1) d[i] = y;
                }
        }

        private static void Normalize(float[] d, float peak)
        {
            float max = 0f;
            for (int i = 0; i < d.Length; i++) max = Mathf.Max(max, Mathf.Abs(d[i]));
            if (max <= 0f) return;
            float k = peak / max;
            for (int i = 0; i < d.Length; i++) d[i] *= k;
        }
    }
}
