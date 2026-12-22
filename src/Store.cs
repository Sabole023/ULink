using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace ULink
{
    /// <summary>key=value settings in %APPDATA%\ULink\settings.txt. Used from the UI and the polling thread.</summary>
    class Store
    {
        readonly string file; readonly Dictionary<string, string> d = new Dictionary<string, string>();
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public Store(string path)
        {
            file = path;
            if (path == null || !File.Exists(path)) return;
            try
            {
                foreach (string l in File.ReadAllLines(path)) { int i = l.IndexOf('='); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); }
            }
            catch (IOException) { }
        }
        public string Get(string k) { lock (d) { string v; return d.TryGetValue(k, out v) ? v : null; } }
        public double Num(string k, double def) { double v; return double.TryParse(Get(k), NumberStyles.Float, Inv, out v) ? v : def; }
        public bool Flag(string k, bool def) { string v = Get(k); return v == null ? def : v == "1"; }
        public void Clear(string prefix)
        {
            var l = new List<string>(); lock (d) foreach (string k in d.Keys) if (k.StartsWith(prefix, StringComparison.Ordinal)) l.Add(k);
            foreach (string k in l) Set(k, (string)null);
        }
        public void Set(string k, bool v) { Set(k, v ? "1" : "0"); }
        public void Set(string k, double v) { Set(k, v.ToString("R", Inv)); }
        public void Set(string k, string v)
        {
            lock (d)
            {
                if (v == null) d.Remove(k); else d[k] = v;
                if (file == null) return;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    var l = new List<string>(); foreach (var kv in d) l.Add(kv.Key + "=" + kv.Value);
                    File.WriteAllLines(file, l.ToArray());
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        // Temperature: the sensor byte has no documented unit, so it is only shown as °C after calibration.
        // One point fixes the offset (1 unit = 1 °C assumed); a second, different one also fixes the slope.
        public void Calibrate(string id, int raw, double celsius)
        {
            double r1 = Num("cal.r1." + id, double.NaN);
            if (!double.IsNaN(r1) && Math.Abs(r1 - raw) >= 4) { Set("cal.r2." + id, r1); Set("cal.t2." + id, Num("cal.t1." + id, 0)); }
            Set("cal.r1." + id, raw); Set("cal.t1." + id, celsius);
        }
        public double? Celsius(string id, int raw)
        {
            double r1 = Num("cal.r1." + id, double.NaN); if (double.IsNaN(r1)) return null;
            double t1 = Num("cal.t1." + id, 0), r2 = Num("cal.r2." + id, double.NaN), k = 1;
            if (!double.IsNaN(r2) && r2 != r1)
            {
                double s = (Num("cal.t2." + id, 0) - t1) / (r2 - r1);
                if (s > 0.1 && s < 3) k = s; // ignore pairs that cannot be right
            }
            return t1 + (raw - r1) * k;
        }
    }
}
