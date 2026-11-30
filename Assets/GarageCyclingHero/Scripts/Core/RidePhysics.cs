// Power-to-speed ride model, ported line for line from the browser app (stepSim, stepVib, finishRep).
// Plain C#: no Unity physics. Internals are SI (m, m/s, kg, W); the HUD converts to imperial.
using System;
using System.Collections.Generic;

namespace GCH
{
    public enum BikeKind { Mtb, Gravel }

    public sealed class RideSettings
    {
        public double RiderKg = 80, MtbKg = 16.3, GravelKg = 9.6, Ftp = 250;
        public BikeKind Bike = BikeKind.Mtb;
        public double Shake = 1;              // 0, 0.5 or 1
        public bool ClimbReps = true;          // true: summit puts you back at the bottom. false: ride the whole loop incl. the singletrack descent.
    }

    public struct RepResult { public int Rep; public double Time; public bool Counted; public bool NewBest; public double Best; }

    public sealed class Vibration
    {
        public double y, vy, p, vp, r, vr, ph, buzz, buzzP;
        public void Reset() { y = vy = p = vp = r = vr = 0; }
    }

    public sealed class RidePhysics
    {
        public readonly Track Track;
        public readonly RideSettings Set;
        readonly Random rng = new Random(20261128);

        // state
        public double s, v, dist, time, power = 200, target = 210, user = 210, cad = 86, hr = 128, crank, workJ, grade, gain, steer, lean;
        public double? lastH;
        public bool auto = true, paused, braking, live;
        public double Crr, rough, CdA, dispPower, jitter;
        public double riderKg, bikeKg, CdA0, rotKg;
        public const double Eta = 0.975, Rho = 1.2, G = 9.81;

        // external power (trainer / power meter)
        double extW, extAt = -1e9; double? extCad;
        public bool TrainerConnected;

        // climb repeats
        public int RepN = 1; public double RepStart; public readonly List<double> RepTimes = new List<double>(); public double RepBest; public bool RepSkip;
        public event Action<RepResult> OnRep;

        public readonly Vibration Vib = new Vibration();

        public bool Mtb => Set.Bike == BikeKind.Mtb;
        /// <summary>Extra rolling resistance of Tony's MTB tyres (Specialized gravity casing, grippy knobbies) over the
        /// track's base values, which fit a fast gravel tyre (the Shafer's 700x50c). Loose gravel road: ~0.013 -> ~0.026, about
        /// double. Tuned so Tony's real Raging River summit times (58-64 min, 208 lb + 36 lb) work out to ~176-194 W.</summary>
        public const double MtbTireExtra = 0.013;
        public double TireCrr(double surface) => Mtb ? surface + MtbTireExtra : surface;

        public RidePhysics(Track track, RideSettings set)
        {
            Track = track; Set = set;
            s = Track.StartS; v = 3.0;
            UpdateMass();
        }

        public void UpdateMass()
        {
            riderKg = Set.RiderKg; bikeKg = Mtb ? Set.MtbKg : Set.GravelKg;
            CdA0 = Mtb ? 0.55 : 0.40; rotKg = Mtb ? 2.2 : 1.3;
            CdA = CdA0 * Math.Pow(riderKg / 75, 0.425);
        }

        /// <summary>Feed a power sample (W) and optional cadence (rpm). nowSec = Time.realtimeSinceStartup.</summary>
        public void FeedPower(double w, double? cadence, double nowSec)
        {
            extW = Math.Max(0, w); extCad = cadence; extAt = nowSec;
        }
        public void DropExternal() { extAt = -1e9; }
        public bool ExtLive(double now) => now - extAt < 3 || TrainerConnected;

        public void JumpTo(double ns)
        {
            RepStart = time; RepSkip = ns > Track.StartS + 5;
            s = ns; lastH = null;
        }

