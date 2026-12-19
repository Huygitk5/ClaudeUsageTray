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
    partial class UsagePopup
    {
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
    }
}
