// Pause menu: opens whenever the ride is paused (MENU on the strip, or Space). Replaces the old right-hand button column:
// a big RESUME, then Devices, Climb reps / Full loop, Sound, Units, Graphics and Back to start. The ride so far and the
// debug readouts (frame rate, trainer, Bluetooth log) live here now instead of on the ride screen.
using System;
using UnityEngine;
using UnityEngine.UI;

namespace GCH
{
    public sealed class PauseMenu : MonoBehaviour
    {
        public RideController Ctl; public Hud Hud;
        Font font; GameObject root;
        Text sub, summary, debug;
        Ui.Btn devB, modeB, soundB, unitsB, gfxB, startB, ergB;
        float refreshAt;

        public bool IsOpen => root != null && root.activeSelf;

        public void Build(RectTransform canvas, Font f)
        {
            font = f;
            root = new GameObject("Pause menu", typeof(RectTransform));
            var rt = (RectTransform)root.transform; rt.SetParent(canvas, false); Ui.Fill(rt, Vector2.zero, Vector2.one);
            var shade = Ui.Img(rt, "Shade", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Vector2.zero, new Color(0.03f, 0.04f, 0.03f, 0.88f));
            shade.raycastTarget = true;   // swallow taps so nothing behind the menu reacts

            const float L = 70, W = 820;
            Ui.Label(rt, font, "PAUSED", 80, Hud.Ink, new Vector2(L, -56), new Vector2(600, 90), TextAnchor.UpperLeft, FontStyle.Bold);
            sub = Ui.Label(rt, font, "", 17, Hud.Green, new Vector2(L + 4, -150), new Vector2(W, 24), TextAnchor.UpperLeft);

            var resume = Ui.Button(rt, font, "", "RESUME RIDE", new Vector2(L, -190), new Vector2(W, 150), () => Ctl.OnButton("RESUME"), 54);
            resume.bg.color = Hud.Amber; resume.icon.color = new Color(0.09f, 0.08f, 0.05f); Ui.Fill(resume.icon.rectTransform, Vector2.zero, Vector2.one);
            if (resume.caption != null) resume.caption.gameObject.SetActive(false);

            float gw = (W - 2 * 17) / 3f, gh = 135;
            Ui.Btn G(int i, string title, Action act)
            {
                var b = Ui.Button(rt, font, "", title, new Vector2(L + (i % 3) * (gw + 17), -360 - (i / 3) * (gh + 17)), new Vector2(gw, gh), () => act(), 32);
                b.caption.fontSize = 15; b.caption.color = Hud.Dim; return b;
            }
            devB = G(0, "DEVICES", () => Hud.Devices.Show());
            modeB = G(1, "CLIMB REPS", () => Ctl.OnButton("MODE"));
            soundB = G(2, "SOUND", () => Ctl.OnButton("SOUND"));
            unitsB = G(3, "UNITS", () => Ctl.OnButton("UNITS"));
            gfxB = G(4, "GRAPHICS", () => Ctl.OnButton("QUALITY"));
            startB = G(5, "BACK TO START", () => Ctl.OnButton("RESTART"));
            startB.caption.text = "BOTTOM OF THE CLIMB";

            const float RX = 950, RW = 580;
            var box = Ui.Img(rt, "Summary", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(RX, -64), new Vector2(RW, 230), new Color(0.07f, 0.08f, 0.07f, 0.96f));   // opaque: the speed panel sits behind it
            Ui.Label(box.rectTransform, font, "RIDE SO FAR", 15, Hud.Dim, new Vector2(22, -18), new Vector2(400, 20), TextAnchor.UpperLeft);
            summary = Ui.Label(box.rectTransform, font, "", 30, Hud.Ink, new Vector2(22, -48), new Vector2(RW - 44, 170), TextAnchor.UpperLeft, FontStyle.Bold);
            summary.lineSpacing = 1.15f;

            var dbg = Ui.Img(rt, "Debug", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(RX, -312), new Vector2(RW, 380), new Color(0.07f, 0.08f, 0.07f, 0.96f));
            Ui.Label(dbg.rectTransform, font, "DEBUG", 15, Hud.Dim, new Vector2(22, -18), new Vector2(400, 20), TextAnchor.UpperLeft);
            debug = Ui.Label(dbg.rectTransform, font, "", 15, new Color(0.71f, 0.70f, 0.66f), new Vector2(22, -46), new Vector2(RW - 44, 320), TextAnchor.UpperLeft);
            // until intervals.icu import exists: show a sample Sweet Spot workout on the HUD (display only, no trainer ERG yet)
            ergB = Ui.Button(dbg.rectTransform, font, "", "ERG PREVIEW", new Vector2(RW - 214, -8), new Vector2(200, 48), () => Ctl.OnButton("ERGDEMO"), 17);

            root.SetActive(false);
        }

