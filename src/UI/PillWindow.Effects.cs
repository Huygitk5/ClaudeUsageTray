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
        // ---------------------------------------------------------- hiệu ứng (bản 1.7)
        // Chỉ chạy khung hình khi có hiệu ứng: số liệu vừa đổi, giới hạn vừa đặt lại, hoặc Claude Code đang chạy.
        class Spark { public float Ang, Speed, Size; }
        class Slot
        {
            public double? Target;                 // số thật mới nhất (null = "—")
            public bool HadValue;                  // đã từng có số (để không lóe sáng ở lần hiện đầu tiên)
            public bool Tween;
            public double TwFrom, TwT0 = -99, TwDur;
            public double ResetT0 = -99, ResetFrom;
            public Spark[] Sparks;
            public string WidthText = "";          // chuỗi rộng nhất trong lúc chạy hiệu ứng, để thanh không co giãn
        }

        const double TweenDur = 0.6, FlashDur = 0.8, DrainDur = 0.75, BurstDur = 0.85, RefillDur = 0.6, PulsePeriod = 1.6;
        public const int ActivitySeconds = 40;     // file log ghi trong 40 giây gần nhất = đang chạy

        readonly Slot[] slots = { new Slot(), new Slot() };
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();
        readonly HashSet<string> celebrated = new HashSet<string>();
        readonly Random rnd = new Random();
        double flashT0 = -99;
        int flashSlot;
        double actLevel;                           // 0..1: chấm báo hoạt động hiện/ẩn dần
        bool actOn, motionOk = true;
        double lastFrameT;
        Font fontCache;
        float fontPx;
        bool lightCache;
        double lightAt = -99;

        // hỏi app xem Claude Code có đang ghi log không (TrayApp gán)
        public Func<bool> IsClaudeActive;

        // tôn trọng cài đặt Windows: Settings → Accessibility → Visual effects → Animation effects
        public static bool MotionAllowed()
        {
            try { bool on; if (SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, out on, 0)) return on; }
            catch { }
            return true;
        }

        static double EaseOut(double p) { p = Math.Max(0, Math.Min(1, p)); double q = 1 - p; return 1 - q * q * q; }
        static double EaseInOut(double p)
        {
            p = Math.Max(0, Math.Min(1, p));
            return p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;
        }

        static string PctOf(double? v)
        {
            if (!v.HasValue) return "—";
            return Math.Round(v.Value).ToString(CultureInfo.InvariantCulture) + "%";
        }

        // giá trị đang hiện trên vòng tại thời điểm t. phase: 0 bình thường, 1 xả về 0, 2 bùng sáng, 3 nạp lại
        double? ShownAt(Slot sl, double t, out int phase)
        {
            phase = 0;
            double r = t - sl.ResetT0;
            if (r >= 0 && r < DrainDur + BurstDur + RefillDur)
            {
                if (r < DrainDur) { phase = 1; return sl.ResetFrom * (1 - EaseInOut(r / DrainDur)); }
                if (r < DrainDur + BurstDur) { phase = 2; return 0; }
                if (sl.Target.HasValue && sl.Target.Value > 0.5)
                {
                    phase = 3;
                    return sl.Target.Value * EaseOut((r - DrainDur - BurstDur) / RefillDur);
                }
            }
            if (sl.Tween)
            {
                double p = (t - sl.TwT0) / sl.TwDur;
                if (p < 1)
                {
                    double to = sl.Target.HasValue ? sl.Target.Value : 0;
                    return sl.TwFrom + (to - sl.TwFrom) * EaseOut(p);
                }
                sl.Tween = false;
            }
            return sl.Target;
        }

        bool SlotBusy(Slot sl, double t)
        {
            return (sl.Tween && t - sl.TwT0 < sl.TwDur) || (t - sl.ResetT0 >= 0 && t - sl.ResetT0 < DrainDur + BurstDur + RefillDur);
        }

        bool FastBusy(double t)
        {
            return t - flashT0 < FlashDur || SlotBusy(slots[0], t) || SlotBusy(slots[1], t) || MascotFast(t);
        }

        bool PulseBusy() { return motionOk && (actOn || actLevel > 0.001 || (sleeping && MascotOn) || DecoPillOn()); }
        bool DecoPillOn() { return cfg.DecorPill && Decor.Current(cfg) != null; }

        public void DecorChanged()
        {
            RenderNow();
            Kick();
        }

        // nhận số mới cho một ô (0 = 5 giờ, 1 = tuần) và quyết định chạy hiệu ứng nào
        void Feed(int i, UsageWindow oldW, UsageWindow newW, double t)
        {
            var sl = slots[i];
            double? target = newW == null ? null : newW.Percent;
            int ph;
            double? cur = ShownAt(sl, t, out ph);
            bool canAnimate = motionOk && Visible;

            // giới hạn vừa qua giờ đặt lại -> vòng "xả" về 0 rồi bùng sáng
            if (oldW != null && oldW.Percent.HasValue && oldW.Percent.Value >= 1 && oldW.ResetsAt.HasValue
                && DateTime.Now >= oldW.ResetsAt.Value
                && celebrated.Add(oldW.Key + "|" + oldW.ResetsAt.Value.ToString("o"))
                && cfg.ResetEffect && canAnimate)
            {
                StartReset(sl, cur.HasValue ? cur.Value : oldW.Percent.Value, t);
                sl.Target = target;
                if (target.HasValue) sl.HadValue = true;
                return;
            }

            bool same = (!target.HasValue && !sl.Target.HasValue)
                || (target.HasValue && sl.Target.HasValue && Math.Abs(target.Value - sl.Target.Value) < 0.05);
            if (same) return;

            double? prev = sl.Target;
            bool hadValue = sl.HadValue;
            sl.Target = target;
            if (target.HasValue) sl.HadValue = true;
            if (ph != 0) return;                          // đang chạy hiệu ứng đặt lại: phần nạp lại tự dùng số mới
            if (!target.HasValue || !cfg.AnimateChanges || !canAnimate) { sl.Tween = false; return; }

            double from = cur.HasValue ? cur.Value : 0;
            if (Math.Abs(from - target.Value) < 0.05) { sl.Tween = false; return; }
            sl.TwFrom = from;
            sl.TwT0 = t;
            sl.TwDur = TweenDur;
            sl.Tween = true;
            sl.WidthText = PctOf(Math.Max(from, target.Value));
            // lóe sáng khi con số hiển thị thật sự đổi (không lóe ở lần hiện đầu tiên lúc mở app)
            if (hadValue && (!prev.HasValue || Math.Round(prev.Value) != Math.Round(target.Value)))
            {
                flashT0 = t;
                flashSlot = i;
            }
        }

        void StartReset(Slot sl, double from, double t)
        {
            sl.ResetFrom = Math.Max(0, Math.Min(100, from));
            sl.ResetT0 = t;
            loveStart = t + DrainDur;
            loveUntil = loveStart + LoveDur;
            sl.Tween = false;
            sl.WidthText = PctOf(sl.ResetFrom);
            const int n = 12;
            sl.Sparks = new Spark[n];
            for (int k = 0; k < n; k++)
            {
                var sp = new Spark();
                sp.Ang = (float)(k * 360.0 / n + rnd.Next(-14, 15));
                sp.Speed = (float)(0.75 + rnd.NextDouble() * 0.5);
                sp.Size = (float)(1.4 + rnd.NextDouble() * 1.0);
                sl.Sparks[k] = sp;
            }
        }

        // "Xem thử" trong bảng cài đặt: chạy hiệu ứng ngay trên số hiện tại (không đổi dữ liệu thật)
        public void DemoChange()
        {
            if (!Visible) return;
            double t = Now;
            var sl = slots[0];
            double to = sl.Target.HasValue ? sl.Target.Value : 0;
            sl.ResetT0 = -99;
            sl.TwFrom = to >= 12 ? to - 12 : 0;
            sl.TwT0 = t;
            sl.TwDur = TweenDur;
            sl.Tween = true;
            sl.WidthText = PctOf(Math.Max(sl.TwFrom, to));
            flashT0 = t;
            flashSlot = 0;
            Kick();
        }

        public void DemoReset()
        {
            if (!Visible) return;
            double t = Now;
            int ph;
            double? cur = ShownAt(slots[0], t, out ph);
            StartReset(slots[0], cur.HasValue && cur.Value >= 20 ? cur.Value : 85, t);
            Kick();
        }

        // bật/tắt bộ hẹn giờ khung hình: ~60 khung/giây khi đang chuyển động, ~25 khi chỉ có chấm "thở"
        void Kick()
        {
            double t = Now;
            bool fast = Visible && FastBusy(t);
            bool pulse = Visible && PulseBusy();
            if (!fast && !pulse)
            {
                if (anim.Enabled) anim.Stop();
                return;
            }
            int iv = fast ? 16 : (actOn || actLevel > 0.001 || (sleeping && MascotOn)) ? 40 : 66;   // chỉ có hạt rơi: ~15 khung/giây
            if (anim.Interval != iv) anim.Interval = iv;
            if (!anim.Enabled) { lastFrameT = t; anim.Start(); }
        }

        void OnAnim()
        {
            double t = Now;
            double dt = Math.Min(0.2, Math.Max(0, t - lastFrameT));
            lastFrameT = t;
            double goal = actOn ? 1 : 0;
            actLevel += Math.Sign(goal - actLevel) * Math.Min(Math.Abs(goal - actLevel), dt * 3.0);
            if (Visible) RenderFrame();
            Kick();
        }

        // gọi mỗi giây từ Guard()
        void UpdateActivity()
        {
            motionOk = MotionAllowed();
            bool act = (cfg.ShowActivity && IsClaudeActive != null && IsClaudeActive()) || Now < demoBusyUntil;
            if (act == actOn) return;
            actOn = act;
            if (!motionOk || !Visible) { actLevel = act ? 1 : 0; if (Visible) RenderFrame(); }
            Kick();
        }

        bool Light()
        {
            double t = Now;
            if (t - lightAt > 1.0) { lightCache = Palette.LightTaskbar(); lightAt = t; }
            return lightCache;
        }

        Font GetFont(float px)
        {
            if (fontCache == null || Math.Abs(fontPx - px) > 0.01f)
            {
                if (fontCache != null) fontCache.Dispose();
                fontCache = MakeFont(px);
                fontPx = px;
            }
            return fontCache;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public void Start()
        {
            RenderNow();
            Guard();
            guard.Start();
        }

        void UpdateScale()
        {
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiY / 96f; } catch { scale = 1f; }
            if (scale < 1f) scale = 1f;
        }

        public void SetData(UsageWindow five, UsageWindow week, bool stale, string tooltip)
        {
            double t = Now;
            Feed(0, this.five, five, t);
            Feed(1, this.week, week, t);
            this.five = five;
            this.week = week;
            this.stale = stale;
            if (tooltip != tipText) { tipText = tooltip; tip.SetToolTip(this, tooltip); }
            RenderNow();
            Kick();
        }
    }
}
