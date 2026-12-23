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
    // ------------------------------------------------------------------ bảng thông tin (bấm chuột trái)
    // các thao tác mà bảng cài đặt (bản 1.18) gọi về ứng dụng
    interface ISettingsHost
    {
        bool Autostart { get; }
        bool HasSessionKey { get; }
        void ToggleAutostart();
        void SetLang(string lang);
        void ToggleShow(string which);
        void ResetPillPos();
        void ResetPillSize();
        void ToggleMascot();
        void ToggleWalk();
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
}
