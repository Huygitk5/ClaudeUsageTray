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
    // ------------------------------------------------------------------ ngôn ngữ (bản 1.20)
    // Trong code vẫn viết tiếng Việt: L.T("Làm mới"), hoặc L.F("Cập nhật lúc {0}", gio) khi có số liệu.
    // Bản tiếng Anh tra trong bảng En bên dưới; câu nào chưa có thì hiện tiếng Việt.
    static class L
    {
        public static readonly string[] Modes = { "auto", "vi", "en" };
        static volatile bool english;

        public static void Set(string mode) { english = mode == "en" || (mode != "vi" && !WindowsIsVietnamese()); }

        // Windows hiển thị tiếng Việt, hoặc dùng định dạng ngày giờ Việt Nam
        static bool WindowsIsVietnamese()
        {
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "vi" || CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "vi";
        }

        public static string T(string vi)
        {
            string en;
            return english && vi != null && map.TryGetValue(vi, out en) ? en : vi;
        }

        public static string F(string vi, params object[] args) { return string.Format(T(vi), args); }

        // giờ đặt lại: "14:30", "mai 14:30", "T6 14:30" / "tomorrow 14:30", "Fri 14:30"
        public static string When(DateTime t)
        {
            string hm = t.ToString("HH:mm");
            if (t.Date == DateTime.Today) return hm;
            if (t.Date == DateTime.Today.AddDays(1)) return F("mai {0}", hm);
            if (english) return t.ToString("ddd", CultureInfo.InvariantCulture) + " " + hm;
            return (t.DayOfWeek == DayOfWeek.Sunday ? "CN" : "T" + ((int)t.DayOfWeek + 1)) + " " + hm;
        }

        public static string Date(DateTime t, bool year)
        {
            if (english) return t.ToString(year ? "HH:mm, d MMM yyyy" : "HH:mm, d MMM", CultureInfo.InvariantCulture);
            return t.ToString(year ? "HH:mm dd/MM/yyyy" : "HH:mm dd/MM");
        }

        // từng cặp: tiếng Việt, tiếng Anh
        static readonly string[] En =
        {
            // ---- thanh, icon khay, bảng thông tin
            "Claude 5 giờ", "Claude 5-hour",
            "Claude tuần", "Claude weekly",
            "Phiên 5 giờ", "5-hour session",
            "Tuần", "Weekly",
            "Cập nhật lúc {0}", "Updated at {0}",
            "Đang tải…", "Loading…",
            "Tuần · ứng dụng OAuth", "Weekly · OAuth apps",
            "Tuần · {0}", "Weekly · {0}",
            "reset {0} (còn {1})", "resets {0} (in {1})",
            "đặt lại {0} (còn {1})", "resets {0} (in {1})",
            "Mức dùng Claude", "Claude usage",
            "Đang cập nhật…", "Updating…",
            "Tuần · mọi model", "Weekly · all models",
            "Làm mới", "Refresh",
            "Trang Usage", "Usage page",
            "Cài đặt", "Settings",
            "Đặt lại {0}  ·  còn {1}", "Resets {0}  ·  in {1}",
            "mai {0}", "tomorrow {0}",
            "<1 phút", "<1 min",
            "{0} ngày {1} giờ", "{0}d {1}h",
            "{0} giờ {1:00} phút", "{0}h {1:00}m",
            "{0} phút", "{0} min",
            "Claude Code (đã tự làm mới token)", "Claude Code (token refreshed automatically)",
            // ---- nhiệt độ
            "Máy", "System",
            "Chưa đọc được nhiệt độ", "No temperature reading available",
            "Thấp nhất", "Lowest",
            "Cao nhất", "Highest",
            "vừa bắt đầu đo", "just started",
            "{0} giây qua", "last {0} sec",
            "{0} phút qua", "last {0} min",
            // ---- ghi chú, thông báo
            "Đang tạm hoãn tới {0} để Anthropic không chặn thêm", "Paused until {0} so Anthropic doesn't extend the limit",
            "Vừa cập nhật xong — thử lại sau khoảng 1 phút", "Just updated — try again in about a minute",
            "Anthropic đang tạm giới hạn tần suất. Đang hiện số lúc {0}, sẽ thử lại lúc {1}.", "Anthropic is rate limiting requests. Showing numbers from {0}, next try at {1}.",
            "Sẽ tự thử lại lúc {0} (đừng bấm Làm mới liên tục)", "Will retry at {0} (please don't keep pressing Refresh)",
            "Anthropic đang tạm giới hạn tần suất (429)", "Anthropic is rate limiting requests (429)",
            "Đã dùng {0}% giới hạn phiên 5 giờ.", "You've used {0}% of your 5-hour limit.",
            "Đã dùng {0}% giới hạn tuần.", "You've used {0}% of your weekly limit.",
            "Đặt lại {0}.", "Resets {0}.",
            "Claude sắp chạm giới hạn", "Claude: almost at your limit",
            "Claude: mức dùng đang cao", "Claude: usage is getting high",
            // ---- nhập sessionKey, chi tiết và chẩn đoán
            "Dán giá trị cookie 'sessionKey' của claude.ai (bắt đầu bằng sk-ant-sid…).", "Paste the value of the claude.ai 'sessionKey' cookie (starts with sk-ant-sid…).",
            "Cách lấy: mở claude.ai trên trình duyệt → F12 → Application (Chrome/Edge) → Cookies → https://claude.ai → sessionKey.", "How to find it: open claude.ai in your browser → F12 → Application (Chrome/Edge) → Cookies → https://claude.ai → sessionKey.",
            "Khóa được mã hóa bằng DPAPI và chỉ lưu trên máy này.", "The key is encrypted with DPAPI and stored only on this PC.",
            "Lưu", "Save",
            "Hủy", "Cancel",
            "Trạng thái: {0}", "Status: {0}",
            "LỖI", "ERROR",
            "Lần lấy thành công gần nhất: {0} qua {1}", "Last successful update: {0} via {1}",
            "Nguồn đang chọn: {0} · sessionKey: {1}", "Selected source: {0} · sessionKey: {1}",
            "chưa nhập", "not set",
            "đã lưu", "saved",
            "Claude Code: không thấy file đăng nhập tại:", "Claude Code: no credentials file found at:",
            "Token đã hết hạn lúc: {0}", "Token expired at: {0}",
            "Token còn hạn tới: {0}", "Token valid until: {0}",
            "Có refresh token: {0}", "Has refresh token: {0}",
            "có", "yes",
            "không", "no",
            "Quyền (scopes): {0}", "Scopes: {0}",
            "Claude Usage Tray — chi tiết", "Claude Usage Tray — details",
            // ---- lỗi khi lấy số liệu (giữ nguyên chữ "sessionKey": TrayApp.Fetch.cs dựa vào chữ này)
            "Token Claude Code thiếu quyền user:profile (thường do dùng 'claude setup-token'). Chạy claude → /logout → /login để đăng nhập lại", "The Claude Code token lacks the user:profile scope (usually from 'claude setup-token'). Run claude → /logout → /login to sign in again",
            "Token Claude Code hết hạn/không hợp lệ (401: {0}). Mở Claude Code để đăng nhập lại", "The Claude Code token is expired or invalid (401: {0}). Open Claude Code to sign in again",
            "Không thấy đăng nhập Claude Code (%USERPROFILE%\\.claude\\.credentials.json)", "No Claude Code sign-in found (%USERPROFILE%\\.claude\\.credentials.json)",
            "không tìm thấy tổ chức", "no organization found",
            "sessionKey hết hạn — dán lại sessionKey mới", "sessionKey expired — paste a new sessionKey",
            "claude.ai từ chối (403: {0}) — thử sessionKey mới", "claude.ai refused the request (403: {0}) — try a new sessionKey",
            "Chưa nhập sessionKey claude.ai", "No claude.ai sessionKey entered",
            "Chưa có nguồn dữ liệu: đăng nhập Claude Code hoặc nhập sessionKey claude.ai", "No data source yet: sign in to Claude Code or enter a claude.ai sessionKey",
            "Có thể dùng cách khác: Cài đặt → Dữ liệu → Nhập sessionKey claude.ai", "Another option: Settings → Data → enter a claude.ai sessionKey",
            "phản hồi làm mới token không hợp lệ", "invalid token refresh response",
            "Đã làm mới token nhưng không ghi lại được file đăng nhập ({0}). Có thể phải đăng nhập lại Claude Code", "The token was refreshed but the credentials file couldn't be saved ({0}). You may need to sign in to Claude Code again",
            "Refresh token Claude Code đã hết hạn — mở Claude Code và đăng nhập lại (/login)", "The Claude Code refresh token has expired — open Claude Code and sign in again (/login)",
            "Không tự làm mới được token Claude Code ({0}). Mở Claude Code để đăng nhập lại", "Couldn't refresh the Claude Code token ({0}). Open Claude Code to sign in again",
            "phản hồi không hợp lệ", "invalid response",
            "tài khoản không trả về giới hạn 5 giờ/tuần", "the account returned no 5-hour or weekly limits",
            "lỗi mạng ({0})", "network error ({0})",
            "phản hồi HTML (có thể bị chặn)", "HTML response (possibly blocked)",
            // ---- bảng cài đặt
            "Hiển thị", "Display",
            "Linh vật", "Mascot",
            "Trang trí", "Decorations",
            "Hiệu ứng", "Effects",
            "Mốc màu", "Color levels",
            "Dữ liệu", "Data",
            "Hệ thống", "System",
            "Phiên bản {0}  ·  Esc để quay lại", "Version {0}  ·  Esc to go back",
            "Thanh trên taskbar", "Taskbar bar",
            "Icon khay · phiên 5 giờ", "Tray icon · 5-hour session",
            "Icon khay · tuần", "Tray icon · weekly",
            "Đặt lại vị trí", "Reset position",
            "Đặt lại cỡ thanh", "Reset size",
            "Kéo giữa thanh để di chuyển. Kéo mép trái/phải, hoặc giữ Ctrl và lăn chuột trên thanh, để đổi cỡ. Luôn còn ít nhất một chỗ hiển thị.", "Drag the middle of the bar to move it. Drag its left or right edge, or hold Ctrl and scroll over it, to resize. At least one display always stays on.",
            "Hiện linh vật trước vòng 5 giờ", "Show mascot next to the 5-hour ring",
            "Xem thử", "Preview",
            "Đang chạy", "Working",
            "Ngủ", "Sleeping",
            "Đặt lại", "Reset",
            "Bấm vào linh vật để nó phản ứng.", "Click the mascot to see it react.",
            "Thỉnh thoảng đi dạo trên taskbar", "Take walks along the taskbar",
            "Đi dạo", "Walk",
            "Hôm nay: {0}", "Today: {0}",
            "Tự động", "Auto",
            "Tắt", "Off",
            "Hạt rơi quanh thanh taskbar", "Falling particles around the bar",
            "Chấm nhỏ ở góc: chủ đề của hôm nay. Tết và Trung thu tính theo âm lịch.", "Small corner dot: today's theme. Tet and Mid-Autumn follow the lunar calendar.",
            "Chuyển động khi số liệu đổi", "Animate when numbers change",
            "Chấm báo Claude Code đang chạy", "Dot while Claude Code is running",
            "Hiệu ứng khi giới hạn đặt lại", "Effect when a limit resets",
            "Số liệu đổi", "Numbers change",
            "Giới hạn đặt lại", "Limit resets",
            "Tự tắt chuyển động khi Windows tắt Animation effects (Settings → Accessibility → Visual effects).", "Motion turns off when Windows Animation effects are off (Settings → Accessibility → Visual effects).",
            "Mốc vàng · cam · đỏ (% đã dùng)", "Yellow · orange · red levels (% used)",
            "Từ mốc cam: số % đổi màu và có thông báo; tới mốc đỏ báo thêm một lần.", "From orange, the % changes color and you get a notification, then one more at red.",
            "Cập nhật mỗi", "Update every",
            "5 phút", "5 min",
            "10 phút", "10 min",
            "15 phút", "15 min",
            "30 phút", "30 min",
            "Nguồn dữ liệu", "Data source",
            "Tự làm mới token Claude Code", "Auto-refresh Claude Code token",
            "Đổi…", "Change…",
            "Nhập…", "Enter…",
            "Xóa", "Clear",
            "Khởi động cùng Windows", "Start with Windows",
            "Theo Windows", "Match Windows",
            "Chẩn đoán…", "Diagnostics…",
            "Thoát Claude Usage Tray", "Exit Claude Usage Tray",
            "Gỡ bỏ: tắt Khởi động cùng Windows → Thoát, rồi xóa thư mục app và %APPDATA%\\ClaudeUsageTray.", "To uninstall: turn off Start with Windows → Exit, then delete the app folder and %APPDATA%\\ClaudeUsageTray.",
            // ---- linh vật, chủ đề trang trí
            "Mèo", "Cat",
            "Gấu trúc", "Panda",
            "Sư tử", "Lion",
            "Cánh cụt", "Penguin",
            "Xuân", "Spring",
            "Hạ", "Summer",
            "Thu", "Autumn",
            "Đông", "Winter",
            "Tết", "Tet",
            "Trung thu", "Mid-Autumn",
            "Giáng sinh", "Christmas",
            "Năm mới", "New Year",
            "Mùa xuân", "Spring",
            "Mùa hạ", "Summer",
            "Mùa thu", "Autumn",
            "Mùa đông", "Winter",
            "Tết Nguyên Đán", "Lunar New Year (Tet)",
            "Valentine · 8/3 · 20/10", "Valentine's · Women's Day",
        };

        static readonly Dictionary<string, string> map = BuildMap();

        static Dictionary<string, string> BuildMap()
        {
            var m = new Dictionary<string, string>();
            for (int i = 0; i + 1 < En.Length; i += 2) m[En[i]] = En[i + 1];
            return m;
        }
    }
}
