using System;
using System.Collections.Generic;

namespace msovideo_srgb
{
    // Refresh and guard capture are strictly read-only. Only explicit Apply or an
    // already confirmed event guard may call Write.
    public static class VcpOperations
    {
        public static bool Read(IVcpDevice device, VcpSetting setting)
        {
            setting.HasReading = false;
            setting.IsSupported = device.Read(setting.CodeByte, out uint value, out uint maximum) && maximum > 0 && value <= maximum;
            if (!setting.IsSupported) { setting.Status = L.Get("Unavailable"); return false; }
            setting.Value = value;
            setting.Maximum = maximum;
            setting.HasReading = true;
            setting.Status = L.Get("Ready");
            return true;
        }
        public static void Refresh(IVcpDevice device, IEnumerable<VcpSetting> settings)
        {
            // Some monitors omit working codes from their capability table. A read
            // probe is authoritative and harmless; refreshing must never write.
            foreach (var setting in settings) Read(device, setting);
        }
        public static void CaptureGuard(IVcpDevice device, VcpSetting setting)
        {
            if (!Read(device, setting)) throw new InvalidOperationException(L.Get("Unavailable"));
            setting.GuardValue = setting.Value;
            setting.IsGuarded = true;
        }
        public static void Apply(IVcpDevice device, VcpSetting setting)
        {
            if (!setting.HasReading || !setting.IsSupported)
                throw new InvalidOperationException(L.Get("Read monitor values first"));
            uint requested = setting.Value;
            if (requested > setting.Maximum) throw new ArgumentOutOfRangeException(nameof(setting.Value));
            device.Write(setting.CodeByte, requested);
            if (!Read(device, setting) || setting.Value != requested)
                throw new InvalidOperationException("VCP read-back does not match the requested value.");
            if (setting.IsGuarded) setting.GuardValue = requested;
        }
    }
}
