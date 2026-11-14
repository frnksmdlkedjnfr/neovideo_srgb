using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace msovideo_srgb
{
    public static class ThemeManager
    {
        private static bool initialized;
        private static string preference = "auto";
        public static bool IsDark { get; private set; }
        public static void SetTheme(string value)
        {
            preference = value == "dark" || value == "light" ? value : "auto";
            if (!initialized)
            {
                initialized = true;
                Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary {
                    Source = new Uri("/yesvideo_srgb;component/themes/Controls.xaml", UriKind.Relative) });
                EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                    new RoutedEventHandler((sender, e) => { if (sender is Window window) ApplyWindow(window); }));
                SystemEvents.UserPreferenceChanged += SystemChanged;
                Application.Current.Exit += (s, e) => SystemEvents.UserPreferenceChanged -= SystemChanged;
            }
            Apply();
        }
        private static void SystemChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            var app = Application.Current;
            if (app == null || app.Dispatcher.HasShutdownStarted) return;
            app.Dispatcher.BeginInvoke(new Action(() => { if (preference == "auto") Apply(); }));
        }
        private static void Apply()
        {
            bool systemDark = false;
            try { systemDark = (int?)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) == 0; }
            catch (Exception) { }
            // Honor high contrast by returning Windows' own accessible palette.
            bool contrast = SystemParameters.HighContrast;
            IsDark = !contrast && (preference == "dark" || preference == "auto" && systemDark);
            Brush window = contrast ? SystemColors.WindowBrush : Brush(IsDark ? "#202124" : "#F5F6F8");
            Brush surface = contrast ? SystemColors.WindowBrush : Brush(IsDark ? "#2B2D31" : "#FFFFFF");
            Brush text = contrast ? SystemColors.WindowTextBrush : Brush(IsDark ? "#ECEFF4" : "#202124");
            Brush border = contrast ? SystemColors.WindowTextBrush : Brush(IsDark ? "#666B76" : "#A8ADB7");
            Brush muted = contrast ? SystemColors.GrayTextBrush : Brush(IsDark ? "#B3B8C4" : "#555D6A");
            Brush accent = contrast ? SystemColors.HighlightBrush : Brush(IsDark ? "#8AB4F8" : "#205DB0");
            Brush selection = contrast ? SystemColors.HighlightBrush : Brush(IsDark ? "#374E70" : "#D9E7FA");
            var resources = Application.Current.Resources;
            resources["ThemeWindow"] = window; resources["ThemeSurface"] = surface;
            resources["ThemeText"] = text; resources["ThemeBorder"] = border;
            resources["ThemeMuted"] = muted; resources["ThemeAccent"] = accent;
            resources["ThemeHover"] = selection;
            resources["ThemeWarning"] = contrast ? text : Brush(IsDark ? "#FF9999" : "#B52020");
            foreach (var key in new[] { SystemColors.WindowBrushKey, SystemColors.MenuBrushKey, SystemColors.InfoBrushKey }) resources[key] = surface;
            foreach (var key in new[] { SystemColors.ControlBrushKey, SystemColors.ControlLightBrushKey }) resources[key] = window;
            foreach (var key in new[] { SystemColors.WindowTextBrushKey, SystemColors.ControlTextBrushKey, SystemColors.MenuTextBrushKey, SystemColors.InfoTextBrushKey }) resources[key] = text;
            resources[SystemColors.GrayTextBrushKey] = muted;
            resources[SystemColors.ControlDarkBrushKey] = border;
            resources[SystemColors.HighlightBrushKey] = selection;
            resources[SystemColors.HighlightTextBrushKey] = text;
            resources[SystemColors.InactiveSelectionHighlightBrushKey] = selection;
            resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = text;
            foreach (Window open in Application.Current.Windows) ApplyWindow(open);
        }
        private static Brush Brush(string color) { var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); brush.Freeze(); return brush; }
        private static void ApplyWindow(Window window)
        {
            window.SetResourceReference(ControlBackground, "ThemeWindow");
            window.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "ThemeText");
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            try
            {
                int dark = IsDark ? 1 : 0;
                if (DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }
        private static readonly DependencyProperty ControlBackground = System.Windows.Controls.Control.BackgroundProperty;
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }
}
