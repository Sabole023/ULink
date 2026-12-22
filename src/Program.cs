using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("ULink")]
[assembly: AssemblyProduct("ULink")]
[assembly: AssemblyDescription("DualSense and device battery on the Windows 11 taskbar")]
[assembly: AssemblyVersion("1.5.2.0")]

namespace ULink
{
    static class Program
    {
        static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ULink");
        static string lastLog;

        public static void Log(Exception e)
        {
            string t = e.ToString(); if (t == lastLog) return; lastLog = t; // the poll loop repeats, one entry is enough
            try { Directory.CreateDirectory(Dir); File.AppendAllText(Path.Combine(Dir, "error.log"), DateTime.Now.ToString("s") + " " + t + Environment.NewLine); } catch (IOException) { }
        }

        [STAThread]
        static int Main(string[] a)
        {
            if (a.Length > 0 && a[0] == "--selftest") return SelfTest.Run(a.Length > 1 ? a[1] : null);
            bool first, again; using (var single = new Mutex(true, "ULink.single", out first))
            {
                if (!first && !TakeOver(single)) return 0;
                Native.EnableDpi(); Application.EnableVisualStyles();
                Application.ThreadException += (o, e) => Log(e.Exception);
                using (var app = new App(new Store(Path.Combine(Dir, "settings.txt")), a.Length > 0 && a[0] == "--demo")) { Application.Run(app); again = app.Restart; }
            }
            // Only now, with the single-instance lock released, may the new version start.
            if (again) System.Diagnostics.Process.Start(Application.ExecutablePath);
            return 0;
        }

        /// <summary>
        /// Another ULink is running. If it is an older version, this one replaces it, so opening a new download just works.
        /// </summary>
        static bool TakeOver(Mutex single)
        {
            bool older = false; int me = System.Diagnostics.Process.GetCurrentProcess().Id;
            foreach (var p in System.Diagnostics.Process.GetProcesses())
                using (p)
                    try
                    {
                        if (p.Id == me || !p.ProcessName.StartsWith("ULink", StringComparison.OrdinalIgnoreCase)) continue;
                        var v = p.MainModule.FileVersionInfo;
                        if (v.ProductName != "ULink" || new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart) >= Updater.Current) continue;
                        p.Kill(); p.WaitForExit(5000); older = true;
                    }
                    catch (System.ComponentModel.Win32Exception) { } catch (InvalidOperationException) { } // not ours to look at, or already gone
            if (!older) return false;
            try { return single.WaitOne(5000); } catch (AbandonedMutexException) { return true; }
        }

