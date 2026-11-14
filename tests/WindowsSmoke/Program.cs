using System;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using msovideo_srgb;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        try
        {
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent();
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
            app.Shutdown();
            Console.WriteLine("WPF resource, window, language and white point smoke checks passed.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