        public void Step(double dt, double now)
        {
            if (paused) { Vib.buzz = Vib.buzzP = 0; return; }
            var T = Track.At(s); double gr = T.g;
            grade = GchMath.Lerp(grade, gr, 1 - Math.Exp(-dt * 3));
            var sf = Track.SurfAt(s); Crr = TireCrr(sf.crr); rough = sf.rough;
            live = ExtLive(now);
            double P;
            if (live)
            {
                if (now - extAt > 3) { extW = 0; extCad = 0; }   // trainer connected but silent: you've stopped
                power = GchMath.Lerp(power, extW, 1 - Math.Exp(-dt * 6)); P = power; target = extW;
            }
            else
            {
                if (auto)
                {
                    double t = time;
                    double tgt = Set.Ftp * 0.8 + gr * 100 * 15 + 10 * Math.Sin(t * 0.37) + 6 * Math.Sin(t * 1.9);
                    if (gr < -0.03) tgt = Math.Max(0, 90 + gr * 100 * 28);
                    if (v > Track.ArrAt(Track.VCAP, s + 6) - 0.3) tgt = 0;   // coast into corners
                    target = GchMath.Clamp(tgt, 0, Set.Ftp * (Mtb ? 0.92 : 1.35));
                }
                else target = user;
                jitter = GchMath.Lerp(jitter, (rng.NextDouble() - 0.5) * 18, 0.08);
                power = GchMath.Lerp(power, target, 1 - Math.Exp(-dt * 2.2));
                P = Math.Max(0, power + (power > 20 ? jitter : 0));
            }

            Advance(dt, P, gr);
            double s0 = s;
            s = (s + v * dt) % Track.L;
            if (Set.ClimbReps && s0 < Track.ClimbEnd && s >= Track.ClimbEnd) { FinishRep(); return; }
            StepVib(dt, s0, s0 + v * dt);
            double hNow = Track.ArrAt(Track.TH, s);
            if (lastH.HasValue && hNow > lastH.Value) gain += hNow - lastH.Value;
            lastH = hNow;
            dist += v * dt; time += dt; workJ += P * dt;
            double tc = P < 25 ? 0 : GchMath.Clamp((Mtb ? 84 : 90) - Math.Max(0, gr * 100) * 1.6 + (auto && !live ? 3 * Math.Sin(time * 0.5) : 0), Mtb ? 58 : 62, 105);
            if (live && extCad.HasValue) tc = extCad.Value;
            cad = GchMath.Lerp(cad, tc, 1 - Math.Exp(-dt * (live ? 4 : 1.5)));
            crank += cad / 60 * GchMath.TAU * dt;
            hr = GchMath.Lerp(hr, 62 + P * 0.44 + Math.Max(0, gr) * 120, 1 - Math.Exp(-dt / 22));
            dispPower = P;
        }

        /// <summary>Forces along the slope: gravity, rolling resistance, aero drag (still air), pedal force; then corner braking.</summary>
        public void Advance(double dt, double P, double gr)
        {
            double m = riderKg + bikeKg, th = Math.Atan(gr);
            double Fg = m * G * Math.Sin(th), Frr = Crr * m * G * Math.Cos(th) * (v > 0.05 ? 1 : 0), Fa = 0.5 * Rho * CdA * v * v;
            double Fp = Math.Min(P * Eta / Math.Max(v, 0.5), 0.6 * m * G);   // traction / torque limit at a standstill
            double acc = (Fp - Fg - Frr - Fa) / (m + rotKg);
            v = GchMath.Clamp(v + acc * dt, 0, 27);
            double cap = Track.ArrAt(Track.VCAP, s);
            braking = v > cap + 0.05;
            if (braking) v = Math.Max(cap, v - (Track.Brake + 1.5) * dt);
        }

