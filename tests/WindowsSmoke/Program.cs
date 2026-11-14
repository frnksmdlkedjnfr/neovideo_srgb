using System;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using System.Linq;
using msovideo_srgb;

internal static class Program
{
    private sealed class SmokeApp : App
    {
        // Window tests control startup explicitly; do not launch a second main window
        // when the dispatcher first processes Application's deferred startup callback.
        protected override void OnStartup(StartupEventArgs e) { }
    }
    [STAThread]
    private static int Main()
    {
        try
        {
            var app = new SmokeApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            // Compiled App.xaml requires the exact App type. The harness suppresses
            // automatic startup and supplies the one shared converter explicitly.
            app.Resources["BooleanToVisibilityConverter"] = new System.Windows.Controls.BooleanToVisibilityConverter();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Config.Load();
            foreach (string language in new[] { "en", "zh-Hans", "zh-Hant" })
            {
                L.SetLanguage(language);
                var monitor = new MonitorData(null, 1, new Display { DevicePath = "TEST#TEST#TEST", IsSourceUnique = true });
                Config.LoadMonitorData(monitor);
                var advanced = new AdvancedWindow(monitor);
                advanced.Show(); advanced.UpdateLayout();
                if (advanced.Title != L.Get("Advanced")) throw new Exception("Localized Advanced title did not resolve.");
                var vm = (AdvancedViewModel)advanced.DataContext;
                vm.TargetWhite = 4;
                vm.WhiteWarm = 20; vm.WhiteTint = -15;
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                if (Math.Abs(vm.WhiteWarm - 20) > 1e-8 || Math.Abs(vm.WhiteTint + 15) > 1e-8) throw new Exception("White point binding failed.");
                advanced.Close();
                var about = new AboutWindow(); about.Show(); about.UpdateLayout(); about.Close();
                var message = new MessageWindow { Message = "Smoke test" }; message.Show(); message.UpdateLayout(); message.Close();
                var presets = new PresetSettingsWindow(new Preset(0, "Test")); presets.Show(); presets.UpdateLayout(); presets.Close();
            }
            var rule = new RangeRule { Min = 0, Max = 1 };
            if (!rule.Validate("0.3290", CultureInfo.InvariantCulture).IsValid || rule.Validate("NaN", CultureInfo.InvariantCulture).IsValid)
                throw new Exception("Coordinate validation regression.");
            var main = new MainWindow();
            app.MainWindow = main;
            main.Show(); main.UpdateLayout();
            main.Close();
            if (main.IsVisible || main.WindowState != WindowState.Minimized || !app.Windows.Cast<Window>().Contains(main))
                throw new Exception("Close must retain the main window in the tray.");
            app.Shutdown();
            Console.WriteLine("WPF resource, window, language and white point smoke checks passed.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
