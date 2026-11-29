// Minimal, gritty HUD: dark translucent strips, condensed caps, film grain. Imperial by default, metric toggle.
// Built in code with uGUI so it scales the same on the laptop and the Android tablet.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GCH
{
    public sealed class Hud : MonoBehaviour
    {
        public RideController Ctl;
        Font font; Text power, powerSub, zone, speed, speedU, grade, surface, summit, hr, cad, dist, gain, time, rep, note, banner, src, fps, bleLog;
        Image zoneBar, fade; RawImage grain; Image gradeChip, devBar;
        DevicePanel devices;
        readonly Dictionary<string, Text> btnText = new Dictionary<string, Text>();
        float noteUntil, bannerUntil, fadeA;
        static readonly Color Ink = new Color(0.93f, 0.91f, 0.86f), Dim = new Color(0.70f, 0.68f, 0.63f), Panel = new Color(0.04f, 0.04f, 0.035f, 0.52f);

        public bool Imperial { get => PlayerPrefs.GetString("gch.unit", "imperial") != "metric"; set => PlayerPrefs.SetString("gch.unit", value ? "imperial" : "metric"); }

        public void Build()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 10;
            var sc = canvasGo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1600, 1000); sc.matchWidthOrHeight = 0.6f;
            var root = (RectTransform)canvasGo.transform;
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
                es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
                es.AddComponent<StandaloneInputModule>();
#endif
            }

            fade = Img(root, "Fade", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0)); fade.raycastTarget = false;

            // top left: power
            var pl = Img(root, "Power", new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, -24), new Vector2(330, 150), Panel);
            Label(pl.rectTransform, "POWER", 16, Dim, new Vector2(16, -10), new Vector2(200, 22), TextAnchor.UpperLeft);
            power = Label(pl.rectTransform, "0", 76, Ink, new Vector2(12, -26), new Vector2(210, 84), TextAnchor.UpperLeft, FontStyle.Bold);
            Label(pl.rectTransform, "W", 24, Dim, new Vector2(196, -72), new Vector2(40, 30), TextAnchor.UpperLeft);
            zone = Label(pl.rectTransform, "Z2", 26, Ink, new Vector2(250, -34), new Vector2(70, 34), TextAnchor.UpperLeft, FontStyle.Bold);
            powerSub = Label(pl.rectTransform, "AUTO", 18, Dim, new Vector2(16, -112), new Vector2(310, 26), TextAnchor.UpperLeft);
            zoneBar = Img(pl.rectTransform, "Zone", new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 5), Color.gray); zoneBar.rectTransform.pivot = new Vector2(0, 0);

            // top right: speed
            var sp = Img(root, "Speed", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -24), new Vector2(250, 150), Panel); sp.rectTransform.pivot = new Vector2(1, 1);
            Label(sp.rectTransform, "SPEED", 16, Dim, new Vector2(16, -10), new Vector2(200, 22), TextAnchor.UpperLeft);
            speed = Label(sp.rectTransform, "0.0", 76, Ink, new Vector2(12, -26), new Vector2(170, 84), TextAnchor.UpperLeft, FontStyle.Bold);
            speedU = Label(sp.rectTransform, "MPH", 22, Dim, new Vector2(180, -72), new Vector2(70, 30), TextAnchor.UpperLeft);
            src = Label(sp.rectTransform, "SIM RIDER", 15, Dim, new Vector2(16, -114), new Vector2(230, 24), TextAnchor.UpperLeft);

            // frame-rate readout under the speed panel (tablet performance check)
            fps = Label(root, "", 15, Dim, new Vector2(-24, -177), new Vector2(420, 20), TextAnchor.UpperRight, FontStyle.Normal, new Vector2(1, 1)); AddShadow(fps);
            // last few Bluetooth messages, so a failed connection can be read off the screen
            bleLog = Label(root, "", 14, Dim, new Vector2(24, -184), new Vector2(760, 110), TextAnchor.UpperLeft); AddShadow(bleLog);

            // top centre: rep line + notes
            rep = Label(root, "", 22, Ink, new Vector2(0, -26), new Vector2(760, 34), TextAnchor.UpperCenter, FontStyle.Bold, new Vector2(0.5f, 1));
            note = Label(root, "", 20, Ink, new Vector2(0, -66), new Vector2(900, 90), TextAnchor.UpperCenter, FontStyle.Normal, new Vector2(0.5f, 1));
            banner = Label(root, "", 40, Ink, new Vector2(0, 120), new Vector2(1100, 160), TextAnchor.MiddleCenter, FontStyle.Bold, new Vector2(0.5f, 0.5f));
            AddShadow(note); AddShadow(rep); AddShadow(banner);

            // bottom centre: grade
            var gp = Img(root, "Grade", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(360, 120), Panel); gp.rectTransform.pivot = new Vector2(0.5f, 0);
            gradeChip = Img(gp.rectTransform, "Chip", new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0), new Vector2(8, 0), Color.white); gradeChip.rectTransform.pivot = new Vector2(0, 0.5f);
            grade = Label(gp.rectTransform, "+0.0%", 58, Ink, new Vector2(0, -8), new Vector2(360, 66), TextAnchor.UpperCenter, FontStyle.Bold);
            surface = Label(gp.rectTransform, "GRAVEL ROAD", 16, Dim, new Vector2(0, -70), new Vector2(360, 22), TextAnchor.UpperCenter);
            summit = Label(gp.rectTransform, "", 16, Dim, new Vector2(0, -92), new Vector2(360, 22), TextAnchor.UpperCenter);

            // bottom left: heart rate, cadence
            var bl = Img(root, "Body", new Vector2(0, 0), new Vector2(0, 0), new Vector2(24, 24), new Vector2(300, 120), Panel); bl.rectTransform.pivot = new Vector2(0, 0);
            Label(bl.rectTransform, "HR", 16, Dim, new Vector2(16, -10), new Vector2(100, 22), TextAnchor.UpperLeft);
            hr = Label(bl.rectTransform, "--", 50, Ink, new Vector2(12, -28), new Vector2(140, 60), TextAnchor.UpperLeft, FontStyle.Bold);
            Label(bl.rectTransform, "CADENCE", 16, Dim, new Vector2(160, -10), new Vector2(130, 22), TextAnchor.UpperLeft);
            cad = Label(bl.rectTransform, "--", 50, Ink, new Vector2(156, -28), new Vector2(140, 60), TextAnchor.UpperLeft, FontStyle.Bold);

            // bottom right: distance, climbing, time
            var br = Img(root, "Ride", new Vector2(1, 0), new Vector2(1, 0), new Vector2(-24, 24), new Vector2(330, 120), Panel); br.rectTransform.pivot = new Vector2(1, 0);
            dist = Label(br.rectTransform, "", 26, Ink, new Vector2(16, -12), new Vector2(300, 32), TextAnchor.UpperLeft, FontStyle.Bold);
            gain = Label(br.rectTransform, "", 26, Ink, new Vector2(16, -46), new Vector2(300, 32), TextAnchor.UpperLeft, FontStyle.Bold);
            time = Label(br.rectTransform, "", 26, Ink, new Vector2(16, -80), new Vector2(300, 32), TextAnchor.UpperLeft, FontStyle.Bold);

            // right edge buttons. DEVICES opens one panel for the trainer, both Clicks and the heart rate strap.
            string[] ids = { "DEVICES", "-", "+", "UNITS", "SOUND", "MODE", "PAUSE", "QUALITY" };
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                bool small = id == "-" || id == "+", dev = id == "DEVICES";
                int row = i == 0 ? 0 : i <= 2 ? 1 : i - 1;
                float y = -200 - row * 58 - (i > 0 ? 18 : 0);   // DEVICES is taller, so everything below it moves down
                var b = Img(root, "Btn " + id, new Vector2(1, 1), new Vector2(1, 1), new Vector2(id == "-" ? -24 - 94 : -24, y), new Vector2(small ? 88 : 182, dev ? 68 : 50), new Color(0.04f, 0.04f, 0.035f, 0.62f));
                b.rectTransform.pivot = new Vector2(1, 1);
                if (dev) { devBar = Img(b.rectTransform, "Bar", new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(8, 0), Dim); devBar.raycastTarget = false; }
                var t = Label(b.rectTransform, id, small ? 30 : dev ? 20 : 17, Ink, Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.rectTransform.anchorMin = Vector2.zero; t.rectTransform.anchorMax = Vector2.one; t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
                btnText[id] = t;
                var btn = b.gameObject.AddComponent<Button>(); btn.targetGraphic = b;
                if (dev) btn.onClick.AddListener(() => devices.Toggle()); else btn.onClick.AddListener(() => Ctl.OnButton(id));
            }

            devices = gameObject.AddComponent<DevicePanel>(); devices.Ctl = Ctl; devices.Build(root, font);

            grain = new GameObject("Grain", typeof(RawImage)).GetComponent<RawImage>();
            grain.transform.SetParent(root, false); grain.texture = Textures.Grain(); grain.raycastTarget = false; grain.color = new Color(1, 1, 1, 0.22f);
            grain.gameObject.SetActive(false);   // a full-screen blended layer at native resolution costs the tablet ~1 ms a frame
            var gr = grain.rectTransform; gr.anchorMin = Vector2.zero; gr.anchorMax = Vector2.one; gr.offsetMin = gr.offsetMax = Vector2.zero;
        }

        static void AddShadow(Text t) { var s = t.gameObject.AddComponent<Shadow>(); s.effectColor = new Color(0, 0, 0, 0.8f); s.effectDistance = new Vector2(2, -2); }

        Image Img(RectTransform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Color c)
        {
            var go = new GameObject(name, typeof(Image)); go.transform.SetParent(parent, false);
            var im = go.GetComponent<Image>(); im.color = c;
            var r = im.rectTransform; r.anchorMin = aMin; r.anchorMax = aMax; r.pivot = new Vector2(0, 1); r.anchoredPosition = pos; r.sizeDelta = size;
            if (aMin == Vector2.zero && aMax == Vector2.one) { r.offsetMin = r.offsetMax = Vector2.zero; }
            return im;
        }

        Text Label(RectTransform parent, string s, int size, Color c, Vector2 pos, Vector2 box, TextAnchor anchor, FontStyle style = FontStyle.Normal, Vector2? anchorAt = null)
        {
            var go = new GameObject("T", typeof(Text)); go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>(); t.font = font; t.text = s; t.fontSize = size; t.color = c; t.alignment = anchor; t.fontStyle = style;
            t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            var r = t.rectTransform; var a = anchorAt ?? new Vector2(0, 1);
            r.anchorMin = r.anchorMax = a; r.pivot = new Vector2(a.x, 1); r.anchoredPosition = pos; r.sizeDelta = box;
            return t;
        }

        public void Note(string msg, float seconds) { note.text = msg.ToUpperInvariant(); noteUntil = seconds <= 0 ? float.MaxValue : Time.unscaledTime + seconds; }
        public void Banner(string msg, float seconds) { banner.text = msg; bannerUntil = Time.unscaledTime + seconds; }
        public void Fade() { fadeA = 1; }

        static readonly float[] ZoneTop = { 0.55f, 0.75f, 0.9f, 1.05f, 1.2f, 9f };
        static readonly Color[] ZoneCol = { new Color(0.55f, 0.58f, 0.6f), new Color(0.35f, 0.62f, 0.85f), new Color(0.40f, 0.72f, 0.38f), new Color(0.92f, 0.78f, 0.3f), new Color(0.92f, 0.52f, 0.25f), new Color(0.88f, 0.30f, 0.28f) };
        static Color GradeColor(double g) => g < -0.02 ? new Color(0.50f, 0.66f, 0.79f) : g < 0.02 ? new Color(0.66f, 0.72f, 0.64f) : g < 0.05 ? new Color(0.89f, 0.78f, 0.40f) : g < 0.08 ? new Color(0.90f, 0.58f, 0.32f) : new Color(0.88f, 0.35f, 0.31f);
        public static string Clock(double t) { int s = (int)t, h = s / 3600, m = s / 60 % 60; s %= 60; return h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m}:{s:00}"; }

        float lastUpdate, fpsStart, fpsWorst; int fpsFrames; readonly FrameTiming[] ft = new FrameTiming[1];
        void Update()
        {
            if (Ctl == null || Ctl.Ride == null) return;
            if (Time.unscaledTime > noteUntil) note.text = "";
            if (Time.unscaledTime > bannerUntil) banner.text = "";
            if (fadeA > 0) { fadeA = Mathf.Max(0, fadeA - Time.unscaledDeltaTime / 1.4f); fade.color = new Color(0, 0, 0, fadeA); }
            fpsFrames++; fpsWorst = Mathf.Max(fpsWorst, Time.unscaledDeltaTime);
            if (Time.unscaledTime - fpsStart >= 1f) { float span = Time.unscaledTime - fpsStart; FrameTimingManager.CaptureFrameTimings(); string work = FrameTimingManager.GetLatestTimings(1, ft) > 0 ? $"   CPU {ft[0].cpuMainThreadFrameTime:0} GPU {ft[0].gpuFrameTime:0}" : ""; fps.text = $"{fpsFrames / span:0} FPS   SLOWEST {fpsWorst * 1000:0} MS{work}{(Ctl.Res ? $"   RES {Ctl.Res.Scale * 100:0}%" : "")}"; fpsFrames = 0; fpsWorst = 0; fpsStart = Time.unscaledTime; }
            var r = grain.uvRect; grain.uvRect = new Rect(UnityEngine.Random.value, UnityEngine.Random.value, Screen.width / 256f, Screen.height / 256f);
            if (Time.unscaledTime - lastUpdate < 0.1f) return;   // 10 Hz text refresh is plenty and saves the tablet's CPU
            lastUpdate = Time.unscaledTime;

            var R = Ctl.Ride; var S = Ctl.Sensors; bool imp = Imperial;
            int P = (int)Math.Round(R.dispPower);
            power.text = P.ToString();
            int zi = 0; double ratio = P / R.Set.Ftp; while (zi < 5 && ratio >= ZoneTop[zi]) zi++;
            zone.text = "Z" + (zi + 1); zone.color = ZoneCol[zi]; zoneBar.color = ZoneCol[zi];
            zoneBar.rectTransform.sizeDelta = new Vector2(0, 5); zoneBar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)(P / (R.Set.Ftp * 1.5))), 0);
            powerSub.text = S.GearsActive ? "GEAR " + S.GearText + (S.TrainerReady ? "  ·  TRAINER" : "") : R.live ? "TRAINER POWER" : R.auto ? "AUTO RIDER  ·  - / + TO TAKE OVER" : "TARGET " + Math.Round(R.target) + " W";
            speed.text = (imp ? R.v * 2.2369363 : R.v * 3.6).ToString("0.0"); speedU.text = imp ? "MPH" : "KM/H";
            src.text = R.live ? (S.FakeTrainer ? "FAKE TRAINER" : S.TrainerName.ToUpperInvariant()) : "SIM RIDER";
            double gg = R.grade * 100; grade.text = (gg >= 0 ? "+" : "") + gg.ToString("0.0") + "%"; gradeChip.color = GradeColor(R.grade);
            surface.text = R.Track.SurfaceName(R.s) + (R.braking ? "  ·  BRAKING" : "");
            if (R.Set.ClimbReps)
            {
                double left = Math.Max(0, R.Track.ClimbEnd - R.s);
                summit.text = "SUMMIT IN " + (imp ? (left / 1609.344).ToString("0.00") + " MI" : (left / 1000).ToString("0.00") + " KM");
                rep.text = $"REP {R.RepN}   {Clock(R.time - R.RepStart)}" + (R.RepBest > 0 ? $"   BEST {Clock(R.RepBest)}" : "") + (R.RepSkip ? "   (JUMPED, NOT TIMED)" : "");
            }
            else { summit.text = "FULL LOOP · " + (imp ? (R.s / 1609.344).ToString("0.00") + " / " + (R.Track.L / 1609.344).ToString("0.00") + " MI" : (R.s / 1000).ToString("0.00") + " / " + (R.Track.L / 1000).ToString("0.00") + " KM"); rep.text = ""; }
            int bpm = S.HrLive ? S.Bpm : (int)Math.Round(R.hr); hr.text = bpm + (S.HrLive ? "" : "<size=16> SIM</size>");
            cad.text = R.cad < 5 ? "0" : Math.Round(R.cad).ToString();
            dist.text = "DIST   " + (imp ? (R.dist / 1609.344).ToString("0.00") + " MI" : (R.dist / 1000).ToString("0.00") + " KM");
            gain.text = "CLIMB  " + (imp ? Math.Round(R.gain * 3.28084) + " FT" : Math.Round(R.gain) + " M");
            time.text = "TIME   " + Clock(R.time);
            { var L = S.Log; var sb = new System.Text.StringBuilder(); for (int i = Math.Max(0, L.Count - 6); i < L.Count; i++) sb.AppendLine(L[i]); bleLog.text = sb.ToString(); }
            { int n = S.LiveCount; bool busy = S.AnySearching;
              btnText["DEVICES"].text = n == 0 && !busy ? "CONNECT\n<size=14>DEVICES</size>" : "DEVICES " + n + "/4" + (busy ? "\n<size=14>SEARCHING...</size>" : S.ScanStuck ? "\n<size=14>BLUETOOTH STUCK</size>" : "");
              devBar.color = n == 4 ? new Color(0.40f, 0.72f, 0.38f) : busy ? new Color(0.92f, 0.78f, 0.30f) : S.ScanStuck ? new Color(0.88f, 0.30f, 0.28f) : Dim; }
            btnText["UNITS"].text = imp ? "IMPERIAL" : "METRIC";
            btnText["SOUND"].text = Ctl.Audio != null && Ctl.Audio.On ? "SOUND ON" : "SOUND OFF";
            btnText["MODE"].text = R.Set.ClimbReps ? "CLIMB REPS" : "FULL LOOP";
            btnText["PAUSE"].text = R.paused ? "RESUME" : "PAUSE";
            btnText["QUALITY"].text = Ctl.Tablet ? "TABLET GFX" : "HIGH GFX";
        }
    }
}
