// Sets the frame-rate target before the first frame, so Android sees 90 from the start instead of
// Unity's default (which this 90 Hz Lenovo panel rounds down to 45).
using UnityEngine;

namespace GCH
{
    static class FrameRateBoot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void Boot()
        {
            int hz = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
            foreach (var res in Screen.resolutions) hz = Mathf.Max(hz, Mathf.RoundToInt((float)res.refreshRateRatio.value));
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = hz >= 50 ? hz : 60;
        }
    }
}
