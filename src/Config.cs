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
        public bool MascotWalk { get; set; }           // linh vật thỉnh thoảng đi dạo dọc taskbar
        public string DecorMode { get; set; }          // auto | off | tên một chủ đề (spring, tet, noel…)
        public bool DecorPill { get; set; }            // hạt rơi quanh thanh taskbar

        public string Lang { get; set; }               // auto (theo Windows) | vi | en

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
            Lang = "auto";
            MascotWalk = true;
            ConfigVersion = 11;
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
                        if (c.ConfigVersion < 10) { c.Lang = "vi"; c.ConfigVersion = 10; } // người dùng cũ: giữ tiếng Việt
                        if (c.ConfigVersion < 11) { c.MascotWalk = true; c.ConfigVersion = 11; }
                        if (Array.IndexOf(L.Modes, c.Lang) < 0) c.Lang = "auto";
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
}
