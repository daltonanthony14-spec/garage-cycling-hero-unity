// Bluetooth LE protocol logic, carried over from the browser app (which is proven on Tony's JetBlack Victory,
// HR strap and Zwift Click v2 pair). Pure C#: the Android plugin only moves bytes.
using System;

namespace GCH.Sensors
{
    public static class Uuids
    {
        public static string U16(int n) => "0000" + n.ToString("x4") + "-0000-1000-8000-00805f9b34fb";
        public static readonly string FTMS = U16(0x1826), CPS = U16(0x1818), HRS = U16(0x180d);
        public static readonly string IndoorBikeData = U16(0x2ad2), FtmsFeature = U16(0x2acc), ControlPoint = U16(0x2ad9), ResistanceRange = U16(0x2ad6), CpMeasurement = U16(0x2a63), HrMeasurement = U16(0x2a37);
        public const string ZwiftSvc = "00000001-19ca-4651-86e5-fa29dcdd09d1";
        public static readonly string ZwiftSvc2 = U16(0xfc82);
        public const string ZwiftAsync = "00000002-19ca-4651-86e5-fa29dcdd09d1", ZwiftRx = "00000003-19ca-4651-86e5-fa29dcdd09d1", ZwiftTx = "00000004-19ca-4651-86e5-fa29dcdd09d1";
    }

    public struct TrainerSample { public double? watts, cadence, kph; }

    public static class Ftms
    {
        /// <summary>Indoor Bike Data (0x2AD2). Bit 0 = "more data": instantaneous speed is present when it is CLEAR.</summary>
        public static TrainerSample ParseIndoorBikeData(byte[] d)
        {
            var got = new TrainerSample(); if (d == null || d.Length < 2) return got;
            int f = d[0] | (d[1] << 8), o = 2;
            if ((f & 1) == 0 && o + 2 <= d.Length) { got.kph = U16(d, o) / 100.0; o += 2; }
            if ((f & 2) != 0) o += 2;
            if ((f & 4) != 0 && o + 2 <= d.Length) { got.cadence = U16(d, o) / 2.0; o += 2; }
            if ((f & 8) != 0) o += 2;
            if ((f & 16) != 0) o += 3;
            if ((f & 32) != 0) o += 2;
            if ((f & 64) != 0 && o + 2 <= d.Length) { got.watts = (short)U16(d, o); o += 2; }
            return got;
        }

        /// <summary>FTMS Feature (0x2ACC): target-setting bit 13 = simulation parameters, bit 2 = resistance level.</summary>
        public static void ParseFeature(byte[] d, out bool simOk, out bool resOk)
        {
            simOk = true; resOk = false; if (d == null || d.Length < 8) return;
            uint ts = (uint)(d[4] | (d[5] << 8) | (d[6] << 16) | (d[7] << 24));
            simOk = (ts & (1u << 13)) != 0; resOk = (ts & (1u << 2)) != 0;
        }

        public static int ParseResistanceMax(byte[] d) => d == null || d.Length < 4 ? 100 : Math.Max(1, Math.Min(255, (int)Math.Round((short)U16(d, 2) / 10.0)));

        public static readonly byte[] RequestControl = { 0x00 }, StartResume = { 0x07 };

        /// <summary>Indoor Bike Simulation Parameters (op 0x11): wind 0, grade 0.01 %, Crr 0.0001, wind coefficient 0.01 kg/m.</summary>
        public static byte[] SimParams(double grade, double crr, double cw)
        {
            short g = (short)Math.Round(grade * 10000);
            return new byte[] { 0x11, 0, 0, (byte)(g & 0xff), (byte)((g >> 8) & 0xff), (byte)Math.Round(crr * 10000), (byte)Math.Round(cw * 100) };
        }
        public static byte[] Resistance(int level) => new byte[] { 0x04, (byte)(level & 0xff) };

        /// <summary>Control point response: 0x80, request op, result (1 = success).</summary>
        public static bool ParseResponse(byte[] d, out int op, out int result)
        {
            op = result = 0; if (d == null || d.Length < 3 || d[0] != 0x80) return false;
            op = d[1]; result = d[2]; return true;
        }

        static int U16(byte[] d, int o) => d[o] | (d[o + 1] << 8);
    }

