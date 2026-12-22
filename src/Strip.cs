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
        readonly Native.WinEventProc hookProc; Item item;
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

        /// <summary>The one device shown on the taskbar: the pinned one, or the controller until something is pinned.</summary>
        public static string PinnedId(Store s, List<Item> all)
        {
            string id = s.Get("pin"); if (id != null) return id;
            Item pad = all.Find(i => i.IsPad); return pad == null ? null : pad.Id;
        }

        public void Update(List<Item> all)
        {
            string id = PinnedId(store, all); item = all.Find(i => i.Id == id && i.Percent.HasValue);
            // Called every two seconds: only redraw when something visible changed.
            string now = item == null ? "" : item.Id + item.Percent + item.Power + item.Filling + item.Low;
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
            bool ok = item != null && store.Flag("strip", true) && bar != IntPtr.Zero && Native.IsWindowVisible(bar) && Native.GetWindowRect(bar, out r) && !FullscreenApp();
            if (!ok) { if (Visible) Hide(); return; }
            Native.GetWindowRect(bar, out r);
            Rectangle scr = Screen.PrimaryScreen.Bounds;
            if (r.Bottom > scr.Bottom + 4) { if (Visible) Hide(); return; } // auto-hidden taskbar

            float sc = Native.Scale(bar); int h = r.Bottom - r.Top;
            bool redraw = shown == null || sc != scale || h != barH;
            if (redraw) { scale = sc; barH = h; if (shown != null) shown.Dispose(); shown = Render(item, Theme.Taskbar(), scale, barH, hover); }

            int right = r.Right - (int)(240 * sc); RECT t; IntPtr tray = Native.FindWindowExW(bar, IntPtr.Zero, "TrayNotifyWnd", null);
            if (tray != IntPtr.Zero && Native.GetWindowRect(tray, out t) && t.Left > r.Left + 200) right = t.Left;
            int off = dragging ? dragOffset : (int)store.Num("offset", 0);
            int x = Math.Max(r.Left, Math.Min(right - shown.Width - (int)(6 * sc) - off, r.Right - shown.Width));
            if (!Visible) { Show(); redraw = true; }
            if (redraw) Native.PushLayered(Handle, shown, x, r.Top);
            Native.SetWindowPos(Handle, new IntPtr(-1), x, r.Top, 0, 0, 0x1 | 0x10); // stay above the taskbar
        }
        void Redraw() { if (shown != null) { shown.Dispose(); shown = null; } Place(); }

        public static Bitmap Render(Item i, Theme th, float s, int height, bool hover)
        {
            using (var probe = new Bitmap(1, 1)) using (var pg = Graphics.FromImage(probe)) using (var f = Draw.Font(14 * s, true))
            {
                Draw.Setup(pg); string t = i.Percent + "%"; bool bolt = i.Power == Power.Charging && i.Filling;
                float pad = 9 * s, icon = (i.IsPad ? 30 : 20) * s, gap = 7 * s, tw = Draw.Width(pg, t, f), w = pad + icon + gap + tw + (bolt ? 14 * s : 0) + pad;
                var bmp = new Bitmap((int)Math.Ceiling(w), height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    Draw.Setup(g); float mid = height / 2f;
                    // Alpha 1 is invisible but keeps the whole strip clickable.
                    Draw.Fill(g, Color.FromArgb(hover ? 30 : 1, th.Text), new RectangleF(0, 4 * s, bmp.Width, height - 8 * s), hover ? 10 * s : 0);
                    if (i.IsPad) { int iw = (int)Math.Round(icon), ih = (int)Math.Round(icon * 117 / 184); g.DrawImage(Draw.Picture("controller-small.png", iw, ih), new Rectangle((int)pad, (int)Math.Round(mid - ih / 2f), iw, ih)); }
                    else Draw.Icon(g, i.Kind, th.Text, pad, mid - icon / 2, icon);
                    float x = pad + icon + gap; Draw.Text(g, t, f, th.Level(i, th.Text), x, mid - 10 * s);
                    if (bolt) Draw.Symbol(g, "bolt", th.Green, x + tw + 2 * s, mid - 6 * s, 12 * s);
                }
                return bmp;
            }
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
