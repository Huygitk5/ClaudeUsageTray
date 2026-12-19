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

    static partial class Decor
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
    }
}
