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
[assembly: AssemblyVersion("1.3.0.0")]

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
            bool first; using (new Mutex(true, "ULink.single", out first))
            {
                if (!first) return 0;
                Native.EnableDpi(); Application.EnableVisualStyles();
                Application.ThreadException += (o, e) => Log(e.Exception);
                using (var app = new App(new Store(Path.Combine(Dir, "settings.txt")), a.Length > 0 && a[0] == "--demo")) Application.Run(app);
            }
            return 0;
        }

        public static List<Item> Demo()
        {
            return new List<Item> {
                new Item { Id = "d1", Name = "DualSense", Kind = Kind.Pad, Link = "Bluetooth", Power = Power.Discharging, Percent = 74, Exact = 73.6, Error = 1, Playing = true, RawTemp = 31, Celsius = 31, Minutes = 347, Learned = true },
                new Item { Id = "d2", Name = "WH-1000XM5", Kind = Kind.Headphones, Link = "Bluetooth", Percent = 60, Exact = 60, Minutes = 905, Learned = true },
                new Item { Id = "d3", Name = "Galaxy Watch6", Kind = Kind.Watch, Link = "Bluetooth", Percent = 20 },
                new Item { Id = "d4", Name = "USB Receiver", Kind = Kind.Other, Link = "USB" } };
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
        readonly Store store; readonly Monitor mon; readonly Strip strip; readonly DetailPanel panel; readonly NotifyIcon tray = new NotifyIcon();
        readonly HashSet<string> warned = new HashSet<string>(); List<Item> items = new List<Item>();

        public App(Store s, bool demo)
        {
            store = s; L.Vi = s.Get("lang") == "vi"; mon = new Monitor(s); strip = new Strip(s); panel = new DetailPanel(s);
            IntPtr force = strip.Handle; force = panel.Handle; // needed for BeginInvoke before anything is visible
            strip.Clicked += () => Toggle(strip.Left + strip.Width / 2); strip.MenuWanted += ShowMenu; strip.DevicesChanged += mon.Wake;
            panel.SettingsChanged += () => { strip.Update(items); mon.Wake(); }; panel.ExitWanted += ExitThread;
            tray.MouseUp += (o, e) => { if (e.Button == MouseButtons.Left) Toggle(Cursor.Position.X); else ShowMenu(Cursor.Position); };
            int n = Math.Max(16, SystemInformation.SmallIconSize.Width); tray.Icon = Icon.FromHandle(Draw.Picture("logo.png", n, n).GetHicon());
            Apply(new List<Item>()); tray.Visible = true;
            if (demo) { Apply(Program.Demo()); return; }
            mon.Changed += l => { try { strip.BeginInvoke((Action)(() => Apply(l))); } catch (InvalidOperationException) { } };
            mon.Start(); AutoStart.Apply(store);
            if (!store.Flag("welcomed", false)) { store.Set("welcomed", true); tray.ShowBalloonTip(8000, L.T("ULink is running", "ULink đang chạy"), L.T("The battery level sits next to the tray. Click it for details, drag it sideways to move it.", "Mức pin nằm cạnh khay hệ thống. Bấm để xem chi tiết, kéo ngang để đổi chỗ."), ToolTipIcon.Info); }
        }

        void Toggle(int x)
        {
            if (panel.Visible) { panel.Hide(); return; }
            if ((DateTime.UtcNow - panel.HiddenAt).TotalMilliseconds < 300) return; // the same click just closed it
            Open(x, Page.Home);
        }
        void Open(int x, Page p) { mon.Wake(); panel.Update(items); panel.Popup(x, p); }

        void Apply(List<Item> l)
        {
            items = l; strip.Update(l); panel.Update(l);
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

        void ShowMenu(Point p)
        {
            var m = new ContextMenuStrip();
            m.Items.Add(L.T("Open ULink", "Mở ULink"), null, delegate { Open(p.X, Page.Home); });
            m.Items.Add(L.T("Settings", "Cài đặt"), null, delegate { Open(p.X, Page.Settings); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(L.T("Exit", "Thoát"), null, delegate { ExitThread(); });
            m.Closed += delegate { strip.BeginInvoke((Action)m.Dispose); };
            Native.SetForegroundWindow(m.Handle); m.Show(p);
        }
        protected override void ExitThreadCore() { mon.Stop(); tray.Visible = false; tray.Dispose(); base.ExitThreadCore(); }
    }
}
