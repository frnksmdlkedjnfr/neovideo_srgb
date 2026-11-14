using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using msovideo_srgb;

internal static class Program
{
    private sealed class SmokeApp : App
    {
        protected override void OnStartup(StartupEventArgs e) { }
    }
    private sealed class FakeMonitor : IVcpDevice
    {
        public uint Current = 73;
        public int Writes;
        public bool Available = true;
        public string Capabilities => "(vcp(10 12))";
        public bool Read(byte code, out uint value, out uint maximum) { value = Current; maximum = 100; return Available; }
        public void Write(byte code, uint value) { Writes++; Current = value; }
        public void Dispose() { }
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T target) yield return target;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }
    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    private static void WaitUntil(Func<bool> ready)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!ready())
        {
            if (DateTime.UtcNow > until) throw new Exception("Timed out waiting for UI operation.");
            Pump(); Thread.Sleep(10);
        }
        Pump();
    }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Header(DataGrid grid, int index, string key) =>
        Require(grid.Columns[index].Header is string text && text == L.Get(key), "Header must be a translated string: " + key);
    private static void Invoke(Button button) => ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
    private static void Toggle(CheckBox box) => ((IToggleProvider)new CheckBoxAutomationPeer(box).GetPattern(PatternInterface.Toggle)).Toggle();
    private delegate bool WindowCallback(IntPtr window, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    private static Task<string> DismissGuardMessage(string title) => Task.Run(() =>
    {
        var until = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < until)
        {
            var dialog = FindWindow("#32770", title);
            if (dialog != IntPtr.Zero)
            {
                var parts = new List<string>();
                try
                {
                    EnumChildWindows(dialog, (window, data) =>
                    {
                        var text = new StringBuilder(2048); GetWindowText(window, text, text.Capacity);
                        parts.Add(text.ToString()); return true;
                    }, IntPtr.Zero);
                    return string.Join("\n", parts);
                }
                finally { PostMessage(dialog, 0x0111, new IntPtr(1), IntPtr.Zero); }
            }
            Thread.Sleep(20);
        }
        return null;
    });
    private static void CheckEditorsLocked(DataGrid grid, VcpSetting row)
    {
        Require(!row.CanEdit && !row.CanApply, "Guarded row must disable editing and Apply.");
        for (int column = 0; column < 3; column++)
        {
            grid.CurrentCell = new DataGridCellInfo(row, grid.Columns[column]); grid.Focus();
            Require(!grid.BeginEdit(), "Name, VCP Hex and Value must reject editing while guarded.");
        }
    }
    private static void Screenshot(Window window, string name)
    {
        window.UpdateLayout();
        var image = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        image.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        string folder = Path.Combine(Environment.CurrentDirectory, "tests", "TestResults", "ui");
        Directory.CreateDirectory(folder);
        using (var file = File.Create(Path.Combine(folder, name + ".png"))) encoder.Save(file);
    }
    [STAThread]
    private static int Main()
    {
        try
        {
            var app = new SmokeApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
            app.Resources["BooleanToVisibilityConverter"] = new BooleanToVisibilityConverter();
            Config.Load();
            var main = new MainWindow();
            app.MainWindow = main;
            main.Show(); main.UpdateLayout();
            var monitor = new MonitorData(null, 1, new Display { DevicePath = "TEST#TEST#TEST", IsSourceUnique = true });
            Config.LoadMonitorData(monitor);
            var mainGrid = (DataGrid)main.FindName("MonitorsGrid");
            mainGrid.ItemsSource = new[] { monitor };
            foreach (string language in new[] { "en", "zh-Hans", "zh-Hant" })
            {
                Console.WriteLine("Checking UI and DDC interactions: " + language);
                L.SetLanguage(language); main.UpdateLayout(); Pump();
                Header(mainGrid, 1, "Name"); Header(mainGrid, 2, "Mode"); Header(mainGrid, 3, "Status");
                var entrance = Descendants<Button>(mainGrid).Single(b => b.Name == "AdvancedButton");
                Require(entrance.Content is string label && label == L.Get("Advanced"), "Advanced entry must show text, not a resource expression.");

                var device = new FakeMonitor();
                var rows = new[] { new VcpSetting { Name = "Brightness", Code = "10" }, new VcpSetting { Name = "Contrast", Code = "12" } };
                var hardware = new HardwareViewModel(monitor.Display, d => device, rows, (path, values) => { });
                var advanced = new AdvancedWindow(monitor, hardware) { Owner = main };
                advanced.Show(); advanced.UpdateLayout(); Pump(); WaitUntil(() => !hardware.IsBusy);
                Require(rows.All(r => r.HasReading && r.Value == 73) && device.Writes == 0, "Opening Advanced must only read actual monitor values.");
                Require(advanced.ActualWidth <= 540, "Advanced must stay compact.");
                var grid = (DataGrid)advanced.FindName("VcpGrid");
                Require(grid.Columns.Count == 5, "DDC table must have exactly five useful columns.");
                Header(grid, 3, "Guard"); Header(grid, 4, "Status");
                Require(!Descendants<Button>(advanced).Any(b => b.Content?.ToString().StartsWith("System.Windows.") == true), "A button displays an expression object.");
                grid.SelectedItem = rows[0]; grid.ScrollIntoView(rows[0]); grid.BringIntoView(); advanced.UpdateLayout(); Pump();
                var check = Descendants<CheckBox>(grid).First(b => b.Name == "GuardCheckBox" && b.DataContext == rows[0]);
                device.Current = 70;
                Toggle(check); WaitUntil(() => !hardware.IsBusy && rows[0].IsGuarded);
                Require(rows[0].GuardValue == 70 && device.Writes == 0, "One toggle must capture the live value without writing.");
                CheckEditorsLocked(grid, rows[0]);
                Require(!((Button)advanced.FindName("ApplyVcpButton")).IsEnabled, "Guarded Apply must be disabled.");
                Toggle(check); WaitUntil(() => !hardware.IsBusy && !rows[0].IsGuarded);
                Require(device.Writes == 0, "Unchecking Guard must not write hardware.");
                rows[0].EditableValue = "60";
                Invoke((Button)advanced.FindName("ApplyVcpButton"));
                WaitUntil(() => !hardware.IsBusy && device.Writes == 1);
                Require(device.Current == 60, "Only explicit Apply may write the selected value.");
                device.Current = 57;
                Invoke((Button)advanced.FindName("RefreshVcpButton"));
                WaitUntil(() => !hardware.IsBusy && rows[0].Value == 57);
                Require(device.Writes == 1, "Refresh must never write.");
                device.Available = false;
                Invoke((Button)advanced.FindName("RefreshVcpButton"));
                WaitUntil(() => !hardware.IsBusy && !rows[0].IsReady);
                Require(!check.IsEnabled && !rows[0].CanToggleGuard, "Non-ready Guard must be disabled.");
                var popup = DismissGuardMessage(L.Get("Guard"));
                check.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
                WaitUntil(() => popup.IsCompleted);
                Require(popup.Result != null && popup.Result.Contains(L.Get(VcpSetting.GuardNotReadyKey)), "A forced non-ready guard must show translated recovery instructions.");
                Require(!rows[0].IsGuarded && check.IsChecked == false, "Rejected Guard must reset its checkbox.");
                rows[0].EditableValue = "55"; Pump();
                Require(check.IsEnabled, "A valid manual value must enable Guard.");
                Toggle(check); WaitUntil(() => !hardware.IsBusy && rows[0].IsGuarded);
                Require(rows[0].GuardValue == 55 && device.Writes == 1, "Manual Guard must capture the target without writing.");
                CheckEditorsLocked(grid, rows[0]);
                Toggle(check); WaitUntil(() => !hardware.IsBusy && !rows[0].IsGuarded);
                Require(rows[0].CanEdit, "Unchecking Guard must unlock the row.");
                device.Available = true;
                Invoke((Button)advanced.FindName("RefreshVcpButton"));
                WaitUntil(() => !hardware.IsBusy && rows[0].HasReading);
                Screenshot(advanced, "advanced-" + language);
                Screenshot(main, "main-" + language);
                var vm = (AdvancedViewModel)advanced.DataContext;
                vm.TargetWhite = 4; vm.WhiteWarm = 20; vm.WhiteTint = -15; Pump();
                Require(Math.Abs(vm.WhiteWarm - 20) < 1e-8 && Math.Abs(vm.WhiteTint + 15) < 1e-8, "White point binding failed.");
                advanced.Close();
                var about = new AboutWindow(); about.Show(); about.UpdateLayout(); about.Close();
                var message = new MessageWindow { Message = "Smoke test" }; message.Show(); message.UpdateLayout(); message.Close();
                var presets = new PresetSettingsWindow(new Preset(0, "Test")); presets.Show(); presets.UpdateLayout(); presets.Close();
            }
            var rule = new RangeRule { Min = 0, Max = 1 };
            Require(rule.Validate("0.3290", CultureInfo.InvariantCulture).IsValid && !rule.Validate("NaN", CultureInfo.InvariantCulture).IsValid, "Coordinate validation regression.");
            main.Close();
            Require(!main.IsVisible && main.WindowState == WindowState.Minimized && app.Windows.Cast<Window>().Contains(main), "Close must retain the main window in the tray.");
            app.Shutdown();
            Console.WriteLine("Language switching, compact layout, DDC read-only initialization, single-toggle Guard and tray checks passed.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
