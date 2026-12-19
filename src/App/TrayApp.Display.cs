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
    partial class TrayApp
    {
        // ------------------------------------------------------------ hiển thị
        // bản sao để hiển thị: giới hạn nào đã qua giờ đặt lại thì hiện "—" thay vì số cũ của chu kỳ trước
        static UsageWindow Fresh(UsageWindow w)
        {
            if (w == null || !w.ResetsAt.HasValue || DateTime.Now < w.ResetsAt.Value) return w;
            var c = new UsageWindow();
            c.Key = w.Key;
            return c;
        }

        FetchResult View()
        {
            if (last == null) return null;
            var v = new FetchResult();
            v.Ok = true;
            v.Source = last.Source;
            v.FiveHour = Fresh(last.FiveHour);
            v.Week = Fresh(last.Week);
            foreach (var w in last.Others) v.Others.Add(Fresh(w));
            return v;
        }

        string CurrentNote()
        {
            if (flashNote != null && DateTime.Now < flashUntil) return flashNote;
            flashNote = null;
            return rateNote;
        }

        void RenderAll()
        {
            bool stale = lastError != null;
            var view = View();
            string note = CurrentNote();
            UsageWindow five = view != null ? view.FiveHour : null;
            UsageWindow week = view != null ? view.Week : null;

            SetIcon(iconFive, ref hFive, ref drawnFive, five, false, stale);
            SetIcon(iconWeek, ref hWeek, ref drawnWeek, week, true, stale);

            iconFive.Text = Clip("Claude 5 giờ: " + Describe(five, true));
            iconWeek.Text = Clip("Claude tuần: " + Describe(week, true));

            // tooltip của thanh: không giới hạn 63 ký tự như icon khay
            var tip = new StringBuilder();
            tip.AppendLine("Phiên 5 giờ: " + Describe(five, true));
            tip.AppendLine("Tuần: " + Describe(week, true));
            if (view != null)
                foreach (var w in view.Others) tip.AppendLine(PrettyName(w.Key) + ": " + Describe(w, true));
            if (note != null && lastError == null) tip.AppendLine("ⓘ " + note);
            tip.Append(lastError != null ? "⚠ " + FirstPart(lastError) : (last != null ? "Cập nhật lúc " + lastOkAt.ToString("HH:mm") : "Đang tải…"));
            pill.SetData(five, week, stale, tip.ToString());
            popup.SetData(view, lastOkAt, lastError, fetching, note);
        }

        static string FirstPart(string err)
        {
            string s = err.Split(new[] { " | " }, StringSplitOptions.None)[0];
            return s.Length > 90 ? s.Substring(0, 89) + "…" : s;
        }

        static string PrettyName(string key)
        {
            string s = key.StartsWith("seven_day_") ? key.Substring(10) : key;
            if (s == "oauth_apps") return "Tuần · ứng dụng OAuth";
            if (s.Length > 0) s = char.ToUpper(s[0]) + s.Substring(1).Replace('_', ' ');
            return "Tuần · " + s;
        }

        static string Describe(UsageWindow w, bool shortForm)
        {
            if (w == null || !w.Percent.HasValue) return "—";
            string s = Math.Round(w.Percent.Value) + "%";
            if (w.ResetsAt.HasValue)
            {
                if (shortForm)
                    s += " · reset " + ResetLabel(w.ResetsAt.Value) + " (còn " + Countdown(w.ResetsAt.Value) + ")";
                else
                    s += "   — đặt lại " + ResetLabel(w.ResetsAt.Value) + " (còn " + Countdown(w.ResetsAt.Value) + ")";
            }
            return s;
        }

        static string ResetLabel(DateTime t)
        {
            if (t.Date == DateTime.Today) return t.ToString("HH:mm");
            if (t.Date == DateTime.Today.AddDays(1)) return "mai " + t.ToString("HH:mm");
            string day = t.DayOfWeek == DayOfWeek.Sunday ? "CN" : "T" + ((int)t.DayOfWeek + 1);
            return day + " " + t.ToString("HH:mm");
        }

        static string Countdown(DateTime t)
        {
            var d = t - DateTime.Now;
            if (d.TotalMinutes < 1) return "<1m";
            if (d.TotalDays >= 1) return string.Format("{0}d{1}h", (int)d.TotalDays, d.Hours);
            if (d.TotalHours >= 1) return string.Format("{0}h{1:00}m", (int)d.TotalHours, d.Minutes);
            return string.Format("{0}m", d.Minutes);
        }

        static string Clip(string s)
        {
            return s.Length <= 63 ? s : s.Substring(0, 62) + "…";
        }

        // icon khay (tùy chọn): cùng phong cách vòng tiến độ + số
        void SetIcon(NotifyIcon ni, ref IntPtr handle, ref string drawn, UsageWindow w, bool isWeek, bool stale)
        {
            bool light = Palette.LightTaskbar();
            double? pct = w == null ? null : w.Percent;
            Color c = Palette.Level(isWeek, pct, cfg, light, stale);
            string text = pct.HasValue ? ((int)Math.Round(pct.Value)).ToString(CultureInfo.InvariantCulture) : (lastError != null ? "!" : "…");
            string sig = text + "|" + c.ToArgb() + "|" + light + "|" + SystemInformation.SmallIconSize.Width + "|" + (pct.HasValue ? Math.Round(pct.Value) : -1);
            if (sig == drawn && handle != IntPtr.Zero) return;
            drawn = sig;
            IntPtr newHandle = DrawIcon(text, pct, c, Palette.Text(light), light);
            Icon old = ni.Icon;
            ni.Icon = Icon.FromHandle(newHandle);
            if (old != null) old.Dispose();
            if (handle != IntPtr.Zero) DestroyIcon(handle);
            handle = newHandle;
        }

        static IntPtr DrawIcon(string text, double? pct, Color ringColor, Color textColor, bool light)
        {
            int s = SystemInformation.SmallIconSize.Width;
            if (s < 16) s = 16;
            using (var bmp = new Bitmap(s, s))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                float stroke = Math.Max(1.6f, s / 9f);
                var r = new RectangleF(stroke / 2, stroke / 2, s - stroke, s - stroke);
                using (var track = new Pen(light ? Color.FromArgb(50, 0, 0, 0) : Color.FromArgb(60, 255, 255, 255), stroke))
                    g.DrawEllipse(track, r);
                if (pct.HasValue && pct.Value > 0)
                {
                    float sweep = (float)Math.Min(360.0, 360.0 * pct.Value / 100.0);
                    using (var arc = new Pen(ringColor, stroke))
                    {
                        arc.StartCap = LineCap.Round;
                        arc.EndCap = LineCap.Round;
                        if (sweep >= 359.9f) g.DrawEllipse(arc, r); else g.DrawArc(arc, r, -90f, Math.Max(sweep, 1f));
                    }
                }
                var sf = new StringFormat(StringFormat.GenericTypographic);
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                float maxW = s - stroke * 2.4f;
                float size = s * (text.Length >= 3 ? 0.4f : 0.5f);
                Font font = null;
                while (true)
                {
                    if (font != null) font.Dispose();
                    font = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel);
                    var sz = g.MeasureString(text, font, 1000, sf);
                    if (sz.Width <= maxW || size <= 5) break;
                    size -= 0.5f;
                }
                using (font)
                using (var fb = new SolidBrush(textColor))
                    g.DrawString(text, font, fb, new RectangleF(0, 0.5f, s, s), sf);
                return bmp.GetHicon();
            }
        }
    }
}
