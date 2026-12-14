using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Linq;

namespace msovideo_srgb
{
    // Each operation opens a fresh physical handle: cached handles go stale after power loss.
    public sealed class DdcMonitor : IVcpDevice
    {
        private IntPtr handle;
        private DdcMonitor(IntPtr value) { handle = value; }
        public static DdcMonitor Open(Display display)
        {
            // Source IDs/GDI names may be reused by another display after reconnection.
            string path = display.DevicePath;
            display = DisplayConfigManager.GetDisplays().FirstOrDefault(d => string.Equals(d.DevicePath, path, StringComparison.OrdinalIgnoreCase));
            if (display == null) throw new InvalidOperationException("Monitor is disconnected.");
            if (!display.IsSourceUnique) throw new InvalidOperationException("DDC/CI requires an unambiguous extended display.");
            IntPtr found = IntPtr.Zero;
            MonitorEnum callback = (IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data) =>
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (GetMonitorInfo(monitor, ref info) && string.Equals(info.Device, display.SourceDeviceName, StringComparison.OrdinalIgnoreCase))
                    found = monitor;
                return true;
            };
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
            if (found == IntPtr.Zero) throw new InvalidOperationException("Monitor is disconnected.");
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(found, out uint count)) throw new Win32Exception();
            if (count != 1) throw new InvalidOperationException("Cannot uniquely map the physical monitor; no values were written.");
            var physical = new PhysicalMonitor[1];
            if (!GetPhysicalMonitorsFromHMONITOR(found, 1, physical)) throw new Win32Exception();
            return new DdcMonitor(physical[0].Handle);
        }
        public string Capabilities
        {
            get
            {
                if (!GetCapabilitiesStringLength(handle, out uint size) || size == 0 || size > 65536) return "";
                var buffer = new StringBuilder((int)size);
                return CapabilitiesRequestAndCapabilitiesReply(handle, buffer, size) ? buffer.ToString() : "";
            }
        }
        // DDC/CI replies are often corrupted on this bus (ERROR_GRAPHICS_DDCCI_INVALID_MESSAGE_*),
        // roughly one read in three, so a single failure is not evidence that a code is unusable.
        private const int Attempts = 4;
        private const int CommandGapMs = 60; // DDC/CI needs >= 40-50 ms between commands
        public bool Read(byte code, out uint value, out uint maximum)
        {
            uint type = 0; value = 0; maximum = 0;
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (attempt > 0) System.Threading.Thread.Sleep(CommandGapMs);
                if (GetVCPFeatureAndVCPFeatureReply(handle, code, out type, out value, out maximum))
                    return VcpValuePolicy.IsWritable(type, value, maximum); // MC_SET_PARAMETER only
            }
            return false;
        }
        public void Write(byte code, uint value)
        {
            if (!Read(code, out _, out uint max) || value > max) throw new InvalidOperationException("VCP value unavailable or outside the supported range.");
            System.Threading.Thread.Sleep(CommandGapMs);
            bool written = SetVCPFeature(handle, code, value);
            if (!written)
            {
                System.Threading.Thread.Sleep(CommandGapMs);
                written = SetVCPFeature(handle, code, value);
            }
            if (!written) throw new Win32Exception();
            System.Threading.Thread.Sleep(CommandGapMs); // let the monitor apply before read-back
        }
        public void Dispose() { if (handle != IntPtr.Zero) { DestroyPhysicalMonitor(handle); handle = IntPtr.Zero; } }
        private delegate bool MonitorEnum(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MonitorInfo { public int Size; public int Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PhysicalMonitor { public IntPtr Handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description; }
        [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnum callback, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("dxva2.dll", SetLastError = true)] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
        [DllImport("dxva2.dll", SetLastError = true)] private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PhysicalMonitor[] physical);
        [DllImport("dxva2.dll")] private static extern bool DestroyPhysicalMonitor(IntPtr monitor);
        [DllImport("dxva2.dll", SetLastError = true)] private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr monitor, byte code, out uint type, out uint current, out uint maximum);
        [DllImport("dxva2.dll", SetLastError = true)] private static extern bool SetVCPFeature(IntPtr monitor, byte code, uint value);
        [DllImport("dxva2.dll", SetLastError = true)] private static extern bool GetCapabilitiesStringLength(IntPtr monitor, out uint size);
        [DllImport("dxva2.dll", CharSet = CharSet.Ansi, SetLastError = true)] private static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr monitor, StringBuilder reply, uint size);
    }
}
