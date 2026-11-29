// Subtle, synthesised ride sound: tyre crunch on gravel (hiss on dirt), a little wind with speed, a quiet shift tick.
// Generated in the audio thread on the camera's AudioListener, so there are no audio files to ship.
using UnityEngine;

namespace GCH
{
    [RequireComponent(typeof(AudioListener))]
    public sealed class RideAudio : MonoBehaviour
    {
        public float Volume = 0.22f;
        volatile float speed, rough, gravel, on = 1;
        volatile int tick;
        float lp1, lp2, wind, crunchEnv, tickEnv, tickPh; uint seed = 12345;
        int sr;

        void Awake() { sr = AudioSettings.outputSampleRate; on = PlayerPrefs.GetInt("gch.sound", 1); }

        public bool On { get => on > 0.5f; set { on = value ? 1 : 0; PlayerPrefs.SetInt("gch.sound", value ? 1 : 0); } }
        public void SetRide(float v, float r, bool onGravel) { speed = v; rough = r; gravel = onGravel ? 1 : 0; }
        public void Tick() { tick++; }

        float Rnd() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed & 0xffffff) / 8388608f - 1f; }

        void OnAudioFilterRead(float[] data, int ch)
        {
            if (on < 0.5f) return;
            float v = speed, dt = 1f / Mathf.Max(8000, sr);
            float aTire = Mathf.Clamp01(v / 6f) * (0.25f + 0.5f * rough), aWind = Mathf.Clamp01(v * v / 220f) * 0.5f;
            float crunchRate = v * (gravel > 0.5f ? 9f : 3f);                    // stones hit per second
            float kWind = 1 - Mathf.Exp(-2 * Mathf.PI * (180 + v * 40) * dt), kTire = 1 - Mathf.Exp(-2 * Mathf.PI * 900 * dt);
            int t0 = tick;
            if (t0 != lastTick) { lastTick = t0; tickEnv = 1; }
            for (int i = 0; i < data.Length; i += ch)
            {
                float n = Rnd();
                lp1 += kTire * (n - lp1);                                         // tyre hiss / rumble
                if (Rnd() * 0.5f + 0.5f < crunchRate * dt) crunchEnv = 0.6f + 0.4f * Rnd();
                crunchEnv *= 0.993f;
                float tire = lp1 * aTire * 0.6f + n * crunchEnv * aTire * 0.35f * gravel;
                lp2 += kWind * (Rnd() - lp2); wind = lp2 * aWind;                   // wind
                float tk = 0;
                if (tickEnv > 0.001f) { tickPh += 3200f * dt; tk = Mathf.Sin(tickPh * 6.2832f) * tickEnv * 0.25f * Rnd(); tickEnv *= 0.985f; }
                float s = (tire + wind + tk) * Volume;
                for (int c = 0; c < ch; c++) data[i + c] += s;
            }
        }
        int lastTick;
    }
}
