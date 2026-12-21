using Microsoft.Win32;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Application = System.Windows.Application;
using MessageBox = System.Windows.Forms.MessageBox;
using ContextMenuWF = System.Windows.Forms.ContextMenu;
using MenuItemWF = System.Windows.Forms.MenuItem;
using NotifyIcon = System.Windows.Forms.NotifyIcon;

namespace msovideo_srgb
{
    public partial class MainWindow
    {
        private readonly MainViewModel _viewModel;

        private ContextMenuWF _contextMenu;
        private AdvancedWindow _advancedWindow;
        private MessageWindow _exceptionsWindow;

        private bool _autoclose = false;
        private bool explicitExit;

        public MainWindow()
        {
            InitializeComponent();
            _viewModel = (MainViewModel)DataContext;

            ProcessArgs();

            if (_autoclose) return;

            _viewModel.OnUpdateMonitors += OnUpdateMonitors;
            _viewModel.OnShowExceptions += OnShowExceptions;
            _viewModel.OnHideExceptions += CloseExceptionsWindow;
            _viewModel.OnExceptionsChanged += OnExceptionsChanged;

            SystemEvents.DisplaySettingsChanged += _viewModel.OnDisplaySettingsChanged;
            SystemEvents.PowerModeChanged += _viewModel.OnPowerModeChanged;
            Application.Current.SessionEnding += (s, e) => { explicitExit = true; };
            Closed += (s, e) =>
            {
                SystemEvents.DisplaySettingsChanged -= _viewModel.OnDisplaySettingsChanged;
                SystemEvents.PowerModeChanged -= _viewModel.OnPowerModeChanged;
                foreach (var monitor in _viewModel.Monitors) monitor.Retire();
            };

            GlobalEventsObserver.OnDisplayWake += _viewModel.OnDisplaySettingsChanged;
            GlobalEventsObserver.OnSessionUnlock += _viewModel.OnDisplaySettingsChanged;
            GlobalEventsObserver.OnHotKey += _viewModel.OnHotkey;

            if (WindowState != WindowState.Minimized)
            {
                Topmost = true;

                ActionScheduler.Protect("focuse");
                ActionScheduler.Add("focuse", () =>
                {
                    App.CurrentApp.Dispatcher.Invoke(() =>
                    {
                        Topmost = false;
                    });
                });
            }

            InitializeTrayIcon();
        }

        private void ProcessArgs()
        {
            var args = Environment.GetCommandLineArgs().ToList();
            args.RemoveAt(0);

            string helpMessage = "";
            foreach (var arg in args)
            {
                if (arg.Equals("-minimize", StringComparison.OrdinalIgnoreCase))
                {
                    MinimizeToTray();
                }
                else if (arg.Equals("-autoclose", StringComparison.OrdinalIgnoreCase))
                {
                    MinimizeToTray();
                    _autoclose = true;
                }
                else if (arg.StartsWith("-preset=", StringComparison.OrdinalIgnoreCase))
                {
                    string val = arg.Substring("-preset=".Length);
                    if (int.TryParse(val, out int presetId))
                    {
                        presetId--;
                        presetId = Math.Max(presetId, 0);
                        presetId = Math.Min(presetId, _viewModel.Presets.Count - 1);
                        _viewModel.ActivePreset = _viewModel.Presets[presetId];
                    }
                    else
                    {
                        helpMessage += $"Must be a number: {val}\n";
                    }
                }
                else if (arg.Equals("-force", StringComparison.OrdinalIgnoreCase)) { }
                else
                {
                    helpMessage += $"Unknown argument: {arg}\n";
                }
            }
            if (helpMessage != "")
            {
                helpMessage += "\n";
                helpMessage += "-force\t\tClose other instances at startup\n";
                helpMessage += "-minimize\tMinimize at startup\n";
                helpMessage += "-autoclose\tClose after startup\n";
                helpMessage += "-preset=<id>\tSet preset #<id> at startup";

                MessageBox.Show(helpMessage);
            }
            if (_autoclose)
            {
                ActionScheduler.Protect("autoclose");
                ActionScheduler.Add("autoclose", () =>
                {
                    App.CurrentApp.OnExit();
                    Environment.Exit(1);
                });
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!explicitExit && !_autoclose)
            {
                e.Cancel = true;
                CloseAdvancedWindow();
                CloseExceptionsWindow();
                MinimizeToTray();
            }
            base.OnClosing(e);
        }
        private void MinimizeToTray()
        {
            if (WindowState != WindowState.Minimized) WindowState = WindowState.Minimized;
            Hide();
        }

        private void RestoreFromTray()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private void PrepareToShowDialog()
        {
            CloseExceptionsWindow();
        }

