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
    // ------------------------------------------------------------------ hai thẻ nhiệt độ CPU, GPU trong bảng thông tin (bản 1.19)
    // Chỉ đọc cảm biến khi bảng đang mở; đóng bảng là dừng.
    partial class UsagePopup
    {
        System.Windows.Forms.Timer tempTimer;
        double? tempC, gpuC;
        bool tempIsCpu = true;       // true: số thật của CPU; false: vùng nhiệt chung của máy
        bool tempBusy;

        void StartTemp()
        {
            if (tempTimer == null)
            {
                tempTimer = new System.Windows.Forms.Timer();
                tempTimer.Interval = 2000;
                tempTimer.Tick += delegate { PollTemp(); };
            }
            tempTimer.Start();
            PollTemp();
        }

        void StopTemp()
        {
            if (tempTimer != null) tempTimer.Stop();
        }

        void PollTemp()
        {
            if (tempBusy || settingsMode) return;
            tempBusy = true;
            Task.Factory.StartNew(() =>
            {
                double? t = AsusSensor.Read(AsusSensor.Cpu);
                bool isCpu = t.HasValue;
                if (!isCpu) t = ThermalSensor.Read();
                double? gpu = GpuSensor.Read();
                if (!gpu.HasValue) gpu = AsusSensor.Read(AsusSensor.Gpu);
                try { BeginInvoke((Action)(() => ApplyTemp(t, isCpu, gpu))); }
                catch { tempBusy = false; } // cửa sổ vừa bị đóng
            });
        }

        void ApplyTemp(double? t, bool isCpu, double? gpu)
        {
            tempBusy = false;
            bool same = Rounded(t) == Rounded(tempC) && Rounded(gpu) == Rounded(gpuC) && tempIsCpu == (isCpu || !t.HasValue);
            tempC = t;
            gpuC = gpu;
            tempIsCpu = isCpu || !t.HasValue;
            if (!same && Visible && !settingsMode) RenderNow();
        }

        static double? Rounded(double? v) { return v.HasValue ? (double?)Math.Round(v.Value) : null; }

        void DrawTempCards(Graphics g, float x, float y, float w, float h, bool light, Color fg, Color muted, Font fLabel, Font fBig, StringFormat sf)
        {
            float gap = 10 * scale, cw = (w - gap) / 2f;
            DrawTempCard(g, new RectangleF(x, y, cw, h), false, tempIsCpu ? "CPU" : L.T("Máy"), tempC, light, fg, muted, fLabel, fBig, sf);
            DrawTempCard(g, new RectangleF(x + cw + gap, y, cw, h), true, "GPU", gpuC, light, fg, muted, fLabel, fBig, sf);
        }

        // nền + viền phát sáng
        void DrawGlowBox(Graphics g, RectangleF r, Color c, bool light)
        {
            float s = scale;
            using (var path = Layered.RoundRect(r, 12 * s))
            {
                for (int i = 4; i >= 1; i--) // quầng sáng: vài nét rộng, rất mờ, chồng lên nhau
                    using (var pen = new Pen(Color.FromArgb(light ? 10 : 15, c), (1 + i * 2) * s))
                        g.DrawPath(pen, path);
                using (var b = new SolidBrush(light ? Color.FromArgb(120, 255, 255, 255) : Color.FromArgb(120, 14, 18, 30)))
                    g.FillPath(b, path);
                using (var b = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1), Color.FromArgb(light ? 34 : 46, c), Color.FromArgb(light ? 8 : 10, c), LinearGradientMode.ForwardDiagonal))
                    g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(light ? 190 : 205, c), 1.3f * s))
                    g.DrawPath(pen, path);
            }
        }

        static string TempStatus(double? c)
        {
            if (!c.HasValue) return L.T("Không có số liệu");
            if (c.Value >= 95) return L.T("Quá nóng");
            if (c.Value >= 85) return L.T("Nóng");
            if (c.Value >= 60) return L.T("Bình thường");
            return L.T("Mát");
        }

        // bố cục như hai dòng chỉ số phía trên: vòng đo (0–100°C) quanh icon | tên + trạng thái | số °C
        void DrawTempCard(Graphics g, RectangleF r, bool gpu, string label, double? temp, bool light, Color fg, Color muted, Font fLabel, Font fBig, StringFormat sf)
        {
            float s = scale, pad = 11 * s, D = 42 * s, stroke = 3.4f * s, cy = r.Y + r.Height / 2f;
            Color c = Palette.Temp(gpu, temp, light);
            DrawGlowBox(g, r, c, light);

            // vòng đo + icon
            var ring = new RectangleF(r.X + pad + stroke / 2, cy - D / 2 + stroke / 2, D - stroke, D - stroke);
            using (var track = new Pen(light ? Color.FromArgb(34, 0, 0, 0) : Color.FromArgb(40, 255, 255, 255), stroke))
                g.DrawEllipse(track, ring);
            if (temp.HasValue)
            {
                float sweep = (float)Math.Max(1, Math.Min(359.9, 3.6 * Counted(temp).Value));
                using (var glow = RoundPen(Color.FromArgb(light ? 36 : 55, c), stroke + 3.5f * s)) g.DrawArc(glow, ring, -90, sweep);
                using (var arc = RoundPen(c, stroke)) g.DrawArc(arc, ring, -90, sweep);
            }
            float icon = 21 * s;
            var st = g.Save();
            g.TranslateTransform(r.X + pad + (D - icon) / 2f, cy - icon / 2f);
            g.ScaleTransform(icon / 32f, icon / 32f);
            if (gpu) GpuIcon(g, c); else CpuIcon(g, c);
            g.Restore(st);

            float tx = r.X + pad + D + 10 * s;
            string text = temp.HasValue ? Math.Round(Counted(temp).Value).ToString(CultureInfo.InvariantCulture) + "°C" : "—";
            float right = r.Right - pad - 2 * s;
            if (r.Width < 190 * s)
            {
                // bảng hẹp (tắt linh vật): tên nhỏ ở trên, số °C ở dưới
                using (var b = new SolidBrush(muted)) g.DrawString(label, fLabel, b, tx, r.Y + 9 * s, sf);
                using (var b = new SolidBrush(!temp.HasValue ? muted : temp.Value >= 85 ? c : fg)) g.DrawString(text, fBig, b, tx, r.Y + 27 * s, sf);
                return;
            }

            // số °C bên phải
            using (var fTemp = Layered.UiFont(24 * s, true))
            {
                var sz = g.MeasureString(text, fTemp, 1000, sf);
                using (var b = new SolidBrush(!temp.HasValue ? muted : temp.Value >= 85 ? c : fg)) g.DrawString(text, fTemp, b, right - sz.Width, cy - sz.Height / 2f, sf);
                right -= temp.HasValue ? g.MeasureString("88°C", fTemp, 1000, sf).Width : sz.Width;
            }

            // tên + trạng thái (không đủ chỗ thì bỏ trạng thái)
            using (var fName = Layered.UiFont(14 * s, true))
            {
                string status = TempStatus(temp);
                float nh = g.MeasureString(label, fName, 1000, sf).Height, sh = g.MeasureString(status, fLabel, 1000, sf).Height;
                bool room = tx + g.MeasureString(status, fLabel, 1000, sf).Width <= right - 4 * s;
                float y = cy - (room ? nh + sh : nh) / 2f;
                using (var b = new SolidBrush(fg)) g.DrawString(label, fName, b, tx, y, sf);
                if (room)
                    using (var b = new SolidBrush(temp.HasValue && temp.Value >= 85 ? c : muted)) g.DrawString(status, fLabel, b, tx, y + nh, sf);
            }
        }

        static Pen RoundPen(Color c, float w)
        {
            var p = new Pen(c, w);
            p.StartCap = p.EndCap = LineCap.Round;
            p.LineJoin = LineJoin.Round;
            return p;
        }

        // hai icon vẽ trong ô 32 x 32
        static void CpuIcon(Graphics g, Color c)
        {
            using (var pen = RoundPen(c, 2.2f))
            {
                for (int i = 0; i < 3; i++)
                {
                    float p = 10.5f + i * 5.5f;
                    g.DrawLine(pen, p, 1.5f, p, 5); g.DrawLine(pen, p, 27, p, 30.5f);
                    g.DrawLine(pen, 1.5f, p, 5, p); g.DrawLine(pen, 27, p, 30.5f, p);
                }
                using (var path = Layered.RoundRect(new RectangleF(5.5f, 5.5f, 21, 21), 4.5f))
                using (var b = new SolidBrush(Color.FromArgb(45, c)))
                {
                    g.FillPath(b, path);
                    g.DrawPath(pen, path);
                }
            }
            using (var path = Layered.RoundRect(new RectangleF(11, 11, 10, 10), 2.5f))
            using (var b = new SolidBrush(c))
                g.FillPath(b, path);
        }

        static void GpuIcon(Graphics g, Color c)
        {
            using (var pen = RoundPen(c, 2.2f))
            using (var thin = RoundPen(c, 1.7f))
            using (var soft = new SolidBrush(Color.FromArgb(45, c)))
            using (var full = new SolidBrush(c))
            {
                g.DrawLines(pen, new[] { new PointF(1.3f, 4.5f), new PointF(4, 4.5f), new PointF(4, 28.5f) }); // thanh gắn vào thùng máy
                using (var path = Layered.RoundRect(new RectangleF(4, 7.5f, 26.7f, 16), 3.5f))
                {
                    g.FillPath(soft, path);
                    g.DrawPath(pen, path);
                }
                g.DrawLine(pen, 9.5f, 27, 18.5f, 27); // chân cắm
                foreach (float cx in new[] { 11.7f, 23f })   // hai quạt
                {
                    const float cy = 15.5f;
                    g.DrawEllipse(thin, cx - 4.3f, cy - 4.3f, 8.6f, 8.6f);
                    for (int k = 0; k < 3; k++)
                    {
                        double a = (k * 120 - 90) * Math.PI / 180;
                        g.DrawLine(thin, cx, cy, cx + (float)Math.Cos(a) * 2.4f, cy + (float)Math.Sin(a) * 2.4f);
                    }
                    g.FillEllipse(full, cx - 1.2f, cy - 1.2f, 2.4f, 2.4f);
                }
            }
        }
    }
}
