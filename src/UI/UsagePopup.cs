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
    partial class UsagePopup : Form
    {
        const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8;

        readonly Config cfg;
        public Action OnRefresh, OnOpenUsage, OnDetails;
        public DateTime HiddenAt = DateTime.MinValue;

        float scale = 1f;
        FetchResult data;
        DateTime okAt;
        string error;
        string note;
        bool fetching;

        class Hit { public RectangleF R; public string Id; public Action Act; }
        readonly List<Hit> hits = new List<Hit>();
        string hoverId;

        public UsagePopup(Config cfg)
        {
            this.cfg = cfg;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;
            Text = "Claude Usage";
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
                return cp;
            }
        }

        public void SetData(FetchResult d, DateTime okAt, string error, bool fetching, string note)
        {
            data = d;
            this.okAt = okAt;
            this.error = error;
            this.note = error == null ? note : null;
            this.fetching = fetching;
            if (Visible) RenderNow();
        }

        public void ShowAt(Rectangle anchor, bool settings = false)
        {
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = Math.Max(1f, g.DpiY / 96f); } catch { scale = 1f; }
            hoverId = null;
            settingsMode = settings;
            if (!IsHandleCreated) CreateHandle();
            anchorRect = anchor; // căn giữa theo thanh/icon
            hasAnchor = true;

            // vẽ khung hình đầu (còn trong suốt) trước khi hiện cửa sổ, để không lóe hình cũ
            motion = PillWindow.MotionAllowed();
            openT0 = double.MaxValue;
            RenderNow();
            Show();
            StartAnim();
            StartTemp();
            Activate();
            Layered.SetForegroundWindow(Handle);

            // bắt đầu trượt sau khi cửa sổ đã sẵn sàng, để không mất những khung hình đầu
            openT0 = Now;
            wasLive = true;
            EnsureAnim();
            NextFrame();
        }

        public void HidePopup()
        {
            if (!Visible) return;
            HiddenAt = DateTime.Now;
            HiddenInSettings = settingsMode;
            anim.Stop();
            StopTemp();
            Hide();
        }

        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); HidePopup(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { if (settingsMode) CloseSettings(); else HidePopup(); }
            if (e.KeyCode == Keys.F5 && OnRefresh != null) OnRefresh();
            if (settingsMode && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            {
                int n = TabNames.Length;
                tab = (tab + (e.KeyCode == Keys.Down ? 1 : n - 1)) % n;
                hoverId = null;
                RenderNow();
            }
        }

        void RenderNow()
        {
            if (!IsHandleCreated) CreateHandle();
            var bmp = Draw();
            if (baseBmp != null) baseBmp.Dispose();
            baseBmp = bmp;
            Place(bmp.Size);
            PushFrame();
        }

        void AddHit(RectangleF r, string id, Action act)
        {
            var h = new Hit();
            h.R = r; h.Id = id; h.Act = act;
            hits.Add(h);
        }

        Hit HitAt(Point p)
        {
            foreach (var h in hits) if (h.R.Contains(p)) return h;
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = HitAt(e.Location);
            string id = h == null ? null : h.Id;
            Cursor = h == null ? Cursors.Default : Cursors.Hand;
            if (id != hoverId) { hoverId = id; RenderNow(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverId != null) { hoverId = null; if (Visible) RenderNow(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            var h = HitAt(e.Location);
            if (h != null) h.Act();
        }

        static string PrettyName(string key)
        {
            string s = key.StartsWith("seven_day_") ? key.Substring(10) : key;
            if (s == "oauth_apps") return "Tuần · ứng dụng OAuth";
            if (s.Length > 0) s = char.ToUpper(s[0]) + s.Substring(1).Replace('_', ' ');
            return "Tuần · " + s;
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
            if (d.TotalMinutes < 1) return "<1 phút";
            if (d.TotalDays >= 1) return string.Format("{0} ngày {1} giờ", (int)d.TotalDays, d.Hours);
            if (d.TotalHours >= 1) return string.Format("{0} giờ {1:00} phút", (int)d.TotalHours, d.Minutes);
            return string.Format("{0} phút", d.Minutes);
        }
    }
}
