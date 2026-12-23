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
    // ------------------------------------------------------------------ nhiệt độ GPU (bản 1.19)
    // Hỏi thẳng trình điều khiển màn hình qua Windows (WDDM 2.4+), cùng loại số mà Task Manager hiện.
    // Không cần quyền admin. GPU tích hợp thường không báo số này.
    static class GpuSensor
    {
        const uint KMTQAITYPE_ADAPTERPERFDATA = 62;

        [StructLayout(LayoutKind.Sequential)]
        struct AdapterInfo { public uint Handle; public uint LuidLow; public int LuidHigh; public uint Sources; public int Precise; }
        [StructLayout(LayoutKind.Sequential)]
        struct EnumAdapters2 { public uint Count; public IntPtr Adapters; }
        [StructLayout(LayoutKind.Sequential)]
        struct QueryInfo { public uint Handle; public uint Type; public IntPtr Data; public uint Size; }
        [StructLayout(LayoutKind.Sequential)]
        struct PerfData
        {
            public uint PhysicalAdapterIndex;
            public ulong MemoryFrequency, MaxMemoryFrequency, MaxMemoryFrequencyOC, MemoryBandwidth, PcieBandwidth;
            public uint FanRpm, Power, Temperature; // Temperature: 1/10 độ C
            public byte PowerStateOverride;
        }

        [DllImport("gdi32.dll")]
        static extern int D3DKMTEnumAdapters2(ref EnumAdapters2 e);
        [DllImport("gdi32.dll")]
        static extern int D3DKMTQueryAdapterInfo(ref QueryInfo q);
        [DllImport("gdi32.dll")]
        static extern int D3DKMTCloseAdapter(ref uint handle);

        // độ C của GPU nóng nhất, hoặc null nếu không GPU nào báo. Gọi ở luồng nền.
        public static double? Read()
        {
            IntPtr list = IntPtr.Zero, data = IntPtr.Zero;
            try
            {
                var e = new EnumAdapters2();
                if (D3DKMTEnumAdapters2(ref e) != 0 || e.Count == 0) return null;
                int item = Marshal.SizeOf(typeof(AdapterInfo)), size = Marshal.SizeOf(typeof(PerfData));
                list = Marshal.AllocHGlobal(item * (int)e.Count);
                data = Marshal.AllocHGlobal(size);
                e.Adapters = list;
                if (D3DKMTEnumAdapters2(ref e) != 0) return null;

                double? best = null;
                for (int i = 0; i < (int)e.Count; i++)
                {
                    var a = (AdapterInfo)Marshal.PtrToStructure(new IntPtr(list.ToInt64() + i * item), typeof(AdapterInfo));
                    Marshal.StructureToPtr(new PerfData(), data, false);
                    var q = new QueryInfo();
                    q.Handle = a.Handle; q.Type = KMTQAITYPE_ADAPTERPERFDATA; q.Data = data; q.Size = (uint)size;
                    int status = D3DKMTQueryAdapterInfo(ref q);
                    uint h = a.Handle;
                    D3DKMTCloseAdapter(ref h);
                    if (status != 0) continue;
                    double c = ((PerfData)Marshal.PtrToStructure(data, typeof(PerfData))).Temperature / 10.0;
                    if (c < 1 || c > 125) continue; // 0 = không hỗ trợ
                    if (!best.HasValue || c > best.Value) best = c;
                }
                return best;
            }
            catch { return null; }
            finally
            {
                if (list != IntPtr.Zero) Marshal.FreeHGlobal(list);
                if (data != IntPtr.Zero) Marshal.FreeHGlobal(data);
            }
        }
    }
}
