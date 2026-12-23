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
        const double SparkSeconds = 60, ChartSeconds = 300; // đường nhỏ trên thẻ: 1 phút; biểu đồ lớn: 5 phút
        const double GapSeconds = 10;                       // cách nhau hơn mức này (bảng đã đóng) thì ngắt nét

        class TempPoint { public DateTime T; public double V; }

        System.Windows.Forms.Timer tempTimer;
        double? tempC, gpuC;
        bool tempIsCpu = true;       // true: số thật của CPU; false: vùng nhiệt chung của máy
        bool tempBusy;
        readonly List<TempPoint> cpuHist = new List<TempPoint>(), gpuHist = new List<TempPoint>();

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
            if (isCpu != tempIsCpu) cpuHist.Clear(); // đổi nguồn đo
            tempC = t;
            gpuC = gpu;
            tempIsCpu = isCpu || !t.HasValue;
            Push(cpuHist, t);
            Push(gpuHist, gpu);
            if (Visible && !settingsMode) RenderNow();
        }

        static void Push(List<TempPoint> hist, double? v)
        {
            var now = DateTime.Now;
            hist.RemoveAll(p => p.T > now || (now - p.T).TotalSeconds > ChartSeconds);
            if (!v.HasValue) return;
            var n = new TempPoint();
            n.T = now; n.V = v.Value;
            hist.Add(n);
        }

        // chiều cao phần nhiệt độ: hàng thẻ + phần mở rộng (nếu có)
        float TempHeight() { return (62 + 138 * (float)drawExpand) * scale; }

        void DrawTempCards(Graphics g, float x, float y, float w, bool light, Color fg, Color muted, Font fLabel, Font fBig, StringFormat sf)
        {
            float s = scale, gap = 10 * s, cw = (w - gap) / 2f, h = 62 * s;
            for (int i = 0; i < 2; i++)
            {
                bool gpu = i == 1;
                var r = new RectangleF(x + i * (cw + gap), y, cw, h);
                double? temp = gpu ? gpuC : tempC;
                var hist = gpu ? gpuHist : cpuHist;
                Color c = Palette.Temp(gpu, temp, light);
                bool open = expandCard == i && drawExpand > 0.01;
                int card = i;
                string id = "temp" + i;
                bool hov = hoverId == id;

                if (open)
                {
                    float ext = gap * (float)drawExpand, ph = 128 * s * (float)drawExpand;
                    var panel = new RectangleF(x, y + h + ext, w, ph);
                    using (var path = TabPath(r, panel, 12 * s, gpu)) DrawGlowBox(g, path, RectangleF.Union(r, panel), c, light, hov);
                    var st = g.Save();
                    g.SetClip(panel, CombineMode.Intersect);
                    DrawTempChart(g, new RectangleF(x, y + h + gap, w, 128 * s), hist, c, light, muted, fLabel, sf);
                    g.Restore(st);
                    AddHit(r, id, () => ToggleCard(card));
                    AddHit(panel, id, () => ToggleCard(card));
                }
                else
                {
                    using (var path = Layered.RoundRect(r, 12 * s)) DrawGlowBox(g, path, r, c, light, hov);
                    AddHit(r, id, () => ToggleCard(card));
                }
                DrawTempCard(g, r, gpu, gpu ? "GPU" : (tempIsCpu ? "CPU" : L.T("Máy")), temp, hist, c, open, hov, fg, muted, fLabel, fBig, sf);
            }
        }

        // khung thẻ liền với phần mở rộng bên dưới, như một tab. mirror: thẻ nằm bên phải
        static GraphicsPath TabPath(RectangleF tab, RectangleF panel, float rad, bool mirror)
        {
            float d = rad * 2;
            float pr = Math.Max(0.2f, Math.Min(d, panel.Height));                    // đường kính góc phần dưới
            float f = Math.Max(0.2f, Math.Min(d, (panel.Y - tab.Bottom) * 2));       // góc lõm chỗ thẻ nối vào phần dưới
            float L = panel.X, R = panel.Right, T = tab.Y, M = panel.Y, B = panel.Bottom, X = panel.X + tab.Width;
            var p = new GraphicsPath();
            p.AddArc(L, T, d, d, 180, 90);
            p.AddArc(X - d, T, d, d, 270, 90);
            p.AddArc(X, M - f, f, f, 180, -90);
            p.AddArc(R - pr, M, pr, pr, 270, 90);
            p.AddArc(R - pr, B - pr, pr, pr, 0, 90);
            p.AddArc(L, B - pr, pr, pr, 90, 90);
            p.CloseFigure();
            if (mirror)
                using (var m = new Matrix(-1, 0, 0, 1, L + R, 0)) p.Transform(m);
            return p;
        }

        // nền + viền phát sáng
        void DrawGlowBox(Graphics g, GraphicsPath path, RectangleF box, Color c, bool light, bool hov)
        {
            float s = scale;
            for (int i = 4; i >= 1; i--) // quầng sáng: vài nét rộng, rất mờ, chồng lên nhau
                using (var pen = new Pen(Color.FromArgb((light ? 10 : 15) + (hov ? 7 : 0), c), (1 + i * 2) * s))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, path);
                }
            using (var b = new SolidBrush(light ? Color.FromArgb(120, 255, 255, 255) : Color.FromArgb(120, 14, 18, 30)))
                g.FillPath(b, path);
            using (var b = new LinearGradientBrush(RectangleF.Inflate(box, 1, 1), Color.FromArgb((light ? 34 : 46) + (hov ? 22 : 0), c), Color.FromArgb((light ? 8 : 10) + (hov ? 14 : 0), c), LinearGradientMode.ForwardDiagonal))
                g.FillPath(b, path);
            using (var pen = new Pen(Color.FromArgb(hov ? 255 : (light ? 190 : 205), c), 1.3f * s))
                g.DrawPath(pen, path);
        }

        void DrawTempCard(Graphics g, RectangleF r, bool gpu, string label, double? temp, List<TempPoint> hist, Color c, bool open, bool hov, Color fg, Color muted, Font fLabel, Font fBig, StringFormat sf)
        {
            float s = scale;
            float icon = 32 * s, ix = r.X + 13 * s, iy = r.Y + (r.Height - icon) / 2f;
            var st = g.Save();
            g.TranslateTransform(ix, iy);
            g.ScaleTransform(icon / 32f, icon / 32f);
            if (gpu) GpuIcon(g, c); else CpuIcon(g, c);
            g.Restore(st);

            float tx = ix + icon + 12 * s;
            string text = temp.HasValue ? Math.Round(Counted(temp).Value).ToString(CultureInfo.InvariantCulture) + "°C" : "—";
            using (var b = new SolidBrush(muted)) g.DrawString(label, fLabel, b, tx, r.Y + 9 * s, sf);
            using (var b = new SolidBrush(temp.HasValue ? fg : muted)) g.DrawString(text, fBig, b, tx, r.Y + 27 * s, sf);

            // mũi tên nhỏ: bấm để mở rộng / thu lại
            float ax = r.Right - 15 * s, ay = r.Y + 12 * s, a = 3.5f * s, dir = open && expandTo > 0 ? -1 : 1;
            using (var pen = RoundPen(Color.FromArgb(hov ? 255 : 150, hov ? c : muted), 1.5f * s))
                g.DrawLines(pen, new[] { new PointF(ax - a, ay - a / 2 * dir), new PointF(ax, ay + a / 2 * dir), new PointF(ax + a, ay - a / 2 * dir) });

            float lx = tx + g.MeasureString("100°C", fBig, 1000, sf).Width + 6 * s;
            var box = new RectangleF(lx, r.Y + 22 * s, r.Right - 14 * s - lx, r.Height - 38 * s);
            if (hist.Count == 0 || box.Width < 16 * s) return;
            var pts = Recent(hist, SparkSeconds);
            double lo, hi;
            Range(pts, out lo, out hi);
            // khung tối thiểu 8°C để dao động 1–2°C không bị vẽ thành núi
            double mid = (lo + hi) / 2, half = Math.Max(8, hi - lo) / 2;
            DrawHistory(g, box, pts, mid - half, mid + half, 6 * s, c);
        }

        // phần mở rộng: biểu đồ lớn + thấp nhất, cao nhất
        void DrawTempChart(Graphics g, RectangleF r, List<TempPoint> hist, Color c, bool light, Color muted, Font f, StringFormat sf)
        {
            float s = scale, px = 14 * s;
            using (var mb = new SolidBrush(muted))
            {
                if (hist.Count == 0)
                {
                    g.DrawString(L.T("Chưa đọc được nhiệt độ"), f, mb, r.X + px, r.Y + 10 * s, sf);
                    return;
                }
                double lo, hi;
                Range(hist, out lo, out hi);

                // "Thấp nhất 45°C   Cao nhất 78°C", số tô màu của thẻ
                float x = r.X + px, y = r.Y + 8 * s;
                using (var cb = new SolidBrush(c))
                    for (int i = 0; i < 2; i++)
                    {
                        string name = (i == 0 ? L.T("Thấp nhất") : L.T("Cao nhất")) + " ", val = Math.Round(i == 0 ? lo : hi) + "°C";
                        g.DrawString(name, f, mb, x, y, sf); x += g.MeasureString(name, f, 1000, sf).Width;
                        g.DrawString(val, f, cb, x, y, sf); x += g.MeasureString(val, f, 1000, sf).Width + 18 * s;
                    }
                double secs = (hist[hist.Count - 1].T - hist[0].T).TotalSeconds;
                string span = secs < 2 ? L.T("vừa bắt đầu đo") : secs < 60 ? L.F("{0} giây qua", Math.Round(secs)) : L.F("{0} phút qua", Math.Round(secs / 60));
                g.DrawString(span, f, mb, r.Right - px - g.MeasureString(span, f, 1000, sf).Width, y, sf);

                // trục: vạch tròn số, cách nhau 5, 10 hoặc 20 độ
                double step = hi - lo <= 12 ? 5 : hi - lo <= 28 ? 10 : 20;
                double bot = Math.Floor((lo - 1) / step) * step, top = Math.Ceiling((hi + 1) / step) * step;
                if (top - bot < step * 2) top = bot + step * 2;
                float axis = g.MeasureString("100°", f, 1000, sf).Width + 8 * s;
                var plot = new RectangleF(r.X + px + axis, r.Y + 38 * s, r.Width - 2 * px - axis, r.Height - 52 * s);
                using (var pen = new Pen(light ? Color.FromArgb(28, 0, 0, 0) : Color.FromArgb(30, 255, 255, 255), 1))
                    for (double v = bot; v <= top + 0.01; v += step)
                    {
                        float gy = (float)(plot.Bottom - plot.Height * (v - bot) / (top - bot));
                        g.DrawLine(pen, plot.X, gy, plot.Right, gy);
                        string t = Math.Round(v) + "°";
                        var sz = g.MeasureString(t, f, 1000, sf);
                        g.DrawString(t, f, mb, plot.X - 8 * s - sz.Width, gy - sz.Height / 2, sf);
                    }
                DrawHistory(g, plot, hist, bot, top, 0, c);
            }
        }

        static List<TempPoint> Recent(List<TempPoint> hist, double seconds)
        {
            var from = hist[hist.Count - 1].T.AddSeconds(-seconds);
            return hist.FindAll(p => p.T >= from);
        }

        static void Range(List<TempPoint> pts, out double lo, out double hi)
        {
            lo = double.MaxValue; hi = double.MinValue;
            foreach (var p in pts) { lo = Math.Min(lo, p.V); hi = Math.Max(hi, p.V); }
        }

        // đường nhiệt độ theo thời gian, tô mờ bên dưới; ngắt nét ở những đoạn bảng đã đóng
        void DrawHistory(Graphics g, RectangleF r, List<TempPoint> hist, double bot, double top, float below, Color c)
        {
            float s = scale;
            DateTime t0 = hist[0].T;
            double secs = (hist[hist.Count - 1].T - t0).TotalSeconds;
            var end = new PointF();
            for (int i = 0; i < hist.Count; )
            {
                int j = i + 1;
                while (j < hist.Count && (hist[j].T - hist[j - 1].T).TotalSeconds <= GapSeconds) j++;
                var vals = Smooth(hist, i, j);
                var pts = new List<PointF>();
                for (int k = i; k < j; k++)
                {
                    float px = secs < 0.5 ? r.Right : (float)(r.X + r.Width * (hist[k].T - t0).TotalSeconds / secs);
                    pts.Add(new PointF(px, (float)(r.Bottom - r.Height * (vals[k - i] - bot) / (top - bot))));
                }
                if (hist.Count == 1) pts.Insert(0, new PointF(r.X, pts[0].Y)); // mới có một số đo: vẽ đường phẳng
                i = j;
                end = pts[pts.Count - 1];
                if (pts.Count < 2) continue;

                using (var line = new GraphicsPath())
                using (var area = new GraphicsPath())
                {
                    var arr = pts.ToArray();
                    float by = r.Bottom + below;
                    line.AddCurve(arr, 0.4f);
                    area.AddCurve(arr, 0.4f);
                    area.AddLine(end, new PointF(end.X, by));
                    area.AddLine(new PointF(end.X, by), new PointF(arr[0].X, by));
                    area.CloseFigure();
                    using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 4 * s, r.Width, by - r.Y + 5 * s), Color.FromArgb(70, c), Color.FromArgb(0, c), LinearGradientMode.Vertical))
                        g.FillPath(b, area);
                    using (var pen = RoundPen(Color.FromArgb(50, c), 5 * s)) g.DrawPath(pen, line);
                    using (var pen = RoundPen(c, 2 * s)) g.DrawPath(pen, line);
                }
            }
            using (var b = new SolidBrush(Color.FromArgb(70, c))) g.FillEllipse(b, end.X - 4.5f * s, end.Y - 4.5f * s, 9 * s, 9 * s);
            using (var b = new SolidBrush(c)) g.FillEllipse(b, end.X - 2.5f * s, end.Y - 2.5f * s, 5 * s, 5 * s);
        }

        // trung bình trượt 7 điểm: cảm biến chỉ báo số nguyên nên đường gốc bị bậc thang
        static List<double> Smooth(List<TempPoint> src, int from, int to)
        {
            var res = new List<double>(to - from);
            for (int i = from; i < to; i++)
            {
                int k = Math.Min(3, Math.Min(i - from, to - 1 - i));
                double sum = 0;
                for (int j = i - k; j <= i + k; j++) sum += src[j].V;
                res.Add(sum / (2 * k + 1));
            }
            return res;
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
