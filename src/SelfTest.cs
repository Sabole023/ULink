using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace ULink
{
    /// <summary>ULink.exe --selftest [folder]: checks the logic, touches the real device APIs, saves preview images.</summary>
    static class SelfTest
    {
        static int fails; static readonly List<string> log = new List<string>();
        static void Ok(bool c, string what) { log.Add((c ? "ok    " : "FAIL  ") + what); if (!c) fails++; }
        static bool Near(double? a, double b, double tol) { return a.HasValue && Math.Abs(a.Value - b) <= tol; }

        static byte[] Usb(int status, sbyte temp) { var r = new byte[64]; r[0] = 1; r[53] = (byte)status; r[32] = (byte)temp; return r; }
        static byte[] Bt(int status, sbyte temp)
        {
            var r = new byte[78]; r[0] = 0x31; r[54] = (byte)status; r[33] = (byte)temp;
            uint c = PadState.Crc(r, 74); for (int i = 0; i < 4; i++) r[74 + i] = (byte)(c >> 8 * i); return r;
        }

        public static int Run(string folder)
        {
            try { Checks(folder); } catch (Exception e) { Ok(false, e.ToString()); }
            log.Add(fails == 0 ? "ALL PASSED" : fails + " FAILED");
            string t = string.Join(Environment.NewLine, log.ToArray()); Console.WriteLine(t);
            if (folder != null) File.WriteAllText(Path.Combine(folder, "selftest.txt"), t);
            return fails;
        }

        static void Checks(string folder)
        {
            Ok(PadState.Crc(System.Text.Encoding.ASCII.GetBytes("123456789"), 9) == 0x88ED2411, "crc with the A1 header byte");
            var p = PadState.Parse(Usb(0x07, 30)); Ok(p.Percent == 75 && p.Power == Power.Discharging && p.RawTemp == 30 && !p.Bluetooth, "usb 70-79 %");
            p = PadState.Parse(Bt(0x13, -4)); Ok(p.Percent == 35 && p.Power == Power.Charging && p.RawTemp == -4 && p.Bluetooth, "bluetooth charging, negative temperature");
            Ok(PadState.Parse(Usb(0x0A, 0)).Percent == 100, "level 10 = 100 %"); Ok(PadState.Parse(Usb(0x25, 0)).Percent == 100, "full");
            Ok(PadState.Parse(Usb(0xF0, 0)).Power == Power.Error, "charging error");
            var bad = Bt(0x07, 30); bad[20] ^= 1; Ok(PadState.Parse(bad) == null, "corrupt bluetooth report rejected");
            var shortBt = new byte[78]; shortBt[0] = 1; Ok(PadState.Parse(shortBt) == null, "short bluetooth report carries no battery");
            Ok(DualSenseReader.IsDualSense(@"\\?\hid#vid_054c&pid_0ce6&mi_03#x") && DualSenseReader.IsDualSense(@"\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&0002054c_pid&0ce6#x") && !DualSenseReader.IsDualSense(@"\\?\hid#vid_054c&pid_09cc#x"), "usb and bluetooth ids");

            // A controller that really loses 10 % every 40 minutes, polled every 15 s.
            var e = new Estimator(false, 10, 4.8); DateTime t0 = new DateTime(2026, 1, 1); double min = 0;
            Func<double, int> truth = m => Math.Max(0, (int)Math.Floor((85 - m / 4.0) / 10) * 10);
            e.Update(t0, truth(0)); Ok(Near(e.Minutes(), 85 * 4.8, 1) && !e.Learned, "first guess from the default");
            for (; min < 100; min += 0.25) e.Update(t0.AddMinutes(min), truth(min));
            Ok(e.Learned && Near(e.Minutes(), 340 - 100, 8), "learned drain, remaining " + e.Minutes());
            int n = e.Samples; e.Update(t0.AddMinutes(min + 600), 10); Ok(e.Samples == n, "a gap teaches nothing");
            e.Update(t0.AddMinutes(min + 600.25), 20); e.Update(t0.AddMinutes(min + 600.5), 10); Ok(e.Samples == n && e.Minutes() < 20 * 4, "flicker ignored");
            var up = new Estimator(true, 10, 1.8); up.Update(t0, 50); Ok(Near(up.Minutes(), 45 * 1.8, 0.1), "time to full");
            var o = new Estimator(false, 1, 0); o.Update(t0, 90); Ok(o.Minutes() == null, "unknown device: no invented time");
            for (min = 0; min < 90; min += 0.25) o.Update(t0.AddMinutes(min), 90 - 10 * (int)(min / 40)); Ok(Near(o.Minutes(), 70 * 4 - 10, 4), "headset with 10 % steps, remaining " + o.Minutes());

            var s = new Store(null); Ok(s.Celsius("x", 30) == null, "no °C before calibration");
            s.Calibrate("x", 20, 25); Ok(Near(s.Celsius("x", 28), 33, 0.01), "one-point calibration");
            s.Calibrate("x", 30, 30); Ok(Near(s.Celsius("x", 40), 35, 0.01) && Near(s.Celsius("x", 20), 25, 0.01), "two-point calibration");

            Ok(OtherDevices.Guess("Galaxy Watch6", "") == Kind.Watch && OtherDevices.Guess("WH-1000XM5", "") == Kind.Headphones && OtherDevices.Guess("Foo", " MEDIA") == Kind.Headphones, "device kinds");
            Ok(new Item { Minutes = 382 }.Time == "6g20" && new Item { Minutes = 41 }.Time == "40p", "time text");

            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                int hid = Native.HidPaths().Count; var usb = Native.DeviceIds("USB"); var pads = new DualSenseReader().ReadAll(true); var others = OtherDevices.Read();
                log.Add("info  hid=" + hid + " usb=" + usb.Count + " pads=" + pads.Count + " others=" + others.Count + " os=" + Environment.OSVersion.Version);
                foreach (var d in others) log.Add("info  " + d.Name + " " + d.Percent);
                // The computer's root node always exists: proves the property calls work.
                uint node; Ok(Native.Locate(@"HTREE\ROOT\0", out node), "device tree reachable");
                Theme.Taskbar(); Theme.Apps();
            }
            if (folder == null) return;
            foreach (bool light in new[] { false, true })
            {
                var th = new Theme(light); string k = light ? "light" : "dark";
                using (var panel = new DetailPanel(new Store(null))) using (var b = panel.Snapshot(Program.Demo(), th, 2)) b.Save(Path.Combine(folder, "panel-" + k + ".png"));
                using (var b = Strip.Render(Program.Demo().FindAll(i => i.Percent.HasValue), th, 2, 96, false))
                using (var c = new Bitmap(b.Width, b.Height)) using (var g = Graphics.FromImage(c)) { g.Clear(light ? Color.FromArgb(238, 240, 243) : Color.FromArgb(28, 30, 34)); g.DrawImage(b, 0, 0, b.Width, b.Height); c.Save(Path.Combine(folder, "strip-" + k + ".png")); }
            }
        }
    }
}
