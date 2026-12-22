using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ULink
{
    /// <summary>The fly-out with the controller card and the separate list of other devices.</summary>
    class DetailPanel : Form
    {
        readonly Store store; List<Item> items = new List<Item>(); Theme th; float s = 1; int scroll, content;
        readonly List<KeyValuePair<RectangleF, Action>> hits = new List<KeyValuePair<RectangleF, Action>>();
        readonly Timer watch = new Timer { Interval = 100 }; DateTime openedAt; IntPtr front;
        public DateTime HiddenAt; public event Action SettingsChanged; public event Action<Point> MenuWanted;

        public DetailPanel(Store st)
        {
            store = st; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; DoubleBuffered = true; Text = "ULink"; KeyPreview = true;
            watch.Tick += delegate { CloseWhenLeft(); };
        }
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80; p.ClassStyle |= 0x20000; return p; } }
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
            if ((pressed && !Bounds.Contains(Cursor.Position)) || (now != front && now != Handle && now != IntPtr.Zero)) Hide();
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Hide(); }

        public void Update(List<Item> all) { items = all; if (Visible) { LayoutSize(); Invalidate(); } }
        public void Popup(int centerX)
        {
            IntPtr bar = Native.FindWindowW("Shell_TrayWnd", null); s = bar == IntPtr.Zero ? 1 : Native.Scale(bar); th = Theme.Apps(); BackColor = th.Back; scroll = 0;
            LayoutSize(); Left = Math.Max(Screen.PrimaryScreen.WorkingArea.Left + 8, Math.Min(centerX - Width / 2, Screen.PrimaryScreen.WorkingArea.Right - Width - (int)(12 * s)));
            Native.RoundCorners(Handle); openedAt = DateTime.UtcNow; watch.Start(); Show(); Activate(); Native.SetForegroundWindow(Handle);
        }
        void LayoutSize()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea; int w = (int)(360 * s);
            using (var b = new Bitmap(1, 1)) using (var g = Graphics.FromImage(b)) content = (int)Render(g, w, 0);
            int h = Math.Min(content, wa.Height - (int)(24 * s)); scroll = Math.Max(0, Math.Min(scroll, content - h));
            Size = new Size(w, h); Top = wa.Bottom - h - (int)(12 * s);
        }
        protected override void OnMouseWheel(MouseEventArgs e) { scroll = Math.Max(0, Math.Min(scroll - e.Delta / 2, content - Height)); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e) { if (th != null) Render(e.Graphics, Width, scroll); }
        protected override void OnMouseMove(MouseEventArgs e) { Cursor = hits.Exists(h => h.Key.Contains(e.Location)) ? Cursors.Hand : Cursors.Default; }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            var hit = hits.Find(h => h.Key.Contains(e.Location)); if (hit.Value != null) hit.Value();
        }

        public Bitmap Snapshot(List<Item> all, Theme theme, float scale)
        {
            items = all; th = theme; s = scale; int w = (int)(360 * s); int h;
            using (var b = new Bitmap(1, 1)) using (var g = Graphics.FromImage(b)) h = (int)Render(g, w, 0);
            var bmp = new Bitmap(w, h); using (var g = Graphics.FromImage(bmp)) { g.Clear(th.Back); Render(g, w, 0); } return bmp;
        }

        float Render(Graphics g, int w, int top)
        {
            Draw.Setup(g); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit; hits.Clear(); float m = 16 * s, y = 14 * s - top;
            using (var title = Draw.Font(15 * s, true)) using (var body = Draw.Font(12.5f * s, false)) using (var head = Draw.Font(12.5f * s, true))
            using (var small = Draw.Font(11.5f * s, false)) using (var huge = Draw.Font(38 * s, true))
            {
                Draw.Text(g, "Tay cầm", title, th.Text, m, y);
                var gear = new RectangleF(w - m - Draw.Width(g, "Tuỳ chọn", body), y + 1 * s, Draw.Width(g, "Tuỳ chọn", body), 20 * s);
                Draw.Text(g, "Tuỳ chọn", body, Theme.Blue, gear.X, gear.Y); Hit(gear, delegate { if (MenuWanted != null) MenuWanted(Cursor.Position); });
                y += 30 * s;

                var pads = items.FindAll(i => i.IsPad); var rest = items.FindAll(i => !i.IsPad);
                if (pads.Count == 0) y = Note(g, "Chưa thấy DualSense. Cắm cáp USB hoặc bấm nút PS để kết nối Bluetooth.", body, m, y, w - 2 * m);
                foreach (Item i in pads) y = PadCard(g, i, m, y, w - 2 * m, huge, head, body, small) + 10 * s;

                y += 10 * s; Draw.Text(g, "Thiết bị USB và Bluetooth khác", title, th.Text, m, y); y += 28 * s;
                if (rest.Count == 0) y = Note(g, "Không có thiết bị nào đang kết nối.", body, m, y, w - 2 * m);
                else
                {
                    Draw.Fill(g, th.Card, new RectangleF(m, y, w - 2 * m, rest.Count * 48 * s), 12 * s);
                    for (int n = 0; n < rest.Count; n++) { Row(g, rest[n], m, y, w - 2 * m, n > 0, head, body, small); y += 48 * s; }
                    if (rest.Exists(i => i.Percent == null)) { y += 8 * s; y = Note(g, "“Không báo pin”: thiết bị không gửi mức pin cho Windows.", small, m, y, w - 2 * m); }
                }
                return y + 16 * s + top;
            }
        }
        float Note(Graphics g, string t, Font f, float x, float y, float w)
        {
            SizeF z = g.MeasureString(t, f, (int)w); using (var b = new SolidBrush(th.Dim)) g.DrawString(t, f, b, new RectangleF(x - 2 * s, y, w + 4 * s, z.Height + 4)); return y + z.Height;
        }
        void Hit(RectangleF r, Action a) { hits.Add(new KeyValuePair<RectangleF, Action>(r, a)); }

        float PadCard(Graphics g, Item i, float x, float y, float w, Font huge, Font head, Font body, Font small)
        {
            float p = 14 * s; bool bad = i.Percent == null; bool cable = !bad && i.Unplugged.HasValue; float h = bad ? 72 * s : (cable ? 224 : 200) * s;
            Draw.Fill(g, th.Card, new RectangleF(x, y, w, h), 12 * s);
            Draw.Icon(g, Kind.Pad, th.Text, x + p, y + p, 20 * s); Draw.Text(g, i.Name, head, th.Text, x + p + 28 * s, y + p + 1 * s);
            if (i.Link != null) Draw.Text(g, i.Link, small, th.Dim, x + w - p - Draw.Width(g, i.Link, small), y + p + 2 * s);
            if (bad) { Draw.Text(g, Draw.Fit(g, i.Problem ?? "Chưa có dữ liệu", body, w - 2 * p), body, Theme.Red, x + p, y + 42 * s); return y + h; }

            Color lv = th.Level(i, th.Text); string big = i.Exact.ToString("0.0", new System.Globalization.CultureInfo("vi-VN")) + "%"; float bw = Draw.Text(g, big, huge, lv, x + p, y + 40 * s);
            string state = i.Power == Power.Full ? "Đã sạc đầy" : i.Power == Power.Charging ? (!i.Filling ? "Sạc không đủ bù" : i.Playing ? "Vừa sạc vừa chơi" : "Đang sạc") : i.Cable ? "Cắm cáp, không sạc" : i.Low ? "Pin yếu, cắm sạc nhé" : i.Playing ? "Đang chơi" : "Đang để yên";
            Draw.Text(g, state, head, lv, x + p + bw + 14 * s, y + 52 * s);
            string range = "sai số khoảng ±" + Math.Max(1, Math.Round(i.Error)) + "%";
            Draw.Text(g, range, small, th.Dim, x + p + bw + 14 * s, y + 70 * s);

            // Ten cells for the ten steps the controller reports, filled to the estimated level.
            float cy = y + 98 * s, gap = 3 * s, cw = (w - 2 * p - 9 * gap) / 10;
            for (int n = 0; n < 10; n++) 
            {
                float cx = x + p + n * (cw + gap), part = (float)Math.Max(0, Math.Min(1, i.Exact / 10 - n));
                Draw.Fill(g, th.Line, new RectangleF(cx, cy, cw, 8 * s), 4 * s);
                if (part > 0.02f) Draw.Fill(g, th.Level(i, Theme.Blue), new RectangleF(cx, cy, cw * part, 8 * s), 4 * s);
            }

            float ly = y + 120 * s;
            string label = i.Filling ? "Sạc đầy sau" : "Thời gian còn lại";
            string val = i.Power == Power.Full ? "Đầy" : i.Long == null ? "Đang đo" : "~" + i.Long + (i.Learned ? "" : " (tạm tính)");
            Line(g, label, val, body, head, x + p, ly, w - 2 * p);
            if (cable) { ly += 24 * s; Line(g, "Rút sạc bây giờ, dùng được", "~" + Item.Text(i.Unplugged.Value, " giờ ", " phút"), body, head, x + p, ly, w - 2 * p); }
            string temp = i.Celsius.HasValue ? "~" + Math.Round(i.Celsius.Value) + " °C" : "cảm biến " + i.RawTemp;
            Line(g, "Nhiệt độ trong tay cầm", temp, body, head, x + p, ly + 24 * s, w - 2 * p);
            string cal = i.Celsius.HasValue ? "Hiệu chuẩn lại" : "Hiệu chuẩn sang °C"; float cwid = Draw.Width(g, cal, small);
            var cr = new RectangleF(x + w - p - cwid, ly + 49 * s, cwid, 18 * s); Draw.Text(g, cal, small, Theme.Blue, cr.X, cr.Y);
            Hit(cr, delegate { Calibrate(i); });
            return y + h;
        }
        void Line(Graphics g, string a, string b, Font fa, Font fb, float x, float y, float w)
        {
            Draw.Text(g, a, fa, th.Dim, x, y); Draw.Text(g, b, fb, th.Text, x + w - Draw.Width(g, b, fb), y);
        }

        void Row(Graphics g, Item i, float x, float y, float w, bool line, Font head, Font body, Font small)
        {
            float p = 14 * s; if (line) using (var pen = new Pen(th.Line, Math.Max(1, s))) g.DrawLine(pen, x + p, y, x + w - p, y);
            Draw.Icon(g, i.Kind, th.Text, x + p, y + 15 * s, 18 * s);
            float right = x + w - p; bool has = i.Percent.HasValue;
            if (has)
            {
                bool on = store.Flag("show." + i.Id, true); var t = new RectangleF(right - 32 * s, y + 15 * s, 32 * s, 18 * s);
                Draw.Fill(g, on ? Theme.Blue : th.Line, t, 18 * s); Draw.Fill(g, Color.White, new RectangleF(on ? t.Right - 15 * s : t.X + 3 * s, t.Y + 3 * s, 12 * s, 12 * s), 12 * s);
                Hit(new RectangleF(t.X - 6 * s, y, t.Width + 12 * s, 48 * s), delegate { store.Set("show." + i.Id, !on); Invalidate(); if (SettingsChanged != null) SettingsChanged(); });
                right = t.X - 12 * s;
            }
            string v = has ? i.Percent + "%" : "Không báo pin"; Font vf = has ? head : small; float vw = Draw.Width(g, v, vf);
            Draw.Text(g, v, vf, has ? th.Level(i, th.Text) : th.Dim, right - vw, y + (has ? 15 : 17) * s);
            float nx = x + p + 28 * s, nw = right - vw - 10 * s - nx;
            Draw.Text(g, Draw.Fit(g, i.Name, body, nw), body, th.Text, nx, y + 7 * s);
            Draw.Text(g, Draw.Fit(g, i.Link + (i.Long != null ? " · còn ~" + i.Long : has ? " · đang đo thời lượng" : ""), small, nw), small, th.Dim, nx, y + 25 * s);
        }

        void Calibrate(Item i)
        {
            using (var f = new Form { Text = "Hiệu chuẩn nhiệt độ", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterScreen, TopMost = true, ClientSize = new Size((int)(380 * s), (int)(196 * s)), Font = new Font("Segoe UI", 9) })
            {
                var l = new Label { Location = new Point((int)(16 * s), (int)(14 * s)), Size = new Size((int)(348 * s), (int)(100 * s)), Text = "Sony không công bố đơn vị của cảm biến này. Để tay cầm tắt ít nhất 30 phút cho nguội bằng nhiệt độ phòng, bật lên rồi nhập ngay nhiệt độ phòng (°C).\n\nLàm lại một lần ở nhiệt độ khác hẳn thì số đo sẽ chính xác hơn." };
                var n = new NumericUpDown { Location = new Point((int)(16 * s), (int)(122 * s)), Width = (int)(90 * s), Minimum = 0, Maximum = 60, DecimalPlaces = 1, Value = 27 };
                var ok = new Button { Text = "Lưu", DialogResult = DialogResult.OK, Location = new Point((int)(268 * s), (int)(152 * s)), Size = new Size((int)(96 * s), (int)(30 * s)) };
                f.Controls.AddRange(new Control[] { l, n, ok }); f.AcceptButton = ok;
                if (f.ShowDialog() != DialogResult.OK) return;
                store.Calibrate(i.Id, i.RawTemp.Value, (double)n.Value); if (SettingsChanged != null) SettingsChanged();
            }
        }
    }
}