        public void SetOpen(bool open)
        {
            if (root == null || root.activeSelf == open) return;
            root.SetActive(open);
            if (open) { refreshAt = 0; Refresh(); }
            else if (Hud.Devices != null && Hud.Devices.IsOpen) Hud.Devices.Hide();
        }

        void Update() { if (IsOpen && Time.unscaledTime >= refreshAt) Refresh(); }

        void Refresh()
        {
            refreshAt = Time.unscaledTime + 0.25f;
            if (Ctl == null || Ctl.Ride == null) return;
            var R = Ctl.Ride; var S = Ctl.Sensors; bool imp = Hud.Imperial;
            sub.text = S.TrainerConnected || S.FakeTrainer ? "● TRAINER IS FLAT WHILE PAUSED" : "● NO TRAINER CONNECTED";
            sub.color = S.TrainerConnected || S.FakeTrainer ? Hud.Green : Hud.Dim;

            int n = S.LiveCount;
            devB.caption.text = S.ScanStuck ? "BLUETOOTH STUCK" : S.AnySearching ? "SEARCHING..." : n + " OF 4 CONNECTED";
            devB.caption.color = n == 4 ? Hud.Green : S.AnySearching ? Hud.Amber : Hud.Dim;
            modeB.icon.text = R.Set.ClimbReps ? "CLIMB REPS" : "FULL LOOP";
            modeB.caption.text = R.Set.ClimbReps ? "TAP FOR FULL LOOP" : "TAP FOR CLIMB REPS";
            soundB.caption.text = Ctl.Audio != null && Ctl.Audio.On ? "ON" : "OFF";
            unitsB.caption.text = imp ? "IMPERIAL · TAP FOR METRIC" : "METRIC · TAP FOR IMPERIAL";
            gfxB.caption.text = Ctl.Tablet ? "TABLET · TAP FOR HIGH" : "HIGH · TAP FOR TABLET";
            ergB.icon.text = Hud.Workout != null ? "ERG PREVIEW OFF" : "ERG PREVIEW";

            string d = imp ? (R.dist / 1609.344).ToString("0.00") + " mi" : (R.dist / 1000).ToString("0.00") + " km";
            string g = imp ? Math.Round(R.gain * 3.28084).ToString("#,0") + " ft" : Math.Round(R.gain).ToString("#,0") + " m";
            string avg = (R.time > 1 ? Math.Round(R.workJ / R.time) : 0) + " W";
            summary.text = $"{Hud.Clock(R.time)}   ·   {d}\n{avg} avg   ·   {g} climbed" + (R.RepBest > 0 ? $"\nbest rep {Hud.Clock(R.RepBest)}" : "");

            var sb = new System.Text.StringBuilder();
            sb.AppendLine(Hud.FpsText);
            sb.AppendLine((R.live ? (S.FakeTrainer ? "FAKE TRAINER" : S.TrainerName.ToUpperInvariant()) : "SIM RIDER") + (S.GearsActive ? "   GEAR " + S.GearText : "") + $"   AUTOGAIN {S.AutoGain:0.00}   FEEL {S.Feel * 100:0}%");
            sb.AppendLine($"GRADE {R.grade * 100:0.0}%   SPEED {R.v:0.0} M/S   {R.Track.SurfaceName(R.s)}   CLICK PRESSES {S.Presses} (DUPES {S.DupesIgnored})");
            sb.AppendLine();
            var L = S.Log; for (int i = Math.Max(0, L.Count - 9); i < L.Count; i++) sb.AppendLine(L[i]);
            debug.text = sb.ToString();
        }
    }
}
