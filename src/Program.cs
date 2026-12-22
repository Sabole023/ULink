using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("ULink")]
[assembly: AssemblyProduct("ULink")]
[assembly: AssemblyDescription("DualSense and device battery on the Windows 11 taskbar")]
[assembly: AssemblyVersion("1.0.0.0")]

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

    class App : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        readonly Store store; readonly Monitor mon; readonly Strip strip; readonly DetailPanel panel; readonly NotifyIcon tray = new NotifyIcon();
        readonly HashSet<string> warned = new HashSet<string>(); List<Item> items = new List<Item>(); IntPtr icon; string iconSig;

        public App(Store s, bool demo)
        {
            store = s; mon = new Monitor(s); strip = new Strip(s); panel = new DetailPanel(s);
            IntPtr force = strip.Handle; force = panel.Handle; // needed for BeginInvoke before anything is visible
            strip.Clicked += () => Toggle(strip.Left + strip.Width / 2); strip.MenuWanted += p => ShowMenu(p); strip.DevicesChanged += mon.Wake;
            panel.MenuWanted += p => ShowMenu(p); panel.SettingsChanged += () => { strip.Update(items); mon.Wake(); };
            tray.MouseUp += (o, e) => { if (e.Button == MouseButtons.Left) Toggle(Cursor.Position.X); else ShowMenu(Cursor.Position); };
            Apply(new List<Item>()); tray.Visible = true;
            if (demo) { Apply(Program.Demo()); return; }
            mon.Changed += l => { try { strip.BeginInvoke((Action)(() => Apply(l))); } catch (InvalidOperationException) { } };
            mon.Start();
            if (!store.Flag("welcomed", false)) { store.Set("welcomed", true); tray.ShowBalloonTip(8000, "ULink đang chạy", "Mức pin nằm cạnh khay hệ thống. Bấm vào để xem chi tiết, kéo ngang để đổi chỗ.", ToolTipIcon.Info); }
        }

        void Toggle(int x)
        {
            if (panel.Visible) { panel.Hide(); return; }
            if ((DateTime.UtcNow - panel.HiddenAt).TotalMilliseconds < 300) return; // the same click just closed it
            mon.Wake(); panel.Update(items); panel.Popup(x);
        }

        void Apply(List<Item> l)
        {
            items = l; strip.Update(l); panel.Update(l);
            Item main = l.Find(i => i.IsPad && i.Percent.HasValue) ?? l.Find(i => i.Percent.HasValue);
            var tip = new List<string>(); foreach (var i in l) if (i.Percent.HasValue) tip.Add(i.Name + " " + i.Percent + "%" + (i.Short == null ? "" : " ~" + i.Short));
            string t = tip.Count == 0 ? "ULink: chưa có thiết bị báo pin" : string.Join("\n", tip.ToArray());
            tray.Text = t.Length > 63 ? t.Substring(0, 62) + "…" : t;
            TrayIcon(main);
            foreach (var i in l)
            {
                if (!i.Low) { if (i.Percent.HasValue) warned.Remove(i.Id); continue; }
                if (warned.Add(i.Id) && store.Flag("warn", true) && store.Flag("show." + i.Id, true))
                    tray.ShowBalloonTip(8000, i.Name + " còn " + i.Percent + "%", i.Long == null ? "Nên cắm sạc sớm." : "Dùng được khoảng " + i.Long + " nữa.", ToolTipIcon.Warning);
            }
        }

        void TrayIcon(Item i)
        {
            string sig = i == null ? "-" : i.Percent + "|" + i.Power; if (sig == iconSig) return; iconSig = sig;
            int n = Math.Max(16, SystemInformation.SmallIconSize.Width); Theme th = Theme.Taskbar();
            using (var b = new Bitmap(n, n))
            {
                using (var g = Graphics.FromImage(b))
                {
                    Draw.Setup(g);
                    if (i == null) Draw.Icon(g, Kind.Pad, th.Text, 0, 0, n);
                    else
                    {
                        string t = i.Percent.ToString();
                        using (var f = Draw.Font(n * (t.Length > 2 ? 0.56f : 0.78f), true))
                        { SizeF z = g.MeasureString(t, f, 999, StringFormat.GenericTypographic); Draw.Text(g, t, f, th.Level(i, th.Text), (n - z.Width) / 2, (n - z.Height) / 2); }
                    }
                }
                IntPtr old = icon; icon = b.GetHicon(); tray.Icon = Icon.FromHandle(icon); if (old != IntPtr.Zero) Native.DestroyIcon(old);
            }
        }

        void ShowMenu(Point p)
        {
            var m = new ContextMenuStrip();
            Check(m, "Hiện trên taskbar", store.Flag("strip", true), v => { store.Set("strip", v); strip.Update(items); });
            Check(m, "Báo khi pin yếu", store.Flag("warn", true), v => store.Set("warn", v));
            Check(m, "Chạy cùng Windows", AutoStart, v => AutoStart = v);
            Check(m, "Đọc pin tay cầm qua Bluetooth", store.Flag("fullmode", true), v => { store.Set("fullmode", v); mon.Wake(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Đưa về cạnh khay hệ thống", null, delegate { store.Set("offset", 0); strip.Update(items); });
            m.Items.Add("Làm mới", null, delegate { mon.Wake(); });
            m.Items.Add("Thoát ULink", null, delegate { ExitThread(); });
            m.Closed += delegate { strip.BeginInvoke((Action)m.Dispose); };
            Native.SetForegroundWindow(m.Handle); m.Show(p);
        }
        static void Check(ContextMenuStrip m, string text, bool on, Action<bool> set) { var i = new ToolStripMenuItem(text) { Checked = on }; i.Click += delegate { set(!on); }; m.Items.Add(i); }

        static bool AutoStart
        {
            get { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && (k.GetValue("ULink") as string) == "\"" + Application.ExecutablePath + "\""; }
            set { using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey)) if (value) k.SetValue("ULink", "\"" + Application.ExecutablePath + "\""); else k.DeleteValue("ULink", false); }
        }
        protected override void ExitThreadCore() { mon.Stop(); tray.Visible = false; tray.Dispose(); base.ExitThreadCore(); }
    }
}
