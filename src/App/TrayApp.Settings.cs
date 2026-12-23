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
        // ------------------------------------------------------------ các thao tác của bảng cài đặt (bản 1.18)
        bool ISettingsHost.Autostart { get { return IsAutostart(); } }
        bool ISettingsHost.HasSessionKey { get { return !string.IsNullOrEmpty(cfg.SessionKeyProtected); } }
        void ISettingsHost.ToggleAutostart() { SetAutostart(!IsAutostart()); }

        void ISettingsHost.SetLang(string lang)
        {
            if (cfg.Lang == lang) return;
            cfg.Lang = lang;
            cfg.Save();
            L.Set(lang);
            // các câu đã ghép sẵn bằng ngôn ngữ cũ: dựng lại, hoặc (lỗi lấy số liệu) thử lại để có câu mới
            flashNote = null;
            if (rateNote != null) rateNote = RateNote();
            if (lastError != null)
            {
                if (DateTime.Now < rateUntil) lastError = RateError();
                else
                {
                    var again = lastCallAt.AddSeconds(60);
                    nextFetch = again > DateTime.Now ? again : DateTime.Now;
                }
            }
            RenderAll();
        }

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
        void ISettingsHost.ToggleWalk() { cfg.MascotWalk = !cfg.MascotWalk; cfg.Save(); }
        void ISettingsHost.ChooseMascot(string kind) { ChooseMascot(kind); }
        void ISettingsHost.ChooseDecor(string tag) { ChooseDecor(tag); }
        void ISettingsHost.ToggleDecorPill() { cfg.DecorPill = !cfg.DecorPill; cfg.Save(); pill.DecorChanged(); }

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
            else if (which == "walk") pill.DemoWalk();
        }

        void ISettingsHost.SetSteps(int a, int b, int c)
        {
            cfg.Step1 = a; cfg.Step2 = b; cfg.Step3 = c;
            cfg.Save();
            drawnFive = drawnWeek = null;
           
            RenderAll();
        }

        void ISettingsHost.SetRefresh(int mins)
        {
            cfg.RefreshMinutes = mins;
            cfg.Save();
            nextFetch = DateTime.Now.AddMinutes(mins);
           
        }

        void ISettingsHost.SetSource(string src) { if (cfg.Source != src) SetSource(src); }

        void ISettingsHost.ToggleTokenRefresh()
        {
            cfg.AllowTokenRefresh = !cfg.AllowTokenRefresh;
            cfg.Save();
           
            if (cfg.AllowTokenRefresh) StartFetch();
        }

        void ISettingsHost.AskSessionKey() { AskSessionKey(); }
        void ISettingsHost.ClearSessionKey() { cfg.SetSessionKey(""); cfg.Save(); orgId = null; StartFetch(); }
        void ISettingsHost.ShowDetails() { ShowDetails(); }
        void ISettingsHost.OpenUsage() { OpenUsagePage(); }
        void ISettingsHost.Exit() { ExitApp(); }
    }
}
