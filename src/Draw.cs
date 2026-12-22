using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace ULink
{
    /// <summary>Colours for the current Windows theme, pictures and small vector icons.</summary>
    class Theme
    {
        public readonly bool IsLight; public Color Text, Dim, Top, Bottom, Card, Edge, Off, Green, Red, Link, Wave, WaveDeep;
        public static readonly Color Blue = Color.FromArgb(15, 109, 255);
        public Theme(bool light)
        {
            IsLight = light;
            Text = light ? Color.FromArgb(12, 20, 60) : Color.FromArgb(240, 243, 255);
            Dim = light ? Color.FromArgb(74, 84, 134) : Color.FromArgb(166, 178, 216);
            Top = light ? Color.FromArgb(217, 226, 254) : Color.FromArgb(19, 27, 58);
            Bottom = light ? Color.FromArgb(236, 240, 255) : Color.FromArgb(24, 35, 76);
            Card = light ? Color.FromArgb(120, 200, 212, 252) : Color.FromArgb(26, 170, 195, 255);
            Edge = light ? Color.FromArgb(190, 188, 202, 246) : Color.FromArgb(44, 170, 195, 255);
            Off = light ? Color.FromArgb(172, 184, 220) : Color.FromArgb(84, 97, 140);
            Green = light ? Color.FromArgb(10, 160, 72) : Color.FromArgb(60, 208, 120);
            Red = light ? Color.FromArgb(208, 42, 48) : Color.FromArgb(255, 112, 112);
            Link = light ? Color.FromArgb(10, 88, 224) : Color.FromArgb(122, 172, 255);
            Wave = light ? Color.FromArgb(120, 186, 204, 252) : Color.FromArgb(70, 44, 74, 160);
            WaveDeep = light ? Color.FromArgb(150, 84, 152, 255) : Color.FromArgb(120, 24, 88, 220);
        }
        static bool Light(string value)
        {
            object o = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", value, 0);
            return o is int && (int)o != 0;
        }
        public static Theme Taskbar() { return new Theme(Light("SystemUsesLightTheme")); }
        public static Theme Apps() { return new Theme(Light("AppsUseLightTheme")); }
        public Color Level(Item i, Color normal)
        {
            if (i.Power == Power.Charging || i.Power == Power.Full) return Green;
            return i.Low ? Red : normal;
        }
    }

    static class Draw
    {
        public static Font Font(float px, bool bold) { return new Font(bold ? "Segoe UI Semibold" : "Segoe UI", px, FontStyle.Regular, GraphicsUnit.Pixel); }
        public static void Setup(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }
        public static GraphicsPath Round(RectangleF r, float d)
        {
            d = Math.Min(d, Math.Min(r.Width, r.Height)); var p = new GraphicsPath();
            if (d < 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
        public static void Fill(Graphics g, Color c, RectangleF r, float d) { using (var b = new SolidBrush(c)) using (var p = Round(r, d)) g.FillPath(b, p); }
        public static float Text(Graphics g, string s, Font f, Color c, float x, float y)
        {
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, y, StringFormat.GenericTypographic);
            return Width(g, s, f);
        }
        public static float Width(Graphics g, string s, Font f) { return g.MeasureString(s, f, 4000, StringFormat.GenericTypographic).Width; }
        public static string Fit(Graphics g, string s, Font f, float w)
        {
            if (Width(g, s, f) <= w) return s;
            while (s.Length > 1 && Width(g, s + "…", f) > w) s = s.Substring(0, s.Length - 1);
            return s.TrimEnd() + "…";
        }

        public static float Ascent(Font f) { return f.Size * f.FontFamily.GetCellAscent(f.Style) / f.FontFamily.GetEmHeight(f.Style); }
        public static void Center(Graphics g, string s, Font f, Color c, float cx, float y) { Text(g, s, f, c, cx - Width(g, s, f) / 2, y); }

        static readonly System.Collections.Generic.Dictionary<string, Bitmap> pictures = new System.Collections.Generic.Dictionary<string, Bitmap>();
        /// <summary>An embedded picture at an exact pixel size, scaled once and kept.</summary>
        public static Bitmap Picture(string name, int w, int h, float alpha = 1)
        {
            string key = name + w + "x" + h + "@" + alpha; Bitmap b; if (pictures.TryGetValue(key, out b)) return b;
            using (var st = typeof(Draw).Assembly.GetManifestResourceStream(name)) using (var src = new Bitmap(st))
            {
                b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; 
                    using (var at = new System.Drawing.Imaging.ImageAttributes())
                    { at.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = alpha }); g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, at); }
                }
            }
            return pictures[key] = b;
        }

        public static void Battery(Graphics g, RectangleF r, double level, Color frame, Color fill, float line)
        {
            float nub = r.Width * 0.08f, d = r.Height * 0.5f; var body = new RectangleF(r.X, r.Y, r.Width - nub, r.Height);
            using (var p = new Pen(frame, line)) using (var o = Round(RectangleF.Inflate(body, -line / 2, -line / 2), d)) g.DrawPath(p, o);
            Fill(g, frame, new RectangleF(body.Right, r.Y + r.Height * 0.3f, nub, r.Height * 0.4f), nub);
            float pad = line * 2, full = body.Width - 2 * pad;
            Fill(g, fill, new RectangleF(body.X + pad, body.Y + pad, Math.Max(line * 1.5f, full * (float)Math.Min(1, level / 100)), body.Height - 2 * pad), d * 0.6f);
        }

        /// <summary>Interface symbols on a 16x16 grid.</summary>
        public static void Symbol(Graphics g, string k, Color c, float x, float y, float size)
        {
            var st = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(size / 16f, size / 16f);
            using (var p = new Pen(c, 1.5f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var b = new SolidBrush(c))
                switch (k)
                {
                    case "close": g.DrawLine(p, 3, 3, 13, 13); g.DrawLine(p, 13, 3, 3, 13); break;
                    case "right": g.DrawLines(p, new[] { new PointF(6, 3.5f), new PointF(10.5f, 8), new PointF(6, 12.5f) }); break;
                    case "down": g.DrawLines(p, new[] { new PointF(3.5f, 6), new PointF(8, 10.5f), new PointF(12.5f, 6) }); break;
                    case "back": g.DrawLines(p, new[] { new PointF(10, 3), new PointF(5, 8), new PointF(10, 13) }); break;
                    case "clock": g.DrawEllipse(p, 1.5f, 1.5f, 13, 13); g.DrawLines(p, new[] { new PointF(8, 4.5f), new PointF(8, 8.3f), new PointF(10.8f, 8.3f) }); break;
                    case "refresh":
                        g.DrawArc(p, 2.4f, 2.4f, 11.2f, 11.2f, -20, -300); g.DrawLines(p, new[] { new PointF(13.6f, 2.2f), new PointF(13.3f, 6.1f), new PointF(9.5f, 5.8f) }); break;
                    case "power": g.DrawArc(p, 2, 2.4f, 12, 12, -58, 296); g.DrawLine(p, 8, 1, 8, 7.4f); break;
                    case "bolt": g.FillPolygon(b, new[] { new PointF(9.5f, 0.5f), new PointF(3, 9.2f), new PointF(7.2f, 9.2f), new PointF(6.2f, 15.5f), new PointF(13, 6.4f), new PointF(8.6f, 6.4f) }); break;
                    case "Bluetooth": g.DrawLines(p, new[] { new PointF(4, 4.6f), new PointF(11.4f, 11.2f), new PointF(8, 14.6f), new PointF(8, 1.4f), new PointF(11.4f, 4.8f), new PointF(4, 11.4f) }); break;
                    case "Wireless": g.FillEllipse(b, 6.9f, 11.2f, 2.2f, 2.2f); g.DrawArc(p, 4.6f, 7.4f, 6.8f, 6.8f, -140, 100); g.DrawArc(p, 1.4f, 3.6f, 13.2f, 13.2f, -140, 100); break;
                    case "Parts": g.DrawRectangle(p, 4, 4, 8, 8); foreach (float q in new[] { 6f, 10f }) { g.DrawLine(p, q, 1.5f, q, 4); g.DrawLine(p, q, 12, q, 14.5f); g.DrawLine(p, 1.5f, q, 4, q); g.DrawLine(p, 12, q, 14.5f, q); } break;
                    case "minus": g.DrawLine(p, 3, 8, 13, 8); break;
                    case "plus": g.DrawLine(p, 3, 8, 13, 8); g.DrawLine(p, 8, 3, 8, 13); break;
                    case "pin":
                        g.TranslateTransform(8, 8); g.RotateTransform(38); g.TranslateTransform(-8, -8);
                        using (var o = new GraphicsPath())
                        {
                            o.AddLines(new[] { new PointF(5.2f, 1.2f), new PointF(10.8f, 1.2f), new PointF(10, 2.6f), new PointF(10, 6.2f), new PointF(12.4f, 9.4f), new PointF(3.6f, 9.4f), new PointF(6, 6.2f), new PointF(6, 2.6f) }); o.CloseFigure();
                            g.FillPath(b, o); g.DrawPath(p, o);
                        }
                        g.DrawLine(p, 8, 9.4f, 8, 15); break;
                    case "thermo":
                        using (var o = new GraphicsPath()) { o.AddArc(5.6f, 0.8f, 4.8f, 4.8f, 180, 180); o.AddArc(4.3f, 8, 7.4f, 7.4f, -50, 280); o.CloseFigure(); g.DrawPath(p, o); }
                        using (var q = new SolidBrush(Theme.Blue)) { g.FillEllipse(q, 6, 9.7f, 4, 4); g.FillRectangle(q, 7.3f, 5, 1.4f, 6); } break;
                    case "gear":
                        using (var o = new GraphicsPath())
                        {
                            var pts = new System.Collections.Generic.List<PointF>();
                            for (int i = 0; i < 8; i++) foreach (var q in new[] { new[] { -15.0, 5.4 }, new[] { -9.0, 7.2 }, new[] { 9.0, 7.2 }, new[] { 15.0, 5.4 } })
                                { double a = (i * 45 + q[0]) * Math.PI / 180; pts.Add(new PointF(8 + (float)(Math.Cos(a) * q[1]), 8 + (float)(Math.Sin(a) * q[1]))); }
                            o.AddPolygon(pts.ToArray()); g.DrawPath(p, o);
                        }
                        g.DrawEllipse(p, 5.7f, 5.7f, 4.6f, 4.6f); break;
                }
            g.Restore(st);
        }

        /// <summary>Icons are drawn on a 16x16 grid.</summary>
        public static void Icon(Graphics g, Kind k, Color c, float x, float y, float size)
        {
            var st = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(size / 16f, size / 16f);
            using (var p = new Pen(c, 1.4f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var b = new SolidBrush(c))
                switch (k)
                {
                    case Kind.Pad:
                        using (var o = new GraphicsPath())
                        {
                            o.AddBezier(4.2f, 3.5f, 2.2f, 3.5f, 0.6f, 9.5f, 1f, 12f); o.AddBezier(1f, 12f, 1.4f, 14.2f, 3.4f, 13.2f, 4.8f, 10.6f);
                            o.AddLine(4.8f, 10.6f, 11.2f, 10.6f); o.AddBezier(11.2f, 10.6f, 12.6f, 13.2f, 14.6f, 14.2f, 15f, 12f);
                            o.AddBezier(15f, 12f, 15.4f, 9.5f, 13.8f, 3.5f, 11.8f, 3.5f); o.CloseFigure(); g.DrawPath(p, o);
                        }
                        g.DrawLine(p, 3.8f, 7f, 6.2f, 7f); g.DrawLine(p, 5f, 5.8f, 5f, 8.2f);
                        g.FillEllipse(b, 10f, 7f, 1.7f, 1.7f); g.FillEllipse(b, 11.4f, 5.4f, 1.7f, 1.7f); break;
                    case Kind.Headphones:
                        g.DrawArc(p, 2f, 2f, 12f, 12f, 180, 180); g.DrawLine(p, 2, 8, 2, 10); g.DrawLine(p, 14, 8, 14, 10);
                        g.FillRectangle(b, 1.6f, 9f, 3f, 5f); g.FillRectangle(b, 11.4f, 9f, 3f, 5f); break;
                    case Kind.Watch:
                        g.DrawEllipse(p, 3.5f, 3.5f, 9f, 9f); g.DrawLines(p, new[] { new PointF(8, 6), new PointF(8, 8.2f), new PointF(9.6f, 9) });
                        g.DrawLine(p, 6, 1.2f, 10, 1.2f); g.DrawLine(p, 6, 14.8f, 10, 14.8f); break;
                    case Kind.Mic:
                        using (var r = Round(new RectangleF(5.4f, 1, 5.2f, 8.6f), 5.2f)) g.DrawPath(p, r); g.DrawArc(p, 3, 3.6f, 10, 9, 0, 180); g.DrawLine(p, 8, 12.6f, 8, 15); g.DrawLine(p, 5.6f, 15, 10.4f, 15); break;
                    case Kind.Phone: using (var r = Round(new RectangleF(4, 1, 8, 14), 3)) g.DrawPath(p, r); g.DrawLine(p, 7, 12.6f, 9, 12.6f); break;
                    case Kind.Mouse: using (var r = Round(new RectangleF(4, 1.5f, 8, 13), 8)) g.DrawPath(p, r); g.DrawLine(p, 8, 4, 8, 6.4f); break;
                    case Kind.Keyboard:
                        using (var r = Round(new RectangleF(1, 4, 14, 8), 2.5f)) g.DrawPath(p, r);
                        for (int i = 0; i < 4; i++) g.FillEllipse(b, 3.2f + i * 2.7f, 6f, 1.4f, 1.4f); g.DrawLine(p, 5, 9.8f, 11, 9.8f); break;
                    default: // USB plug
                        g.DrawRectangle(p, 5.2f, 1.2f, 5.6f, 4.4f); using (var r = Round(new RectangleF(3.6f, 5.6f, 8.8f, 6), 3)) g.DrawPath(p, r); g.DrawLine(p, 8, 11.6f, 8, 15); break;
                }
            g.Restore(st);
        }
    }
}
