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
    // ------------------------------------------------------------------ linh vật: mèo chibi (bản 1.8)
    // Vẽ hoàn toàn bằng GDI+ trong hệ tọa độ 100 x 90 đơn vị, nên nét ở mọi cỡ thanh và mọi DPI.
    public class MascotPose
    {
        public int Face;          // 0 vui, 1 hơi lo, 2 lo lắng, 3 kiệt sức, 4 thương (tim), 5 ngủ
        public bool Blink;        // đang chớp mắt
        public float PawL, PawR;  // độ nhấc chân (đơn vị), dùng khi gõ phím
        public float Tail;        // góc đuôi (độ), 0 = nghỉ
        public float Bob;         // nhấp nhô đầu (đơn vị), dùng khi ngủ thở
        public float Heart = -1;  // 0..1: tim bay lên; <0 = không có
        public float Zzz = -1;    // 0..1: chữ z bay lên; <0 = không có
        public bool Busy;         // Claude Code đang chạy: vệt gõ phím quanh chân
    }

    static class Mascot
    {
        public const float UnitW = 100f, UnitH = 90f;

        static readonly Color White = Color.FromArgb(255, 0xFA, 0xFA, 0xFC);
        static readonly Color Fur = Color.FromArgb(255, 0xA3, 0xA8, 0xB2);
        static readonly Color Stripe = Color.FromArgb(255, 0x7E, 0x84, 0x90);
        static readonly Color Line = Color.FromArgb(255, 0x47, 0x4C, 0x56);
        static readonly Color EarPink = Color.FromArgb(255, 0xF5, 0xAE, 0xBC);
        static readonly Color Blush = Color.FromArgb(150, 0xFF, 0x8F, 0xA6);
        static readonly Color Eye = Color.FromArgb(255, 0x2A, 0x2B, 0x33);
        static readonly Color Nose = Color.FromArgb(255, 0xF0, 0x86, 0x9C);
        static readonly Color Drop = Color.FromArgb(235, 0x8E, 0xC9, 0xFF);
        static readonly Color HeartRed = Color.FromArgb(255, 0xFF, 0x5C, 0x7A);

        // vẽ mèo với góc trên-trái tại (x, y), k = số pixel cho mỗi đơn vị
        public static void Draw(Graphics g, float x, float y, float k, MascotPose p, bool light)
        {
            var st = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(k, k);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float lw = 2.1f;                    // độ dày nét viền (đơn vị)
            float hb = p.Bob;                   // đầu nhấp nhô

            using (var line = new Pen(Line, lw))
            using (var white = new SolidBrush(White))
            using (var fur = new SolidBrush(Fur))
            {
                line.LineJoin = LineJoin.Round;
                line.StartCap = LineCap.Round;
                line.EndCap = LineCap.Round;

                // đuôi: xoay quanh gốc phía sau thân
                var tst = g.Save();
                g.TranslateTransform(26, 74);
                g.RotateTransform(-p.Tail);
                using (var tail = new GraphicsPath())
                {
                    tail.AddBezier(0, 0, -14, -2, -22, -12, -18, -26);
                    using (var outer = new Pen(Line, 9.5f + lw)) { outer.StartCap = LineCap.Round; outer.EndCap = LineCap.Round; g.DrawPath(outer, tail); }
                    using (var inner = new Pen(Fur, 9.5f)) { inner.StartCap = LineCap.Round; inner.EndCap = LineCap.Round; g.DrawPath(inner, tail); }
                }
                using (var sp = new Pen(Stripe, 2.4f)) { sp.StartCap = LineCap.Round; sp.EndCap = LineCap.Round;
                    g.DrawLine(sp, -11.5f, -2.5f, -12.5f, -7.5f);
                    g.DrawLine(sp, -17.5f, -9f, -20.5f, -12.5f); }
                g.Restore(tst);

                // thân nằm (ổ bánh mì)
                var body = new RectangleF(16, 58, 70, 32);
                g.FillEllipse(white, body);
                using (var bp = new GraphicsPath())
                {
                    bp.AddEllipse(body);
                    var cst = g.Save();
                    g.SetClip(bp, CombineMode.Intersect);
                    g.FillEllipse(fur, 12, 52, 34, 22);   // mảng xám trên lưng
                    g.Restore(cst);
                }
                g.DrawEllipse(line, body);

                // tai (sau đầu)
                DrawEar(g, line, fur, false, hb);
                DrawEar(g, line, fur, true, hb);

                // đầu to kiểu chibi
                var head = new RectangleF(18, 17 + hb, 68, 52);
                using (var hp = new GraphicsPath())
                {
                    hp.AddEllipse(head);
                    g.FillPath(white, hp);
                    var cst = g.Save();
                    g.SetClip(hp, CombineMode.Intersect);
                    g.FillEllipse(fur, 8, -10 + hb, 88, 46);   // "mũ" lông xám trên đỉnh đầu
                    g.FillEllipse(white, 41, 30 + hb, 22, 22); // vệt trắng giữa trán
                    using (var sp = new Pen(Stripe, 2.6f)) { sp.StartCap = LineCap.Round; sp.EndCap = LineCap.Round;
                        g.DrawLine(sp, 45, 19 + hb, 46.5f, 26 + hb);
                        g.DrawLine(sp, 52, 18 + hb, 52, 25 + hb);
                        g.DrawLine(sp, 59, 19 + hb, 57.5f, 26 + hb);
                        g.DrawLine(sp, 22, 33 + hb, 28, 34 + hb);
                        g.DrawLine(sp, 82, 33 + hb, 76, 34 + hb); }
                    g.Restore(cst);
                    g.DrawPath(line, hp);
                }

                DrawFace(g, p, hb);

                // hai chân trước thò ra
                DrawPaw(g, line, white, 38, 80 - p.PawL);
                DrawPaw(g, line, white, 64, 80 - p.PawR);
                if (p.Busy && (p.PawL > 0.5f || p.PawR > 0.5f))
                    using (var mp = new Pen(Color.FromArgb(200, light ? Line : White), 1.6f)) { mp.StartCap = LineCap.Round; mp.EndCap = LineCap.Round;
                        float px = p.PawL > p.PawR ? 38 : 64;
                        g.DrawLine(mp, px - 10, 83, px - 13, 81);
                        g.DrawLine(mp, px + 10, 83, px + 13, 81); }

                if (p.Heart >= 0) DrawHeart(g, p.Heart);
                if (p.Zzz >= 0) DrawZzz(g, p.Zzz, light);
            }
            g.Restore(st);
        }

        static void DrawEar(Graphics g, Pen line, Brush fur, bool right, float hb)
        {
            float m = right ? -1 : 1, c = 52;
            Func<float, float> X = v => c + m * (v - c);
            var outer = new PointF[] { new PointF(X(23), 30 + hb), new PointF(X(24), 4 + hb), new PointF(X(46), 20 + hb) };
            var inner = new PointF[] { new PointF(X(27.5f), 25 + hb), new PointF(X(28), 10.5f + hb), new PointF(X(40), 19.5f + hb) };
            using (var gp = new GraphicsPath()) { gp.AddPolygon(outer); g.FillPath(fur, gp); g.DrawPath(line, gp); }
            using (var pb = new SolidBrush(EarPink)) g.FillPolygon(pb, inner);
        }

        static void DrawPaw(Graphics g, Pen line, Brush white, float cx, float cy)
        {
            var r = new RectangleF(cx - 8, cy - 5.5f, 16, 11);
            g.FillEllipse(white, r);
            g.DrawEllipse(line, r);
            using (var tp = new Pen(Line, 1.5f)) { tp.StartCap = LineCap.Round; tp.EndCap = LineCap.Round;
                g.DrawLine(tp, cx - 2.6f, cy + 5, cx - 2.6f, cy + 2.2f);
                g.DrawLine(tp, cx + 2.6f, cy + 5, cx + 2.6f, cy + 2.2f); }
        }

        static void DrawFace(Graphics g, MascotPose p, float hb)
        {
            float ly = 45 + hb, lx = 39, rx = 65;
            int f = p.Face;

            // má hồng (đậm hơn khi được thương)
            using (var bb = new SolidBrush(f == 4 ? Color.FromArgb(200, Blush) : Blush))
            {
                g.FillEllipse(bb, 26, 50 + hb, 11, 6.5f);
                g.FillEllipse(bb, 67, 50 + hb, 11, 6.5f);
            }

            using (var ep = new Pen(Eye, 2.5f))
            using (var eb = new SolidBrush(Eye))
            {
                ep.StartCap = LineCap.Round; ep.EndCap = LineCap.Round; ep.LineJoin = LineJoin.Round;
                bool closed = p.Blink && f != 3 && f != 4 && f != 5;
                if (f == 4)
                {
                    HappyEye(g, ep, lx, ly); HappyEye(g, ep, rx, ly);           // ^ ^
                }
                else if (f == 5 || closed)
                {
                    SleepEye(g, ep, lx, ly); SleepEye(g, ep, rx, ly);           // ‿ ‿
                }
                else if (f == 3)
                {
                    g.DrawLines(ep, new[] { new PointF(lx - 3.5f, ly - 3.5f), new PointF(lx + 3, ly), new PointF(lx - 3.5f, ly + 3.5f) }); // >
                    g.DrawLines(ep, new[] { new PointF(rx + 3.5f, ly - 3.5f), new PointF(rx - 3, ly), new PointF(rx + 3.5f, ly + 3.5f) }); // <
                }
                else
                {
                    float w = f == 2 ? 6.4f : 7f, h = f == 2 ? 7.6f : 8.4f;
                    float look = f == 1 ? 1.2f : 0;                              // hơi lo: liếc sang bên
                    RoundEye(g, eb, lx + look, ly, w, h);
                    RoundEye(g, eb, rx + look, ly, w, h);
                }

                // lông mày khi lo lắng / hơi lo
                if (f == 2 || f == 1)
                {
                    float lift = f == 2 ? 2.2f : 1f;
                    using (var bp = new Pen(Eye, 1.8f)) { bp.StartCap = LineCap.Round; bp.EndCap = LineCap.Round;
                        g.DrawLine(bp, lx - 4.5f, ly - 7, lx + 3, ly - 7 - lift);
                        g.DrawLine(bp, rx + 4.5f, ly - 7, rx - 3, ly - 7 - lift); }
                }

                // mũi
                using (var nb = new SolidBrush(Nose))
                    g.FillPolygon(nb, new[] { new PointF(50.2f, 49.6f + hb), new PointF(53.8f, 49.6f + hb), new PointF(52, 51.6f + hb) });

                // miệng
                float my = 53 + hb;
                using (var mp = new Pen(Eye, 1.7f))
                {
                    mp.StartCap = LineCap.Round; mp.EndCap = LineCap.Round; mp.LineJoin = LineJoin.Round;
                    if (f == 0 || f == 4)
                    {
                        g.DrawArc(mp, 48, my - 2.4f, 4, 4, 10, 160);                // ω
                        g.DrawArc(mp, 52, my - 2.4f, 4, 4, 10, 160);
                    }
                    else if (f == 1) g.DrawLine(mp, 49.5f, my + 0.6f, 54.5f, my + 0.6f);
                    else if (f == 2) g.DrawLines(mp, new[] { new PointF(48.5f, my + 1.2f), new PointF(50.3f, my), new PointF(52, my + 1.2f), new PointF(53.7f, my), new PointF(55.5f, my + 1.2f) });
                    else if (f == 3)
                    {
                        g.FillEllipse(eb, 49.4f, my - 0.6f, 5.2f, 4.6f);           // há miệng mệt
                        using (var tb = new SolidBrush(Nose)) g.FillEllipse(tb, 50.6f, my + 1.8f, 2.8f, 1.8f);
                    }
                    else if (f == 5) g.DrawArc(mp, 50, my - 1.6f, 4, 3.2f, 20, 140);
                }
            }

            // mồ hôi / nước mắt
            if (f == 2 || f == 3) DrawDrop(g, 80, 30 + hb, f == 3 ? 1.15f : 1f);
            if (f == 3)
            {
                DrawDrop(g, lx - 1, ly + 7, 0.65f);
                DrawDrop(g, rx + 1, ly + 7, 0.65f);
            }
        }

        static void RoundEye(Graphics g, Brush eb, float cx, float cy, float w, float h)
        {
            g.FillEllipse(eb, cx - w / 2, cy - h / 2, w, h);
            using (var sb = new SolidBrush(Color.White))
            {
                g.FillEllipse(sb, cx - w / 2 + 1.1f, cy - h / 2 + 1.1f, 2.9f, 2.9f);
                g.FillEllipse(sb, cx + 0.6f, cy + 1.2f, 1.3f, 1.3f);
            }
        }

        static void HappyEye(Graphics g, Pen ep, float cx, float cy)
        {
            g.DrawBezier(ep, cx - 4, cy + 1.8f, cx - 2, cy - 3, cx + 2, cy - 3, cx + 4, cy + 1.8f);
        }

        static void SleepEye(Graphics g, Pen ep, float cx, float cy)
        {
            g.DrawBezier(ep, cx - 4, cy - 0.5f, cx - 2, cy + 2.8f, cx + 2, cy + 2.8f, cx + 4, cy - 0.5f);
        }

        static void DrawDrop(Graphics g, float cx, float cy, float sc)
        {
            using (var gp = new GraphicsPath())
            {
                gp.AddBezier(cx, cy - 5 * sc, cx + 1.5f * sc, cy - 2 * sc, cx + 3.2f * sc, cy, cx + 3.2f * sc, cy + 1.6f * sc);
                gp.AddArc(cx - 3.2f * sc, cy - 1.6f * sc, 6.4f * sc, 6.4f * sc, 0, 180);
                gp.AddBezier(cx - 3.2f * sc, cy + 1.6f * sc, cx - 3.2f * sc, cy, cx - 1.5f * sc, cy - 2 * sc, cx, cy - 5 * sc);
                using (var b = new SolidBrush(Drop)) g.FillPath(b, gp);
            }
        }

        // tim bay lên từ đỉnh đầu bên phải, to dần rồi mờ đi
        static void DrawHeart(Graphics g, float t)
        {
            float e = 1 - (1 - t) * (1 - t);
            float cx = 84 + 4 * e, cy = 22 - 16 * e;
            float sc = 0.6f + 0.55f * (float)Math.Min(1, t * 3);
            int a = (int)(255 * Math.Min(1, (1 - t) * 2.5));
            using (var gp = new GraphicsPath())
            {
                float r = 4.2f * sc;
                gp.AddArc(cx - 2 * r, cy - r, 2 * r, 2 * r, 150, 210);
                gp.AddArc(cx, cy - r, 2 * r, 2 * r, 180, 210);
                gp.AddLine(cx + 2 * r * 0.93f, cy + r * 0.5f, cx, cy + 2.4f * r);
                gp.CloseFigure();
                using (var b = new SolidBrush(Color.FromArgb(a, HeartRed))) g.FillPath(b, gp);
                using (var w = new Pen(Color.FromArgb(a, White), 1.4f)) g.DrawPath(w, gp);
            }
        }

        // "z Z" bay lên lệch phải, nối tiếp nhau
        static void DrawZzz(Graphics g, float t, bool light)
        {
            for (int i = 0; i < 2; i++)
            {
                float u = (t + i * 0.5f) % 1f;
                float sz = 5 + 3.5f * u + i * 1.5f;
                float cx = 87 + 7 * u, cy = 31 - 18 * u;
                int a = (int)(255 * Math.Min(1, Math.Min(u * 4, (1 - u) * 2.5)));
                float h = sz / 2;
                var pts = new[] { new PointF(cx - h, cy - h), new PointF(cx + h, cy - h), new PointF(cx - h, cy + h), new PointF(cx + h, cy + h) };
                // viền tối + nét sáng: đọc được cả trên taskbar lẫn trên cửa sổ sáng phía trên
                using (var edge = new Pen(Color.FromArgb(a * 3 / 4, Line), 4f))
                using (var pen = new Pen(Color.FromArgb(a, White), 1.9f))
                {
                    edge.StartCap = edge.EndCap = LineCap.Round; edge.LineJoin = LineJoin.Round;
                    pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    g.DrawLines(edge, pts);
                    g.DrawLines(pen, pts);
                }
            }
        }
    }
}
