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

        // màu thẻ nhiệt độ (°C): CPU xanh dương, GPU xanh lá; nóng thì cam rồi đỏ
        public static Color Temp(bool gpu, double? c, bool light)
        {
            if (!c.HasValue) return light ? Hex(0x8A8A8A) : Hex(0x8F96A3);
            if (c.Value >= 95) return light ? Hex(0xD93030) : Hex(0xFF5A5A);
            if (c.Value >= 85) return light ? Hex(0xDD6418) : Hex(0xFF8A3D);
            if (gpu) return light ? Hex(0x1E9E4A) : Hex(0x5FE08A);
            return light ? Hex(0x2F6FE0) : Hex(0x5B8CFF);
        }

        public static Color Text(bool light) { return light ? Hex(0x1A1A1A) : Hex(0xF2F2F2); }
    }
}