    /// <summary>Cycling Power Measurement (0x2A63), used when a trainer has no FTMS: power plus crank revs for cadence.</summary>
    public sealed class CyclingPower
    {
        int lastR = -1, lastT; int idle;
        public TrainerSample Parse(byte[] d)
        {
            var got = new TrainerSample(); if (d == null || d.Length < 4) return got;
            int f = d[0] | (d[1] << 8), o = 4; got.watts = (short)(d[2] | (d[3] << 8));
            if ((f & 1) != 0) o += 1; if ((f & 4) != 0) o += 2; if ((f & 16) != 0) o += 6;
            if ((f & 32) != 0 && o + 4 <= d.Length)
            {
                int r = d[o] | (d[o + 1] << 8), t = d[o + 2] | (d[o + 3] << 8);
                if (lastR >= 0)
                {
                    int dr = (r - lastR) & 0xffff; double dt = ((t - lastT) & 0xffff) / 1024.0;
                    if (dt > 0) { got.cadence = dr / dt * 60; idle = 0; } else if (++idle > 3) got.cadence = 0;
                }
                lastR = r; lastT = t;
            }
            return got;
        }
    }

    public static class HeartRate
    {
        public static int Parse(byte[] d)
        {
            if (d == null || d.Length < 2) return 0;
            int bpm = (d[0] & 1) != 0 && d.Length >= 3 ? d[1] | (d[2] << 8) : d[1];
            return bpm > 25 && bpm < 240 ? bpm : 0;
        }
    }

    /// <summary>
    /// Zwift Click (v1, 0x37) and Click v2 / Ride keypad (0x23) messages. For v2 the protobuf field 1 is a button bitmap
    /// in which a CLEARED bit means pressed. Tony's pair sends 0x10 (harder) and 0x40 (easier).
    /// </summary>
    public static class ZwiftClick
    {
        public const int Up = 0x0002 | 0x0010 | 0x0200 | 0x1000 | 0x2000;   // 0x1000: Tony's right Click v2 (seen on the tablet)
        public const int Down = 0x0008 | 0x0040 | 0x0020 | 0x0100 | 0x0400 | 0x4000;
        public static readonly byte[] RideOn = System.Text.Encoding.ASCII.GetBytes("RideOn");

        public struct Buttons { public bool valid, up, down; public int unknownCode; public long bits; }

        public static Buttons Decode(byte[] d)
        {
            var b = new Buttons(); if (d == null || d.Length == 0) return b;
            int type = d[0];
            if (type == 0x37)
            {
                PbFields(d, 1, out long f1, out long f2, out _);
                b.valid = true; b.up = f1 != 1; b.down = f2 != 1;
            }
            else if (type == 0x23)
            {
                PbFields(d, 1, out long bits, out _, out bool has1);
                if (!has1) return b;
                long pressed = ~bits;
                b.valid = true; b.bits = bits;
                b.up = (pressed & Up) != 0; b.down = (pressed & Down) != 0;
                long other = pressed & 0x3ffff & ~(long)(Up | Down);
                if (other != 0 && !b.up && !b.down) b.unknownCode = (int)(pressed & 0x3ffff);
            }
            return b;
        }

        // minimal protobuf reader: varint fields 1 and 2; length-delimited fields skipped
        static void PbFields(byte[] d, int o, out long f1, out long f2, out bool has1)
        {
            f1 = -1; f2 = -1; has1 = false;
            while (o < d.Length)
            {
                int tag = d[o++], f = tag >> 3, wt = tag & 7;
                if (wt == 0)
                {
                    long v = 0; int s = 0; byte bb;
                    do { bb = d[o++]; v += (long)(bb & 127) << s; s += 7; } while ((bb & 128) != 0 && o < d.Length);
                    if (f == 1) { f1 = v; has1 = true; } else if (f == 2) f2 = v;
                }
                else if (wt == 2) { if (o >= d.Length) break; int n = d[o++]; o += n; }
                else break;
            }
        }
    }

    /// <summary>
    /// Turns Click button states into shifts: one shift per press (edge), and both units of a v2 pair can report
    /// the same press, so a same-direction press from the other unit within 150 ms is ignored.
    /// </summary>
    public sealed class ClickShifter
    {
        public const double DedupeSeconds = 0.15;
        int lastDir; double lastT = -1; string lastUnit;
        public bool Swap;
        readonly System.Collections.Generic.Dictionary<string, (bool up, bool dn)> state = new System.Collections.Generic.Dictionary<string, (bool, bool)>();

