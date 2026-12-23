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
    // ------------------------------------------------------------------ nhiệt độ máy (bản 1.19)
    // Đọc bộ đếm "Thermal Zone Information" có sẵn của Windows: không cần quyền admin, không cần driver.
    // Máy có nhiều vùng nhiệt thì lấy vùng nóng nhất.
    static class ThermalSensor
    {
        const uint PDH_FMT_DOUBLE = 0x200;
        const uint PDH_MORE_DATA = 0x800007D2;

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQueryW(string source, IntPtr userData, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr userData, out IntPtr counter);
        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);
        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        // độ C, hoặc null nếu máy không cung cấp. Có thể mất vài trăm ms: gọi ở luồng nền.
        public static double? Read()
        {
            try
            {
                // bộ đếm chính xác cao tính bằng 1/10 độ K; bộ đếm thường tính bằng độ K
                double? t = ReadCounter(@"\Thermal Zone Information(*)\High Precision Temperature", 0.1);
                return t.HasValue ? t : ReadCounter(@"\Thermal Zone Information(*)\Temperature", 1.0);
            }
            catch { return null; }
        }

        static double? ReadCounter(string path, double toKelvin)
        {
            IntPtr query, counter, buf = IntPtr.Zero;
            if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0) return null;
            try
            {
                if (PdhAddEnglishCounterW(query, path, IntPtr.Zero, out counter) != 0) return null;
                if (PdhCollectQueryData(query) != 0) return null;

                uint size = 0, count;
                if (PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref size, out count, IntPtr.Zero) != PDH_MORE_DATA) return null;
                buf = Marshal.AllocHGlobal((int)size);
                if (PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref size, out count, buf) != 0) return null;

                // mỗi phần tử 24 byte (cả 32 và 64 bit): tên ở 0, trạng thái ở 8, giá trị double ở 16
                double? best = null;
                for (int i = 0; i < (int)count; i++)
                {
                    int at = i * 24;
                    int status = Marshal.ReadInt32(buf, at + 8);
                    if (status != 0 && status != 1) continue;
                    double c = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(buf, at + 16)) * toKelvin - 273.15;
                    if (c < 1 || c > 125) continue; // vùng nhiệt không dùng thường báo 0 độ K
                    if (!best.HasValue || c > best.Value) best = c;
                }
                return best;
            }
            finally
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                PdhCloseQuery(query);
            }
        }
    }
}
