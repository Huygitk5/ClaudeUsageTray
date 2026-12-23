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

        // ---- dáng đi (bản 1.21): <tên>-walk.png, 8 ô cùng cỡ, mặt hướng sang phải
        public const int WalkCount = 8;

        static Bitmap WalkSheet { get { return LoadSheet((LoadSheet(current) != null ? current : "meo") + "-walk"); } }
        public static bool WalkAvailable { get { return Available && WalkSheet != null; } }

        public static Bitmap GetWalk(int frame, int h)
        {
            return Cell(WalkSheet, Math.Max(0, Math.Min(WalkCount - 1, frame)), WalkCount, h, 100);
        }

        // ảnh của một tư thế ở chiều cao h pixel; thu nhỏ chất lượng cao một lần rồi giữ lại
        public static Bitmap Get(int pose, int h)
        {
            return Cell(Sheet, Math.Max(0, Math.Min(Count - 1, pose)), Count, h, 0);
        }

        static Bitmap Cell(Bitmap sheet, int index, int count, int h, int keyBase)
        {
            if (sheet == null || h < 4) return null;
            long key = (long)(keyBase + index) * 100000 + h;
            Bitmap bmp;
            if (cache.TryGetValue(key, out bmp)) return bmp;
            if (cache.Count > 60)
            {
                foreach (var b in cache.Values) b.Dispose();
                cache.Clear();
            }
            float cw = sheet.Width / (float)count;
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
                g.DrawImage(sheet, new Rectangle(0, 0, w, h), index * cw, 0, cw, sheet.Height, GraphicsUnit.Pixel, ia);
            }
            cache[key] = bmp;
            return bmp;
        }
    }
}
