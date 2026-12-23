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
    // ------------------------------------------------------------------ nhiệt độ CPU/GPU trên laptop ASUS (bản 1.19)
    // Hỏi driver ATKACPI của ASUS (cùng cách với G-Helper). Chỉ dùng lệnh đọc DSTS, không đổi thiết lập nào.
    // Không cần quyền admin. Máy hãng khác không có driver này thì trả về null.
    static class AsusSensor
    {
        public const uint Cpu = 0x00120094, Gpu = 0x00120097;
        const uint ControlCode = 0x0022240C, DSTS = 0x53545344;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(IntPtr device, uint code, byte[] input, uint inputSize, byte[] output, uint outputSize, out uint returned, IntPtr overlapped);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);

        // độ C, hoặc null nếu không đọc được. Gọi ở luồng nền.
        public static double? Read(uint sensor)
        {
            try
            {
                // GENERIC_READ | GENERIC_WRITE, chia sẻ đọc + ghi, OPEN_EXISTING
                IntPtr h = CreateFileW(@"\\.\ATKACPI", 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
                if (h == new IntPtr(-1)) return null;
                try
                {
                    var input = new byte[16];   // mã lệnh, độ dài tham số (8), mã cảm biến, 0
                    BitConverter.GetBytes(DSTS).CopyTo(input, 0);
                    BitConverter.GetBytes(8u).CopyTo(input, 4);
                    BitConverter.GetBytes(sensor).CopyTo(input, 8);
                    var output = new byte[16];
                    uint returned;
                    if (!DeviceIoControl(h, ControlCode, input, 16, output, 16, out returned, IntPtr.Zero)) return null;
                    int c = BitConverter.ToInt32(output, 0) - 65536; // bit 16 = cảm biến có mặt
                    return c >= 1 && c <= 125 ? (double?)c : null;
                }
                finally { CloseHandle(h); }
            }
            catch { return null; }
        }
    }
}