        /// <summary>Returns the shifts to apply: +1 harder, -1 easier (0, 1 or 2 entries packed as a small array).</summary>
        public int[] Feed(string unit, bool up, bool dn, double now)
        {
            if (Swap) { var t = up; up = dn; dn = t; }
            state.TryGetValue(unit, out var st);
            var outp = new System.Collections.Generic.List<int>(2);
            if (up && !st.up && Go(+1, unit, now)) outp.Add(+1);
            if (dn && !st.dn && Go(-1, unit, now)) outp.Add(-1);
            state[unit] = (up, dn);
            return outp.ToArray();
        }

        bool Go(int dir, string unit, double now)
        {
            if (lastDir == dir && lastUnit != unit && now - lastT < DedupeSeconds) return false;
            lastDir = dir; lastT = now; lastUnit = unit; return true;
        }
    }

    /// <summary>Virtual gears and the FTMS resistance target (simTarget in the browser app).</summary>
    public static class TrainerMath
    {
        // real drivetrains: Sentinel 1x12 30T x 11-51 (27.5x2.4 rear), Ari Shafer 1x11 40T x 11-50 (700x50c)
        public static readonly double[] GearsMtb = Ratios(30, new[] { 51, 45, 39, 33, 28, 24, 21, 18, 16, 14, 13, 11 });
        public static readonly double[] GearsGravel = Ratios(40, new[] { 50, 42, 36, 32, 28, 24, 21, 18, 15, 13, 11 });
        public const double CircMtb = 2.18, CircGravel = 2.23;
        // the real drivetrain on the trainer: 42T chainring on the 14T Zwift Cog; the trainer's assumed rider + bike kg
        public static double TrainerRatio = 42.0 / 14.0, TrainerAssumedKg = 80;
        static double[] Ratios(int ring, int[] cogs) { var r = new double[cogs.Length]; for (int i = 0; i < r.Length; i++) r[i] = ring / (double)cogs[i]; return r; }

        public struct Target { public double grade, crr, cw, watts; }
        /// <summary>Rolling resistance we tell the trainer to use; the rest of the road goes into the grade.</summary>
        public const double TrainerCrr = 0.004;

        public static Target SimTarget(RidePhysics sim, double feel, bool gearsOn, double[] gears, int gear, double circ, double? trainerKph, double? trainerCad, double gain = 1)
        {
            double m = sim.TotalKg, g = 9.81;
            double crr = Math.Min(sim.Crr, 0.0254), cw = Math.Min(sim.WindCoeff, 2.54);
            if (sim.paused) return new Target { grade = 0, crr = 0.004, cw = cw };
            double hill = sim.grade >= 0 ? sim.grade * feel : sim.grade;   // "trainer feel" softens climbs only
            double road = hill + (sim.Crr - crr);                           // dirt rolls slower than FTMS can express
            if (gearsOn)
            {
                // Virtual gears (like Zwift's Cog shifting). The real bike on the trainer is always 42T x 14T Cog.
                // 1. Work out the force at the virtual tyre: hill + rolling + air, with the air at the speed the
                //    virtual gear gives at this cadence. (Before, only hill + rolling were scaled by the gear and
                //    the trainer added its own air drag at the 42x14 speed, so the gear barely mattered on flat or
                //    gentle roads and the top gears all felt alike.)
                // 2. Same crank torque on the trainer: crank torque = tyre force x gear ratio, so the trainer needs
                //    force x (virtual ratio / 3.0).
                // 3. Hand that force to the trainer as a pure grade (no air drag, small rolling), so it applies it
                //    at any flywheel speed. FTMS has no weight field; the trainer assumes ~80 kg.
                double R = gears[gear];
                double cadHz = trainerCad.HasValue && trainerCad.Value > 15 ? trainerCad.Value / 60 : 0;
                double v = cadHz > 0 ? cadHz * R * circ : Math.Max(0, sim.v);
                double F = m * g * (hill + sim.Crr) + sim.WindCoeff * v * v;   // full rolling counted once (heavy MTB tyres go past FTMS's 0.0254 cap)
                double Ft = F * R / TrainerRatio * gain;   // gain: the trainer's own correction, learned on the ride (SensorHub.AutoGain)
                double tg = Ft / (TrainerAssumedKg * g) - TrainerCrr;
                return new Target { grade = GchMath.Clamp(tg, -0.10, 0.25), crr = TrainerCrr, cw = 0, watts = Math.Max(0, F * v) };
            }
            return new Target { grade = GchMath.Clamp(road, -0.10, 0.25), crr = crr, cw = cw };
        }
    }
}
