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

[assembly: AssemblyTitle("Claude Usage Tray")]
[assembly: AssemblyProduct("Claude Usage Tray")]
[assembly: AssemblyVersion("1.18.0.0")]
[assembly: AssemblyFileVersion("1.18.0.0")]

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

    // ------------------------------------------------------------------ cấu hình
    public class Config
    {
        public int RefreshMinutes { get; set; }
        public string Source { get; set; }            // auto | claudecode | web
        public string SessionKeyProtected { get; set; }
        public int WarnPercent { get; set; }
        public bool ShowFiveHour { get; set; }
        public bool ShowWeek { get; set; }
        public bool FirstRunDone { get; set; }
        public bool AllowTokenRefresh { get; set; }
        public int ConfigVersion { get; set; }
        public bool ShowPill { get; set; }
        public int PillOffsetFromRight { get; set; }   // -1 = tự đặt cạnh khay hệ thống
        public int Step1 { get; set; }                 // mốc vàng
        public int Step2 { get; set; }                 // mốc cam
        public int Step3 { get; set; }                 // mốc đỏ
        public double PillScale { get; set; }          // 0.6 … 1.0 (1.0 = cỡ gốc, lớn nhất)
        public bool AnimateChanges { get; set; }       // số liệu đổi: vòng chạy mượt, số đếm, thanh lóe sáng
        public bool ShowActivity { get; set; }         // chấm báo Claude Code đang chạy
        public bool ResetEffect { get; set; }          // hiệu ứng khi giới hạn đặt lại
        public bool ShowMascot { get; set; }           // linh vật trước vòng 5 giờ
        public string MascotKind { get; set; }         // meo | husky | panda | lion | penguin
        public string DecorMode { get; set; }          // auto | off | tên một chủ đề (spring, tet, noel…)
        public bool DecorPill { get; set; }            // hạt rơi quanh thanh taskbar

        public Config()
        {
            RefreshMinutes = 10;
            Source = "auto";
            SessionKeyProtected = "";
            WarnPercent = 80;
            ShowFiveHour = true;
            ShowWeek = true;
            AllowTokenRefresh = true;
            ShowPill = true;
            ShowFiveHour = false;
            ShowWeek = false;
            PillOffsetFromRight = -1;
            Step1 = 50;
            Step2 = 75;
            Step3 = 90;
            PillScale = 1.0;
            AnimateChanges = true;
            ShowActivity = true;
            ResetEffect = true;
            ShowMascot = true;
            MascotKind = "meo";
            DecorMode = "auto";
            DecorPill = true;
            ConfigVersion = 9;
        }

        static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClaudeUsageTray"); }
        }
        static string FilePath { get { return Path.Combine(Dir, "config.json"); } }

        public static Config Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(FilePath, Encoding.UTF8));
                    if (c != null)
                    {
                        if (c.RefreshMinutes < 1) c.RefreshMinutes = 5;
                        if (string.IsNullOrEmpty(c.Source)) c.Source = "auto";
                        if (c.SessionKeyProtected == null) c.SessionKeyProtected = "";
                        if (c.ConfigVersion < 2) { c.AllowTokenRefresh = true; c.ConfigVersion = 2; }
                        if (c.ConfigVersion < 3)
                        {
                            c.ShowPill = true; c.ShowFiveHour = false; c.ShowWeek = false;
                            c.PillOffsetFromRight = -1; c.Step1 = 50; c.Step2 = 75; c.Step3 = 90;
                            c.ConfigVersion = 3;
                        }
                        if (c.ConfigVersion < 4) { if (c.RefreshMinutes <= 5) c.RefreshMinutes = 10; c.ConfigVersion = 4; }
                        if (c.ConfigVersion < 5) { c.PillScale = 1.0; c.ConfigVersion = 5; }
                        if (c.ConfigVersion < 6) { c.AnimateChanges = true; c.ShowActivity = true; c.ResetEffect = true; c.ConfigVersion = 6; }
                        if (c.ConfigVersion < 7) { c.ShowMascot = true; c.ConfigVersion = 7; }
                        if (c.ConfigVersion < 8) { c.MascotKind = "meo"; c.ConfigVersion = 8; }
                        if (string.IsNullOrEmpty(c.MascotKind)) c.MascotKind = "meo";
                        if (c.ConfigVersion < 9) { c.DecorMode = "auto"; c.DecorPill = true; c.ConfigVersion = 9; }
                        if (string.IsNullOrEmpty(c.DecorMode)) c.DecorMode = "auto";
                        if (c.PillScale < 0.6 || c.PillScale > 1.0) c.PillScale = 1.0;
                        if (c.RefreshMinutes < 5) c.RefreshMinutes = 5;
                        if (c.Step1 <= 0 || c.Step2 <= c.Step1 || c.Step3 <= c.Step2) { c.Step1 = 50; c.Step2 = 75; c.Step3 = 90; }
                        return c;
                    }
                }
            }
            catch { }
            return new Config();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this), Encoding.UTF8);
            }
            catch { }
        }

        public string GetSessionKey()
        {
            if (string.IsNullOrEmpty(SessionKeyProtected)) return null;
            try
            {
                var raw = ProtectedData.Unprotect(Convert.FromBase64String(SessionKeyProtected), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(raw);
            }
            catch { return null; }
        }

        public void SetSessionKey(string key)
        {
            if (string.IsNullOrEmpty(key)) { SessionKeyProtected = ""; return; }
            var enc = ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser);
            SessionKeyProtected = Convert.ToBase64String(enc);
        }
    }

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
                if (b.StartsWith("<")) return "phản hồi HTML (có thể bị chặn)";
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

    static class UsageClient
    {
        const string BrowserUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

        public static FetchResult Fetch(string source, string sessionKey, string cachedOrgId, bool allowRefresh)
        {
            var errors = new List<string>();
            bool rateLimited = false;
            int retryAfter = 0;

            if (source != "web")
            {
                ClaudeCodeCreds cc = ReadClaudeCodeCreds();
                if (cc != null)
                {
                    bool refreshed = false;
                    if (cc.Expired && allowRefresh && cc.RefreshToken != null)
                    {
                        string rerr = TryRefresh(cc);
                        if (rerr == null) refreshed = true; else errors.Add(rerr);
                    }
                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        try
                        {
                            var h = new Dictionary<string, string>();
                            h["Authorization"] = "Bearer " + cc.AccessToken;
                            h["anthropic-beta"] = "oauth-2025-04-20";
                            string json = Get("https://api.anthropic.com/api/oauth/usage", h, "ClaudeUsageTray/1.1", null);
                            var r = Parse(json);
                            r.Source = refreshed ? "Claude Code (đã tự làm mới token)" : "Claude Code";
                            return r;
                        }
                        catch (HttpError e)
                        {
                            string msg = e.ApiMessage;
                            if (e.Status == 401 && attempt == 0 && !refreshed && allowRefresh && cc.RefreshToken != null)
                            {
                                string rerr = TryRefresh(cc);
                                if (rerr == null) { refreshed = true; continue; }
                                errors.Add(rerr);
                            }
                            if (e.Status == 429) { rateLimited = true; retryAfter = Math.Max(retryAfter, e.RetryAfterSec); errors.Add("Claude Code: Anthropic tạm giới hạn tần suất (429)"); }
                            else if (msg.Contains("user:profile") || msg.Contains("scope"))
                                errors.Add("Token Claude Code thiếu quyền user:profile (thường do dùng 'claude setup-token'). Chạy claude → /logout → /login để đăng nhập lại");
                            else if (e.Status == 401)
                                errors.Add("Token Claude Code hết hạn/không hợp lệ (401: " + msg + "). Mở Claude Code để đăng nhập lại");
                            else
                                errors.Add("Claude Code: HTTP " + e.Status + " — " + msg);
                        }
                        catch (Exception e) { errors.Add("Claude Code: " + e.Message); }
                        break;
                    }
                }
                else if (source == "claudecode")
                {
                    errors.Add("Không thấy đăng nhập Claude Code (%USERPROFILE%\\.claude\\.credentials.json)");
                }
            }

            if (source != "claudecode")
            {
                if (!string.IsNullOrEmpty(sessionKey))
                {
                    try
                    {
                        var jar = new CookieContainer();
                        jar.Add(new Cookie("sessionKey", sessionKey, "/", ".claude.ai"));
                        var h = new Dictionary<string, string>();
                        string org = cachedOrgId;
                        if (string.IsNullOrEmpty(org))
                        {
                            string orgsJson = Get("https://claude.ai/api/organizations", h, BrowserUA, jar);
                            org = PickOrg(orgsJson);
                            if (org == null) throw new Exception("không tìm thấy tổ chức");
                        }
                        string json = Get("https://claude.ai/api/organizations/" + org + "/usage", h, BrowserUA, jar);
                        var r = Parse(json);
                        r.Source = "claude.ai";
                        r.OrgId = org;
                        return r;
                    }
                    catch (HttpError e)
                    {
                        if (e.Status == 429) { rateLimited = true; retryAfter = Math.Max(retryAfter, e.RetryAfterSec); }
                        if (e.Status == 401)
                            errors.Add("sessionKey hết hạn — dán lại sessionKey mới");
                        else if (e.Status == 403)
                            errors.Add("claude.ai từ chối (403: " + e.ApiMessage + ") — thử sessionKey mới");
                        else
                            errors.Add("claude.ai: HTTP " + e.Status + " — " + e.ApiMessage);
                    }
                    catch (Exception e) { errors.Add("claude.ai: " + e.Message); }
                }
                else if (source == "web")
                {
                    errors.Add("Chưa nhập sessionKey claude.ai");
                }
            }

            if (errors.Count == 0)
                errors.Add("Chưa có nguồn dữ liệu: đăng nhập Claude Code hoặc nhập sessionKey claude.ai");
            else if (source == "auto" && string.IsNullOrEmpty(sessionKey))
                errors.Add("Có thể dùng cách khác: menu Nguồn dữ liệu → Nhập sessionKey claude.ai");

            var fail = new FetchResult();
            fail.Ok = false;
            fail.RateLimited = rateLimited;
            fail.RetryAfterSec = retryAfter;
            fail.Error = string.Join(" | ", errors.ToArray());
            return fail;
        }

        public static long NowMs()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        public static List<string> CredentialPaths()
        {
            var list = new List<string>();
            string env = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            if (!string.IsNullOrEmpty(env)) list.Add(Path.Combine(env, ".credentials.json"));
            list.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", ".credentials.json"));
            return list;
        }

        public static ClaudeCodeCreds ReadClaudeCodeCreds()
        {
            foreach (var f in CredentialPaths())
            {
                try
                {
                    if (!File.Exists(f)) continue;
                    var root = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(f, Encoding.UTF8)) as Dictionary<string, object>;
                    if (root == null || !root.ContainsKey("claudeAiOauth")) continue;
                    var o = root["claudeAiOauth"] as Dictionary<string, object>;
                    if (o == null || !o.ContainsKey("accessToken")) continue;
                    var c = new ClaudeCodeCreds();
                    c.FilePath = f;
                    c.Root = root;
                    c.OAuth = o;
                    c.AccessToken = o["accessToken"] as string;
                    if (string.IsNullOrEmpty(c.AccessToken)) continue;
                    object v;
                    if (o.TryGetValue("refreshToken", out v)) c.RefreshToken = v as string;
                    if (o.TryGetValue("expiresAt", out v) && v != null)
                        try { c.ExpiresAtMs = Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { }
                    if (o.TryGetValue("scopes", out v) && v is object[])
                    {
                        var parts = new List<string>();
                        foreach (var x in (object[])v) parts.Add(Convert.ToString(x));
                        c.Scopes = string.Join(" ", parts.ToArray());
                    }
                    return c;
                }
                catch { }
            }
            return null;
        }

        const string ClientId = "9d1c250a-e61b-44d9-88ed-5944d1962f5e"; // client OAuth công khai của Claude Code

        // Làm mới access token bằng refresh token, rồi GHI LẠI vào .credentials.json
        // (bắt buộc, vì refresh token cũ sẽ hết hiệu lực — nếu không ghi lại Claude Code sẽ bị đăng xuất).
        // Trả về null nếu thành công, hoặc chuỗi lỗi.
        static string TryRefresh(ClaudeCodeCreds cc)
        {
            string[] urls = { "https://platform.claude.com/v1/oauth/token", "https://console.anthropic.com/v1/oauth/token" };
            string lastErr = null;
            foreach (var url in urls)
            {
                foreach (bool asJson in new[] { true, false })
                {
                    string body, ctype;
                    if (asJson)
                    {
                        var d = new Dictionary<string, object>();
                        d["grant_type"] = "refresh_token";
                        d["refresh_token"] = cc.RefreshToken;
                        d["client_id"] = ClientId;
                        body = new JavaScriptSerializer().Serialize(d);
                        ctype = "application/json";
                    }
                    else
                    {
                        body = "grant_type=refresh_token&refresh_token=" + Uri.EscapeDataString(cc.RefreshToken) + "&client_id=" + ClientId;
                        ctype = "application/x-www-form-urlencoded";
                    }
                    try
                    {
                        string resp = Post(url, body, ctype);
                        var r = new JavaScriptSerializer().DeserializeObject(resp) as Dictionary<string, object>;
                        if (r == null || !r.ContainsKey("access_token")) { lastErr = "phản hồi làm mới token không hợp lệ"; continue; }
                        string access = Convert.ToString(r["access_token"]);
                        string refresh = r.ContainsKey("refresh_token") ? Convert.ToString(r["refresh_token"]) : cc.RefreshToken;
                        long expiresIn = 3600;
                        if (r.ContainsKey("expires_in")) try { expiresIn = Convert.ToInt64(r["expires_in"], CultureInfo.InvariantCulture); } catch { }

                        cc.OAuth["accessToken"] = access;
                        cc.OAuth["refreshToken"] = refresh;
                        cc.OAuth["expiresAt"] = NowMs() + expiresIn * 1000;
                        cc.AccessToken = access;
                        cc.RefreshToken = refresh;
                        cc.ExpiresAtMs = NowMs() + expiresIn * 1000;
                        try
                        {
                            string tmp = cc.FilePath + ".tmp-usagetray";
                            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(cc.Root), new UTF8Encoding(false));
                            File.Copy(tmp, cc.FilePath, true);
                            File.Delete(tmp);
                        }
                        catch (Exception we)
                        {
                            return "Đã làm mới token nhưng không ghi lại được file đăng nhập (" + we.Message + "). Có thể phải đăng nhập lại Claude Code";
                        }
                        return null;
                    }
                    catch (HttpError e)
                    {
                        string m = e.ApiMessage;
                        lastErr = "HTTP " + e.Status + " — " + m;
                        if (m.Contains("invalid_grant"))
                            return "Refresh token Claude Code đã hết hạn — mở Claude Code và đăng nhập lại (/login)";
                        if (e.Status != 400 && e.Status != 404 && e.Status != 415) break; // lỗi khác: thử URL tiếp theo
                    }
                    catch (Exception e) { lastErr = e.Message; break; }
                }
            }
            return "Không tự làm mới được token Claude Code (" + lastErr + "). Mở Claude Code để đăng nhập lại";
        }

        static string PickOrg(string json)
        {
            var arr = new JavaScriptSerializer().DeserializeObject(json) as object[];
            if (arr == null || arr.Length == 0) return null;
            string first = null;
            foreach (var item in arr)
            {
                var d = item as Dictionary<string, object>;
                if (d == null || !d.ContainsKey("uuid")) continue;
                string id = d["uuid"] as string;
                if (first == null) first = id;
                object caps;
                if (d.TryGetValue("capabilities", out caps) && caps is object[])
                {
                    foreach (var c in (object[])caps)
                        if ("chat".Equals(c as string)) return id;
                }
            }
            return first;
        }

        static FetchResult Parse(string json)
        {
            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) throw new Exception("phản hồi không hợp lệ");
            var r = new FetchResult();
            r.Ok = true;
            foreach (var kv in root)
            {
                var w = ParseWindow(kv.Key, kv.Value);
                if (w == null) continue;
                if (kv.Key == "five_hour") r.FiveHour = w;
                else if (kv.Key == "seven_day") r.Week = w;
                else if (kv.Key.StartsWith("seven_day_")) r.Others.Add(w);
            }
            if (r.FiveHour == null && r.Week == null)
                throw new Exception("tài khoản không trả về giới hạn 5 giờ/tuần");
            return r;
        }

        static UsageWindow ParseWindow(string key, object v)
        {
            var d = v as Dictionary<string, object>;
            if (d == null) return null;
            object u;
            if (!d.TryGetValue("utilization", out u) || u == null) return null;
            var w = new UsageWindow();
            w.Key = key;
            try { w.Percent = Convert.ToDouble(u, CultureInfo.InvariantCulture); } catch { return null; }
            object ra;
            if (d.TryGetValue("resets_at", out ra) && ra is string)
            {
                DateTimeOffset dto;
                if (DateTimeOffset.TryParse((string)ra, CultureInfo.InvariantCulture, DateTimeStyles.None, out dto))
                    w.ResetsAt = dto.LocalDateTime;
            }
            return w;
        }

        static string Get(string url, Dictionary<string, string> headers, string ua, CookieContainer jar)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = 20000;
            req.ReadWriteTimeout = 20000;
            req.UserAgent = ua;
            req.Accept = "application/json";
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            if (jar != null) req.CookieContainer = jar;
            foreach (var kv in headers) req.Headers[kv.Key] = kv.Value;
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException ex)
            {
                throw Wrap(ex);
            }
        }

        static Exception Wrap(WebException ex)
        {
            var resp = ex.Response as HttpWebResponse;
            if (resp == null) return new Exception("lỗi mạng (" + ex.Status + ")");
            int code = (int)resp.StatusCode;
            string body = "";
            try
            {
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    body = sr.ReadToEnd();
            }
            catch { }
            int ra = 0;
            try { int.TryParse(resp.Headers["Retry-After"], out ra); } catch { }
            resp.Close();
            var he = new HttpError(code, body);
            he.RetryAfterSec = Math.Max(0, ra);
            return he;
        }

        static string Post(string url, string body, string contentType)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.Timeout = 20000;
            req.ReadWriteTimeout = 20000;
            req.UserAgent = "ClaudeUsageTray/1.1";
            req.Accept = "application/json";
            req.ContentType = contentType;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            byte[] data = Encoding.UTF8.GetBytes(body);
            req.ContentLength = data.Length;
            try
            {
                using (var rs = req.GetRequestStream()) rs.Write(data, 0, data.Length);
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException ex)
            {
                throw Wrap(ex);
            }
        }
    }

    // ------------------------------------------------------------------ màu theo mốc
    static class Palette
    {
        public static bool LightTaskbar()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    object v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        static Color Hex(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

        // 0 = màu gốc, 1 = vàng, 2 = cam, 3 = đỏ
        public static int LevelOf(double? pct, Config cfg)
        {
            if (!pct.HasValue) return 0;
            double p = pct.Value;
            if (p >= cfg.Step3) return 3;
            if (p >= cfg.Step2) return 2;
            if (p >= cfg.Step1) return 1;
            return 0;
        }

        public static Color Level(bool isWeek, double? pct, Config cfg, bool light, bool stale)
        {
            if (stale || !pct.HasValue) return light ? Hex(0x8A8A8A) : Hex(0x8F96A3);
            switch (LevelOf(pct, cfg))
            {
                case 3: return light ? Hex(0xD93030) : Hex(0xFF5A5A);
                case 2: return light ? Hex(0xDD6418) : Hex(0xFF8A3D);
                case 1: return light ? Hex(0xB38600) : Hex(0xF5C518);
                default: return isWeek ? (light ? Hex(0x2F6FE0) : Hex(0x5B9BFF)) : (light ? Hex(0x1E9E4A) : Hex(0x3FD174));
            }
        }

        public static Color Text(bool light) { return light ? Hex(0x1A1A1A) : Hex(0xF2F2F2); }
    }

    // ------------------------------------------------------------------ linh vật: mèo chibi (bản 1.8)
    // Vẽ hoàn toàn bằng GDI+ trong hệ tọa độ 100 x 90 đơn vị, nên nét ở mọi cỡ thanh và mọi DPI.
    public class MascotPose
    {
        public int Face;          // 0 vui, 1 hơi lo, 2 lo lắng, 3 kiệt sức, 4 thương (tim), 5 ngủ
        public bool Blink;        // đang chớp mắt
        public float PawL, PawR;  // độ nhấc chân (đơn vị), dùng khi gõ phím
        public float Tail;        // góc đuôi (độ), 0 = nghỉ
        public float Bob;         // nhấp nhô đầu (đơn vị), dùng khi ngủ thở
        public float Heart = -1;  // 0..1: tim bay lên; <0 = không có
        public float Zzz = -1;    // 0..1: chữ z bay lên; <0 = không có
        public bool Busy;         // Claude Code đang chạy: vệt gõ phím quanh chân
    }

    static class Mascot
    {
        public const float UnitW = 100f, UnitH = 90f;

        static readonly Color White = Color.FromArgb(255, 0xFA, 0xFA, 0xFC);
        static readonly Color Fur = Color.FromArgb(255, 0xA3, 0xA8, 0xB2);
        static readonly Color Stripe = Color.FromArgb(255, 0x7E, 0x84, 0x90);
        static readonly Color Line = Color.FromArgb(255, 0x47, 0x4C, 0x56);
        static readonly Color EarPink = Color.FromArgb(255, 0xF5, 0xAE, 0xBC);
        static readonly Color Blush = Color.FromArgb(150, 0xFF, 0x8F, 0xA6);
        static readonly Color Eye = Color.FromArgb(255, 0x2A, 0x2B, 0x33);
        static readonly Color Nose = Color.FromArgb(255, 0xF0, 0x86, 0x9C);
        static readonly Color Drop = Color.FromArgb(235, 0x8E, 0xC9, 0xFF);
        static readonly Color HeartRed = Color.FromArgb(255, 0xFF, 0x5C, 0x7A);

        // vẽ mèo với góc trên-trái tại (x, y), k = số pixel cho mỗi đơn vị
        public static void Draw(Graphics g, float x, float y, float k, MascotPose p, bool light)
        {
            var st = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(k, k);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float lw = 2.1f;                    // độ dày nét viền (đơn vị)
            float hb = p.Bob;                   // đầu nhấp nhô

            using (var line = new Pen(Line, lw))
            using (var white = new SolidBrush(White))
            using (var fur = new SolidBrush(Fur))
            {
                line.LineJoin = LineJoin.Round;
                line.StartCap = LineCap.Round;
                line.EndCap = LineCap.Round;

                // đuôi: xoay quanh gốc phía sau thân
                var tst = g.Save();
                g.TranslateTransform(26, 74);
                g.RotateTransform(-p.Tail);
                using (var tail = new GraphicsPath())
                {
                    tail.AddBezier(0, 0, -14, -2, -22, -12, -18, -26);
                    using (var outer = new Pen(Line, 9.5f + lw)) { outer.StartCap = LineCap.Round; outer.EndCap = LineCap.Round; g.DrawPath(outer, tail); }
                    using (var inner = new Pen(Fur, 9.5f)) { inner.StartCap = LineCap.Round; inner.EndCap = LineCap.Round; g.DrawPath(inner, tail); }
                }
                using (var sp = new Pen(Stripe, 2.4f)) { sp.StartCap = LineCap.Round; sp.EndCap = LineCap.Round;
                    g.DrawLine(sp, -11.5f, -2.5f, -12.5f, -7.5f);
                    g.DrawLine(sp, -17.5f, -9f, -20.5f, -12.5f); }
                g.Restore(tst);

                // thân nằm (ổ bánh mì)
                var body = new RectangleF(16, 58, 70, 32);
                g.FillEllipse(white, body);
                using (var bp = new GraphicsPath())
                {
                    bp.AddEllipse(body);
                    var cst = g.Save();
                    g.SetClip(bp, CombineMode.Intersect);
                    g.FillEllipse(fur, 12, 52, 34, 22);   // mảng xám trên lưng
                    g.Restore(cst);
                }
                g.DrawEllipse(line, body);

                // tai (sau đầu)
                DrawEar(g, line, fur, false, hb);
                DrawEar(g, line, fur, true, hb);

                // đầu to kiểu chibi
                var head = new RectangleF(18, 17 + hb, 68, 52);
                using (var hp = new GraphicsPath())
                {
                    hp.AddEllipse(head);
                    g.FillPath(white, hp);
                    var cst = g.Save();
                    g.SetClip(hp, CombineMode.Intersect);
                    g.FillEllipse(fur, 8, -10 + hb, 88, 46);   // "mũ" lông xám trên đỉnh đầu
                    g.FillEllipse(white, 41, 30 + hb, 22, 22); // vệt trắng giữa trán
                    using (var sp = new Pen(Stripe, 2.6f)) { sp.StartCap = LineCap.Round; sp.EndCap = LineCap.Round;
                        g.DrawLine(sp, 45, 19 + hb, 46.5f, 26 + hb);
                        g.DrawLine(sp, 52, 18 + hb, 52, 25 + hb);
                        g.DrawLine(sp, 59, 19 + hb, 57.5f, 26 + hb);
                        g.DrawLine(sp, 22, 33 + hb, 28, 34 + hb);
                        g.DrawLine(sp, 82, 33 + hb, 76, 34 + hb); }
                    g.Restore(cst);
                    g.DrawPath(line, hp);
                }

                DrawFace(g, p, hb);

                // hai chân trước thò ra
                DrawPaw(g, line, white, 38, 80 - p.PawL);
                DrawPaw(g, line, white, 64, 80 - p.PawR);
                if (p.Busy && (p.PawL > 0.5f || p.PawR > 0.5f))
                    using (var mp = new Pen(Color.FromArgb(200, light ? Line : White), 1.6f)) { mp.StartCap = LineCap.Round; mp.EndCap = LineCap.Round;
                        float px = p.PawL > p.PawR ? 38 : 64;
                        g.DrawLine(mp, px - 10, 83, px - 13, 81);
                        g.DrawLine(mp, px + 10, 83, px + 13, 81); }

                if (p.Heart >= 0) DrawHeart(g, p.Heart);
                if (p.Zzz >= 0) DrawZzz(g, p.Zzz, light);
            }
            g.Restore(st);
        }

        static void DrawEar(Graphics g, Pen line, Brush fur, bool right, float hb)
        {
            float m = right ? -1 : 1, c = 52;
            Func<float, float> X = v => c + m * (v - c);
            var outer = new PointF[] { new PointF(X(23), 30 + hb), new PointF(X(24), 4 + hb), new PointF(X(46), 20 + hb) };
            var inner = new PointF[] { new PointF(X(27.5f), 25 + hb), new PointF(X(28), 10.5f + hb), new PointF(X(40), 19.5f + hb) };
            using (var gp = new GraphicsPath()) { gp.AddPolygon(outer); g.FillPath(fur, gp); g.DrawPath(line, gp); }
            using (var pb = new SolidBrush(EarPink)) g.FillPolygon(pb, inner);
        }

        static void DrawPaw(Graphics g, Pen line, Brush white, float cx, float cy)
        {
            var r = new RectangleF(cx - 8, cy - 5.5f, 16, 11);
            g.FillEllipse(white, r);
            g.DrawEllipse(line, r);
            using (var tp = new Pen(Line, 1.5f)) { tp.StartCap = LineCap.Round; tp.EndCap = LineCap.Round;
                g.DrawLine(tp, cx - 2.6f, cy + 5, cx - 2.6f, cy + 2.2f);
                g.DrawLine(tp, cx + 2.6f, cy + 5, cx + 2.6f, cy + 2.2f); }
        }

        static void DrawFace(Graphics g, MascotPose p, float hb)
        {
            float ly = 45 + hb, lx = 39, rx = 65;
            int f = p.Face;

            // má hồng (đậm hơn khi được thương)
            using (var bb = new SolidBrush(f == 4 ? Color.FromArgb(200, Blush) : Blush))
            {
                g.FillEllipse(bb, 26, 50 + hb, 11, 6.5f);
                g.FillEllipse(bb, 67, 50 + hb, 11, 6.5f);
            }

            using (var ep = new Pen(Eye, 2.5f))
            using (var eb = new SolidBrush(Eye))
            {
                ep.StartCap = LineCap.Round; ep.EndCap = LineCap.Round; ep.LineJoin = LineJoin.Round;
                bool closed = p.Blink && f != 3 && f != 4 && f != 5;
                if (f == 4)
                {
                    HappyEye(g, ep, lx, ly); HappyEye(g, ep, rx, ly);           // ^ ^
                }
                else if (f == 5 || closed)
                {
                    SleepEye(g, ep, lx, ly); SleepEye(g, ep, rx, ly);           // ‿ ‿
                }
                else if (f == 3)
                {
                    g.DrawLines(ep, new[] { new PointF(lx - 3.5f, ly - 3.5f), new PointF(lx + 3, ly), new PointF(lx - 3.5f, ly + 3.5f) }); // >
                    g.DrawLines(ep, new[] { new PointF(rx + 3.5f, ly - 3.5f), new PointF(rx - 3, ly), new PointF(rx + 3.5f, ly + 3.5f) }); // <
                }
                else
                {
                    float w = f == 2 ? 6.4f : 7f, h = f == 2 ? 7.6f : 8.4f;
                    float look = f == 1 ? 1.2f : 0;                              // hơi lo: liếc sang bên
                    RoundEye(g, eb, lx + look, ly, w, h);
                    RoundEye(g, eb, rx + look, ly, w, h);
                }

                // lông mày khi lo lắng / hơi lo
                if (f == 2 || f == 1)
                {
                    float lift = f == 2 ? 2.2f : 1f;
                    using (var bp = new Pen(Eye, 1.8f)) { bp.StartCap = LineCap.Round; bp.EndCap = LineCap.Round;
                        g.DrawLine(bp, lx - 4.5f, ly - 7, lx + 3, ly - 7 - lift);
                        g.DrawLine(bp, rx + 4.5f, ly - 7, rx - 3, ly - 7 - lift); }
                }

                // mũi
                using (var nb = new SolidBrush(Nose))
                    g.FillPolygon(nb, new[] { new PointF(50.2f, 49.6f + hb), new PointF(53.8f, 49.6f + hb), new PointF(52, 51.6f + hb) });

                // miệng
                float my = 53 + hb;
                using (var mp = new Pen(Eye, 1.7f))
                {
                    mp.StartCap = LineCap.Round; mp.EndCap = LineCap.Round; mp.LineJoin = LineJoin.Round;
                    if (f == 0 || f == 4)
                    {
                        g.DrawArc(mp, 48, my - 2.4f, 4, 4, 10, 160);                // ω
                        g.DrawArc(mp, 52, my - 2.4f, 4, 4, 10, 160);
                    }
                    else if (f == 1) g.DrawLine(mp, 49.5f, my + 0.6f, 54.5f, my + 0.6f);
                    else if (f == 2) g.DrawLines(mp, new[] { new PointF(48.5f, my + 1.2f), new PointF(50.3f, my), new PointF(52, my + 1.2f), new PointF(53.7f, my), new PointF(55.5f, my + 1.2f) });
                    else if (f == 3)
                    {
                        g.FillEllipse(eb, 49.4f, my - 0.6f, 5.2f, 4.6f);           // há miệng mệt
                        using (var tb = new SolidBrush(Nose)) g.FillEllipse(tb, 50.6f, my + 1.8f, 2.8f, 1.8f);
                    }
                    else if (f == 5) g.DrawArc(mp, 50, my - 1.6f, 4, 3.2f, 20, 140);
                }
            }

            // mồ hôi / nước mắt
            if (f == 2 || f == 3) DrawDrop(g, 80, 30 + hb, f == 3 ? 1.15f : 1f);
            if (f == 3)
            {
                DrawDrop(g, lx - 1, ly + 7, 0.65f);
                DrawDrop(g, rx + 1, ly + 7, 0.65f);
            }
        }

        static void RoundEye(Graphics g, Brush eb, float cx, float cy, float w, float h)
        {
            g.FillEllipse(eb, cx - w / 2, cy - h / 2, w, h);
            using (var sb = new SolidBrush(Color.White))
            {
                g.FillEllipse(sb, cx - w / 2 + 1.1f, cy - h / 2 + 1.1f, 2.9f, 2.9f);
                g.FillEllipse(sb, cx + 0.6f, cy + 1.2f, 1.3f, 1.3f);
            }
        }

        static void HappyEye(Graphics g, Pen ep, float cx, float cy)
        {
            g.DrawBezier(ep, cx - 4, cy + 1.8f, cx - 2, cy - 3, cx + 2, cy - 3, cx + 4, cy + 1.8f);
        }

        static void SleepEye(Graphics g, Pen ep, float cx, float cy)
        {
            g.DrawBezier(ep, cx - 4, cy - 0.5f, cx - 2, cy + 2.8f, cx + 2, cy + 2.8f, cx + 4, cy - 0.5f);
        }

        static void DrawDrop(Graphics g, float cx, float cy, float sc)
        {
            using (var gp = new GraphicsPath())
            {
                gp.AddBezier(cx, cy - 5 * sc, cx + 1.5f * sc, cy - 2 * sc, cx + 3.2f * sc, cy, cx + 3.2f * sc, cy + 1.6f * sc);
                gp.AddArc(cx - 3.2f * sc, cy - 1.6f * sc, 6.4f * sc, 6.4f * sc, 0, 180);
                gp.AddBezier(cx - 3.2f * sc, cy + 1.6f * sc, cx - 3.2f * sc, cy, cx - 1.5f * sc, cy - 2 * sc, cx, cy - 5 * sc);
                using (var b = new SolidBrush(Drop)) g.FillPath(b, gp);
            }
        }

        // tim bay lên từ đỉnh đầu bên phải, to dần rồi mờ đi
        static void DrawHeart(Graphics g, float t)
        {
            float e = 1 - (1 - t) * (1 - t);
            float cx = 84 + 4 * e, cy = 22 - 16 * e;
            float sc = 0.6f + 0.55f * (float)Math.Min(1, t * 3);
            int a = (int)(255 * Math.Min(1, (1 - t) * 2.5));
            using (var gp = new GraphicsPath())
            {
                float r = 4.2f * sc;
                gp.AddArc(cx - 2 * r, cy - r, 2 * r, 2 * r, 150, 210);
                gp.AddArc(cx, cy - r, 2 * r, 2 * r, 180, 210);
                gp.AddLine(cx + 2 * r * 0.93f, cy + r * 0.5f, cx, cy + 2.4f * r);
                gp.CloseFigure();
                using (var b = new SolidBrush(Color.FromArgb(a, HeartRed))) g.FillPath(b, gp);
                using (var w = new Pen(Color.FromArgb(a, White), 1.4f)) g.DrawPath(w, gp);
            }
        }

        // "z Z" bay lên lệch phải, nối tiếp nhau
        static void DrawZzz(Graphics g, float t, bool light)
        {
            for (int i = 0; i < 2; i++)
            {
                float u = (t + i * 0.5f) % 1f;
                float sz = 5 + 3.5f * u + i * 1.5f;
                float cx = 87 + 7 * u, cy = 31 - 18 * u;
                int a = (int)(255 * Math.Min(1, Math.Min(u * 4, (1 - u) * 2.5)));
                float h = sz / 2;
                var pts = new[] { new PointF(cx - h, cy - h), new PointF(cx + h, cy - h), new PointF(cx - h, cy + h), new PointF(cx + h, cy + h) };
                // viền tối + nét sáng: đọc được cả trên taskbar lẫn trên cửa sổ sáng phía trên
                using (var edge = new Pen(Color.FromArgb(a * 3 / 4, Line), 4f))
                using (var pen = new Pen(Color.FromArgb(a, White), 1.9f))
                {
                    edge.StartCap = edge.EndCap = LineCap.Round; edge.LineJoin = LineJoin.Round;
                    pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    g.DrawLines(edge, pts);
                    g.DrawLines(pen, pts);
                }
            }
        }
    }

    // ------------------------------------------------------------------ bộ ảnh linh vật (bản 1.16)
    // Mỗi linh vật là một dải 9 ô ảnh PNG nền trong suốt, theo thứ tự: vui, hơi lo, lo lắng, kiệt sức,
    // ôm tim, ngủ, nháy mắt, gõ phím, vẫy đuôi. Mỗi ô cùng tỉ lệ 380 x 300, chân ở 290/300 chiều cao ô.
    // Lấy từ meo\<tên>.png cạnh file .exe (để thay hình không cần build lại), nếu không có thì dùng bản
    // nhúng sẵn trong .exe (build.cmd nhúng vào); không có cả hai thì dùng mèo vẽ bằng code.
    static class MascotSprites
    {
        public const int Count = 9;
        public const int Happy = 0, Uneasy = 1, Worried = 2, Exhausted = 3, Love = 4, Sleep = 5, Wink = 6, Typing = 7, Wag = 8;
        public const float AnchorY = 290f / 300f;
        public const float Aspect = 380f / 300f;

        public static readonly string[] Kinds = { "meo", "husky", "panda", "lion", "penguin" };
        public static readonly string[] KindNames = { "Mèo", "Husky", "Gấu trúc", "Sư tử", "Chim cánh cụt" };

        static string current = "meo";
        static readonly Dictionary<string, Bitmap> sheets = new Dictionary<string, Bitmap>();
        static readonly Dictionary<long, Bitmap> cache = new Dictionary<long, Bitmap>();

        public static string Current { get { return current; } }

        public static void SetCurrent(string kind)
        {
            if (string.IsNullOrEmpty(kind)) kind = "meo";
            if (kind == current) return;
            current = kind;
            foreach (var b in cache.Values) b.Dispose();
            cache.Clear();
        }

        // linh vật đang chọn; thiếu ảnh thì quay về mèo
        static Bitmap Sheet
        {
            get
            {
                var b = LoadSheet(current);
                if (b == null && current != "meo") b = LoadSheet("meo");
                return b;
            }
        }

        public static bool Available { get { return Sheet != null; } }
        public static bool Has(string kind) { return LoadSheet(kind) != null; }

        static readonly Dictionary<string, Bitmap> thumbs = new Dictionary<string, Bitmap>();

        // tư thế vui của một linh vật bất kỳ ở chiều cao h (ô chọn trong bảng cài đặt, bản 1.18)
        public static Bitmap Thumb(string kind, int h)
        {
            var sheet = LoadSheet(kind);
            if (sheet == null || h < 4) return null;
            string key = kind + "|" + h;
            Bitmap bmp;
            if (thumbs.TryGetValue(key, out bmp)) return bmp;
            float cw = sheet.Width / (float)Count;
            int w = Math.Max(1, (int)Math.Round(h * cw / sheet.Height));
            bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            using (var ia = new System.Drawing.Imaging.ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);
                g.DrawImage(sheet, new Rectangle(0, 0, w, h), Happy * cw, 0, cw, sheet.Height, GraphicsUnit.Pixel, ia);
            }
            thumbs[key] = bmp;
            return bmp;
        }

        static Bitmap LoadSheet(string kind)
        {
            Bitmap sheet;
            if (sheets.TryGetValue(kind, out sheet)) return sheet;
            sheet = null;
            try
            {
                // ảnh để cạnh .exe (đổi hình không cần build lại): assets\mascots\ (bản 1.18) hoặc meo\ (bản cũ)
                string dir = AppDomain.CurrentDomain.BaseDirectory;
                foreach (string file in new[] { Path.Combine(dir, "assets", "mascots", kind + ".png"), Path.Combine(dir, "meo", kind + ".png") })
                {
                    if (!File.Exists(file)) continue;
                    using (var fs = File.OpenRead(file))
                    using (var b = new Bitmap(fs))
                        sheet = new Bitmap(b);
                    break;
                }
                if (sheet == null)
                {
                    var rs = Assembly.GetExecutingAssembly().GetManifestResourceStream(kind + ".png");
                    if (rs != null)
                        using (rs)
                        using (var b = new Bitmap(rs))
                            sheet = new Bitmap(b);
                }
                if (sheet != null && (sheet.Width < Count * 8 || sheet.Height < 8)) { sheet.Dispose(); sheet = null; }
            }
            catch { sheet = null; }
            sheets[kind] = sheet;
            return sheet;
        }

        // ảnh của một tư thế ở chiều cao h pixel; thu nhỏ chất lượng cao một lần rồi giữ lại
        public static Bitmap Get(int pose, int h)
        {
            var sheet = Sheet;
            if (sheet == null || h < 4) return null;
            pose = Math.Max(0, Math.Min(Count - 1, pose));
            long key = (long)pose * 100000 + h;
            Bitmap bmp;
            if (cache.TryGetValue(key, out bmp)) return bmp;
            if (cache.Count > 60)
            {
                foreach (var b in cache.Values) b.Dispose();
                cache.Clear();
            }
            float cw = sheet.Width / (float)Count;
            int w = Math.Max(1, (int)Math.Round(h * cw / sheet.Height));
            bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            using (var ia = new System.Drawing.Imaging.ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);
                g.DrawImage(sheet, new Rectangle(0, 0, w, h), pose * cw, 0, cw, sheet.Height, GraphicsUnit.Pixel, ia);
            }
            cache[key] = bmp;
            return bmp;
        }
    }

    // ------------------------------------------------------------------ trang trí theo mùa và ngày lễ (bản 1.17)
    // Chủ đề tự chọn theo ngày (ngày lễ ưu tiên hơn mùa; Tết, Trung thu tính theo âm lịch), hoặc chọn tay.
    // Mỗi chủ đề: hạt rơi (bảng thông tin + quanh thanh), phụ kiện trên đầu linh vật, đồ cầm tay, góc bảng.
    class DecoShape
    {
        public GraphicsPath Path;
        public Color Fill, Stroke;
        public float Sw;
    }

    class DecoTheme
    {
        public string Key, Name;
        public Color Tint;
        public string[] Kinds;
        public Color[] Colors;
        public string Anim;                      // fall | rise | twinkle | burst
        public List<DecoShape> Acc, Side, Corner; // Acc: khung 100x70, đáy nón ở (50,55); Side: 60x84; Corner: 220x90
    }

    static class Decor
    {
        public static readonly string[] Keys = { "spring", "summer", "autumn", "winter", "tet", "trungthu", "noel", "newyear", "love", "halloween" };
        public static readonly string[] Names = { "Mùa xuân", "Mùa hạ", "Mùa thu", "Mùa đông", "Tết Nguyên Đán", "Trung thu", "Giáng sinh", "Năm mới", "Valentine · 8/3 · 20/10", "Halloween" };

        // ---- chọn chủ đề theo ngày
        static bool Lunar(DateTime d, out int month, out int day, out bool leap)
        {
            month = day = 0; leap = false;
            try
            {
                var c = new ChineseLunisolarCalendar();
                int y = c.GetYear(d), m = c.GetMonth(d), lm = c.GetLeapMonth(y);
                leap = lm > 0 && m == lm;
                if (lm > 0 && m >= lm) m -= 1;
                month = m; day = c.GetDayOfMonth(d);
                return true;
            }
            catch { return false; }
        }

        public static string AutoKey(DateTime d)
        {
            int lm, ld; bool leap;
            if (Lunar(d, out lm, out ld, out leap) && !leap)
            {
                if ((lm == 12 && ld >= 23) || (lm == 1 && ld <= 7)) return "tet";
                if (lm == 8 && ld >= 10 && ld <= 15) return "trungthu";
            }
            int m = d.Month, day = d.Day;
            if ((m == 12 && day == 31) || (m == 1 && day <= 2)) return "newyear";
            if (m == 12 && day >= 20 && day <= 26) return "noel";
            if ((m == 2 && (day == 13 || day == 14)) || (m == 3 && (day == 7 || day == 8)) || (m == 10 && (day == 19 || day == 20))) return "love";
            if (m == 10 && day >= 29) return "halloween";
            return m <= 3 ? "spring" : m <= 6 ? "summer" : m <= 9 ? "autumn" : "winter";
        }

        public static string NameOf(string key)
        {
            int i = Array.IndexOf(Keys, key);
            return i >= 0 ? Names[i] : key;
        }

        static string cacheKey;
        static DecoTheme cacheTheme;
        static readonly Dictionary<string, DecoTheme> themes = new Dictionary<string, DecoTheme>();

        // chủ đề đang dùng (null = tắt). Gọi được mỗi khung hình: chỉ tính lại khi đổi ngày hoặc đổi cài đặt.
        public static DecoTheme Current(Config cfg)
        {
            string mode = string.IsNullOrEmpty(cfg.DecorMode) ? "auto" : cfg.DecorMode;
            if (mode == "off") return null;
            string ck = mode + "|" + DateTime.Now.ToString("yyyyMMdd");
            if (ck == cacheKey) return cacheTheme;
            string key = mode == "auto" ? AutoKey(DateTime.Now) : mode;
            cacheKey = ck;
            cacheTheme = Get(key);
            return cacheTheme;
        }

        public static DecoTheme Get(string key)
        {
            DecoTheme t;
            if (themes.TryGetValue(key, out t)) return t;
            t = Build(key);
            themes[key] = t;
            return t;
        }

        // ---- hình vẽ
        static GraphicsPath NewPath() { var gp = new GraphicsPath(); gp.FillMode = FillMode.Winding; return gp; }

        // đọc đường dẫn kiểu SVG (chỉ toạ độ tuyệt đối: M L H V Q C Z)
        static GraphicsPath Svg(string d, GraphicsPath gp = null)
        {
            gp = gp ?? NewPath();
            var tok = System.Text.RegularExpressions.Regex.Matches(d, @"[MLHVQCZ]|-?\d*\.?\d+");
            int i = 0; char cmd = 'M'; float x = 0, y = 0, sx = 0, sy = 0;
            Func<float> num = () => float.Parse(tok[i++].Value, CultureInfo.InvariantCulture);
            while (i < tok.Count)
            {
                string v = tok[i].Value;
                if (char.IsLetter(v[0]))
                {
                    cmd = v[0]; i++;
                    if (cmd == 'Z') { gp.CloseFigure(); x = sx; y = sy; }
                    continue;
                }
                switch (cmd)
                {
                    case 'M': x = num(); y = num(); sx = x; sy = y; gp.StartFigure(); cmd = 'L'; break;
                    case 'L': { float nx = num(), ny = num(); gp.AddLine(x, y, nx, ny); x = nx; y = ny; break; }
                    case 'H': { float nx = num(); gp.AddLine(x, y, nx, y); x = nx; break; }
                    case 'V': { float ny = num(); gp.AddLine(x, y, x, ny); y = ny; break; }
                    case 'Q':
                        {
                            float qx = num(), qy = num(), nx = num(), ny = num();
                            gp.AddBezier(x, y, x + 2f / 3 * (qx - x), y + 2f / 3 * (qy - y), nx + 2f / 3 * (qx - nx), ny + 2f / 3 * (qy - ny), nx, ny);
                            x = nx; y = ny; break;
                        }
                    case 'C':
                        {
                            float x1 = num(), y1 = num(), x2 = num(), y2 = num(), nx = num(), ny = num();
                            gp.AddBezier(x, y, x1, y1, x2, y2, nx, ny); x = nx; y = ny; break;
                        }
                    default: i++; break;
                }
            }
            return gp;
        }

        static GraphicsPath Circ(float cx, float cy, float r, GraphicsPath gp = null)
        {
            gp = gp ?? NewPath();
            gp.AddEllipse(cx - r, cy - r, 2 * r, 2 * r);
            return gp;
        }

        static GraphicsPath Star(float cx, float cy, float R, float r, int n)
        {
            var pts = new PointF[n * 2];
            for (int i = 0; i < n * 2; i++)
            {
                double a = Math.PI * i / n - Math.PI / 2; float rr = i % 2 == 1 ? r : R;
                pts[i] = new PointF(cx + rr * (float)Math.Cos(a), cy + rr * (float)Math.Sin(a));
            }
            var gp = NewPath(); gp.AddPolygon(pts); return gp;
        }

        static GraphicsPath Flower(float cx, float cy, float r)
        {
            var gp = NewPath();
            for (int i = 0; i < 5; i++)
            {
                double a = Math.PI * 2 * i / 5 - Math.PI / 2;
                Circ(cx + r * (float)Math.Cos(a), cy + r * (float)Math.Sin(a), r * 0.62f, gp);
            }
            return gp;
        }

        static GraphicsPath Heart(float cx, float cy, float s)
        {
            var gp = NewPath();
            gp.AddBezier(cx, cy + 8 * s, cx - 14 * s, cy - 1 * s, cx - 7 * s, cy - 12 * s, cx, cy - 5 * s);
            gp.AddBezier(cx, cy - 5 * s, cx + 7 * s, cy - 12 * s, cx + 14 * s, cy - 1 * s, cx, cy + 8 * s);
            gp.CloseFigure();
            return gp;
        }

        static GraphicsPath Leaf(float cx, float cy, float s)
        {
            float[] p = { 0, -10, 2, -4, 8, -6, 5, -1, 10, 2, 3, 2, 0, 10, -3, 2, -10, 2, -5, -1, -8, -6, -2, -4 };
            var pts = new PointF[p.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(cx + p[2 * i] * s, cy + p[2 * i + 1] * s);
            var gp = NewPath(); gp.AddPolygon(pts); return gp;
        }

        static Color C(string hex, int alpha = 255)
        {
            int v = int.Parse(hex.TrimStart('#'), NumberStyles.HexNumber);
            return Color.FromArgb(alpha, (v >> 16) & 255, (v >> 8) & 255, v & 255);
        }

        static DecoShape P(GraphicsPath gp, string fill, string stroke = null, float sw = 0, double op = 1)
        {
            int a = (int)(255 * op);
            return new DecoShape { Path = gp, Fill = fill == null ? Color.Empty : C(fill, a), Stroke = stroke == null ? Color.Empty : C(stroke, a), Sw = sw };
        }

        static DecoShape P(string svg, string fill, string stroke = null, float sw = 0, double op = 1) { return P(Svg(svg), fill, stroke, sw, op); }

        static readonly Dictionary<string, GraphicsPath> shapes = new Dictionary<string, GraphicsPath>();

        // hình của hạt rơi, khung 24x24
        static GraphicsPath Shape(string kind)
        {
            GraphicsPath gp;
            if (shapes.TryGetValue(kind, out gp)) return gp;
            switch (kind)
            {
                case "petal": gp = Svg("M12 2C17 7 17 15 12 22C7 15 7 7 12 2Z"); break;
                case "blossom": gp = Flower(12, 12, 6); break;
                case "sparkle": gp = Svg("M12 1C13 8 16 11 23 12C16 13 13 16 12 23C11 16 8 13 1 12C8 11 11 8 12 1Z"); break;
                case "leaf": gp = Leaf(12, 12, 1.05f); break;
                case "snow": gp = Star(12, 12, 10, 3.2f, 6); break;
                case "envelope": gp = Svg("M5 3H19V21H5Z"); break;
                case "lantern": gp = Svg("M7 6Q12 2 17 6L18 17Q12 22 6 17Z"); break;
                case "heart": gp = Heart(12, 12, 1); break;
                case "bat": gp = Svg("M12 9C10 6 7 7 6 9C4 8 2 9 1 11C3 11 4 12 4 14C6 12 8 13 9 15C10 13 11 13 12 14C13 13 14 13 15 15C16 13 18 12 20 14C20 12 21 11 23 11C22 9 20 8 18 9C17 7 14 6 12 9Z"); break;
                case "pumpkin": gp = Svg("M12 7C18 6 22 10 22 15C22 20 17 22 12 22C7 22 2 20 2 15C2 10 6 6 12 7Z"); Svg("M11 7L12 3L14 3L13 7Z", gp); break;
                case "burst": gp = Star(12, 12, 11, 2.2f, 8); break;
                case "star": gp = Star(12, 12, 10, 4.2f, 5); break;
                default: gp = Circ(12, 12, 6); break;
            }
            shapes[kind] = gp;
            return gp;
        }

        static DecoTheme T(string key, string tint, string anim, string[] kinds, string[] colors)
        {
            var t = new DecoTheme { Key = key, Name = NameOf(key), Tint = C(tint), Anim = anim, Kinds = kinds };
            t.Colors = new Color[colors.Length];
            for (int i = 0; i < colors.Length; i++) t.Colors[i] = C(colors[i]);
            t.Acc = new List<DecoShape>(); t.Side = new List<DecoShape>(); t.Corner = new List<DecoShape>();
            return t;
        }

        static DecoTheme Build(string key)
        {
            DecoTheme t;
            switch (key)
            {
                case "spring":
                    t = T(key, "#F7A8C4", "fall", new[] { "petal", "petal", "blossom" }, new[] { "#F7A8C4", "#FFD1E1", "#F48FB1" });
                    t.Acc.Add(P("M10 54Q50 34 90 54", null, "#6BA368", 3));
                    t.Acc.Add(P(Flower(18, 50, 5.5f), "#F7A8C4")); t.Acc.Add(P(Flower(34, 44, 6), "#FFD1E1")); t.Acc.Add(P(Flower(50, 41, 6.5f), "#F48FB1"));
                    t.Acc.Add(P(Flower(66, 44, 6), "#FFD1E1")); t.Acc.Add(P(Flower(82, 50, 5.5f), "#F7A8C4"));
                    { var c = Circ(18, 50, 2); Circ(34, 44, 2, c); Circ(50, 41, 2.2f, c); Circ(66, 44, 2, c); Circ(82, 50, 2, c); t.Acc.Add(P(c, "#FFD166")); }
                    t.Corner.Add(P("M222 4Q170 12 130 36Q108 50 76 48", null, "#7A4E2D", 4)); t.Corner.Add(P("M150 24Q160 40 172 44", null, "#7A4E2D", 3));
                    foreach (var f in new[] { new[] { 100f, 46, 6 }, new[] { 136f, 34, 6.5f }, new[] { 172f, 44, 5.5f }, new[] { 186f, 14, 6 } })
                    { t.Corner.Add(P(Flower(f[0], f[1], f[2]), "#F7A8C4")); t.Corner.Add(P(Circ(f[0], f[1], 2), "#FFD166")); }
                    break;
                case "summer":
                    t = T(key, "#FFD166", "twinkle", new[] { "sparkle", "sparkle", "dot" }, new[] { "#FFE08A", "#FFD166", "#FFF3C4" });
                    t.Acc.Add(P("M4 54Q50 66 96 54Q50 44 4 54Z", "#E9C46A", "#B5892F", 1.5f));
                    t.Acc.Add(P("M26 53Q26 22 50 22Q74 22 74 53Z", "#F2D27A", "#B5892F", 1.5f));
                    t.Acc.Add(P("M27 46Q50 41 73 46L74 52Q50 48 26 52Z", "#E63946"));
                    t.Corner.Add(P(Circ(212, 6, 34), "#FFD166", null, 0, 0.9));
                    t.Corner.Add(P("M160 10L140 8M166 32L148 42M186 46L180 64M212 50L214 70", null, "#FFD166", 3, 0.8));
                    break;
                case "autumn":
                    t = T(key, "#F2A541", "fall", new[] { "leaf" }, new[] { "#E07A3F", "#C8553D", "#F2A541" });
                    t.Acc.Add(P(Leaf(74, 30, 2.1f), "#E07A3F", "#9C3D16", 1.2f)); t.Acc.Add(P("M74 52L76 62", null, "#7A4E2D", 2.4f));
                    t.Corner.Add(P(Leaf(150, 20, 1.6f), "#E07A3F", "#9C3D16", 1)); t.Corner.Add(P(Leaf(186, 44, 2), "#C8553D", "#7A2E1C", 1)); t.Corner.Add(P(Leaf(204, 14, 1.4f), "#F2A541", "#B5701C", 1));
                    break;
                case "winter":
                    t = T(key, "#A9CCFF", "fall", new[] { "snow", "dot", "snow" }, new[] { "#FFFFFF", "#DDEBFF", "#C8DCFF" });
                    t.Acc.Add(P("M18 56Q18 14 50 14Q82 14 82 56Z", "#3A86FF", "#1F4FA8", 1.5f));
                    t.Acc.Add(P("M14 50H86V62H14Z", "#DDEBFF", "#9DB7E0", 1.2f)); t.Acc.Add(P(Circ(50, 12, 8), "#FFFFFF", "#C8DCFF", 1));
                    t.Corner.Add(P("M0 0H220V8Q206 18 192 9Q178 20 160 9Q144 18 128 9Q112 17 96 8Q80 16 64 8Q48 16 32 8Q16 16 0 8Z", "#F4F8FF", "#C8DCFF", 1));
                    break;
                case "tet":
                    t = T(key, "#FF5A5F", "fall", new[] { "blossom", "envelope", "blossom", "petal" }, new[] { "#FFC300", "#E63946", "#FFD60A", "#F7A8C4" });
                    t.Acc.Add(P(Flower(76, 30, 8), "#FFC300", "#C98A00", 1)); t.Acc.Add(P(Circ(76, 30, 3.2f), "#E76F00"));
                    t.Acc.Add(P(Flower(90, 46, 5.5f), "#FFD60A", "#C98A00", 1)); t.Acc.Add(P(Circ(90, 46, 2.2f), "#E76F00"));
                    t.Side.Add(P("M10 34H46V82H10Z", "#E63946", "#8E1020", 1.8f)); t.Side.Add(P("M10 34L28 50L46 34", null, "#8E1020", 1.6f));
                    t.Side.Add(P(Circ(28, 60, 7), "#FFD166", "#C98A00", 1)); t.Side.Add(P("M25 60H31M28 57V63", null, "#C98A00", 1.4f));
                    t.Corner.Add(P("M150 0V14M190 0V22", null, "#C98A00", 2));
                    t.Corner.Add(P("M138 22Q150 12 162 22L162 40Q150 50 138 40Z", "#E63946", "#8E1020", 1.5f));
                    t.Corner.Add(P("M178 30Q190 20 202 30L202 48Q190 58 178 48Z", "#E63946", "#8E1020", 1.5f));
                    t.Corner.Add(P("M144 16H156V20H144ZM184 24H196V28H184ZM148 46H152V58H148ZM188 54H192V66H188Z", "#FFD166"));
                    break;
                case "trungthu":
                    t = T(key, "#F4A261", "rise", new[] { "lantern", "star", "lantern" }, new[] { "#E63946", "#FFD166", "#F4A261" });
                    t.Side.Add(P("M8 84L30 34", null, "#7A4E2D", 3)); t.Side.Add(P(Star(34, 26, 22, 9.5f, 5), "#E63946", "#FFD166", 2.2f));
                    t.Side.Add(P(Circ(34, 26, 5), "#FFD166")); t.Side.Add(P("M34 48L32 60M38 47L40 58", null, "#FFD166", 1.6f));
                    t.Corner.Add(P(Circ(184, 34, 26), "#FFE8A3", null, 0, 0.95));
                    { var c = Circ(174, 28, 4); Circ(192, 42, 3, c); t.Corner.Add(P(c, "#F2D27A", null, 0, 0.7)); }
                    t.Corner.Add(P("M130 62Q140 50 156 56Q166 46 180 56Q196 54 196 64Z", "#3A3550", null, 0, 0.9));
                    break;
                case "noel":
                    t = T(key, "#E5383B", "fall", new[] { "snow", "dot", "sparkle" }, new[] { "#FFFFFF", "#DDEBFF", "#FFD166" });
                    t.Acc.Add(P("M14 54Q28 8 72 14Q86 18 90 34L84 37Q80 26 70 26Q60 28 84 54Z", "#D7263D", "#8E1020", 1.5f));
                    t.Acc.Add(P("M8 50Q50 40 92 50L92 62Q50 52 8 62Z", "#FFFFFF", "#D9D9D9", 1)); t.Acc.Add(P(Circ(88, 38, 7), "#FFFFFF", "#D9D9D9", 1));
                    t.Corner.Add(P("M0 6Q55 30 110 8Q165 30 222 6", null, "#2E7D32", 2));
                    { string[] bc = { "#FF5A5F", "#FFD166", "#7BDFF2", "#8BE28B", "#FF5A5F", "#FFD166" }; float[] bx = { 28, 62, 96, 132, 166, 200 }, by = { 15, 19, 11, 15, 19, 11 };
                      for (int i = 0; i < 6; i++) t.Corner.Add(P(Circ(bx[i], by[i], 4.5f), bc[i])); }
                    break;
                case "newyear":
                    t = T(key, "#B79CFF", "burst", new[] { "burst", "sparkle", "burst" }, new[] { "#FFD166", "#FF6B9A", "#7BDFF2", "#B79CFF" });
                    t.Acc.Add(P("M36 58L56 4L74 58Z", "#8E7DFF", "#4B3CC4", 1.5f));
                    t.Acc.Add(P("M44 36L66 40M40 48L70 52M50 20L62 24", null, "#FFD166", 3)); t.Acc.Add(P(Circ(56, 5, 6), "#FFD166", "#C98A00", 1));
                    t.Corner.Add(P(Star(176, 30, 24, 3, 10), "#FFD166", null, 0, 0.9)); t.Corner.Add(P(Star(116, 20, 16, 2.4f, 8), "#FF6B9A", null, 0, 0.85));
                    t.Corner.Add(P(Star(206, 66, 12, 2, 8), "#7BDFF2", null, 0, 0.85));
                    break;
                case "love":
                    t = T(key, "#FF6B9A", "rise", new[] { "heart", "heart", "sparkle" }, new[] { "#FF6B9A", "#FF8FB1", "#FFC2D4" });
                    t.Acc.Add(P("M14 56Q50 30 86 56", null, "#FF6B9A", 3)); t.Acc.Add(P("M36 42L32 22M64 42L68 22", null, "#FF6B9A", 2));
                    t.Acc.Add(P(Heart(32, 16, 1), "#FF6B9A", "#C2185B", 1)); t.Acc.Add(P(Heart(68, 16, 1), "#FF6B9A", "#C2185B", 1));
                    t.Corner.Add(P(Heart(160, 26, 1.4f), "#FF6B9A")); t.Corner.Add(P(Heart(196, 46, 1.1f), "#FF8FB1"));
                    t.Corner.Add(P(Heart(126, 12, 0.8f), "#FFC2D4")); t.Corner.Add(P(Circ(204, 12, 7), "#E63946", "#8E1020", 1));
                    break;
                case "halloween":
                    t = T(key, "#F28C28", "fall", new[] { "bat", "pumpkin", "bat" }, new[] { "#3D2A5C", "#F28C28", "#2B2140" });
                    t.Acc.Add(P("M2 56Q50 68 98 56Q50 46 2 56Z", "#3D2A5C", "#1E1430", 1.5f));
                    t.Acc.Add(P("M28 54Q40 30 44 4Q60 22 74 54Z", "#4B3470", "#1E1430", 1.5f));
                    t.Acc.Add(P("M30 47Q52 43 72 47L73 52Q52 48 29 52Z", "#F28C28"));
                    t.Corner.Add(P("M222 0L140 0M222 0L150 40M222 0L190 70M222 0L222 80", null, "#C9C2D8", 1.2f, 0.7));
                    t.Corner.Add(P("M196 0Q192 12 204 18Q212 26 222 24M168 0Q164 22 186 34Q200 44 222 48M150 0Q144 34 176 52Q196 64 222 66", null, "#C9C2D8", 1.2f, 0.7));
                    t.Corner.Add(P("M186 0V30", null, "#C9C2D8", 1)); t.Corner.Add(P(Circ(186, 34, 5), "#2B2140"));
                    break;
                default:
                    return Build("spring");
            }
            return t;
        }

        public static void DrawShapes(Graphics g, List<DecoShape> list)
        {
            foreach (var sh in list)
            {
                if (sh.Fill != Color.Empty)
                    using (var b = new SolidBrush(sh.Fill)) g.FillPath(b, sh.Path);
                if (sh.Stroke != Color.Empty && sh.Sw > 0)
                    using (var p = new Pen(sh.Stroke, sh.Sw))
                    {
                        p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                        g.DrawPath(p, sh.Path);
                    }
            }
        }

        // góc bảng: khung 220x90, vẽ rộng w px, mép phải tại x
        public static void DrawCorner(Graphics g, DecoTheme t, float right, float top, float w)
        {
            if (t == null || t.Corner.Count == 0) return;
            var st = g.Save();
            float k = w / 220f;
            g.TranslateTransform(right - w, top);
            g.ScaleTransform(k, k);
            DrawShapes(g, t.Corner);
            g.Restore(st);
        }

        // hạt rơi trong vùng area; time tính bằng giây; motion=false thì đứng yên
        public static void DrawParticles(Graphics g, DecoTheme t, RectangleF area, double time, int count, float size, bool motion, int alpha = 230)
        {
            if (t == null) return;
            for (int i = 0; i < count; i++)
            {
                string kind = t.Kinds[i % t.Kinds.Length];
                Color col = t.Colors[i % t.Colors.Length];
                float sz = size * (11 + (i * 7) % 9) / 24f;
                double fx = ((i * 37 + 5) % 96) / 100.0, fy = ((i * 53 + 11) % 88) / 100.0;
                double dur = 6 + (i % 4) * 1.3, ph = i * 0.73;
                double tt = motion ? time : 0;
                float x, y, rot = 0, sc = 1; double a = 1;
                switch (t.Anim)
                {
                    case "rise":
                        {
                            double p = ((tt + ph) / dur + fy) % 1;
                            y = (float)(area.Bottom + sz - p * (area.Height + 2 * sz));
                            x = (float)(area.Left + fx * area.Width + 6 * Math.Sin(p * 6.28 * 1.5 + i));
                            rot = (float)(12 * Math.Sin(p * 6.28 + i));
                            break;
                        }
                    case "twinkle":
                        {
                            double d2 = 1.6 + (i % 3) * 0.5, p = ((tt + ph) / d2) % 1;
                            x = (float)(area.Left + fx * area.Width); y = (float)(area.Top + fy * area.Height);
                            double w = 0.5 - 0.5 * Math.Cos(p * 2 * Math.PI);
                            sc = (float)(0.45 + 0.7 * w); a = 0.35 + 0.65 * w;
                            break;
                        }
                    case "burst":
                        {
                            double d2 = 1.6 + (i % 3) * 0.5, p = ((tt + ph) / d2) % 1;
                            x = (float)(area.Left + fx * area.Width); y = (float)(area.Top + fy * area.Height);
                            if (!motion) { sc = 1; a = 1; break; }
                            sc = (float)(0.2 + 1.5 * p); a = p < 0.25 ? p / 0.25 : 1 - (p - 0.25) / 0.75;
                            break;
                        }
                    default:
                        {
                            double p = ((tt + ph) / dur + fy) % 1;
                            y = (float)(area.Top - sz + p * (area.Height + 2 * sz));
                            x = (float)(area.Left + fx * area.Width + 10 * Math.Sin(p * 6.28 + i));
                            rot = (float)(p * 320);
                            break;
                        }
                }
                int al = (int)(alpha * Math.Max(0, Math.Min(1, a)));
                if (al <= 2) continue;
                var st = g.Save();
                g.TranslateTransform(x, y);
                if (rot != 0) g.RotateTransform(rot);
                float k = sz * sc / 24f;
                g.ScaleTransform(k, k);
                g.TranslateTransform(-12, -12);
                var gp = Shape(kind);
                using (var b = new SolidBrush(Color.FromArgb(al, col))) g.FillPath(b, gp);
                if (kind != "snow" && kind != "dot")
                    using (var pn = new Pen(Color.FromArgb(al / 4, 0, 0, 0), 1.2f)) g.DrawPath(pn, gp);
                g.Restore(st);
            }
        }

        // ---- vị trí đầu của từng linh vật ở 9 tư thế (đo trên ô 228x180): hai đỉnh tai (hoặc hai vai đầu)
        class Anchor
        {
            public float Sink; public float[,] Head, Side;
            public Anchor(float sink, float[,] head, float[,] side) { Sink = sink; Head = head; Side = side; }
        }

        static readonly Dictionary<string, Anchor> anchors = new Dictionary<string, Anchor>
        {
            { "meo", new Anchor(0.18f, new float[,] { {112f, 26f, 200f, 48f}, {40f, 70f, 145f, 32f}, {100f, 47f, 190f, 86f}, {10f, 98f, 125f, 58f}, {48f, 57f, 125f, 12f}, {45f, 86f, 140f, 80f}, {45f, 55f, 140f, 30f}, {60f, 28f, 155f, 25f}, {60f, 30f, 125f, 18f} }, new float[,] { {0.8349f, 0.9556f}, {0.7977f, 0.9556f}, {0.8079f, 0.9556f}, {0.8868f, 0.9556f}, {0.7889f, 0.9556f}, {0.7686f, 0.9556f}, {0.774f, 0.9556f}, {0.76f, 0.9556f}, {0.7502f, 0.9556f} }) },
            { "husky", new Anchor(0.15f, new float[,] { {112f, 18f, 175f, 28f}, {80f, 12f, 140f, 28f}, {75f, 90f, 135f, 80f}, {75f, 92f, 130f, 80f}, {95f, 22f, 160f, 35f}, {55f, 82f, 137f, 82f}, {75f, 38f, 150f, 45f}, {70f, 18f, 150f, 18f}, {55f, 40f, 110f, 28f} }, new float[,] { {0.786f, 0.9667f}, {0.7314f, 0.9667f}, {0.7042f, 0.9667f}, {0.7042f, 0.9667f}, {0.8123f, 0.9611f}, {0.7754f, 0.9667f}, {0.7556f, 0.9667f}, {0.72f, 0.9611f}, {0.68f, 0.9611f} }) },
            { "panda", new Anchor(0.15f, new float[,] { {95f, 45f, 175f, 52f}, {85f, 62f, 150f, 62f}, {65f, 105f, 150f, 102f}, {65f, 108f, 140f, 100f}, {90f, 45f, 170f, 48f}, {52f, 110f, 128f, 96f}, {80f, 62f, 150f, 62f}, {55f, 40f, 160f, 38f}, {60f, 60f, 125f, 45f} }, new float[,] { {0.7877f, 0.9611f}, {0.6993f, 0.9611f}, {0.7458f, 0.9611f}, {0.7458f, 0.9611f}, {0.7651f, 0.9667f}, {0.733f, 0.9611f}, {0.7621f, 0.9667f}, {0.7186f, 0.9611f}, {0.6814f, 0.9667f} }) },
            { "lion", new Anchor(0.05f, new float[,] { {88f, 28f, 168f, 30f}, {85f, 42f, 165f, 45f}, {60f, 82f, 140f, 80f}, {65f, 82f, 145f, 80f}, {75f, 32f, 155f, 28f}, {62f, 84f, 150f, 80f}, {65f, 42f, 145f, 42f}, {65f, 30f, 150f, 28f}, {75f, 45f, 150f, 45f} }, new float[,] { {0.7881f, 0.9611f}, {0.7482f, 0.9611f}, {0.7532f, 0.9667f}, {0.7532f, 0.9667f}, {0.7716f, 0.9667f}, {0.7579f, 0.9667f}, {0.7186f, 0.9667f}, {0.7358f, 0.9611f}, {0.717f, 0.9611f} }) },
            { "penguin", new Anchor(0.08f, new float[,] { {75f, 50f, 150f, 48f}, {75f, 62f, 145f, 62f}, {60f, 98f, 130f, 92f}, {65f, 98f, 135f, 92f}, {75f, 52f, 150f, 52f}, {62f, 100f, 150f, 94f}, {60f, 68f, 130f, 66f}, {60f, 42f, 145f, 40f}, {80f, 52f, 145f, 48f} }, new float[,] { {0.7574f, 0.9667f}, {0.6953f, 0.9667f}, {0.7304f, 0.9667f}, {0.7304f, 0.9667f}, {0.7186f, 0.9667f}, {0.7295f, 0.9667f}, {0.7074f, 0.9667f}, {0.6818f, 0.9611f}, {0.7225f, 0.9611f} }) },
        };

        // vẽ phụ kiện lên linh vật: (ox, oy) là góc trên-trái ô ảnh, w x h là cỡ ô đang vẽ
        public static void DrawOnMascot(Graphics g, DecoTheme t, int pose, float ox, float oy, float w, float h)
        {
            if (t == null) return;
            Anchor an;
            if (!anchors.TryGetValue(MascotSprites.Current, out an) && !anchors.TryGetValue("meo", out an)) return;
            pose = Math.Max(0, Math.Min(8, pose));
            float sx = w / 228f, sy = h / 180f;
            if (t.Acc.Count > 0)
            {
                float x1 = ox + an.Head[pose, 0] * sx, y1 = oy + an.Head[pose, 1] * sy, x2 = ox + an.Head[pose, 2] * sx, y2 = oy + an.Head[pose, 3] * sy;
                float dx = x2 - x1, dy = y2 - y1, span = (float)Math.Sqrt(dx * dx + dy * dy);
                if (span < 1) return;
                float nx = -dy / span, ny = dx / span;
                float cx = (x1 + x2) / 2 + nx * span * an.Sink, cy = (y1 + y2) / 2 + ny * span * an.Sink;
                float hatW = Math.Min(span * 1.05f, w * 0.5f);
                var st = g.Save();
                g.TranslateTransform(cx, cy);
                g.RotateTransform((float)(Math.Atan2(dy, dx) * 180 / Math.PI));
                float k = hatW / 100f;
                g.ScaleTransform(k, k);
                g.TranslateTransform(-50, -55);
                DrawShapes(g, t.Acc);
                g.Restore(st);
            }
            if (t.Side.Count > 0)
            {
                float k = h * 0.33f / 84f;
                float bx = ox + an.Side[pose, 0] * w, by = oy + an.Side[pose, 1] * h;
                var st = g.Save();
                g.TranslateTransform(bx - 20 * k, by - 84 * k);
                g.ScaleTransform(k, k);
                DrawShapes(g, t.Side);
                g.Restore(st);
            }
        }
    }

    // ------------------------------------------------------------------ Claude Code đang chạy?
    // Claude Code ghi mỗi tin nhắn vào %USERPROFILE%\.claude\projects\<project>\<phiên>.jsonl.
    // File .jsonl vừa được ghi = Claude đang làm việc. Chỉ nghe sự kiện của Windows, không đọc nội dung file.
    class ActivityWatcher : IDisposable
    {
        FileSystemWatcher fsw;
        long lastUtcTicks;
        volatile bool broken;
        DateTime nextTry = DateTime.MinValue;

        static string ProjectsDir()
        {
            string env = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            string root = !string.IsNullOrEmpty(env)
                ? env.Split(',')[0].Trim()
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
            return Path.Combine(root, "projects");
        }

        void TryStart()
        {
            if (fsw != null && broken) { Stop(); broken = false; nextTry = DateTime.MinValue; }
            if (fsw != null || DateTime.UtcNow < nextTry) return;
            nextTry = DateTime.UtcNow.AddSeconds(60); // chưa cài Claude Code: thử lại sau 1 phút
            try
            {
                string dir = ProjectsDir();
                if (!Directory.Exists(dir)) return;
                var w = new FileSystemWatcher(dir, "*.jsonl");
                w.IncludeSubdirectories = true;
                w.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName;
                w.InternalBufferSize = 32768;
                w.Changed += Hit;
                w.Created += Hit;
                w.Error += delegate { Touch(); broken = true; };
                w.EnableRaisingEvents = true;
                fsw = w;
            }
            catch { }
        }

        void Hit(object sender, FileSystemEventArgs e) { Touch(); }
        void Touch() { Interlocked.Exchange(ref lastUtcTicks, DateTime.UtcNow.Ticks); }

        public bool ActiveWithin(int seconds)
        {
            TryStart();
            long t = Interlocked.Read(ref lastUtcTicks);
            return t > 0 && (DateTime.UtcNow - new DateTime(t, DateTimeKind.Utc)).TotalSeconds < seconds;
        }

        void Stop()
        {
            if (fsw == null) return;
            try { fsw.EnableRaisingEvents = false; fsw.Dispose(); } catch { }
            fsw = null;
        }

        public void Dispose() { Stop(); }
    }

    // ------------------------------------------------------------------ thanh trên taskbar
    class PillWindow : Form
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
        readonly ContextMenuStrip menu;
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

        public PillWindow(Config cfg, ContextMenuStrip menu)
        {
            this.cfg = cfg;
            this.menu = menu;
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

        // phần thanh thật (không tính khoảng ló đầu): để mở bảng thông tin và menu đúng chỗ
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
            if (Petting(t)) return false;
            if (t < demoSleepUntil) return true;
            if (actOn || (t >= loveStart && t < loveUntil)) return false;
            return stale || IdleMinutes() >= IdleSleepMinutes;
        }

        bool MascotFast(double t)
        {
            if (!MascotOn) return false;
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
            if (!MascotOn) { sleeping = false; return; }
            double t = Now;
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
            int kind = petNext;
            petNext = (petNext + 1) % 4;
            PlayReaction(kind);
            nextIdleAct = Now + IdleActMin + rnd.NextDouble() * (IdleActMax - IdleActMin);  // vừa bấm thì chưa tự làm ngay
        }

        // 0 thả tim, 1 gõ phím, 2 nháy mắt, 3 vẫy đuôi
        void PlayReaction(int kind)
        {
            double t = Now;
            demoSleepUntil = -99;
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
            if (!Visible || !MascotOn) return;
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

        // menu "Xem thử": chạy hiệu ứng ngay trên số hiện tại (không đổi dữ liệu thật)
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

        // ---------------------------------------------------------- vẽ
        public void RenderNow()
        {
            if (!IsHandleCreated) CreateHandle();
            lightAt = -99; // đọc lại chế độ sáng/tối của taskbar
            if (PushFrame()) return;
            Reposition();
        }

        // vẽ một khung hình cho hiệu ứng: không dò lại vị trí taskbar trừ khi kích thước thanh đổi
        void RenderFrame()
        {
            if (!IsHandleCreated) return;
            PushFrame();
        }

        // trả về true nếu đã gọi Reposition (vì kích thước đổi)
        bool PushFrame()
        {
            using (var bmp = Draw())
            {
                if (Width != bmp.Width || Height != bmp.Height)
                {
                    // giữ mép phải cố định khi độ rộng thay đổi (vd 9% -> 10%)
                    int right = Left + Width;
                    Size = new Size(bmp.Width, bmp.Height);
                    if (right > bmp.Width) Left = right - bmp.Width;
                    Push(bmp);
                    Reposition();
                    if (popPending) { popPending = false; Kick(); }
                    return true;
                }
                Push(bmp);
            }
            if (popPending) { popPending = false; Kick(); }
            return false;
        }

        Bitmap Draw()
        {
            bool light = Light();
            double now = Now;
            float s = scale * K;           // mọi kích thước bên trong co giãn theo tỉ lệ người dùng kéo
            int H = (int)Math.Round(36 * s);
            float D = 24 * s;              // đường kính vòng
            float pad = 11 * s, gap = 6 * s, sepGap = 11 * s;

            int ph5, ph7;
            double? p5 = ShownAt(slots[0], now, out ph5), p7 = ShownAt(slots[1], now, out ph7);
            string t5 = ph5 == 2 ? "0%" : PctOf(p5), t7 = ph7 == 2 ? "0%" : PctOf(p7);
            Font font = GetFont(15 * s);
            var sf = new StringFormat(StringFormat.GenericTypographic);
            sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            float w5, w7;
            using (var tmp = new Bitmap(1, 1))
            using (var g0 = Graphics.FromImage(tmp))
            {
                g0.TextRenderingHint = TextRenderingHint.AntiAlias;
                // đặt độ rộng tối thiểu theo "88%" để thanh không nhảy kích thước liên tục
                float minW = g0.MeasureString("88%", font, 1000, sf).Width;
                w5 = Math.Max(minW, Math.Max(g0.MeasureString(t5, font, 1000, sf).Width, g0.MeasureString(PctText(five), font, 1000, sf).Width));
                w7 = Math.Max(minW, Math.Max(g0.MeasureString(t7, font, 1000, sf).Width, g0.MeasureString(PctText(week), font, 1000, sf).Width));
                // trong lúc chạy hiệu ứng giữ độ rộng lớn nhất (vd đếm từ 100% xuống) để thanh không co giật
                if (SlotBusy(slots[0], now)) w5 = Math.Max(w5, g0.MeasureString(slots[0].WidthText, font, 1000, sf).Width);
                if (SlotBusy(slots[1], now)) w7 = Math.Max(w7, g0.MeasureString(slots[1].WidthText, font, 1000, sf).Width);
            }
            // linh vật: chừa chỗ bên trái vòng 5 giờ, và khoảng trống phía trên cho mèo ló đầu
            bool sprites = MascotOn && MascotSprites.Available;
            float catK = CatK * s;
            float cellH = 50 * s, cellW = cellH * MascotSprites.Aspect;   // ô ảnh mèo
            float mascotW = !MascotOn ? 0 : sprites ? 1 * s + cellW - pad : 3 * s + 86 * catK + 3 * s - pad;
            int top = !MascotOn ? 0
                : sprites ? (int)Math.Ceiling(cellH * MascotSprites.AnchorY - (H - 3 * s))
                : (int)Math.Round(15 * s);
            headroomPx = top;
            catRight = MascotOn ? pad + mascotW : 0;
            int W = (int)Math.Ceiling(pad + mascotW + D + gap + w5 + sepGap + 1 * s + sepGap + D + gap + w7 + pad);

            var bmp = new Bitmap(W, H + top, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.Clear(Color.Transparent);
                g.TranslateTransform(0, top);     // thanh nằm dưới khoảng ló đầu

                // trang trí: vài hạt rơi nhẹ phía sau thanh và khoảng ló đầu
                var deco = Decor.Current(cfg);
                if (deco != null && cfg.DecorPill)
                    Decor.DrawParticles(g, deco, new RectangleF(0, -top, W, H + top), now, 7, 15 * s, motionOk, 200);

                Color bg = light ? Color.FromArgb(hover ? 34 : 20, 0, 0, 0) : Color.FromArgb(hover ? 40 : 22, 255, 255, 255);

                // viền theo mốc: nửa trái (mèo + 5 giờ) màu của phiên 5 giờ, nửa phải màu của tuần,
                // chuyển dần qua vạch ngăn; mốc càng cao viền càng sáng và quầng sáng bên trong càng rõ
                Color c5 = Palette.Level(false, p5, cfg, light, stale), c7 = Palette.Level(true, p7, cfg, light, stale);
                int l5 = stale ? 0 : Palette.LevelOf(p5, cfg), l7 = stale ? 0 : Palette.LevelOf(p7, cfg);
                float sepX = pad + mascotW + D + gap + w5 + sepGap;
                float split = sepX / W, band = 12 * s / W;

                var rect = new RectangleF(0.5f, 0.5f, W - 1.5f, H - 1.5f);
                using (var path = RoundRect(rect, 10 * s))
                {
                    using (var b = new SolidBrush(bg)) g.FillPath(b, path);
                    // nền ngả nhẹ theo màu mốc
                    using (var tint = SplitBrush(W, H, split, band, c5, TintAlpha(l5, light), c7, TintAlpha(l7, light)))
                        g.FillPath(tint, path);
                    // quầng sáng bên trong: vài nét viền lùi vào trong, mờ dần
                    for (int i = 3; i >= 1; i--)
                    {
                        float inset = i * 1.3f * s;
                        double fade = (4 - i) / 4.0;
                        int ga5 = (int)(GlowAlpha(l5) * fade * 0.55), ga7 = (int)(GlowAlpha(l7) * fade * 0.55);
                        if (ga5 <= 0 && ga7 <= 0) continue;
                        var ri = new RectangleF(rect.X + inset, rect.Y + inset, rect.Width - 2 * inset, rect.Height - 2 * inset);
                        using (var gp = RoundRect(ri, Math.Max(2f, 10 * s - inset)))
                        using (var gb = SplitBrush(W, H, split, band, c5, ga5, c7, ga7))
                        using (var gpen = new Pen(gb, 1.4f * s))
                            g.DrawPath(gpen, gp);
                    }
                    // viền chính
                    using (var bb = SplitBrush(W, H, split, band, c5, BorderAlpha(l5, stale), c7, BorderAlpha(l7, stale)))
                    using (var pen = new Pen(bb, Math.Max(1f, 1.3f * s)))
                        g.DrawPath(pen, path);
                }

                // lóe sáng một lần khi có số mới: phủ màu của giới hạn vừa đổi, tắt dần
                double fp = (now - flashT0) / FlashDur;
                if (fp >= 0 && fp < 1)
                {
                    double k = (1 - fp) * (1 - fp);
                    Color fc = Palette.Level(flashSlot == 1, flashSlot == 1 ? p7 : p5, cfg, light, false);
                    using (var path = RoundRect(rect, 10 * s))
                    using (var fb = new SolidBrush(Color.FromArgb((int)((light ? 70 : 60) * k), fc)))
                    using (var fpen = new Pen(Color.FromArgb((int)(220 * k), fc), Math.Max(1f, 1.4f * s)))
                    {
                        g.FillPath(fb, path);
                        g.DrawPath(fpen, path);
                    }
                }

                // hạt sáng/gợn sóng không được tràn ra ngoài viền thanh
                var clipPath = RoundRect(rect, 10 * s);
                g.SetClip(clipPath);
                float x = pad + mascotW, cy = H / 2f;
                float cx5 = x + D / 2;
                DrawResetGlow(g, slots[0], cx5, cy, D, false, light, now);
                DrawResetSparks(g, slots[0], cx5, cy, D, false, light, now);   // vẽ dưới vòng và chữ
                DrawItem(g, x, cy, D, p5, false, t5, font, sf, light);
                DrawActivity(g, cx5, cy, D, light, now);
                x += D + gap + w5 + sepGap;
                using (var sp = new Pen(light ? Color.FromArgb(60, 0, 0, 0) : Color.FromArgb(70, 255, 255, 255), Math.Max(1f, s)))
                    g.DrawLine(sp, x, cy - 9 * s, x, cy + 9 * s);
                x += 1 * s + sepGap;
                float cx7 = x + D / 2;
                DrawResetGlow(g, slots[1], cx7, cy, D, true, light, now);
                DrawResetSparks(g, slots[1], cx7, cy, D, true, light, now);
                DrawItem(g, x, cy, D, p7, true, t7, font, sf, light);
                g.ResetClip();
                clipPath.Dispose();

                // mèo vẽ sau cùng, không bị cắt theo viền thanh để ló đầu lên trên
                if (MascotOn)
                {
                    if (sprites) DrawSpriteCat(g, 1 * s, H - 3 * s, cellH, now, p5, p7);
                    else Mascot.Draw(g, 3 * s, -top, catK, PoseAt(now, p5, p7), light);
                }
            }
            return bmp;
        }

        // cọ ngang: màu a ở bên trái vị trí split, màu b ở bên phải, chuyển dần trong khoảng band
        static LinearGradientBrush SplitBrush(float W, float H, float split, float band, Color a, int alphaA, Color b, int alphaB)
        {
            alphaA = Math.Max(0, Math.Min(255, alphaA));
            alphaB = Math.Max(0, Math.Min(255, alphaB));
            var lg = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(1, W), Math.Max(1, H)), Color.FromArgb(alphaA, a), Color.FromArgb(alphaB, b), LinearGradientMode.Horizontal);
            float p0 = Math.Max(0.01f, Math.Min(0.98f, split - band)), p1 = Math.Max(p0 + 0.005f, Math.Min(0.99f, split + band));
            var cb = new ColorBlend(4);
            cb.Colors = new[] { Color.FromArgb(alphaA, a), Color.FromArgb(alphaA, a), Color.FromArgb(alphaB, b), Color.FromArgb(alphaB, b) };
            cb.Positions = new[] { 0f, p0, p1, 1f };
            lg.InterpolationColors = cb;
            lg.WrapMode = WrapMode.TileFlipX;
            return lg;
        }

        // độ đậm theo mốc: 0 màu gốc, 1 vàng, 2 cam, 3 đỏ
        static int BorderAlpha(int lvl, bool stale) { return stale ? 70 : new[] { 120, 170, 215, 245 }[Math.Max(0, Math.Min(3, lvl))]; }
        static int GlowAlpha(int lvl) { return new[] { 40, 90, 150, 200 }[Math.Max(0, Math.Min(3, lvl))]; }
        static int TintAlpha(int lvl, bool light) { int a = new[] { 8, 14, 22, 30 }[Math.Max(0, Math.Min(3, lvl))]; return light ? a + 6 : a; }

        // màu gốc của giới hạn (xanh lá / xanh dương) — màu của "phiên mới"
        Color BaseColor(bool isWeek, bool light) { return Palette.Level(isWeek, 0, cfg, light, false); }

        // vầng sáng sau icon lúc bùng (vẽ trước vòng để không che ký hiệu)
        void DrawResetGlow(Graphics g, Slot sl, float cx, float cy, float D, bool isWeek, bool light, double now)
        {
            double r = now - sl.ResetT0 - DrainDur;
            if (r < 0 || r >= BurstDur) return;
            double p = r / BurstDur;
            float R = D / 2;
            Color c = BaseColor(isWeek, light);
            using (var b = new SolidBrush(Color.FromArgb((int)(75 * (1 - p)), c)))
                g.FillEllipse(b, cx - R, cy - R, 2 * R, 2 * R);
        }

        // gợn sóng + hạt sáng tỏa ra từ icon
        void DrawResetSparks(Graphics g, Slot sl, float cx, float cy, float D, bool isWeek, bool light, double now)
        {
            double r = now - sl.ResetT0 - DrainDur;
            if (r < 0 || r >= BurstDur || sl.Sparks == null) return;
            double p = r / BurstDur, e = EaseOut(p);
            float s = scale * K, R = D / 2;
            Color c = BaseColor(isWeek, light);

            float rr = R + (float)(7 * s * e);
            using (var pen = new Pen(Color.FromArgb((int)(210 * (1 - p)), c), Math.Max(0.6f, (float)(2.2 * s * (1 - p)))))
                g.DrawEllipse(pen, cx - rr, cy - rr, 2 * rr, 2 * rr);

            int a = (int)(255 * Math.Pow(1 - p, 1.4));
            Color hi = light ? c : Color.FromArgb(255, 255, 255, 255);
            for (int k = 0; k < sl.Sparks.Length; k++)
            {
                var sp = sl.Sparks[k];
                double ang = sp.Ang * Math.PI / 180;
                float d1 = R + (float)((2 + 13 * e) * s * sp.Speed);
                float len = (float)(3.5 * s * (1 - p) + 0.5 * s);
                float d0 = Math.Max(R, d1 - len);
                float ca = (float)Math.Cos(ang), sa = (float)Math.Sin(ang);
                using (var pen = new Pen(Color.FromArgb(a, k % 3 == 0 ? hi : c), sp.Size * s * (float)(1 - 0.5 * p)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, cx + d0 * ca, cy + d0 * sa, cx + d1 * ca, cy + d1 * sa);
                }
            }
        }

        // chấm màu cam đất của Claude ở góc trên-phải vòng 5 giờ, có quầng "thở" khi Claude Code đang chạy
        void DrawActivity(Graphics g, float cx, float cy, float D, bool light, double now)
        {
            if (actLevel <= 0.001) return;
            float s = scale * K;
            double lv = EaseOut(actLevel);
            float R = D / 2 - 1.1f * s;
            float dx = cx + R * 0.7071f, dy = cy - R * 0.7071f;
            Color clay = Color.FromArgb(255, 0xD9, 0x77, 0x57);
            float rd = 3.2f * s * (float)(0.4 + 0.6 * lv);

            if (motionOk)
            {
                double ph = (now % PulsePeriod) / PulsePeriod;
                float hr = rd + (float)(5.5 * s * EaseOut(ph));
                using (var hb = new SolidBrush(Color.FromArgb((int)(140 * (1 - ph) * lv), clay)))
                    g.FillEllipse(hb, dx - hr, dy - hr, 2 * hr, 2 * hr);
            }
            float cr = rd + 1.3f * s; // viền tách chấm khỏi vòng
            using (var cb = new SolidBrush(light ? Color.FromArgb((int)(235 * lv), 246, 246, 246) : Color.FromArgb((int)(235 * lv), 32, 32, 32)))
                g.FillEllipse(cb, dx - cr, dy - cr, 2 * cr, 2 * cr);
            using (var db = new SolidBrush(Color.FromArgb((int)(255 * lv), clay)))
                g.FillEllipse(db, dx - rd, dy - rd, 2 * rd, 2 * rd);
        }

        void DrawItem(Graphics g, float x, float cy, float D, double? pct, bool isWeek, string text, Font font, StringFormat sf, bool light)
        {
            Color c = Palette.Level(isWeek, pct, cfg, light, stale);
            float s = scale * K, stroke = 2.2f * s;
            var ring = new RectangleF(x + stroke / 2, cy - D / 2 + stroke / 2, D - stroke, D - stroke);
            using (var track = new Pen(light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(46, 255, 255, 255), stroke))
                g.DrawEllipse(track, ring);
            if (pct.HasValue && pct.Value > 0)
            {
                float sweep = (float)Math.Min(360.0, 360.0 * pct.Value / 100.0);
                using (var arc = new Pen(c, stroke))
                {
                    arc.StartCap = LineCap.Round;
                    arc.EndCap = LineCap.Round;
                    if (sweep >= 359.9f) g.DrawEllipse(arc, ring); else g.DrawArc(arc, ring, -90f, Math.Max(sweep, 1f));
                }
            }

            // ký hiệu bên trong: đồng hồ (5 giờ) hoặc lịch (tuần); hệ tọa độ 24x24 như bản thiết kế
            float u = D / 24f, ox = x, oy = cy - D / 2;
            using (var gp = new Pen(c, 1.7f * s))
            {
                gp.StartCap = LineCap.Round;
                gp.EndCap = LineCap.Round;
                gp.LineJoin = LineJoin.Round;
                if (!isWeek)
                {
                    g.DrawLine(gp, ox + 12 * u, oy + 12 * u, ox + 12 * u, oy + 7.3f * u);
                    g.DrawLine(gp, ox + 12 * u, oy + 12 * u, ox + 15 * u, oy + 13.9f * u);
                }
                else
                {
                    using (var cal = RoundRect(new RectangleF(ox + 7.3f * u, oy + 8.6f * u, 9.4f * u, 8.2f * u), 1.6f * u))
                        g.DrawPath(gp, cal);
                    g.DrawLine(gp, ox + 7.3f * u, oy + 11.4f * u, ox + 16.7f * u, oy + 11.4f * u);
                    g.DrawLine(gp, ox + 9.8f * u, oy + 7.2f * u, ox + 9.8f * u, oy + 9.4f * u);
                    g.DrawLine(gp, ox + 14.2f * u, oy + 7.2f * u, ox + 14.2f * u, oy + 9.4f * u);
                }
            }

            // số %: trắng (hoặc đen nếu taskbar sáng); từ mốc cam trở lên thì tô theo màu cảnh báo
            Color tc = (!stale && Palette.LevelOf(pct, cfg) >= 2) ? c : Palette.Text(light);
            if (stale) tc = Color.FromArgb(200, tc);
            float tx = x + D + 6 * s;
            var size = g.MeasureString(text, font, 1000, sf);
            using (var tb = new SolidBrush(tc))
                g.DrawString(text, font, tb, tx, cy - size.Height / 2f + 0.5f * s, sf);
        }

        static string PctText(UsageWindow w)
        {
            if (w == null || !w.Percent.HasValue) return "—";
            return Math.Round(w.Percent.Value).ToString(CultureInfo.InvariantCulture) + "%";
        }

        static Font MakeFont(float px)
        {
            foreach (var name in new[] { "Segoe UI Variable Text Semibold", "Segoe UI Semibold" })
            {
                var f = new Font(name, px, FontStyle.Regular, GraphicsUnit.Pixel);
                if (f.Name == name) return f;
                f.Dispose();
            }
            return new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void Push(Bitmap bmp)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(memDc, hBmp);
                var size = new SIZE(bmp.Width, bmp.Height);
                var src = new POINT(0, 0);
                var dst = new POINT(Left, Top);
                var blend = new BLENDFUNCTION();
                blend.BlendOp = 0;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1; // AC_SRC_ALPHA
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2 /* ULW_ALPHA */);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
                if (hBmp != IntPtr.Zero) { SelectObject(memDc, old); DeleteObject(hBmp); }
                DeleteDC(memDc);
            }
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
                if (Visible) Hide();
                return;
            }
            if (!Visible) { Show(); RenderNow(); Kick(); }
            Reposition();
            if (!menu.Visible && !dragging)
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
                if (LeftClick != null) LeftClick(); else ShowMenu();
            }
            else if (e.Button == MouseButtons.Right)
            {
                tip.Hide(this);
                if (RightClick != null) RightClick(); else ShowMenu();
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

        void ShowMenu()
        {
            tip.Hide(this);
            SetForegroundWindow(Handle);
            menu.Show(new Point(Left, Top + headroomPx), ToolStripDropDownDirection.AboveRight);
        }
    }

    // ------------------------------------------------------------------ cửa sổ trong suốt (per-pixel alpha)
    static class Layered
    {
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref PT pptDst, ref SZ psize, IntPtr hdcSrc, ref PT pptSrc, int crKey, ref BLEND pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

        [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        public static void Push(IntPtr handle, Point pos, Bitmap bmp)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(memDc, hBmp);
                var size = new SZ(); size.W = bmp.Width; size.H = bmp.Height;
                var src = new PT();
                var dst = new PT(); dst.X = pos.X; dst.Y = pos.Y;
                var blend = new BLEND(); blend.SourceConstantAlpha = 255; blend.AlphaFormat = 1;
                UpdateLayeredWindow(handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
                if (hBmp != IntPtr.Zero) { SelectObject(memDc, old); DeleteObject(hBmp); }
                DeleteDC(memDc);
            }
        }

        // Windows 11: bo góc cho cửa sổ menu (Windows 10 bỏ qua)
        public static void RoundCorners(IntPtr h)
        {
            try { int pref = 2; DwmSetWindowAttribute(h, 33, ref pref, 4); } catch { }
        }

        public static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static Font UiFont(float px, bool semibold)
        {
            string[] names = semibold ? new[] { "Segoe UI Variable Text Semibold", "Segoe UI Semibold" } : new[] { "Segoe UI Variable Text", "Segoe UI" };
            foreach (var n in names)
            {
                var f = new Font(n, px, FontStyle.Regular, GraphicsUnit.Pixel);
                if (f.Name == n) return f;
                f.Dispose();
            }
            return new Font(FontFamily.GenericSansSerif, px, semibold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }

        public static Font IconFont(float px)
        {
            foreach (var n in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
            {
                var f = new Font(n, px, FontStyle.Regular, GraphicsUnit.Pixel);
                if (f.Name == n) return f;
                f.Dispose();
            }
            return null;
        }

        // vòng tiến độ + ký hiệu đồng hồ/lịch (khung thiết kế 24x24)
        public static void DrawRing(Graphics g, float x, float cy, float D, double? pct, Color c, bool isWeek, bool light, float s)
        {
            float stroke = D / 24f * 2.2f;
            var ring = new RectangleF(x + stroke / 2, cy - D / 2 + stroke / 2, D - stroke, D - stroke);
            using (var track = new Pen(light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(46, 255, 255, 255), stroke))
                g.DrawEllipse(track, ring);
            if (pct.HasValue && pct.Value > 0)
            {
                float sweep = (float)Math.Min(360.0, 360.0 * pct.Value / 100.0);
                using (var arc = new Pen(c, stroke))
                {
                    arc.StartCap = LineCap.Round;
                    arc.EndCap = LineCap.Round;
                    if (sweep >= 359.9f) g.DrawEllipse(arc, ring); else g.DrawArc(arc, ring, -90f, Math.Max(sweep, 1f));
                }
            }
            float u = D / 24f, ox = x, oy = cy - D / 2;
            using (var gp = new Pen(c, 1.7f * u))
            {
                gp.StartCap = LineCap.Round;
                gp.EndCap = LineCap.Round;
                gp.LineJoin = LineJoin.Round;
                if (!isWeek)
                {
                    g.DrawLine(gp, ox + 12 * u, oy + 12 * u, ox + 12 * u, oy + 7.3f * u);
                    g.DrawLine(gp, ox + 12 * u, oy + 12 * u, ox + 15 * u, oy + 13.9f * u);
                }
                else
                {
                    using (var cal = RoundRect(new RectangleF(ox + 7.3f * u, oy + 8.6f * u, 9.4f * u, 8.2f * u), 1.6f * u))
                        g.DrawPath(gp, cal);
                    g.DrawLine(gp, ox + 7.3f * u, oy + 11.4f * u, ox + 16.7f * u, oy + 11.4f * u);
                    g.DrawLine(gp, ox + 9.8f * u, oy + 7.2f * u, ox + 9.8f * u, oy + 9.4f * u);
                    g.DrawLine(gp, ox + 14.2f * u, oy + 7.2f * u, ox + 14.2f * u, oy + 9.4f * u);
                }
            }
        }
    }

    // ------------------------------------------------------------------ bảng thông tin (bấm chuột trái)
    // các thao tác mà bảng cài đặt (bản 1.18) gọi về ứng dụng
    interface ISettingsHost
    {
        bool Autostart { get; }
        bool HasSessionKey { get; }
        void ToggleAutostart();
        void ToggleShow(string which);
        void ResetPillPos();
        void ResetPillSize();
        void ToggleMascot();
        void ChooseMascot(string kind);
        void ChooseDecor(string tag);
        void ToggleDecorPill();
        void ToggleEffect(string which);
        void Demo(string which);
        void SetSteps(int a, int b, int c);
        void SetRefresh(int mins);
        void SetSource(string src);
        void ToggleTokenRefresh();
        void AskSessionKey();
        void ClearSessionKey();
        void ShowDetails();
        void OpenUsage();
        void Exit();
    }

    class UsagePopup : Form
    {
        const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8;

        readonly Config cfg;
        public Action OnRefresh, OnOpenUsage, OnDetails;
        public Action<Point> OnSettings;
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
            using (var bmp = Draw()) Size = bmp.Size;

            anchorRect = anchor; // căn giữa theo thanh/icon
            hasAnchor = true;
            Place();

            Show();
            RenderNow();
            StartAnim();
            Activate();
            Layered.SetForegroundWindow(Handle);
        }

        public void HidePopup()
        {
            if (!Visible) return;
            HiddenAt = DateTime.Now;
            HiddenInSettings = settingsMode;
            anim.Stop();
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
            if (Size != bmp.Size) { Size = bmp.Size; Place(); }
            PushFrame();
        }

        // ---------------------------------------------------------- vẽ phần tĩnh (bản 1.15: mèo vẽ riêng từng khung hình)
        Bitmap Draw()
        {
            if (settingsMode) return DrawSettings();
            hits.Clear();
            bool light = Palette.LightTaskbar();
            float s = scale;
            bool sprites = MascotSprites.Available && cfg.ShowMascot;
            float catColW = sprites ? 172 * s : 0;
            int W = (int)Math.Round((sprites ? 498 : 344) * s);
            float pad = 16 * s;
            bool stale = error != null;

            Color fg = Palette.Text(light);
            Color muted = light ? Color.FromArgb(255, 96, 100, 110) : Color.FromArgb(255, 160, 167, 180);

            UsageWindow five = data != null ? data.FiveHour : null;
            UsageWindow week = data != null ? data.Week : null;
            var others = data != null ? data.Others : new List<UsageWindow>();
            double? p5 = five == null ? null : five.Percent, p7 = week == null ? null : week.Percent;
            Color c5 = Palette.Level(false, p5, cfg, light, stale), c7 = Palette.Level(true, p7, cfg, light, stale);
            int l5 = stale ? 0 : Palette.LevelOf(p5, cfg), l7 = stale ? 0 : Palette.LevelOf(p7, cfg);

            using (var fTitle = Layered.UiFont(16 * s, true))
            using (var fSmall = Layered.UiFont(12 * s, false))
            using (var fLabel = Layered.UiFont(14 * s, false))
            using (var fBig = Layered.UiFont(21 * s, true))
            using (var fBtn = Layered.UiFont(12.5f * s, false))
            {
                Font fIcon = Layered.IconFont(13 * s);
                var sf = new StringFormat(StringFormat.GenericTypographic);
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

                float x0 = pad + catColW + (sprites ? 6 * s : 0);   // cột phải: tiêu đề + 2 chỉ số
                float rw = W - x0 - pad;
                float rowH = 74 * s;

                // ---- tính chiều cao
                float errH = 0, noteH = 0;
                using (var tmp = new Bitmap(1, 1))
                using (var g0 = Graphics.FromImage(tmp))
                {
                    if (error != null) errH = g0.MeasureString("⚠  " + error.Replace(" | ", "\n"), fSmall, (int)(W - 2 * pad - 24 * s)).Height + 18 * s;
                    if (note != null) noteH = g0.MeasureString("ⓘ  " + note, fSmall, (int)(W - 2 * pad - 24 * s)).Height + 18 * s;
                }
                float headH = 52 * s;
                float rightH = headH + rowH * 2 + (others.Count > 0 ? 6 * s + others.Count * 30 * s : 0);
                float topH = Math.Max(rightH, sprites ? 200 * s : 0);
                float H = pad + topH;
                if (error != null) H += 10 * s + errH;
                if (note != null) H += 10 * s + noteH;
                H += 14 * s + 1 + 12 * s + 36 * s + pad;

                var bmp = new Bitmap(W, (int)Math.Ceiling(H), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.Clear(Color.Transparent);

                    // ---- nền: tối trong suốt, ngả màu theo mốc (trái: 5 giờ, phải: tuần), viền chuyển màu, trang trí
                    var decoT = Decor.Current(cfg);
                    DrawPanel(g, W, bmp.Height, c5, c7, l5, l7, light, decoT);

                    // ---- mèo bên trái
                    hasCat = sprites;
                    if (sprites)
                    {
                        catBox = new RectangleF(pad - 4 * s, pad, catColW, topH);
                        catP5 = p5; catStale = stale; catColor = c5; catLight = light;
                        AddHit(catBox, "cat", PetCat);
                    }

                    // ---- tiêu đề + nút đóng
                    float y = pad;
                    using (var b = new SolidBrush(fg)) g.DrawString("Mức dùng Claude", fTitle, b, x0, y, sf);
                    string sub = fetching ? "Đang cập nhật…" : (data != null ? data.Source.Replace(" (đã tự làm mới token)", "") + " · " + okAt.ToString("HH:mm") : "");
                    if (decoT != null && sub.Length > 0) sub += " · " + decoT.Name;
                    using (var b = new SolidBrush(muted)) g.DrawString(sub, fSmall, b, x0 + 1 * s, y + 24 * s, sf);
                    DrawClose(g, W - pad - 22 * s, y - 2 * s, light, muted);
                    y += headH;

                    // ---- 2 chỉ số chính
                    DrawRow(g, x0, y, rw, five, false, "Phiên 5 giờ", light, stale, fg, muted, fLabel, fSmall, fBig, sf);
                    y += rowH;
                    DrawRow(g, x0, y, rw, week, true, "Tuần · mọi model", light, stale, fg, muted, fLabel, fSmall, fBig, sf);
                    y += rowH;

                    // ---- giới hạn tuần theo model (nếu có)
                    if (others.Count > 0)
                    {
                        y += 6 * s;
                        foreach (var w in others)
                        {
                            Color lc = Palette.Level(true, w.Percent, cfg, light, stale);
                            string name = PrettyName(w.Key);
                            string pctText = w.Percent.HasValue ? Math.Round(w.Percent.Value) + "%" : "—";
                            using (var b = new SolidBrush(muted)) g.DrawString(name, fSmall, b, x0, y, sf);
                            var psz = g.MeasureString(pctText, fSmall, 1000, sf);
                            using (var b = new SolidBrush(fg)) g.DrawString(pctText, fSmall, b, x0 + rw - psz.Width, y, sf);
                            DrawBar(g, new RectangleF(x0, y + 18 * s, rw, 4 * s), w.Percent, lc, light);
                            y += 30 * s;
                        }
                    }
                    y = pad + topH;

                    // ---- lỗi
                    if (error != null)
                    {
                        y += 10 * s;
                        var er = new RectangleF(pad, y, W - 2 * pad, errH);
                        Color warn = light ? Color.FromArgb(255, 179, 110, 0) : Color.FromArgb(255, 245, 181, 42);
                        bool hov = hoverId == "err";
                        using (var path = Layered.RoundRect(er, 8 * s))
                        using (var b = new SolidBrush(Color.FromArgb(hov ? 46 : 30, warn)))
                            g.FillPath(b, path);
                        using (var b = new SolidBrush(warn))
                            g.DrawString("⚠  " + error.Replace(" | ", "\n"), fSmall, b, new RectangleF(er.X + 12 * s, er.Y + 9 * s, er.Width - 24 * s, er.Height - 12 * s));
                        AddHit(er, "err", () => { HidePopup(); if (OnDetails != null) OnDetails(); });
                        y += errH;
                    }

                    // ---- ghi chú (tạm hoãn do 429, vừa bấm làm mới…)
                    if (note != null)
                    {
                        y += 10 * s;
                        var nr = new RectangleF(pad, y, W - 2 * pad, noteH);
                        using (var path = Layered.RoundRect(nr, 8 * s))
                        using (var b = new SolidBrush(light ? Color.FromArgb(14, 0, 0, 0) : Color.FromArgb(18, 255, 255, 255)))
                            g.FillPath(b, path);
                        using (var b = new SolidBrush(muted))
                            g.DrawString("ⓘ  " + note, fSmall, b, new RectangleF(nr.X + 12 * s, nr.Y + 9 * s, nr.Width - 24 * s, nr.Height - 12 * s));
                        y += noteH;
                    }

                    // ---- đường kẻ
                    y += 14 * s;
                    using (var pen = new Pen(light ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(36, 255, 255, 255), 1))
                        g.DrawLine(pen, pad, y, W - pad, y);
                    y += 1 + 12 * s;

                    // ---- hàng nút
                    float bw = (W - 2 * pad - 2 * 6 * s) / 3f, bh = 36 * s;
                    string[] labels = { "Làm mới", "Trang Usage", "Cài đặt" };
                    string[] glyphs = { "\uE72C", "\uE8A7", "\uE713" };
                    string[] ids = { "refresh", "open", "settings" };
                    for (int i = 0; i < 3; i++)
                    {
                        var r = new RectangleF(pad + i * (bw + 6 * s), y, bw, bh);
                        bool hov = hoverId == ids[i];
                        using (var path = Layered.RoundRect(r, 10 * s))
                        {
                            using (var b = new SolidBrush(light ? Color.FromArgb(hov ? 26 : 12, 0, 0, 0) : Color.FromArgb(hov ? 34 : 14, 255, 255, 255)))
                                g.FillPath(b, path);
                            if (hov)
                                using (var pen = new Pen(Color.FromArgb(120, l5 >= l7 ? c5 : c7), Math.Max(1f, s)))
                                    g.DrawPath(pen, path);
                        }
                        var tsz = g.MeasureString(labels[i], fBtn, 1000, sf);
                        float gw = fIcon != null ? g.MeasureString(glyphs[i], fIcon, 1000, sf).Width + 6 * s : 0;
                        float tx = r.X + (r.Width - tsz.Width - gw) / 2f;
                        float ty = r.Y + (r.Height - tsz.Height) / 2f;
                        if (fIcon != null)
                            using (var b = new SolidBrush(muted))
                                g.DrawString(glyphs[i], fIcon, b, tx, r.Y + (r.Height - fIcon.Height) / 2f + 1 * s, sf);
                        using (var b = new SolidBrush(fg)) g.DrawString(labels[i], fBtn, b, tx + gw, ty, sf);

                        string id = ids[i];
                        if (id == "refresh") AddHit(r, id, () => { if (OnRefresh != null) OnRefresh(); });
                        else if (id == "open") AddHit(r, id, () => { HidePopup(); if (OnOpenUsage != null) OnOpenUsage(); });
                        else AddHit(r, id, () => OpenSettings(-1));
                    }
                }
                if (fIcon != null) fIcon.Dispose();
                return bmp;
            }
        }

        // ---------------------------------------------------------- bảng cài đặt (bản 1.18)
        // Mở ngay trong cửa sổ này, tại chỗ bảng thông tin: cùng nền, viền ngả màu theo mốc, cùng độ rộng.
        // Bên trái: danh sách mục; bên phải: công tắc, nút chọn, ô linh vật... Mọi thay đổi có hiệu lực ngay.
        public ISettingsHost Host;
        public bool HiddenInSettings;
        bool settingsMode;
        int tab;
        double fadeT0 = -99;
        Rectangle anchorRect;
        bool hasAnchor;

        public bool InSettings { get { return Visible && settingsMode; } }

        static readonly string[] TabNames = { "Hiển thị", "Linh vật", "Trang trí", "Hiệu ứng", "Mốc màu", "Dữ liệu", "Hệ thống" };
        static readonly string[] TabGlyphs = { "\uE7F4", "\uE76E", "\uE734", "\uE945", "\uE790", "\uE895", "\uE770" };
        static readonly string[] PetShort = { "Mèo", "Husky", "Gấu trúc", "Sư tử", "Cánh cụt" };
        static readonly string[] DecoShort = { "Xuân", "Hạ", "Thu", "Đông", "Tết", "Trung thu", "Giáng sinh", "Năm mới", "Valentine", "Halloween" };
        static readonly int[][] StepPresets = { new[] { 50, 75, 90 }, new[] { 60, 80, 95 }, new[] { 40, 70, 90 }, new[] { 30, 60, 85 } };
        static readonly int[] RefreshPresets = { 5, 10, 15, 30 };
        static readonly string[] SourceKeys = { "auto", "claudecode", "web" };

        // chuyển sang bảng cài đặt (tabIndex < 0: giữ mục đang xem)
        public void OpenSettings(int tabIndex)
        {
            if (tabIndex >= 0) tab = Math.Min(tabIndex, TabNames.Length - 1);
            settingsMode = true;
            hoverId = null;
            BeginFade();
            RenderNow();
        }

        // quay lại bảng thông tin
        public void CloseSettings()
        {
            settingsMode = false;
            hoverId = null;
            BeginFade();
            RenderNow();
        }

        void BeginFade()
        {
            fadeT0 = Now;
            if (!animHooked) { anim.Interval = 33; anim.Tick += delegate { OnAnim(); }; animHooked = true; }
            if (Visible) anim.Start();
        }

        float FadeAlpha()
        {
            if (!motion) return 1f;
            double ft = (Now - fadeT0) / 0.16;
            if (ft < 0 || ft >= 1) return 1f;
            return (float)(0.45 + 0.55 * ft * (2 - ft));
        }

        static Bitmap Faded(Bitmap src, float a)
        {
            var dst = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(dst))
            using (var ia = new System.Drawing.Imaging.ImageAttributes())
            {
                var cm = new System.Drawing.Imaging.ColorMatrix();
                cm.Matrix33 = a;
                ia.SetColorMatrix(cm);
                g.Clear(Color.Transparent);
                g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            return dst;
        }

        // đặt cửa sổ theo thanh/icon: căn giữa ngang, mép dưới (hoặc trên) cố định khi đổi chiều cao
        void Place()
        {
            if (!hasAnchor) return;
            var scr = Screen.FromRectangle(anchorRect);
            var wa = scr.WorkingArea;
            int gap = (int)(10 * scale);
            int x = anchorRect.Left + (anchorRect.Width - Width) / 2;
            x = Math.Max(wa.Left + gap, Math.Min(x, wa.Right - Width - gap));
            int y;
            bool bottomHalf = anchorRect.Top > scr.Bounds.Top + scr.Bounds.Height / 2;
            if (bottomHalf) y = Math.Min(anchorRect.Top, wa.Bottom) - Height - gap;
            else y = Math.Max(anchorRect.Bottom, wa.Top) + gap;
            Location = new Point(x, y);
        }

        // nền bảng: tối/sáng trong suốt, ngả màu theo mốc (trái: 5 giờ, phải: tuần), viền chuyển màu, quầng trang trí
        void DrawPanel(Graphics g, int W, int H, Color c5, Color c7, int l5, int l7, bool light, DecoTheme decoT)
        {
            float s = scale;
            var panel = new RectangleF(0.5f, 0.5f, W - 1.5f, H - 1.5f);
            panelRect = panel;
            using (var path = Layered.RoundRect(panel, 16 * s))
            {
                using (var b = new SolidBrush(light ? Color.FromArgb(232, 248, 249, 251) : Color.FromArgb(226, 22, 23, 30)))
                    g.FillPath(b, path);
                int t5 = new[] { 16, 24, 32, 40 }[l5], t7 = new[] { 10, 16, 22, 30 }[l7];
                using (var b = new LinearGradientBrush(new RectangleF(0, 0, W, H), Color.FromArgb(t5, c5), Color.FromArgb(t7, c7), LinearGradientMode.ForwardDiagonal))
                    g.FillPath(b, path);
                using (var gb = new LinearGradientBrush(new RectangleF(0, 0, W, H), Color.FromArgb(150 + 25 * l5, c5), Color.FromArgb(150 + 25 * l7, c7), LinearGradientMode.ForwardDiagonal))
                using (var pen = new Pen(gb, Math.Max(1f, 1.4f * s)))
                    g.DrawPath(pen, path);
            }

            // trang trí: quầng màu chủ đề ở góc trên-phải và đồ trang trí góc (chừa chỗ nút X)
            if (decoT != null)
            {
                using (var path = Layered.RoundRect(panel, 16 * s))
                using (var gp = new GraphicsPath())
                {
                    g.SetClip(path);
                    gp.AddEllipse(W * 0.35f, -H * 0.55f, W * 1.0f, H * 1.1f);
                    using (var pb = new PathGradientBrush(gp))
                    {
                        pb.CenterColor = Color.FromArgb(light ? 40 : 52, decoT.Tint);
                        pb.SurroundColors = new[] { Color.FromArgb(0, decoT.Tint) };
                        g.FillPath(pb, gp);
                    }
                    g.ResetClip();
                }
                Decor.DrawCorner(g, decoT, W - 46 * s, 1.5f * s, 140 * s);
            }
        }

        // nút X ở góc trên-phải (dùng chung cho hai bảng)
        void DrawClose(Graphics g, float x, float y, bool light, Color muted)
        {
            float s = scale;
            var xr = new RectangleF(x, y, 24 * s, 24 * s);
            if (hoverId == "close")
                using (var path = Layered.RoundRect(xr, 6 * s))
                using (var b = new SolidBrush(light ? Color.FromArgb(22, 0, 0, 0) : Color.FromArgb(30, 255, 255, 255)))
                    g.FillPath(b, path);
            using (var pen = new Pen(muted, 1.6f * s))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                float cx = xr.X + xr.Width / 2, cy = xr.Y + xr.Height / 2, k = 5.5f * s;
                g.DrawLine(pen, cx - k, cy - k, cx + k, cy + k);
                g.DrawLine(pen, cx - k, cy + k, cx + k, cy - k);
            }
            AddHit(xr, "close", HidePopup);
        }

        class Sx
        {
            public Graphics G;
            public bool Light;
            public float S;
            public Color Fg, Muted, Acc;
            public Font FTitle, FItem, FSmall, FTiny, FBtn, FIcon, FIconS;
            public StringFormat Sf;
        }

        // chạy một thao tác cài đặt rồi vẽ lại bảng
        void Do(Action a)
        {
            if (Host == null) return;
            a();
            if (Visible) RenderNow();
        }

        static Color Wash(Sx k, int lightA, int darkA)
        {
            return k.Light ? Color.FromArgb(lightA, 0, 0, 0) : Color.FromArgb(darkA, 255, 255, 255);
        }

        static void FillRound(Graphics g, RectangleF r, float rad, Color c)
        {
            using (var p = Layered.RoundRect(r, rad))
            using (var b = new SolidBrush(c))
                g.FillPath(b, p);
        }

        static void StrokeRound(Graphics g, RectangleF r, float rad, Color c, float w)
        {
            using (var p = Layered.RoundRect(r, rad))
            using (var pen = new Pen(c, w))
                g.DrawPath(pen, p);
        }

        // nền ô đang chọn / đang rê chuột / bình thường
        void ChoiceBg(Sx k, RectangleF r, float rad, bool sel, bool hov)
        {
            if (sel)
            {
                FillRound(k.G, r, rad, Color.FromArgb(k.Light ? 40 : 52, k.Acc));
                StrokeRound(k.G, r, rad, Color.FromArgb(210, k.Acc), Math.Max(1f, 1.4f * k.S));
            }
            else FillRound(k.G, r, rad, Wash(k, hov ? 24 : 10, hov ? 30 : 12));
        }

        // dòng bật/tắt: chữ bên trái, công tắc bên phải, bấm cả dòng
        float SToggle(Sx k, float x, float y, float w, string label, bool on, string id, Action act)
        {
            float s = k.S, h = 38 * s;
            var row = new RectangleF(x - 8 * s, y + 1 * s, w + 16 * s, h - 2 * s);
            if (hoverId == id) FillRound(k.G, row, 8 * s, Wash(k, 12, 16));
            var tsz = k.G.MeasureString(label, k.FItem, 1000, k.Sf);
            using (var b = new SolidBrush(k.Fg)) k.G.DrawString(label, k.FItem, b, x, y + (h - tsz.Height) / 2f, k.Sf);

            float tw = 38 * s, th = 21 * s;
            var tr = new RectangleF(x + w - tw, y + (h - th) / 2f, tw, th);
            if (on) FillRound(k.G, tr, th / 2, k.Acc);
            else
            {
                FillRound(k.G, tr, th / 2, Wash(k, 14, 20));
                StrokeRound(k.G, tr, th / 2, Wash(k, 90, 90), Math.Max(1f, 1.1f * s));
            }
            float d = on ? th - 8 * s : th - 10 * s;
            float ky = tr.Y + (th - d) / 2f;
            var knob = new RectangleF(on ? tr.Right - 4 * s - d : tr.X + 5 * s, ky, d, d);
            using (var b = new SolidBrush(on ? (k.Light ? Color.White : Color.FromArgb(255, 22, 23, 30)) : k.Muted))
                k.G.FillEllipse(b, knob);
            AddHit(row, id, () => Do(act));
            return y + h;
        }

        // nhóm nút chọn một trong vài giá trị
        float SSeg(Sx k, float x, float y, float w, string[] labels, int sel, string id, Action<int> pick)
        {
            float s = k.S, h = 32 * s, gap = 3 * s;
            FillRound(k.G, new RectangleF(x, y, w, h), 9 * s, Wash(k, 12, 16));
            float iw = (w - gap * (labels.Length + 1)) / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                string hid = id + i;
                var r = new RectangleF(x + gap + i * (iw + gap), y + gap, iw, h - 2 * gap);
                if (i == sel)
                {
                    FillRound(k.G, r, 7 * s, Color.FromArgb(k.Light ? 46 : 58, k.Acc));
                    StrokeRound(k.G, r, 7 * s, Color.FromArgb(210, k.Acc), Math.Max(1f, 1.2f * s));
                }
                else if (hoverId == hid) FillRound(k.G, r, 7 * s, Wash(k, 16, 22));
                var tsz = k.G.MeasureString(labels[i], k.FBtn, 1000, k.Sf);
                using (var b = new SolidBrush(i == sel ? k.Fg : k.Muted))
                    k.G.DrawString(labels[i], k.FBtn, b, r.X + (r.Width - tsz.Width) / 2f, r.Y + (r.Height - tsz.Height) / 2f, k.Sf);
                AddHit(r, hid, () => Do(() => pick(idx)));
            }
            return y + h;
        }

        void SBtn(Sx k, RectangleF r, string label, string glyph, string id, Action act, Color? textColor)
        {
            float s = k.S;
            bool hov = hoverId == id;
            FillRound(k.G, r, 9 * s, Wash(k, hov ? 26 : 12, hov ? 34 : 14));
            if (hov) StrokeRound(k.G, r, 9 * s, Color.FromArgb(120, textColor.HasValue ? textColor.Value : k.Acc), Math.Max(1f, s));
            var tsz = k.G.MeasureString(label, k.FBtn, 1000, k.Sf);
            bool ic = glyph != null && k.FIconS != null;
            float gw = ic ? k.G.MeasureString(glyph, k.FIconS, 1000, k.Sf).Width + 6 * s : 0;
            float tx = r.X + (r.Width - tsz.Width - gw) / 2f;
            Color tc = textColor.HasValue ? textColor.Value : k.Fg;
            if (ic)
                using (var b = new SolidBrush(textColor.HasValue ? tc : k.Muted))
                    k.G.DrawString(glyph, k.FIconS, b, tx, r.Y + (r.Height - k.FIconS.Height) / 2f + 1 * s, k.Sf);
            using (var b = new SolidBrush(tc)) k.G.DrawString(label, k.FBtn, b, tx + gw, r.Y + (r.Height - tsz.Height) / 2f, k.Sf);
            AddHit(r, id, act);
        }

        float SLabel(Sx k, float x, float y, string text)
        {
            using (var b = new SolidBrush(k.Muted)) k.G.DrawString(text, k.FSmall, b, x, y, k.Sf);
            return y + 21 * k.S;
        }

        // mẹo/ghi chú: chữ nhỏ màu xám, tự xuống dòng
        float SHint(Sx k, float x, float y, float w, string text)
        {
            var sz = k.G.MeasureString(text, k.FSmall, (int)w);
            using (var b = new SolidBrush(k.Muted)) k.G.DrawString(text, k.FSmall, b, new RectangleF(x, y, w, sz.Height + 2));
            return y + sz.Height;
        }

        Bitmap DrawSettings()
        {
            hits.Clear();
            hasCat = false;
            bool light = Palette.LightTaskbar();
            float s = scale;
            int W = (int)Math.Round(498 * s), H = (int)Math.Round(346 * s);
            float pad = 16 * s;
            bool stale = error != null;

            Color fg = Palette.Text(light);
            Color muted = light ? Color.FromArgb(255, 96, 100, 110) : Color.FromArgb(255, 160, 167, 180);
            UsageWindow five = data != null ? data.FiveHour : null;
            UsageWindow week = data != null ? data.Week : null;
            double? p5 = five == null ? null : five.Percent, p7 = week == null ? null : week.Percent;
            Color c5 = Palette.Level(false, p5, cfg, light, stale), c7 = Palette.Level(true, p7, cfg, light, stale);
            int l5 = stale ? 0 : Palette.LevelOf(p5, cfg), l7 = stale ? 0 : Palette.LevelOf(p7, cfg);
            Color acc = stale ? (light ? Color.FromArgb(255, 47, 111, 224) : Color.FromArgb(255, 91, 155, 255)) : (l5 >= l7 ? c5 : c7);
            Color danger = light ? Color.FromArgb(255, 217, 48, 48) : Color.FromArgb(255, 255, 107, 107);

            var k = new Sx();
            k.Light = light; k.S = s; k.Fg = fg; k.Muted = muted; k.Acc = acc;
            k.FTitle = Layered.UiFont(16 * s, true);
            k.FItem = Layered.UiFont(13.5f * s, false);
            k.FSmall = Layered.UiFont(12 * s, false);
            k.FTiny = Layered.UiFont(11 * s, false);
            k.FBtn = Layered.UiFont(12.5f * s, false);
            k.FIcon = Layered.IconFont(15 * s);
            k.FIconS = Layered.IconFont(13 * s);
            k.Sf = new StringFormat(StringFormat.GenericTypographic);
            k.Sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

            var bmp = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    k.G = g;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.Clear(Color.Transparent);
                    DrawPanel(g, W, H, c5, c7, l5, l7, light, Decor.Current(cfg));

                    // ---- cột trái: quay lại + danh sách mục
                    float sbX = 8 * s, sbW = 146 * s;
                    var back = new RectangleF(sbX, pad - 6 * s, sbW, 34 * s);
                    if (hoverId == "back") FillRound(g, back, 8 * s, Wash(k, 14, 18));
                    float bx = back.X + 10 * s;
                    if (k.FIcon != null)
                    {
                        using (var b = new SolidBrush(muted)) g.DrawString("\uE72B", k.FIconS, b, bx, back.Y + (back.Height - k.FIconS.Height) / 2f + 1 * s, k.Sf);
                        bx += 22 * s;
                    }
                    else
                    {
                        using (var b = new SolidBrush(muted)) g.DrawString("‹", k.FTitle, b, bx, back.Y + 6 * s, k.Sf);
                        bx += 16 * s;
                    }
                    var tsz0 = g.MeasureString("Cài đặt", k.FTitle, 1000, k.Sf);
                    using (var b = new SolidBrush(fg)) g.DrawString("Cài đặt", k.FTitle, b, bx, back.Y + (back.Height - tsz0.Height) / 2f, k.Sf);
                    AddHit(back, "back", CloseSettings);

                    float iy = pad + 38 * s;
                    for (int i = 0; i < TabNames.Length; i++)
                    {
                        int idx = i;
                        string hid = "tab" + i;
                        var r = new RectangleF(sbX, iy, sbW, 34 * s);
                        bool sel = i == tab;
                        if (sel)
                        {
                            FillRound(g, r, 8 * s, Color.FromArgb(light ? 34 : 44, acc));
                            FillRound(g, new RectangleF(r.X + 2 * s, r.Y + 9 * s, 3 * s, r.Height - 18 * s), 1.5f * s, acc);
                        }
                        else if (hoverId == hid) FillRound(g, r, 8 * s, Wash(k, 14, 18));
                        float tx = r.X + 14 * s;
                        if (k.FIcon != null)
                        {
                            using (var b = new SolidBrush(sel ? acc : muted))
                                g.DrawString(TabGlyphs[i], k.FIcon, b, tx, r.Y + (r.Height - k.FIcon.Height) / 2f + 1 * s, k.Sf);
                            tx += 26 * s;
                        }
                        var tsz = g.MeasureString(TabNames[i], k.FItem, 1000, k.Sf);
                        using (var b = new SolidBrush(sel ? fg : muted))
                            g.DrawString(TabNames[i], k.FItem, b, tx, r.Y + (r.Height - tsz.Height) / 2f, k.Sf);
                        AddHit(r, hid, () => { tab = idx; hoverId = null; RenderNow(); });
                        iy += 36 * s;
                    }
                    using (var b = new SolidBrush(Color.FromArgb(160, muted)))
                        g.DrawString("Phiên bản 1.18  ·  Esc để quay lại", k.FTiny, b, sbX + 10 * s, H - pad - 12 * s, k.Sf);
                    using (var pen = new Pen(Wash(k, 26, 30), 1))
                        g.DrawLine(pen, sbX + sbW + 9 * s, pad, sbX + sbW + 9 * s, H - pad - 22 * s);

                    // ---- cột phải: tiêu đề mục + nút đóng
                    float cx = sbX + sbW + 24 * s, cw = W - cx - pad;
                    float y = pad;
                    using (var b = new SolidBrush(fg)) g.DrawString(TabNames[tab], k.FTitle, b, cx, y, k.Sf);
                    DrawClose(g, W - pad - 22 * s, y - 2 * s, light, muted);
                    y += 40 * s;

                    switch (tab)
                    {
                        case 0: DrawTabDisplay(k, cx, y, cw); break;
                        case 1: DrawTabMascot(k, cx, y, cw); break;
                        case 2: DrawTabDecor(k, cx, y, cw); break;
                        case 3: DrawTabEffects(k, cx, y, cw); break;
                        case 4: DrawTabSteps(k, cx, y, cw, p5, p7); break;
                        case 5: DrawTabData(k, cx, y, cw); break;
                        default: DrawTabSystem(k, cx, y, cw, danger); break;
                    }
                }
            }
            finally
            {
                foreach (var f in new[] { k.FTitle, k.FItem, k.FSmall, k.FTiny, k.FBtn, k.FIcon, k.FIconS })
                    if (f != null) f.Dispose();
                k.Sf.Dispose();
            }
            return bmp;
        }

        void DrawTabDisplay(Sx k, float x, float y, float w)
        {
            float s = k.S;
            y = SToggle(k, x, y, w, "Thanh trên taskbar", cfg.ShowPill, "t_pill", () => Host.ToggleShow("pill"));
            y = SToggle(k, x, y, w, "Icon khay · phiên 5 giờ", cfg.ShowFiveHour, "t_five", () => Host.ToggleShow("five"));
            y = SToggle(k, x, y, w, "Icon khay · tuần", cfg.ShowWeek, "t_week", () => Host.ToggleShow("week"));
            y += 12 * s;
            float bw = (w - 8 * s) / 2, bh = 34 * s;
            SBtn(k, new RectangleF(x, y, bw, bh), "Đặt lại vị trí", null, "b_pos", () => Do(() => Host.ResetPillPos()), null);
            SBtn(k, new RectangleF(x + bw + 8 * s, y, bw, bh), "Đặt lại cỡ thanh", null, "b_size", () => Do(() => Host.ResetPillSize()), null);
            y += bh + 12 * s;
            SHint(k, x, y, w, "Kéo giữa thanh để di chuyển. Kéo mép trái/phải, hoặc giữ Ctrl và lăn chuột trên thanh, để đổi cỡ. Luôn còn ít nhất một chỗ hiển thị.");
        }

        void DrawTabMascot(Sx k, float x, float y, float w)
        {
            float s = k.S;
            var g = k.G;
            y = SToggle(k, x, y, w, "Hiện linh vật trước vòng 5 giờ", cfg.ShowMascot, "t_pet", () => Host.ToggleMascot());
            y += 6 * s;
            int n = MascotSprites.Kinds.Length;
            float gap = 6 * s, tw = (w - gap * (n - 1)) / n, th = tw + 22 * s;
            string curKind = string.IsNullOrEmpty(cfg.MascotKind) ? "meo" : cfg.MascotKind;
            for (int i = 0; i < n; i++)
            {
                string kind = MascotSprites.Kinds[i];
                string hid = "pet" + i;
                bool has = MascotSprites.Has(kind), sel = kind == curKind;
                var r = new RectangleF(x + i * (tw + gap), y, tw, th);
                ChoiceBg(k, r, 10 * s, sel, has && hoverId == hid);
                var img = has ? MascotSprites.Thumb(kind, (int)Math.Round(Math.Min(tw * 0.78f, (tw - 4 * s) / MascotSprites.Aspect * 1.25f))) : null;
                if (img != null)
                {
                    var st = g.Save();
                    g.SetClip(new RectangleF(r.X + 2 * s, r.Y + 2 * s, r.Width - 4 * s, r.Height - 22 * s));
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(img, r.X + (r.Width - img.Width) / 2f, r.Bottom - 22 * s - img.Height * MascotSprites.AnchorY + 2 * s, img.Width, img.Height);
                    g.Restore(st);
                }
                var tsz = g.MeasureString(PetShort[i], k.FTiny, 1000, k.Sf);
                using (var b = new SolidBrush(sel ? k.Fg : k.Muted))
                    g.DrawString(PetShort[i], k.FTiny, b, r.X + (r.Width - tsz.Width) / 2f, r.Bottom - 17 * s, k.Sf);
                if (has) AddHit(r, hid, () => Do(() => Host.ChooseMascot(kind)));
            }
            y += th + 16 * s;
            y = SLabel(k, x, y, "Xem thử");
            float bw = (w - 16 * s) / 3, bh = 34 * s;
            SBtn(k, new RectangleF(x, y, bw, bh), "Đang chạy", null, "d_busy", () => Do(() => Host.Demo("busy")), null);
            SBtn(k, new RectangleF(x + bw + 8 * s, y, bw, bh), "Ngủ", null, "d_sleep", () => Do(() => Host.Demo("sleep")), null);
            SBtn(k, new RectangleF(x + 2 * (bw + 8 * s), y, bw, bh), "Đặt lại", null, "d_reset", () => Do(() => Host.Demo("reset")), null);
            y += bh + 12 * s;
            SHint(k, x, y, w, "Bấm vào linh vật trên thanh hoặc trong bảng thông tin để nó phản ứng.");
        }

        void DrawTabDecor(Sx k, float x, float y, float w)
        {
            float s = k.S;
            var g = k.G;
            string today = Decor.AutoKey(DateTime.Now);
            string mode = string.IsNullOrEmpty(cfg.DecorMode) ? "auto" : cfg.DecorMode;
            y = SLabel(k, x, y, "Hôm nay: " + Decor.NameOf(today));
            var tags = new List<string> { "auto", "off" };
            var names = new List<string> { "Tự động", "Tắt" };
            tags.AddRange(Decor.Keys);
            names.AddRange(DecoShort);
            int cols = 3;
            float gap = 6 * s, chW = (w - gap * (cols - 1)) / cols, chH = 30 * s;
            for (int i = 0; i < tags.Count; i++)
            {
                string tag = tags[i];
                string hid = "deco" + i;
                var r = new RectangleF(x + (i % cols) * (chW + gap), y + (i / cols) * (chH + gap), chW, chH);
                bool sel = tag == mode;
                ChoiceBg(k, r, 8 * s, sel, hoverId == hid);
                float dr = 4.5f * s, dx = r.X + 11 * s, dy = r.Y + r.Height / 2f;
                if (tag == "off")
                    using (var pen = new Pen(k.Muted, Math.Max(1f, 1.2f * s))) g.DrawEllipse(pen, dx - dr, dy - dr, 2 * dr, 2 * dr);
                else
                {
                    var th = Decor.Get(tag == "auto" ? today : tag);
                    Color dc = th != null ? th.Tint : k.Muted;
                    using (var b = new SolidBrush(Color.FromArgb(255, dc))) g.FillEllipse(b, dx - dr, dy - dr, 2 * dr, 2 * dr);
                }
                var tsz = g.MeasureString(names[i], k.FBtn, 1000, k.Sf);
                using (var b = new SolidBrush(sel ? k.Fg : (tag == "off" ? k.Muted : k.Fg)))
                    g.DrawString(names[i], k.FBtn, b, r.X + 22 * s, r.Y + (r.Height - tsz.Height) / 2f, k.Sf);
                if (tag == today && tag != mode)
                    using (var b = new SolidBrush(k.Acc)) g.FillEllipse(b, r.Right - 9 * s, r.Y + 6 * s, 4 * s, 4 * s);
                AddHit(r, hid, () => Do(() => Host.ChooseDecor(tag)));
            }
            int rows = (tags.Count + cols - 1) / cols;
            y += rows * chH + (rows - 1) * gap + 8 * s;
            y = SToggle(k, x, y, w, "Hạt rơi quanh thanh taskbar", cfg.DecorPill, "t_decopill", () => Host.ToggleDecorPill());
            y += 2 * s;
            SHint(k, x, y, w, "Chấm nhỏ ở góc: chủ đề của hôm nay. Tết và Trung thu tính theo âm lịch.");
        }

        void DrawTabEffects(Sx k, float x, float y, float w)
        {
            float s = k.S;
            y = SToggle(k, x, y, w, "Chuyển động khi số liệu đổi", cfg.AnimateChanges, "t_fxch", () => Host.ToggleEffect("change"));
            y = SToggle(k, x, y, w, "Chấm báo Claude Code đang chạy", cfg.ShowActivity, "t_fxact", () => Host.ToggleEffect("activity"));
            y = SToggle(k, x, y, w, "Hiệu ứng khi giới hạn đặt lại", cfg.ResetEffect, "t_fxrs", () => Host.ToggleEffect("reset"));
            y += 12 * s;
            y = SLabel(k, x, y, "Xem thử");
            float bw = (w - 8 * s) / 2, bh = 34 * s;
            SBtn(k, new RectangleF(x, y, bw, bh), "Số liệu đổi", null, "d_change", () => Do(() => Host.Demo("change")), null);
            SBtn(k, new RectangleF(x + bw + 8 * s, y, bw, bh), "Giới hạn đặt lại", null, "d_reset2", () => Do(() => Host.Demo("reset")), null);
            y += bh + 12 * s;
            SHint(k, x, y, w, "Tự tắt chuyển động khi Windows tắt Animation effects (Settings → Accessibility → Visual effects).");
        }

        void DrawTabSteps(Sx k, float x, float y, float w, double? p5, double? p7)
        {
            float s = k.S;
            var g = k.G;
            y = SLabel(k, x, y, "Mốc vàng · cam · đỏ (% đã dùng)");
            int sel = -1;
            var labels = new string[StepPresets.Length];
            for (int i = 0; i < StepPresets.Length; i++)
            {
                var p = StepPresets[i];
                labels[i] = p[0] + "·" + p[1] + "·" + p[2];
                if (p[0] == cfg.Step1 && p[1] == cfg.Step2 && p[2] == cfg.Step3) sel = i;
            }
            y = SSeg(k, x, y, w, labels, sel, "steps", i => Host.SetSteps(StepPresets[i][0], StepPresets[i][1], StepPresets[i][2]));
            y += 18 * s;

            var items = new[] { new { Name = "Phiên 5 giờ", Week = false, Pct = p5 }, new { Name = "Tuần", Week = true, Pct = p7 } };
            int[] stops = { 0, cfg.Step1, cfg.Step2, cfg.Step3, 100 };
            foreach (var it in items)
            {
                using (var b = new SolidBrush(k.Muted)) g.DrawString(it.Name, k.FSmall, b, x, y, k.Sf);
                string pctText = it.Pct.HasValue ? Math.Round(it.Pct.Value) + "%" : "—";
                Color cur = Palette.Level(it.Week, it.Pct, cfg, k.Light, false);
                var psz = g.MeasureString(pctText, k.FBtn, 1000, k.Sf);
                using (var b = new SolidBrush(it.Pct.HasValue ? cur : k.Muted)) g.DrawString(pctText, k.FBtn, b, x + w - psz.Width, y - 1 * s, k.Sf);
                y += 22 * s;

                var bar = new RectangleF(x, y, w, 8 * s);
                using (var clip = Layered.RoundRect(bar, bar.Height / 2))
                {
                    g.SetClip(clip);
                    for (int z = 0; z < 4; z++)
                    {
                        float a0 = x + w * stops[z] / 100f, a1 = x + w * stops[z + 1] / 100f;
                        Color zc = Palette.Level(it.Week, stops[z], cfg, k.Light, false);
                        using (var b = new SolidBrush(Color.FromArgb(it.Pct.HasValue && it.Pct.Value >= stops[z] ? 255 : 150, zc)))
                            g.FillRectangle(b, a0, bar.Y, a1 - a0 + 0.5f, bar.Height);
                    }
                    g.ResetClip();
                }
                if (it.Pct.HasValue)
                {
                    float mx = x + w * (float)Math.Max(0, Math.Min(100, it.Pct.Value)) / 100f;
                    float mr = 6.5f * s;
                    mx = Math.Max(x + mr, Math.Min(x + w - mr, mx));
                    using (var b = new SolidBrush(k.Light ? Color.White : Color.FromArgb(255, 30, 32, 40)))
                        g.FillEllipse(b, mx - mr, bar.Y + bar.Height / 2 - mr, 2 * mr, 2 * mr);
                    using (var pen = new Pen(cur, 2.2f * s))
                        g.DrawEllipse(pen, mx - mr, bar.Y + bar.Height / 2 - mr, 2 * mr, 2 * mr);
                }
                for (int z = 1; z <= 3; z++)
                {
                    string t = stops[z].ToString();
                    var tsz = g.MeasureString(t, k.FTiny, 1000, k.Sf);
                    float tx = x + w * stops[z] / 100f - tsz.Width / 2;
                    using (var b = new SolidBrush(k.Muted)) g.DrawString(t, k.FTiny, b, tx, bar.Bottom + 4 * s, k.Sf);
                }
                y += 8 * s + 26 * s;
            }
            SHint(k, x, y, w, "Từ mốc cam: số % đổi màu và có thông báo; tới mốc đỏ báo thêm một lần.");
        }

        void DrawTabData(Sx k, float x, float y, float w)
        {
            float s = k.S;
            var g = k.G;
            y = SLabel(k, x, y, "Cập nhật mỗi");
            int rsel = Array.IndexOf(RefreshPresets, cfg.RefreshMinutes);
            y = SSeg(k, x, y, w, new[] { "5 phút", "10 phút", "15 phút", "30 phút" }, rsel, "freq", i => Host.SetRefresh(RefreshPresets[i]));
            y += 12 * s;
            y = SLabel(k, x, y, "Nguồn dữ liệu");
            int ssel = Array.IndexOf(SourceKeys, cfg.Source);
            y = SSeg(k, x, y, w, new[] { "Tự động", "Claude Code", "claude.ai" }, ssel, "src", i => Host.SetSource(SourceKeys[i]));
            y += 6 * s;
            y = SToggle(k, x, y, w, "Tự làm mới token Claude Code", cfg.AllowTokenRefresh, "t_token", () => Host.ToggleTokenRefresh());
            y += 6 * s;

            bool saved = Host != null && Host.HasSessionKey;
            float bh = 32 * s, bIn = 78 * s, bDel = 58 * s;
            float bxIn = x + w - bIn;
            SBtn(k, new RectangleF(bxIn, y, bIn, bh), saved ? "Đổi…" : "Nhập…", null, "b_key", () => { HidePopup(); if (Host != null) Host.AskSessionKey(); }, null);
            if (saved)
                SBtn(k, new RectangleF(bxIn - 6 * s - bDel, y, bDel, bh), "Xóa", null, "b_keydel", () => Do(() => Host.ClearSessionKey()), null);
            string st = "sessionKey claude.ai: " + (saved ? "đã lưu" : "chưa nhập");
            var tsz = g.MeasureString(st, k.FSmall, 1000, k.Sf);
            using (var b = new SolidBrush(k.Muted)) g.DrawString(st, k.FSmall, b, x, y + (bh - tsz.Height) / 2f, k.Sf);
        }

        void DrawTabSystem(Sx k, float x, float y, float w, Color danger)
        {
            float s = k.S;
            bool auto = Host != null && Host.Autostart;
            y = SToggle(k, x, y, w, "Khởi động cùng Windows", auto, "t_auto", () => Host.ToggleAutostart());
            y += 10 * s;
            float bh = 34 * s;
            SBtn(k, new RectangleF(x, y, w, bh), "Chi tiết và chẩn đoán…", "\uE946", "b_diag", () => { HidePopup(); if (Host != null) Host.ShowDetails(); }, null);
            y += bh + 8 * s;
            SBtn(k, new RectangleF(x, y, w, bh), "Mở trang Usage trên claude.ai", "\uE8A7", "b_usage", () => { HidePopup(); if (Host != null) Host.OpenUsage(); }, null);
            y += bh + 8 * s;
            SBtn(k, new RectangleF(x, y, w, bh), "Thoát Claude Usage Tray", "\uE7E8", "b_exit", () => { HidePopup(); if (Host != null) Host.Exit(); }, danger);
            y += bh + 12 * s;
            SHint(k, x, y, w, "Gỡ bỏ: tắt Khởi động cùng Windows → Thoát, rồi xóa thư mục app và %APPDATA%\\ClaudeUsageTray.");
        }

        // ---------------------------------------------------------- mèo động trong bảng
        public Func<bool> CatBusy, CatSleeping;   // trạng thái mèo ngoài thanh (TrayApp gán)
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();
        readonly Random rnd = new Random();
        bool animHooked, motion = true, hasCat, catLight, catStale;
        Bitmap baseBmp;                           // phần tĩnh của bảng, vẽ lại khi dữ liệu / hover đổi
        RectangleF catBox;
        Color catColor;
        double? catP5;
        int reactKind = -1, nextReact, lastPose = -1;
        double reactUntil = -99, reactDur = 1, poseT0 = -99, nextIdle;
        RectangleF panelRect;                     // khung bảng, để giới hạn hạt rơi
        static readonly double[] ReactDurs = { 3.2, 2.5, 1.5, 2.0 };   // thả tim, gõ phím, nháy mắt, vẫy đuôi

        double Now { get { return clock.Elapsed.TotalSeconds; } }

        void StartAnim()
        {
            if (!animHooked) { anim.Interval = 33; anim.Tick += delegate { OnAnim(); }; animHooked = true; }
            reactUntil = -99; lastPose = -1;
            nextIdle = Now + 3 + rnd.NextDouble() * 3;
            motion = PillWindow.MotionAllowed();
            if (hasCat || Decor.Current(cfg) != null) anim.Start();
        }

        void OnAnim()
        {
            if (!Visible) { anim.Stop(); return; }
            double t = Now;
            // lúc rảnh: thỉnh thoảng tự làm ngẫu nhiên 1 trong 4 hành động
            if (t >= nextIdle)
            {
                nextIdle = t + 5 + rnd.NextDouble() * 5;
                bool busy = CatBusy != null && CatBusy(), sleepy = catStale || (CatSleeping != null && CatSleeping());
                if (t >= reactUntil && !busy && !sleepy && motion) React(rnd.Next(4));
            }
            PushFrame();
            if (!hasCat && Decor.Current(cfg) == null && t - fadeT0 > 0.25) anim.Stop();   // bảng cài đặt không cần chạy khung hình
        }

        void React(int kind)
        {
            reactKind = kind;
            reactDur = ReactDurs[kind];
            reactUntil = Now + reactDur;
        }

        // bấm vào mèo: lần lượt thả tim → gõ phím → nháy mắt → vẫy đuôi
        void PetCat()
        {
            React(nextReact);
            nextReact = (nextReact + 1) % 4;
            nextIdle = Now + 6 + rnd.NextDouble() * 4;
            if (!anim.Enabled) PushFrame();
        }

        // ghép mèo (khung hình hiện tại) lên phần tĩnh rồi đẩy ra màn hình
        void PushFrame()
        {
            if (baseBmp == null || !IsHandleCreated) return;
            using (var frame = new Bitmap(baseBmp))
            {
                var decoT = Decor.Current(cfg);
                if (hasCat || decoT != null)
                    using (var g = Graphics.FromImage(frame))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        if (hasCat) DrawCat(g, Now);
                        if (decoT != null)
                            using (var clip = Layered.RoundRect(panelRect, 16 * scale))
                            {
                                g.SetClip(clip);
                                Decor.DrawParticles(g, decoT, panelRect, Now, 14, 18 * scale, motion, 215);
                                g.ResetClip();
                            }
                    }
                float fa = FadeAlpha();
                if (fa < 0.999f)
                    using (var f2 = Faded(frame, fa)) Layered.Push(Handle, Location, f2);
                else Layered.Push(Handle, Location, frame);
            }
        }

        void DrawCat(Graphics g, double t)
        {
            float s = scale;
            var box = catBox;
            Color lc = catColor;
            int lvl = Palette.LevelOf(catP5, cfg);
            int pose = lvl;
            float h = Math.Min(box.Height - 24 * s, box.Width / MascotSprites.Aspect * 1.18f);
            float dx = 0, dy = 0, sx = 1, sy = 1, rot = 0;
            bool busy = CatBusy != null && CatBusy(), sleepy = catStale || (CatSleeping != null && CatSleeping());

            if (t < reactUntil)
            {
                double p = 1 - (reactUntil - t) / reactDur;
                switch (reactKind)
                {
                    case 0: pose = MascotSprites.Love; sx = sy = (float)(1 + 0.05 * Math.Sin((t - (reactUntil - reactDur)) * 2 * Math.PI * 1.6)); break;
                    case 1: pose = MascotSprites.Typing; dy = -(float)Math.Abs(Math.Sin(t * 2 * Math.PI * 3.2)) * h * 0.025f; break;
                    case 2: pose = MascotSprites.Wink; rot = (float)(-5 * Math.Sin(Math.PI * p)); break;
                    default: pose = MascotSprites.Wag; rot = (float)(6 * Math.Sin(p * 6 * Math.PI) * Math.Sin(Math.PI * p)); break;
                }
            }
            else if (sleepy)
            {
                pose = MascotSprites.Sleep;
                sy = (float)(1 + 0.03 * Math.Sin(t * 2 * Math.PI / 2.4));
            }
            else if (busy && lvl < 3)
            {
                pose = MascotSprites.Typing;
                dy = -(float)Math.Abs(Math.Sin(t * 2 * Math.PI * 3.2)) * h * 0.025f;
            }
            else
            {
                sy = (float)(1 + 0.015 * Math.Sin(t * 2 * Math.PI / 2.8));      // thở nhẹ
                double c = t % 3.2;
                if (lvl == 2 && c < 0.5) dx = (float)(Math.Sin(c * 70) * h * 0.015 * (1 - c / 0.5));   // run
                if (lvl == 3) sy *= (float)(1 - 0.03 * Math.Max(0, Math.Sin(t * 2 * Math.PI / 3.2))); // thở dài
            }
            if (!motion) { dx = dy = rot = 0; sx = sy = 1; }

            // đổi tư thế: "bật" nhẹ
            if (pose != lastPose) { if (lastPose >= 0 && motion) poseT0 = t; lastPose = pose; }
            double pp = (t - poseT0) / 0.22;
            if (pp >= 0 && pp < 1) { float k = (float)(0.86 + 0.14 * (1 - Math.Pow(1 - pp, 3))); sx *= k; sy *= k; }

            var bmp = MascotSprites.Get(pose, (int)Math.Round(h));
            if (bmp == null) return;
            float cx = box.X + box.Width / 2, bottom = box.Bottom - 16 * s;

            // quầng sáng sau mèo + bóng dưới chân
            using (var gp = new GraphicsPath())
            {
                var gr = new RectangleF(cx - box.Width * 0.48f, bottom - h * 0.92f, box.Width * 0.96f, h * 0.9f);
                gp.AddEllipse(gr);
                using (var pb = new PathGradientBrush(gp))
                {
                    pb.CenterColor = Color.FromArgb(catLight ? 60 : 70, lc);
                    pb.SurroundColors = new[] { Color.FromArgb(0, lc) };
                    g.FillPath(pb, gp);
                }
            }
            float shw = bmp.Width * 0.72f * (1 - Math.Max(0, -dy) / (h * 0.2f));
            using (var b = new SolidBrush(Color.FromArgb(catLight ? 30 : 70, 0, 0, 0)))
                g.FillEllipse(b, cx - shw / 2, bottom - 5 * s, shw, 10 * s);

            var st = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.TranslateTransform(cx + dx, bottom + dy);
            if (rot != 0) g.RotateTransform(rot);
            if (sx != 1 || sy != 1) g.ScaleTransform(sx, sy);
            g.DrawImage(bmp, -bmp.Width / 2f, -bmp.Height * MascotSprites.AnchorY, bmp.Width, bmp.Height);
            Decor.DrawOnMascot(g, Decor.Current(cfg), pose, -bmp.Width / 2f, -bmp.Height * MascotSprites.AnchorY, bmp.Width, bmp.Height);
            g.Restore(st);

            // lấp lánh quanh mèo, nhấp nháy
            Func<int, float> tw = i => motion ? (float)(0.65 + 0.35 * Math.Abs(Math.Sin(t * 1.7 + i * 1.3))) : 1f;
            DrawSparkle(g, box.X + 14 * s, bottom - h * 0.78f, 6 * s * tw(0), Color.FromArgb(220, lc));
            DrawSparkle(g, box.Right - 10 * s, bottom - h * 0.52f, 5 * s * tw(1), Color.FromArgb(230, 255, 214, 102));
            DrawSparkle(g, box.Right - 22 * s, bottom - h * 0.95f, 4 * s * tw(2), Color.FromArgb(200, lc));
            DrawSparkle(g, box.X + 8 * s, bottom - h * 0.30f, 3.5f * s * tw(3), Color.FromArgb(180, 255, 255, 255));
        }

        static void DrawSparkle(Graphics g, float cx, float cy, float r, Color c)
        {
            float k = r * 0.28f;
            using (var gp = new GraphicsPath())
            {
                gp.AddBezier(cx, cy - r, cx + k * 0.4f, cy - k, cx + k, cy - k * 0.4f, cx + r, cy);
                gp.AddBezier(cx + r, cy, cx + k, cy + k * 0.4f, cx + k * 0.4f, cy + k, cx, cy + r);
                gp.AddBezier(cx, cy + r, cx - k * 0.4f, cy + k, cx - k, cy + k * 0.4f, cx - r, cy);
                gp.AddBezier(cx - r, cy, cx - k, cy - k * 0.4f, cx - k * 0.4f, cy - k, cx, cy - r);
                gp.CloseFigure();
                using (var b = new SolidBrush(c)) g.FillPath(b, gp);
            }
        }

        // một chỉ số: vòng + tên + % bên phải, thanh tiến độ chuyển màu, dòng giờ đặt lại
        void DrawRow(Graphics g, float x, float y, float w, UsageWindow win, bool isWeek, string label, bool light, bool stale,
                     Color fg, Color muted, Font fLabel, Font fSmall, Font fBig, StringFormat sf)
        {
            float s = scale;
            double? pct = win == null ? null : win.Percent;
            Color lc = Palette.Level(isWeek, pct, cfg, light, stale);
            int lvl = Palette.LevelOf(pct, cfg);

            float D = 28 * s;
            Layered.DrawRing(g, x, y + D / 2, D, pct, lc, isWeek, light, s);
            using (var b = new SolidBrush(fg)) g.DrawString(label, fLabel, b, x + D + 10 * s, y + 5 * s, sf);
            string big = pct.HasValue ? Math.Round(pct.Value) + "%" : "—";
            var bsz = g.MeasureString(big, fBig, 1000, sf);
            using (var b = new SolidBrush(!stale && lvl >= 1 ? lc : fg)) g.DrawString(big, fBig, b, x + w - bsz.Width, y + 1 * s, sf);

            DrawBar(g, new RectangleF(x, y + 37 * s, w, 7 * s), pct, lc, light);

            if (win != null && win.ResetsAt.HasValue)
            {
                string line = "Đặt lại " + ResetLabel(win.ResetsAt.Value) + "  ·  còn " + Countdown(win.ResetsAt.Value);
                using (var b = new SolidBrush(muted)) g.DrawString(line, fSmall, b, x, y + 50 * s, sf);
            }
        }

        void DrawBar(Graphics g, RectangleF r, double? pct, Color c, bool light)
        {
            using (var path = Layered.RoundRect(r, r.Height / 2))
            using (var b = new SolidBrush(light ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(40, 255, 255, 255)))
                g.FillPath(b, path);
            if (pct.HasValue && pct.Value > 0)
            {
                float w = (float)(r.Width * Math.Min(100, pct.Value) / 100.0);
                w = Math.Max(w, r.Height);
                var fr = new RectangleF(r.X, r.Y, w, r.Height);
                // sáng ở đầu, đậm dần về cuối + quầng sáng nhẹ
                Color hi = Color.FromArgb(255, c.R + (255 - c.R) * 2 / 5, c.G + (255 - c.G) * 2 / 5, c.B + (255 - c.B) * 2 / 5);
                using (var gpath = Layered.RoundRect(new RectangleF(fr.X - 1, fr.Y - 2, fr.Width + 2, fr.Height + 4), fr.Height / 2 + 2))
                using (var gb = new SolidBrush(Color.FromArgb(light ? 24 : 40, c)))
                    g.FillPath(gb, gpath);
                using (var path = Layered.RoundRect(fr, r.Height / 2))
                using (var b = new LinearGradientBrush(new RectangleF(fr.X - 1, fr.Y, fr.Width + 2, fr.Height), hi, c, LinearGradientMode.Horizontal))
                    g.FillPath(b, path);
            }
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

    // ------------------------------------------------------------------ menu cài đặt (chuột phải): bo góc, tối/sáng, màu hover theo mốc
    class MenuRenderer : ToolStripProfessionalRenderer
    {
        public Color Bg, Fg, Muted, Hover, Sep, Accent;
        readonly Func<Color?> accentSource;

        public MenuRenderer(Func<Color?> accentSource) : base(new ProfessionalColorTable())
        {
            this.accentSource = accentSource;
            RoundedEdges = false;
            Refresh();
        }

        public void Refresh()
        {
            bool light = Palette.LightTaskbar();
            Bg = light ? Color.FromArgb(255, 249, 249, 251) : Color.FromArgb(255, 36, 38, 44);
            Fg = Palette.Text(light);
            Muted = light ? Color.FromArgb(255, 120, 124, 132) : Color.FromArgb(255, 150, 157, 170);
            Sep = light ? Color.FromArgb(255, 226, 227, 230) : Color.FromArgb(255, 58, 61, 68);
            Color? a = accentSource == null ? null : accentSource();
            Accent = a.HasValue ? a.Value : (light ? Color.FromArgb(255, 47, 111, 224) : Color.FromArgb(255, 91, 155, 255));
            Hover = a.HasValue ? Color.FromArgb(light ? 40 : 56, a.Value) : (light ? Color.FromArgb(18, 0, 0, 0) : Color.FromArgb(22, 255, 255, 255));
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(Bg)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            // Windows 11 tự vẽ viền bo góc; Windows 10: viền mảnh
            if (Environment.OSVersion.Version.Build >= 22000) return;
            using (var p = new Pen(Sep)) e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(4, 1, e.Item.Width - 8, e.Item.Height - 2);
            using (var path = Layered.RoundRect(r, 5))
            using (var b = new SolidBrush(Hover))
                g.FillPath(b, path);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Fg : Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var p = new Pen(Sep)) e.Graphics.DrawLine(p, 12, y, e.Item.Width - 12, y);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Muted;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ImageRectangle;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, u = Math.Min(r.Width, r.Height) / 16f;
            using (var p = new Pen(Accent, 1.8f * u))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                g.DrawLines(p, new[] { new PointF(cx - 4.5f * u, cy + 0.2f * u), new PointF(cx - 1.4f * u, cy + 3.3f * u), new PointF(cx + 4.8f * u, cy - 3.6f * u) });
            }
        }

        public static void Apply(ContextMenuStrip m, Func<Color?> accentSource)
        {
            var r = new MenuRenderer(accentSource);
            var font = Layered.UiFont(13f * DpiScale(), false);
            Style(m, r, font);
            m.ShowImageMargin = false;
            m.ShowCheckMargin = true;
        }

        static float DpiScale()
        {
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(1f, g.DpiY / 96f); } catch { return 1f; }
        }

        static void Style(ToolStripDropDown dd, MenuRenderer r, Font font)
        {
            dd.Renderer = r;
            dd.Font = font;
            dd.Padding = new Padding(2, 5, 2, 5);
            dd.Opacity = 0.97;
            dd.HandleCreated += delegate { Layered.RoundCorners(dd.Handle); };
            if (dd.IsHandleCreated) Layered.RoundCorners(dd.Handle);
            dd.Opening += delegate { r.Refresh(); };
            var ddm = dd as ToolStripDropDownMenu;
            if (ddm != null) { ddm.ShowImageMargin = false; ddm.ShowCheckMargin = true; }
            foreach (ToolStripItem it in dd.Items)
            {
                it.Padding = new Padding(0, 4, 8, 4);
                var mi = it as ToolStripMenuItem;
                if (mi != null && mi.HasDropDownItems) Style(mi.DropDown, r, font);
            }
        }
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

    // ------------------------------------------------------------------ ứng dụng
    class TrayApp : ApplicationContext, ISettingsHost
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
        readonly ContextMenuStrip menu;
        readonly PillWindow pill;
        readonly UsagePopup popup;
        ToolStripMenuItem miTokenRefresh;
        ToolStripMenuItem miAutostart, miShowPill, miShowFive, miShowWeek, miSrcAuto, miSrcCode, miSrcWeb;
        ToolStripMenuItem miFxChange, miFxActivity, miFxReset, miMascot;
        readonly List<ToolStripMenuItem> miKinds = new List<ToolStripMenuItem>();
        readonly List<ToolStripMenuItem> miDeco = new List<ToolStripMenuItem>();
        ToolStripMenuItem miDecoPill, miDecoToday;
        readonly ActivityWatcher activity = new ActivityWatcher();
        readonly List<ToolStripMenuItem> miRefresh = new List<ToolStripMenuItem>();
        readonly List<ToolStripMenuItem> miSteps = new List<ToolStripMenuItem>();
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

            menu = BuildMenu();
            iconFive = MakeNotifyIcon();
            iconWeek = MakeNotifyIcon();
            pill = new PillWindow(cfg, menu);
            popup = new UsagePopup(cfg);
            popup.OnRefresh = () => StartFetch(true);
            popup.OnOpenUsage = OpenUsagePage;
            popup.OnDetails = ShowDetails;
            popup.OnSettings = pt => ShowMenuAt(pt);
            popup.Host = this;
            pill.LeftClick = () => TogglePopup(pill.PillBounds);
            pill.RightClick = () => ShowSettings(pill.PillBounds);   // bản 1.18: mở bảng cài đặt tại chỗ bảng thông tin
            pill.IsClaudeActive = () => activity.ActiveWithin(PillWindow.ActivitySeconds);
            popup.CatBusy = () => pill.CatBusy;
            popup.CatSleeping = () => pill.CatSleeping;
            MenuRenderer.Apply(menu, AccentColor);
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

        // ------------------------------------------------------------ các thao tác của bảng cài đặt (bản 1.18)
        bool ISettingsHost.Autostart { get { return IsAutostart(); } }
        bool ISettingsHost.HasSessionKey { get { return !string.IsNullOrEmpty(cfg.SessionKeyProtected); } }
        void ISettingsHost.ToggleAutostart() { SetAutostart(!IsAutostart()); RefreshChecks(); }

        void ISettingsHost.ToggleShow(string which)
        {
            if (which == "pill") cfg.ShowPill = !cfg.ShowPill;
            else if (which == "five") cfg.ShowFiveHour = !cfg.ShowFiveHour;
            else cfg.ShowWeek = !cfg.ShowWeek;
            SaveVisibility();
        }

        void ISettingsHost.ResetPillPos() { pill.ResetPosition(); }
        void ISettingsHost.ResetPillSize() { pill.ResetSize(); }
        void ISettingsHost.ToggleMascot() { cfg.ShowMascot = !cfg.ShowMascot; SaveEffects(); }
        void ISettingsHost.ChooseMascot(string kind) { ChooseMascot(kind); }
        void ISettingsHost.ChooseDecor(string tag) { ChooseDecor(tag); }
        void ISettingsHost.ToggleDecorPill() { cfg.DecorPill = !cfg.DecorPill; cfg.Save(); RefreshChecks(); pill.DecorChanged(); }

        void ISettingsHost.ToggleEffect(string which)
        {
            if (which == "change") cfg.AnimateChanges = !cfg.AnimateChanges;
            else if (which == "activity") cfg.ShowActivity = !cfg.ShowActivity;
            else cfg.ResetEffect = !cfg.ResetEffect;
            SaveEffects();
        }

        void ISettingsHost.Demo(string which)
        {
            if (which == "change") pill.DemoChange();
            else if (which == "reset") pill.DemoReset();
            else if (which == "busy") pill.DemoBusy();
            else if (which == "sleep") pill.DemoSleep();
        }

        void ISettingsHost.SetSteps(int a, int b, int c)
        {
            cfg.Step1 = a; cfg.Step2 = b; cfg.Step3 = c;
            cfg.Save();
            drawnFive = drawnWeek = null;
            RefreshChecks();
            RenderAll();
        }

        void ISettingsHost.SetRefresh(int mins)
        {
            cfg.RefreshMinutes = mins;
            cfg.Save();
            nextFetch = DateTime.Now.AddMinutes(mins);
            RefreshChecks();
        }

        void ISettingsHost.SetSource(string src) { if (cfg.Source != src) SetSource(src); }

        void ISettingsHost.ToggleTokenRefresh()
        {
            cfg.AllowTokenRefresh = !cfg.AllowTokenRefresh;
            cfg.Save();
            RefreshChecks();
            if (cfg.AllowTokenRefresh) StartFetch();
        }

        void ISettingsHost.AskSessionKey() { AskSessionKey(); }
        void ISettingsHost.ClearSessionKey() { cfg.SetSessionKey(""); cfg.Save(); orgId = null; StartFetch(); }
        void ISettingsHost.ShowDetails() { ShowDetails(); }
        void ISettingsHost.OpenUsage() { OpenUsagePage(); }
        void ISettingsHost.Exit() { ExitApp(); }

        // menu cũ (bản ≤ 1.17), không còn mở bằng chuột phải
        void ShowMenuAt(Point screenPt)
        {
            Layered.SetForegroundWindow(pill.Handle);
            menu.Show(screenPt, ToolStripDropDownDirection.AboveRight);
        }

        // màu hover của menu theo mốc cao nhất (null = trung tính)
        Color? AccentColor()
        {
            if (last == null || lastError != null) return null;
            bool light = Palette.LightTaskbar();
            double? p5 = last.FiveHour == null ? null : last.FiveHour.Percent;
            double? p7 = last.Week == null ? null : last.Week.Percent;
            int l5 = Palette.LevelOf(p5, cfg), l7 = Palette.LevelOf(p7, cfg);
            if (l5 == 0 && l7 == 0) return null;
            return l5 >= l7 ? Palette.Level(false, p5, cfg, light, false) : Palette.Level(true, p7, cfg, light, false);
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

        // ------------------------------------------------------------ menu
        ContextMenuStrip BuildMenu()
        {
            var m = new ContextMenuStrip();
            m.ShowImageMargin = false;

            var refresh = new ToolStripMenuItem("Làm mới ngay");
            refresh.Click += delegate { StartFetch(true); };
            m.Items.Add(refresh);

            var open = new ToolStripMenuItem("Mở trang Usage trên claude.ai");
            open.Click += delegate { OpenUsagePage(); };
            m.Items.Add(open);

            // Hiển thị
            var show = new ToolStripMenuItem("Hiển thị");
            miShowPill = new ToolStripMenuItem("Thanh trên taskbar");
            miShowFive = new ToolStripMenuItem("Icon khay: phiên 5 giờ");
            miShowWeek = new ToolStripMenuItem("Icon khay: tuần");
            miShowPill.Click += delegate { cfg.ShowPill = !cfg.ShowPill; SaveVisibility(); };
            miShowFive.Click += delegate { cfg.ShowFiveHour = !cfg.ShowFiveHour; SaveVisibility(); };
            miShowWeek.Click += delegate { cfg.ShowWeek = !cfg.ShowWeek; SaveVisibility(); };
            var resetPos = new ToolStripMenuItem("Đặt lại vị trí thanh");
            resetPos.Click += delegate { pill.ResetPosition(); };
            var resetSize = new ToolStripMenuItem("Đặt lại kích thước thanh (lớn nhất)");
            resetSize.Click += delegate { pill.ResetSize(); };
            var dragHint = new ToolStripMenuItem("Mẹo: kéo giữa thanh để di chuyển");
            dragHint.Enabled = false;
            var sizeHint = new ToolStripMenuItem("Mẹo: kéo mép trái/phải (hoặc Ctrl + lăn chuột) để đổi cỡ");
            sizeHint.Enabled = false;
            show.DropDownItems.Add(miShowPill);
            show.DropDownItems.Add(miShowFive);
            show.DropDownItems.Add(miShowWeek);
            show.DropDownItems.Add(new ToolStripSeparator());
            show.DropDownItems.Add(resetPos);
            show.DropDownItems.Add(resetSize);
            show.DropDownItems.Add(dragHint);
            show.DropDownItems.Add(sizeHint);
            m.Items.Add(show);

            // Hiệu ứng (bản 1.7)
            var fx = new ToolStripMenuItem("Hiệu ứng");
            miMascot = new ToolStripMenuItem("Hiện linh vật trước vòng 5 giờ");
            miMascot.Click += delegate { cfg.ShowMascot = !cfg.ShowMascot; SaveEffects(); };
            miFxChange = new ToolStripMenuItem("Chuyển động khi số liệu đổi");
            miFxActivity = new ToolStripMenuItem("Chấm báo Claude Code đang chạy");
            miFxReset = new ToolStripMenuItem("Hiệu ứng khi giới hạn đặt lại");
            miFxChange.Click += delegate { cfg.AnimateChanges = !cfg.AnimateChanges; SaveEffects(); };
            miFxActivity.Click += delegate { cfg.ShowActivity = !cfg.ShowActivity; SaveEffects(); };
            miFxReset.Click += delegate { cfg.ResetEffect = !cfg.ResetEffect; SaveEffects(); };
            var demoChange = new ToolStripMenuItem("Xem thử: số liệu đổi");
            demoChange.Click += delegate { pill.DemoChange(); };
            var demoReset = new ToolStripMenuItem("Xem thử: giới hạn đặt lại");
            demoReset.Click += delegate { pill.DemoReset(); };
            var fxHint = new ToolStripMenuItem("Tự tắt chuyển động nếu Windows tắt Animation effects");
            fxHint.Enabled = false;
            fx.DropDownItems.Add(miFxChange);
            fx.DropDownItems.Add(miFxActivity);
            fx.DropDownItems.Add(miFxReset);
            fx.DropDownItems.Add(new ToolStripSeparator());
            fx.DropDownItems.Add(demoChange);
            fx.DropDownItems.Add(demoReset);
            var demoBusy = new ToolStripMenuItem("Xem thử: Claude đang chạy");
            demoBusy.Click += delegate { pill.DemoBusy(); };
            var demoSleep = new ToolStripMenuItem("Xem thử: mèo ngủ");
            demoSleep.Click += delegate { pill.DemoSleep(); };
            fx.DropDownItems.Add(demoBusy);
            fx.DropDownItems.Add(demoSleep);
            fx.DropDownItems.Add(fxHint);
            // Linh vật (bản 1.16): bật/tắt và chọn con vật
            var pet = new ToolStripMenuItem("Linh vật");
            pet.DropDownItems.Add(miMascot);
            pet.DropDownItems.Add(new ToolStripSeparator());
            for (int i = 0; i < MascotSprites.Kinds.Length; i++)
            {
                string kind = MascotSprites.Kinds[i];
                var it = new ToolStripMenuItem(MascotSprites.KindNames[i]);
                it.Tag = kind;
                it.Enabled = MascotSprites.Has(kind);
                it.Click += delegate { ChooseMascot(kind); };
                miKinds.Add(it);
                pet.DropDownItems.Add(it);
            }
            var petHint = new ToolStripMenuItem("Mẹo: bấm vào linh vật để nó phản ứng");
            petHint.Enabled = false;
            pet.DropDownItems.Add(new ToolStripSeparator());
            pet.DropDownItems.Add(petHint);
            m.Items.Add(pet);

            // Trang trí theo mùa và ngày lễ (bản 1.17)
            var deco = new ToolStripMenuItem("Trang trí");
            Action<string, string> addDeco = (label, tag) =>
            {
                var it = new ToolStripMenuItem(label);
                it.Tag = tag;
                it.Click += delegate { ChooseDecor(tag); };
                miDeco.Add(it);
                deco.DropDownItems.Add(it);
            };
            addDeco("Tự động theo ngày", "auto");
            addDeco("Tắt", "off");
            deco.DropDownItems.Add(new ToolStripSeparator());
            for (int i = 0; i < Decor.Keys.Length; i++) addDeco(Decor.Names[i], Decor.Keys[i]);
            deco.DropDownItems.Add(new ToolStripSeparator());
            miDecoPill = new ToolStripMenuItem("Hạt rơi quanh thanh taskbar");
            miDecoPill.Click += delegate { cfg.DecorPill = !cfg.DecorPill; cfg.Save(); RefreshChecks(); pill.DecorChanged(); };
            deco.DropDownItems.Add(miDecoPill);
            miDecoToday = new ToolStripMenuItem("Hôm nay: " + Decor.NameOf(Decor.AutoKey(DateTime.Now)));
            miDecoToday.Enabled = false;
            deco.DropDownItems.Add(miDecoToday);
            m.Items.Add(deco);
            m.Items.Add(fx);

            // Mốc đổi màu
            var steps = new ToolStripMenuItem("Mốc đổi màu");
            var legend = new ToolStripMenuItem("Màu gốc → vàng → cam → đỏ");
            legend.Enabled = false;
            steps.DropDownItems.Add(legend);
            steps.DropDownItems.Add(new ToolStripSeparator());
            foreach (var preset in new[] { new[] { 50, 75, 90 }, new[] { 60, 80, 95 }, new[] { 40, 70, 90 }, new[] { 30, 60, 85 } })
            {
                int[] p = preset;
                string label = p[0] + "% · " + p[1] + "% · " + p[2] + "%" + (p[0] == 50 && p[1] == 75 ? "  (mặc định)" : "");
                var it = new ToolStripMenuItem(label);
                it.Tag = p;
                it.Click += delegate
                {
                    cfg.Step1 = p[0]; cfg.Step2 = p[1]; cfg.Step3 = p[2];
                    cfg.Save();
                    drawnFive = drawnWeek = null;
                    RefreshChecks();
                    RenderAll();
                };
                miSteps.Add(it);
                steps.DropDownItems.Add(it);
            }
            m.Items.Add(steps);

            // Tần suất
            var freq = new ToolStripMenuItem("Cập nhật mỗi");
            foreach (int mins in new[] { 5, 10, 15, 30 })
            {
                int captured = mins;
                var it = new ToolStripMenuItem(mins + " phút");
                it.Tag = mins;
                it.Click += delegate
                {
                    cfg.RefreshMinutes = captured;
                    cfg.Save();
                    nextFetch = DateTime.Now.AddMinutes(captured);
                    RefreshChecks();
                };
                miRefresh.Add(it);
                freq.DropDownItems.Add(it);
            }
            m.Items.Add(freq);

            // Nguồn
            var src = new ToolStripMenuItem("Nguồn dữ liệu");
            miSrcAuto = new ToolStripMenuItem("Tự động (Claude Code, rồi claude.ai)");
            miSrcCode = new ToolStripMenuItem("Chỉ Claude Code");
            miSrcWeb = new ToolStripMenuItem("Chỉ claude.ai (sessionKey)");
            miSrcAuto.Click += delegate { SetSource("auto"); };
            miSrcCode.Click += delegate { SetSource("claudecode"); };
            miSrcWeb.Click += delegate { SetSource("web"); };
            src.DropDownItems.Add(miSrcAuto);
            src.DropDownItems.Add(miSrcCode);
            src.DropDownItems.Add(miSrcWeb);
            src.DropDownItems.Add(new ToolStripSeparator());
            var key = new ToolStripMenuItem("Nhập sessionKey claude.ai…");
            key.Click += delegate { AskSessionKey(); };
            src.DropDownItems.Add(key);
            var clearKey = new ToolStripMenuItem("Xóa sessionKey đã lưu");
            clearKey.Click += delegate { cfg.SetSessionKey(""); cfg.Save(); orgId = null; StartFetch(); };
            src.DropDownItems.Add(clearKey);
            src.DropDownItems.Add(new ToolStripSeparator());
            miTokenRefresh = new ToolStripMenuItem("Tự làm mới token Claude Code khi hết hạn");
            miTokenRefresh.Click += delegate
            {
                cfg.AllowTokenRefresh = !cfg.AllowTokenRefresh;
                cfg.Save();
                RefreshChecks();
                if (cfg.AllowTokenRefresh) StartFetch();
            };
            src.DropDownItems.Add(miTokenRefresh);
            m.Items.Add(src);

            var details = new ToolStripMenuItem("Chi tiết và chẩn đoán…");
            details.Click += delegate { ShowDetails(); };
            m.Items.Add(details);

            miAutostart = new ToolStripMenuItem("Khởi động cùng Windows");
            miAutostart.Click += delegate { SetAutostart(!IsAutostart()); RefreshChecks(); };
            m.Items.Add(miAutostart);

            m.Items.Add(new ToolStripSeparator());
            var exit = new ToolStripMenuItem("Thoát");
            exit.Click += delegate { ExitApp(); };
            m.Items.Add(exit);

            m.Opening += delegate { RefreshChecks(); };
            return m;
        }

        void ChooseDecor(string tag)
        {
            cfg.DecorMode = tag;
            cfg.Save();
            RefreshChecks();
            pill.DecorChanged();
        }

        void ChooseMascot(string kind)
        {
            cfg.MascotKind = kind;
            cfg.ShowMascot = true;
            MascotSprites.SetCurrent(kind);
            cfg.Save();
            RefreshChecks();
            pill.BumpMascot();
        }

        void SaveEffects()
        {
            cfg.Save();
            RefreshChecks();
            pill.RenderNow();
        }

        void SaveVisibility()
        {
            ApplyVisibility();
            cfg.Save();
            RefreshChecks();
            RenderAll();
        }

        void RefreshChecks()
        {
            miShowPill.Checked = cfg.ShowPill;
            miShowFive.Checked = cfg.ShowFiveHour;
            miShowWeek.Checked = cfg.ShowWeek;
            miFxChange.Checked = cfg.AnimateChanges;
            miFxActivity.Checked = cfg.ShowActivity;
            miFxReset.Checked = cfg.ResetEffect;
            miMascot.Checked = cfg.ShowMascot;
            foreach (var it in miKinds) it.Checked = (string)it.Tag == cfg.MascotKind;
            foreach (var it in miDeco) it.Checked = (string)it.Tag == (string.IsNullOrEmpty(cfg.DecorMode) ? "auto" : cfg.DecorMode);
            if (miDecoPill != null) miDecoPill.Checked = cfg.DecorPill;
            if (miDecoToday != null) miDecoToday.Text = "Hôm nay: " + Decor.NameOf(Decor.AutoKey(DateTime.Now));
            foreach (var it in miRefresh) it.Checked = ((int)it.Tag) == cfg.RefreshMinutes;
            foreach (var it in miSteps)
            {
                var p = (int[])it.Tag;
                it.Checked = p[0] == cfg.Step1 && p[1] == cfg.Step2 && p[2] == cfg.Step3;
            }
            miSrcAuto.Checked = cfg.Source == "auto";
            miSrcCode.Checked = cfg.Source == "claudecode";
            miSrcWeb.Checked = cfg.Source == "web";
            miAutostart.Checked = IsAutostart();
            miTokenRefresh.Checked = cfg.AllowTokenRefresh;
        }

        void SetSource(string s)
        {
            cfg.Source = s;
            cfg.Save();
            RefreshChecks();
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

        // ------------------------------------------------------------ lấy dữ liệu
        void OnTick()
        {
            // khi một giới hạn vừa qua giờ đặt lại: lấy số mới MỘT lần (không lặp lại nếu lần đó lỗi, và tôn trọng thời gian tạm hoãn)
            if (last != null && DateTime.Now >= rateUntil)
            {
                foreach (var w in new[] { last.FiveHour, last.Week })
                    if (w != null && w.ResetsAt.HasValue && DateTime.Now > w.ResetsAt.Value.AddSeconds(60)
                        && lastOkAt < w.ResetsAt.Value
                        && resetHandled.Add(w.Key + "|" + w.ResetsAt.Value.ToString("o")))
                        nextFetch = DateTime.Now;
            }
            if (!fetching && DateTime.Now >= nextFetch) StartFetch();
            RenderAll();
        }

        void StartFetch() { StartFetch(false); }

        void StartFetch(bool userAction)
        {
            if (fetching) return;
            if (userAction)
            {
                if (DateTime.Now < rateUntil)
                {
                    Flash("Đang tạm hoãn tới " + rateUntil.ToString("HH:mm") + " để Anthropic không chặn thêm");
                    return;
                }
                if ((DateTime.Now - lastCallAt).TotalSeconds < 60)
                {
                    Flash("Vừa cập nhật xong — thử lại sau khoảng 1 phút");
                    return;
                }
            }
            lastCallAt = DateTime.Now;
            fetching = true;
            string source = cfg.Source;
            string key = cfg.GetSessionKey();
            string org = orgId;
            bool allowRefresh = cfg.AllowTokenRefresh;
            popup.SetData(View(), lastOkAt, lastError, true, CurrentNote());
            Task.Factory.StartNew(() =>
            {
                FetchResult r;
                try { r = UsageClient.Fetch(source, key, org, allowRefresh); }
                catch (Exception e) { r = new FetchResult(); r.Ok = false; r.Error = e.Message; }
                try { ui.BeginInvoke((Action)(() => OnFetched(r))); } catch { }
            });
        }

        void Flash(string msg)
        {
            flashNote = msg;
            flashUntil = DateTime.Now.AddSeconds(8);
            RenderAll();
        }

        void OnFetched(FetchResult r)
        {
            fetching = false;
            if (r.Ok)
            {
                last = r;
                lastOkAt = DateTime.Now;
                lastError = null;
                if (r.OrgId != null) orgId = r.OrgId;
                backoffMin = 0;
                rateUntil = DateTime.MinValue;
                rateNote = null;
                nextFetch = DateTime.Now.AddMinutes(cfg.RefreshMinutes);
                CheckWarnings(r);
                SaveCache();
            }
            else if (r.RateLimited)
            {
                // bị 429: giãn cách tăng dần, không gọi lại trước rateUntil; vẫn giữ và tô màu số cũ
                backoffMin = backoffMin == 0 ? 10 : Math.Min(60, backoffMin * 2);
                int waitSec = Math.Max(backoffMin * 60, r.RetryAfterSec);
                rateUntil = DateTime.Now.AddSeconds(waitSec);
                nextFetch = rateUntil;
                if (last != null)
                {
                    lastError = null;
                    rateNote = "Anthropic đang tạm giới hạn tần suất. Đang hiện số lúc " + lastOkAt.ToString("HH:mm") + ", sẽ thử lại lúc " + rateUntil.ToString("HH:mm") + ".";
                }
                else
                {
                    lastError = r.Error + " | Sẽ tự thử lại lúc " + rateUntil.ToString("HH:mm") + " (đừng bấm Làm mới liên tục)";
                }
                SaveCache();
            }
            else
            {
                lastError = r.Error;
                if (r.Error != null && r.Error.Contains("sessionKey")) orgId = null;
                nextFetch = DateTime.Now.AddMinutes(Math.Min(cfg.RefreshMinutes, 5));
            }
            RenderAll();
        }

        // thông báo một lần khi vượt mốc cam và mốc đỏ trong mỗi chu kỳ
        void CheckWarnings(FetchResult r)
        {
            foreach (var w in new[] { r.FiveHour, r.Week })
            {
                if (w == null || !w.Percent.HasValue) continue;
                int lvl = Palette.LevelOf(w.Percent, cfg);
                if (lvl < 2) continue;
                string id = w.Key + "|" + lvl + "|" + (w.ResetsAt.HasValue ? w.ResetsAt.Value.ToString("o") : "");
                if (!warned.Add(id)) continue;
                string name = w.Key == "five_hour" ? "phiên 5 giờ" : "tuần";
                string msg = string.Format("Đã dùng {0}% giới hạn {1}.", Math.Round(w.Percent.Value), name);
                if (w.ResetsAt.HasValue) msg += " Đặt lại " + ResetLabel(w.ResetsAt.Value) + ".";
                Notify(lvl == 3 ? "Claude sắp chạm giới hạn" : "Claude: mức dùng đang cao", msg);
            }
        }

        void Notify(string title, string msg)
        {
            // thông báo của Windows cần một icon khay đang hiện: nếu đang tắt thì hiện tạm 15 giây
            NotifyIcon ni = iconFive.Visible ? iconFive : (iconWeek.Visible ? iconWeek : iconFive);
            bool temp = !ni.Visible;
            if (temp) ni.Visible = true;
            ni.ShowBalloonTip(8000, title, msg, ToolTipIcon.Warning);
            if (temp)
            {
                var t = new System.Windows.Forms.Timer();
                t.Interval = 15000;
                t.Tick += delegate { t.Stop(); t.Dispose(); ApplyVisibility(); };
                t.Start();
            }
        }

        // ------------------------------------------------------------ hiển thị
        // bản sao để hiển thị: giới hạn nào đã qua giờ đặt lại thì hiện "—" thay vì số cũ của chu kỳ trước
        static UsageWindow Fresh(UsageWindow w)
        {
            if (w == null || !w.ResetsAt.HasValue || DateTime.Now < w.ResetsAt.Value) return w;
            var c = new UsageWindow();
            c.Key = w.Key;
            return c;
        }

        FetchResult View()
        {
            if (last == null) return null;
            var v = new FetchResult();
            v.Ok = true;
            v.Source = last.Source;
            v.FiveHour = Fresh(last.FiveHour);
            v.Week = Fresh(last.Week);
            foreach (var w in last.Others) v.Others.Add(Fresh(w));
            return v;
        }

        string CurrentNote()
        {
            if (flashNote != null && DateTime.Now < flashUntil) return flashNote;
            flashNote = null;
            return rateNote;
        }

        void RenderAll()
        {
            bool stale = lastError != null;
            var view = View();
            string note = CurrentNote();
            UsageWindow five = view != null ? view.FiveHour : null;
            UsageWindow week = view != null ? view.Week : null;

            SetIcon(iconFive, ref hFive, ref drawnFive, five, false, stale);
            SetIcon(iconWeek, ref hWeek, ref drawnWeek, week, true, stale);

            iconFive.Text = Clip("Claude 5 giờ: " + Describe(five, true));
            iconWeek.Text = Clip("Claude tuần: " + Describe(week, true));

            // tooltip của thanh: không giới hạn 63 ký tự như icon khay
            var tip = new StringBuilder();
            tip.AppendLine("Phiên 5 giờ: " + Describe(five, true));
            tip.AppendLine("Tuần: " + Describe(week, true));
            if (view != null)
                foreach (var w in view.Others) tip.AppendLine(PrettyName(w.Key) + ": " + Describe(w, true));
            if (note != null && lastError == null) tip.AppendLine("ⓘ " + note);
            tip.Append(lastError != null ? "⚠ " + FirstPart(lastError) : (last != null ? "Cập nhật lúc " + lastOkAt.ToString("HH:mm") : "Đang tải…"));
            pill.SetData(five, week, stale, tip.ToString());
            popup.SetData(view, lastOkAt, lastError, fetching, note);
        }

        static string FirstPart(string err)
        {
            string s = err.Split(new[] { " | " }, StringSplitOptions.None)[0];
            return s.Length > 90 ? s.Substring(0, 89) + "…" : s;
        }

        static string PrettyName(string key)
        {
            string s = key.StartsWith("seven_day_") ? key.Substring(10) : key;
            if (s == "oauth_apps") return "Tuần · ứng dụng OAuth";
            if (s.Length > 0) s = char.ToUpper(s[0]) + s.Substring(1).Replace('_', ' ');
            return "Tuần · " + s;
        }

        static string Describe(UsageWindow w, bool shortForm)
        {
            if (w == null || !w.Percent.HasValue) return "—";
            string s = Math.Round(w.Percent.Value) + "%";
            if (w.ResetsAt.HasValue)
            {
                if (shortForm)
                    s += " · reset " + ResetLabel(w.ResetsAt.Value) + " (còn " + Countdown(w.ResetsAt.Value) + ")";
                else
                    s += "   — đặt lại " + ResetLabel(w.ResetsAt.Value) + " (còn " + Countdown(w.ResetsAt.Value) + ")";
            }
            return s;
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
            if (d.TotalMinutes < 1) return "<1m";
            if (d.TotalDays >= 1) return string.Format("{0}d{1}h", (int)d.TotalDays, d.Hours);
            if (d.TotalHours >= 1) return string.Format("{0}h{1:00}m", (int)d.TotalHours, d.Minutes);
            return string.Format("{0}m", d.Minutes);
        }

        static string Clip(string s)
        {
            return s.Length <= 63 ? s : s.Substring(0, 62) + "…";
        }

        // icon khay (tùy chọn): cùng phong cách vòng tiến độ + số
        void SetIcon(NotifyIcon ni, ref IntPtr handle, ref string drawn, UsageWindow w, bool isWeek, bool stale)
        {
            bool light = Palette.LightTaskbar();
            double? pct = w == null ? null : w.Percent;
            Color c = Palette.Level(isWeek, pct, cfg, light, stale);
            string text = pct.HasValue ? ((int)Math.Round(pct.Value)).ToString(CultureInfo.InvariantCulture) : (lastError != null ? "!" : "…");
            string sig = text + "|" + c.ToArgb() + "|" + light + "|" + SystemInformation.SmallIconSize.Width + "|" + (pct.HasValue ? Math.Round(pct.Value) : -1);
            if (sig == drawn && handle != IntPtr.Zero) return;
            drawn = sig;
            IntPtr newHandle = DrawIcon(text, pct, c, Palette.Text(light), light);
            Icon old = ni.Icon;
            ni.Icon = Icon.FromHandle(newHandle);
            if (old != null) old.Dispose();
            if (handle != IntPtr.Zero) DestroyIcon(handle);
            handle = newHandle;
        }

        static IntPtr DrawIcon(string text, double? pct, Color ringColor, Color textColor, bool light)
        {
            int s = SystemInformation.SmallIconSize.Width;
            if (s < 16) s = 16;
            using (var bmp = new Bitmap(s, s))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                float stroke = Math.Max(1.6f, s / 9f);
                var r = new RectangleF(stroke / 2, stroke / 2, s - stroke, s - stroke);
                using (var track = new Pen(light ? Color.FromArgb(50, 0, 0, 0) : Color.FromArgb(60, 255, 255, 255), stroke))
                    g.DrawEllipse(track, r);
                if (pct.HasValue && pct.Value > 0)
                {
                    float sweep = (float)Math.Min(360.0, 360.0 * pct.Value / 100.0);
                    using (var arc = new Pen(ringColor, stroke))
                    {
                        arc.StartCap = LineCap.Round;
                        arc.EndCap = LineCap.Round;
                        if (sweep >= 359.9f) g.DrawEllipse(arc, r); else g.DrawArc(arc, r, -90f, Math.Max(sweep, 1f));
                    }
                }
                var sf = new StringFormat(StringFormat.GenericTypographic);
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                float maxW = s - stroke * 2.4f;
                float size = s * (text.Length >= 3 ? 0.4f : 0.5f);
                Font font = null;
                while (true)
                {
                    if (font != null) font.Dispose();
                    font = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel);
                    var sz = g.MeasureString(text, font, 1000, sf);
                    if (sz.Width <= maxW || size <= 5) break;
                    size -= 0.5f;
                }
                using (font)
                using (var fb = new SolidBrush(textColor))
                    g.DrawString(text, font, fb, new RectangleF(0, 0.5f, s, s), sf);
                return bmp.GetHicon();
            }
        }
    }
}
