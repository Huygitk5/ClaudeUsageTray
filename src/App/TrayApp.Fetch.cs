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
    partial class TrayApp
    {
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
                    Flash(L.F("Đang tạm hoãn tới {0} để Anthropic không chặn thêm", rateUntil.ToString("HH:mm")));
                    return;
                }
                if ((DateTime.Now - lastCallAt).TotalSeconds < 60)
                {
                    Flash(L.T("Vừa cập nhật xong — thử lại sau khoảng 1 phút"));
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

        string RateNote()
        {
            return L.F("Anthropic đang tạm giới hạn tần suất. Đang hiện số lúc {0}, sẽ thử lại lúc {1}.", lastOkAt.ToString("HH:mm"), rateUntil.ToString("HH:mm"));
        }

        string RetryText()
        {
            return L.F("Sẽ tự thử lại lúc {0} (đừng bấm Làm mới liên tục)", rateUntil.ToString("HH:mm"));
        }

        string RateError() { return L.T("Anthropic đang tạm giới hạn tần suất (429)") + " | " + RetryText(); }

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
                    rateNote = RateNote();
                }
                else
                {
                    lastError = r.Error + " | " + RetryText();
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
                string msg = L.F(w.Key == "five_hour" ? L.T("Đã dùng {0}% giới hạn phiên 5 giờ.") : L.T("Đã dùng {0}% giới hạn tuần."), Math.Round(w.Percent.Value));
                if (w.ResetsAt.HasValue) msg += " " + L.F("Đặt lại {0}.", ResetLabel(w.ResetsAt.Value));
                Notify(lvl == 3 ? L.T("Claude sắp chạm giới hạn") : L.T("Claude: mức dùng đang cao"), msg);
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
    }
}
