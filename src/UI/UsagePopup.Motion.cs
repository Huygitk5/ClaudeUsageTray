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
    // ------------------------------------------------------------------ chuyển động của bảng (bản 1.19)
    // Mở bảng: trượt lên 0,32 giây (hiện rõ ngay trong 0,09 giây đầu để thấy được đoạn trượt), rồi các con số đếm lên. Bấm thẻ nhiệt độ: thẻ mở rộng.
    // Windows tắt "Animation effects" (motion = false) thì mọi thứ hiện ngay.
    partial class UsagePopup
    {
        const double OpenDur = 0.32, FadeDur = 0.09, SlidePx = 60, CountDur = 0.45, ExpandDur = 0.2;

        double openT0 = -99;
        Point homePos;               // vị trí thật của bảng, chưa cộng độ lệch lúc trượt
        int slideDir = 1;            // 1: trượt từ dưới lên, -1: từ trên xuống (taskbar ở cạnh trên)
        int expandCard = -1;         // thẻ đang mở rộng: 0 CPU, 1 GPU, -1 không
        double expandT0 = -99, expandFrom, expandTo;
        double drawCount = 1, drawExpand; // tiến độ dùng cho lần vẽ hiện tại
        bool wasLive;

        static double Ease(double p)
        {
            p = Math.Max(0, Math.Min(1, p));
            return 1 - Math.Pow(1 - p, 3);
        }

        double OpenK() { return motion ? Ease((Now - openT0) / OpenDur) : 1; }

        double CountK() { return motion ? Ease((Now - openT0 - OpenDur * 0.8) / CountDur) : 1; }

        double ExpandK() { return motion ? expandFrom + (expandTo - expandFrom) * Ease((Now - expandT0) / ExpandDur) : expandTo; }

        // phần tĩnh của bảng có đang thay đổi theo từng khung hình không
        bool Live()
        {
            if (!motion || settingsMode) return false;
            return Now - openT0 < OpenDur + CountDur || Now - expandT0 < ExpandDur;
        }

        double? Counted(double? v) { return v.HasValue ? (double?)(v.Value * drawCount) : null; }

        // khung hình kế tiếp: vẽ lại cả bảng khi đang chuyển động (thêm một lần cuối để dừng đúng chỗ)
        void NextFrame()
        {
            bool live = Live();
            int ms = live || Now - openT0 < OpenDur ? 15 : 33;
            if (anim.Interval != ms) anim.Interval = ms;
            // đang trượt: chỉ dời hình đã vẽ sẵn, không vẽ lại cả bảng, để đủ khung hình
            bool sliding = motion && Now - openT0 < OpenDur * 0.8;
            if ((live || wasLive) && !sliding) RenderNow(); else PushFrame();
            wasLive = live;
        }

        void EnsureAnim()
        {
            if (!animHooked) { anim.Interval = 33; anim.Tick += delegate { OnAnim(); }; animHooked = true; }
            anim.Start();
        }

        void ToggleCard(int card)
        {
            double k = ExpandK();
            if (expandTo > 0 && expandCard != card) { expandCard = card; RenderNow(); return; } // đang mở thẻ kia: đổi sang thẻ này
            expandFrom = k;
            expandTo = expandTo > 0 ? 0 : 1;
            expandCard = card;
            expandT0 = Now;
            wasLive = true;
            EnsureAnim();
            RenderNow();
        }

        // đẩy hình ra màn hình: vị trí, cỡ và nội dung đổi cùng một lúc nên không bị giật
        void PushAt(Bitmap frame)
        {
            double k = OpenK();
            var pos = new Point(homePos.X, homePos.Y + (int)Math.Round((1 - k) * SlidePx * scale * slideDir));
            double a = motion ? Math.Max(0, Math.Min(1, (Now - openT0) / FadeDur)) : 1;
            Layered.Push(Handle, pos, frame, (byte)Math.Round(255 * a));
            var b = new Rectangle(pos, frame.Size);
            if (Bounds != b) Bounds = b;
        }
    }
}
