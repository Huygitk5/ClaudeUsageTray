// Claude Usage Tray — hiển thị % giới hạn 5 giờ và giới hạn tuần của Claude ở khay hệ thống Windows.
//
// Nguồn dữ liệu (đều là endpoint KHÔNG chính thức, Anthropic có thể đổi bất cứ lúc nào):
//   1) Claude Code: đọc token OAuth trong %USERPROFILE%\.claude\.credentials.json
//      -> GET https://api.anthropic.com/api/oauth/usage
//   2) claude.ai: cookie "sessionKey" do bạn tự dán vào (lưu mã hóa DPAPI theo user Windows)
//      -> GET https://claude.ai/api/organizations/{org}/usage
// Ứng dụng chỉ ĐỌC token; riêng khi bật "Tự làm mới token" (mặc định bật) thì ghi token mới vào lại file đó,
// giống cách Claude Code làm. Không gửi dữ liệu đi đâu khác ngoài hai endpoint trên.
//
// Viết bằng C# 5 để build được bằng csc.exe có sẵn trong .NET Framework 4.x của Windows (xem build.cmd ở thư mục gốc).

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
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "Local\\ClaudeUsageTray_SingleInstance", out created))
            {
                if (!created) return; // đã có một bản đang chạy
                try { SetProcessDPIAware(); } catch { }
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
                GC.KeepAlive(mutex);
            }
        }
    }
}
