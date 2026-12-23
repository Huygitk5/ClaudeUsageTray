using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClaudeUsageTray
{
    // ------------------------------------------------------------------ cửa sổ trong suốt (per-pixel alpha)
    static class Layered
    {
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref PT pptDst, ref SZ psize, IntPtr hdcSrc, ref PT pptSrc, int crKey, ref BLEND pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

        [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        public static void Push(IntPtr handle, Point pos, Bitmap bmp, byte alpha = 255)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(memDc, hBmp);
                var size = new SZ(); size.W = bmp.Width; size.H = bmp.Height;
                var src = new PT();
                var dst = new PT(); dst.X = pos.X; dst.Y = pos.Y;
                var blend = new BLEND(); blend.SourceConstantAlpha = alpha; blend.AlphaFormat = 1;
                UpdateLayeredWindow(handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
                if (hBmp != IntPtr.Zero) { SelectObject(memDc, old); DeleteObject(hBmp); }
                DeleteDC(memDc);
            }
        }

        public static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static Font UiFont(float px, bool semibold)
        {
            string[] names = semibold ? new[] { "Segoe UI Variable Text Semibold", "Segoe UI Semibold" } : new[] { "Segoe UI Variable Text", "Segoe UI" };
            foreach (var n in names)
            {
                var f = new Font(n, px, FontStyle.Regular, GraphicsUnit.Pixel);
                if (f.Name == n) return f;
                f.Dispose();
            }
            return new Font(FontFamily.GenericSansSerif, px, semibold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }

        public static Font IconFont(float px)
        {
            foreach (var n in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
            {
                var f = new Font(n, px, FontStyle.Regular, GraphicsUnit.Pixel);
                if (f.Name == n) return f;
                f.Dispose();
            }
            return null;
        }

        // vòng tiến độ + ký hiệu đồng hồ/lịch (khung thiết kế 24x24)
        public static void DrawRing(Graphics g, float x, float cy, float D, double? pct, Color c, bool isWeek, bool light, float s)
        {
            float stroke = D / 24f * 2.2f;
            var ring = new RectangleF(x + stroke / 2, cy - D / 2 + stroke / 2, D - stroke, D - stroke);
            using (var track = new Pen(light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(46, 255, 255, 255), stroke))
                g.DrawEllipse(track, ring);
            if (pct.HasValue && pct.Value > 0)
            {
                float sweep = (float)Math.Min(360.0, 360.0 * pct.Value / 100.0);
                using (var arc = new Pen(c, stroke))
                {
                    arc.StartCap = LineCap.Round;
                    arc.EndCap = LineCap.Round;
                    if (sweep >= 359.9f) g.DrawEllipse(arc, ring); else g.DrawArc(arc, ring, -90f, Math.Max(sweep, 1f));
                }
            }
            float u = D / 24f, ox = x, oy = cy - D / 2;
            using (var gp = new Pen(c, 1.7f * u))
            {
                gp.StartCap = LineCap.Round;
                gp.EndCap = LineCap.Round;
                gp.LineJoin = LineJoin.Round;
                if (!isWeek)
                {
                    g.DrawLine(gp, ox + 12 * u, oy + 12 * u, ox + 12 * u, oy + 7.3f * u);
                    g.DrawLine(gp, ox + 12 * u, oy + 12 * u, ox + 15 * u, oy + 13.9f * u);
                }
                else
                {
                    using (var cal = RoundRect(new RectangleF(ox + 7.3f * u, oy + 8.6f * u, 9.4f * u, 8.2f * u), 1.6f * u))
                        g.DrawPath(gp, cal);
                    g.DrawLine(gp, ox + 7.3f * u, oy + 11.4f * u, ox + 16.7f * u, oy + 11.4f * u);
                    g.DrawLine(gp, ox + 9.8f * u, oy + 7.2f * u, ox + 9.8f * u, oy + 9.4f * u);
                    g.DrawLine(gp, ox + 14.2f * u, oy + 7.2f * u, ox + 14.2f * u, oy + 9.4f * u);
                }
            }
        }
    }
}
