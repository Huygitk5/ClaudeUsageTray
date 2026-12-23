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
    // ------------------------------------------------------------------ thanh trên taskbar
    partial class PillWindow : Form
    {
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string win);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string win);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, out bool val, uint winIni);

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; public SIZE(int w, int h) { W = w; H = h; } }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000, WS_EX_TOPMOST = 0x8;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        readonly Config cfg;
        readonly ToolTip tip = new ToolTip();
        readonly System.Windows.Forms.Timer guard = new System.Windows.Forms.Timer();
        float scale = 1f;
        bool hover, dragging, mouseDown;
        int resizeMode;                       // 0 = kéo để di chuyển, -1 = kéo mép trái, +1 = kéo mép phải
        int downX, startLeft, startWidth;
        double startK;
        public const double MinK = 0.6;       // cỡ nhỏ nhất = 60% cỡ gốc

        // tỉ lệ kích thước người dùng chọn (1.0 = cỡ gốc, cũng là cỡ lớn nhất)
        float K { get { return (float)Math.Max(MinK, Math.Min(1.0, cfg.PillScale)); } }
        string tipText = "";

        UsageWindow five, week;
        bool stale;
        public bool Enabled2 = true; // người dùng bật/tắt thanh
        public Action LeftClick, RightClick;

        public PillWindow(Config cfg)
        {
            this.cfg = cfg;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Text = "Claude Usage";
            tip.InitialDelay = 300;
            tip.ReshowDelay = 100;
            tip.AutoPopDelay = 15000;
            UpdateScale();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { try { BeginInvoke((Action)(() => { UpdateScale(); RenderNow(); })); } catch { } };
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += delegate { try { BeginInvoke((Action)RenderNow); } catch { } };

            guard.Interval = 1000;
            guard.Tick += delegate { Guard(); };
            anim.Tick += delegate { OnAnim(); };
            motionOk = MotionAllowed();
        }

        // ---------------------------------------------------------- vị trí
        bool GetTaskbar(out Rectangle tb, out IntPtr hTb)
        {
            tb = Rectangle.Empty;
            hTb = FindWindow("Shell_TrayWnd", null);
            RECT r;
            if (hTb == IntPtr.Zero || !GetWindowRect(hTb, out r)) return false;
            tb = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return tb.Width > 0 && tb.Height > 0;
        }

        int AutoOffset(IntPtr hTb, Rectangle tb)
        {
            IntPtr hTray = FindWindowEx(hTb, IntPtr.Zero, "TrayNotifyWnd", null);
            RECT r;
            if (hTray != IntPtr.Zero && GetWindowRect(hTray, out r) && r.Right - r.Left > 60 && r.Left > tb.Left && r.Right <= tb.Right + 2)
                return tb.Right - r.Left + (int)(8 * scale);
            return (int)(320 * scale); // dự phòng: kéo thả để chỉnh
        }

        void Reposition()
        {
            if (dragging) return;
            Rectangle tb; IntPtr hTb;
            int x, y;
            if (GetTaskbar(out tb, out hTb) && tb.Width > tb.Height)
            {
                y = tb.Top + (tb.Height - PillH) / 2 - headroomPx;
                int off = cfg.PillOffsetFromRight >= 0 ? cfg.PillOffsetFromRight : AutoOffset(hTb, tb);
                x = tb.Right - off - Width;
                x = Math.Max(tb.Left + 4, Math.Min(x, tb.Right - Width - 4));
            }
            else
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                x = wa.Right - Width - 12;
                y = wa.Bottom - Height - 12;
            }
            if (x != Left || y != Top)
                SetWindowPos(Handle, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
        }

        public void ResetSize()
        {
            cfg.PillScale = 1.0;
            RenderNow();
            SaveOffset();
        }

        void SaveOffset()
        {
            Rectangle tb; IntPtr hTb;
            if (GetTaskbar(out tb, out hTb)) cfg.PillOffsetFromRight = Math.Max(0, tb.Right - (Left + Width));
            cfg.Save();
        }

        public void ResetPosition()
        {
            cfg.PillOffsetFromRight = -1;
            cfg.Save();
            Reposition();
        }

        bool ShouldHide()
        {
            Rectangle tb; IntPtr hTb;
            if (!GetTaskbar(out tb, out hTb)) return true;
            // taskbar tự ẩn đang thu vào
            var vis = Rectangle.Intersect(tb, Screen.PrimaryScreen.Bounds);
            if (vis.Height < PillH / 2 || vis.Width < Width) return true;
            // ứng dụng toàn màn hình (video, game, trình chiếu)
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == Handle) return false;
            var sb = new StringBuilder(64);
            GetClassName(fg, sb, 64);
            string cls = sb.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") return false;
            RECT r;
            if (!GetWindowRect(fg, out r)) return false;
            var scr = Screen.PrimaryScreen.Bounds;
            return r.Left <= scr.Left && r.Top <= scr.Top && r.Right >= scr.Right && r.Bottom >= scr.Bottom;
        }

        void Guard()
        {
            UpdateActivity();
            UpdateMascot();
            if (!Enabled2 || ShouldHide())
            {
                AbortWalk();
                if (Visible) Hide();
                return;
            }
            if (!Visible) { Show(); RenderNow(); Kick(); }
            Reposition();
            if (!dragging)
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        // ---------------------------------------------------------- chuột
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; RenderNow(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; RenderNow(); }

        int EdgeZone { get { return Math.Max(6, (int)(8 * scale)); } }

        int EdgeAt(int x)
        {
            if (x <= EdgeZone) return -1;
            if (x >= Width - EdgeZone) return 1;
            return 0;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            mouseDown = true;
            dragging = false;
            resizeMode = EdgeAt(e.X);
            downX = Cursor.Position.X;
            startLeft = Left;
            startWidth = Width;
            startK = K;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!mouseDown)
            {
                // con trỏ đổi thành mũi tên hai chiều khi ở mép thanh
                Cursor = EdgeAt(e.X) != 0 ? Cursors.SizeWE : OverCat(e.X) ? Cursors.Hand : Cursors.Default;
                return;
            }
            int dx = Cursor.Position.X - downX;
            if (!dragging && Math.Abs(dx) < 4) return;
            if (!dragging) tip.Hide(this);
            dragging = true;
            Rectangle tb; IntPtr hTb;
            bool haveTb = GetTaskbar(out tb, out hTb) && tb.Width > tb.Height;

            if (resizeMode == 0)
            {
                int nx = startLeft + dx;
                if (haveTb) nx = Math.Max(tb.Left + 4, Math.Min(nx, tb.Right - Width - 4));
                SetWindowPos(Handle, HWND_TOPMOST, nx, Top, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
                return;
            }

            // đổi kích thước: kéo mép vào trong = nhỏ lại, kéo ra = to lên (tối đa cỡ gốc)
            int newW = resizeMode < 0 ? startWidth - dx : startWidth + dx;
            double k = startK * newW / Math.Max(1, startWidth);
            k = Math.Max(MinK, Math.Min(1.0, k));
            if (Math.Abs(k - cfg.PillScale) < 0.004) return;
            cfg.PillScale = k;
            int fixedRight = startLeft + startWidth;
            RenderNow();
            int nx2 = resizeMode < 0 ? fixedRight - Width : startLeft; // giữ cố định mép bên kia
            SetWindowPos(Handle, HWND_TOPMOST, nx2, (haveTb ? tb.Top + (tb.Height - PillH) / 2 - headroomPx : Top), 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && mouseDown)
            {
                mouseDown = false;
                if (dragging)
                {
                    dragging = false;
                    SaveOffset();
                    Reposition();
                    return;
                }
                tip.Hide(this);
                if (OverCat(e.X)) { PetCat(); return; }
                if (LeftClick != null) LeftClick();
            }
            else if (e.Button == MouseButtons.Right)
            {
                tip.Hide(this);
                if (RightClick != null) RightClick();
            }
        }

        // Ctrl + lăn chuột trên thanh: phóng to/thu nhỏ
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if ((ModifierKeys & Keys.Control) == 0) return;
            double k = Math.Max(MinK, Math.Min(1.0, K + (e.Delta > 0 ? 0.05 : -0.05)));
            if (Math.Abs(k - cfg.PillScale) < 0.001) return;
            cfg.PillScale = k;
            RenderNow();
            SaveOffset();
        }
    }
}
