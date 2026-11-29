// Holds the tablet at its full refresh rate (90 Hz on the Lenovo) by nudging URP's render scale:
// a heavy view (clearcut, long sight lines) drops a little resolution, a light one gets it back.
// It watches the GPU time from FrameTimingManager and changes the scale at most every 1.5 s, in 0.05 steps.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GCH
{
    public sealed class DynamicRes : MonoBehaviour
    {
        public float Min = 0.75f, Max = 0.9f;   // Tony prefers a sharp picture over a locked 90: smooth enough is fine
        public bool Locked;                 // the benchmark sets scales itself
        UniversalRenderPipelineAsset urp;
        readonly FrameTiming[] ft = new FrameTiming[1];
        double sum; int n; float last;   // n counts frames in the window
        public float Scale => urp ? urp.renderScale : 1;

        void Start()
        {
            if (Application.isEditor) { enabled = false; return; }   // never rewrite the asset's scale in the editor
            urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp) urp.renderScale = Mathf.Clamp(urp.renderScale, Min, Max);
        }

        void Update()
        {
            if (!urp || Locked) return;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, ft) > 0 && ft[0].gpuFrameTime > 0) { sum += ft[0].gpuFrameTime; n++; }
            if (Time.unscaledTime - last < 1.5f || n < 20) return;
            double gpu = sum / n, fps = n / (Time.unscaledTime - last); sum = 0; n = 0; last = Time.unscaledTime;
            int target = Mathf.Max(30, Application.targetFrameRate);
            double budget = 1000.0 / target;
            float s = urp.renderScale;
            // only drop resolution when frames are really being missed: at a light load the GPU clocks itself
            // down, so its frame time alone creeps up toward the budget without anything being wrong
            if (fps < target * 0.93 && gpu > budget * 0.9) s -= fps < target * 0.75 ? 0.1f : 0.05f;
            else if (gpu < budget * 0.72) s += 0.05f;
            s = Mathf.Clamp(Mathf.Round(s * 20) / 20, Min, Max);
            if (!Mathf.Approximately(s, urp.renderScale)) urp.renderScale = s;
        }
    }
}
