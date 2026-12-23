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
        // ---------------------------------------------------------- linh vật (bản 1.8)
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO lii);
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

        const double BlinkDur = 0.14, WagDur = 1.4, HeartDur = 1.6, LoveDur = 3.2, IdleSleepMinutes = 10;
        const double PopDur = 0.22, WinkDur = 0.7, ShiverDur = 0.5;
        int lastPose = -1;
        double poseT0 = -99;
        bool popPending;
        const double PetBusyDur = 2.5, PetWinkDur = 1.5, PetWagDur = 2.0;
        double petBusyUntil = -99;         // bấm vào mèo: bật dậy gõ phím tới thời điểm này
        double petWinkUntil = -99;         // bấm vào mèo: nháy mắt
        double petWagUntil = -99;          // bấm vào mèo: quay lưng vẫy đuôi
        const double IdleActMin = 15, IdleActMax = 30;
        double nextIdleAct = 20;           // lần tự làm hành động kế tiếp lúc rảnh
        int petNext;                       // phản ứng kế tiếp: 0 tim, 1 gõ phím, 2 nháy mắt, 3 vẫy đuôi

        bool Petting(double t) { return t < petBusyUntil || t < petWinkUntil || t < petWagUntil; }
        float catRight;                    // mép phải vùng mèo (pixel trong cửa sổ) để biết bấm trúng mèo
        const float CatK = 0.49f;          // pixel cho mỗi đơn vị vẽ mèo ở cỡ gốc (mèo cao ~44 px)
        double blinkT0 = -99, nextBlink = 3, wagT0 = -99;
        double loveStart = -99, loveUntil = -99, demoSleepUntil = -99, demoBusyUntil = -99;
        bool sleeping;
        int headroomPx;                    // khoảng trống trong suốt phía trên để mèo ló đầu

        bool MascotOn { get { return cfg.ShowMascot; } }
        public bool CatBusy { get { return actOn; } }

        public void BumpMascot()
        {
            poseT0 = Now;
            popPending = MotionAllowed();
            RenderNow();
        }
        public bool CatSleeping { get { return sleeping; } }

        // phần thanh thật (không tính khoảng ló đầu): để mở bảng thông tin đúng chỗ
        public Rectangle PillBounds { get { return new Rectangle(Left, Top + headroomPx, Width, Height - headroomPx); } }
        int PillH { get { return Height - headroomPx; } }

        static double IdleMinutes()
        {
            try
            {
                var li = new LASTINPUTINFO();
                li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
                if (GetLastInputInfo(ref li)) return unchecked((uint)Environment.TickCount - li.dwTime) / 60000.0;
            }
            catch { }
            return 0;
        }

        // mèo ngủ khi: dữ liệu đang lỗi/mất kết nối, hoặc bạn không chạm chuột/phím 10 phút (trừ khi Claude Code đang chạy)
        bool ShouldSleep(double t)
        {
            if (Petting(t) || Away) return false;
            if (t < demoSleepUntil) return true;
            if (actOn || (t >= loveStart && t < loveUntil)) return false;
            if (t < napUntil) return true;   // vừa đi dạo về
            return stale || IdleMinutes() >= IdleSleepMinutes;
        }

        bool MascotFast(double t)
        {
            if (!MascotOn || Away) return false;
            double blinkLen = MascotSprites.Available ? WinkDur : BlinkDur;
            return t - blinkT0 < blinkLen || t - wagT0 < WagDur || t - poseT0 < PopDur || Petting(t)
                || (t >= loveStart - DrainDur && t < loveUntil);
        }

        MascotPose PoseAt(double t, double? p5, double? p7)
        {
            var p = new MascotPose();
            p.Face = Palette.LevelOf(p5, cfg);          // biểu cảm theo mốc màu của phiên 5 giờ
            if (t >= loveStart && t < loveUntil)
            {
                p.Face = 4;
                double hp = (t - loveStart) / HeartDur;
                if (hp < 1) p.Heart = (float)hp;
            }
            else if (sleeping && !Petting(t))
            {
                p.Face = 5;
                if (motionOk)
                {
                    p.Zzz = (float)((t % 2.4) / 2.4);
                    p.Bob = (float)(0.9 * Math.Sin(t * 2 * Math.PI / 2.4));
                }
                else p.Zzz = 0.35f;
                return p;
            }
            if ((actOn || t < petBusyUntil) && motionOk)
            {
                double w = Math.Sin(t * 2 * Math.PI * 2.6);
                p.PawL = (float)Math.Max(0, w) * 3.2f;
                p.PawR = (float)Math.Max(0, -w) * 3.2f;
                p.Busy = true;
            }
            if (p.Face <= 2 && t - blinkT0 >= 0 && t - blinkT0 < BlinkDur) p.Blink = true;
            if (t < petWinkUntil) p.Blink = p.Face <= 2;
            if (t < petWagUntil)
            {
                double pw = 1 - (petWagUntil - t) / PetWagDur;
                p.Tail = (float)(24 * Math.Sin(pw * 6 * Math.PI) * Math.Sin(Math.PI * pw));
            }
            return p;
        }

        // mèo bằng ảnh: chọn tư thế theo trạng thái, thêm chuyển động nhẹ (nhún, run, thở, lắc)
        void DrawSpriteCat(Graphics g, float cellX, float bottomY, float cellH, double t, double? p5, double? p7)
        {
            float s = scale * K;
            int lvl = Palette.LevelOf(p5, cfg);         // biểu cảm theo mốc màu của phiên 5 giờ
            int pose = lvl;                       // 0 vui, 1 hơi lo, 2 lo lắng, 3 kiệt sức
            float dx = 0, dy = 0, sx = 1, sy = 1, rot = 0;
            if (t >= loveStart && t < loveUntil)
            {
                pose = MascotSprites.Love;        // giới hạn vừa đặt lại: ôm tim, nhịp đập nhẹ
                if (motionOk) sx = sy = (float)(1 + 0.05 * Math.Sin((t - loveStart) * 2 * Math.PI * 1.6));
            }
            else if (t < petBusyUntil)
            {
                pose = MascotSprites.Typing;      // vừa được bấm: bật dậy gõ phím
                if (motionOk) dy = -(float)Math.Abs(Math.Sin(t * 2 * Math.PI * 3.2)) * 1.3f * s;
            }
            else if (t < petWinkUntil)
            {
                pose = MascotSprites.Wink;        // vừa được bấm: nháy mắt, nghiêng đầu nhẹ
                if (motionOk) rot = (float)(-4 * Math.Sin(Math.PI * (1 - (petWinkUntil - t) / PetWinkDur)));
            }
            else if (t < petWagUntil)
            {
                pose = MascotSprites.Wag;         // vừa được bấm: vẫy đuôi 3 nhịp
                double wp = 1 - (petWagUntil - t) / PetWagDur;
                if (motionOk) rot = (float)(5 * Math.Sin(wp * 6 * Math.PI) * Math.Sin(Math.PI * wp));
            }
            else if (sleeping)
            {
                pose = MascotSprites.Sleep;       // thở chậm
                if (motionOk) sy = (float)(1 + 0.03 * Math.Sin(t * 2 * Math.PI / 2.4));
            }
            else if (actOn && lvl < 3)
            {
                pose = MascotSprites.Typing;      // Claude Code đang chạy: nhún theo nhịp gõ
                if (motionOk) dy = -(float)Math.Abs(Math.Sin(t * 2 * Math.PI * 3.2)) * 1.3f * s;
            }
            else
            {
                // cử động nhỏ giữa các lần: mốc cam thỉnh thoảng run, mốc đỏ thỉnh thoảng thở dài
                double bt = t - blinkT0;
                if (bt >= 0 && bt < WinkDur)
                {
                    if (lvl == 2 && bt < ShiverDur) dx = (float)(Math.Sin(bt * 70) * 1.1 * s * (1 - bt / ShiverDur));
                    else if (lvl == 3) sy = (float)(1 - 0.04 * Math.Sin(Math.PI * bt / WinkDur));
                }
            }

            // đổi tư thế: "bật" nhẹ từ 86% lên 100%
            if (pose != lastPose)
            {
                if (lastPose >= 0 && motionOk) { poseT0 = t; popPending = true; }
                lastPose = pose;
            }
            double pp = (t - poseT0) / PopDur;
            if (pp >= 0 && pp < 1)
            {
                float k = (float)(0.86 + 0.14 * EaseOut(pp));
                sx *= k;
                sy *= k;
            }

            Bitmap bmp = MascotSprites.Get(pose, (int)Math.Round(cellH));
            if (bmp == null) return;
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.TranslateTransform(cellX + bmp.Width / 2f + dx, bottomY + dy);   // gốc = giữa chân mèo
            if (rot != 0) g.RotateTransform(rot);
            if (sx != 1 || sy != 1) g.ScaleTransform(sx, sy);
            g.DrawImage(bmp, -bmp.Width / 2f, -bmp.Height * MascotSprites.AnchorY, bmp.Width, bmp.Height);
            Decor.DrawOnMascot(g, Decor.Current(cfg), pose, -bmp.Width / 2f, -bmp.Height * MascotSprites.AnchorY, bmp.Width, bmp.Height);
            g.Restore(st);
        }

        // gọi mỗi giây: lên lịch chớp mắt, vẫy đuôi, và chuyển sang ngủ / thức
        void UpdateMascot()
        {
            if (!MascotOn || !motionOk) AbortWalk();
            if (!MascotOn) { sleeping = false; return; }
            double t = Now;
            if (Away) { RaiseWalker(); return; }
            if (WalkSchedule(t)) return;
            if (motionOk && Visible && !sleeping)
            {
                if (t >= nextBlink) { blinkT0 = t; nextBlink = t + 2.5 + rnd.NextDouble() * 4; Kick(); }
                // lúc rảnh: cứ 15–30 giây làm ngẫu nhiên 1 trong 4: thả tim, gõ phím, nháy mắt, vẫy đuôi
                if (t >= nextIdleAct)
                {
                    nextIdleAct = t + IdleActMin + rnd.NextDouble() * (IdleActMax - IdleActMin);
                    if (!actOn && !Petting(t) && !(t >= loveStart && t < loveUntil))
                        PlayReaction(rnd.Next(4));
                }
            }
            bool sl = ShouldSleep(t);
            if (sl != sleeping)
            {
                sleeping = sl;
                if (Visible) RenderFrame();
                Kick();
            }
        }

        bool OverCat(int x) { return MascotOn && x < catRight && EdgeAt(x) == 0; }

        // bấm vào mèo: lần lượt thả tim → gõ phím → nháy mắt → vẫy đuôi, rồi về lại tư thế theo mốc %
        void PetCat()
        {
            if (Away) { RecallWalk(); return; }   // bấm vào chỗ trống: gọi về
            int kind = petNext;
            petNext = (petNext + 1) % 4;
            PlayReaction(kind);
            nextIdleAct = Now + IdleActMin + rnd.NextDouble() * (IdleActMax - IdleActMin);  // vừa bấm thì chưa tự làm ngay
        }

        // 0 thả tim, 1 gõ phím, 2 nháy mắt, 3 vẫy đuôi
        void PlayReaction(int kind)
        {
            double t = Now;
            demoSleepUntil = napUntil = -99;
            loveUntil = petBusyUntil = petWinkUntil = petWagUntil = -99;   // bấm tiếp thì đổi ngay
            switch (kind)
            {
                case 0: loveStart = t; loveUntil = t + LoveDur; break;     // thả tim (không xả vòng về 0)
                case 1: petBusyUntil = t + PetBusyDur; break;              // bật dậy gõ phím
                case 2: petWinkUntil = t + PetWinkDur; break;              // nháy mắt
                default: petWagUntil = t + PetWagDur; break;               // quay lưng vẫy đuôi
            }
            sleeping = false;
            RenderFrame();
            Kick();
        }

        public void DemoSleep()
        {
            if (!Visible || !MascotOn || Away) return;
            demoSleepUntil = Now + 8;
            sleeping = true;
            RenderFrame();
            Kick();
        }

        public void DemoBusy()
        {
            if (!Visible) return;
            demoBusyUntil = Now + 8;
            demoSleepUntil = -99;
            UpdateActivity();
            UpdateMascot();
        }

        double Now { get { return clock.Elapsed.TotalSeconds; } }
    }
}
