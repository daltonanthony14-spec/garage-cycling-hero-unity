// Subtle, synthesised ride sound: tyre crunch on gravel (hiss on dirt), a little wind with speed, and a quiet
// derailleur "deep clunk" when shifting: a faint lever click, then a heavy low clunk as the chain lands on the next cog
// (heavier when it climbs to a bigger cog, a little lighter when it drops to a smaller one). At the end of the
// cassette only a soft muted tap.
// Generated in the audio thread on the camera's AudioListener, so there are no audio files to ship.
using UnityEngine;

namespace GCH
{
    [RequireComponent(typeof(AudioListener))]
    public sealed class RideAudio : MonoBehaviour
    {
        public float Volume = 0.22f;
        public float ShiftVolume = 1f;                // shift sound relative to tyres and wind
        volatile float speed, rough, gravel, on = 1;
        float lp1, lp2, wind, crunchEnv; uint seed = 12345;
        int sr;

        void Awake() { sr = AudioSettings.outputSampleRate; on = PlayerPrefs.GetInt("gch.sound", 1); }

        public bool On { get => on > 0.5f; set { on = value ? 1 : 0; PlayerPrefs.SetInt("gch.sound", value ? 1 : 0); } }
        public void SetRide(float v, float r, bool onGravel) { speed = v; rough = r; gravel = onGravel ? 1 : 0; }

        // +1 harder (smaller cog), -1 easier (bigger cog), 0 = already at the end of the cassette.
        public void Shift(int dir) { shiftQ[shiftW & 15] = dir; shiftW++; }
        readonly int[] shiftQ = new int[16]; volatile int shiftW; int shiftR;

        float Rnd() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed & 0xffffff) / 8388608f - 1f; }

        void OnAudioFilterRead(float[] data, int ch)
        {
            if (on < 0.5f) { shiftR = shiftW; return; }   // presses made while muted never play later
            float v = speed, dt = 1f / Mathf.Max(8000, sr);
            float aTire = Mathf.Clamp01(v / 6f) * (0.25f + 0.5f * rough), aWind = Mathf.Clamp01(v * v / 220f) * 0.5f;
            float crunchRate = v * (gravel > 0.5f ? 9f : 3f);                    // stones hit per second
            float kWind = 1 - Mathf.Exp(-2 * Mathf.PI * (180 + v * 40) * dt), kTire = 1 - Mathf.Exp(-2 * Mathf.PI * 900 * dt);
            kLp = 1 - Mathf.Exp(-2 * Mathf.PI * 2000 * dt); kHp = 1 - Mathf.Exp(-2 * Mathf.PI * 120 * dt);
            while (shiftR != shiftW) { QueueShift(shiftQ[shiftR & 15]); shiftR++; }
            for (int i = 0; i < data.Length; i += ch)
            {
                float n = Rnd();
                lp1 += kTire * (n - lp1);                                         // tyre hiss / rumble
                if (Rnd() * 0.5f + 0.5f < crunchRate * dt) crunchEnv = 0.6f + 0.4f * Rnd();
                crunchEnv *= 0.993f;
                float tire = lp1 * aTire * 0.6f + n * crunchEnv * aTire * 0.35f * gravel;
                lp2 += kWind * (Rnd() - lp2); wind = lp2 * aWind;                   // wind
                float s = (tire + wind + ShiftSample()) * Volume;
                for (int c = 0; c < ch; c++) data[i + c] += s;
            }
        }

        // ---- shift sound: a few short "hits", each a noise burst plus damped metal modes (rotating phasors) ----
        const int MaxHits = 8, Modes = 4;
        readonly bool[] hAct = new bool[MaxHits]; readonly int[] hWait = new int[MaxHits];
        readonly float[] hNoise = new float[MaxHits], hNoiseK = new float[MaxHits];
        readonly float[] mRe = new float[MaxHits * Modes], mIm = new float[MaxHits * Modes], mCr = new float[MaxHits * Modes], mCi = new float[MaxHits * Modes];
        float nLp, nHp, kLp = 0.2f, kHp = 0.01f;

        // m = up to 4 modes as (hz, decay ms, amplitude) triples
        void Hit(float delayMs, float noiseAmp, float noiseMs, params float[] m)
        {
            int h = -1; for (int i = 0; i < MaxHits; i++) if (!hAct[i]) { h = i; break; }
            if (h < 0) return;
            float j = 1 + 0.08f * Rnd(), dt = 1f / Mathf.Max(8000, sr);          // small per-shift variation
            hAct[h] = true; hWait[h] = Mathf.Max(0, (int)((delayMs + 3 * Rnd()) * 0.001f * sr));
            hNoise[h] = noiseAmp * j; hNoiseK[h] = Mathf.Exp(-dt / (noiseMs * 0.001f));
            for (int k = 0; k < Modes; k++)
            {
                int q = h * Modes + k;
                if (k * 3 + 2 >= m.Length) { mRe[q] = mIm[q] = mCr[q] = mCi[q] = 0; continue; }
                float hz = m[k * 3] * (1 + 0.04f * Rnd()), r = Mathf.Exp(-dt / (m[k * 3 + 1] * 0.001f)), w = 2 * Mathf.PI * hz * dt;
                mCr[q] = r * Mathf.Cos(w); mCi[q] = r * Mathf.Sin(w); mRe[q] = m[k * 3 + 2] * j; mIm[q] = 0;
            }
        }

        void QueueShift(int dir)
        {
            float v = ShiftVolume;
            if (dir == 0) { Hit(0, 0.03f * v, 4, 450, 10, 0.035f * v, 1100, 6, 0.012f * v); return; }           // muted tap: nothing left
            Hit(0, 0.012f * v, 1, 2600, 3, 0.01f * v);                                                      // faint lever click
            if (dir < 0)
            {   // easier: chain climbs onto the bigger cog - deep clunk, then the chain settling
                Hit(30, 0.16f * v, 9, 110, 60, 0.22f * v, 330, 40, 0.13f * v, 780, 26, 0.07f * v, 1700, 12, 0.03f * v);
                Hit(58, 0.05f * v, 4, 260, 22, 0.07f * v, 900, 10, 0.03f * v);
                Hit(80, 0.02f * v, 3, 1400, 6, 0.02f * v);
            }
            else
            {   // harder: chain drops onto the smaller cog - a little lighter clunk
                Hit(26, 0.12f * v, 7, 135, 48, 0.17f * v, 400, 32, 0.10f * v, 900, 20, 0.06f * v, 1900, 10, 0.025f * v);
                Hit(48, 0.03f * v, 3, 320, 16, 0.045f * v);
            }
        }

        float ShiftSample()
        {
            float o = 0, nz = 0;
            for (int h = 0; h < MaxHits; h++)
            {
                if (!hAct[h]) continue;
                if (hWait[h] > 0) { hWait[h]--; continue; }
                nz += Rnd() * hNoise[h]; float left = hNoise[h]; hNoise[h] *= hNoiseK[h];
                for (int k = 0; k < Modes; k++)
                {
                    int q = h * Modes + k;
                    float re = mRe[q], im = mIm[q];
                    mRe[q] = re * mCr[q] - im * mCi[q]; mIm[q] = re * mCi[q] + im * mCr[q];
                    o += mIm[q]; left += Mathf.Abs(re) + Mathf.Abs(im);
                }
                if (left < 1e-5f) hAct[h] = false;
            }
            nLp += kLp * (nz - nLp); nHp += kHp * (nLp - nHp);
            return o + (nLp - nHp);      // burst band-limited (120 Hz - 2 kHz) so it reads as a thunk, not a hiss
        }
    }
}