        private bool? ShowDialogSafe(Window dialog)
        {
            PrepareToShowDialog();
            return dialog.ShowDialog();
        }

        protected override void OnStateChanged(EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                MinimizeToTray();
            }

            base.OnStateChanged(e);
        }

        private void AboutButton_Click(object sender, RoutedEventArgs o)
        {
            var window = new AboutWindow
            {
                Owner = this
            };
            ShowDialogSafe(window);
        }

        private void OnUpdateMonitors(object sender, EventArgs e)
        {
            CloseAdvancedWindow();
            CloseExceptionsWindow();
        }

        private void CloseAdvancedWindow()
        {
            if(_advancedWindow != null && _advancedWindow.DialogResult == null)
            {
                _advancedWindow.Close();
                _advancedWindow = null;
            }
        }

        private void CloseExceptionsWindow()
        {
            if (_exceptionsWindow != null)
            {
                _exceptionsWindow.Close();
                _exceptionsWindow = null;
            }
        }

        private void OnShowExceptions(string exceptions)
        {
            CloseExceptionsWindow();

            _exceptionsWindow = new MessageWindow()
            {
                Message = exceptions,
                ParentWindow = this,
                Topmost = true,
            };

            _exceptionsWindow.Show();
        }

        private void OnExceptionsChanged()
        {
            if(_advancedWindow != null && _advancedWindow.DialogResult == null)
            {
                _advancedWindow.OnWarningsChanged();
            }
        }

        private void AdvancedButton_Click(object sender, RoutedEventArgs e)
        {
            if (Application.Current.Windows.Cast<Window>().Any(x => x is AdvancedWindow)) return;

            DataGridSelectionHelper.EnsureSingleSelection(sender as FrameworkElement);

            var monitor = ((FrameworkElement)sender).DataContext as MonitorData;
            var window = new AdvancedWindow(monitor)
            {
                Owner = this
            };

            _advancedWindow = window;
            bool? ok = ShowDialogSafe(window);
            if (_advancedWindow == window)
            {
                _advancedWindow = null;
            }

            if (ok != true) return;

            var changedProperties = window.ChangedProperties;
            if (changedProperties.Length > 0)
            {
                _viewModel.OnProperiesChanged(monitor, changedProperties);
            }
        }

        private void CheckBox_Toggled(object sender, RoutedEventArgs e)
        {
            if (WindowState == WindowState.Minimized || !IsActive) return;

            if (sender is CheckBox checkBox)
            {
                DataGridSelectionHelper.ApplyCheckBoxStateToSelection(checkBox);
            }
        }

        private void ReapplyButton_Click(object sender, RoutedEventArgs e)
        {
            ReapplyMonitorSettings();
        }

