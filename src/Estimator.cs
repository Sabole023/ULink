using System;

namespace ULink
{
    /// <summary>
    /// Learns how many minutes one percent lasts by timing real battery steps, one direction at a time.
    /// A step only counts when both its start and its end were seen while the device stayed connected.
    /// </summary>
    class Estimator
    {
        public double MinPerPct; public int Samples;
        readonly double fallback; readonly int step; readonly bool up;
        int level = -1, pending = -1; int grain = 1; double active; bool clean, seen; DateTime last;

        public Estimator(bool up, int step, double fallbackMinPerPct) { this.up = up; this.step = step; fallback = fallbackMinPerPct; }

        public bool Learned { get { return Samples > 0; } }
        public void Reset() { level = pending = -1; active = 0; clean = false; seen = false; }

        /// <summary>raw is the lower edge of the reported step. Returns true when something new was learned.</summary>
        public bool Update(DateTime now, int raw)
        {
            bool learned = false;
            double dt = seen ? (now - last).TotalMinutes : 0;
            bool gap = dt < 0 || dt > 2; // unplugged, PC asleep, clock changed
            seen = true; last = now;
            if (level < 0) { level = raw; return false; }
            if (gap) { if (raw != level) { level = raw; active = 0; clean = false; pending = -1; } return false; }
            active += dt;
            if (raw == level) { pending = -1; return false; }
            if (pending != raw) { pending = raw; return false; } // readings can flicker: ask for two in a row
            int moved = up ? raw - level : level - raw;
            if (moved > 0 && clean)
            {
                double s = active / moved;
                if (s > 0.1 && s < 60)
                {
                    MinPerPct = Samples == 0 ? s : MinPerPct * 0.65 + s * 0.35;
                    Samples++; learned = true;
                }
            }
            if (moved > 0) grain = moved; // headsets often report in jumps of 10 or 20
            level = raw; active = 0; clean = moved > 0; pending = -1;
            return learned;
        }

        /// <summary>Minutes until empty (or full when charging); null while there is nothing to go on.</summary>
        public double? Minutes()
        {
            double m = Learned ? MinPerPct : fallback;
            if (level < 0 || m <= 0) return null;
            double used = clean ? Math.Min(active / m, Math.Max(step, grain) * 0.95) : step > 1 ? step * 0.5 : 0; // percent gone inside this step
            if (up) return Math.Max(0, 100 - level - used) * m;
            if (level >= 100) return 100 * m;
            return Math.Max(0, (step > 1 ? level + step : level) - used) * m;
        }
    }
}