        void FinishRep()
        {
            double t = time - RepStart; bool counted = !RepSkip; RepSkip = false;
            if (counted) { RepTimes.Add(t); RepBest = RepBest > 0 ? Math.Min(RepBest, t) : t; }
            RepStart = time; RepN++;
            s = Track.StartS; v = Math.Min(v, 3); lastH = null; lean = 0; steer = 0; Vib.Reset();
            OnRep?.Invoke(new RepResult { Rep = RepN - 1, Time = t, Counted = counted, NewBest = counted && t <= RepBest && RepTimes.Count > 1, Best = RepBest });
        }

        // a sprung camera (heave + pitch + a touch of roll) kicked by bumps, plus speed-scaled surface buzz
        double VibW => Mtb ? GchMath.TAU * 2.1 : GchMath.TAU * 3.6;
        double VibZ => Mtb ? 0.42 : 0.3;
        double WheelBase => Mtb ? 1.27 : 1.07;

        void StepVib(double dt, double a, double b)
        {
            var V = Vib; double k = Set.Shake;
            if (k <= 0) { V.buzz = V.buzzP = 0; }
            double sf = Math.Min(1.25, v / (Mtb ? 7 : 9));
            if (k > 0 && v > 0.3)
            {
                double kick = Mtb ? 0.11 : 0.07, pk = Mtb ? 1.0 : 1.4;
                Track.BumpsCrossed(a, b, m => { double q = m * sf * kick; V.vy -= q; V.vp += q * pk; V.vr += (rng.NextDouble() - 0.5) * q * 1.2; });
                Track.BumpsCrossed(a - WheelBase, b - WheelBase, m => { double q = m * sf * kick; V.vy -= q; V.vp += -0.6 * q * pk; V.vr += (rng.NextDouble() - 0.5) * q * 1.2; });
            }
            double w = VibW, z = VibZ;
            int n = Math.Max(1, (int)Math.Ceiling(dt / 0.008)); double h = dt / n;
            for (int i = 0; i < n; i++)
            {
                V.vy += (-w * w * V.y - 2 * z * w * V.vy) * h; V.y += V.vy * h;
                V.vp += (-w * w * V.p - 2 * z * w * V.vp) * h; V.p += V.vp * h;
                V.vr += (-w * w * V.r - 2 * z * w * V.vr) * h; V.r += V.vr * h;
            }
            V.y = GchMath.Clamp(V.y, -0.04, 0.04); V.p = GchMath.Clamp(V.p, -0.05, 0.05); V.r = GchMath.Clamp(V.r, -0.03, 0.03);
            V.ph += v * dt / (Mtb ? 1.6 : 0.7);
            double amp = k * rough * sf * (Mtb ? 0.0006 : 0.0022);
            V.buzz = amp * (Noise.N2(V.ph, 3.7) + 0.5 * Noise.N2(V.ph * 2.3, 11.1));
            V.buzzP = amp * 1.6 * Noise.N2(V.ph * 1.3, 21.4);
        }

        /// <summary>What an FTMS trainer in simulation mode wants (Indoor Bike Simulation Parameters).</summary>
        public double WindCoeff => 0.5 * Rho * CdA;
        public double TotalKg => riderKg + bikeKg;

        /// <summary>
        /// Deterministic check used by the editor "physics match" test: ride constant power from s0 for 'meters',
        /// with dt fixed, and return the elapsed time. Mirrors tools/physics_reference.js.
        /// </summary>
        public static double RideConstantPower(Track track, RideSettings set, double watts, double s0, double meters, double dt = 1.0 / 60)
        {
            var ph = new RidePhysics(track, set) { s = s0, v = 3.0 };
            double t = 0, d = 0, grade = 0;
            while (d < meters && t < 7200)
            {
                double gr = track.At(ph.s).g;
                grade = GchMath.Lerp(grade, gr, 1 - Math.Exp(-dt * 3));
                ph.Crr = ph.TireCrr(track.SurfAt(ph.s).crr);
                ph.Advance(dt, watts, gr);
                ph.s = (ph.s + ph.v * dt) % track.L; d += ph.v * dt; t += dt;
            }
            return t;
        }
    }
}