        private void ComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox comboBox && comboBox.IsFocused)
            {
                Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => comboBox.Focus()));
            }
        }

        private void MovePresetButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is Preset preset)
            {
                if (int.TryParse(button.Tag?.ToString(), out int offset))
                {
                    _viewModel.MovePreset(preset, offset);
                }
            }
        }

        private void MenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem menuItem && menuItem.DataContext is Preset preset)
            {
                PrepareToShowDialog();
                string action = menuItem.Tag.ToString();
                if (action == "Rename")
                {
                    string name = Dialogs.InputDialog(preset.Name, L.Get("Rename"));
                    if (name != null && name != preset.Name)
                    {
                        _viewModel.RenamePreset(preset, name);
                    }
                }
                else if (action == "Hotkey")
                {
                    var hotkey = Dialogs.HotkeyDialog(preset.Hotkey, $"{preset.Name}: ", L.Get("Press or select hotkey"));
                    if (hotkey != null && !hotkey.Equals(preset.Hotkey))
                    {
                        if (!_viewModel.Presets.Any(p => hotkey.IsBindable && hotkey.Equals(p.Hotkey)))
                        {
                            _viewModel.SetPresetHotkey(preset, hotkey);
                        }
                        else
                        {
                            var messageWindow = new MessageWindow()
                            {
                                Title = preset.Name,
                                Message = $"{hotkey}\nAlready used!",
                                Owner = this
                            };
                            ShowDialogSafe(messageWindow);
                        }
                    }
                }
                else if (action == "Settings")
                {
                    if (Application.Current.Windows.Cast<Window>().Any(x => x is PresetSettingsWindow)) return;
                    var window = new PresetSettingsWindow(preset)
                    {
                        Owner = this
                    };

                    bool? ok = window.ShowDialog();
                    if (ok != true) return;

                    if (window.ChangedSettings) {
                        _viewModel.OnPresetSettingsChanged(preset);
                    }
                }
                else if (action == "Delete")
                {
                    var confirm = Dialogs.ConfirmDialog($"Delete {preset.Name}?", "Delete");
                    if (confirm)
                    {
                        _viewModel.DeletePreset(preset);
                    }
                }
            }
        }

        private void InitializeTrayIcon()
        {
            var notifyIcon = new NotifyIcon
            {
                Text = "Neovideo sRGB",
                Icon = new System.Drawing.Icon(Application.GetResourceStream(new Uri("pack://application:,,,/yesvideo_srgb;component/icon.ico")).Stream),
                Visible = true
            };

            notifyIcon.MouseDoubleClick +=
                delegate
                {
                    RestoreFromTray();
                };

            _contextMenu = new ContextMenuWF();

            _contextMenu.Popup += delegate { UpdateContextMenu(); };

            notifyIcon.ContextMenu = _contextMenu;

            Closed += delegate { notifyIcon.Dispose(); };

            // Explorer creates the icon's settings entry only after the icon is added, so look
            // for it shortly after start and retry a few times.
            int attempts = 0;
            var promote = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            promote.Tick += delegate
            {
                // Explorer applies IsPromoted as soon as it changes.
                if (PromoteTrayIcon() != null || ++attempts >= 4) promote.Stop();
            };
            promote.Start();
        }

        // true: promoted now; false: nothing to do; null: Explorer has not created the
        // icon's entry yet.
        private static bool? PromoteTrayIcon()
        {
            try
            {
                string exePath = System.Windows.Forms.Application.ExecutablePath;
                string handled = Config.TrayIconPath;
                if (TrayIconPolicy.SameExecutable(handled, exePath)) return false;
                using (var root = Registry.CurrentUser.OpenSubKey(TrayIconPolicy.SettingsKey))
                {
                    if (root == null) return false;
                    string current = null;
                    object previousIsPromoted = null;
                    foreach (var name in root.GetSubKeyNames())
                    {
                        using (var key = root.OpenSubKey(name))
                        {
                            string path = key?.GetValue("ExecutablePath") as string;
                            if (TrayIconPolicy.SameExecutable(path, exePath)) current = name;
                            else if (TrayIconPolicy.SameExecutable(path, handled)) previousIsPromoted = key.GetValue("IsPromoted");
                        }
                    }
                    if (current == null) return null;
                    bool promote = TrayIconPolicy.ShouldPromote(exePath, handled, previousIsPromoted);
                    if (promote)
                        using (var key = root.OpenSubKey(current, true))
                            key?.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                    Config.TrayIconPath = exePath;
                    Config.SafeSave();
                    return promote;
                }
            }
            catch (Exception e)
            {
                System.Diagnostics.Trace.WriteLine(e);
                return false;
            }
        }

        private void UpdateContextMenu()
        {
            _contextMenu.MenuItems.Clear();

            foreach (var monitor in _viewModel.Monitors)
            {
                var item = new MenuItemWF();
                _contextMenu.MenuItems.Add(item);
                item.Text = monitor.Name;
                item.Checked = monitor.Clamped != false;
                item.Enabled = monitor.CanClamp;
                item.Click += (sender, args) => monitor.Clamped = !monitor.Clamped;
            }

            _contextMenu.MenuItems.Add("-");
            var showItem = _contextMenu.MenuItems.Add(L.Get("Show"));
            showItem.Click += delegate { RestoreFromTray(); };
            var activePreset = _viewModel.ActivePreset;

            foreach (var preset in _viewModel.Presets)
            {
                if (preset.Id == -1) continue;
                
                var item = new MenuItemWF();
                _contextMenu.MenuItems.Add(item);
                item.Text = preset.Name;
                item.Checked = preset == activePreset;
                item.Click += (s, e) => _viewModel.ActivePreset = preset;
            }

            _contextMenu.MenuItems.Add("-");

            var reapplyItem = new MenuItemWF();
            _contextMenu.MenuItems.Add(reapplyItem);
            reapplyItem.Text = L.Get("Reapply");
            reapplyItem.Click += delegate { ReapplyMonitorSettings(); };

            var exitItem = new MenuItemWF();
            _contextMenu.MenuItems.Add(exitItem);
            exitItem.Text = L.Get("Exit");
            exitItem.Click += delegate { explicitExit = true; App.CurrentApp.Shutdown(); };
        }

        private void ReapplyMonitorSettings()
        {
            // The tray item stays usable while the modal Advanced window is open.
            bool advancedOpen = _advancedWindow != null && _advancedWindow.DialogResult == null;
            _viewModel.ReapplyEverything(refreshDisplays: !advancedOpen);
        }
    }
}
