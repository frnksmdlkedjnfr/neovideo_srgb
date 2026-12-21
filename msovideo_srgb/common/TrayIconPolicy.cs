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

        // Promote only an icon the user has never placed: a present IsPromoted (0 after
        // hiding it in Settings, 1 after showing it) is the user's choice and is kept.
        public static bool ShouldPromote(object isPromoted) => isPromoted == null;
    }
}
