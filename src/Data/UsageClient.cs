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
                            if (e.Status == 429) { rateLimited = true; retryAfter = Math.Max(retryAfter, e.RetryAfterSec); errors.Add("Claude Code: " + L.T("Anthropic đang tạm giới hạn tần suất (429)")); }
                            else if (msg.Contains("user:profile") || msg.Contains("scope"))
                                errors.Add(L.T("Token Claude Code thiếu quyền user:profile (thường do dùng 'claude setup-token'). Chạy claude → /logout → /login để đăng nhập lại"));
                            else if (e.Status == 401)
                                errors.Add(L.F("Token Claude Code hết hạn/không hợp lệ (401: {0}). Mở Claude Code để đăng nhập lại", msg));
                            else
                                errors.Add("Claude Code: HTTP " + e.Status + " — " + msg);
                        }
                        catch (Exception e) { errors.Add("Claude Code: " + e.Message); }
                        break;
                    }
                }
                else if (source == "claudecode")
                {
                    errors.Add(L.T("Không thấy đăng nhập Claude Code (%USERPROFILE%\\.claude\\.credentials.json)"));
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
                            if (org == null) throw new Exception(L.T("không tìm thấy tổ chức"));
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
                            errors.Add(L.T("sessionKey hết hạn — dán lại sessionKey mới"));
                        else if (e.Status == 403)
                            errors.Add(L.F("claude.ai từ chối (403: {0}) — thử sessionKey mới", e.ApiMessage));
                        else
                            errors.Add("claude.ai: HTTP " + e.Status + " — " + e.ApiMessage);
                    }
                    catch (Exception e) { errors.Add("claude.ai: " + e.Message); }
                }
                else if (source == "web")
                {
                    errors.Add(L.T("Chưa nhập sessionKey claude.ai"));
                }
            }

            if (errors.Count == 0)
                errors.Add(L.T("Chưa có nguồn dữ liệu: đăng nhập Claude Code hoặc nhập sessionKey claude.ai"));
            else if (source == "auto" && string.IsNullOrEmpty(sessionKey))
                errors.Add(L.T("Có thể dùng cách khác: Cài đặt → Dữ liệu → Nhập sessionKey claude.ai"));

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
                        if (r == null || !r.ContainsKey("access_token")) { lastErr = L.T("phản hồi làm mới token không hợp lệ"); continue; }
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
                            return L.F("Đã làm mới token nhưng không ghi lại được file đăng nhập ({0}). Có thể phải đăng nhập lại Claude Code", we.Message);
                        }
                        return null;
                    }
                    catch (HttpError e)
                    {
                        string m = e.ApiMessage;
                        lastErr = "HTTP " + e.Status + " — " + m;
                        if (m.Contains("invalid_grant"))
                            return L.T("Refresh token Claude Code đã hết hạn — mở Claude Code và đăng nhập lại (/login)");
                        if (e.Status != 400 && e.Status != 404 && e.Status != 415) break; // lỗi khác: thử URL tiếp theo
                    }
                    catch (Exception e) { lastErr = e.Message; break; }
                }
            }
            return L.F("Không tự làm mới được token Claude Code ({0}). Mở Claude Code để đăng nhập lại", lastErr);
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
            if (root == null) throw new Exception(L.T("phản hồi không hợp lệ"));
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
                throw new Exception(L.T("tài khoản không trả về giới hạn 5 giờ/tuần"));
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
            if (resp == null) return new Exception(L.F("lỗi mạng ({0})", ex.Status));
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
}
