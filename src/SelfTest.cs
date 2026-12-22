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

        /// <summary>A pretend controller with its own true charge, read every 2 s exactly like the real one.</summary>
        class FakePad
        {
            public double Soc; public bool Plug, Use = true; public double PlayRate = 15, IdleRate = 8, ChargeRate = 30; public Func<double, double> Curve = x => 1;
            public PadBattery B = new PadBattery(); public DateTime T = new DateTime(2026, 1, 1); public double WorstShown, BiggestJump; public bool WentUp; double prev = -1;
            public int Level { get { return Soc >= 97 ? 10 : (int)(Soc / 10); } }
            public void Run(double minutes)
            {
                WorstShown = 0; BiggestJump = 0; WentUp = false;
                for (double s = 0; s < minutes * 60; s += 2)
                {
                    double r = (Plug ? ChargeRate : 0) - (Use ? PlayRate : IdleRate);
                    Soc = Math.Max(0, Math.Min(100, Soc + r * Curve(Soc) * 2 / 3600)); T = T.AddSeconds(2);
                    B.Update(T, Level, Plug && Soc < 100, Plug && Soc >= 100, Use);
                    if (prev >= 0) { BiggestJump = Math.Max(BiggestJump, Math.Abs(B.Percent - prev)); if (B.Percent > prev + 1e-9) WentUp = true; }
                    prev = B.Percent; WorstShown = Math.Max(WorstShown, Math.Abs(B.Percent - Soc));
                }
            }
        }
        static string N(double? v) { return v.HasValue ? v.Value.ToString("0.0") : "-"; }

        static void Simulate()
        {
            var f = new FakePad { Soc = 88 }; f.Run(5);
            Ok(f.WorstShown <= 5, "first minutes: within half a step, off by " + N(f.WorstShown));
            f.Run(100); Ok(!f.WentUp && f.BiggestJump <= 0.21, "on battery the number only falls, biggest move " + f.BiggestJump.ToString("0.00"));
            f.Run(60); Ok(f.WorstShown < 1.5, "after learning: level off by at most " + N(f.WorstShown) + " %");
            double truth = f.Soc / 15 * 60; Ok(Math.Abs(f.B.MinutesToEmpty(false).Value - truth) < truth * 0.07, "time left " + N(f.B.MinutesToEmpty(false)) + " min, truth " + N(truth));

            // Plug in and keep playing: net 15 %/h, then put it down: net 22 %/h.
            f.Plug = true; double before = f.Soc; f.Run(150); Ok(f.Soc > before && f.WorstShown < 6 && f.BiggestJump <= 0.21, "charging while playing rises, worst " + N(f.WorstShown));
            f.Run(20); Ok(f.WorstShown < 2.5 && f.B.MinutesToFull() != null, "charging while playing, learned: off by " + N(f.WorstShown));
            double unplug = f.Soc / 15 * 60; Ok(Math.Abs(f.B.MinutesToEmpty(false).Value - unplug) < unplug * 0.1, "if unplugged now " + N(f.B.MinutesToEmpty(false)) + " min, truth " + N(unplug));

            // Weak port: plugged in but still losing charge.
            var w = new FakePad { Soc = 65, Plug = true, ChargeRate = 5 }; w.Run(150);
            Ok(w.B.MinutesToFull() == null && Math.Abs(w.B.MinutesToEmpty(true).Value - w.Soc / 10 * 60) < 60, "weak port: time to empty " + N(w.B.MinutesToEmpty(true)) + ", truth " + N(w.Soc / 10 * 60));

            // Uneven battery (falls faster at the bottom), three full cycles: the shape is learned too.
            var u = new FakePad { Soc = 100, Curve = x => x < 30 ? 1.5 : 0.85 };
            for (int c = 0; c < 4; c++) { u.Plug = false; while (u.Soc > 4) u.Run(5); u.Plug = true; u.Use = false; while (u.Soc < 100) u.Run(5); u.Use = true; }
            u.Plug = false; u.Run(60); double left = 0; for (double x = u.Soc; x > 0; x -= 0.05) left += 0.05 / (15 * u.Curve(x)) * 60;
            Ok(Math.Abs(u.B.MinutesToEmpty(false).Value - left) < left * 0.08, "uneven battery: " + N(u.B.MinutesToEmpty(false)) + " min, truth " + N(left));

            // Restart in the middle of a step, and a flickering step.
            var g = new PadBattery(); g.Load(f.B.Save()); g.Update(f.T.AddMinutes(1), f.Level, true, false, true); Ok(Math.Abs(g.Percent - f.B.Percent) < 1, "restart keeps the level");
            var h = new PadBattery(); DateTime t = new DateTime(2026, 1, 1); for (int i = 0; i < 300; i++) h.Update(t.AddSeconds(i * 2), i % 6 == 3 ? 6 : 7, false, false, true); Ok(h.Percent >= 70, "flicker does not count as a step");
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

            var e = new Estimator(false, 10, 4.8); DateTime t0 = new DateTime(2026, 1, 1); double min = 0;
            for (; min < 100; min += 0.25) e.Update(t0.AddMinutes(min), Math.Max(0, (int)Math.Floor((85 - min / 4.0) / 10) * 10));
            Ok(e.Learned, "device estimator learns");
            int n = e.Samples; e.Update(t0.AddMinutes(min + 600), 10); Ok(e.Samples == n, "a gap teaches nothing");
            e.Update(t0.AddMinutes(min + 600.25), 20); e.Update(t0.AddMinutes(min + 600.5), 10); Ok(e.Samples == n && e.Minutes() < 20 * 4, "flicker ignored");
            var up = new Estimator(true, 10, 1.8); up.Update(t0, 50); Ok(Near(up.Minutes(), 45 * 1.8, 0.1), "time to full");
            var o = new Estimator(false, 1, 0); o.Update(t0, 90); Ok(o.Minutes() == null, "unknown device: no invented time");
            for (min = 0; min < 90; min += 0.25) o.Update(t0.AddMinutes(min), 90 - 10 * (int)(min / 40)); Ok(Near(o.Minutes(), 70 * 4 - 10, 4), "headset with 10 % steps, remaining " + o.Minutes());

            Simulate();
            var s = new Store(null); Ok(s.Celsius("x", 30) == null, "no °C before calibration");
            s.Calibrate("x", 20, 25); Ok(Near(s.Celsius("x", 28), 33, 0.01), "one-point calibration");
            s.Calibrate("x", 30, 30); Ok(Near(s.Celsius("x", 40), 35, 0.01) && Near(s.Celsius("x", 20), 25, 0.01), "two-point calibration");

            Ok(OtherDevices.Guess("Galaxy Watch6", "") == Kind.Watch && OtherDevices.Guess("WH-1000XM5", "") == Kind.Headphones && OtherDevices.Guess("Foo", " MEDIA") == Kind.Headphones && OtherDevices.Guess("DGM20 USB Microphone", " MEDIA") == Kind.Mic && OtherDevices.Guess("USB Headphones", "") == Kind.Headphones, "device kinds");
            Ok(OtherDevices.HowLinked("DGM20 USB Microphone", " USB MEDIA", "") == Link.Wired && OtherDevices.HowLinked("Pulsar X2H Wired Medium", " USB", "") == Link.Wired && OtherDevices.HowLinked("Wireless 2.4G Dongle", " USB", "") == Link.Wireless
                && OtherDevices.HowLinked("TP-Link UB500 Adapter", " Bluetooth", "") == Link.Parts && OtherDevices.HowLinked("ITE Device", " HIDClass", @" USB\VID_048D&PID_5702") == Link.Parts, "device groups");
            Ok(new Item { Minutes = 382 }.Time == "6h 22m" && new Item { Minutes = 41 }.Time == "41m", "time text");
            L.Vi = true; Ok(new Item { Minutes = 382 }.Time == "6 giờ 22 phút", "vietnamese time text"); L.Vi = false;
            var ps = new Store(null); var pl = Program.Demo(); Ok(Strip.PinnedId(ps, pl) == "d1", "controller is pinned by default"); ps.Set("pin", "d2"); Ok(Strip.PinnedId(ps, pl) == "d2", "only the chosen device is pinned");

            string h64 = new string('a', 64); Func<string, string, string> json = (tag, name) => "{\"tag_name\": \"" + tag + "\",\"name\":\"ULink " + tag + "\",\"assets\":[{\"name\":\"" + name + "\",\"size\":5,\"digest\":\"sha256:" + h64 + "\"}]}";
            var rel = Release.Parse(json("v1.10.0", "ULink.exe")); Ok(rel != null && rel.Version > new Version(1, 9, 0) && rel.Sha256 == h64, "release information read, 1.10 is newer than 1.9");
            Ok(Release.Parse(json("v9.0.0", "other.exe")) == null && Release.Parse("{}") == null && Release.Parse(json("latest", "ULink.exe")) == null, "release without a usable exe ignored");
            string tmp = Path.GetTempFileName(); File.WriteAllText(tmp, "not ulink"); bool refused = false; try { Updater.Verify(tmp, rel); } catch (InvalidDataException) { refused = true; } File.Delete(tmp); Ok(refused, "wrong download refused");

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
            Func<List<Item>> desk = () => { var l = Program.Demo().GetRange(0, 2); foreach (var d in new[] { "DGM20 USB Microphone", "ITE Device", "Pulsar X2H Wired Medium", "TP-Link UB500 Adapter", "Wireless 2.4G Dongle" }) l.Add(new Item { Id = d, Name = d, Link = "USB", Kind = OtherDevices.Guess(d, ""), Group = OtherDevices.HowLinked(d, "", d.StartsWith("ITE") ? "VID_048D" : "") }); return l; };
            Func<List<Item>> charging = () => { var l = Program.Demo(); l.RemoveRange(2, 2); Item c = l[0]; c.Power = Power.Charging; c.Cable = c.Filling = true; c.Link = "USB"; c.Minutes = 78; c.Unplugged = 347; c.Exact = 58.4; c.Percent = 58; c.Celsius = null; return l; };
            foreach (bool light in new[] { false, true })
            {
                var th = new Theme(light); string k = light ? "light" : "dark";
                Shot(folder, "home-" + k, Program.Demo(), th, Page.Home, "d1"); Shot(folder, "settings-" + k, Program.Demo(), th, Page.Settings, null);
                L.Vi = true; Shot(folder, "vi-charging-" + k, charging(), th, Page.Home, "d1"); Shot(folder, "vi-settings-" + k, Program.Demo(), th, Page.Settings, null); L.Vi = false;
                Shot(folder, "desk-" + k, desk(), th, Page.Home, "d1"); Shot(folder, "temp-" + k, Program.Demo(), th, Page.Temperature, null); Shot(folder, "none-" + k, new List<Item>(), th, Page.Home, null);
                foreach (var i in new[] { Program.Demo()[0], charging()[0], Program.Demo()[1] })
                    using (var b = Strip.Render(i, th, 2, 96, false))
                    using (var c = new Bitmap(b.Width, b.Height)) using (var g = Graphics.FromImage(c)) { g.Clear(light ? Color.FromArgb(226, 232, 250) : Color.FromArgb(28, 30, 34)); g.DrawImage(b, 0, 0, b.Width, b.Height); c.Save(Path.Combine(folder, "strip-" + k + "-" + i.Percent + ".png")); }
            }
        }
        static void Shot(string folder, string name, List<Item> l, Theme th, Page p, string pin)
        {
            var st = new Store(null); if (pin != null) st.Set("pin", pin); if (L.Vi) st.Set("lang", "vi"); if (name.StartsWith("desk")) st.Set("group.wired", true);
            using (var panel = new DetailPanel(st) { Status = () => name.StartsWith("desk") ? L.T("Up to date", "Đã mới nhất") : null }) using (var b = panel.Snapshot(l, th, 2, p)) b.Save(Path.Combine(folder, name + ".png"));
        }
    }
}
