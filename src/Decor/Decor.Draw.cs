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
    static partial class Decor
    {
        public static void DrawShapes(Graphics g, List<DecoShape> list)
        {
            foreach (var sh in list)
            {
                if (sh.Fill != Color.Empty)
                    using (var b = new SolidBrush(sh.Fill)) g.FillPath(b, sh.Path);
                if (sh.Stroke != Color.Empty && sh.Sw > 0)
                    using (var p = new Pen(sh.Stroke, sh.Sw))
                    {
                        p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                        g.DrawPath(p, sh.Path);
                    }
            }
        }

        // góc bảng: khung 220x90, vẽ rộng w px, mép phải tại x
        public static void DrawCorner(Graphics g, DecoTheme t, float right, float top, float w)
        {
            if (t == null || t.Corner.Count == 0) return;
            var st = g.Save();
            float k = w / 220f;
            g.TranslateTransform(right - w, top);
            g.ScaleTransform(k, k);
            DrawShapes(g, t.Corner);
            g.Restore(st);
        }

        // hạt rơi trong vùng area; time tính bằng giây; motion=false thì đứng yên
        public static void DrawParticles(Graphics g, DecoTheme t, RectangleF area, double time, int count, float size, bool motion, int alpha = 230)
        {
            if (t == null) return;
            for (int i = 0; i < count; i++)
            {
                string kind = t.Kinds[i % t.Kinds.Length];
                Color col = t.Colors[i % t.Colors.Length];
                float sz = size * (11 + (i * 7) % 9) / 24f;
                double fx = ((i * 37 + 5) % 96) / 100.0, fy = ((i * 53 + 11) % 88) / 100.0;
                double dur = 6 + (i % 4) * 1.3, ph = i * 0.73;
                double tt = motion ? time : 0;
                float x, y, rot = 0, sc = 1; double a = 1;
                switch (t.Anim)
                {
                    case "rise":
                        {
                            double p = ((tt + ph) / dur + fy) % 1;
                            y = (float)(area.Bottom + sz - p * (area.Height + 2 * sz));
                            x = (float)(area.Left + fx * area.Width + 6 * Math.Sin(p * 6.28 * 1.5 + i));
                            rot = (float)(12 * Math.Sin(p * 6.28 + i));
                            break;
                        }
                    case "twinkle":
                        {
                            double d2 = 1.6 + (i % 3) * 0.5, p = ((tt + ph) / d2) % 1;
                            x = (float)(area.Left + fx * area.Width); y = (float)(area.Top + fy * area.Height);
                            double w = 0.5 - 0.5 * Math.Cos(p * 2 * Math.PI);
                            sc = (float)(0.45 + 0.7 * w); a = 0.35 + 0.65 * w;
                            break;
                        }
                    case "burst":
                        {
                            double d2 = 1.6 + (i % 3) * 0.5, p = ((tt + ph) / d2) % 1;
                            x = (float)(area.Left + fx * area.Width); y = (float)(area.Top + fy * area.Height);
                            if (!motion) { sc = 1; a = 1; break; }
                            sc = (float)(0.2 + 1.5 * p); a = p < 0.25 ? p / 0.25 : 1 - (p - 0.25) / 0.75;
                            break;
                        }
                    default:
                        {
                            double p = ((tt + ph) / dur + fy) % 1;
                            y = (float)(area.Top - sz + p * (area.Height + 2 * sz));
                            x = (float)(area.Left + fx * area.Width + 10 * Math.Sin(p * 6.28 + i));
                            rot = (float)(p * 320);
                            break;
                        }
                }
                int al = (int)(alpha * Math.Max(0, Math.Min(1, a)));
                if (al <= 2) continue;
                var st = g.Save();
                g.TranslateTransform(x, y);
                if (rot != 0) g.RotateTransform(rot);
                float k = sz * sc / 24f;
                g.ScaleTransform(k, k);
                g.TranslateTransform(-12, -12);
                var gp = Shape(kind);
                using (var b = new SolidBrush(Color.FromArgb(al, col))) g.FillPath(b, gp);
                if (kind != "snow" && kind != "dot")
                    using (var pn = new Pen(Color.FromArgb(al / 4, 0, 0, 0), 1.2f)) g.DrawPath(pn, gp);
                g.Restore(st);
            }
        }

        // ---- vị trí đầu của từng linh vật ở 9 tư thế (đo trên ô 228x180): hai đỉnh tai (hoặc hai vai đầu)
        class Anchor
        {
            public float Sink; public float[,] Head, Side;
            public Anchor(float sink, float[,] head, float[,] side) { Sink = sink; Head = head; Side = side; }
        }

        static readonly Dictionary<string, Anchor> anchors = new Dictionary<string, Anchor>
        {
            { "meo", new Anchor(0.18f, new float[,] { {112f, 26f, 200f, 48f}, {40f, 70f, 145f, 32f}, {100f, 47f, 190f, 86f}, {10f, 98f, 125f, 58f}, {48f, 57f, 125f, 12f}, {45f, 86f, 140f, 80f}, {45f, 55f, 140f, 30f}, {60f, 28f, 155f, 25f}, {60f, 30f, 125f, 18f} }, new float[,] { {0.8349f, 0.9556f}, {0.7977f, 0.9556f}, {0.8079f, 0.9556f}, {0.8868f, 0.9556f}, {0.7889f, 0.9556f}, {0.7686f, 0.9556f}, {0.774f, 0.9556f}, {0.76f, 0.9556f}, {0.7502f, 0.9556f} }) },
            { "husky", new Anchor(0.15f, new float[,] { {112f, 18f, 175f, 28f}, {80f, 12f, 140f, 28f}, {75f, 90f, 135f, 80f}, {75f, 92f, 130f, 80f}, {95f, 22f, 160f, 35f}, {55f, 82f, 137f, 82f}, {75f, 38f, 150f, 45f}, {70f, 18f, 150f, 18f}, {55f, 40f, 110f, 28f} }, new float[,] { {0.786f, 0.9667f}, {0.7314f, 0.9667f}, {0.7042f, 0.9667f}, {0.7042f, 0.9667f}, {0.8123f, 0.9611f}, {0.7754f, 0.9667f}, {0.7556f, 0.9667f}, {0.72f, 0.9611f}, {0.68f, 0.9611f} }) },
            { "panda", new Anchor(0.15f, new float[,] { {95f, 45f, 175f, 52f}, {85f, 62f, 150f, 62f}, {65f, 105f, 150f, 102f}, {65f, 108f, 140f, 100f}, {90f, 45f, 170f, 48f}, {52f, 110f, 128f, 96f}, {80f, 62f, 150f, 62f}, {55f, 40f, 160f, 38f}, {60f, 60f, 125f, 45f} }, new float[,] { {0.7877f, 0.9611f}, {0.6993f, 0.9611f}, {0.7458f, 0.9611f}, {0.7458f, 0.9611f}, {0.7651f, 0.9667f}, {0.733f, 0.9611f}, {0.7621f, 0.9667f}, {0.7186f, 0.9611f}, {0.6814f, 0.9667f} }) },
            { "lion", new Anchor(0.05f, new float[,] { {88f, 28f, 168f, 30f}, {85f, 42f, 165f, 45f}, {60f, 82f, 140f, 80f}, {65f, 82f, 145f, 80f}, {75f, 32f, 155f, 28f}, {62f, 84f, 150f, 80f}, {65f, 42f, 145f, 42f}, {65f, 30f, 150f, 28f}, {75f, 45f, 150f, 45f} }, new float[,] { {0.7881f, 0.9611f}, {0.7482f, 0.9611f}, {0.7532f, 0.9667f}, {0.7532f, 0.9667f}, {0.7716f, 0.9667f}, {0.7579f, 0.9667f}, {0.7186f, 0.9667f}, {0.7358f, 0.9611f}, {0.717f, 0.9611f} }) },
            { "penguin", new Anchor(0.08f, new float[,] { {75f, 50f, 150f, 48f}, {75f, 62f, 145f, 62f}, {60f, 98f, 130f, 92f}, {65f, 98f, 135f, 92f}, {75f, 52f, 150f, 52f}, {62f, 100f, 150f, 94f}, {75f, 68f, 147f, 69f}, {60f, 42f, 145f, 40f}, {80f, 52f, 145f, 48f} }, new float[,] { {0.7574f, 0.9667f}, {0.6953f, 0.9667f}, {0.7304f, 0.9667f}, {0.7304f, 0.9667f}, {0.7186f, 0.9667f}, {0.7295f, 0.9667f}, {0.7074f, 0.9667f}, {0.6818f, 0.9611f}, {0.7225f, 0.9611f} }) },
        };

        // chỗ đội mũ trong ảnh dáng đi: lấy theo tư thế nào của bộ 9 ảnh, thu nhỏ và dời bao nhiêu (đơn vị ô 228x180)
        class WalkHead { public int Pose; public float S, X, Y; public WalkHead(int p, float s, float x, float y) { Pose = p; S = s; X = x; Y = y; } }
        static readonly Dictionary<string, WalkHead> walkHeads = new Dictionary<string, WalkHead>
        {
            { "meo", new WalkHead(0, 0.80f, 32.8f, 9.8f) }, { "husky", new WalkHead(0, 0.82f, 33.4f, 13.7f) }, { "panda", new WalkHead(0, 0.762f, 40f, 10.1f) },
            { "lion", new WalkHead(0, 0.80f, 41.2f, 12.2f) }, { "penguin", new WalkHead(0, 0.96f, 14f, 2f) },
        };

        // phụ kiện đội đầu khi linh vật đang đi (đồ cầm tay để lại ở nhà)
        public static void DrawOnWalker(Graphics g, DecoTheme t, int frame, float ox, float oy, float w, float h)
        {
            WalkHead wh;
            if (t == null || !walkHeads.TryGetValue(MascotSprites.Current, out wh)) return;
            float k = w / 228f;
            double ph = 2 * Math.PI * frame / MascotSprites.WalkCount;
            var st = g.Save();
            if (MascotSprites.Current == "penguin")
            {
                // chim cánh cụt lắc cả người quanh chân
                g.TranslateTransform(ox + 114 * k, oy + 168 * k);
                g.RotateTransform((float)(6.5 * Math.Sin(ph)));
                g.TranslateTransform(-ox - 114 * k, -oy - 168 * k);
            }
            float bob = (float)(-2.6 * Math.Abs(Math.Sin(ph - 0.377)));
            DrawOnMascot(g, t, wh.Pose, ox + wh.X * k, oy + (wh.Y + bob) * k, w * wh.S, h * wh.S, false);
            g.Restore(st);
        }

        // vẽ phụ kiện lên linh vật: (ox, oy) là góc trên-trái ô ảnh, w x h là cỡ ô đang vẽ
        public static void DrawOnMascot(Graphics g, DecoTheme t, int pose, float ox, float oy, float w, float h, bool side = true)
        {
            if (t == null) return;
            Anchor an;
            if (!anchors.TryGetValue(MascotSprites.Current, out an) && !anchors.TryGetValue("meo", out an)) return;
            pose = Math.Max(0, Math.Min(8, pose));
            float sx = w / 228f, sy = h / 180f;
            if (t.Acc.Count > 0)
            {
                float x1 = ox + an.Head[pose, 0] * sx, y1 = oy + an.Head[pose, 1] * sy, x2 = ox + an.Head[pose, 2] * sx, y2 = oy + an.Head[pose, 3] * sy;
                float dx = x2 - x1, dy = y2 - y1, span = (float)Math.Sqrt(dx * dx + dy * dy);
                if (span < 1) return;
                float nx = -dy / span, ny = dx / span;
                float cx = (x1 + x2) / 2 + nx * span * an.Sink, cy = (y1 + y2) / 2 + ny * span * an.Sink;
                float hatW = Math.Min(span * 1.05f, w * 0.5f);
                var st = g.Save();
                g.TranslateTransform(cx, cy);
                g.RotateTransform((float)(Math.Atan2(dy, dx) * 180 / Math.PI));
                float k = hatW / 100f;
                g.ScaleTransform(k, k);
                g.TranslateTransform(-50, -55);
                DrawShapes(g, t.Acc);
                g.Restore(st);
            }
            if (side && t.Side.Count > 0)
            {
                float k = h * 0.33f / 84f;
                float bx = ox + an.Side[pose, 0] * w, by = oy + an.Side[pose, 1] * h;
                var st = g.Save();
                g.TranslateTransform(bx - 20 * k, by - 84 * k);
                g.ScaleTransform(k, k);
                DrawShapes(g, t.Side);
                g.Restore(st);
            }
        }
    }
}
