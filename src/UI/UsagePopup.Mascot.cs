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
        // ---------------------------------------------------------- mèo động trong bảng
        public Func<bool> CatBusy, CatSleeping;   // trạng thái mèo ngoài thanh (TrayApp gán)
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();
        readonly Random rnd = new Random();
        bool animHooked, motion = true, hasCat, catLight, catStale;
        Bitmap baseBmp;                           // phần tĩnh của bảng, vẽ lại khi dữ liệu / hover đổi
        RectangleF catBox;
        Color catColor;
        double? catP5;
        int reactKind = -1, nextReact, lastPose = -1;
        double reactUntil = -99, reactDur = 1, poseT0 = -99, nextIdle;
        RectangleF panelRect;                     // khung bảng, để giới hạn hạt rơi
        static readonly double[] ReactDurs = { 3.2, 2.5, 1.5, 2.0 };   // thả tim, gõ phím, nháy mắt, vẫy đuôi

        double Now { get { return clock.Elapsed.TotalSeconds; } }

        void StartAnim()
        {
            if (!animHooked) { anim.Interval = 33; anim.Tick += delegate { OnAnim(); }; animHooked = true; }
            reactUntil = -99; lastPose = -1;
            nextIdle = Now + 3 + rnd.NextDouble() * 3;
            motion = PillWindow.MotionAllowed();
            if (hasCat || Decor.Current(cfg) != null) anim.Start();
        }

        void OnAnim()
        {
            if (!Visible) { anim.Stop(); return; }
            double t = Now;
            // lúc rảnh: thỉnh thoảng tự làm ngẫu nhiên 1 trong 4 hành động
            if (t >= nextIdle)
            {
                nextIdle = t + 5 + rnd.NextDouble() * 5;
                bool busy = CatBusy != null && CatBusy(), sleepy = catStale || (CatSleeping != null && CatSleeping());
                if (t >= reactUntil && !busy && !sleepy && motion) React(rnd.Next(4));
            }
            PushFrame();
            if (!hasCat && Decor.Current(cfg) == null && t - fadeT0 > 0.25) anim.Stop();   // bảng cài đặt không cần chạy khung hình
        }

        void React(int kind)
        {
            reactKind = kind;
            reactDur = ReactDurs[kind];
            reactUntil = Now + reactDur;
        }

        // bấm vào mèo: lần lượt thả tim → gõ phím → nháy mắt → vẫy đuôi
        void PetCat()
        {
            React(nextReact);
            nextReact = (nextReact + 1) % 4;
            nextIdle = Now + 6 + rnd.NextDouble() * 4;
            if (!anim.Enabled) PushFrame();
        }

        // ghép mèo (khung hình hiện tại) lên phần tĩnh rồi đẩy ra màn hình
        void PushFrame()
        {
            if (baseBmp == null || !IsHandleCreated) return;
            using (var frame = new Bitmap(baseBmp))
            {
                var decoT = Decor.Current(cfg);
                if (hasCat || decoT != null)
                    using (var g = Graphics.FromImage(frame))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        if (hasCat) DrawCat(g, Now);
                        if (decoT != null)
                            using (var clip = Layered.RoundRect(panelRect, 16 * scale))
                            {
                                g.SetClip(clip);
                                Decor.DrawParticles(g, decoT, panelRect, Now, 14, 18 * scale, motion, 215);
                                g.ResetClip();
                            }
                    }
                float fa = FadeAlpha();
                if (fa < 0.999f)
                    using (var f2 = Faded(frame, fa)) Layered.Push(Handle, Location, f2);
                else Layered.Push(Handle, Location, frame);
            }
        }

        void DrawCat(Graphics g, double t)
        {
            float s = scale;
            var box = catBox;
            Color lc = catColor;
            int lvl = Palette.LevelOf(catP5, cfg);
            int pose = lvl;
            float h = Math.Min(box.Height - 24 * s, box.Width / MascotSprites.Aspect * 1.18f);
            float dx = 0, dy = 0, sx = 1, sy = 1, rot = 0;
            bool busy = CatBusy != null && CatBusy(), sleepy = catStale || (CatSleeping != null && CatSleeping());

            if (t < reactUntil)
            {
                double p = 1 - (reactUntil - t) / reactDur;
                switch (reactKind)
                {
                    case 0: pose = MascotSprites.Love; sx = sy = (float)(1 + 0.05 * Math.Sin((t - (reactUntil - reactDur)) * 2 * Math.PI * 1.6)); break;
                    case 1: pose = MascotSprites.Typing; dy = -(float)Math.Abs(Math.Sin(t * 2 * Math.PI * 3.2)) * h * 0.025f; break;
                    case 2: pose = MascotSprites.Wink; rot = (float)(-5 * Math.Sin(Math.PI * p)); break;
                    default: pose = MascotSprites.Wag; rot = (float)(6 * Math.Sin(p * 6 * Math.PI) * Math.Sin(Math.PI * p)); break;
                }
            }
            else if (sleepy)
            {
                pose = MascotSprites.Sleep;
                sy = (float)(1 + 0.03 * Math.Sin(t * 2 * Math.PI / 2.4));
            }
            else if (busy && lvl < 3)
            {
                pose = MascotSprites.Typing;
                dy = -(float)Math.Abs(Math.Sin(t * 2 * Math.PI * 3.2)) * h * 0.025f;
            }
            else
            {
                sy = (float)(1 + 0.015 * Math.Sin(t * 2 * Math.PI / 2.8));      // thở nhẹ
                double c = t % 3.2;
                if (lvl == 2 && c < 0.5) dx = (float)(Math.Sin(c * 70) * h * 0.015 * (1 - c / 0.5));   // run
                if (lvl == 3) sy *= (float)(1 - 0.03 * Math.Max(0, Math.Sin(t * 2 * Math.PI / 3.2))); // thở dài
            }
            if (!motion) { dx = dy = rot = 0; sx = sy = 1; }

            // đổi tư thế: "bật" nhẹ
            if (pose != lastPose) { if (lastPose >= 0 && motion) poseT0 = t; lastPose = pose; }
            double pp = (t - poseT0) / 0.22;
            if (pp >= 0 && pp < 1) { float k = (float)(0.86 + 0.14 * (1 - Math.Pow(1 - pp, 3))); sx *= k; sy *= k; }

            var bmp = MascotSprites.Get(pose, (int)Math.Round(h));
            if (bmp == null) return;
            float cx = box.X + box.Width / 2, bottom = box.Bottom - 16 * s;

            // quầng sáng sau mèo + bóng dưới chân
            using (var gp = new GraphicsPath())
            {
                var gr = new RectangleF(cx - box.Width * 0.48f, bottom - h * 0.92f, box.Width * 0.96f, h * 0.9f);
                gp.AddEllipse(gr);
                using (var pb = new PathGradientBrush(gp))
                {
                    pb.CenterColor = Color.FromArgb(catLight ? 60 : 70, lc);
                    pb.SurroundColors = new[] { Color.FromArgb(0, lc) };
                    g.FillPath(pb, gp);
                }
            }
            float shw = bmp.Width * 0.72f * (1 - Math.Max(0, -dy) / (h * 0.2f));
            using (var b = new SolidBrush(Color.FromArgb(catLight ? 30 : 70, 0, 0, 0)))
                g.FillEllipse(b, cx - shw / 2, bottom - 5 * s, shw, 10 * s);

            var st = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.TranslateTransform(cx + dx, bottom + dy);
            if (rot != 0) g.RotateTransform(rot);
            if (sx != 1 || sy != 1) g.ScaleTransform(sx, sy);
            g.DrawImage(bmp, -bmp.Width / 2f, -bmp.Height * MascotSprites.AnchorY, bmp.Width, bmp.Height);
            Decor.DrawOnMascot(g, Decor.Current(cfg), pose, -bmp.Width / 2f, -bmp.Height * MascotSprites.AnchorY, bmp.Width, bmp.Height);
            g.Restore(st);

            // lấp lánh quanh mèo, nhấp nháy
            Func<int, float> tw = i => motion ? (float)(0.65 + 0.35 * Math.Abs(Math.Sin(t * 1.7 + i * 1.3))) : 1f;
            DrawSparkle(g, box.X + 14 * s, bottom - h * 0.78f, 6 * s * tw(0), Color.FromArgb(220, lc));
            DrawSparkle(g, box.Right - 10 * s, bottom - h * 0.52f, 5 * s * tw(1), Color.FromArgb(230, 255, 214, 102));
            DrawSparkle(g, box.Right - 22 * s, bottom - h * 0.95f, 4 * s * tw(2), Color.FromArgb(200, lc));
            DrawSparkle(g, box.X + 8 * s, bottom - h * 0.30f, 3.5f * s * tw(3), Color.FromArgb(180, 255, 255, 255));
        }

        static void DrawSparkle(Graphics g, float cx, float cy, float r, Color c)
        {
            float k = r * 0.28f;
            using (var gp = new GraphicsPath())
            {
                gp.AddBezier(cx, cy - r, cx + k * 0.4f, cy - k, cx + k, cy - k * 0.4f, cx + r, cy);
                gp.AddBezier(cx + r, cy, cx + k, cy + k * 0.4f, cx + k * 0.4f, cy + k, cx, cy + r);
                gp.AddBezier(cx, cy + r, cx - k * 0.4f, cy + k, cx - k, cy + k * 0.4f, cx - r, cy);
                gp.AddBezier(cx - r, cy, cx - k, cy - k * 0.4f, cx - k * 0.4f, cy - k, cx, cy - r);
                gp.CloseFigure();
                using (var b = new SolidBrush(c)) g.FillPath(b, gp);
            }
        }
    }
}
