// Trainer (FTMS, or Cycling Power as a read-only fallback), heart rate strap and up to two Zwift Clicks.
// On the tablet this talks to the Android plugin. In the editor a fake feed stands in:
//   T  toggle a fake trainer (power = target, use - / + or the arrow keys)    H  toggle a fake heart rate
//   [  fake Click press, code 0x40 (easier)    ]  fake Click press, code 0x10 (harder)
// Each fake press is sent by BOTH fake units 40 ms apart, to prove duplicate presses are ignored.
// ConnectAll() searches for every missing device at once; TrainerRow/HrRow/ClickRow feed the Devices panel.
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
        public event Action<int> Shifted;             // shift sound: +1 harder, -1 easier, 0 = already at the end

        readonly BleBackend ble = new BleBackend();

        /// <summary>One hub for the whole app run. It lives outside the ride scene, so reloading the scene
        /// (TABLET GFX / HIGH GFX) keeps the trainer, Clicks and heart rate connected.</summary>
        public static SensorHub Instance { get; private set; }
        public static SensorHub Get(RidePhysics ride)
        {
            if (Instance == null)
            {
                var go = new GameObject("Sensors");
                if (Application.isPlaying) DontDestroyOnLoad(go);
                Instance = go.AddComponent<SensorHub>();
            }
            Instance.Ride = ride; Instance.Note = null; Instance.Shifted = null;   // the old scene's HUD and sound are gone
            return Instance;
        }

        // trainer
        public string TrainerAddr, TrainerName = "", TrainerKind = "";
        public bool TrainerReady, SimOk, ResOk; int resMax = 100;
        public double? TrainerW, TrainerCad, TrainerKph; double trainerAt;
        int pendingOp = -1; double pendingAt; int trainerTries; TrainerMath.Target? sent; double sentAt;
        readonly CyclingPower cps = new CyclingPower();
        public bool GearsOn = true; public double Feel = 1; public int Gear;
        /// <summary>The trainer applies less force than FTMS asks for (first ride: ~60%). Learned while riding by
        /// comparing its measured watts with the watts the virtual road needs, and saved for the next ride.</summary>
        public double AutoGain = 1.5; double lastShiftAt, gainLogAt, gainSavedAt, lastBigChangeAt; double? lastTg;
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
        public bool FakeTrainer, FakeHr, FakeClicks;

        // ---------------- per-device status for the Devices panel ----------------
        public enum Dev { Off, Searching, Connecting, Live, Reconnecting, NotFound }
        public struct Row { public Dev st; public string name, detail; }
        const int SearchMs = 30000;
        Dev trainerScan, hrScan, clickScan; double trainerEnd, hrEnd, clickEnd;
        string trainerPending, hrPending; readonly HashSet<string> clickPending = new HashSet<string>();
        int trainerFails, hrFails, clickFails; bool trainerNoControl;
        string trainerMsg, hrMsg, clickMsg;
        readonly Dictionary<string, int> clickSide = new Dictionary<string, int>();      // -1 left (easier), +1 right (harder), 0 not known yet
        readonly Dictionary<string, string> devName = new Dictionary<string, string>();
        readonly HashSet<string> clickDown = new HashSet<string>();                       // was connected, reconnecting now
        /// <summary>The tablet's Bluetooth scanner refused to start (needs Bluetooth off and on).</summary>
        public bool ScanStuck;
        public bool RealBle => ble.Available;
        public bool AnySearching => trainerScan == Dev.Searching || hrScan == Dev.Searching || clickScan == Dev.Searching || trainerPending != null || hrPending != null || clickPending.Count > 0;
        public int LiveCount => (TrainerRow().st == Dev.Live ? 1 : 0) + (HrRow().st == Dev.Live ? 1 : 0) + (ClickRow(-1).st == Dev.Live ? 1 : 0) + (ClickRow(+1).st == Dev.Live ? 1 : 0);
        public int SearchLeft(string kind) { double end = kind == "trainer" ? trainerEnd : kind == "hr" ? hrEnd : clickEnd; return Mathf.Max(0, Mathf.CeilToInt((float)(end - Time.realtimeSinceStartup))); }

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
            AutoGain = PlayerPrefs.GetFloat("gch.gain", 1.5f);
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

        // ---------------- connecting ----------------
        /// <summary>Search for every device that is not connected yet, all at the same time.</summary>
        public void ConnectAll()
        {
            if (!ble.Available)
            {
                FakeTrainer = FakeHr = FakeClicks = true;
                Say("Editor: fake trainer, heart rate and Clicks are on. [ and ] press the Clicks.", 6); return;
            }
            if (!EnsurePermissions()) return;
            ScanStuck = false;
            if (TrainerAddr == null && trainerPending == null) StartSearch("trainer");
            if (HrAddr == null && hrPending == null) StartSearch("hr");
            if (clickAddrs.Count + clickPending.Count < 2) StartSearch("click");
        }

        /// <summary>Panel tap on a row that is not connected: look for that one device again.</summary>
        public void Retry(string kind)
        {
            if (!ble.Available)
            {
                if (kind == "trainer") FakeTrainer = true; else if (kind == "hr") FakeHr = true; else FakeClicks = true;
                return;
            }
            if (!EnsurePermissions()) return;
            ScanStuck = false;
            // a device stuck half-way through connecting: let it go and look again
            if (kind == "trainer") { if (trainerPending != null) { ble.Disconnect(trainerPending); trainerPending = null; } trainerFails = 0; }
            else if (kind == "hr") { if (hrPending != null) { ble.Disconnect(hrPending); hrPending = null; } hrFails = 0; }
            else { foreach (var a in clickPending) ble.Disconnect(a); clickPending.Clear(); clickFails = 0; }
            StartSearch(kind);
        }

        void StartSearch(string kind)
        {
            double end = Time.realtimeSinceStartup + SearchMs / 1000.0;
            if (kind == "trainer") { if (TrainerAddr != null) return; trainerScan = Dev.Searching; trainerEnd = end; trainerMsg = null; ble.ScanFor(kind, 1, SearchMs); }
            else if (kind == "hr") { if (HrAddr != null) return; hrScan = Dev.Searching; hrEnd = end; hrMsg = null; ble.ScanFor(kind, 1, SearchMs); }
            else
            {
                int need = 2 - clickAddrs.Count - clickPending.Count; if (need <= 0) return;
                clickScan = Dev.Searching; clickEnd = end; clickMsg = null; ble.ScanFor("click", need, SearchMs);
            }
        }

        /// <summary>Panel: disconnect one device. dev = "trainer", "hr", "clickL" or "clickR".</summary>
        public void Drop(string dev)
        {
            if (dev == "trainer")
            {
                if (FakeTrainer) { FakeTrainer = false; Ride?.DropExternal(); return; }
                ble.ScanFor("trainer", 0, 0); trainerScan = Dev.Off;
                if (trainerPending != null) { ble.Disconnect(trainerPending); trainerPending = null; }
                if (TrainerAddr != null) { ble.Disconnect(TrainerAddr); TrainerAddr = null; TrainerReady = false; Ride?.DropExternal(); Say("Trainer disconnected. Back to the simulated rider."); }
            }
            else if (dev == "hr")
            {
                if (FakeHr) { FakeHr = false; Bpm = 0; return; }
                ble.ScanFor("hr", 0, 0); hrScan = Dev.Off;
                if (hrPending != null) { ble.Disconnect(hrPending); hrPending = null; }
                if (HrAddr != null) { ble.Disconnect(HrAddr); HrAddr = null; Bpm = 0; Say("Heart rate disconnected. Showing simulated HR."); }
            }
            else
            {
                if (FakeClicks) { FakeClicks = false; return; }
                string a = ClickFor(dev == "clickL" ? -1 : 1, out _);
                if (a != null) { ble.Disconnect(a); clickAddrs.Remove(a); clickDown.Remove(a); Say("Zwift Click disconnected.", 4); }
            }
        }

        // the old one-button-per-device actions, still used by the editor keys T and H
        public void ToggleTrainer() { if (TrainerConnected || FakeTrainer) Drop("trainer"); else Retry("trainer"); }
        public void ToggleHr() { if (HrAddr != null || FakeHr) Drop("hr"); else Retry("hr"); }
        public void ToggleClick() { if (clickAddrs.Count >= 2) { Drop("clickL"); Drop("clickR"); } else Retry("click"); }

        // ---------------- status rows ----------------
        public Row TrainerRow()
        {
            if (FakeTrainer) return new Row { st = Dev.Live, name = "FAKE TRAINER", detail = "EDITOR" };
            if (TrainerAddr != null)
            {
                var r = new Row { name = TrainerName.ToUpperInvariant() };
                if (trainerTries > 0) { r.st = Dev.Reconnecting; r.detail = "TRY " + trainerTries + " OF 6"; }
                else if (TrainerReady) { r.st = Dev.Live; r.detail = "POWER + RESISTANCE"; }
                else if (TrainerKind == "Power") { r.st = Dev.Live; r.detail = "POWER ONLY"; }
                else if (trainerNoControl) { r.st = Dev.Live; r.detail = "POWER ONLY · CLOSE ZWIFT, RECONNECT"; }
                else { r.st = Dev.Connecting; r.detail = "SETTING UP RESISTANCE"; }
                return r;
            }
            if (trainerPending != null) return new Row { st = Dev.Connecting, name = "JETBLACK VICTORY · ZWIFT COG", detail = "FOUND IT" };
            return new Row { st = trainerScan, name = "JETBLACK VICTORY · ZWIFT COG",
                detail = !ble.Available ? "EDITOR: TAP FOR A FAKE ONE" : trainerScan == Dev.Searching ? "PEDAL A FEW STROKES TO WAKE IT" : trainerScan == Dev.NotFound ? trainerMsg ?? "PEDAL TO WAKE IT, CLOSE ZWIFT" : "" };
        }

        public Row HrRow()
        {
            if (FakeHr) return new Row { st = Dev.Live, name = "FAKE HEART RATE", detail = "EDITOR" };
            if (HrAddr != null)
            {
                string nm = devName.TryGetValue(HrAddr, out var n) && n != "" ? n.ToUpperInvariant() : "HEART RATE";
                if (hrTries > 0) return new Row { st = Dev.Reconnecting, name = nm, detail = "TRY " + hrTries + " OF 5" };
                return new Row { st = Dev.Live, name = nm, detail = HrLive ? Bpm + " BPM" : "WAITING FOR A PULSE" };
            }
            if (hrPending != null) return new Row { st = Dev.Connecting, name = "COROS", detail = "FOUND IT" };
            return new Row { st = hrScan, name = "COROS",
                detail = !ble.Available ? "EDITOR: TAP FOR A FAKE ONE" : hrScan == Dev.Searching ? "WEAR IT SO IT WAKES UP" : hrScan == Dev.NotFound ? hrMsg ?? "WEAR IT; IS ANOTHER APP HOLDING IT?" : "" };
        }

        /// <summary>side -1 = left Click (easier), +1 = right Click (harder).</summary>
        public Row ClickRow(int side)
        {
            if (FakeClicks) return new Row { st = Dev.Live, name = "FAKE CLICK", detail = side < 0 ? "EDITOR · [ KEY" : "EDITOR · ] KEY" };
            string a = ClickFor(side, out bool guess);
            if (a != null)
            {
                string nm = devName.TryGetValue(a, out var n) && n != "" ? n.ToUpperInvariant() : "ZWIFT CLICK";
                if (clickDown.Contains(a)) return new Row { st = Dev.Reconnecting, name = nm, detail = "PRESS ITS BUTTON TO WAKE IT" };
                return new Row { st = Dev.Live, name = nm, detail = guess ? "PRESS ITS BUTTON TO CHECK THE SIDE" : side < 0 ? "SHIFTS EASIER" : "SHIFTS HARDER" };
            }
            if (clickPending.Count > 0) return new Row { st = Dev.Connecting, name = "ZWIFT CLICK", detail = "FOUND ONE" };
            return new Row { st = clickScan, name = "ZWIFT CLICK",
                detail = !ble.Available ? "EDITOR: TAP FOR FAKE CLICKS" : clickScan == Dev.Searching ? "PRESS ITS BUTTON SO IT WAKES" : clickScan == Dev.NotFound ? clickMsg ?? "PRESS ITS BUTTON, CLOSE ZWIFT" : "" };
        }

        /// <summary>Which connected Click shows on the left or right row. Units whose side is not known yet fill the free rows, left first.</summary>
        string ClickFor(int side, out bool guess)
        {
            string left = null, right = null; bool gl = false, gr = false;
            foreach (var a in clickAddrs) { clickSide.TryGetValue(a, out int s0); if (s0 < 0 && left == null) left = a; else if (s0 > 0 && right == null) right = a; }
            foreach (var a in clickAddrs)
            {
                if (a == left || a == right) continue;
                if (left == null) { left = a; gl = true; } else if (right == null) { right = a; gr = true; }
            }
            guess = side < 0 ? gl : gr;
            return side < 0 ? left : right;
        }

        // The first unit to report an easier press is the left Click, harder = right. Both units of a pair can
        // report the same press, so a side another unit already has is not learned again.
        void LearnSide(string unit, int side)
        {
            if (clickSide.TryGetValue(unit, out int s0) && s0 != 0) return;
            foreach (var a in clickAddrs) if (a != unit && clickSide.TryGetValue(a, out int o) && o == side) return;
            clickSide[unit] = side; PlayerPrefs.SetInt("gch.side." + unit, side);
            AddLog((side < 0 ? "Left" : "Right") + " Click is " + unit);
        }

        public void ShiftOrNudge(int d)
        {
            if (GearsActive) Shift(d);
            else if (Ride != null) { Ride.auto = false; Ride.user = Math.Max(0, Math.Min(1200, Ride.user + d * 10)); }
        }

        void Shift(int d)
        {
            int n = Mathf.Clamp(Gear + d, 0, Gears.Length - 1);
            if (n == Gear) { Shifted?.Invoke(0); Say(d > 0 ? "Already in the hardest gear (" + GearText + ")." : "Already in the easiest gear (1/" + Gears.Length + ").", 3); return; }
            Gear = n; PlayerPrefs.SetInt("gch.gear", n); lastShiftAt = Time.realtimeSinceStartup; Shifted?.Invoke(d > 0 ? 1 : -1); SendSim(true);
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
                Say("The tablet will ask for Nearby devices. Allow it so the app can find your trainer, strap and Clicks, then tap SEARCH AGAIN.", 12);
                UnityEngine.Android.Permission.RequestUserPermissions(missing.ToArray());
                return false;
            }
            if (!ble.Enabled) { Say("Bluetooth is off. Turn it on in the tablet's quick settings, then try again.", 10); return false; }
