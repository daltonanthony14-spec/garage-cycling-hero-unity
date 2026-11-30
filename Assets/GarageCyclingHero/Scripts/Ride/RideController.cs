// The one component in the ride scene. It loads the Raging River trail, builds the world, runs the physics,
// places the bike and the cockpit camera, and wires up sensors, HUD and sound.
// Editor keys: Up/Down or - / + shift (or change target power), A auto rider, Space pause, U units, M climb reps / full loop,
// W sample ERG workout, D data on/off, R back to the bottom, J jump to the clearcut, S sound, T fake trainer, H fake HR, [ ] fake Click presses.
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace GCH
{
    public sealed class RideController : MonoBehaviour
    {
        public Track Track; public RidePhysics Ride; public RideSettings Settings;
        public Sensors.SensorHub Sensors; public Hud Hud; public RideAudio Audio;
        public bool Tablet;
        Transform bike, steer; Camera cam;
        WorldBuilder world;
        public DynamicRes Res;

        void Awake() => Init();

        /// <summary>Everything Awake does; public so the editor screenshot tool can build the ride outside play mode.</summary>
        public void Init()
        {
            // Aim for the screen's own refresh rate. The Lenovo panel is 90 Hz only, and asking for 60 there
            // makes Android pace the app at 45 (half of 90), because 60 doesn't divide 90.
            // currentResolution can already report the throttled 45, so take the fastest mode the panel offers.
            int hz = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
            foreach (var res in Screen.resolutions) hz = Mathf.Max(hz, Mathf.RoundToInt((float)res.refreshRateRatio.value));
            Application.targetFrameRate = hz >= 50 ? hz : 60;
            Debug.Log($"GCH: target frame rate {Application.targetFrameRate} (current {Screen.currentResolution.refreshRateRatio.value:0.#} Hz, {Screen.resolutions.Length} modes)");
            if (Application.isMobilePlatform) { QualitySettings.vSyncCount = 0; Screen.sleepTimeout = SleepTimeout.NeverSleep; }
            string gfx = PlayerPrefs.GetString("gch.gfx", Application.isMobilePlatform ? "tablet" : "high");
            Tablet = gfx == "tablet";

            var ta = Resources.Load<TextAsset>("Trails/raging-river");
            var json = JsonUtility.FromJson<TrailJson>(ta.text);
            Track = new Track(json);
            Resources.UnloadAsset(ta);

            Settings = new RideSettings
            {
                RiderKg = PlayerPrefs.GetFloat("gch.rider", 80), MtbKg = PlayerPrefs.GetFloat("gch.mtb", 16.3f), GravelKg = PlayerPrefs.GetFloat("gch.gravel", 9.6f),
                Ftp = PlayerPrefs.GetFloat("gch.ftp", 250), Shake = PlayerPrefs.GetFloat("gch.shake", 1), ClimbReps = PlayerPrefs.GetInt("gch.reps", 1) == 1,
                Bike = BikeKind.Mtb,
            };
            Ride = new RidePhysics(Track, Settings);

            var worldRoot = new GameObject("World").transform;
            world = new WorldBuilder(Track, Tablet, worldRoot);
            world.Build();
            WorldBuilder.SetupLighting(Tablet);

            bike = new GameObject("Bike").transform;
            Cockpit.Build(bike, world.SolidMat, out steer);

            cam = Camera.main;
            if (cam == null) { var cg = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)); cg.tag = "MainCamera"; cam = cg.GetComponent<Camera>(); }
            cam.nearClipPlane = 0.06f; cam.farClipPlane = Tablet ? 6000 : 12000; cam.fieldOfView = 72;
            cam.clearFlags = CameraClearFlags.Skybox;
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            Audio = cam.GetComponent<RideAudio>(); if (Audio == null) Audio = cam.gameObject.AddComponent<RideAudio>();

            Sensors = GCH.Sensors.SensorHub.Get(Ride);   // survives the scene reload, so devices stay connected
            Hud = gameObject.AddComponent<Hud>(); Hud.Ctl = this; Hud.Build();
            Sensors.Note += (m, s) => Hud.Note(m, s);
            Sensors.Shifted += d => Audio.Shift(d);
            Ride.OnRep += r =>
            {
                Hud.Fade();
                string line2 = r.Counted ? Hud_Clock(r.Time) + (r.NewBest ? "  ·  NEW BEST" : Ride.RepTimes.Count > 1 ? "  ·  BEST " + Hud_Clock(r.Best) : "") : "PART REP (JUMPED) · NOT TIMED";
                Hud.Banner($"SUMMIT · REP {r.Rep}\n<size=26>{line2}\nBACK TO THE BOTTOM · REP {Ride.RepN}</size>", 6);
            };
            Hud.Note("Raging River · gravel road climb to the summit (" + (Hud.Imperial ? "1,533 ft" : "467 m") + "). Climb reps: the summit puts you back at the bottom.", 8);
            if (Application.isMobilePlatform && Tablet) Res = gameObject.AddComponent<DynamicRes>();
            if (Bench.Requested()) StartBench();
        }

        void StartBench() { var b = gameObject.AddComponent<Bench>(); b.Ctl = this; b.Run(); }

        /// <summary>Editor screenshot tool: park the rider at distance s and place bike and camera.</summary>
        public Camera ShotAt(double s) { Ride.JumpTo(s); Ride.paused = true; Ride.lean = 0; Place(0.016f); return cam; }

        static string Hud_Clock(double t) => Hud.Clock(t);

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            Keys();
            Ride.Step(dt, Time.realtimeSinceStartupAsDouble);
            Place(dt);
            Audio.SetRide((float)(Ride.paused ? 0 : Ride.v), (float)Ride.rough, Track.OnForestRoad(Ride.s));
        }

        void Place(float dt)
        {
            var T = Track.At(Ride.s);
            double rx = -T.dz, rz = T.dx, lane = Ride.Mtb ? 0.85 : 1.75;   // the right-hand wheel track of the forest road
            if (!Track.OnForestRoad(Ride.s)) lane = 0;                       // singletrack: ride the middle
            bike.position = Track.ToUnity(T.x + rx * lane, T.h + 0.05, T.z + rz * lane);
            float pitch = Mathf.Atan((float)T.g);
            Vector3 f = new Vector3((float)T.dx * Mathf.Cos(pitch), Mathf.Sin(pitch), -(float)T.dz * Mathf.Cos(pitch));
            // lean so gravity and cornering force balance; KAP is in the browser frame, where a right turn is negative
            double curv = -Track.ArrAt(Track.KAP, Ride.s + Ride.v * 0.15), maxLean = Math.Atan(Track.SurfAt(Ride.s).grip) * 1.05;
            double want = Ride.v > 0.8 ? GchMath.Clamp(Math.Atan(Ride.v * Ride.v * curv / 9.81), -maxLean, maxLean) : 0;
            Ride.lean = GchMath.Lerp(Ride.lean, want, 1 - Math.Exp(-dt * (Ride.Mtb ? 5 : 3.5)));
            bike.rotation = Quaternion.LookRotation(f, Vector3.up) * Quaternion.AngleAxis(-(float)(Ride.lean * Mathf.Rad2Deg), Vector3.forward);
            // bar angle for this corner: tan(steer) = wheelbase x curvature, capped at 6°
            double wantS = Ride.v > 0.8 ? GchMath.Clamp(Math.Atan(1.27 * -Track.ArrAt(Track.KAP, Ride.s + Ride.v * 0.1)) / Math.Cos(0.45), -0.105, 0.105) : 0;
            Ride.steer = GchMath.Lerp(Ride.steer, wantS, 1 - Math.Exp(-dt * 6));
            Vector3 axis = new Vector3(0, Mathf.Sin(64 * Mathf.Deg2Rad), -Mathf.Cos(64 * Mathf.Deg2Rad));
            steer.localRotation = Quaternion.AngleAxis((float)(Ride.steer * Mathf.Rad2Deg), axis);
            Cam();
        }

        void Cam()
        {
            var V = Ride.Vib;
            float bob = Ride.cad > 0 ? 0.006f * Mathf.Sin((float)Ride.crank * 2) : 0, sway = Ride.cad > 0 ? 0.004f * Mathf.Sin((float)Ride.crank) : 0;
            Vector3 e = new Vector3(sway, 1.45f + bob, -0.11f); const float pitch = 0.44f;
            Vector3 t = new Vector3(sway, e.y - Mathf.Sin(pitch), e.z + Mathf.Cos(pitch));
            e.y += (float)(V.y + V.buzz); t.y += (float)(V.y + V.buzz + V.p + V.buzzP); e.x += (float)V.r * 0.3f; t.x += (float)V.r * 0.3f;
            t.x += Mathf.Clamp(-(float)Track.ArrAt(Track.KAP, Ride.s + 9) * 7, -0.22f, 0.22f);   // eyes lead into the corner
            Vector3 we = bike.TransformPoint(e), wt = bike.TransformPoint(t);
            Vector3 up = Vector3.Lerp(bike.up, Vector3.up, 0.6f).normalized;   // the head stays more level than the bike
            cam.transform.SetPositionAndRotation(we, Quaternion.LookRotation(wt - we, up));
        }

        public void OnButton(string id)
        {
            switch (id)
            {
                case "TRAINER": Sensors.ToggleTrainer(); break;
                case "HR": Sensors.ToggleHr(); break;
                case "CLICK": Sensors.ToggleClick(); break;
                case "-": Sensors.ShiftOrNudge(-1); break;
                case "+": Sensors.ShiftOrNudge(+1); break;
                case "UNITS": Hud.Imperial = !Hud.Imperial; break;
                case "SOUND": Audio.On = !Audio.On; break;
                case "MODE":
                    Settings.ClimbReps = !Settings.ClimbReps; PlayerPrefs.SetInt("gch.reps", Settings.ClimbReps ? 1 : 0);
                    Hud.Note(Settings.ClimbReps ? "Climb reps: the summit puts you back at the bottom." : "Full loop: over the summit and down the singletrack.", 5);
                    break;
                case "PAUSE": Ride.paused = !Ride.paused; break;
                case "MENU": Ride.paused = true; break;          // the pause menu opens whenever the ride is paused
                case "RESUME": Ride.paused = false; break;
                case "RESTART": Ride.JumpTo(Track.StartS); Ride.RepSkip = false; Ride.paused = false; break;
                case "ERGDEMO":   // sample workout on the HUD until intervals.icu import exists (display only)
                    if (Hud.Workout != null) Hud.Workout = null;
                    else { Hud.Workout = Workout.SampleSweetSpot(Settings.Ftp); Hud.Workout.Start = Ride.time; }
                    break;
                case "QUALITY":
                    PlayerPrefs.SetString("gch.gfx", Tablet ? "high" : "tablet"); PlayerPrefs.Save();
                    SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); break;
            }
        }

        void Keys()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current; if (k == null) return;
            if (k.upArrowKey.wasPressedThisFrame || k.equalsKey.wasPressedThisFrame || k.numpadPlusKey.wasPressedThisFrame) OnButton("+");
            if (k.downArrowKey.wasPressedThisFrame || k.minusKey.wasPressedThisFrame || k.numpadMinusKey.wasPressedThisFrame) OnButton("-");
            if (k.aKey.wasPressedThisFrame) { Ride.auto = !Ride.auto; if (!Ride.auto) Ride.user = Math.Round(Ride.target / 5) * 5; }
            if (k.spaceKey.wasPressedThisFrame) OnButton("PAUSE");
            if (k.uKey.wasPressedThisFrame) OnButton("UNITS");
            if (k.mKey.wasPressedThisFrame) OnButton("MODE");
            if (k.sKey.wasPressedThisFrame) OnButton("SOUND");
            if (k.rKey.wasPressedThisFrame) { Ride.JumpTo(Track.StartS); Ride.RepSkip = false; }
            if (k.jKey.wasPressedThisFrame) Ride.JumpTo(2850);
            if (k.wKey.wasPressedThisFrame) OnButton("ERGDEMO");
            if (k.dKey.wasPressedThisFrame) Hud.DataOn = !Hud.DataOn;
            if (k.bKey.wasPressedThisFrame && GetComponent<Bench>() == null) StartBench();
#endif
        }
    }
}
