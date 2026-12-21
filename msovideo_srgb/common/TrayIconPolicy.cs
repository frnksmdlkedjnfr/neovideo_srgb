using System;

namespace msovideo_srgb
{
    // Windows 11 records every tray icon under HKCU\Control Panel\NotifyIconSettings and
    // puts a new one in the hidden overflow until the user promotes it. Each new install
    // folder counts as a new icon, so after closing the window the app looked gone.
    public static class TrayIconPolicy
    {
        public const string SettingsKey = @"Control Panel\NotifyIconSettings";

        // Explorer stores the path either literally or with a known-folder GUID in place of
        // its root, e.g. "{6D809377-6AF0-444B-8957-A3773F02200E}\App\app.exe".
        public static bool SameExecutable(string registered, string exePath)
        {
            if (string.IsNullOrEmpty(registered) || string.IsNullOrEmpty(exePath)) return false;
            if (string.Equals(registered, exePath, StringComparison.OrdinalIgnoreCase)) return true;
            if (!registered.StartsWith("{")) return false;
            int close = registered.IndexOf('}');
            if (close < 0 || close + 1 >= registered.Length || registered[close + 1] != '\\') return false;
            return exePath.EndsWith(registered.Substring(close + 1), StringComparison.OrdinalIgnoreCase);
        }

        // Explorer writes IsPromoted = 0 for every new icon, so the value cannot tell a
        // default from the user's choice. Instead the app records the executable it
        // promoted (handledPath) and promotes each install folder once:
        // - same folder as last time: leave it, the user may have hidden it since;
        // - a new folder whose predecessor the user hid (its IsPromoted is 0): keep hidden;
        // - otherwise (first run, or the previous icon is still shown or gone): promote.
        public static bool ShouldPromote(string exePath, string handledPath, object previousIsPromoted)
        {
            if (string.IsNullOrEmpty(handledPath)) return true;
            if (string.Equals(handledPath, exePath, System.StringComparison.OrdinalIgnoreCase)) return false;
            return !(previousIsPromoted is int value && value == 0);
        }
    }
}
