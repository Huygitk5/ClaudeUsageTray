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
    partial class PillWindow
    {
        // ---------------------------------------------------------- vẽ
        public void RenderNow()
        {
            if (!IsHandleCreated) CreateHandle();
            lightAt = -99; // đọc lại chế độ sáng/tối của taskbar
            if (PushFrame()) return;
            Reposition();
        }

        // vẽ một khung hình cho hiệu ứng: không dò lại vị trí taskbar trừ khi kích thước thanh đổi
        void RenderFrame()
        {
            if (!IsHandleCreated) return;
            PushFrame();
        }

        // trả về true nếu đã gọi Reposition (vì kích thước đổi)
        bool PushFrame()
        {
            using (var bmp = Draw())
            {
                if (Width != bmp.Width || Height != bmp.Height)
                {
                    // giữ mép phải cố định khi độ rộng thay đổi (vd 9% -> 10%)
                    int right = Left + Width;
                    Size = new Size(bmp.Width, bmp.Height);
                    if (right > bmp.Width) Left = right - bmp.Width;
                    Push(bmp);
                    Reposition();
                    if (popPending) { popPending = false; Kick(); }
                    return true;
                }
                Push(bmp);
            }
            if (popPending) { popPending = false; Kick(); }
            return false;
        }

        Bitmap Draw()
        {
            bool light = Light();
            double now = Now;
            float s = scale * K;           // mọi kích thước bên trong co giãn theo tỉ lệ người dùng kéo
            int H = (int)Math.Round(36 * s);
            float D = 24 * s;              // đường kính vòng
            float pad = 11 * s, gap = 6 * s, sepGap = 11 * s;

            int ph5, ph7;
            double? p5 = ShownAt(slots[0], now, out ph5), p7 = ShownAt(slots[1], now, out ph7);
            string t5 = ph5 == 2 ? "0%" : PctOf(p5), t7 = ph7 == 2 ? "0%" : PctOf(p7);
            Font font = GetFont(15 * s);
            var sf = new StringFormat(StringFormat.GenericTypographic);
            sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            float w5, w7;
            using (var tmp = new Bitmap(1, 1))
            using (var g0 = Graphics.FromImage(tmp))
            {
                g0.TextRenderingHint = TextRenderingHint.AntiAlias;
                // đặt độ rộng tối thiểu theo "88%" để thanh không nhảy kích thước liên tục
                float minW = g0.MeasureString("88%", font, 1000, sf).Width;
                w5 = Math.Max(minW, Math.Max(g0.MeasureString(t5, font, 1000, sf).Width, g0.MeasureString(PctText(five), font, 1000, sf).Width));
                w7 = Math.Max(minW, Math.Max(g0.MeasureString(t7, font, 1000, sf).Width, g0.MeasureString(PctText(week), font, 1000, sf).Width));
                // trong lúc chạy hiệu ứng giữ độ rộng lớn nhất (vd đếm từ 100% xuống) để thanh không co giật
                if (SlotBusy(slots[0], now)) w5 = Math.Max(w5, g0.MeasureString(slots[0].WidthText, font, 1000, sf).Width);
                if (SlotBusy(slots[1], now)) w7 = Math.Max(w7, g0.MeasureString(slots[1].WidthText, font, 1000, sf).Width);
            }
            // linh vật: chừa chỗ bên trái vòng 5 giờ, và khoảng trống phía trên cho mèo ló đầu
            bool sprites = MascotOn && MascotSprites.Available;
            float catK = CatK * s;
            float cellH = 50 * s, cellW = cellH * MascotSprites.Aspect;   // ô ảnh mèo
            float mascotW = !MascotOn ? 0 : sprites ? 1 * s + cellW - pad : 3 * s + 86 * catK + 3 * s - pad;
            int top = !MascotOn ? 0
                : sprites ? (int)Math.Ceiling(cellH * MascotSprites.AnchorY - (H - 3 * s))
                : (int)Math.Round(15 * s);
            headroomPx = top;
            catRight = MascotOn ? pad + mascotW : 0;
            int W = (int)Math.Ceiling(pad + mascotW + D + gap + w5 + sepGap + 1 * s + sepGap + D + gap + w7 + pad);

            var bmp = new Bitmap(W, H + top, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.Clear(Color.Transparent);
                g.TranslateTransform(0, top);     // thanh nằm dưới khoảng ló đầu

                // trang trí: vài hạt rơi nhẹ phía sau thanh và khoảng ló đầu
                var deco = Decor.Current(cfg);
                if (deco != null && cfg.DecorPill)
                    Decor.DrawParticles(g, deco, new RectangleF(0, -top, W, H + top), now, 7, 15 * s, motionOk, 200);

                Color bg = light ? Color.FromArgb(hover ? 34 : 20, 0, 0, 0) : Color.FromArgb(hover ? 40 : 22, 255, 255, 255);

                // viền theo mốc: nửa trái (mèo + 5 giờ) màu của phiên 5 giờ, nửa phải màu của tuần,
                // chuyển dần qua vạch ngăn; mốc càng cao viền càng sáng và quầng sáng bên trong càng rõ
                Color c5 = Palette.Level(false, p5, cfg, light, stale), c7 = Palette.Level(true, p7, cfg, light, stale);
                int l5 = stale ? 0 : Palette.LevelOf(p5, cfg), l7 = stale ? 0 : Palette.LevelOf(p7, cfg);
                float sepX = pad + mascotW + D + gap + w5 + sepGap;
                float split = sepX / W, band = 12 * s / W;

                var rect = new RectangleF(0.5f, 0.5f, W - 1.5f, H - 1.5f);
                using (var path = RoundRect(rect, 10 * s))
                {
                    using (var b = new SolidBrush(bg)) g.FillPath(b, path);
                    // nền ngả nhẹ theo màu mốc
                    using (var tint = SplitBrush(W, H, split, band, c5, TintAlpha(l5, light), c7, TintAlpha(l7, light)))
                        g.FillPath(tint, path);
                    // quầng sáng bên trong: vài nét viền lùi vào trong, mờ dần
                    for (int i = 3; i >= 1; i--)
                    {
                        float inset = i * 1.3f * s;
                        double fade = (4 - i) / 4.0;
                        int ga5 = (int)(GlowAlpha(l5) * fade * 0.55), ga7 = (int)(GlowAlpha(l7) * fade * 0.55);
                        if (ga5 <= 0 && ga7 <= 0) continue;
                        var ri = new RectangleF(rect.X + inset, rect.Y + inset, rect.Width - 2 * inset, rect.Height - 2 * inset);
                        using (var gp = RoundRect(ri, Math.Max(2f, 10 * s - inset)))
                        using (var gb = SplitBrush(W, H, split, band, c5, ga5, c7, ga7))
                        using (var gpen = new Pen(gb, 1.4f * s))
                            g.DrawPath(gpen, gp);
                    }
                    // viền chính
                    using (var bb = SplitBrush(W, H, split, band, c5, BorderAlpha(l5, stale), c7, BorderAlpha(l7, stale)))
                    using (var pen = new Pen(bb, Math.Max(1f, 1.3f * s)))
                        g.DrawPath(pen, path);
                }

                // lóe sáng một lần khi có số mới: phủ màu của giới hạn vừa đổi, tắt dần
                double fp = (now - flashT0) / FlashDur;
                if (fp >= 0 && fp < 1)
                {
                    double k = (1 - fp) * (1 - fp);
                    Color fc = Palette.Level(flashSlot == 1, flashSlot == 1 ? p7 : p5, cfg, light, false);
                    using (var path = RoundRect(rect, 10 * s))
                    using (var fb = new SolidBrush(Color.FromArgb((int)((light ? 70 : 60) * k), fc)))
                    using (var fpen = new Pen(Color.FromArgb((int)(220 * k), fc), Math.Max(1f, 1.4f * s)))
                    {
                        g.FillPath(fb, path);
                        g.DrawPath(fpen, path);
                    }
                }

                // hạt sáng/gợn sóng không được tràn ra ngoài viền thanh
                var clipPath = RoundRect(rect, 10 * s);
                g.SetClip(clipPath);
                float x = pad + mascotW, cy = H / 2f;
                float cx5 = x + D / 2;
                DrawResetGlow(g, slots[0], cx5, cy, D, false, light, now);
                DrawResetSparks(g, slots[0], cx5, cy, D, false, light, now);   // vẽ dưới vòng và chữ
                DrawItem(g, x, cy, D, p5, false, t5, font, sf, light);
                DrawActivity(g, cx5, cy, D, light, now);
                x += D + gap + w5 + sepGap;
                using (var sp = new Pen(light ? Color.FromArgb(60, 0, 0, 0) : Color.FromArgb(70, 255, 255, 255), Math.Max(1f, s)))
                    g.DrawLine(sp, x, cy - 9 * s, x, cy + 9 * s);
                x += 1 * s + sepGap;
                float cx7 = x + D / 2;
                DrawResetGlow(g, slots[1], cx7, cy, D, true, light, now);
                DrawResetSparks(g, slots[1], cx7, cy, D, true, light, now);
                DrawItem(g, x, cy, D, p7, true, t7, font, sf, light);
                g.ResetClip();
                clipPath.Dispose();

                // mèo vẽ sau cùng, không bị cắt theo viền thanh để ló đầu lên trên
                if (sprites) catFeet = new PointF(1 * s + cellW / 2, top + H - 3 * s);
                if (MascotOn && Away) DrawPawPrints(g, 1 * s + cellW / 2, H / 2f, s, light);
                else if (MascotOn)
                {
                    if (sprites) DrawSpriteCat(g, 1 * s, H - 3 * s, cellH, now, p5, p7);
                    else Mascot.Draw(g, 3 * s, -top, catK, PoseAt(now, p5, p7), light);
                }
            }
            return bmp;
        }

        // cọ ngang: màu a ở bên trái vị trí split, màu b ở bên phải, chuyển dần trong khoảng band
        static LinearGradientBrush SplitBrush(float W, float H, float split, float band, Color a, int alphaA, Color b, int alphaB)
        {
            alphaA = Math.Max(0, Math.Min(255, alphaA));
            alphaB = Math.Max(0, Math.Min(255, alphaB));
            var lg = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(1, W), Math.Max(1, H)), Color.FromArgb(alphaA, a), Color.FromArgb(alphaB, b), LinearGradientMode.Horizontal);
            float p0 = Math.Max(0.01f, Math.Min(0.98f, split - band)), p1 = Math.Max(p0 + 0.005f, Math.Min(0.99f, split + band));
            var cb = new ColorBlend(4);
            cb.Colors = new[] { Color.FromArgb(alphaA, a), Color.FromArgb(alphaA, a), Color.FromArgb(alphaB, b), Color.FromArgb(alphaB, b) };
            cb.Positions = new[] { 0f, p0, p1, 1f };
            lg.InterpolationColors = cb;
            lg.WrapMode = WrapMode.TileFlipX;
            return lg;
        }

        // độ đậm theo mốc: 0 màu gốc, 1 vàng, 2 cam, 3 đỏ
        static int BorderAlpha(int lvl, bool stale) { return stale ? 70 : new[] { 120, 170, 215, 245 }[Math.Max(0, Math.Min(3, lvl))]; }
        static int GlowAlpha(int lvl) { return new[] { 40, 90, 150, 200 }[Math.Max(0, Math.Min(3, lvl))]; }
        static int TintAlpha(int lvl, bool light) { int a = new[] { 8, 14, 22, 30 }[Math.Max(0, Math.Min(3, lvl))]; return light ? a + 6 : a; }

        // màu gốc của giới hạn (xanh lá / xanh dương) — màu của "phiên mới"
        Color BaseColor(bool isWeek, bool light) { return Palette.Level(isWeek, 0, cfg, light, false); }

        // vầng sáng sau icon lúc bùng (vẽ trước vòng để không che ký hiệu)
        void DrawResetGlow(Graphics g, Slot sl, float cx, float cy, float D, bool isWeek, bool light, double now)
        {
            double r = now - sl.ResetT0 - DrainDur;
            if (r < 0 || r >= BurstDur) return;
            double p = r / BurstDur;
            float R = D / 2;
            Color c = BaseColor(isWeek, light);
            using (var b = new SolidBrush(Color.FromArgb((int)(75 * (1 - p)), c)))
                g.FillEllipse(b, cx - R, cy - R, 2 * R, 2 * R);
        }

        // gợn sóng + hạt sáng tỏa ra từ icon
        void DrawResetSparks(Graphics g, Slot sl, float cx, float cy, float D, bool isWeek, bool light, double now)
        {
            double r = now - sl.ResetT0 - DrainDur;
            if (r < 0 || r >= BurstDur || sl.Sparks == null) return;
            double p = r / BurstDur, e = EaseOut(p);
            float s = scale * K, R = D / 2;
            Color c = BaseColor(isWeek, light);

            float rr = R + (float)(7 * s * e);
            using (var pen = new Pen(Color.FromArgb((int)(210 * (1 - p)), c), Math.Max(0.6f, (float)(2.2 * s * (1 - p)))))
                g.DrawEllipse(pen, cx - rr, cy - rr, 2 * rr, 2 * rr);

            int a = (int)(255 * Math.Pow(1 - p, 1.4));
            Color hi = light ? c : Color.FromArgb(255, 255, 255, 255);
            for (int k = 0; k < sl.Sparks.Length; k++)
            {
                var sp = sl.Sparks[k];
                double ang = sp.Ang * Math.PI / 180;
                float d1 = R + (float)((2 + 13 * e) * s * sp.Speed);
                float len = (float)(3.5 * s * (1 - p) + 0.5 * s);
                float d0 = Math.Max(R, d1 - len);
                float ca = (float)Math.Cos(ang), sa = (float)Math.Sin(ang);
                using (var pen = new Pen(Color.FromArgb(a, k % 3 == 0 ? hi : c), sp.Size * s * (float)(1 - 0.5 * p)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, cx + d0 * ca, cy + d0 * sa, cx + d1 * ca, cy + d1 * sa);
                }
            }
        }

        // chấm màu cam đất của Claude ở góc trên-phải vòng 5 giờ, có quầng "thở" khi Claude Code đang chạy
        void DrawActivity(Graphics g, float cx, float cy, float D, bool light, double now)
        {
            if (actLevel <= 0.001) return;
            float s = scale * K;
            double lv = EaseOut(actLevel);
            float R = D / 2 - 1.1f * s;
            float dx = cx + R * 0.7071f, dy = cy - R * 0.7071f;
            Color clay = Color.FromArgb(255, 0xD9, 0x77, 0x57);
            float rd = 3.2f * s * (float)(0.4 + 0.6 * lv);

            if (motionOk)
            {
                double ph = (now % PulsePeriod) / PulsePeriod;
                float hr = rd + (float)(5.5 * s * EaseOut(ph));
                using (var hb = new SolidBrush(Color.FromArgb((int)(140 * (1 - ph) * lv), clay)))
                    g.FillEllipse(hb, dx - hr, dy - hr, 2 * hr, 2 * hr);
            }
            float cr = rd + 1.3f * s; // viền tách chấm khỏi vòng
            using (var cb = new SolidBrush(light ? Color.FromArgb((int)(235 * lv), 246, 246, 246) : Color.FromArgb((int)(235 * lv), 32, 32, 32)))
                g.FillEllipse(cb, dx - cr, dy - cr, 2 * cr, 2 * cr);
            using (var db = new SolidBrush(Color.FromArgb((int)(255 * lv), clay)))
                g.FillEllipse(db, dx - rd, dy - rd, 2 * rd, 2 * rd);
        }

        void DrawItem(Graphics g, float x, float cy, float D, double? pct, bool isWeek, string text, Font font, StringFormat sf, bool light)
        {
            Color c = Palette.Level(isWeek, pct, cfg, light, stale);
            float s = scale * K, stroke = 2.2f * s;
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

            // ký hiệu bên trong: đồng hồ (5 giờ) hoặc lịch (tuần); hệ tọa độ 24x24 như bản thiết kế
            float u = D / 24f, ox = x, oy = cy - D / 2;
            using (var gp = new Pen(c, 1.7f * s))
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

            // số %: trắng (hoặc đen nếu taskbar sáng); từ mốc cam trở lên thì tô theo màu cảnh báo
            Color tc = (!stale && Palette.LevelOf(pct, cfg) >= 2) ? c : Palette.Text(light);
            if (stale) tc = Color.FromArgb(200, tc);
            float tx = x + D + 6 * s;
            var size = g.MeasureString(text, font, 1000, sf);
            using (var tb = new SolidBrush(tc))
                g.DrawString(text, font, tb, tx, cy - size.Height / 2f + 0.5f * s, sf);
        }

        static string PctText(UsageWindow w)
        {
            if (w == null || !w.Percent.HasValue) return "—";
            return Math.Round(w.Percent.Value).ToString(CultureInfo.InvariantCulture) + "%";
        }

        static Font MakeFont(float px)
        {
            foreach (var name in new[] { "Segoe UI Variable Text Semibold", "Segoe UI Semibold" })
            {
                var f = new Font(name, px, FontStyle.Regular, GraphicsUnit.Pixel);
                if (f.Name == name) return f;
                f.Dispose();
            }
            return new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void Push(Bitmap bmp)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(memDc, hBmp);
                var size = new SIZE(bmp.Width, bmp.Height);
                var src = new POINT(0, 0);
                var dst = new POINT(Left, Top);
                var blend = new BLENDFUNCTION();
                blend.BlendOp = 0;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1; // AC_SRC_ALPHA
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2 /* ULW_ALPHA */);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
                if (hBmp != IntPtr.Zero) { SelectObject(memDc, old); DeleteObject(hBmp); }
                DeleteDC(memDc);
            }
        }
    }
}
