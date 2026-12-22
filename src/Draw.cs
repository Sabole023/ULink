using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace ULink
{
    /// <summary>Colours for the current Windows theme and small vector icons.</summary>
    class Theme
    {
        public Color Text, Dim, Back, Card, Line;
        public static readonly Color Green = Color.FromArgb(63, 185, 104), Red = Color.FromArgb(232, 72, 72), Blue = Color.FromArgb(58, 134, 255);
        public Theme(bool light)
        {
            Text = light ? Color.FromArgb(26, 28, 32) : Color.FromArgb(245, 246, 248);
            Dim = light ? Color.FromArgb(88, 94, 104) : Color.FromArgb(168, 174, 184);
            Back = light ? Color.FromArgb(243, 244, 246) : Color.FromArgb(32, 34, 38);
            Card = light ? Color.White : Color.FromArgb(44, 47, 52);
            Line = light ? Color.FromArgb(218, 221, 226) : Color.FromArgb(68, 72, 79);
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
