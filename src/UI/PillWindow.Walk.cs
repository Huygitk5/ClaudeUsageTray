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
    // ------------------------------------------------------------------ linh vật đi dạo (bản 1.21)
    // Cửa sổ trong suốt riêng cho linh vật khi rời thanh. Chuột bấm xuyên qua, không che thao tác nào.
    class WalkerWindow : Form
    {
        public WalkerWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Text = "Claude Usage";
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // LAYERED | TOOLWINDOW | NOACTIVATE | TOPMOST | TRANSPARENT (bấm xuyên qua)
                cp.ExStyle |= 0x80000 | 0x80 | 0x8000000 | 0x8 | 0x20;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }
    }

    // Lúc rảnh: nhảy khỏi thanh lên mép trên taskbar, đi một đoạn, dừng nghịch, quay về rồi chợp mắt.
    partial class PillWindow
    {
        enum WalkPhase { None, HopOut, Go, Pause, Back, HopIn }

        const double HopDur = 0.45, PauseDur = 2.4, NapSeconds = 25, RunFactor = 2.6;
        const double WalkEveryMin = 4 * 60, WalkEveryMax = 8 * 60;   // giây giữa hai lần đi dạo

        readonly System.Windows.Forms.Timer walkTimer = new System.Windows.Forms.Timer();
        WalkerWindow walker;
        WalkPhase walk = WalkPhase.None, afterPause;
        double walkT0, walkLast, walkX, walkStep, walkGoal, walkMid, nextWalk = WalkEveryMin, napUntil = -99;
        int walkOut, walkFace, walkPose;     // hướng rời thanh, hướng đang quay mặt (-1 trái, 1 phải)
        bool walkRecall, walkForced, walkMidDone, idleWalked, walkHooked;
        PointF catFeet;                      // giữa chân linh vật, tính trong cửa sổ thanh

        public bool Away { get { return walk != WalkPhase.None; } }

        double WalkSpeed { get { return (MascotSprites.Current == "penguin" ? 28 : 48) * scale * K; } }   // pixel/giây

        bool Loving(double t) { return t >= loveStart && t < loveUntil; }

        bool CanWalk(double t)
        {
            return MascotOn && motionOk && Visible && !Away && !dragging && !mouseDown && !Petting(t) && !Loving(t) && MascotSprites.WalkAvailable;
        }

        // gọi mỗi giây từ UpdateMascot(); true: vừa bắt đầu đi
        bool WalkSchedule(double t)
        {
            double idle = IdleMinutes();
            if (idle < 1) idleWalked = false;
            if (!cfg.MascotWalk || actOn || stale || t < demoSleepUntil || t < napUntil) return false;
            // sắp ngủ vì bạn rời máy: đi một vòng trước rồi mới ngủ
            if (idle >= IdleSleepMinutes)
            {
                if (idleWalked || sleeping || !CanWalk(t)) return false;
                idleWalked = true;
                return StartWalk(false);
            }
            if (t < nextWalk || !CanWalk(t)) return false;
            return StartWalk(false);
        }

        public void DemoWalk()
        {
            double t = Now;
            demoSleepUntil = demoBusyUntil = napUntil = -99;
            loveUntil = petBusyUntil = petWinkUntil = petWagUntil = -99;
            if (CanWalk(t)) StartWalk(true);
        }

        bool StartWalk(bool forced)
        {
            double t = Now;
            nextWalk = t + WalkEveryMin + rnd.NextDouble() * (WalkEveryMax - WalkEveryMin);
            Rectangle tb; IntPtr hTb;
            // chỉ đi khi taskbar nằm ngang ở cạnh dưới màn hình
            if (!GetTaskbar(out tb, out hTb) || tb.Width <= tb.Height || tb.Top < Screen.PrimaryScreen.Bounds.Top + Screen.PrimaryScreen.Bounds.Height / 2) return false;

            double home = Left + catFeet.X, edge = 40 * scale, min = 120 * scale;
            double roomL = home - tb.Left - edge, roomR = tb.Right - edge - home;
            if (Math.Max(roomL, roomR) < min) return false;
            walkOut = roomL >= min ? -1 : 1;
            double dist = Math.Min(walkOut < 0 ? roomL : roomR, Math.Max(min, WalkSpeed * (6 + rnd.NextDouble() * 12)));
            walkGoal = home + walkOut * dist;
            walkMid = home + walkOut * dist * (0.35 + rnd.NextDouble() * 0.3);
            walkMidDone = rnd.Next(2) == 0;     // một nửa số lần có dừng giữa đường

            walkFace = walkOut;
            walkX = home;
            walkStep = 0;
            walkRecall = false;
            walkForced = forced;
            sleeping = false;
            if (walker == null) { walker = new WalkerWindow(); walker.CreateControl(); }
            if (!walkHooked) { walkTimer.Interval = 15; walkTimer.Tick += delegate { WalkTick(); }; walkHooked = true; }
            SetPhase(WalkPhase.HopOut);
            walkLast = walkT0;
            WalkTick();                          // vẽ sẵn khung đầu trước khi hiện
            walker.Show();
            RaiseWalker();
            RenderFrame();                       // thanh: bỏ linh vật ra, để lại dấu chân
            walkTimer.Start();
            return true;
        }

        void SetPhase(WalkPhase p) { walk = p; walkT0 = Now; }

        void RaiseWalker()
        {
            if (Away && walker != null && walker.Visible)
                SetWindowPos(walker.Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        // gọi về: bấm vào chỗ trống trên thanh, Claude Code bắt đầu chạy, giới hạn vừa đặt lại…
        void RecallWalk()
        {
            walkRecall = true;
            if (walk == WalkPhase.Go || walk == WalkPhase.Pause) SetPhase(WalkPhase.Back);
        }

        // dừng ngay, linh vật có mặt trên thanh (thanh bị ẩn, tắt linh vật, tắt chuyển động…)
        void AbortWalk()
        {
            if (!Away) return;
            walkTimer.Stop();
            walk = WalkPhase.None;
            if (walker != null) walker.Hide();
            if (Visible) RenderFrame();
        }

        void EndWalk()
        {
            double t = Now;
            walkTimer.Stop();
            walk = WalkPhase.None;
            if (!walkRecall) { napUntil = t + NapSeconds; sleeping = true; }   // đi về mệt: chợp mắt một lát
            lastPose = -1;
            poseT0 = t;
            RenderFrame();
            walker.Hide();
            Kick();
        }

        void WalkTick()
        {
            double t = Now, dt = Math.Max(0, Math.Min(0.1, t - walkLast));
            walkLast = t;
            Rectangle tb; IntPtr hTb;
            if (!MascotOn || !motionOk || !GetTaskbar(out tb, out hTb)) { AbortWalk(); return; }
            if (!walkRecall && ((actOn && !walkForced) || Loving(t))) RecallWalk();

            float s = scale * K;
            double homeX = Left + catFeet.X, homeY = Top + catFeet.Y, ledge = tb.Top + 1;
            double door = homeX + walkOut * 28 * s;          // chỗ đáp xuống / nhảy vào
            double p = (t - walkT0) / HopDur, x = walkX, y = ledge, rot = 0;
            double step = WalkSpeed * dt * (walkRecall ? RunFactor : 1);
            int pose = -1;                                   // -1: đang đi

            switch (walk)
            {
                case WalkPhase.HopOut:
                    p = Math.Min(1, p);
                    x = homeX + (door - homeX) * p;
                    y = homeY + (ledge - homeY) * p - 4 * 14 * s * p * (1 - p);
                    rot = -14 * Math.Cos(Math.PI * p);
                    walkX = x;
                    if (p >= 1) SetPhase(walkRecall ? WalkPhase.Back : WalkPhase.Go);
                    break;

                case WalkPhase.Go:
                    walkX += walkOut * step;
                    walkStep += step;
                    x = walkX;
                    if (!walkMidDone && (walkX - walkMid) * walkOut >= 0) { walkMidDone = true; Pause(WalkPhase.Go); }
                    else if ((walkX - walkGoal) * walkOut >= 0) Pause(WalkPhase.Back);
                    break;

                case WalkPhase.Pause:
                    pose = walkPose;
                    if (t - walkT0 >= PauseDur) SetPhase(afterPause);
                    break;

                case WalkPhase.Back:
                    walkFace = door >= walkX ? 1 : -1;
                    if (Math.Abs(door - walkX) <= step + 1) { walkX = door; walkFace = -walkOut; SetPhase(WalkPhase.HopIn); }
                    else { walkX += walkFace * step; walkStep += step; }
                    x = walkX;
                    break;

                case WalkPhase.HopIn:
                    p = Math.Min(1, p);
                    x = door + (homeX - door) * p;
                    y = ledge + (homeY - ledge) * p - 4 * 14 * s * p * (1 - p);
                    rot = -14 * Math.Cos(Math.PI * p);
                    if (p >= 1) { EndWalk(); return; }
                    break;
            }
            using (var bmp = DrawWalker(s, t, pose, rot))
                Layered.Push(walker.Handle, new Point((int)Math.Round(x) - bmp.Width / 2, (int)Math.Round(y) - (bmp.Height - (int)(8 * s))), bmp);
        }

        void Pause(WalkPhase next)
        {
            afterPause = next;
            walkPose = new[] { MascotSprites.Wink, MascotSprites.Love, MascotSprites.Wag, MascotSprites.Happy }[rnd.Next(4)];
            SetPhase(WalkPhase.Pause);
        }

        // chân linh vật ở giữa, cách đáy ảnh 8 đơn vị
        Bitmap DrawWalker(float s, double t, int pose, double rot)
        {
            int cellH = (int)Math.Round(50 * s);
            var bmp = new Bitmap((int)(cellH * MascotSprites.Aspect * 1.5f), (int)(cellH * 1.6f), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.Clear(Color.Transparent);
                g.TranslateTransform(bmp.Width / 2, bmp.Height - (int)(8 * s));
                bool air = walk == WalkPhase.HopOut || walk == WalkPhase.HopIn;
                if (!air)
                    using (var b = new SolidBrush(Color.FromArgb(55, 0, 0, 0)))
                        g.FillEllipse(b, -20 * s, -2.5f * s, 40 * s, 5 * s);
                if (walkFace < 0) g.ScaleTransform(-1, 1);
                if (rot != 0) g.RotateTransform((float)rot);

                var deco = Decor.Current(cfg);
                if (pose >= 0)
                {
                    float sy = (float)(1 + 0.02 * Math.Sin(t * 2 * Math.PI * 1.4));
                    g.ScaleTransform(1, sy);
                    var img = MascotSprites.Get(pose, cellH);
                    if (img == null) return bmp;
                    float ox = -img.Width / 2f, oy = -img.Height * MascotSprites.AnchorY;
                    g.DrawImage(img, ox, oy, img.Width, img.Height);
                    Decor.DrawOnMascot(g, deco, pose, ox, oy, img.Width, img.Height);
                }
                else
                {
                    // một chu kỳ bước dài đúng bằng quãng chân đạp đất trong ảnh, để chân không trượt
                    double cycle = (MascotSprites.Current == "penguin" ? 36 : 56) * cellH / 180.0;
                    int frame = air ? 1 : (int)(walkStep / cycle * MascotSprites.WalkCount) % MascotSprites.WalkCount;
                    var img = MascotSprites.GetWalk(frame, cellH);
                    if (img == null) return bmp;
                    float ox = -img.Width / 2f, oy = -img.Height * MascotSprites.AnchorY;
                    g.DrawImage(img, ox, oy, img.Width, img.Height);
                    Decor.DrawOnWalker(g, deco, frame, ox, oy, img.Width, img.Height);
                }
            }
            return bmp;
        }

        // hai dấu chân mờ ở chỗ trống trên thanh lúc linh vật đi vắng
        void DrawPawPrints(Graphics g, float cx, float cy, float s, bool light)
        {
            using (var b = new SolidBrush(light ? Color.FromArgb(50, 0, 0, 0) : Color.FromArgb(60, 255, 255, 255)))
                for (int i = 0; i < 2; i++)
                {
                    var st = g.Save();
                    g.TranslateTransform(cx + (i == 0 ? -8 : 8) * s, cy + (i == 0 ? 4 : -4) * s);
                    g.RotateTransform(i == 0 ? -14 : 14);
                    g.FillEllipse(b, -3.6f * s, -1.2f * s, 7.2f * s, 5.6f * s);
                    g.FillEllipse(b, -5.6f * s, -4.2f * s, 2.8f * s, 3.4f * s);
                    g.FillEllipse(b, -1.4f * s, -5.6f * s, 2.8f * s, 3.6f * s);
                    g.FillEllipse(b, 2.8f * s, -4.2f * s, 2.8f * s, 3.4f * s);
                    g.Restore(st);
                }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            walkTimer.Stop();
            if (walker != null) walker.Close();
            base.OnFormClosed(e);
        }
    }
}
