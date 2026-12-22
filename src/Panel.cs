using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ULink
{
    enum Page { Home, Settings, Temperature }

    /// <summary>The fly-out: controller on top, other devices below, Settings and Exit at the bottom.</summary>
    class DetailPanel : Form
    {
        const int Corner = 20, Shade = 16; // corner radius; room around the panel for its shadow
        const int W = 340; // everything here is laid out in 96-dpi units and scaled when drawn
        class Hit { public RectangleF Area; public Action Do; public string Tip; }

        readonly Store store; List<Item> items = new List<Item>(); Theme th; float s = 1; float scroll, content, homeHeight; Page page;
        readonly List<Hit> hits = new List<Hit>(); PointF mouse = new PointF(-1, -1); Hit hot; readonly ToolTip tips = new ToolTip();
        string open; double room = 25; // expanded device row; temperature being typed in
        readonly Timer watch = new Timer { Interval = 100 }; DateTime openedAt; IntPtr front; Screen screen = Screen.PrimaryScreen;
        public DateTime HiddenAt; public event Action SettingsChanged, ExitWanted, RefreshWanted; public Func<string> Status = () => null;

        public DetailPanel(Store st)
        {
            store = st; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; DoubleBuffered = true; Text = "ULink"; KeyPreview = true;
            watch.Tick += delegate { CloseWhenLeft(); };
        }
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80 | 0x80000; return p; } }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible) { watch.Stop(); HiddenAt = DateTime.UtcNow; } }

        /// <summary>
        /// Closes on a click elsewhere or when another window comes to the front. Windows may refuse to make the
        /// panel the active window and reports it as deactivated right away, so OnDeactivate cannot be used here.
        /// </summary>
        void CloseWhenLeft()
        {
            if ((DateTime.UtcNow - openedAt).TotalMilliseconds < 400) { front = Native.GetForegroundWindow(); return; }
            bool pressed = (Native.GetAsyncKeyState(1) & 0x8000) != 0 || (Native.GetAsyncKeyState(2) & 0x8000) != 0;
            IntPtr now = Native.GetForegroundWindow();
            if ((pressed && !Rectangle.Inflate(Bounds, -M, -M).Contains(Cursor.Position)) || (now != front && now != Handle && now != IntPtr.Zero)) Hide();
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Hide(); }

        public void Update(List<Item> all) { items = all; if (Visible) Relayout(); }
        public void Popup(int centerX, Page p, IntPtr bar)
        {
            if (Visible) Hide(); // moving over from another display
            screen = Native.IsWindow(bar) ? Screen.FromHandle(bar) : Screen.PrimaryScreen; s = Native.IsWindow(bar) ? Native.Scale(bar) : 1; th = Theme.Apps(); BackColor = th.Bottom; page = p; scroll = 0; mouse = new PointF(-1, -1);
            Relayout(); Rectangle wa = screen.WorkingArea;
            int w = Width - 2 * M;
            Left = Math.Max(wa.Left + 8, Math.Min(centerX - w / 2, wa.Right - w - (int)(12 * s))) - M;
            openedAt = DateTime.UtcNow; watch.Start(); Repaint(true); Show(); Activate(); Native.SetForegroundWindow(Handle);
        }
        void Relayout()
        {
            Measure(); Rectangle wa = screen.WorkingArea; float h = Math.Min(content, wa.Height / s - 24); scroll = Math.Max(0, Math.Min(scroll, content - h));
            var size = new Size((int)(W * s) + 2 * M, (int)(h * s) + 2 * M); if (Size != size) Size = size;
            int top = wa.Bottom - size.Height + M - (int)(12 * s); if (Top != top) Top = top;
            Repaint();
        }
        void Measure()
        {
            using (var b = new Bitmap(1, 1)) using (var g = Graphics.FromImage(b)) { content = Render(g); if (page == Page.Home) homeHeight = content; }
        }
        void Go(Page p) { page = p; scroll = 0; if (Visible) Relayout(); }
        void Changed() { if (SettingsChanged != null) SettingsChanged(); if (Visible) Relayout(); }

        protected override void OnMouseWheel(MouseEventArgs e) { scroll = Math.Max(0, Math.Min(scroll - e.Delta / 2f, content - (Height - 2 * M) / s)); Repaint(); }
        int M { get { return (int)(Shade * s); } }
        /// <summary>The panel is a window with per-pixel transparency, so its corners and shadow are smooth on every Windows version.</summary>
        void Repaint(bool force = false)
        {
            if (th == null || !(Visible || force)) return;
            using (var b = Compose(Width - 2 * M, Height - 2 * M)) Native.PushLayered(Handle, b, Left, Top);
        }
        Bitmap Compose(int w, int h)
        {
            var bmp = new Bitmap(w + 2 * M, h + 2 * M, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); float d = 2 * Corner * s;
            using (var inside = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(inside)) { g.ScaleTransform(s, s); g.TranslateTransform(0, -scroll); Render(g); }
                using (var g = Graphics.FromImage(bmp)) using (var fill = new TextureBrush(inside))
                {
                    Draw.Setup(g); var r = new RectangleF(M, M, w, h);
                    for (int k = Shade - 2; k > 0; k--) // stacked faint outlines make a soft shadow, a little lower than the panel
                        Draw.Fill(g, Color.FromArgb((th.IsLight ? 1 : 2) + (Shade - k) / 3, 10, 20, 70), new RectangleF(r.X - k * s, r.Y - k * s + Math.Min(3, Shade - k) * s, r.Width + 2 * k * s, r.Height + 2 * k * s), d + 2 * k * s);
                    fill.TranslateTransform(M, M); using (var p = Draw.Round(r, d)) g.FillPath(fill, p);
                    using (var pen = new Pen(Color.FromArgb(th.IsLight ? 210 : 50, 255, 255, 255), Math.Max(1, s))) using (var p = Draw.Round(RectangleF.Inflate(r, -s / 2, -s / 2), d - s)) g.DrawPath(pen, p);
                }
            }
            return bmp;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            mouse = new PointF((e.X - M) / s, (e.Y - M) / s + scroll); Hit now = hits.Find(h => h.Area.Contains(mouse));
            if ((now == null) == (hot == null) && (now == null || now.Area == hot.Area)) return;
            hot = now; Cursor = now == null ? Cursors.Default : Cursors.Hand; tips.SetToolTip(this, now == null ? null : now.Tip); Repaint();
        }
        protected override void OnMouseLeave(EventArgs e) { mouse = new PointF(-1, -1); hot = null; Repaint(); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            var at = new PointF((e.X - M) / s, (e.Y - M) / s + scroll); Hit hit = hits.Find(h => h.Area.Contains(at)); if (hit != null && e.Button == MouseButtons.Left) hit.Do();
        }

        public Bitmap Snapshot(List<Item> all, Theme theme, float scale, Page p)
        {
            items = all; th = theme; s = scale; page = Page.Home; Measure(); page = p; open = all.Count > 1 ? all[1].Id : null; Measure();
            scroll = 0; return Compose((int)(W * s), (int)(content * s));
        }

        // ---- drawing ----
        /// <summary>Registers a clickable area; drawn lighter while the mouse is over it. Later areas sit on top of earlier ones.</summary>
        void Area(Graphics g, RectangleF r, float round, string tip, Action a)
        {
            hits.Insert(0, new Hit { Area = r, Do = a, Tip = tip });
            if (r.Contains(mouse)) Draw.Fill(g, Color.FromArgb(th.IsLight ? 26 : 34, Theme.Blue), r, round);
        }

        float Render(Graphics g)
        {
            Draw.Setup(g); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit; hits.Clear();
            float h = page == Page.Home ? Home(g, true) : Math.Max(homeHeight, page == Page.Settings ? 590 : 440);
            hits.Clear(); Backdrop(g, h);
            if (page == Page.Home) Home(g, false); else if (page == Page.Settings) Settings(g, h); else Temperature(g, h);
            return h;
        }

        void Backdrop(Graphics g, float h)
        {
            using (var b = new LinearGradientBrush(new RectangleF(0, -1, W, h + 2), th.Top, th.Bottom, 65f)) g.FillRectangle(b, 0, 0, W, h);
            // Waves behind the footer.
            using (var p = new GraphicsPath())
            {
                p.AddBezier(0, h - 58, 90, h - 74, 190, h - 50, W, h - 66); p.AddLine(W, h - 66, W, h); p.AddLine(W, h, 0, h); p.CloseFigure();
                using (var b = new SolidBrush(th.Wave)) g.FillPath(b, p);
            }
            foreach (float k in new[] { 0f, 26f })
                using (var p = new GraphicsPath())
                {
                    p.AddBezier(170 + k * 1.6f, h, 236, h - 48 + k, 282, h - 34 + k, W, h - 74 + k); p.AddLine(W, h - 74 + k, W, h); p.CloseFigure();
                    using (var b = new SolidBrush(th.WaveDeep)) g.FillPath(b, p);
                }
        }

        void Header(Graphics g, string title)
        {
            using (var f = Draw.Font(17, true))
            {
                if (title == null) { Pic(g, "logo.png", 20, 14, 34, 34); float w = Draw.Text(g, "ULink", f, th.Text, 62, 19); using (var v = Draw.Font(11.5f, false)) Draw.Text(g, "v" + Updater.Current, v, th.Dim, 62 + w + 7, 19 + Draw.Ascent(f) - Draw.Ascent(v)); }
                else { Area(g, new RectangleF(14, 15, 32, 32), 10, L.T("Back", "Quay lại"), delegate { Go(Page.Home); }); Draw.Symbol(g, "back", th.Text, 22, 23, 16); Draw.Text(g, title, f, th.Text, 56, 19); }
            }
            string st = Status();
            if (st != null) using (var f = Draw.Font(11.5f, false)) { st = Draw.Fit(g, st, f, 102); Draw.Text(g, st, f, th.Dim, 256 - Draw.Width(g, st, f), 23); }
            Area(g, new RectangleF(262, 15, 32, 32), 10, L.T("Check for updates", "Kiểm tra bản mới"), delegate { if (RefreshWanted != null) RefreshWanted(); }); Draw.Symbol(g, "refresh", th.Text, 269, 22, 18);
            Area(g, new RectangleF(296, 15, 32, 32), 10, L.T("Close", "Đóng"), Hide); Draw.Symbol(g, "close", th.Text, 303, 22, 18);
        }
        void Pic(Graphics g, string name, float x, float y, float w, float h, float alpha = 1)
        {
            g.DrawImage(Draw.Picture(name, (int)Math.Round(w * s), (int)Math.Round(h * s), alpha), new RectangleF(x, y, w, h));
        }

        /// <summary>Draws the main page and returns its height. The dry run only measures.</summary>
        float Home(Graphics g, bool dry)
        {
            string pinned = Strip.PinnedId(store, items);
            Item pad = items.Find(i => i.IsPad && i.Id == pinned) ?? items.Find(i => i.IsPad && i.Percent.HasValue) ?? items.Find(i => i.IsPad);
            var rest = items.FindAll(i => i != pad); bool ok = pad != null && pad.Percent.HasValue;
            float y = ok ? 352 : 306;
            if (dry)
            {
                y += (ok ? 68 : 0) + 34; if (rest.Count == 0) y += 34;
                foreach (Item i in rest) if (i.IsPad) y += RowHeight(i);
                foreach (Link k in Links) { var l = rest.FindAll(i => !i.IsPad && i.Group == k); if (l.Count == 0) continue; y += 40; if (IsOpen(k, l)) foreach (Item i in l) y += RowHeight(i); }
                return y + 8 + 60;
            }

            foreach (float r in new[] { 156f, 122f })
                using (var b = new LinearGradientBrush(new RectangleF(0, 40, W, 200), Color.FromArgb(th.IsLight ? 90 : 20, th.IsLight ? Color.FromArgb(r > 130 ? 196 : 246, r > 130 ? 212 : 249, 255) : Color.FromArgb(120, 160, 255)), Color.FromArgb(0, th.Bottom), 90f))
                    g.FillPie(b, 170 - r, 206 - r, 2 * r, 2 * r, 180, 180);
            Header(g, null);
            Pic(g, "controller.png", 46, 48, 248, 173.6f, ok ? 1 : 0.4f);

            using (var big = Draw.Font(40, true)) using (var dec = Draw.Font(22, true)) using (var mid = Draw.Font(14, false)) using (var strong = Draw.Font(14, true)) using (var small = Draw.Font(11.5f, false))
            {
                string state = pad == null ? L.T("Not connected", "Chưa kết nối") : !ok ? L.T("Connected, no battery data", "Đã kết nối, chưa đọc được pin")
                    : pad.Power == Power.Full ? L.T("Fully charged", "Đã sạc đầy")
                    : pad.Power == Power.Charging ? (!pad.Filling ? L.T("Charger too weak", "Sạc không đủ bù") : pad.Playing ? L.T("Charging while playing", "Vừa sạc vừa chơi") : L.T("Charging", "Đang sạc"))
                    : pad.Low ? L.T("Low battery", "Pin yếu") : L.T("Connected", "Đã kết nối");
                Color sc = !ok ? th.Dim : pad.Low || (pad.Power == Power.Charging && !pad.Filling) ? th.Red : th.Green;
                float sw = Draw.Width(g, state, mid), sx = 170 - (sw + 17) / 2;
                using (var b = new SolidBrush(sc)) g.FillEllipse(b, sx, 226, 10, 10); Draw.Text(g, state, mid, sc, sx + 17, 221);

                if (!ok)
                {
                    string msg = pad != null ? pad.Problem : L.T("Plug in the USB cable, or press the PS button\nto connect over Bluetooth.", "Cắm cáp USB, hoặc bấm nút PS\nđể kết nối Bluetooth."); float my = 250;
                    foreach (string line in (msg ?? "").Split('\n')) { Draw.Center(g, line, small, th.Dim, 170, my); my += 17; }
                }
                else
                {
                    // Whole percent large, the live decimal smaller beside it.
                    double shown = Math.Floor(Math.Round(pad.Exact, 1) + 1e-6); int tenth = (int)Math.Round((pad.Exact - shown) * 10);
                    string a = shown.ToString("0"), d = (pad.Exact >= 99.95 ? "" : L.T(".", ",") + tenth) + "%"; Color pc = pad.Low ? th.Red : th.Text;
                    float aw = Draw.Width(g, a, big), dw = Draw.Width(g, d, dec), x = 170 - (aw + dw + 14 + 52) / 2;
                    Draw.Text(g, a, big, pc, x, 240); Draw.Text(g, d, dec, pc, x + aw + 1, 240 + Draw.Ascent(big) - Draw.Ascent(dec)); // same baseline
                    Draw.Battery(g, new RectangleF(x + aw + dw + 14, 255, 52, 28), pad.Exact, th.Text, th.Level(pad, Theme.Blue), 2);
                    PinButton(g, pad, 296, 255, pinned);

                    string t = pad.Power == Power.Full ? L.T("Ready to play", "Sẵn sàng chơi") : pad.Time == null ? L.T("Measuring", "Đang đo") : "≈ " + pad.Time + (pad.Filling ? L.T(" to full", " nữa là đầy") : L.T(" remaining", " còn lại"));
                    float tw = Draw.Width(g, t, mid); Draw.Symbol(g, "clock", th.Dim, 170 - (tw + 26) / 2, 295, 18); Draw.Text(g, t, mid, th.Dim, 170 - (tw + 26) / 2 + 26, 294);
                    string err = "±" + Math.Max(1, Math.Round(pad.Error)) + "%", sub = pad.Unplugged.HasValue
                        ? L.T("Unplugged now: ≈ ", "Rút sạc bây giờ: ≈ ") + Item.Span(pad.Unplugged.Value)
                        : pad.Cable ? L.T("Cable in, not charging", "Cắm cáp, không sạc") : pad.Playing ? L.T("In use", "Đang chơi") : L.T("Idle", "Đang để yên");
                    Draw.Center(g, sub + " · " + pad.Link + " · " + err + (pad.Learned || pad.Power == Power.Full ? "" : L.T(" · learning", " · đang học")), small, th.Dim, 170, 320);

                    var card = new RectangleF(16, y, 308, 54); Draw.Fill(g, th.Card, card, 16); using (var p = new Pen(th.Edge, 1)) using (var o = Draw.Round(card, 16)) g.DrawPath(p, o);
                    Area(g, card, 16, L.T("Calibrate the sensor", "Hiệu chuẩn cảm biến"), delegate { room = pad.Celsius.HasValue ? Math.Round(pad.Celsius.Value * 2) / 2 : 25; Go(Page.Temperature); });
                    Draw.Symbol(g, "thermo", th.Text, 34, y + 14, 26); Draw.Text(g, L.T("Temperature", "Nhiệt độ"), mid, th.Dim, 76, y + 17); Draw.Symbol(g, "right", th.Dim, 300, y + 19, 16);
                    using (var deg = Draw.Font(20, true))
                    {
                        if (pad.Celsius.HasValue) { string c = Math.Round(pad.Celsius.Value) + "°C"; Draw.Text(g, c, deg, th.Text, 290 - Draw.Width(g, c, deg), y + 13); }
                        else { string c = L.T("Set up", "Thiết lập"); Draw.Text(g, c, strong, th.Link, 290 - Draw.Width(g, c, strong), y + 17); }
                    }
                    y += 68;
                }

                using (var p = new Pen(th.Edge, 1)) g.DrawLine(p, 16, y, 324, y);
                Draw.Text(g, L.T("Devices", "Thiết bị khác"), mid, th.Dim, 18, y + 9); y += 34;
                if (rest.Count == 0) { Draw.Text(g, L.T("No other devices connected", "Không có thiết bị nào khác"), small, th.Dim, 18, y); y += 34; }
                foreach (Item i in rest) if (i.IsPad) y += Row(g, i, y, pinned, strong, small);
                foreach (Link k in Links)
                {
                    var l = rest.FindAll(i => !i.IsPad && i.Group == k); if (l.Count == 0) continue;
                    bool wide = IsOpen(k, l); GroupHead(g, k, l, y, wide, small); y += 36;
                    if (wide) foreach (Item i in l) y += Row(g, i, y, pinned, strong, small);
                    y += 4;
                }
                y += 8;
                Footer(g, y, mid);
                return y + 60;
            }
        }

        void Footer(Graphics g, float y, Font f)
        {
            Area(g, new RectangleF(16, y + 8, 150, 44), 14, null, delegate { Go(Page.Settings); }); Area(g, new RectangleF(182, y + 8, 142, 44), 14, null, delegate { if (ExitWanted != null) ExitWanted(); });
            string a = L.T("Settings", "Cài đặt"), b = L.T("Exit", "Thoát"); float aw = Draw.Width(g, a, f) + 30, bw = Draw.Width(g, b, f) + 30;
            Draw.Symbol(g, "gear", th.Text, 91 - aw / 2, y + 20, 20); Draw.Text(g, a, f, th.Text, 91 - aw / 2 + 30, y + 20);
            Draw.Symbol(g, "power", th.Text, 253 - bw / 2, y + 20, 20); Draw.Text(g, b, f, th.Text, 253 - bw / 2 + 30, y + 20);
            using (var p = new Pen(th.Off, 1)) g.DrawLine(p, 174, y + 17, 174, y + 43);
        }

        void PinButton(Graphics g, Item i, float x, float y, string pinned)
        {
            bool on = i.Id == pinned; var r = new RectangleF(x, y, 28, 28);
            if (on) Draw.Fill(g, Theme.Blue, r, 28);
            Area(g, r, 28, on ? L.T("Shown on the taskbar", "Đang hiện trên taskbar") : L.T("Show on the taskbar", "Hiện trên taskbar"), delegate { store.Set("pin", i.Id); store.Set("strip", true); Changed(); });
            Draw.Symbol(g, "pin", on ? Color.White : th.Dim, x + 6.5f, y + 6.5f, 15);
        }

        static readonly Link[] Links = { Link.Bluetooth, Link.Wireless, Link.Wired, Link.Parts };
        /// <summary>Groups open by themselves when they have a battery to show; after a click they stay the way they were left.</summary>
        bool IsOpen(Link k, List<Item> l) { return store.Flag("group." + k.ToString().ToLowerInvariant(), l.Exists(i => i.Percent.HasValue)); }
        void GroupHead(Graphics g, Link k, List<Item> l, float y, bool wide, Font small)
        {
            string name = k == Link.Bluetooth ? "Bluetooth" : k == Link.Wireless ? L.T("Wireless 2.4 GHz", "Không dây 2.4 GHz") : k == Link.Wired ? L.T("Wired", "Có dây") : L.T("Adapters and PC parts", "Bộ thu và linh kiện máy");
            var r = new RectangleF(16, y, 308, 34); Draw.Fill(g, th.Card, r, 14);
            Area(g, r, 14, null, delegate { store.Set("group." + k.ToString().ToLowerInvariant(), !wide); Relayout(); });
            if (k == Link.Wired) Draw.Icon(g, Kind.Other, th.Dim, 26, y + 9, 16); else Draw.Symbol(g, k.ToString(), th.Dim, 26, y + 9, 16);
            using (var f = Draw.Font(12.5f, true)) Draw.Text(g, name, f, th.Text, 52, y + 8);
            string n = l.Count.ToString(); Draw.Text(g, n, small, th.Dim, 296 - Draw.Width(g, n, small), y + 9); Draw.Symbol(g, wide ? "down" : "right", th.Dim, 303, y + 10, 14);
        }

        float RowHeight(Item i) { return i.Id == open ? 66 : 44; }
        float Row(Graphics g, Item i, float y, string pinned, Font strong, Font small)
        {
            bool has = i.Percent.HasValue, wide = i.Id == open; float h = RowHeight(i);
            Area(g, new RectangleF(10, y, 320, h), 14, null, delegate { open = wide ? null : i.Id; Relayout(); });
            Draw.Icon(g, i.Kind, th.Text, 26, y + 11, 22); Draw.Symbol(g, wide ? "down" : "right", th.Dim, 306, y + 15, 16);
            float right = 300;
            using (var name = Draw.Font(13.5f, false))
            {
                if (has)
                {
                    PinButton(g, i, 272, y + 9, pinned); Draw.Battery(g, new RectangleF(237, y + 16, 28, 14), i.Percent.Value, th.Dim, i.Low || i.Percent <= 20 ? th.Red : th.Green, 1.2f);
                    string v = i.Percent + "%"; right = 231 - Draw.Width(g, v, strong); Draw.Text(g, v, strong, i.Low ? th.Red : th.Text, right, y + 13);
                }
                else if (i.IsPad || i.Group == Link.Bluetooth || i.Group == Link.Wireless) { string v = L.T("No battery info", "Không báo pin"); right -= Draw.Width(g, v, small); Draw.Text(g, v, small, th.Dim, right, y + 15); }
                Draw.Text(g, Draw.Fit(g, i.Name, name, right - 68), name, th.Text, 60, y + 13);
            }
            if (wide)
            {
                string d = i.Link ?? ""; if (i.Problem != null) d = i.Problem; else if (!has) d += L.T(" · it doesn't tell Windows its level", " · không gửi mức pin cho Windows");
                else d += i.Time != null ? " · ≈ " + i.Time + (i.Filling ? L.T(" to full", " nữa là đầy") : L.T(" left", " còn lại")) : L.T(" · measuring time left", " · đang đo thời lượng");
                Draw.Text(g, Draw.Fit(g, d, small, 250), small, th.Dim, 60, y + 40);
            }
            return h;
        }

        void Settings(Graphics g, float h)
        {
            Header(g, L.T("Settings", "Cài đặt")); float y = 66;
            using (var f = Draw.Font(13.5f, false)) using (var seg = Draw.Font(12.5f, true)) using (var small = Draw.Font(11.5f, false))
            {
                var card = new RectangleF(16, y, 308, 8 * 48); Draw.Fill(g, th.Card, card, 16); using (var p = new Pen(th.Edge, 1)) using (var o = Draw.Round(card, 16)) g.DrawPath(p, o);
                Line(g, y, L.T("Language", "Ngôn ngữ"), f, false);
                Draw.Fill(g, Color.FromArgb(70, th.Off), new RectangleF(158, y + 9, 156, 30), 30);
                for (int n = 0; n < 2; n++)
                {
                    bool vi = n == 1, on = L.Vi == vi; var r = new RectangleF(160 + n * 76, y + 11, 76, 26); if (on) Draw.Fill(g, Theme.Blue, r, 26);
                    Area(g, r, 26, null, delegate { L.Vi = vi; store.Set("lang", vi ? "vi" : "en"); Changed(); });
                    Draw.Center(g, vi ? "Tiếng Việt" : "English", seg, on ? Color.White : th.Text, r.X + 38, r.Y + 4);
                }
                y += 48;
                y = Switch(g, y, L.T("Show on taskbar", "Hiện trên taskbar"), f, store.Flag("strip", true), v => store.Set("strip", v));
                y = Switch(g, y, L.T("Show on every display", "Hiện trên mọi màn hình"), f, store.Flag("alldisplays", true), v => store.Set("alldisplays", v));
                y = Switch(g, y, L.T("Low battery alert", "Báo khi pin yếu"), f, store.Flag("warn", true), v => store.Set("warn", v));
                y = Switch(g, y, L.T("Run at startup", "Khởi động cùng Windows"), f, AutoStart.On, v => AutoStart.Set(store, v));
                y = Switch(g, y, L.T("Update automatically", "Tự động cập nhật"), f, store.Flag("autoupdate", true), v => store.Set("autoupdate", v));
                y = Switch(g, y, L.T("Read battery over Bluetooth", "Đọc pin qua Bluetooth"), f, store.Flag("fullmode", true), v => store.Set("fullmode", v));
                Area(g, new RectangleF(16, y, 308, 48), 16, null, delegate { store.Clear("offset"); Changed(); }); Line(g, y, L.T("Reset taskbar position", "Đưa về cạnh khay hệ thống"), f, true); Draw.Symbol(g, "right", th.Dim, 298, y + 16, 16); y += 60;
                Wrap(g, L.T("Some older games may mix up buttons over Bluetooth while battery reading is on. Turn it off and reconnect the controller if that happens.", "Vài game cũ có thể nhận sai nút qua Bluetooth khi đang đọc pin. Nếu gặp, hãy tắt mục này rồi kết nối lại tay cầm."), small, 20, y, 300);
                Draw.Center(g, "ULink " + typeof(DetailPanel).Assembly.GetName().Version.ToString(3), small, th.Dim, 170, h - 32);
            }
        }
        void Line(Graphics g, float y, string text, Font f, bool rule) { if (rule) using (var p = new Pen(th.Edge, 1)) g.DrawLine(p, 30, y, 310, y); Draw.Text(g, text, f, th.Text, 30, y + 14); }
        float Switch(Graphics g, float y, string text, Font f, bool on, Action<bool> set)
        {
            Area(g, new RectangleF(16, y, 308, 48), 16, null, delegate { set(!on); Changed(); }); Line(g, y, text, f, true);
            Draw.Fill(g, on ? Theme.Blue : th.Off, new RectangleF(272, y + 13, 40, 22), 22); Draw.Fill(g, Color.White, new RectangleF(on ? 293 : 275, y + 16, 16, 16), 16);
            return y + 48;
        }
        float Wrap(Graphics g, string t, Font f, float x, float y, float w)
        {
            SizeF z = g.MeasureString(t, f, (int)w); using (var b = new SolidBrush(th.Dim)) g.DrawString(t, f, b, new RectangleF(x - 2, y, w + 2, z.Height + 4)); return y + z.Height;
        }

        void Temperature(Graphics g, float h)
        {
            Header(g, L.T("Temperature", "Nhiệt độ"));
            Item pad = items.Find(i => i.IsPad && i.RawTemp.HasValue && i.Id == Strip.PinnedId(store, items)) ?? items.Find(i => i.IsPad && i.RawTemp.HasValue);
            using (var big = Draw.Font(40, true)) using (var f = Draw.Font(13, false)) using (var strong = Draw.Font(14, true)) using (var small = Draw.Font(11.5f, false))
            {
                if (pad == null) { Draw.Center(g, L.T("Connect the controller first", "Hãy kết nối tay cầm trước"), f, th.Dim, 170, 120); return; }
                Draw.Center(g, pad.Celsius.HasValue ? Math.Round(pad.Celsius.Value) + "°C" : "–", big, th.Text, 170, 66);
                Draw.Center(g, L.T("Inside the controller · sensor value ", "Bên trong tay cầm · số thô ") + pad.RawTemp, small, th.Dim, 170, 120);
                Wrap(g, L.T("Sony doesn't publish the unit of this sensor, so ULink needs one real temperature. Leave the controller off for 30 minutes, turn it on, then enter the room temperature right away.\n\nRepeating this in a much warmer or cooler room makes it more accurate.", "Sony không công bố đơn vị của cảm biến này, nên ULink cần một nhiệt độ thật. Để tay cầm tắt 30 phút, bật lên rồi nhập ngay nhiệt độ phòng.\n\nLàm lại ở phòng nóng hoặc lạnh hơn hẳn thì số đo sẽ chính xác hơn."), f, 22, 152, 296); float y = 320;
                for (int n = 0; n < 2; n++)
                {
                    double step = n == 0 ? -0.5 : 0.5; var r = new RectangleF(n == 0 ? 70 : 226, y, 44, 44); Draw.Fill(g, th.Card, r, 44);
                    Area(g, r, 44, null, delegate { room = Math.Max(0, Math.Min(60, room + step)); Repaint(); }); Draw.Symbol(g, n == 0 ? "minus" : "plus", th.Text, r.X + 14, y + 14, 16);
                }
                using (var v = Draw.Font(22, true)) Draw.Center(g, room.ToString("0.0").Replace(',', '.').Replace(".", L.T(".", ",")) + "°C", v, th.Text, 170, y + 6); y += 58;
                var save = new RectangleF(70, y, 200, 40); Draw.Fill(g, Theme.Blue, save, 20); Area(g, save, 20, null, delegate { store.Calibrate(pad.Id, pad.RawTemp.Value, room); Changed(); Go(Page.Home); });
                Draw.Center(g, L.T("Save", "Lưu"), strong, Color.White, 170, y + 10);
            }
        }
    }
}
