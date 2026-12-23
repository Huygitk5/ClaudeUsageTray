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
    partial class UsagePopup
    {
        // ---------------------------------------------------------- vẽ phần tĩnh (bản 1.15: mèo vẽ riêng từng khung hình)
        Bitmap Draw()
        {
            if (settingsMode) return DrawSettings();
            hits.Clear();
            drawCount = CountK();
            drawExpand = ExpandK();
            bool light = Palette.LightTaskbar();
            float s = scale;
            bool sprites = MascotSprites.Available && cfg.ShowMascot;
            float catColW = sprites ? 172 * s : 0;
            int W = (int)Math.Round((sprites ? 498 : 344) * s);
            float pad = 16 * s;
            bool stale = error != null;

            Color fg = Palette.Text(light);
            Color muted = light ? Color.FromArgb(255, 96, 100, 110) : Color.FromArgb(255, 160, 167, 180);

            UsageWindow five = data != null ? data.FiveHour : null;
            UsageWindow week = data != null ? data.Week : null;
            var others = data != null ? data.Others : new List<UsageWindow>();
            double? p5 = five == null ? null : five.Percent, p7 = week == null ? null : week.Percent;
            Color c5 = Palette.Level(false, p5, cfg, light, stale), c7 = Palette.Level(true, p7, cfg, light, stale);
            int l5 = stale ? 0 : Palette.LevelOf(p5, cfg), l7 = stale ? 0 : Palette.LevelOf(p7, cfg);

            using (var fTitle = Layered.UiFont(16 * s, true))
            using (var fSmall = Layered.UiFont(12 * s, false))
            using (var fLabel = Layered.UiFont(14 * s, false))
            using (var fBig = Layered.UiFont(21 * s, true))
            using (var fBtn = Layered.UiFont(12.5f * s, false))
            {
                Font fIcon = Layered.IconFont(13 * s);
                var sf = new StringFormat(StringFormat.GenericTypographic);
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

                float x0 = pad + catColW + (sprites ? 6 * s : 0);   // cột phải: tiêu đề + 2 chỉ số
                float rw = W - x0 - pad;
                float rowH = 74 * s;

                // ---- tính chiều cao
                float errH = 0, noteH = 0;
                using (var tmp = new Bitmap(1, 1))
                using (var g0 = Graphics.FromImage(tmp))
                {
                    if (error != null) errH = g0.MeasureString("⚠  " + error.Replace(" | ", "\n"), fSmall, (int)(W - 2 * pad - 24 * s)).Height + 18 * s;
                    if (note != null) noteH = g0.MeasureString("ⓘ  " + note, fSmall, (int)(W - 2 * pad - 24 * s)).Height + 18 * s;
                }
                float headH = 52 * s;
                float rightH = headH + rowH * 2 + (others.Count > 0 ? 6 * s + others.Count * 30 * s : 0);
                float topH = Math.Max(rightH, sprites ? 200 * s : 0);
                float tempH = TempHeight();   // hai thẻ nhiệt độ CPU, GPU
                float H = pad + topH + 10 * s + tempH;
                if (error != null) H += 10 * s + errH;
                if (note != null) H += 10 * s + noteH;
                H += 14 * s + 1 + 12 * s + 36 * s + pad;

                var bmp = new Bitmap(W, (int)Math.Ceiling(H), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.Clear(Color.Transparent);

                    // ---- nền: tối trong suốt, ngả màu theo mốc (trái: 5 giờ, phải: tuần), viền chuyển màu, trang trí
                    var decoT = Decor.Current(cfg);
                    DrawPanel(g, W, bmp.Height, c5, c7, l5, l7, light, decoT);

                    // ---- mèo bên trái
                    hasCat = sprites;
                    if (sprites)
                    {
                        catBox = new RectangleF(pad - 4 * s, pad, catColW, topH);
                        catP5 = p5; catStale = stale; catColor = c5; catLight = light;
                        AddHit(catBox, "cat", PetCat);
                    }

                    // ---- tiêu đề + nút đóng
                    float y = pad;
                    using (var b = new SolidBrush(fg)) g.DrawString(L.T("Mức dùng Claude"), fTitle, b, x0, y, sf);
                    string sub = fetching ? L.T("Đang cập nhật…") : (data != null ? data.Source.Replace(" (đã tự làm mới token)", "") + " · " + okAt.ToString("HH:mm") : "");
                    if (decoT != null && sub.Length > 0) sub += " · " + L.T(decoT.Name);
                    using (var b = new SolidBrush(muted)) g.DrawString(sub, fSmall, b, x0 + 1 * s, y + 24 * s, sf);
                    DrawClose(g, W - pad - 22 * s, y - 2 * s, light, muted);
                    y += headH;

                    // ---- 2 chỉ số chính
                    DrawRow(g, x0, y, rw, five, false, L.T("Phiên 5 giờ"), light, stale, fg, muted, fLabel, fSmall, fBig, sf);
                    y += rowH;
                    DrawRow(g, x0, y, rw, week, true, L.T("Tuần · mọi model"), light, stale, fg, muted, fLabel, fSmall, fBig, sf);
                    y += rowH;

                    // ---- giới hạn tuần theo model (nếu có)
                    if (others.Count > 0)
                    {
                        y += 6 * s;
                        foreach (var w in others)
                        {
                            Color lc = Palette.Level(true, w.Percent, cfg, light, stale);
                            string name = PrettyName(w.Key);
                            string pctText = w.Percent.HasValue ? Math.Round(Counted(w.Percent).Value) + "%" : "—";
                            using (var b = new SolidBrush(muted)) g.DrawString(name, fSmall, b, x0, y, sf);
                            var psz = g.MeasureString(pctText, fSmall, 1000, sf);
                            using (var b = new SolidBrush(fg)) g.DrawString(pctText, fSmall, b, x0 + rw - psz.Width, y, sf);
                            DrawBar(g, new RectangleF(x0, y + 18 * s, rw, 4 * s), Counted(w.Percent), lc, light);
                            y += 30 * s;
                        }
                    }
                    y = pad + topH;

                    // ---- nhiệt độ CPU, GPU
                    y += 10 * s;
                    DrawTempCards(g, pad, y, W - 2 * pad, light, fg, muted, fSmall, fBig, sf);
                    y += tempH;

                    // ---- lỗi
                    if (error != null)
                    {
                        y += 10 * s;
                        var er = new RectangleF(pad, y, W - 2 * pad, errH);
                        Color warn = light ? Color.FromArgb(255, 179, 110, 0) : Color.FromArgb(255, 245, 181, 42);
                        bool hov = hoverId == "err";
                        using (var path = Layered.RoundRect(er, 8 * s))
                        using (var b = new SolidBrush(Color.FromArgb(hov ? 46 : 30, warn)))
                            g.FillPath(b, path);
                        using (var b = new SolidBrush(warn))
                            g.DrawString("⚠  " + error.Replace(" | ", "\n"), fSmall, b, new RectangleF(er.X + 12 * s, er.Y + 9 * s, er.Width - 24 * s, er.Height - 12 * s));
                        AddHit(er, "err", () => { HidePopup(); if (OnDetails != null) OnDetails(); });
                        y += errH;
                    }

                    // ---- ghi chú (tạm hoãn do 429, vừa bấm làm mới…)
                    if (note != null)
                    {
                        y += 10 * s;
                        var nr = new RectangleF(pad, y, W - 2 * pad, noteH);
                        using (var path = Layered.RoundRect(nr, 8 * s))
                        using (var b = new SolidBrush(light ? Color.FromArgb(14, 0, 0, 0) : Color.FromArgb(18, 255, 255, 255)))
                            g.FillPath(b, path);
                        using (var b = new SolidBrush(muted))
                            g.DrawString("ⓘ  " + note, fSmall, b, new RectangleF(nr.X + 12 * s, nr.Y + 9 * s, nr.Width - 24 * s, nr.Height - 12 * s));
                        y += noteH;
                    }

                    // ---- đường kẻ
                    y += 14 * s;
                    using (var pen = new Pen(light ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(36, 255, 255, 255), 1))
                        g.DrawLine(pen, pad, y, W - pad, y);
                    y += 1 + 12 * s;

                    // ---- hàng nút
                    float bw = (W - 2 * pad - 2 * 6 * s) / 3f, bh = 36 * s;
                    string[] labels = { L.T("Làm mới"), L.T("Trang Usage"), L.T("Cài đặt") };
                    string[] glyphs = { "\uE72C", "\uE8A7", "\uE713" };
                    string[] ids = { "refresh", "open", "settings" };
                    for (int i = 0; i < 3; i++)
                    {
                        var r = new RectangleF(pad + i * (bw + 6 * s), y, bw, bh);
                        bool hov = hoverId == ids[i];
                        using (var path = Layered.RoundRect(r, 10 * s))
                        {
                            using (var b = new SolidBrush(light ? Color.FromArgb(hov ? 26 : 12, 0, 0, 0) : Color.FromArgb(hov ? 34 : 14, 255, 255, 255)))
                                g.FillPath(b, path);
                            if (hov)
                                using (var pen = new Pen(Color.FromArgb(120, l5 >= l7 ? c5 : c7), Math.Max(1f, s)))
                                    g.DrawPath(pen, path);
                        }
                        var tsz = g.MeasureString(labels[i], fBtn, 1000, sf);
                        float gw = fIcon != null ? g.MeasureString(glyphs[i], fIcon, 1000, sf).Width + 6 * s : 0;
                        float tx = r.X + (r.Width - tsz.Width - gw) / 2f;
                        float ty = r.Y + (r.Height - tsz.Height) / 2f;
                        if (fIcon != null)
                            using (var b = new SolidBrush(muted))
                                g.DrawString(glyphs[i], fIcon, b, tx, r.Y + (r.Height - fIcon.Height) / 2f + 1 * s, sf);
                        using (var b = new SolidBrush(fg)) g.DrawString(labels[i], fBtn, b, tx + gw, ty, sf);

                        string id = ids[i];
                        if (id == "refresh") AddHit(r, id, () => { if (OnRefresh != null) OnRefresh(); });
                        else if (id == "open") AddHit(r, id, () => { HidePopup(); if (OnOpenUsage != null) OnOpenUsage(); });
                        else AddHit(r, id, () => OpenSettings(-1));
                    }
                }
                if (fIcon != null) fIcon.Dispose();
                return bmp;
            }
        }

        // một chỉ số: vòng + tên + % bên phải, thanh tiến độ chuyển màu, dòng giờ đặt lại
        void DrawRow(Graphics g, float x, float y, float w, UsageWindow win, bool isWeek, string label, bool light, bool stale,
                     Color fg, Color muted, Font fLabel, Font fSmall, Font fBig, StringFormat sf)
        {
            float s = scale;
            double? pct = win == null ? null : win.Percent;
            Color lc = Palette.Level(isWeek, pct, cfg, light, stale);
            int lvl = Palette.LevelOf(pct, cfg);
            pct = Counted(pct); // màu theo số thật, số hiện ra đếm dần lúc mở bảng

            float D = 28 * s;
            Layered.DrawRing(g, x, y + D / 2, D, pct, lc, isWeek, light, s);
            using (var b = new SolidBrush(fg)) g.DrawString(label, fLabel, b, x + D + 10 * s, y + 5 * s, sf);
            string big = pct.HasValue ? Math.Round(pct.Value) + "%" : "—";
            var bsz = g.MeasureString(big, fBig, 1000, sf);
            using (var b = new SolidBrush(!stale && lvl >= 1 ? lc : fg)) g.DrawString(big, fBig, b, x + w - bsz.Width, y + 1 * s, sf);

            DrawBar(g, new RectangleF(x, y + 37 * s, w, 7 * s), pct, lc, light);

            if (win != null && win.ResetsAt.HasValue)
            {
                string line = L.F("Đặt lại {0}  ·  còn {1}", ResetLabel(win.ResetsAt.Value), Countdown(win.ResetsAt.Value));
                using (var b = new SolidBrush(muted)) g.DrawString(line, fSmall, b, x, y + 50 * s, sf);
            }
        }

        void DrawBar(Graphics g, RectangleF r, double? pct, Color c, bool light)
        {
            using (var path = Layered.RoundRect(r, r.Height / 2))
            using (var b = new SolidBrush(light ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(40, 255, 255, 255)))
                g.FillPath(b, path);
            if (pct.HasValue && pct.Value > 0)
            {
                float w = (float)(r.Width * Math.Min(100, pct.Value) / 100.0);
                w = Math.Max(w, r.Height);
                var fr = new RectangleF(r.X, r.Y, w, r.Height);
                // sáng ở đầu, đậm dần về cuối + quầng sáng nhẹ
                Color hi = Color.FromArgb(255, c.R + (255 - c.R) * 2 / 5, c.G + (255 - c.G) * 2 / 5, c.B + (255 - c.B) * 2 / 5);
                using (var gpath = Layered.RoundRect(new RectangleF(fr.X - 1, fr.Y - 2, fr.Width + 2, fr.Height + 4), fr.Height / 2 + 2))
                using (var gb = new SolidBrush(Color.FromArgb(light ? 24 : 40, c)))
                    g.FillPath(gb, gpath);
                using (var path = Layered.RoundRect(fr, r.Height / 2))
                using (var b = new LinearGradientBrush(new RectangleF(fr.X - 1, fr.Y, fr.Width + 2, fr.Height), hi, c, LinearGradientMode.Horizontal))
                    g.FillPath(b, path);
            }
        }
    }
}
