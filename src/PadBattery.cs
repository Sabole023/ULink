using System;
using System.Globalization;

namespace ULink
{
    /// <summary>
    /// Turns the controller's ten coarse steps into a continuous charge level.
    ///
    /// The controller only says "70-79 %". The moment it changes step, however, the level is known almost
    /// exactly. From that anchor the level is moved along with the measured rate until the next step corrects
    /// it. Rates are kept per situation (on battery / charging, in use / lying still) and per step, because
    /// batteries do not fall evenly.
    /// </summary>
    class PadBattery
    {
        public const int BatteryPlay = 0, BatteryIdle = 1, ChargePlay = 2, ChargeIdle = 3;

        // Percent per hour, positive = filling. Starting guesses: 8 h of play, 10 h switched on but untouched, 3 h to charge.
        readonly double[] rate = { -12.5, -10, 20.5, 33 };
        readonly int[] seen = new int[4];
        // How long one percent lasts in each step compared with the average. Charging slows down near the top.
        readonly double[] shapeDown = { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 }, shapeUp = { 1, 1, 1, 1, 1, 1, 1, 1, 1.2, 1.8 };

        double soc = -1, shown = -1, error = 5, mix = 1; // mix: share of recent time in use
        int level = -1, candidate = -1; DateTime last, candidateSince, plugChange = DateTime.MinValue;
        bool plugged, anchored, started; double tPlay, tIdle, tPlayAtCandidate, tIdleAtCandidate;

        public double Percent { get { return shown; } }
        public double Error { get { return error; } }
        public bool Learned { get { return seen[plugged ? 2 : 0] + seen[plugged ? 3 : 1] > 0; } }
        public bool BatteryLearned { get { return seen[0] + seen[1] > 0; } }
        public double RatePerHour(int mode) { return rate[mode]; }

        static double Floor(int lv) { return lv >= 10 ? 95 : lv * 10; }
        static double Ceil(int lv) { return lv >= 10 ? 100 : lv * 10 + 10; }
        static double Clamp(double v, double a, double b) { return v < a ? a : v > b ? b : v; }
        double Shape(double at, bool up) { return (up ? shapeUp : shapeDown)[(int)Clamp(at / 10, 0, 9)]; }

        /// <summary>Feed one reading. Returns true when a full step was timed and the rates improved.</summary>
        public bool Update(DateTime now, int lv, bool charging, bool full, bool inUse)
        {
            bool learned = false; lv = Math.Min(10, Math.Max(0, lv));
            double dt = started ? (now - last).TotalSeconds : 0; last = now;
            if (!started || dt < 0 || dt > 120)
            {
                // Just connected, or nobody watched for a while: keep the old value only if it still fits.
                bool fits = soc >= Floor(lv) && soc <= Ceil(lv);
                if (!fits) { soc = lv == 10 ? 98 : lv * 10 + 5; error = 5; } else error = Math.Max(error, 3);
                shown = soc; level = lv; candidate = -1; Unanchor(); plugged = charging || full; plugChange = now; started = true; dt = 0;
            }
            if ((charging || full) != plugged) { plugged = charging || full; plugChange = now; candidate = -1; Unanchor(); }
            if (full)
            {
                soc = 100; level = 10; error = 1; candidate = -1; Unanchor(); Slew(dt); return false;
            }

            mix += ((inUse ? 1 : 0) - mix) * (1 - Math.Exp(-dt / 600));
            if (inUse) tPlay += dt / 3600; else tIdle += dt / 3600;
            double r = rate[(charging ? 2 : 0) + (inUse ? 0 : 1)], step = r / Shape(soc, r > 0) * dt / 3600;
            // Never leave the step the controller reports: wait at its edge instead.
            double lo = Floor(level) + 0.1, hi = Ceil(level) - 0.1; if (level == 10) hi = 99.5;
            soc = Clamp(soc + step, Math.Min(lo, soc), Math.Max(hi, soc));
            error = Math.Min(5, error + Math.Abs(step) * (Learned ? 0.15 : 0.35));

            if (lv == level) candidate = -1;
            else
            {
                if (candidate != lv) { candidate = lv; candidateSince = now; tPlayAtCandidate = tPlay; tIdleAtCandidate = tIdle; }
                bool expected = lv > level == r > 0;
                bool settling = (now - plugChange).TotalMinutes < 3; // the voltage jumps when the cable goes in or out
                double held = (now - candidateSince).TotalSeconds;
                if (held >= (expected ? 20 : 180)) { learned = Accept(lv, settling, charging, r); }
            }
            Slew(dt);
            return learned;
        }

        void Unanchor() { anchored = false; tPlay = tIdle = 0; }

