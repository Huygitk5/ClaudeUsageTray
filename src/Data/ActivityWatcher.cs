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
}
