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
        // ---------------------------------------------------------- bảng cài đặt (bản 1.18)
        // Mở ngay trong cửa sổ này, tại chỗ bảng thông tin: cùng nền, viền ngả màu theo mốc, cùng độ rộng.
        // Bên trái: danh sách mục; bên phải: công tắc, nút chọn, ô linh vật... Mọi thay đổi có hiệu lực ngay.
        public ISettingsHost Host;
        public bool HiddenInSettings;
        bool settingsMode;
        int tab;
        double fadeT0 = -99;
        Rectangle anchorRect;
        bool hasAnchor;

        public bool InSettings { get { return Visible && settingsMode; } }

        static readonly string[] TabNames = { "Hiển thị", "Linh vật", "Trang trí", "Hiệu ứng", "Mốc màu", "Dữ liệu", "Hệ thống" };
        static readonly string[] TabGlyphs = { "\uE7F4", "\uE76E", "\uE734", "\uE945", "\uE790", "\uE895", "\uE770" };
        static readonly string[] PetShort = { "Mèo", "Husky", "Gấu trúc", "Sư tử", "Cánh cụt" };
        static readonly string[] DecoShort = { "Xuân", "Hạ", "Thu", "Đông", "Tết", "Trung thu", "Giáng sinh", "Năm mới", "Valentine", "Halloween" };
        static readonly int[][] StepPresets = { new[] { 50, 75, 90 }, new[] { 60, 80, 95 }, new[] { 40, 70, 90 }, new[] { 30, 60, 85 } };
        static readonly int[] RefreshPresets = { 5, 10, 15, 30 };
        static readonly string[] SourceKeys = { "auto", "claudecode", "web" };

        // chuyển sang bảng cài đặt (tabIndex < 0: giữ mục đang xem)
        public void OpenSettings(int tabIndex)
        {
            if (tabIndex >= 0) tab = Math.Min(tabIndex, TabNames.Length - 1);
            settingsMode = true;
            hoverId = null;
            BeginFade();
            RenderNow();
        }

        // quay lại bảng thông tin
        public void CloseSettings()
        {
            settingsMode = false;
            hoverId = null;
            BeginFade();
            RenderNow();
        }

        void BeginFade()
        {
            fadeT0 = Now;
            if (!animHooked) { anim.Interval = 33; anim.Tick += delegate { OnAnim(); }; animHooked = true; }
            if (Visible) anim.Start();
        }

        float FadeAlpha()
        {
            if (!motion) return 1f;
            double ft = (Now - fadeT0) / 0.16;
            if (ft < 0 || ft >= 1) return 1f;
            return (float)(0.45 + 0.55 * ft * (2 - ft));
        }

        static Bitmap Faded(Bitmap src, float a)
        {
            var dst = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(dst))
            using (var ia = new System.Drawing.Imaging.ImageAttributes())
            {
                var cm = new System.Drawing.Imaging.ColorMatrix();
                cm.Matrix33 = a;
                ia.SetColorMatrix(cm);
                g.Clear(Color.Transparent);
                g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            return dst;
        }

        // đặt cửa sổ theo thanh/icon: căn giữa ngang, mép dưới (hoặc trên) cố định khi đổi chiều cao
        void Place(Size size)
        {
            if (!hasAnchor) return;
            var scr = Screen.FromRectangle(anchorRect);
            var wa = scr.WorkingArea;
            int gap = (int)(10 * scale);
            int x = anchorRect.Left + (anchorRect.Width - size.Width) / 2;
            x = Math.Max(wa.Left + gap, Math.Min(x, wa.Right - size.Width - gap));
            int y;
            bool bottomHalf = anchorRect.Top > scr.Bounds.Top + scr.Bounds.Height / 2;
            if (bottomHalf) y = Math.Min(anchorRect.Top, wa.Bottom) - size.Height - gap;
            else y = Math.Max(anchorRect.Bottom, wa.Top) + gap;
            homePos = new Point(x, y);
            slideDir = bottomHalf ? 1 : -1;
        }

        // nền bảng: tối/sáng trong suốt, ngả màu theo mốc (trái: 5 giờ, phải: tuần), viền chuyển màu, quầng trang trí
        void DrawPanel(Graphics g, int W, int H, Color c5, Color c7, int l5, int l7, bool light, DecoTheme decoT)
        {
            float s = scale;
            var panel = new RectangleF(0.5f, 0.5f, W - 1.5f, H - 1.5f);
            panelRect = panel;
            using (var path = Layered.RoundRect(panel, 16 * s))
            {
                using (var b = new SolidBrush(light ? Color.FromArgb(232, 248, 249, 251) : Color.FromArgb(226, 22, 23, 30)))
                    g.FillPath(b, path);
                int t5 = new[] { 16, 24, 32, 40 }[l5], t7 = new[] { 10, 16, 22, 30 }[l7];
                using (var b = new LinearGradientBrush(new RectangleF(0, 0, W, H), Color.FromArgb(t5, c5), Color.FromArgb(t7, c7), LinearGradientMode.ForwardDiagonal))
                    g.FillPath(b, path);
                using (var gb = new LinearGradientBrush(new RectangleF(0, 0, W, H), Color.FromArgb(150 + 25 * l5, c5), Color.FromArgb(150 + 25 * l7, c7), LinearGradientMode.ForwardDiagonal))
                using (var pen = new Pen(gb, Math.Max(1f, 1.4f * s)))
                    g.DrawPath(pen, path);
            }

            // trang trí: quầng màu chủ đề ở góc trên-phải và đồ trang trí góc (chừa chỗ nút X)
            if (decoT != null)
            {
                using (var path = Layered.RoundRect(panel, 16 * s))
                using (var gp = new GraphicsPath())
                {
                    g.SetClip(path);
                    gp.AddEllipse(W * 0.35f, -H * 0.55f, W * 1.0f, H * 1.1f);
                    using (var pb = new PathGradientBrush(gp))
                    {
                        pb.CenterColor = Color.FromArgb(light ? 40 : 52, decoT.Tint);
                        pb.SurroundColors = new[] { Color.FromArgb(0, decoT.Tint) };
                        g.FillPath(pb, gp);
                    }
                    g.ResetClip();
                }
                Decor.DrawCorner(g, decoT, W - 46 * s, 1.5f * s, 140 * s);
            }
        }

        // nút X ở góc trên-phải (dùng chung cho hai bảng)
        void DrawClose(Graphics g, float x, float y, bool light, Color muted)
        {
            float s = scale;
            var xr = new RectangleF(x, y, 24 * s, 24 * s);
            if (hoverId == "close")
                using (var path = Layered.RoundRect(xr, 6 * s))
                using (var b = new SolidBrush(light ? Color.FromArgb(22, 0, 0, 0) : Color.FromArgb(30, 255, 255, 255)))
                    g.FillPath(b, path);
            using (var pen = new Pen(muted, 1.6f * s))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                float cx = xr.X + xr.Width / 2, cy = xr.Y + xr.Height / 2, k = 5.5f * s;
                g.DrawLine(pen, cx - k, cy - k, cx + k, cy + k);
                g.DrawLine(pen, cx - k, cy + k, cx + k, cy - k);
            }
            AddHit(xr, "close", HidePopup);
        }

        class Sx
        {
            public Graphics G;
            public bool Light;
            public float S;
            public Color Fg, Muted, Acc;
            public Font FTitle, FItem, FSmall, FTiny, FBtn, FIcon, FIconS;
            public StringFormat Sf;
        }

        // chạy một thao tác cài đặt rồi vẽ lại bảng
        void Do(Action a)
        {
            if (Host == null) return;
            a();
            if (Visible) RenderNow();
        }

        static Color Wash(Sx k, int lightA, int darkA)
        {
            return k.Light ? Color.FromArgb(lightA, 0, 0, 0) : Color.FromArgb(darkA, 255, 255, 255);
        }

        static void FillRound(Graphics g, RectangleF r, float rad, Color c)
        {
            using (var p = Layered.RoundRect(r, rad))
            using (var b = new SolidBrush(c))
                g.FillPath(b, p);
        }

        static void StrokeRound(Graphics g, RectangleF r, float rad, Color c, float w)
        {
            using (var p = Layered.RoundRect(r, rad))
            using (var pen = new Pen(c, w))
                g.DrawPath(pen, p);
        }

        // nền ô đang chọn / đang rê chuột / bình thường
        void ChoiceBg(Sx k, RectangleF r, float rad, bool sel, bool hov)
        {
            if (sel)
            {
                FillRound(k.G, r, rad, Color.FromArgb(k.Light ? 40 : 52, k.Acc));
                StrokeRound(k.G, r, rad, Color.FromArgb(210, k.Acc), Math.Max(1f, 1.4f * k.S));
            }
            else FillRound(k.G, r, rad, Wash(k, hov ? 24 : 10, hov ? 30 : 12));
        }

        // dòng bật/tắt: chữ bên trái, công tắc bên phải, bấm cả dòng
        float SToggle(Sx k, float x, float y, float w, string label, bool on, string id, Action act)
        {
            float s = k.S, h = 38 * s;
            var row = new RectangleF(x - 8 * s, y + 1 * s, w + 16 * s, h - 2 * s);
            if (hoverId == id) FillRound(k.G, row, 8 * s, Wash(k, 12, 16));
            var tsz = k.G.MeasureString(label, k.FItem, 1000, k.Sf);
            using (var b = new SolidBrush(k.Fg)) k.G.DrawString(label, k.FItem, b, x, y + (h - tsz.Height) / 2f, k.Sf);

            float tw = 38 * s, th = 21 * s;
            var tr = new RectangleF(x + w - tw, y + (h - th) / 2f, tw, th);
            if (on) FillRound(k.G, tr, th / 2, k.Acc);
            else
            {
                FillRound(k.G, tr, th / 2, Wash(k, 14, 20));
                StrokeRound(k.G, tr, th / 2, Wash(k, 90, 90), Math.Max(1f, 1.1f * s));
            }
            float d = on ? th - 8 * s : th - 10 * s;
            float ky = tr.Y + (th - d) / 2f;
            var knob = new RectangleF(on ? tr.Right - 4 * s - d : tr.X + 5 * s, ky, d, d);
            using (var b = new SolidBrush(on ? (k.Light ? Color.White : Color.FromArgb(255, 22, 23, 30)) : k.Muted))
                k.G.FillEllipse(b, knob);
            AddHit(row, id, () => Do(act));
            return y + h;
        }

        // nhóm nút chọn một trong vài giá trị
        float SSeg(Sx k, float x, float y, float w, string[] labels, int sel, string id, Action<int> pick)
        {
            float s = k.S, h = 32 * s, gap = 3 * s;
            FillRound(k.G, new RectangleF(x, y, w, h), 9 * s, Wash(k, 12, 16));
            float iw = (w - gap * (labels.Length + 1)) / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                string hid = id + i;
                var r = new RectangleF(x + gap + i * (iw + gap), y + gap, iw, h - 2 * gap);
                if (i == sel)
                {
                    FillRound(k.G, r, 7 * s, Color.FromArgb(k.Light ? 46 : 58, k.Acc));
                    StrokeRound(k.G, r, 7 * s, Color.FromArgb(210, k.Acc), Math.Max(1f, 1.2f * s));
                }
                else if (hoverId == hid) FillRound(k.G, r, 7 * s, Wash(k, 16, 22));
                var tsz = k.G.MeasureString(labels[i], k.FBtn, 1000, k.Sf);
                using (var b = new SolidBrush(i == sel ? k.Fg : k.Muted))
                    k.G.DrawString(labels[i], k.FBtn, b, r.X + (r.Width - tsz.Width) / 2f, r.Y + (r.Height - tsz.Height) / 2f, k.Sf);
                AddHit(r, hid, () => Do(() => pick(idx)));
            }
            return y + h;
        }

        void SBtn(Sx k, RectangleF r, string label, string glyph, string id, Action act, Color? textColor)
        {
            float s = k.S;
            bool hov = hoverId == id;
            FillRound(k.G, r, 9 * s, Wash(k, hov ? 26 : 12, hov ? 34 : 14));
            if (hov) StrokeRound(k.G, r, 9 * s, Color.FromArgb(120, textColor.HasValue ? textColor.Value : k.Acc), Math.Max(1f, s));
            var tsz = k.G.MeasureString(label, k.FBtn, 1000, k.Sf);
            bool ic = glyph != null && k.FIconS != null;
            float gw = ic ? k.G.MeasureString(glyph, k.FIconS, 1000, k.Sf).Width + 6 * s : 0;
            float tx = r.X + (r.Width - tsz.Width - gw) / 2f;
            Color tc = textColor.HasValue ? textColor.Value : k.Fg;
            if (ic)
                using (var b = new SolidBrush(textColor.HasValue ? tc : k.Muted))
                    k.G.DrawString(glyph, k.FIconS, b, tx, r.Y + (r.Height - k.FIconS.Height) / 2f + 1 * s, k.Sf);
            using (var b = new SolidBrush(tc)) k.G.DrawString(label, k.FBtn, b, tx + gw, r.Y + (r.Height - tsz.Height) / 2f, k.Sf);
            AddHit(r, id, act);
        }

        float SLabel(Sx k, float x, float y, string text)
        {
            using (var b = new SolidBrush(k.Muted)) k.G.DrawString(text, k.FSmall, b, x, y, k.Sf);
            return y + 21 * k.S;
        }

        // mẹo/ghi chú: chữ nhỏ màu xám, tự xuống dòng
        float SHint(Sx k, float x, float y, float w, string text)
        {
            var sz = k.G.MeasureString(text, k.FSmall, (int)w);
            using (var b = new SolidBrush(k.Muted)) k.G.DrawString(text, k.FSmall, b, new RectangleF(x, y, w, sz.Height + 2));
            return y + sz.Height;
        }

        Bitmap DrawSettings()
        {
            hits.Clear();
            hasCat = false;
            bool light = Palette.LightTaskbar();
            float s = scale;
            int W = (int)Math.Round(498 * s), H = (int)Math.Round(346 * s);
            float pad = 16 * s;
            bool stale = error != null;

            Color fg = Palette.Text(light);
            Color muted = light ? Color.FromArgb(255, 96, 100, 110) : Color.FromArgb(255, 160, 167, 180);
            UsageWindow five = data != null ? data.FiveHour : null;
            UsageWindow week = data != null ? data.Week : null;
            double? p5 = five == null ? null : five.Percent, p7 = week == null ? null : week.Percent;
            Color c5 = Palette.Level(false, p5, cfg, light, stale), c7 = Palette.Level(true, p7, cfg, light, stale);
            int l5 = stale ? 0 : Palette.LevelOf(p5, cfg), l7 = stale ? 0 : Palette.LevelOf(p7, cfg);
            Color acc = stale ? (light ? Color.FromArgb(255, 47, 111, 224) : Color.FromArgb(255, 91, 155, 255)) : (l5 >= l7 ? c5 : c7);
            Color danger = light ? Color.FromArgb(255, 217, 48, 48) : Color.FromArgb(255, 255, 107, 107);

            var k = new Sx();
            k.Light = light; k.S = s; k.Fg = fg; k.Muted = muted; k.Acc = acc;
            k.FTitle = Layered.UiFont(16 * s, true);
            k.FItem = Layered.UiFont(13.5f * s, false);
            k.FSmall = Layered.UiFont(12 * s, false);
            k.FTiny = Layered.UiFont(11 * s, false);
            k.FBtn = Layered.UiFont(12.5f * s, false);
            k.FIcon = Layered.IconFont(15 * s);
            k.FIconS = Layered.IconFont(13 * s);
            k.Sf = new StringFormat(StringFormat.GenericTypographic);
            k.Sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

            var bmp = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    k.G = g;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.Clear(Color.Transparent);
                    DrawPanel(g, W, H, c5, c7, l5, l7, light, Decor.Current(cfg));

                    // ---- cột trái: quay lại + danh sách mục
                    float sbX = 8 * s, sbW = 146 * s;
                    var back = new RectangleF(sbX, pad - 6 * s, sbW, 34 * s);
                    if (hoverId == "back") FillRound(g, back, 8 * s, Wash(k, 14, 18));
                    float bx = back.X + 10 * s;
                    if (k.FIcon != null)
                    {
                        using (var b = new SolidBrush(muted)) g.DrawString("\uE72B", k.FIconS, b, bx, back.Y + (back.Height - k.FIconS.Height) / 2f + 1 * s, k.Sf);
                        bx += 22 * s;
                    }
                    else
                    {
                        using (var b = new SolidBrush(muted)) g.DrawString("‹", k.FTitle, b, bx, back.Y + 6 * s, k.Sf);
                        bx += 16 * s;
                    }
                    var tsz0 = g.MeasureString(L.T("Cài đặt"), k.FTitle, 1000, k.Sf);
                    using (var b = new SolidBrush(fg)) g.DrawString(L.T("Cài đặt"), k.FTitle, b, bx, back.Y + (back.Height - tsz0.Height) / 2f, k.Sf);
                    AddHit(back, "back", CloseSettings);

                    float iy = pad + 38 * s;
                    for (int i = 0; i < TabNames.Length; i++)
                    {
                        int idx = i;
                        string hid = "tab" + i;
                        var r = new RectangleF(sbX, iy, sbW, 34 * s);
                        bool sel = i == tab;
                        if (sel)
                        {
                            FillRound(g, r, 8 * s, Color.FromArgb(light ? 34 : 44, acc));
                            FillRound(g, new RectangleF(r.X + 2 * s, r.Y + 9 * s, 3 * s, r.Height - 18 * s), 1.5f * s, acc);
                        }
                        else if (hoverId == hid) FillRound(g, r, 8 * s, Wash(k, 14, 18));
                        float tx = r.X + 14 * s;
                        if (k.FIcon != null)
                        {
                            using (var b = new SolidBrush(sel ? acc : muted))
                                g.DrawString(TabGlyphs[i], k.FIcon, b, tx, r.Y + (r.Height - k.FIcon.Height) / 2f + 1 * s, k.Sf);
                            tx += 26 * s;
                        }
                        var tsz = g.MeasureString(L.T(TabNames[i]), k.FItem, 1000, k.Sf);
                        using (var b = new SolidBrush(sel ? fg : muted))
                            g.DrawString(L.T(TabNames[i]), k.FItem, b, tx, r.Y + (r.Height - tsz.Height) / 2f, k.Sf);
                        AddHit(r, hid, () => { tab = idx; hoverId = null; RenderNow(); });
                        iy += 36 * s;
                    }
                    using (var b = new SolidBrush(Color.FromArgb(160, muted)))
                        g.DrawString(L.F("Phiên bản {0}  ·  Esc để quay lại", Assembly.GetExecutingAssembly().GetName().Version.ToString(2)), k.FTiny, b, sbX + 10 * s, H - pad - 12 * s, k.Sf);
                    using (var pen = new Pen(Wash(k, 26, 30), 1))
                        g.DrawLine(pen, sbX + sbW + 9 * s, pad, sbX + sbW + 9 * s, H - pad - 22 * s);

                    // ---- cột phải: tiêu đề mục + nút đóng
                    float cx = sbX + sbW + 24 * s, cw = W - cx - pad;
                    float y = pad;
                    using (var b = new SolidBrush(fg)) g.DrawString(L.T(TabNames[tab]), k.FTitle, b, cx, y, k.Sf);
                    DrawClose(g, W - pad - 22 * s, y - 2 * s, light, muted);
                    y += 40 * s;

                    switch (tab)
                    {
                        case 0: DrawTabDisplay(k, cx, y, cw); break;
                        case 1: DrawTabMascot(k, cx, y, cw); break;
                        case 2: DrawTabDecor(k, cx, y, cw); break;
                        case 3: DrawTabEffects(k, cx, y, cw); break;
                        case 4: DrawTabSteps(k, cx, y, cw, p5, p7); break;
                        case 5: DrawTabData(k, cx, y, cw); break;
                        default: DrawTabSystem(k, cx, y, cw, danger); break;
                    }
                }
            }
            finally
            {
                foreach (var f in new[] { k.FTitle, k.FItem, k.FSmall, k.FTiny, k.FBtn, k.FIcon, k.FIconS })
                    if (f != null) f.Dispose();
                k.Sf.Dispose();
            }
            return bmp;
        }
    }
}