#endif
            return true;
        }

        // ---------------- BLE events ----------------
        public void OnLog(string msg)
        {
            AddLog(msg);
            if (msg.StartsWith("Scan failed") && !ScanStuck) { ScanStuck = true; Say("The tablet's Bluetooth search is stuck. Swipe down, turn Bluetooth off and back on, then tap SEARCH AGAIN in Devices.", 15); }
            // connected to an FTMS machine with no indoor-bike data (a treadmill or rower): drop it and keep looking
            if (TrainerAddr != null && TrainerKind == "FTMS" && !TrainerReady && msg == "no characteristic " + Uuids.IndoorBikeData)
            {
                string bad = TrainerAddr, nm = TrainerName;
                ble.Ignore(bad); ble.Disconnect(bad); TrainerAddr = null; pendingOp = -1;
                AddLog(nm + " is not a bike trainer. Still looking for yours...");
                StartSearch("trainer"); trainerMsg = "SKIPPED " + nm.ToUpperInvariant() + " (NOT A BIKE)";
            }
        }
        public void OnFound(string kind, string addr, string name)
        {
            devName[addr] = name;
            if (kind == "trainer") { trainerPending = addr; trainerScan = Dev.Off; }
            else if (kind == "hr") { hrPending = addr; hrScan = Dev.Off; }
            else { clickPending.Add(addr); if (clickAddrs.Count + clickPending.Count >= 2) clickScan = Dev.Off; }
            AddLog("Connecting to " + (string.IsNullOrEmpty(name) ? kind : name) + "...");
        }

        public void OnScanDone(string kind, bool found)
        {
            if (found) return;
            string why = ScanStuck ? "BLUETOOTH STUCK: TURN IT OFF AND ON" : null;
            if (kind == "trainer" && trainerScan == Dev.Searching) { trainerScan = Dev.NotFound; trainerMsg = why ?? trainerMsg; }
            else if (kind == "hr" && hrScan == Dev.Searching) { hrScan = Dev.NotFound; hrMsg = why; }
            else if (kind == "click" && clickScan == Dev.Searching) { clickScan = Dev.NotFound; clickMsg = why; }
            else return;
            AddLog("No " + (kind == "hr" ? "heart rate strap" : kind) + " found.");
            if (!AnySearching && !ScanStuck)
            {
                var miss = new List<string>();
                if (TrainerRow().st == Dev.NotFound) miss.Add("trainer");
                if (HrRow().st == Dev.NotFound) miss.Add("heart rate");
                if (ClickRow(-1).st == Dev.NotFound || ClickRow(1).st == Dev.NotFound) miss.Add("Click");
                if (miss.Count > 0) Say("Not found: " + string.Join(", ", miss) + ". Open DEVICES and tap a row to try again.", 8);
            }
        }

        public void OnConnected(string kind, string addr, string name, string services)
        {
            services = services.ToLowerInvariant();
            if (kind == "trainer")
            {
                if (addr == trainerPending) trainerPending = null;
                TrainerAddr = addr; TrainerName = string.IsNullOrEmpty(name) ? "Trainer" : name; trainerTries = 0; TrainerReady = false; pendingOp = -1; sent = null;
                trainerFails = 0; trainerNoControl = false; trainerScan = Dev.Off;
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
                if (addr == hrPending) hrPending = null;
                HrAddr = addr; hrTries = 0; hrFails = 0; hrScan = Dev.Off; if (!string.IsNullOrEmpty(name)) devName[addr] = name;
                ble.Subscribe(addr, Uuids.HRS, Uuids.HrMeasurement, false);
                Say((string.IsNullOrEmpty(name) ? "Heart rate monitor" : name) + " connected. HR is live.");
            }
            else if (kind == "click")
            {
                string svc = services.Contains(Uuids.ZwiftSvc2) ? Uuids.ZwiftSvc2 : services.Contains(Uuids.ZwiftSvc) ? Uuids.ZwiftSvc : null;
                clickPending.Remove(addr);
                if (svc == null) { ble.Disconnect(addr); ble.Ignore(addr); AddLog("That does not look like a Zwift Click."); StartSearch("click"); return; }
                bool again = clickDown.Remove(addr);
                if (!clickAddrs.Contains(addr)) clickAddrs.Add(addr);
                if (!string.IsNullOrEmpty(name)) devName[addr] = name;
                if (!clickSide.ContainsKey(addr)) clickSide[addr] = PlayerPrefs.GetInt("gch.side." + addr, 0);
                clickFails = 0; if (clickAddrs.Count >= 2) clickScan = Dev.Off;
                clickBits[addr] = -1; clickTries[addr] = 0;
                ble.Subscribe(addr, svc, Uuids.ZwiftAsync, false);
                ble.Subscribe(addr, svc, Uuids.ZwiftTx, false);
                ble.Write(addr, svc, Uuids.ZwiftRx, ZwiftClick.RideOn, true);
                if (again) AddLog("Zwift Click back.");
                else Say((string.IsNullOrEmpty(name) ? "Zwift Click" : name) + " connected (" + clickAddrs.Count + " of 2)." + (TrainerConnected ? "" : " Shifting needs the trainer; until then the Clicks change target power."), 6);
            }
        }

        public void OnDisconnected(string kind, string addr, int status)
        {
            // found it but the connection failed before it finished: free it and look again a couple of times, then give up
            if (addr == trainerPending || addr == hrPending || clickPending.Contains(addr))
            {
                ble.Disconnect(addr);
                AddLog("Could not connect to the " + kind + " (status " + status + ").");
                if (addr == trainerPending) { trainerPending = null; if (++trainerFails <= 2) StartSearch("trainer"); else { trainerScan = Dev.NotFound; trainerMsg = "COULD NOT CONNECT. CLOSE ZWIFT?"; } }
                else if (addr == hrPending) { hrPending = null; if (++hrFails <= 2) StartSearch("hr"); else { hrScan = Dev.NotFound; hrMsg = "COULD NOT CONNECT. IS A WATCH HOLDING IT?"; } }
                else { clickPending.Remove(addr); if (++clickFails <= 3) StartSearch("click"); else { clickScan = Dev.NotFound; clickMsg = "COULD NOT CONNECT. CLOSE ZWIFT?"; } }
                return;
            }
            if (kind == "trainer" && addr == TrainerAddr)
            {
                TrainerReady = false;
                if (++trainerTries <= 6) { Say("Lost the trainer. Reconnecting (" + trainerTries + "/6)...", 0); StartCoroutine(Later(1.5f, () => { if (TrainerAddr == addr) ble.Connect(kind, addr); })); }
                else { TrainerAddr = null; ble.Disconnect(addr); trainerScan = Dev.NotFound; trainerMsg = "LOST THE CONNECTION"; Ride?.DropExternal(); Say("Could not reconnect to the trainer. Back to the simulated rider."); }
            }
            else if (kind == "hr" && addr == HrAddr)
            {
                if (++hrTries <= 5) { Say("Lost the heart rate signal. Reconnecting (" + hrTries + "/5)...", 0); StartCoroutine(Later(1.5f, () => { if (HrAddr == addr) ble.Connect(kind, addr); })); }
                else { HrAddr = null; Bpm = 0; ble.Disconnect(addr); hrScan = Dev.NotFound; hrMsg = "LOST THE CONNECTION"; Say("Could not reconnect the strap. Showing simulated HR."); }
            }
            else if (kind == "click" && clickAddrs.Contains(addr))
            {
                clickTries.TryGetValue(addr, out int n);
                clickDown.Add(addr);
                if (n < 20) { clickTries[addr] = n + 1; StartCoroutine(Later(1.2f, () => { if (clickAddrs.Contains(addr)) ble.Connect(kind, addr); })); }
                else { clickAddrs.Remove(addr); clickDown.Remove(addr); ble.Disconnect(addr); Say("Lost a Zwift Click. Press its button to wake it, then tap its row in DEVICES."); }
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
                else { trainerNoControl = true; Say("Power is live, but the trainer would not hand over resistance control (code " + res + "). Close Zwift or other apps and reconnect.", 10); }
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

        void TickSecond() { LearnGain(); RideLog(); SendSim(false); }

        // Nudge AutoGain so the trainer's measured watts match the virtual road's watts. Only steady riding counts:
        // pedalling, no shift in the last 6 s, no big jump in the trainer target in the last 4 s, target not at its limit.
        void LearnGain()
        {
            if (Ride == null || !TrainerReady || !GearsActive || FakeTrainer || Ride.paused) return;
            double now = Time.realtimeSinceStartup;
            var t = CurrentTarget();
            if (lastTg.HasValue && Math.Abs(t.grade - lastTg.Value) > 0.01) lastBigChangeAt = now;
            lastTg = t.grade;
            if (now - trainerAt > 2 || (TrainerCad ?? 0) < 50 || now - lastShiftAt < 6 || now - lastBigChangeAt < 4) return;
            if (t.grade > 0.24 || t.grade < -0.09 || t.watts < 80 || (TrainerW ?? 0) < 30) return;
            double r = GchMath.Clamp(t.watts / TrainerW.Value, 0.5, 2.0);
            AutoGain = GchMath.Clamp(AutoGain * Math.Pow(r, 0.02), 0.8, 3.0);   // ~50 s to settle
            if (now - gainSavedAt > 20) { PlayerPrefs.SetFloat("gch.gain", (float)AutoGain); PlayerPrefs.Save(); gainSavedAt = now; }
            if (now - gainLogAt > 30) { AddLog($"trainer feel x{AutoGain:0.00}  ({TrainerW:0} W, road needs {t.watts:0} W)"); gainLogAt = now; }
        }

        // One line a second to <app files>/rides/ride-<date>.csv, so a ride can be read back over USB.
        System.IO.StreamWriter rideLog;
        void RideLog()
        {
            if (Ride == null || !(TrainerConnected || FakeTrainer) || Ride.paused) return;
            try
            {
                if (rideLog == null)
                {
                    string dir = System.IO.Path.Combine(Application.persistentDataPath, "rides");
                    System.IO.Directory.CreateDirectory(dir);
                    string path = System.IO.Path.Combine(dir, "ride-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv");
                    rideLog = new System.IO.StreamWriter(path) { AutoFlush = true };
                    rideLog.WriteLine("time,dist_m,road_pct,gear,cadence,trainer_w,expect_w,trainer_pct,gain,hr,kph,shift_age_s");
                    Debug.Log("GCH ride log: " + path);
                }
                var t = CurrentTarget(); double now = Time.realtimeSinceStartup;
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                rideLog.WriteLine(string.Format(ci, "{0:HH:mm:ss},{1:0},{2:0.0},{3},{4:0},{5:0},{6:0},{7:0.0},{8:0.000},{9},{10:0.0},{11:0}",
                    DateTime.Now, Ride.s, Ride.grade * 100, Gear + 1, TrainerCad ?? 0, TrainerW ?? 0, t.watts, t.grade * 100, AutoGain, HrLive ? Bpm : 0, Ride.v * 3.6, now - lastShiftAt));
            }
            catch (Exception e) { Debug.LogWarning("GCH ride log: " + e.Message); rideLog = null; }
        }

        void OnDestroy() { rideLog?.Dispose(); rideLog = null; }

        public TrainerMath.Target CurrentTarget() => TrainerMath.SimTarget(Ride, Feel, GearsActive, Gears, Gear, Circ, TrainerKph, TrainerCad, AutoGain);

        void SendSim(bool force)
        {
            if (Ride == null || !TrainerReady || TrainerAddr == null || pendingOp >= 0) return;
            var t = CurrentTarget(); double now = Time.realtimeSinceStartup;
            if (!force && sent.HasValue && Math.Abs(t.grade - sent.Value.grade) < 0.002 && now - sentAt < 5) return;
            if (SimOk) CpWrite(Ftms.SimParams(t.grade, t.crr, t.cw));
            else if (ResOk) CpWrite(Ftms.Resistance((int)GchMath.Clamp(Math.Round((0.2 + t.grade * 4) * resMax), 0, resMax)));
            if (force) AddLog($"gear {GearText}  road {Ride.grade * 100:0.0}%  trainer {t.grade * 100:0.0}%  cad {TrainerCad ?? 0:0}  {TrainerW ?? 0:0} W (expect {t.watts:0})");
            sent = t; sentAt = now;
        }

        // ---------------- Zwift Clicks ----------------
        void OnClickBytes(string unit, byte[] d, double now)
        {
            var b = ZwiftClick.Decode(d); if (!b.valid) return;
            if (b.up != b.down && clickAddrs.Contains(unit)) LearnSide(unit, b.down ? -1 : 1);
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