        bool Accept(int lv, bool settling, bool charging, double r)
        {
            bool learned = false, up = lv > level; int from = level; level = lv; candidate = -1;
            // Level 10 has no exact lower edge, so steps from or to it neither anchor nor teach.
            bool exact = !settling && Math.Abs(lv - from) == 1 && lv != 10 && from != 10;
            if (!exact) { soc = Clamp(soc, Floor(lv), Ceil(lv) - (lv == 10 ? 0 : 0.1)); error = Math.Min(5, error + 2); Unanchor(); return false; }

            if (anchored) learned = Learn(from, up, charging);
            double extraPlay = tPlay - tPlayAtCandidate, extraIdle = tIdle - tIdleAtCandidate;
            int b = charging ? 2 : 0; double edge = up ? lv * 10 : lv * 10 + 10;
            // The step really happened when it was first seen, a few seconds ago.
            soc = Clamp(edge + (rate[b] * extraPlay + rate[b + 1] * extraIdle), Floor(lv) + 0.05, Ceil(lv) - 0.05);
            error = 1; anchored = true; tPlay = extraPlay; tIdle = extraIdle;
            return learned;
        }

        bool Learn(int step, bool up, bool charging)
        {
            double p = tPlayAtCandidate, i = tIdleAtCandidate, t = p + i; if (t < 0.03) return false; // under 2 minutes for 10 %: not real
            int b = charging ? 2 : 0; double real = up ? 10 : -10;
            double[] shape = up ? shapeUp : shapeDown;
            double expect = (rate[b] * p + rate[b + 1] * i) / shape[step];
            if (expect * real <= 0) // e.g. losing charge although plugged in: replace the guess outright
            {
                double net = real / t; if (Math.Abs(net) > 100) return false;
                if (p >= i) { rate[b] = net; seen[b]++; } else { rate[b + 1] = net; seen[b + 1]++; }
                return true;
            }
            double q = Clamp(real / expect, 0.2, 5);
            Improve(b, q, p / t); Improve(b + 1, q, i / t);
            // Once the average is known, what is left over belongs to this step of the battery.
            if (seen[b] + seen[b + 1] > 3)
            {
                shape[step] = Clamp(shape[step] * Math.Pow(q, -0.4), 0.4, 2.5);
                double sum = 0; foreach (double s in shape) sum += s; double mean = sum / 10;
                for (int k = 0; k < 10; k++) shape[k] /= mean;
                rate[b] /= mean; rate[b + 1] /= mean;
            }
            return true;
        }
        void Improve(int m, double q, double share)
        {
            // An untouched partner mode moves along a little: the same battery and cable are behind both.
            double gain = seen[m] == 0 ? Math.Max(share, 0.5) : (seen[m] < 4 ? 0.5 : 0.3) * share;
            double[] min = { 4, 2, 0.5, 5 }, max = { 60, 40, 80, 100 };
            rate[m] = Math.Sign(rate[m]) * Clamp(Math.Abs(rate[m]) * Math.Pow(q, gain), min[m], max[m]);
            if (share > 0.3) seen[m]++;
        }

        /// <summary>Corrections glide in instead of jumping: at most 0.1 % per second.</summary>
        void Slew(double dt) { shown += Clamp(soc - shown, -0.1 * dt, 0.1 * dt); }

        /// <summary>Net rate right now, weighted by how much of the last minutes the controller was in use.</summary>
        double Net(bool charging) { int b = charging ? 2 : 0; return rate[b] * mix + rate[b + 1] * (1 - mix); }

        public double? MinutesToEmpty(bool charging) { return Walk(Net(charging), false); }
        public double? MinutesToFull() { return Walk(Net(true), true); }
        double? Walk(double r, bool up)
        {
            if (shown < 0 || r > 0 != up || Math.Abs(r) < 0.3) return null;
            double h = 0;
            for (int k = 0; k < 10; k++)
            {
                double part = up ? k * 10 + 10 - Math.Max(shown, k * 10) : Math.Min(shown, k * 10 + 10) - k * 10;
                if (part > 0) h += part * (up ? shapeUp : shapeDown)[k] / Math.Abs(r);
            }
            return h * 60;
        }

        public string Save()
        {
            var s = new System.Text.StringBuilder("1"); Action<double> add = v => s.Append(' ').Append(v.ToString("0.####", CultureInfo.InvariantCulture));
            add(soc); add(error); foreach (double v in rate) add(v); foreach (int v in seen) add(v); foreach (double v in shapeDown) add(v); foreach (double v in shapeUp) add(v);
            return s.ToString();
        }
        public void Load(string t)
        {
            if (t == null) return; string[] p = t.Split(' '); if (p.Length != 31 || p[0] != "1") return;
            var v = new double[31]; for (int i = 1; i < 31; i++) if (!double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return;
            soc = v[1]; error = v[2]; Array.Copy(v, 3, rate, 0, 4); for (int i = 0; i < 4; i++) seen[i] = (int)v[7 + i];
            Array.Copy(v, 11, shapeDown, 0, 10); Array.Copy(v, 21, shapeUp, 0, 10);
        }
    }
}
