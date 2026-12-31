using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace NuclearDualSense
{
    // The map and orbit view request reports. One reader drains the USB queue off
    // the game thread and keeps just the latest pair of contacts. No HID writes.
    internal static class UsbTouchReader
    {
        private static readonly object Gate = new object();
        private static Thread? worker;
        private static UsbTouchReport latest;
        private static bool fresh;
        private static int received, requested;
        private static int? failed;
        private static string? failure;
        private static bool loggedReady;

        internal static bool Sample(out UsbTouchReport report)
        {
            lock (Gate)
            {
                requested = Environment.TickCount;
                if (failure != null)
                {
                    Plugin.Log?.LogWarning($"USB touchpad unavailable ({failure}). Retrying while touch input is active.");
                    failure = null;
                }
                if (worker == null && (!failed.HasValue || unchecked(requested - failed.Value) >= 3000))
                {
                    worker = new Thread(Read) { IsBackground = true, Name = "NuclearDualSense USB touchpad" };
                    worker.Start();
                }
                report = latest;
                if (!fresh || unchecked(requested - received) > 100) return false;
                if (!loggedReady)
                {
                    loggedReady = true;
                    Plugin.Log?.LogInfo("Receiving USB touchpad reports for touch gestures.");
                }
                return true;
            }
        }

        private static void Read()
        {
            try
            {
                using var device = OpenGamepad();
                var bytes = new byte[UsbTouchReport.Length];
                while (ReadReport(device, bytes))
                {
                    if (!UsbTouchReport.TryParse(bytes, out var report))
                        throw new InvalidOperationException("unexpected USB report format");
                    lock (Gate)
                    {
                        received = Environment.TickCount;
                        if (unchecked(received - requested) > 250) return;
                        latest = report;
                        fresh = true;
                        failed = null;
                    }
                }
                throw new TimeoutException("no USB input");
            }
            catch (Exception ex)
            {
                lock (Gate)
                {
                    if (!failed.HasValue) failure = ex.Message;
                    failed = Environment.TickCount;
                }
            }
            finally
            {
                lock (Gate)
                {
                    worker = null;
                    fresh = false;
                    latest = default;
                }
            }
        }

        private static SafeFileHandle OpenGamepad()
        {
            uint size = (uint)Marshal.SizeOf<Device>();
            uint count = 0;
            if (GetRawInputDeviceList(null, ref count, size) < 0) throw new Win32Exception();
            var devices = new Device[count];
            int total = GetRawInputDeviceList(devices, ref count, size);
            if (total < 0) throw new Win32Exception();
            string? path = null;
            for (int i = 0; i < total; i++)
            {
                if (devices[i].Type != 2) continue; // RIM_TYPEHID
                var info = new DeviceInfo { Size = 32 };
                uint length = info.Size;
                if (GetInfo(devices[i].Handle, 0x2000000b, ref info, ref length) < 0 ||
                    info.Vendor != 0x054c || info.Product != 0x0ce6 || info.Page != 1 || info.Usage != 5) continue;
                var name = new StringBuilder(512);
                length = (uint)name.Capacity;
                if (GetName(devices[i].Handle, 0x20000007, name, ref length) < 0) continue;
                string candidate = name.ToString();
                if (!candidate.StartsWith(@"\\?\HID#VID_054C&PID_0CE6", StringComparison.OrdinalIgnoreCase)) continue;
                if (path != null) throw new InvalidOperationException("multiple USB DualSense controllers");
                path = candidate;
            }
            if (path == null) throw new InvalidOperationException("no USB DualSense gamepad");
            // GENERIC_READ, share read and write, OPEN_EXISTING, FILE_FLAG_OVERLAPPED.
            var device = CreateFileW(path, 0x80000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (device.IsInvalid) throw new Win32Exception();
            return device;
        }

        // A single outstanding read uses the file handle for completion. Cancel
        // and drain a stalled request before the pinned buffer leaves scope.
        private static unsafe bool ReadReport(SafeFileHandle device, byte[] bytes)
        {
            NativeOverlapped op = default;
            fixed (byte* buffer = bytes)
            {
                if (!ReadFile(device, buffer, bytes.Length, out int size, &op))
                {
                    if (Marshal.GetLastWin32Error() != 997) throw new Win32Exception(); // ERROR_IO_PENDING
                    if (!GetOverlappedResultEx(device, &op, out size, 250, false))
                    {
                        int error = Marshal.GetLastWin32Error();
                        CancelIoEx(device, &op);
                        GetOverlappedResult(device, &op, out _, true);
                        if (error == 258) return false; // WAIT_TIMEOUT
                        throw new Win32Exception(error);
                    }
                }
                return size == bytes.Length;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Device { public IntPtr Handle; public uint Type; }
        [StructLayout(LayoutKind.Sequential, Size = 32)]
        private struct DeviceInfo { public uint Size, Type, Vendor, Product, Version; public ushort Page, Usage; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetRawInputDeviceList([Out] Device[]? list, ref uint count, uint size);
        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", ExactSpelling = true)]
        private static extern int GetInfo(IntPtr device, uint command, ref DeviceInfo info, ref uint size);
        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int GetName(IntPtr device, uint command, StringBuilder name, ref uint size);
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern unsafe bool ReadFile(SafeFileHandle file, byte* buffer, int length, out int read, NativeOverlapped* op);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern unsafe bool GetOverlappedResultEx(SafeFileHandle file, NativeOverlapped* op, out int read, uint timeout, bool alertable);
        [DllImport("kernel32.dll")]
        private static extern unsafe bool CancelIoEx(SafeFileHandle file, NativeOverlapped* op);
        [DllImport("kernel32.dll")]
        private static extern unsafe bool GetOverlappedResult(SafeFileHandle file, NativeOverlapped* op, out int read, bool wait);
    }
}
