using UnityEngine;
using Cyverse.Settings;

namespace Cyverse.Level
{
    /// <summary>
    /// A server cabinet's activity lights (see CabinetProps.ServerRack): each
    /// set of LEDs is one batched renderer that flicks on and off on its own
    /// random rhythm, which reads as disk and network traffic. The lights hold
    /// steady under Reduce Motion.
    ///
    /// Photosensitivity: an LED used to stay off for as little as 0.04 s and
    /// on for 0.08 s, up to about 8 blinks a second. Guidance for avoiding
    /// seizures (WCAG 2.3.1) allows no more than 3 flashes a second, so the
    /// shortest on + off cycle is now 0.65 s (about 1.5 a second at most).
    /// </summary>
    public class RackLights : MonoBehaviour
    {
        public Renderer[] sets = new Renderer[0];

        private float[] next;

        public const float MinOnSeconds = 0.4f, MaxOnSeconds = 1.6f;
        public const float MinOffSeconds = 0.25f, MaxOffSeconds = 0.6f;

        void Update()
        {
            if (AccessibilitySettings.ReduceMotion)
            {
                foreach (Renderer r in sets)
                    if (r != null && !r.enabled) r.enabled = true;
                return;
            }

            if (next == null || next.Length != sets.Length) next = new float[sets.Length];
            float now = Time.time;
            for (int i = 0; i < sets.Length; i++)
            {
                if (sets[i] == null || now < next[i]) continue;
                bool on = !sets[i].enabled;
                sets[i].enabled = on;
                next[i] = now + (on ? Random.Range(MinOnSeconds, MaxOnSeconds) : Random.Range(MinOffSeconds, MaxOffSeconds));
            }
        }
    }
}
