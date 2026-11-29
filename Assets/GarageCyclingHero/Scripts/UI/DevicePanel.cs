// The Devices panel: one place to connect the trainer, both Zwift Clicks and the heart rate strap.
// Opening it searches for everything that is missing, all at once. Each row is one big tap target
// (sweaty hands): tap a missing device to look for it again; tap a connected one twice to disconnect it.
using GCH.Sensors;
using UnityEngine;
using UnityEngine.UI;

namespace GCH
{
    public sealed class DevicePanel : MonoBehaviour
    {
        public RideController Ctl;
        SensorHub S => Ctl.Sensors;
        Font font; GameObject root;
        Text footer;
        float refreshAt, confirmUntil; string confirmId;

        sealed class RowUi { public string id, kind, title; public Image bg, bar; public Text name, status, hint; }
        RowUi[] rows;

        static readonly Color Ink = new Color(0.93f, 0.91f, 0.86f), Dim = new Color(0.70f, 0.68f, 0.63f);
        static readonly Color PanelCol = new Color(0.04f, 0.04f, 0.035f, 0.90f), RowCol = new Color(0.12f, 0.115f, 0.10f, 0.85f), RowConfirm = new Color(0.30f, 0.12f, 0.10f, 0.92f);
        static readonly Color Green = new Color(0.40f, 0.72f, 0.38f), Amber = new Color(0.92f, 0.78f, 0.30f), Red = new Color(0.88f, 0.30f, 0.28f), Grey = new Color(0.45f, 0.45f, 0.42f);

        public bool IsOpen => root != null && root.activeSelf;

        public void Build(RectTransform canvas, Font f)
        {
            font = f;
            root = new GameObject("Devices", typeof(RectTransform));
            var rt = (RectTransform)root.transform; rt.SetParent(canvas, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            // full-screen shade behind the panel: tapping outside the panel closes it
            var shade = Img(rt, "Shade", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0.45f));
            var sb = shade.gameObject.AddComponent<Button>(); sb.transition = Selectable.Transition.None; sb.onClick.AddListener(Hide);

            const float W = 840, H = 680, M = 24;
            var p = Img(rt, "Panel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, H), PanelCol);
            p.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            var pr = p.rectTransform;
            Label(pr, "DEVICES", 34, Ink, new Vector2(M, -20), new Vector2(400, 40), TextAnchor.UpperLeft, FontStyle.Bold);
            Label(pr, "ALL SEARCH AT ONCE  ·  TAP A ROW TO TRY IT AGAIN", 16, Dim, new Vector2(M, -62), new Vector2(560, 22), TextAnchor.UpperLeft);
            Btn(pr, "CLOSE", new Vector2(W - M - 170, -16), new Vector2(170, 70), Hide);

            string[,] def = { { "trainer", "trainer", "TRAINER" }, { "clickL", "click", "LEFT CLICK" }, { "clickR", "click", "RIGHT CLICK" }, { "hr", "hr", "HEART RATE" } };
            rows = new RowUi[4];
            for (int i = 0; i < 4; i++)
            {
                var r = new RowUi { id = def[i, 0], kind = def[i, 1], title = def[i, 2] };
                float y = -100 - i * 112;
                r.bg = Img(pr, "Row " + r.id, new Vector2(0, 1), new Vector2(0, 1), new Vector2(M, y), new Vector2(W - 2 * M, 100), RowCol);
                var rr = r.bg.rectTransform;
                r.bar = Img(rr, "Bar", new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(12, 0), Grey);
                r.bar.raycastTarget = false;
                Label(rr, r.title, 30, Ink, new Vector2(30, -14), new Vector2(300, 36), TextAnchor.UpperLeft, FontStyle.Bold);
                r.name = Label(rr, "", 16, Dim, new Vector2(30, -58), new Vector2(330, 40), TextAnchor.UpperLeft);
                r.status = Label(rr, "", 26, Ink, new Vector2(-22, -14), new Vector2(420, 34), TextAnchor.UpperRight, FontStyle.Bold, new Vector2(1, 1));
                r.hint = Label(rr, "", 16, Dim, new Vector2(-22, -56), new Vector2(430, 40), TextAnchor.UpperRight, FontStyle.Normal, new Vector2(1, 1));
                var b = r.bg.gameObject.AddComponent<Button>(); b.targetGraphic = r.bg;
                string id = r.id; b.onClick.AddListener(() => OnRow(id));
                rows[i] = r;
            }

            Btn(pr, "SEARCH AGAIN", new Vector2(M, -H + M + 76), new Vector2(260, 76), () => { confirmId = null; S.ConnectAll(); Refresh(); });
            footer = Label(pr, "", 16, Dim, new Vector2(M + 280, -H + M + 70), new Vector2(W - 2 * M - 280, 70), TextAnchor.MiddleLeft);
            root.SetActive(false);
        }

        public void Toggle() { if (IsOpen) Hide(); else Show(); }

        public void Show()
        {
            root.SetActive(true); root.transform.SetAsLastSibling(); confirmId = null;
            // anything missing and nothing already looking: start looking for all of it
            if (S.LiveCount < 4 && !S.AnySearching) S.ConnectAll();
            Refresh();
        }

        public void Hide() { if (root != null) root.SetActive(false); confirmId = null; }

        SensorHub.Row RowFor(string id) => id == "trainer" ? S.TrainerRow() : id == "hr" ? S.HrRow() : S.ClickRow(id == "clickL" ? -1 : 1);

        void OnRow(string id)
        {
            var r = RowFor(id); string kind = id.StartsWith("click") ? "click" : id;
            if (r.st == SensorHub.Dev.Live || r.st == SensorHub.Dev.Reconnecting)
            {
                // a stray tap must not drop the trainer mid-ride: disconnecting takes a second tap
                if (confirmId == id && Time.unscaledTime < confirmUntil) { confirmId = null; S.Drop(id); }
                else { confirmId = id; confirmUntil = Time.unscaledTime + 3f; }
            }
            else { confirmId = null; S.Retry(kind); }
            Refresh();
        }

        void Update()
        {
            if (!IsOpen || Ctl == null || Ctl.Sensors == null) return;
            if (confirmId != null && Time.unscaledTime >= confirmUntil) { confirmId = null; Refresh(); }
            if (Time.unscaledTime >= refreshAt) Refresh();
            // searching rows pulse gently
            float pulse = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f));
            foreach (var r in rows) if (IsBusy(r)) { var c = r.bar.color; c.a = pulse; r.bar.color = c; }
        }

