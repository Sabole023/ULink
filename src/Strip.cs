using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace ULink
{
    /// <summary>
    /// The read-out on the taskbar. Windows 11 has no API for custom taskbar content, so this is a small
    /// transparent always-on-top window that follows the taskbar and sits left of the tray.
    /// </summary>
    class Strip : Form
    {
        readonly Store store; readonly Timer follow = new Timer { Interval = 1000 };
        readonly Native.WinEventProc hookProc; List<Item> items = new List<Item>();
        Bitmap shown; string sig; float scale; int barH; bool hover, dragging, moved; int dragX, dragOffset;
        public event Action Clicked, DevicesChanged; public event Action<Point> MenuWanted;

        public Strip(Store s)
        {
            store = s; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "ULink"; Size = new Size(1, 1);
            follow.Tick += delegate { Place(); }; hookProc = delegate { Place(); };
        }
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80000 | 0x80 | 0x8000000 | 0x8; return p; } } // layered, tool window, no activate, topmost
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e); follow.Start();
            Native.SetWinEventHook(3, 3, IntPtr.Zero, hookProc, 0, 0, 0); // foreground changes can cover the strip
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x219 && DevicesChanged != null) DevicesChanged(); // WM_DEVICECHANGE
            base.WndProc(ref m);
        }

        public void Update(List<Item> all)
        {
            items = all.FindAll(i => i.Percent.HasValue && store.Flag("show." + i.Id, true));
            // Called every two seconds: only redraw when something visible changed.
            string now = ""; foreach (var i in items) now += (int)i.Kind + Pct(i) + Sub(i) + i.Power + i.Low + "|";
            if (now != sig) { sig = now; if (shown != null) { shown.Dispose(); shown = null; } }
            Place();
        }

        static bool FullscreenApp()
        {
            IntPtr f = Native.GetForegroundWindow(); RECT r; if (f == IntPtr.Zero || !Native.GetWindowRect(f, out r)) return false;
            var cls = new StringBuilder(64); Native.GetClassNameW(f, cls, 64); string c = cls.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "XamlExplorerHostIslandWindow" || c == "Windows.UI.Core.CoreWindow") return false;
            Rectangle s = Screen.PrimaryScreen.Bounds;
            return r.Left <= s.Left && r.Top <= s.Top && r.Right >= s.Right && r.Bottom >= s.Bottom;
        }

        void Place()
        {
            if (IsDisposed) return;
            IntPtr bar = Native.FindWindowW("Shell_TrayWnd", null); RECT r;
            bool ok = items.Count > 0 && store.Flag("strip", true) && bar != IntPtr.Zero && Native.IsWindowVisible(bar) && Native.GetWindowRect(bar, out r) && !FullscreenApp();
            if (!ok) { if (Visible) Hide(); return; }
            Native.GetWindowRect(bar, out r);
            Rectangle scr = Screen.PrimaryScreen.Bounds;
            if (r.Bottom > scr.Bottom + 4) { if (Visible) Hide(); return; } // auto-hidden taskbar

            float sc = Native.Scale(bar); int h = r.Bottom - r.Top;
            bool redraw = shown == null || sc != scale || h != barH;
            if (redraw) { scale = sc; barH = h; if (shown != null) shown.Dispose(); shown = Render(items, Theme.Taskbar(), scale, barH, hover); }

            int right = r.Right - (int)(240 * sc); RECT t; IntPtr tray = Native.FindWindowExW(bar, IntPtr.Zero, "TrayNotifyWnd", null);
            if (tray != IntPtr.Zero && Native.GetWindowRect(tray, out t) && t.Left > r.Left + 200) right = t.Left;
            int off = dragging ? dragOffset : (int)store.Num("offset", 0);
            int x = Math.Max(r.Left, Math.Min(right - shown.Width - (int)(6 * sc) - off, r.Right - shown.Width));
            if (!Visible) { Show(); redraw = true; }
            if (redraw) Native.PushLayered(Handle, shown, x, r.Top);
            Native.SetWindowPos(Handle, new IntPtr(-1), x, r.Top, 0, 0, 0x1 | 0x10); // stay above the taskbar
        }
        void Redraw() { if (shown != null) { shown.Dispose(); shown = null; } Place(); }

        public static Bitmap Render(List<Item> items, Theme th, float s, int height, bool hover)
        {
            using (var probe = new Bitmap(1, 1)) using (var pg = Graphics.FromImage(probe))
            using (var big = Draw.Font(13 * s, true)) using (var small = Draw.Font(10.5f * s, false))
            {
                Draw.Setup(pg); float pad = 8 * s, icon = 18 * s, gap = 6 * s, w = pad; var widths = new List<float>();
                foreach (var i in items) { float tw = Math.Max(Draw.Width(pg, Pct(i), big), Draw.Width(pg, Sub(i), small)); widths.Add(tw); w += icon + gap + tw + pad * 1.4f; }
                var bmp = new Bitmap((int)Math.Ceiling(w), height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    Draw.Setup(g);
                    // Alpha 1 is invisible but keeps the whole strip clickable.
                    Draw.Fill(g, Color.FromArgb(hover ? 30 : 1, th.Text), new RectangleF(0, 4 * s, bmp.Width, height - 8 * s), hover ? 10 * s : 0);
                    float x = pad, mid = height / 2f;
                    for (int n = 0; n < items.Count; n++)
                    {
                        Item i = items[n]; Color c = th.Level(i, th.Text);
                        Draw.Icon(g, i.Kind, c, x, mid - icon / 2, icon); x += icon + gap;
                        string sub = Sub(i);
                        if (sub == "") Draw.Text(g, Pct(i), big, c, x, mid - 9 * s);
                        else { Draw.Text(g, Pct(i), big, c, x, mid - 16 * s); Draw.Text(g, sub, small, th.Dim, x, mid + 1 * s); }
                        x += widths[n] + pad * 1.4f;
                    }
                }
                return bmp;
            }
        }
        static string Pct(Item i) { return i.Percent + "%" + (i.Power == Power.Charging ? (i.Filling ? " ↑" : " ↓") : ""); }
        static string Sub(Item i)
        {
            string s = i.Short == null ? "" : "~" + i.Short;
            if (i.Celsius.HasValue) s += (s == "" ? "" : " · ") + Math.Round(i.Celsius.Value) + "°";
            return s;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Redraw(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Redraw(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dragging = true; moved = false; dragX = Cursor.Position.X; dragOffset = (int)store.Num("offset", 0);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!dragging) return; int dx = Cursor.Position.X - dragX;
            if (!moved && Math.Abs(dx) < 5) return;
            moved = true; dragOffset = Math.Max(0, dragOffset - dx); dragX = Cursor.Position.X; Place();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { if (MenuWanted != null) MenuWanted(Cursor.Position); return; }
            if (!dragging) return; dragging = false;
            if (moved) store.Set("offset", dragOffset); else if (Clicked != null) Clicked();
        }
    }
}
