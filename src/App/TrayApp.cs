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
    // ------------------------------------------------------------------ ứng dụng
    partial class TrayApp : ApplicationContext, ISettingsHost
    {
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr hIcon);

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "ClaudeUsageTray";
        const string UsageUrl = "https://claude.ai/settings/usage";

        readonly Config cfg;
        readonly Control ui;
        readonly NotifyIcon iconFive, iconWeek;
        IntPtr hFive = IntPtr.Zero, hWeek = IntPtr.Zero;
        string drawnFive, drawnWeek; // tránh vẽ lại icon khi không đổi
        readonly PillWindow pill;
        readonly UsagePopup popup;
        readonly ActivityWatcher activity = new ActivityWatcher();
        readonly System.Windows.Forms.Timer timer;

        FetchResult last;          // lần lấy thành công gần nhất
        DateTime lastOkAt;
        string lastError;
        string orgId;
        bool fetching;
        DateTime nextFetch = DateTime.MinValue;
        readonly HashSet<string> warned = new HashSet<string>();
        readonly HashSet<string> resetHandled = new HashSet<string>();
        int backoffMin;                         // giãn cách khi bị 429: 10 → 20 → 40 → 60 phút
        DateTime rateUntil = DateTime.MinValue; // không gọi API trước thời điểm này
        DateTime lastCallAt = DateTime.MinValue;
        string rateNote;                        // ghi chú khi đang tạm hoãn (vẫn giữ số cũ)
        string flashNote;                       // ghi chú ngắn sau khi bấm Làm mới
        DateTime flashUntil;

        public TrayApp()
        {
            cfg = Config.Load();
            MascotSprites.SetCurrent(cfg.MascotKind);
            LoadCache();
            ui = new Control();
            ui.CreateControl(); // để BeginInvoke về luồng giao diện

            iconFive = MakeNotifyIcon();
            iconWeek = MakeNotifyIcon();
            pill = new PillWindow(cfg);
            popup = new UsagePopup(cfg);
            popup.OnRefresh = () => StartFetch(true);
            popup.OnOpenUsage = OpenUsagePage;
            popup.OnDetails = ShowDetails;
            popup.Host = this;
            pill.LeftClick = () => TogglePopup(pill.PillBounds);
            pill.RightClick = () => ShowSettings(pill.PillBounds);   // bản 1.18: mở bảng cài đặt tại chỗ bảng thông tin
            pill.IsClaudeActive = () => activity.ActiveWithin(PillWindow.ActivitySeconds);
            popup.CatBusy = () => pill.CatBusy;
            popup.CatSleeping = () => pill.CatSleeping;
            ApplyVisibility();

            if (!cfg.FirstRunDone)
            {
                SetAutostart(true);
                cfg.FirstRunDone = true;
            }
            cfg.Save();

            RenderAll();
            pill.Start();

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 15000;
            timer.Tick += delegate { OnTick(); };
            timer.Start();

            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            // không gọi API ngay nếu đang bị tạm hoãn hoặc vừa lấy số xong (tránh 429 khi mở lại app/build lại)
            if (DateTime.Now < rateUntil)
            {
                nextFetch = rateUntil;
                if (last != null) rateNote = "Anthropic đang tạm giới hạn tần suất. Đang hiện số lúc " + lastOkAt.ToString("HH:mm") + ", sẽ thử lại lúc " + rateUntil.ToString("HH:mm") + ".";
                else lastError = "Anthropic đang tạm giới hạn tần suất (429) | Sẽ tự thử lại lúc " + rateUntil.ToString("HH:mm") + " (đừng bấm Làm mới liên tục)";
                RenderAll();
            }
            else if (last != null && DateTime.Now < lastOkAt.AddMinutes(cfg.RefreshMinutes))
            {
                nextFetch = lastOkAt.AddMinutes(cfg.RefreshMinutes);
            }
            else StartFetch();
        }

        // ------------------------------------------------------------ bộ nhớ đệm: số liệu gần nhất + lịch tạm hoãn
        static string CachePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClaudeUsageTray", "cache.json"); }
        }

        static IEnumerable<UsageWindow> AllWindows(FetchResult r)
        {
            if (r.FiveHour != null) yield return r.FiveHour;
            if (r.Week != null) yield return r.Week;
            foreach (var w in r.Others) yield return w;
        }

        void SaveCache()
        {
            try
            {
                var c = new CacheDto();
                c.Windows = new List<WinDto>();
                if (last != null)
                {
                    c.Source = last.Source;
                    c.OkAtTicks = lastOkAt.Ticks;
                    foreach (var w in AllWindows(last))
                    {
                        var d = new WinDto();
                        d.Key = w.Key;
                        d.Pct = w.Percent;
                        d.ResetTicks = w.ResetsAt.HasValue ? w.ResetsAt.Value.Ticks : 0;
                        c.Windows.Add(d);
                    }
                }
                c.RateUntilTicks = rateUntil > DateTime.Now ? rateUntil.Ticks : 0;
                c.BackoffMin = backoffMin;
                Directory.CreateDirectory(Path.GetDirectoryName(CachePath));
                File.WriteAllText(CachePath, new JavaScriptSerializer().Serialize(c), Encoding.UTF8);
            }
            catch { }
        }

        void LoadCache()
        {
            try
            {
                if (!File.Exists(CachePath)) return;
                var c = new JavaScriptSerializer().Deserialize<CacheDto>(File.ReadAllText(CachePath, Encoding.UTF8));
                if (c == null) return;
                if (c.RateUntilTicks > 0)
                {
                    var ru = new DateTime(c.RateUntilTicks);
                    if (ru > DateTime.Now && ru < DateTime.Now.AddHours(2)) { rateUntil = ru; backoffMin = c.BackoffMin; }
                }
                if (c.OkAtTicks <= 0 || c.Windows == null) return;
                var okAt = new DateTime(c.OkAtTicks);
                if (okAt > DateTime.Now || DateTime.Now - okAt > TimeSpan.FromDays(8)) return;
                var r = new FetchResult();
                r.Ok = true;
                r.Source = c.Source ?? "";
                foreach (var d in c.Windows)
                {
                    var w = new UsageWindow();
                    w.Key = d.Key;
                    w.Percent = d.Pct;
                    if (d.ResetTicks > 0) w.ResetsAt = new DateTime(d.ResetTicks);
                    if (d.Key == "five_hour") r.FiveHour = w;
                    else if (d.Key == "seven_day") r.Week = w;
                    else r.Others.Add(w);
                }
                last = r;
                lastOkAt = okAt;
            }
            catch { }
        }

        NotifyIcon MakeNotifyIcon()
        {
            var ni = new NotifyIcon();
            ni.MouseUp += (s, e) =>
            {
                var p = Cursor.Position;
                var anchor = new Rectangle(p.X - 1, p.Y - 1, 2, 2);
                if (e.Button == MouseButtons.Left) TogglePopup(anchor);
                else if (e.Button == MouseButtons.Right) ShowSettings(anchor);
            };
            return ni;
        }

        void TogglePopup(Rectangle anchor)
        {
            if (popup.Visible) { popup.HidePopup(); return; }
            if ((DateTime.Now - popup.HiddenAt).TotalMilliseconds < 350) return; // vừa đóng do chính cú bấm này
            RenderAll();
            popup.ShowAt(anchor);
        }

        // chuột phải: mở bảng cài đặt đúng chỗ bảng thông tin; đang mở bảng thông tin thì lật sang cài đặt
        void ShowSettings(Rectangle anchor)
        {
            if (popup.Visible)
            {
                if (popup.InSettings) popup.HidePopup(); else popup.OpenSettings(-1);
                return;
            }
            // cú bấm vào thanh làm bảng vừa tự đóng: đang ở bảng thông tin thì mở lại thành cài đặt, đang ở cài đặt thì thôi
            if ((DateTime.Now - popup.HiddenAt).TotalMilliseconds < 350 && popup.HiddenInSettings) return;
            RenderAll();
            popup.ShowAt(anchor, true);
        }

        void ApplyVisibility()
        {
            if (!cfg.ShowPill && !cfg.ShowFiveHour && !cfg.ShowWeek) cfg.ShowPill = true; // luôn còn ít nhất 1 chỗ hiển thị
            pill.Enabled2 = cfg.ShowPill;
            iconFive.Visible = cfg.ShowFiveHour;
            iconWeek.Visible = cfg.ShowWeek;
        }

        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
                ui.BeginInvoke((Action)(() =>
                {
                    var t = DateTime.Now.AddSeconds(20);
                    nextFetch = t > rateUntil ? t : rateUntil;
                }));
        }

        void ChooseDecor(string tag)
        {
            cfg.DecorMode = tag;
            cfg.Save();
           
            pill.DecorChanged();
        }

        void ChooseMascot(string kind)
        {
            cfg.MascotKind = kind;
            cfg.ShowMascot = true;
            MascotSprites.SetCurrent(kind);
            cfg.Save();
           
            pill.BumpMascot();
        }

        void SaveEffects()
        {
            cfg.Save();
           
            pill.RenderNow();
        }

        void SaveVisibility()
        {
            ApplyVisibility();
            cfg.Save();
           
            RenderAll();
        }

        void SetSource(string s)
        {
            cfg.Source = s;
            cfg.Save();
           
            StartFetch();
        }

        void AskSessionKey()
        {
            string current = cfg.GetSessionKey() ?? "";
            string hint =
                "Dán giá trị cookie 'sessionKey' của claude.ai (bắt đầu bằng sk-ant-sid…).\n\n" +
                "Cách lấy: mở claude.ai trên trình duyệt → F12 → Application (Chrome/Edge) → Cookies → https://claude.ai → sessionKey.\n\n" +
                "Khóa được mã hóa bằng DPAPI và chỉ lưu trên máy này.";
            string v = Prompt("Claude Usage Tray — sessionKey", hint, current);
            if (v == null) return;
            v = v.Trim();
            if (v.Length == 0 || v == current) return;
            cfg.SetSessionKey(v);
            cfg.Save();
            orgId = null;
            StartFetch();
        }

        static string Prompt(string title, string message, string value)
        {
            using (var f = new Form())
            {
                f.Text = title;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterScreen;
                f.MinimizeBox = false;
                f.MaximizeBox = false;
                f.ShowInTaskbar = true;
                f.TopMost = true;
                f.AutoScaleMode = AutoScaleMode.Dpi;
                f.Font = new Font("Segoe UI", 9f);
                f.ClientSize = new Size(480, 190);

                var lbl = new Label();
                lbl.Text = message;
                lbl.SetBounds(12, 10, 456, 110);
                var tb = new TextBox();
                tb.Text = value;
                tb.UseSystemPasswordChar = true;
                tb.SetBounds(12, 122, 456, 24);
                var ok = new Button();
                ok.Text = "Lưu";
                ok.DialogResult = DialogResult.OK;
                ok.SetBounds(292, 154, 85, 28);
                var cancel = new Button();
                cancel.Text = "Hủy";
                cancel.DialogResult = DialogResult.Cancel;
                cancel.SetBounds(383, 154, 85, 28);

                f.Controls.AddRange(new Control[] { lbl, tb, ok, cancel });
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                return f.ShowDialog() == DialogResult.OK ? tb.Text : null;
            }
        }

        void ShowDetails()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Trạng thái: " + (lastError == null ? "OK" : "LỖI"));
            if (lastError != null)
            {
                sb.AppendLine();
                foreach (var part in lastError.Split(new[] { " | " }, StringSplitOptions.None))
                    sb.AppendLine("• " + part);
            }
            if (last != null) { sb.AppendLine(); sb.AppendLine("Lần lấy thành công gần nhất: " + lastOkAt.ToString("HH:mm dd/MM") + " qua " + last.Source); }
            sb.AppendLine();
            sb.AppendLine("Nguồn đang chọn: " + cfg.Source + " · sessionKey: " + (string.IsNullOrEmpty(cfg.SessionKeyProtected) ? "chưa nhập" : "đã lưu"));
            var cc = UsageClient.ReadClaudeCodeCreds();
            if (cc == null)
            {
                sb.AppendLine("Claude Code: không thấy file đăng nhập tại:");
                foreach (var p in UsageClient.CredentialPaths()) sb.AppendLine("   " + p);
            }
            else
            {
                sb.AppendLine("Claude Code: " + cc.FilePath);
                if (cc.ExpiresAtMs > 0)
                {
                    var exp = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(cc.ExpiresAtMs).ToLocalTime();
                    sb.AppendLine("   Token hết hạn lúc: " + exp.ToString("HH:mm dd/MM/yyyy") + (cc.Expired ? "  (ĐÃ HẾT HẠN)" : "  (còn hạn)"));
                }
                sb.AppendLine("   Có refresh token: " + (cc.RefreshToken != null ? "có" : "không"));
                if (cc.Scopes != null) sb.AppendLine("   Quyền (scopes): " + cc.Scopes);
            }
            MessageBox.Show(sb.ToString(), "Claude Usage Tray — chi tiết", MessageBoxButtons.OK,
                lastError == null ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        void OpenUsagePage()
        {
            try { Process.Start(UsageUrl); } catch { }
        }

        static bool IsAutostart()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                    return k != null && k.GetValue(RunName) != null;
            }
            catch { return false; }
        }

        static void SetAutostart(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else if (k.GetValue(RunName) != null) k.DeleteValue(RunName);
                }
            }
            catch { }
        }

        void ExitApp()
        {
            timer.Stop();
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            iconFive.Visible = false;
            iconWeek.Visible = false;
            iconFive.Dispose();
            iconWeek.Dispose();
            if (hFive != IntPtr.Zero) DestroyIcon(hFive);
            if (hWeek != IntPtr.Zero) DestroyIcon(hWeek);
            popup.Close();
            pill.Close();
            activity.Dispose();
            ExitThread();
        }
    }
}