        readonly System.Collections.Generic.Dictionary<string, SensorHub.Dev> lastSt = new System.Collections.Generic.Dictionary<string, SensorHub.Dev>();
        bool IsBusy(RowUi r) => lastSt.TryGetValue(r.id, out var st) && (st == SensorHub.Dev.Searching || st == SensorHub.Dev.Connecting || st == SensorHub.Dev.Reconnecting);

        void Refresh()
        {
            refreshAt = Time.unscaledTime + 0.25f;
            if (rows == null || Ctl == null || Ctl.Sensors == null) return;
            foreach (var u in rows)
            {
                var r = RowFor(u.id); lastSt[u.id] = r.st;
                bool confirm = confirmId == u.id;
                u.name.text = r.name ?? "";
                switch (r.st)
                {
                    case SensorHub.Dev.Live: u.status.text = "CONNECTED"; u.bar.color = Green; break;
                    case SensorHub.Dev.Searching: u.status.text = "SEARCHING  " + S.SearchLeft(u.kind) + "s"; u.bar.color = Amber; break;
                    case SensorHub.Dev.Connecting: u.status.text = "CONNECTING..."; u.bar.color = Amber; break;
                    case SensorHub.Dev.Reconnecting: u.status.text = "RECONNECTING..."; u.bar.color = Amber; break;
                    case SensorHub.Dev.NotFound: u.status.text = "NOT FOUND"; u.bar.color = Red; break;
                    default: u.status.text = "NOT CONNECTED"; u.bar.color = Grey; break;
                }
                string d = r.detail ?? "";
                u.hint.text = confirm ? "TAP AGAIN TO DISCONNECT"
                    : r.st == SensorHub.Dev.NotFound ? "TAP TO RETRY" + (d != "" ? "  ·  " + d : "")
                    : r.st == SensorHub.Dev.Off ? (d != "" ? d : "TAP TO SEARCH")
                    : d;
                u.hint.color = confirm ? Ink : Dim;
                u.bg.color = confirm ? RowConfirm : RowCol;
            }
            footer.text = S.ScanStuck ? "BLUETOOTH SEARCH IS STUCK. SWIPE DOWN, TURN BLUETOOTH OFF AND BACK ON, THEN TAP SEARCH AGAIN."
                : S.LiveCount == 4 ? "ALL CONNECTED. RIDE ON."
                : S.AnySearching ? "PEDAL TO WAKE THE TRAINER  ·  WEAR THE STRAP  ·  PRESS EACH CLICK. CLOSE ZWIFT SO NOTHING ELSE HOLDS THEM."
                : "TAP SEARCH AGAIN, OR TAP ONE ROW TO LOOK FOR JUST THAT DEVICE.";
        }

        // ---------------- small uGUI helpers (same style as Hud) ----------------
        void Btn(RectTransform parent, string label, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onTap)
        {
            var im = Img(parent, "Btn " + label, new Vector2(0, 1), new Vector2(0, 1), pos, size, new Color(0.16f, 0.155f, 0.14f, 0.95f));
            var t = Label(im.rectTransform, label, 22, Ink, Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.anchorMin = Vector2.zero; t.rectTransform.anchorMax = Vector2.one; t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            var b = im.gameObject.AddComponent<Button>(); b.targetGraphic = im; b.onClick.AddListener(onTap);
        }

        static Image Img(RectTransform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Color c)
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
    }
}
