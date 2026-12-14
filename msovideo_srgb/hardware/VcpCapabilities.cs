using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace msovideo_srgb
{
    public static class VcpCapabilities
    {
        public static HashSet<byte> Parse(string text)
        {
            var result = new HashSet<byte>();
            var match = Regex.Match(text ?? "", @"\bvcp\s*\(", RegexOptions.IgnoreCase);
            if (!match.Success) return result;
            int depth = 1;
            string token = "";
            for (int i = match.Index + match.Length; i < text.Length && depth > 0; i++)
            {
                char c = text[i];
                if (depth == 1 && Uri.IsHexDigit(c)) { token += c; continue; }
                if (token.Length > 0)
                {
                    if (byte.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte code)) result.Add(code);
                    token = "";
                }
                if (c == '(') depth++;
                if (c == ')') depth--;
            }
            return result;
        }
    }
    public static class VcpValuePolicy
    {
        // Win32 MC_VCP_CODE_TYPE: MC_MOMENTARY = 0, MC_SET_PARAMETER = 1.
        public static bool IsWritable(uint type, uint current, uint maximum) => type == 1 && maximum > 0 && current <= maximum;
    }
    public interface IVcpDevice : IDisposable
    {
        string Capabilities { get; }
        bool Read(byte code, out uint value, out uint maximum);
        void Write(byte code, uint value);
    }
    public static class VcpGuard
    {
        // force: write even when the monitor already reports the guarded value. Some scalers
        // (seen on AOC U32G4ZMN) report the User preset's stored gains after leaving HDR or
        // powering on but keep showing factory colour until those values are written again.
        public static bool Restore(IVcpDevice device, VcpSetting setting, bool force = false)
        {
            if (!setting.IsGuarded) return false;
            if (!device.Read(setting.CodeByte, out uint value, out uint max) || max == 0 || setting.GuardValue > max)
                throw new InvalidOperationException("VCP value unavailable or outside the supported range.");
            if (value == setting.GuardValue && !force) return false;
            device.Write(setting.CodeByte, setting.GuardValue);
            if (!device.Read(setting.CodeByte, out value, out max) || value != setting.GuardValue)
                throw new InvalidOperationException("VCP read-back does not match the guarded value.");
            return true;
        }
    }
}
