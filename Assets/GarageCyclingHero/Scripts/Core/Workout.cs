// A structured (ERG) workout: a list of blocks, each a length and a target power.
// For now this only drives the HUD's workout timeline. The intervals.icu import and trainer ERG control come later.
using System.Collections.Generic;

namespace GCH
{
    public sealed class Workout
    {
        public struct Block { public string Name; public double Sec, Watts; }

        public string Name = "";
        public readonly List<Block> Blocks = new List<Block>();
        public double Start;   // ride clock (RidePhysics.time) when the workout began

        public double Total { get { double t = 0; foreach (var b in Blocks) t += b.Sec; return t; } }

        /// <summary>Which block is running at workout time t, and how far into it. -1 once the workout is over.</summary>
        public int IndexAt(double t, out double into)
        {
            double a = 0;
            for (int i = 0; i < Blocks.Count; i++)
            {
                if (t < a + Blocks[i].Sec) { into = t - a; return i; }
                a += Blocks[i].Sec;
            }
            into = 0; return -1;
        }

        Workout Add(string name, double min, double watts) { Blocks.Add(new Block { Name = name, Sec = min * 60, Watts = watts }); return this; }

        /// <summary>Preview workout for the HUD (W key in the editor): Sweet Spot 3 x 10, scaled to FTP.</summary>
        public static Workout SampleSweetSpot(double ftp)
        {
            var w = new Workout { Name = "SWEET SPOT 3 × 10" };
            double f(double p) => System.Math.Round(ftp * p / 5) * 5;
            w.Add("Warm up", 4, f(0.55)).Add("Warm up", 3, f(0.68)).Add("Warm up", 3, f(0.78))
             .Add("Sweet spot 1", 10, f(0.9)).Add("Recover", 5, f(0.5))
             .Add("Sweet spot 2", 10, f(0.9)).Add("Recover", 5, f(0.5))
             .Add("Sweet spot 3", 10, f(0.9)).Add("Cool down", 10, f(0.48));
            return w;
        }
    }
}
