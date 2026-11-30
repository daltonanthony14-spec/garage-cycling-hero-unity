// In-ride HUD, "B2 + ERG 3" design (Nov 29): one dark strip over the stem (MENU | HR | POWER | CADENCE | DISTANCE | CLIMBED | DATA),
// speed top right. DATA adds a stack under speed (grade, gear, time, avg power, rep) and a map with the hills ahead top left.
// An ERG workout adds a slim block timeline above the strip. MENU pauses and opens the pause menu (settings, devices, debug).
// Built in code with uGUI so it scales the same on the laptop and the Android tablet. Imperial by default, metric toggle.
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
        public Workout Workout;   // null unless an ERG workout is loaded

        Font font;
        Text power, powerLabel, powerSub, hr, cad, distLabel, dist, gain, speed, note, banner, rep, devPill, mapTitle, summitLine;
        Image zoneBar, fade, powerCellBg, dataBtnBg; Text dataBtnText;
        GameObject dataStack, mapPanel, ergPanel, devPillGo;
        Text gradeV, gearV, timeV, avgV, repL, repV;
        RawImage mapImg; Texture2D mapTex; Color32[] mapBuf; RectTransform riderDot;
        Image[] profBars; RectTransform profRoot;
        Text ergNow, ergNext, ergTotal; RectTransform ergBlocks, ergHead; Workout ergBuilt;
        PauseMenu menu;
        DevicePanel devices;
        float noteUntil, bannerUntil, fadeA, mapAt;
        const int MapW = 360, MapH = 200, ProfN = 40;

        public static readonly Color Ink = new Color(0.93f, 0.91f, 0.86f), Dim = new Color(0.79f, 0.78f, 0.74f), Panel = new Color(0.047f, 0.055f, 0.047f, 0.74f);
        public static readonly Color Amber = new Color(0.95f, 0.64f, 0.23f), AmberHi = new Color(0.97f, 0.70f, 0.31f), Green = new Color(0.36f, 0.85f, 0.48f), Line = new Color(0.93f, 0.91f, 0.86f, 0.18f);

        public bool Imperial { get => PlayerPrefs.GetString("gch.unit", "imperial") != "metric"; set => PlayerPrefs.SetString("gch.unit", value ? "imperial" : "metric"); }
        public bool DataOn { get => PlayerPrefs.GetInt("gch.data", 0) == 1; set { PlayerPrefs.SetInt("gch.data", value ? 1 : 0); ApplyData(); } }
        public DevicePanel Devices => devices;
        public string FpsText { get; private set; } = "";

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

            fade = Ui.Img(root, "Fade", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0)); fade.raycastTarget = false;

            // soft dark band behind the strip so the numbers read over bright gravel
            var shade = Ui.Img(root, "StripShade", new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(0, 300), Color.white);
            shade.sprite = Ui.VerticalFade(); shade.raycastTarget = false; shade.color = new Color(0, 0, 0, 0.55f);

            BuildStrip(root);
            BuildSpeed(root);
            BuildMap(root);
            BuildErg(root);

            // device status (data off): small pill top left
            var pill = Ui.Img(root, "Devices pill", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(35, -30), new Vector2(430, 46), new Color(0.047f, 0.055f, 0.047f, 0.55f));
            devPillGo = pill.gameObject;
            devPill = Ui.Label(pill.rectTransform, font, "", 17, Ink, new Vector2(16, -12), new Vector2(410, 26), TextAnchor.UpperLeft);
            var pb = pill.gameObject.AddComponent<Button>(); pb.targetGraphic = pill; pb.onClick.AddListener(() => devices.Toggle());

            // top centre: rep line, notes, banner
            rep = Ui.Label(root, font, "", 24, Ink, new Vector2(0, -30), new Vector2(760, 34), TextAnchor.UpperCenter, FontStyle.Bold, new Vector2(0.5f, 1));
            note = Ui.Label(root, font, "", 21, Ink, new Vector2(0, -70), new Vector2(760, 90), TextAnchor.UpperCenter, FontStyle.Normal, new Vector2(0.5f, 1));
            banner = Ui.Label(root, font, "", 42, Ink, new Vector2(0, 120), new Vector2(1100, 160), TextAnchor.MiddleCenter, FontStyle.Bold, new Vector2(0.5f, 0.5f));
            Ui.Shadow(note); Ui.Shadow(rep); Ui.Shadow(banner);

            menu = gameObject.AddComponent<PauseMenu>(); menu.Ctl = Ctl; menu.Hud = this; menu.Build(root, font);
            devices = gameObject.AddComponent<DevicePanel>(); devices.Ctl = Ctl; devices.Build(root, font);   // built last so it sits above the menu
            ApplyData();
        }

        // ---------------- bottom strip ----------------
        void BuildStrip(RectTransform root)
        {
            const float H = 136;
            var strip = new GameObject("Strip", typeof(RectTransform)).GetComponent<RectTransform>();
            strip.SetParent(root, false); strip.anchorMin = strip.anchorMax = new Vector2(0.5f, 0); strip.pivot = new Vector2(0.5f, 0);
            strip.anchoredPosition = new Vector2(0, 32); strip.sizeDelta = new Vector2(1220, H);

            var menuBtn = Ui.Button(strip, font, "MENU", "≡", new Vector2(0, 0), new Vector2(120, H), () => Ctl.OnButton("MENU"));
            var cells = Ui.Img(strip, "Cells", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(135, 0), new Vector2(950, H), Panel);
            var cr = cells.rectTransform; float x = 0;
            hr = Cell(cr, ref x, 175, "HEART", out _);
            powerCellBg = Ui.Img(cr, "PowerBg", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, 0), new Vector2(250, H), new Color(Amber.r, Amber.g, Amber.b, 0.12f));
            power = Cell(cr, ref x, 250, "POWER", out powerLabel, 84); power.color = AmberHi; powerLabel.color = Amber;
            powerSub = Ui.Label(cr, font, "", 14, Dim, new Vector2(x - 250, -115), new Vector2(250, 20), TextAnchor.UpperCenter);
            zoneBar = Ui.Img(cr, "Zone", new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(x - 250, 0), new Vector2(0, 6), Color.gray); zoneBar.raycastTarget = false;
            cad = Cell(cr, ref x, 162, "CADENCE", out _);
            dist = Cell(cr, ref x, 175, "DISTANCE", out distLabel);
            gain = Cell(cr, ref x, 188, "CLIMBED", out _, 76, false);

            var db = Ui.Button(strip, font, "DATA", "+", new Vector2(1100, 0), new Vector2(120, H), () => DataOn = !DataOn);
            dataBtnBg = db.bg; dataBtnText = db.icon;
        }

        Text Cell(RectTransform parent, ref float x, float w, string label, out Text labelText, int size = 76, bool divider = true)
        {
            labelText = Ui.Label(parent, font, label, 15, Dim, new Vector2(x, -16), new Vector2(w, 20), TextAnchor.UpperCenter);
            var v = Ui.Label(parent, font, "--", size, Ink, new Vector2(x, size > 80 ? -30 : -38), new Vector2(w, size + 8), TextAnchor.UpperCenter, FontStyle.Bold);
            x += w;
            if (divider) { var d = Ui.Img(parent, "Div", new Vector2(0, 0), new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(x, 0), new Vector2(1, 0), Line); d.raycastTarget = false; }
            return v;
        }

        // ---------------- speed + DATA stack, top right ----------------
        void BuildSpeed(RectTransform root)
        {
            var sp = Ui.Img(root, "Speed", new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-35, -30), new Vector2(288, 140), Panel);
            Ui.Label(sp.rectTransform, font, "SPEED", 15, Dim, new Vector2(-22, -16), new Vector2(240, 20), TextAnchor.UpperRight, FontStyle.Normal, new Vector2(1, 1));
            speed = Ui.Label(sp.rectTransform, font, "0.0", 90, Ink, new Vector2(-22, -34), new Vector2(270, 100), TextAnchor.UpperRight, FontStyle.Bold, new Vector2(1, 1));

            var st = Ui.Img(root, "Data", new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-35, -176), new Vector2(288, 5 * 64), Panel);
            dataStack = st.gameObject; var r = st.rectTransform;
            Text Row(int i, string label, out Text l)
            {
                if (i > 0) { var d = Ui.Img(r, "Div", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(0, -i * 64), new Vector2(0, 1), Line); d.raycastTarget = false; }
                l = Ui.Label(r, font, label, 14, Dim, new Vector2(20, -i * 64 - 25), new Vector2(130, 20), TextAnchor.UpperLeft);
                return Ui.Label(r, font, "", 42, Ink, new Vector2(-20, -i * 64 - 10), new Vector2(200, 50), TextAnchor.UpperRight, FontStyle.Bold, new Vector2(1, 1));
            }
            gradeV = Row(0, "GRADE", out _);
            gearV = Row(1, "GEAR", out var gearL);
            gearL.rectTransform.anchoredPosition = new Vector2(20, -64 - 6); gearL.rectTransform.sizeDelta = new Vector2(60, 20);
            // on-screen shifting for when a Click is missing: two big pads in the gear row
            Ui.Button(r, font, "Easier", "−", new Vector2(14, -64 - 26), new Vector2(64, 34), () => Ctl.OnButton("-"), 28);
            Ui.Button(r, font, "Harder", "+", new Vector2(84, -64 - 26), new Vector2(64, 34), () => Ctl.OnButton("+"), 28);
            timeV = Row(2, "RIDE TIME", out _);
            avgV = Row(3, "AVG POWER", out _);
            repV = Row(4, "CLIMB REP", out repL);
        }

        // ---------------- map + hills ahead, top left (DATA on) ----------------
        void BuildMap(RectTransform root)
        {
            var mp = Ui.Img(root, "Map", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(35, -30), new Vector2(412, 432), Panel);
            mapPanel = mp.gameObject; var r = mp.rectTransform;
            mapTitle = Ui.Label(r, font, "RAGING RIVER LOOP", 14, Dim, new Vector2(16, -14), new Vector2(380, 20), TextAnchor.UpperLeft);

            mapTex = new Texture2D(MapW, MapH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            mapBuf = new Color32[MapW * MapH];
            mapImg = new GameObject("Trace", typeof(RawImage)).GetComponent<RawImage>(); mapImg.transform.SetParent(r, false);
            mapImg.texture = mapTex; mapImg.raycastTarget = false;
            var mr = mapImg.rectTransform; mr.anchorMin = mr.anchorMax = new Vector2(0, 1); mr.pivot = new Vector2(0, 1); mr.anchoredPosition = new Vector2(26, -40); mr.sizeDelta = new Vector2(MapW, MapH);
            var ring = Ui.Img(mr, "Ring", new Vector2(0, 0), new Vector2(0, 0), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24, 24), new Color(0.09f, 0.08f, 0.05f, 1));
            ring.sprite = Ui.Disc(); ring.raycastTarget = false; ringRt = ring.rectTransform;   // dark ring behind the rider dot
            var dot = Ui.Img(mr, "Rider", new Vector2(0, 0), new Vector2(0, 0), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16, 16), Ink);
            dot.sprite = Ui.Disc(); riderDot = dot.rectTransform; dot.raycastTarget = false;

            Ui.Label(r, font, "AHEAD", 15, Dim, new Vector2(16, -252), new Vector2(120, 20), TextAnchor.UpperLeft);
            summitLine = Ui.Label(r, font, "", 15, Amber, new Vector2(116, -252), new Vector2(280, 20), TextAnchor.UpperRight);

            var pr = Ui.Img(r, "Profile", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -280), new Vector2(380, 100), new Color(0, 0, 0, 0));
            profRoot = pr.rectTransform; pr.raycastTarget = false;
            var baseLine = Ui.Img(profRoot, "Base", new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), Vector2.zero, new Vector2(0, 1), new Color(Ink.r, Ink.g, Ink.b, 0.3f)); baseLine.raycastTarget = false;
            profBars = new Image[ProfN]; float bw = 380f / ProfN;
            for (int i = 0; i < ProfN; i++) { profBars[i] = Ui.Img(profRoot, "B", new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(i * bw, 1), new Vector2(bw - 1, 10), Color.gray); profBars[i].raycastTarget = false; }

            string Sw(Color c) => "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">■</color>";
            Ui.Label(r, font, Sw(HillCol(-0.01)) + " DOWN   " + Sw(HillCol(0.01)) + " <3%   " + Sw(HillCol(0.04)) + " 3–6   " + Sw(HillCol(0.07)) + " 6–9   " + Sw(HillCol(0.1)) + " 9+",
                14, Dim, new Vector2(16, -394), new Vector2(390, 22), TextAnchor.UpperLeft);
        }
        RectTransform ringRt;

        // ---------------- ERG timeline above the strip ----------------
        void BuildErg(RectTransform root)
        {
            var ep = Ui.Img(root, "Workout", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 182), new Vector2(1220, 112), Panel);
            ergPanel = ep.gameObject; var r = ep.rectTransform;
            ergNow = Ui.Label(r, font, "", 30, Ink, new Vector2(18, -10), new Vector2(700, 40), TextAnchor.UpperLeft, FontStyle.Bold);
            ergNext = Ui.Label(r, font, "", 24, Ink, new Vector2(-18, -14), new Vector2(560, 34), TextAnchor.UpperRight, FontStyle.Normal, new Vector2(1, 1));
            ergTotal = Ui.Label(r, font, "", 13, Dim, new Vector2(-18, -40), new Vector2(400, 18), TextAnchor.UpperRight, FontStyle.Normal, new Vector2(1, 1));
            var b = Ui.Img(r, "Blocks", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -58), new Vector2(1184, 46), new Color(0, 0, 0, 0));
            ergBlocks = b.rectTransform; b.raycastTarget = false;
            var head = Ui.Img(ergBlocks, "Now", new Vector2(0, 0), new Vector2(0, 1), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4, 12), Ink);
            ergHead = head.rectTransform; head.raycastTarget = false;
            ergPanel.SetActive(false);
        }

        void RebuildErgBlocks()
        {
            ergBuilt = Workout;
            for (int i = ergBlocks.childCount - 1; i >= 0; i--) if (ergBlocks.GetChild(i) != ergHead) Destroy(ergBlocks.GetChild(i).gameObject);
            if (Workout == null) return;
            double T = Workout.Total, a = 0, top = 1;
            foreach (var bl in Workout.Blocks) top = Math.Max(top, bl.Watts);
            foreach (var bl in Workout.Blocks)
            {
                var im = Ui.Img(ergBlocks, "Block", new Vector2((float)(a / T), 0), new Vector2((float)((a + bl.Sec) / T), (float)(0.15 + 0.85 * bl.Watts / top)), new Vector2(0, 0), Vector2.zero, Vector2.zero, ZoneColor(bl.Watts / Ctl.Ride.Set.Ftp));
                im.rectTransform.offsetMin = Vector2.zero; im.rectTransform.offsetMax = new Vector2(-2, 0); im.raycastTarget = false;
                a += bl.Sec;
            }
            ergHead.SetAsLastSibling();
        }

        void ApplyData()
        {
            if (dataStack == null) return;
            bool on = DataOn;
            dataStack.SetActive(on); mapPanel.SetActive(on); devPillGo.SetActive(!on);
            dataBtnBg.color = on ? new Color(Amber.r, Amber.g, Amber.b, 0.25f) : Panel;
            dataBtnText.text = on ? "−" : "+"; dataBtnText.color = on ? AmberHi : Ink;
            mapAt = 0;
        }

        public void Note(string msg, float seconds) { note.text = msg.ToUpperInvariant(); noteUntil = seconds <= 0 ? float.MaxValue : Time.unscaledTime + seconds; }
        public void Banner(string msg, float seconds) { banner.text = msg; bannerUntil = Time.unscaledTime + seconds; }
        public void Fade() { fadeA = 1; }

        static readonly float[] ZoneTop = { 0.55f, 0.75f, 0.9f, 1.05f, 1.2f, 9f };
        static readonly Color[] ZoneCol = { new Color(0.54f, 0.56f, 0.58f), new Color(0.31f, 0.53f, 0.78f), new Color(0.31f, 0.61f, 0.37f), new Color(0.95f, 0.64f, 0.23f), new Color(0.92f, 0.45f, 0.22f), new Color(0.88f, 0.28f, 0.30f) };
        public static Color ZoneColor(double ratio) { int z = 0; while (z < 5 && ratio >= ZoneTop[z]) z++; return ZoneCol[z]; }
        public static Color HillCol(double g) => g < 0 ? new Color(0.43f, 0.45f, 0.47f) : g < 0.03 ? new Color(0.31f, 0.61f, 0.37f) : g < 0.06 ? new Color(0.89f, 0.76f, 0.29f) : g < 0.09 ? new Color(0.94f, 0.54f, 0.17f) : new Color(0.85f, 0.21f, 0.24f);
        public static string Clock(double t) { int s = (int)t, h = s / 3600, m = s / 60 % 60; s %= 60; return h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m}:{s:00}"; }
        static string U(string unit, int size = 22) => $"<size={size}> {unit}</size>";
        static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        float lastUpdate, fpsStart, fpsWorst; int fpsFrames; readonly FrameTiming[] ft = new FrameTiming[1];
        void Update()
        {
            if (Ctl == null || Ctl.Ride == null) return;
            if (Time.unscaledTime > noteUntil) note.text = "";
            if (Time.unscaledTime > bannerUntil) banner.text = "";
            if (fadeA > 0) { fadeA = Mathf.Max(0, fadeA - Time.unscaledDeltaTime / 1.4f); fade.color = new Color(0, 0, 0, fadeA); }
            fpsFrames++; fpsWorst = Mathf.Max(fpsWorst, Time.unscaledDeltaTime);
            if (Time.unscaledTime - fpsStart >= 1f) { float span = Time.unscaledTime - fpsStart; FrameTimingManager.CaptureFrameTimings(); string work = FrameTimingManager.GetLatestTimings(1, ft) > 0 ? $"   CPU {ft[0].cpuMainThreadFrameTime:0} GPU {ft[0].gpuFrameTime:0}" : ""; FpsText = $"{fpsFrames / span:0} FPS   SLOWEST {fpsWorst * 1000:0} MS{work}{(Ctl.Res ? $"   RES {Ctl.Res.Scale * 100:0}%" : "")}"; fpsFrames = 0; fpsWorst = 0; fpsStart = Time.unscaledTime; }
            if (Time.unscaledTime - lastUpdate < 0.1f) return;   // 10 Hz text refresh is plenty and saves the tablet's CPU
            lastUpdate = Time.unscaledTime;

            var R = Ctl.Ride; var S = Ctl.Sensors; bool imp = Imperial;
            menu.SetOpen(R.paused);

            // ---- strip ----
            int P = (int)Math.Round(R.dispPower);
            Ui.Fit(power, P + U("W", 26), 84);
            var zc = ZoneColor(P / R.Set.Ftp); zoneBar.color = zc;
            zoneBar.rectTransform.sizeDelta = new Vector2(250 * Mathf.Clamp01((float)(P / (R.Set.Ftp * 1.5))), 6);
            int bpm = S.HrLive ? S.Bpm : (int)Math.Round(R.hr); Ui.Fit(hr, bpm + U(S.HrLive ? "BPM" : "SIM", 20), 76);
            Ui.Fit(cad, (R.cad < 5 ? "0" : Math.Round(R.cad).ToString()) + U("RPM", 20), 76);
            Ui.Fit(gain, imp ? Math.Round(R.gain * 3.28084).ToString("#,0") + U("FT", 20) : Math.Round(R.gain).ToString("#,0") + U("M", 20), 76);

            int bi = -1; double into = 0;
            if (Workout != null) bi = Workout.IndexAt(R.time - Workout.Start, out into);
            if (bi >= 0)
            {
                var B = Workout.Blocks[bi];
                distLabel.text = "BLOCK LEFT"; distLabel.color = Amber; dist.color = AmberHi;
                Ui.Fit(dist, Clock(B.Sec - into), 76);
                powerSub.text = "TARGET " + Math.Round(B.Watts);
            }
            else
            {
                distLabel.text = "DISTANCE"; distLabel.color = Dim; dist.color = Ink;
                Ui.Fit(dist, imp ? (R.dist / 1609.344).ToString("0.00") + U("MI", 20) : (R.dist / 1000).ToString("0.00") + U("KM", 20), 76);
                powerSub.text = S.GearsActive ? "GEAR " + S.GearText : R.live ? "" : R.auto ? "AUTO RIDER" : "TARGET " + Math.Round(R.target);
            }

            // ---- speed + data ----
            Ui.Fit(speed, (imp ? R.v * 2.2369363 : R.v * 3.6).ToString("0.0") + U(imp ? "MPH" : "KM/H", 24), 90);
            if (DataOn)
            {
                double gg = R.grade * 100; gradeV.text = (gg >= 0 ? "" : "−") + Math.Abs(gg).ToString("0.0") + U("%", 18); gradeV.color = Color.Lerp(Ink, HillCol(R.grade), 0.6f);
                gearV.text = S.GearsActive ? (S.Gear + 1) + U("/ " + S.GearText.Split('/')[1], 18) : R.live ? "--" : Math.Round(R.target) + U("W", 18);
                timeV.text = Clock(R.time);
                avgV.text = (R.time > 1 ? Math.Round(R.workJ / R.time) : 0) + U("W", 18);
                if (R.Set.ClimbReps) { repL.text = "REP " + R.RepN; repV.text = Clock(R.time - R.RepStart); }
                else { repL.text = "LOOP"; repV.text = Math.Round(R.s / R.Track.L * 100) + U("%", 18); }
                if (Time.unscaledTime >= mapAt) { mapAt = Time.unscaledTime + 1f; DrawMap(R, imp); }
            }
            else
            {
                int n = S.LiveCount; bool busy = S.AnySearching;
                string Dot(int st) => "<color=" + (st == 3 ? Hex(Green) : st == 1 ? Hex(Amber) : Hex(new Color(0.55f, 0.55f, 0.52f))) + ">●</color>";
                devPill.text = Dot(Code(S.TrainerRow().st)) + " TRAINER   " + Dot(Code(S.ClickRow(-1).st)) + " CLICK L   " + Dot(Code(S.ClickRow(1).st)) + " CLICK R   " + Dot(Code(S.HrRow().st)) + " HR"
                    + (S.ScanStuck ? "   <color=#E5484D>BT STUCK</color>" : busy && n < 4 ? "   SEARCHING" : "");
            }

            // ---- climb reps line (top centre) ----
            rep.text = R.Set.ClimbReps && !DataOn ? $"REP {R.RepN}   {Clock(R.time - R.RepStart)}" + (R.RepBest > 0 ? $"   BEST {Clock(R.RepBest)}" : "") + (R.RepSkip ? "   (JUMPED, NOT TIMED)" : "") : "";

            // ---- ERG timeline ----
            if (Workout != ergBuilt) RebuildErgBlocks();
            ergPanel.SetActive(Workout != null);
            if (Workout != null)
            {
                double t = R.time - Workout.Start, T = Workout.Total;
                if (bi >= 0)
                {
                    var B = Workout.Blocks[bi];
                    ergNow.text = $"<size=15><color={Hex(Dim)}>NOW   </color></size>{B.Name} · <color={Hex(AmberHi)}>{Math.Round(B.Watts)} W</color>";
                    ergNext.text = bi + 1 < Workout.Blocks.Count ? $"<size=15><color={Hex(Dim)}>NEXT   </color></size>{Workout.Blocks[bi + 1].Name} {Clock(Workout.Blocks[bi + 1].Sec)} · {Math.Round(Workout.Blocks[bi + 1].Watts)} W" : "<size=15>LAST BLOCK</size>";
                }
                else { ergNow.text = "WORKOUT DONE"; ergNext.text = ""; }
                ergTotal.text = Workout.Name + "   ·   " + Clock(Math.Max(0, T - t)) + " TO GO";
                float f = Mathf.Clamp01((float)(t / T));
                ergHead.anchorMin = new Vector2(f, 0); ergHead.anchorMax = new Vector2(f, 1); ergHead.offsetMin = new Vector2(-2, -5); ergHead.offsetMax = new Vector2(2, 5);
            }
        }

        // SensorHub.Dev as a small int for colouring: 3 live, 1 busy, 0 off/not found
        static int Code(Sensors.SensorHub.Dev st) => st == Sensors.SensorHub.Dev.Live ? 3 : st == Sensors.SensorHub.Dev.Searching || st == Sensors.SensorHub.Dev.Connecting || st == Sensors.SensorHub.Dev.Reconnecting ? 1 : 0;

        // ---------------- map drawing ----------------
        double mx0, mz0, mScale; bool mapFit;
        void FitMap(Track T)
        {
            double x0 = 1e9, x1 = -1e9, z0 = 1e9, z1 = -1e9;
            for (int i = 0; i < T.NT; i++) { x0 = Math.Min(x0, T.TX[i]); x1 = Math.Max(x1, T.TX[i]); z0 = Math.Min(z0, T.TZ[i]); z1 = Math.Max(z1, T.TZ[i]); }
            const double pad = 14;
            mScale = Math.Min((MapW - 2 * pad) / (x1 - x0), (MapH - 2 * pad) / (z1 - z0));
            mx0 = (x0 + x1) / 2; mz0 = (z0 + z1) / 2; mapFit = true;
        }
        // browser frame: Unity z = -browser z, so north (Unity +z) is browser -z: draw -z upward
        Vector2 MapPx(double x, double z) => new Vector2((float)(MapW / 2 + (x - mx0) * mScale), (float)(MapH / 2 - (z - mz0) * mScale));

        void DrawMap(RidePhysics R, bool imp)
        {
            var T = R.Track; if (!mapFit) FitMap(T);
            var clear = new Color32(0, 0, 0, 0); for (int i = 0; i < mapBuf.Length; i++) mapBuf[i] = clear;
            double aheadM = R.Set.ClimbReps ? Math.Max(400, T.ClimbEnd - R.s) : 2000;
            var dim = (Color32)new Color(Ink.r, Ink.g, Ink.b, 0.38f);
            // two passes so the coloured stretch ahead always draws over the grey loop
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < T.NT; i++)
                {
                    double d = T.WrapS(i * T.DS - R.s); bool ahead = d <= aheadM;
                    if ((pass == 1) != ahead) continue;
                    var p = MapPx(T.TX[i], T.TZ[i]);
                    Stamp((int)p.x, (int)p.y, ahead ? 3 : 2, ahead ? (Color32)HillCol(T.TG[i]) : dim);
                }
            mapTex.SetPixels32(mapBuf); mapTex.Apply(false);
            var a = T.At(R.s); var rp = MapPx(a.x, a.z);
            riderDot.anchoredPosition = rp; ringRt.anchoredPosition = rp;

            // hills ahead: ProfN bars over the same stretch, height = elevation, colour = grade
            double h0 = 1e9, h1 = -1e9; var hs = new double[ProfN]; var gs = new double[ProfN];
            for (int i = 0; i < ProfN; i++)
            {
                double s0 = R.s + aheadM * i / ProfN, s1 = R.s + aheadM * (i + 1) / ProfN;
                double ha = T.ArrAt(T.TH, s0), hb = T.ArrAt(T.TH, s1);
                hs[i] = (ha + hb) / 2; gs[i] = (hb - ha) / (s1 - s0);
                h0 = Math.Min(h0, hs[i]); h1 = Math.Max(h1, hs[i]);
            }
            double span = Math.Max(15, h1 - h0);
            for (int i = 0; i < ProfN; i++) { profBars[i].rectTransform.sizeDelta = new Vector2(profBars[i].rectTransform.sizeDelta.x, (float)(10 + (hs[i] - h0) / span * 86)); profBars[i].color = HillCol(gs[i]); }

            if (R.Set.ClimbReps)
            {
                double left = Math.Max(0, T.ClimbEnd - R.s), up = Math.Max(0, T.ArrAt(T.TH, T.ClimbEnd) - T.ArrAt(T.TH, R.s));
                summitLine.text = "SUMMIT " + (imp ? (left / 1609.344).ToString("0.00") + " MI · +" + Math.Round(up * 3.28084).ToString("#,0") + " FT" : (left / 1000).ToString("0.00") + " KM · +" + Math.Round(up) + " M");
            }
            else summitLine.text = "NEXT " + (imp ? "1.24 MI" : "2 KM") + "   ·   " + (imp ? (R.s / 1609.344).ToString("0.00") + " / " + (T.L / 1609.344).ToString("0.00") + " MI" : (R.s / 1000).ToString("0.00") + " / " + (T.L / 1000).ToString("0.00") + " KM");
        }

        void Stamp(int cx, int cy, int rad, Color32 c)
        {
            for (int y = cy - rad; y <= cy + rad; y++)
            {
                if (y < 0 || y >= MapH) continue;
                for (int x = cx - rad; x <= cx + rad; x++)
                {
                    if (x < 0 || x >= MapW) continue;
                    int dx = x - cx, dy = y - cy; if (dx * dx + dy * dy > rad * rad + 1) continue;
                    mapBuf[y * MapW + x] = c;
                }
            }
        }
    }
}
