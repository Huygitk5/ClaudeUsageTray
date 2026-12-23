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
    // ------------------------------------------------------------------ dữ liệu
    public class UsageWindow
    {
        public string Key;
        public double? Percent;
        public DateTime? ResetsAt; // giờ địa phương
    }

    public class FetchResult
    {
        public bool Ok;
        public string Error;
        public bool RateLimited;
        public int RetryAfterSec;
        public string Source;
        public string OrgId;
        public UsageWindow FiveHour;
        public UsageWindow Week;
        public List<UsageWindow> Others = new List<UsageWindow>();
    }

    class HttpError : Exception
    {
        public int Status;
        public string Body;
        public int RetryAfterSec;
        public HttpError(int status, string body) : base("HTTP " + status) { Status = status; Body = body ?? ""; }

        // lấy error.message trong JSON lỗi của Anthropic nếu có
        public string ApiMessage
        {
            get
            {
                try
                {
                    var d = new JavaScriptSerializer().DeserializeObject(Body) as Dictionary<string, object>;
                    if (d != null)
                    {
                        object e;
                        if (d.TryGetValue("error", out e))
                        {
                            var ed = e as Dictionary<string, object>;
                            if (ed != null && ed.ContainsKey("message")) return Convert.ToString(ed["message"]);
                            if (e is string)
                            {
                                object desc;
                                if (d.TryGetValue("error_description", out desc)) return e + ": " + desc;
                                return (string)e;
                            }
                        }
                    }
                }
                catch { }
                string b = Body.Trim();
                if (b.StartsWith("<")) return L.T("phản hồi HTML (có thể bị chặn)");
                return b.Length > 160 ? b.Substring(0, 160) + "…" : b;
            }
        }
    }

    // thông tin đăng nhập Claude Code đọc từ .credentials.json
    class ClaudeCodeCreds
    {
        public string FilePath;
        public Dictionary<string, object> Root;
        public Dictionary<string, object> OAuth;
        public string AccessToken;
        public string RefreshToken;
        public long ExpiresAtMs;
        public string Scopes;
        public bool Expired { get { return ExpiresAtMs > 0 && UsageClient.NowMs() > ExpiresAtMs - 60000; } }
    }

    public class WinDto
    {
        public string Key { get; set; }
        public double? Pct { get; set; }
        public long ResetTicks { get; set; }
    }

    public class CacheDto
    {
        public string Source { get; set; }
        public long OkAtTicks { get; set; }
        public long RateUntilTicks { get; set; }
        public int BackoffMin { get; set; }
        public List<WinDto> Windows { get; set; }
    }
}
