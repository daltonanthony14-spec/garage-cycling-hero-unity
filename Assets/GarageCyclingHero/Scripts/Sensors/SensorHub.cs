// Trainer (FTMS, or Cycling Power as a read-only fallback), heart rate strap and up to two Zwift Clicks.
// On the tablet this talks to the Android plugin. In the editor a fake feed stands in:
//   T  toggle a fake trainer (power = target, use - / + or the arrow keys)    H  toggle a fake heart rate
//   [  fake Click press, code 0x40 (easier)    ]  fake Click press, code 0x10 (harder)
// Each fake press is sent by BOTH fake units 40 ms apart, to prove duplicate presses are ignored.
using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace GCH.Sensors
{
    public sealed class SensorHub : MonoBehaviour, IBleEvents
    {
        public RidePhysics Ride;
        public event Action<string, float> Note;      // message, seconds
        public event Action Shifted;                  // for the shift tick sound

        readonly BleBackend ble = new BleBackend();

        // trainer
        public string TrainerAddr, TrainerName = "", TrainerKind = "";
        public bool TrainerReady, SimOk, ResOk; int resMax = 100;
        public double? TrainerW, TrainerCad, TrainerKph; double trainerAt;
        int pendingOp = -1; double pendingAt; int trainerTries; TrainerMath.Target? sent; double sentAt;
        readonly CyclingPower cps = new CyclingPower();
        public bool GearsOn = true; public double Feel = 1; public int Gear;
        // heart rate
        public string HrAddr; public int Bpm; double hrAt; int hrTries;
        // clicks
        readonly List<string> clickAddrs = new List<string>(); readonly Dictionary<string, long> clickBits = new Dictionary<string, long>();
        readonly Dictionary<string, int> clickTries = new Dictionary<string, int>();
        public readonly ClickShifter Clicks = new ClickShifter(); public int Presses, DupesIgnored;
        public int ClickCount => clickAddrs.Count;
        public bool HrLive => Bpm > 0 && Time.realtimeSinceStartup - hrAt < 5;
        public bool TrainerConnected => TrainerAddr != null;
        public readonly List<string> Log = new List<string>();

        // fake devices (editor)
        public bool FakeTrainer, FakeHr;

        double[] Gears => Ride != null && Ride.Mtb ? TrainerMath.GearsMtb : TrainerMath.GearsGravel;
        double Circ => Ride != null && Ride.Mtb ? TrainerMath.CircMtb : TrainerMath.CircGravel;
        public bool GearsActive => (TrainerConnected || FakeTrainer) && GearsOn;
        public string GearText => (Gear + 1) + "/" + Gears.Length;

        void Awake()
        {
            ble.Init();
            Gear = Mathf.Clamp(PlayerPrefs.GetInt("gch.gear", 5), 0, 11);
            GearsOn = PlayerPrefs.GetInt("gch.gears", 1) == 1;
            Feel = PlayerPrefs.GetFloat("gch.feel", 1);
            Clicks.Swap = PlayerPrefs.GetInt("gch.swap", 0) == 1;
            InvokeRepeating(nameof(TickSecond), 1, 1);
        }

        void Say(string m, float s = 6) { Note?.Invoke(m, s); AddLog(m); }
        void AddLog(string m) { Debug.Log("GCH BLE: " + m); Log.Add(DateTime.Now.ToString("HH:mm:ss ") + m); if (Log.Count > 60) Log.RemoveAt(0); }

        void Update()
        {
            ble.Pump(this);
            double now = Time.realtimeSinceStartup;
            if (FakeTrainer && Ride != null)
            {
                TrainerW = Ride.user; TrainerCad = 85; TrainerKph = Ride.v * 3.6; trainerAt = now;
                Ride.FeedPower(TrainerW.Value, TrainerCad, now);
            }
            if (FakeHr) { Bpm = (int)(118 + 22 * Math.Sin(now * 0.05) + (Ride != null ? Ride.dispPower * 0.05 : 0)); hrAt = now; }
            if (pendingOp >= 0 && now - pendingAt > 3) { AddLog("trainer did not answer op 0x" + pendingOp.ToString("x")); pendingOp = -1; }
            if (Ride != null) Ride.TrainerConnected = TrainerConnected || FakeTrainer;
            EditorKeys();
        }

        // ---------------- buttons ----------------
        public void ToggleTrainer()
        {
            if (!ble.Available) { FakeTrainer = !FakeTrainer; if (!FakeTrainer) Ride?.DropExternal(); Say(FakeTrainer ? "Fake trainer on (editor). Gears and Clicks now shift." : "Fake trainer off. Back to the simulated rider."); return; }
            if (TrainerConnected) { ble.Disconnect(TrainerAddr); TrainerAddr = null; TrainerReady = false; Ride?.DropExternal(); Say("Trainer disconnected. Back to the simulated rider."); return; }
            if (!EnsurePermissions()) return;
            Say("Looking for the trainer. Pedal a few strokes to wake it, and close Zwift or the JetBlack app.", 12);
            ble.Scan("trainer", Uuids.FTMS + "," + Uuids.CPS, null, -1);
        }

        public void ToggleHr()
        {
            if (!ble.Available) { FakeHr = !FakeHr; if (!FakeHr) Bpm = 0; Say(FakeHr ? "Fake heart rate on (editor)." : "Fake heart rate off."); return; }
            if (HrAddr != null) { ble.Disconnect(HrAddr); HrAddr = null; Bpm = 0; Say("Heart rate disconnected. Showing simulated HR."); return; }
            if (!EnsurePermissions()) return;
            Say("Looking for the heart rate strap. Wear it so it wakes up.", 12);
            ble.Scan("hr", Uuids.HRS, null, -1);
        }

        public void ToggleClick()
        {
            if (!ble.Available) { Say("In the editor, press [ for code 40 (easier) and ] for code 10 (harder)."); return; }
            if (clickAddrs.Count >= 2) { foreach (var a in clickAddrs.ToArray()) ble.Disconnect(a); clickAddrs.Clear(); Say("Both Zwift Clicks disconnected."); return; }
            if (!EnsurePermissions()) return;
            Say("Press a button on a Click so it wakes (its light blinks).", 12);
            ble.Scan("click", null, "Zwift", 0x094a);
        }

        public void ShiftOrNudge(int d)
        {
            if (GearsActive) Shift(d);
            else if (Ride != null) { Ride.auto = false; Ride.user = Math.Max(0, Math.Min(1200, Ride.user + d * 10)); }
        }

        void Shift(int d)
        {
            int n = Mathf.Clamp(Gear + d, 0, Gears.Length - 1);
            if (n == Gear) { Say(d > 0 ? "Already in the hardest gear (" + GearText + ")." : "Already in the easiest gear (1/" + Gears.Length + ").", 3); return; }
            Gear = n; PlayerPrefs.SetInt("gch.gear", n); Shifted?.Invoke(); SendSim(true);
        }

        public void SetSwap(bool on) { Clicks.Swap = on; PlayerPrefs.SetInt("gch.swap", on ? 1 : 0); }

        // ---------------- permissions ----------------
        bool EnsurePermissions()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            int sdk = 0; using (var v = new AndroidJavaClass("android.os.Build$VERSION")) sdk = v.GetStatic<int>("SDK_INT");
            string[] need = sdk >= 31 ? new[] { "android.permission.BLUETOOTH_SCAN", "android.permission.BLUETOOTH_CONNECT" } : new[] { "android.permission.ACCESS_FINE_LOCATION" };
            var missing = new List<string>();
            foreach (var p in need) if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(p)) missing.Add(p);
            if (missing.Count > 0)
            {
                Say("The tablet will ask for Nearby devices. Allow it so the app can find your trainer, strap and Clicks, then tap the button again.", 12);
                UnityEngine.Android.Permission.RequestUserPermissions(missing.ToArray());
                return false;
            }
            if (!ble.Enabled) { Say("Bluetooth is off. Turn it on in the tablet's quick settings, then try again.", 10); return false; }
#endif
            return true;
        }

        // ---------------- BLE events ----------------
        bool scanStuck;
        public void OnLog(string msg)
        {
            AddLog(msg);
            if (msg.StartsWith("Scan failed")) scanStuck = true;
            // connected to an FTMS machine with no indoor-bike data (a treadmill or rower): drop it and keep looking
            if (TrainerAddr != null && TrainerKind == "FTMS" && !TrainerReady && msg == "no characteristic " + Uuids.IndoorBikeData)
            {
                string bad = TrainerAddr, nm = TrainerName;
                ble.Ignore(bad); ble.Disconnect(bad); TrainerAddr = null; pendingOp = -1;
                Say(nm + " is not a bike trainer. Still looking for yours...", 12);
                ble.Scan("trainer", Uuids.FTMS + "," + Uuids.CPS, null, -1);
            }
        }
        public void OnFound(string kind, string addr, string name) => Say("Connecting to " + (string.IsNullOrEmpty(name) ? kind : name) + "...", 0);
        public void OnScanDone(string kind, bool found)
        {
            if (found) return;
            if (scanStuck) { scanStuck = false; Say("The tablet's Bluetooth search is stuck. Swipe down, turn Bluetooth off and back on, then tap the button again.", 15); return; }
            Say(kind == "trainer" ? "No trainer found. Pedal for a few seconds to wake it, and make sure Zwift or another device is not connected to it."
              : kind == "hr" ? "No heart rate strap found. Wear it (it wakes on skin contact) and make sure your watch is not holding it."
              : "No Click found. Press a button on it so it starts advertising, and close Zwift so it is free.", 10);
        }

        public void OnConnected(string kind, string addr, string name, string services)
        {
            services = services.ToLowerInvariant();
            if (kind == "trainer")
            {
                TrainerAddr = addr; TrainerName = string.IsNullOrEmpty(name) ? "Trainer" : name; trainerTries = 0; TrainerReady = false; pendingOp = -1; sent = null;
                if (services.Contains(Uuids.FTMS))
                {
                    TrainerKind = "FTMS";
                    ble.Subscribe(addr, Uuids.FTMS, Uuids.IndoorBikeData, false);
                    ble.Read(addr, Uuids.FTMS, Uuids.FtmsFeature);
                    ble.Subscribe(addr, Uuids.FTMS, Uuids.ControlPoint, true);
                    CpWrite(Ftms.RequestControl);
                }
                else
                {
                    TrainerKind = "Power";
                    ble.Subscribe(addr, Uuids.CPS, Uuids.CpMeasurement, false);
                    Say(TrainerName + " connected. Power is live (no resistance control over this connection).", 9);
                }
            }
            else if (kind == "hr")
            {
                HrAddr = addr; hrTries = 0;
                ble.Subscribe(addr, Uuids.HRS, Uuids.HrMeasurement, false);
                Say((string.IsNullOrEmpty(name) ? "Heart rate monitor" : name) + " connected. HR is live.");
            }
            else if (kind == "click")
            {
                string svc = services.Contains(Uuids.ZwiftSvc2) ? Uuids.ZwiftSvc2 : services.Contains(Uuids.ZwiftSvc) ? Uuids.ZwiftSvc : null;
                if (svc == null) { ble.Disconnect(addr); Say("That does not look like a Zwift Click."); return; }
                if (!clickAddrs.Contains(addr)) clickAddrs.Add(addr);
                clickBits[addr] = -1; clickTries[addr] = 0;
                ble.Subscribe(addr, svc, Uuids.ZwiftAsync, false);
                ble.Subscribe(addr, svc, Uuids.ZwiftTx, false);
                ble.Write(addr, svc, Uuids.ZwiftRx, ZwiftClick.RideOn, true);
                Say((string.IsNullOrEmpty(name) ? "Zwift Click" : name) + " connected (" + clickAddrs.Count + " of 2)." + (clickAddrs.Count < 2 ? " Tap CLICK again to add the other one." : "") + (TrainerConnected ? "" : " Shifting needs the trainer; until then the Clicks change target power."), 9);
            }
        }

        public void OnDisconnected(string kind, string addr, int status)
        {
            if (kind == "trainer" && addr == TrainerAddr)
            {
                TrainerReady = false;
                if (++trainerTries <= 6) { Say("Lost the trainer. Reconnecting (" + trainerTries + "/6)...", 0); StartCoroutine(Later(1.5f, () => { if (TrainerAddr == addr) ble.Connect(kind, addr); })); }
                else { TrainerAddr = null; Ride?.DropExternal(); Say("Could not reconnect to the trainer. Back to the simulated rider."); }
            }
            else if (kind == "hr" && addr == HrAddr)
            {
                if (++hrTries <= 5) { Say("Lost the heart rate signal. Reconnecting (" + hrTries + "/5)...", 0); StartCoroutine(Later(1.5f, () => { if (HrAddr == addr) ble.Connect(kind, addr); })); }
                else { HrAddr = null; Bpm = 0; Say("Could not reconnect the strap. Showing simulated HR."); }
            }
            else if (kind == "click" && clickAddrs.Contains(addr))
            {
                clickTries.TryGetValue(addr, out int n);
                if (n < 20) { clickTries[addr] = n + 1; StartCoroutine(Later(1.2f, () => { if (clickAddrs.Contains(addr)) ble.Connect(kind, addr); })); }
                else { clickAddrs.Remove(addr); Say("Lost a Zwift Click. Press a button to wake it, then tap CLICK again."); }
            }
        }

        System.Collections.IEnumerator Later(float s, Action a) { yield return new WaitForSecondsRealtime(s); a(); }

        public void OnRead(string addr, string chr, byte[] data, int status)
        {
            if (addr != TrainerAddr) return;
            if (chr == Uuids.FtmsFeature) { if (status == 0) Ftms.ParseFeature(data, out SimOk, out ResOk); else SimOk = true; }
            else if (chr == Uuids.ResistanceRange && status == 0) resMax = Ftms.ParseResistanceMax(data);
        }

        public void OnWrite(string addr, string chr, int status)
        {
            if (addr == TrainerAddr && chr == Uuids.ControlPoint && status != 0) { AddLog("control point write failed " + status); pendingOp = -1; }
        }

        public void OnNotify(string addr, string chr, byte[] d)
        {
            double now = Time.realtimeSinceStartup;
            if (addr == TrainerAddr)
            {
                if (chr == Uuids.IndoorBikeData) Sample(Ftms.ParseIndoorBikeData(d), now);
                else if (chr == Uuids.CpMeasurement) Sample(cps.Parse(d), now);
                else if (chr == Uuids.ControlPoint && Ftms.ParseResponse(d, out int op, out int res)) OnCpResponse(op, res);
            }
            else if (addr == HrAddr && chr == Uuids.HrMeasurement) { int b = HeartRate.Parse(d); if (b > 0) { Bpm = b; hrAt = now; } }
            else if (clickAddrs.Contains(addr)) OnClickBytes(addr, d, now);
        }

        void Sample(TrainerSample g, double now)
        {
            if (g.watts.HasValue) TrainerW = Math.Max(0, Math.Min(2500, g.watts.Value));
            if (g.cadence.HasValue) TrainerCad = g.cadence; if (g.kph.HasValue) TrainerKph = g.kph;
            trainerAt = now; Ride?.FeedPower(TrainerW ?? 0, TrainerCad, now);
        }

        // control point: request control (0x00) -> start (0x07) -> simulation parameters (0x11) every second
        void CpWrite(byte[] b) { pendingOp = b[0]; pendingAt = Time.realtimeSinceStartup; ble.Write(TrainerAddr, Uuids.FTMS, Uuids.ControlPoint, b, true); }

        void OnCpResponse(int op, int res)
        {
            if (op == pendingOp) pendingOp = -1;
            if (op == 0x00)
            {
                if (res == 1) CpWrite(Ftms.StartResume);
                else Say("Power is live, but the trainer would not hand over resistance control (code " + res + "). Close Zwift or other apps and reconnect.", 10);
            }
            else if (op == 0x07)
            {
                TrainerReady = SimOk || ResOk;
                if (ResOk && !SimOk) ble.Read(TrainerAddr, Uuids.FTMS, Uuids.ResistanceRange);
                Say(TrainerName + " connected. " + (SimOk ? "Power is live and the trail now sets the resistance." : "Power is live; resistance follows the trail (basic mode).") + (GearsActive ? " Shift with - / + or your Zwift Clicks." : ""), 9);
                SendSim(true);
            }
            else if (res != 1) AddLog("trainer refused op 0x" + op.ToString("x") + " (code " + res + ")");
        }

        void TickSecond() => SendSim(false);

        public TrainerMath.Target CurrentTarget() => TrainerMath.SimTarget(Ride, Feel, GearsActive, Gears, Gear, Circ, TrainerKph, TrainerCad);

        void SendSim(bool force)
        {
            if (Ride == null || !TrainerReady || TrainerAddr == null || pendingOp >= 0) return;
            var t = CurrentTarget(); double now = Time.realtimeSinceStartup;
            if (!force && sent.HasValue && Math.Abs(t.grade - sent.Value.grade) < 0.002 && now - sentAt < 5) return;
            if (SimOk) CpWrite(Ftms.SimParams(t.grade, t.crr, t.cw));
            else if (ResOk) CpWrite(Ftms.Resistance((int)GchMath.Clamp(Math.Round((0.2 + t.grade * 4) * resMax), 0, resMax)));
            if (force) AddLog($"gear {GearText}  road {Ride.grade * 100:0.0}%  trainer set to {t.grade * 100:0.0}%  cad {TrainerCad ?? 0:0}  {TrainerW ?? 0:0} W");
            sent = t; sentAt = now;
        }

        // ---------------- Zwift Clicks ----------------
        void OnClickBytes(string unit, byte[] d, double now)
        {
            var b = ZwiftClick.Decode(d); if (!b.valid) return;
            clickBits.TryGetValue(unit, out long prevBits);
            if (b.unknownCode != 0 && prevBits != -1 && b.bits != prevBits) Say("Shifter button not mapped yet (code " + b.unknownCode.ToString("x") + "). Tell Claude this code.", 6);
            clickBits[unit] = b.bits;
            int before = Presses;
            foreach (int dir in Clicks.Feed(unit, b.up, b.down, now)) { Presses++; ShiftOrNudge(dir); }
            if ((b.up || b.down) && Presses == before) DupesIgnored++;
        }

        void FakeClick(int code)
        {
            long bits = ~(long)code & 0x3ffff;   // a CLEARED bit means pressed
            byte[] Msg(long v) { var l = new List<byte> { 0x23, 0x08 }; do { byte x = (byte)(v & 127); v >>= 7; if (v != 0) x |= 128; l.Add(x); } while (v != 0); return l.ToArray(); }
            double now = Time.realtimeSinceStartup;
            OnClickBytes("fakeA", Msg(bits), now);
            OnClickBytes("fakeB", Msg(bits), now + 0.04);     // the other unit reports the same press
            OnClickBytes("fakeA", Msg(0x3ffff), now + 0.1);   // released
            OnClickBytes("fakeB", Msg(0x3ffff), now + 0.14);
        }

        void EditorKeys()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current; if (k == null) return;
            if (k.tKey.wasPressedThisFrame) ToggleTrainer();
            if (k.hKey.wasPressedThisFrame) ToggleHr();
            if (k.leftBracketKey.wasPressedThisFrame) FakeClick(0x40);
            if (k.rightBracketKey.wasPressedThisFrame) FakeClick(0x10);
#endif
        }
    }
}