        public static List<Item> Demo()
        {
            return new List<Item> {
                new Item { Id = "d1", Name = "DualSense", Kind = Kind.Pad, Link = "Bluetooth", Power = Power.Discharging, Percent = 74, Exact = 73.6, Error = 1, Playing = true, RawTemp = 31, Celsius = 31, Minutes = 347, Learned = true },
                new Item { Id = "d2", Name = "WH-1000XM5", Kind = Kind.Headphones, Link = "Bluetooth", Percent = 60, Exact = 60, Minutes = 905, Learned = true },
                new Item { Id = "d3", Name = "Galaxy Watch6", Kind = Kind.Watch, Link = "Bluetooth", Percent = 20 },
                new Item { Id = "d4", Name = "USB Receiver", Kind = Kind.Other, Group = Link.Wireless, Link = "2.4 GHz" } };
        }
    }

    /// <summary>
    /// "Run at startup": on from the first launch until it is switched off in Settings. Task Manager keeps its own
    /// on/off mark next to the Run entry; that is respected too.
    /// </summary>
    static class AutoStart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", MarkKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        static string Command { get { return "\"" + Application.ExecutablePath + "\""; } }

        public static bool On
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) if (k == null || k.GetValue("ULink") as string != Command) return false;
                using (var k = Registry.CurrentUser.OpenSubKey(MarkKey)) { var m = k == null ? null : k.GetValue("ULink") as byte[]; return m == null || m.Length == 0 || (m[0] & 1) == 0; }
            }
        }
        public static void Set(Store s, bool on)
        {
            s.Set("autostart", on);
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) if (on) k.SetValue("ULink", Command); else k.DeleteValue("ULink", false);
            using (var k = Registry.CurrentUser.OpenSubKey(MarkKey, true)) if (k != null) k.DeleteValue("ULink", false);
        }
        /// <summary>At launch: adds the entry when wanted, and corrects it after the exe was moved. Leaves Task Manager's mark alone.</summary>
        public static void Apply(Store s)
        {
            if (!s.Flag("autostart", true)) return;
            try { using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) if (k.GetValue("ULink") as string != Command) k.SetValue("ULink", Command); s.Set("autostart", true); }
            catch (UnauthorizedAccessException e) { Program.Log(e); }
        }
    }

    class App : ApplicationContext
    {
        readonly Store store; readonly Monitor mon; readonly StripSet strips; readonly DetailPanel panel; readonly NotifyIcon tray = new NotifyIcon();
        readonly HashSet<string> warned = new HashSet<string>(); List<Item> items = new List<Item>();
        readonly Updater updater; readonly System.Windows.Forms.Timer checks = new System.Windows.Forms.Timer { Interval = 20000 };
        public bool Restart;

        public App(Store s, bool demo)
        {
            store = s; L.Vi = s.Get("lang") == "vi"; mon = new Monitor(s); strips = new StripSet(s); updater = new Updater(s, Application.ExecutablePath, !demo); panel = new DetailPanel(s);
            IntPtr force = panel.Handle; // needed for BeginInvoke before anything is visible
            strips.Clicked += x => Toggle(x.Left + x.Width / 2, x.Bar); strips.MenuWanted += (x, p) => ShowMenu(p, x.Bar); strips.Main.DevicesChanged += mon.Wake;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplaysChanged;
            panel.SettingsChanged += () => { strips.Refresh(); mon.Wake(); }; panel.ExitWanted += ExitThread;
            panel.Status = () => updater.Status; panel.RefreshWanted += () => { mon.Wake(); updater.Check(true); };
            updater.Changed += () => { try { strips.Main.BeginInvoke((Action)Updated); } catch (InvalidOperationException) { } };
            tray.MouseUp += (o, e) => { if (e.Button == MouseButtons.Left) Toggle(Cursor.Position.X, Native.MainTaskbar()); else ShowMenu(Cursor.Position, Native.MainTaskbar()); };
            int n = Math.Max(16, SystemInformation.SmallIconSize.Width); tray.Icon = Icon.FromHandle(Draw.Picture("logo.png", n, n).GetHicon());
            Apply(new List<Item>()); tray.Visible = true;
            if (demo) { Apply(Program.Demo()); return; }
            mon.Changed += l => { try { strips.Main.BeginInvoke((Action)(() => Apply(l))); } catch (InvalidOperationException) { } };
            mon.Start(); AutoStart.Apply(store); Updater.CleanUp(Application.ExecutablePath);
            // First look shortly after the start, then every three hours.
            checks.Tick += delegate { checks.Interval = 3 * 3600 * 1000; if (store.Flag("autoupdate", true)) updater.Check(false); }; checks.Start();
            string before = store.Get("version"), now = Updater.Current.ToString(); store.Set("version", now);
            if (before != null && before != now) tray.ShowBalloonTip(5000, L.T("ULink was updated", "ULink đã cập nhật"), L.T("You now have version ", "Bạn đang dùng phiên bản ") + now, ToolTipIcon.Info);
            if (!store.Flag("welcomed", false)) { store.Set("welcomed", true); tray.ShowBalloonTip(8000, L.T("ULink is running", "ULink đang chạy"), L.T("The battery level sits next to the tray. Click it for details, drag it sideways to move it.", "Mức pin nằm cạnh khay hệ thống. Bấm để xem chi tiết, kéo ngang để đổi chỗ."), ToolTipIcon.Info); }
        }

        void Updated()
        {
            panel.Update(items);
            // An update found in the background waits until the panel is closed; Apply asks again every two seconds.
            if (updater.Ready && !Restart && (updater.Asked || !panel.Visible)) { Restart = true; ExitThread(); }
        }

        // Displays settle a moment after the event; the regular update every two seconds catches anything later.
        void DisplaysChanged(object o, EventArgs e) { try { strips.Main.BeginInvoke((Action)strips.Refresh); } catch (InvalidOperationException) { } }

        IntPtr shownOn;
        void Toggle(int x, IntPtr bar)
        {
            bool same = bar == shownOn;
            if (panel.Visible && same) { panel.Hide(); return; }
            if (same && (DateTime.UtcNow - panel.HiddenAt).TotalMilliseconds < 300) return; // the same click just closed it
            Open(x, Page.Home, bar);
        }
        void Open(int x, Page p, IntPtr bar) { shownOn = bar; mon.Wake(); panel.Update(items); panel.Popup(x, p, bar); }

        void Apply(List<Item> l)
        {
            items = l; strips.Update(l); panel.Update(l); if (updater.Ready) Updated();
            var tip = new List<string>(); foreach (var i in l) if (i.Percent.HasValue) tip.Add(i.Name + " " + i.Percent + "%" + (i.Time == null || i.Filling ? "" : " ≈ " + i.Time));
            string t = tip.Count == 0 ? L.T("ULink: no battery to show", "ULink: chưa có thiết bị báo pin") : string.Join("\n", tip.ToArray());
            tray.Text = t.Length > 63 ? t.Substring(0, 62) + "…" : t;
            foreach (var i in l)
            {
                if (!i.Low) { if (i.Percent.HasValue) warned.Remove(i.Id); continue; }
                if (warned.Add(i.Id) && store.Flag("warn", true))
                    tray.ShowBalloonTip(8000, i.Name + ": " + i.Percent + "%", i.Time == null ? L.T("Charge it soon.", "Nên cắm sạc sớm.") : L.T("About " + i.Time + " left.", "Dùng được khoảng " + i.Time + " nữa."), ToolTipIcon.Warning);
            }
        }

        void ShowMenu(Point p, IntPtr bar)
        {
            var m = new ContextMenuStrip();
            m.Items.Add(L.T("Open ULink", "Mở ULink"), null, delegate { Open(p.X, Page.Home, bar); });
            m.Items.Add(L.T("Settings", "Cài đặt"), null, delegate { Open(p.X, Page.Settings, bar); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(L.T("Exit", "Thoát"), null, delegate { ExitThread(); });
            m.Closed += delegate { strips.Main.BeginInvoke((Action)m.Dispose); };
            Native.SetForegroundWindow(m.Handle); m.Show(p);
        }
        protected override void ExitThreadCore() { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplaysChanged; checks.Stop(); mon.Stop(); tray.Visible = false; tray.Dispose(); base.ExitThreadCore(); }
    }
}
