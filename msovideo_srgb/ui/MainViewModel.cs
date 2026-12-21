using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Input;
using System.Xml.Linq;
using Microsoft.Win32;

namespace msovideo_srgb
{
    public class MainViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public event EventHandler OnUpdateMonitors;
        
        public event Action<string> OnShowExceptions;
        public event Action OnHideExceptions;
        public event Action OnExceptionsChanged;

        public ObservableCollection<MonitorData> Monitors { get; }
        public ObservableCollection<Preset> Presets { get; }

        private string _startupName;
        private RegistryKey _startupKey;
        private string _startupValue;

        public MainViewModel()
        {
            Monitors = new ObservableCollection<MonitorData>();
            Presets = new ObservableCollection<Preset>();

            _startupName = "yesvideo_srgb";
            _startupKey = Registry.CurrentUser.OpenSubKey
                ("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", true);
            _startupValue = "\"" + Application.ExecutablePath + "\" -minimize";

            Config.SafeLoad();
            L.SetLanguage(Config.Language);
            ThemeManager.SetTheme(Config.Theme);
            GlobalEventsObserver.Init();

            UpdatePresets();
            UpdateMonitorsHard();
            hardwareStarted = true;

            _sdrWhiteTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            _sdrWhiteTimer.Tick += (s, e) => PollSdrWhiteLevel();
            _sdrWhiteTimer.Start();
            foreach (var monitor in Monitors.ToArray())
                Task.Run(async () =>
                {
                    try { await HardwareViewModel.RecordInitialReadings(monitor.Display); }
                    catch (Exception e) { Trace.WriteLine(e); }
                });
        }

        public bool? RunAtStartup
        {
            get
            {
                var keyValue = _startupKey.GetValue(_startupName);

                if (keyValue == null)
                {
                    return false;
                }

                if ((string)keyValue == _startupValue)
                {
                    return true;
                }

                return null;
            }
            set
            {
                if (value == true)
                {
                    _startupKey.SetValue(_startupName, _startupValue);
                }
                else
                {
                    _startupKey.DeleteValue(_startupName, false);
                }
            }
        }
      
        public Preset ActivePreset
        {
            get {
                int activePresetId = Config.GetActivePresetId();
                
                if (activePresetId < Presets.Count)
                {
                    return Presets[activePresetId];
                }

                return null;
            }
            set
            {
                var preset = value;

                if (preset == null || Presets.Count == 0) return;

                if (preset != ActivePreset)
                {
                    if (preset.Id == -1)
                    {
                        Config.AddPreset();
                        Config.SafeSave();
                        UpdatePresets();
                        return;
                    }

                    Config.SetActivePreset(preset.Id);
                    Config.SafeSave();
                    UpdateMonitors();
                    OnPropertyChanged(nameof(ActivePreset));
                }
                else
                {
                    ReapplyAll();
                }
            }
        }

        public string Theme
        {
            get => Config.Theme;
            set { Config.Theme = value; Config.SafeSave(); ThemeManager.SetTheme(value); OnPropertyChanged(nameof(Theme)); }
        }
        public string Language
        {
            get => Config.Language;
            set { Config.Language = value; Config.SafeSave(); L.SetLanguage(value); OnPropertyChanged(nameof(Language)); }
        }
        private bool hardwareStarted;
        private CancellationTokenSource hardwareGuardCancellation;
        // After a display event: a bounded recovery burst, not polling. Monitors may take
        // several seconds to reconnect.
        private static readonly int[] EventGuardDelays = { 2000, 4000, 8000, 16000 };
        // Manual Reapply: write at once, then once more in case the monitor was still waking.
        private static readonly int[] ManualGuardDelays = { 0, 2000 };
        private void ScheduleHardwareGuard(int[] delays = null)
        {
            hardwareGuardCancellation?.Cancel();
            var source = hardwareGuardCancellation = new CancellationTokenSource();
            var monitors = Monitors.ToArray();
            Task.Run(async () =>
            {
                foreach (int delay in delays ?? EventGuardDelays)
                {
                    try
                    {
                        await Task.Delay(delay, source.Token);
                        foreach (var monitor in monitors)
                        {
                            // Rewrite every step even if the reads match: the monitor can report the
                            // guarded values while still showing its defaults (see VcpGuard.Restore).
                            try { monitor.SetHardwareStatus(await HardwareViewModel.Restore(monitor.Display, source.Token, force: true)); }
                            catch (OperationCanceledException) { return; }
                            catch (Exception e) { Trace.WriteLine(e); monitor.SetHardwareStatus(L.Get("Guard recovery failed") + ": " + ExceptionText.Describe(e)); }
                        }
                    }
                    catch (OperationCanceledException) { return; }
                }
            });
        }
        private void UpdateMonitorsHard()
        {
            UpdateMonitors(false);
            RemoveWrongProfileAssociations();
            ReapplyAll();
            if (hardwareStarted) ScheduleHardwareGuard();
        }

        private void UpdateMonitors(bool reaply = true)
        {
            ActionScheduler.ClearAll();

            OnUpdateMonitors?.Invoke(null, null);

            foreach (var oldMonitor in Monitors) oldMonitor.Retire();
            Monitors.Clear();

            var displays = DisplayConfigManager.GetDisplays();

            var number = 1;
            foreach (var display in displays)
            {
                MonitorData monitor = new MonitorData(this, number++, display);
                Config.LoadMonitorData(monitor);

                Monitors.Add(monitor);
            }

            if (reaply)
            {
                ReapplyAll();
            }
        }
        
        private void UpdatePresets()
        {
            GlobalEventsObserver.ClearHotKeys();
            Presets.Clear();

            var presets = Config.GetAllPresets();

            foreach (var preset in presets)
            {
                Presets.Add(preset);
                if (preset.Hotkey.IsBindable)
                {
                    GlobalEventsObserver.AddHotKey(preset.Id, preset.Hotkey);
                }
            }

            Presets.Add(new Preset (-1, "+"));

            OnPropertyChanged(nameof(ActivePreset));
        }

        public void MovePreset(Preset preset, int offeset)
        {
            bool moved = Config.MovePreset(preset.Id, offeset);

            if (moved)
            {
                Config.SafeSave();
                UpdatePresets();
            }
        }

        public void RenamePreset(Preset preset, string name)
        {     
            Config.RenamePreset(preset.Id, name);
            Config.SafeSave();
            UpdatePresets();
        }

        public void DeletePreset(Preset preset)
        {
            bool isActive = preset == ActivePreset;

            Config.DeletePreset(preset.Id);
            Config.SafeSave();
            UpdatePresets();

            if (isActive)
            {
               UpdateMonitors();
            }
        }

        public void SetPresetHotkey(Preset preset, Hotkey hotkey)
        {
            Config.SetPresetHotkey(preset.Id, hotkey);
            Config.SafeSave();
            UpdatePresets();
        }

        public void OnPresetSettingsChanged(Preset preset)
        {
            bool isActive = preset == ActivePreset;

            Config.SetPresetSettingsSourceMap(preset.Id, preset.SettingsSourceMap);
            Config.SafeSave();
            UpdatePresets();

            if (isActive)
            {
                UpdateMonitors();
            }
        }

        public void RemoveWrongProfileAssociations()
        {
            try
            {
                DisplayColorProfileManager.RemoveWrongProfileAssociations(Monitors.Select(m => m.Display).ToArray());
            }
            catch (Exception e)
            {
                Trace.WriteLine(e);
            }
        }

        public void ShowExceptions()
        {
            try
            {
                if (Monitors.Count == 0) return;

                var lines = new List<string>();

                foreach (var monitor in Monitors)
                {
                    if (monitor.Exceptions.Count == 0) continue;

                    if (lines.Count > 0)
                    {
                        lines.Add("");
                    }

                    lines.Add($"{monitor.Name} ({monitor.Display.DeviceID}#{monitor.Display.InstanceID}):");

                    foreach (var exception in monitor.Exceptions)
                    {
                        lines.Add(ExceptionText.Describe(exception));
                    }
                }

                if (lines.Count == 0) return;

                string text = string.Join(Environment.NewLine, lines);

                OnShowExceptions?.Invoke(text);
            }
            catch (Exception e)
            {
                Trace.WriteLine(e);
            }
        }

        private int _showExceptionsId = 0;
        public async Task DelayedShowExceptions()
        {
            int updateId = _lastUpdateId;
            int id = Interlocked.Increment(ref _showExceptionsId);
            await Task.Delay(1000);
            if (id == _showExceptionsId && updateId == _updateId)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(ShowExceptions);
            }
        }

        private void OnHideExceptionsInvoke()
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() => OnHideExceptions?.Invoke());
        }

        private void OnExceptionsChangedInvoke()
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() => OnExceptionsChanged?.Invoke());
        }

        public void OnException()
        {
            Task.Run(DelayedShowExceptions);
            Task.Run(OnExceptionsChangedInvoke);
        }

        public void OnNonCriticalException()
        {
            Task.Run(OnExceptionsChangedInvoke);
        }

        public void OnExceptionsClear()
        {
            Task.Run(OnHideExceptionsInvoke);
            Task.Run(OnExceptionsChangedInvoke);
        }

        // Reapply button and tray item. Re-read the displays so a missed HDR or reconnect
        // event cannot leave stale state, reload every saved setting and push all of it
        // again with a forced profile reload: SDR calibration (target, white point, gamma,
        // luminance), the Windows HDR profile or HDR-match-SDR profile, and every guarded
        // VCP value. Unguarded VCP rows are only readings and are never written.
        // refreshDisplays is false while an Advanced window is open: re-reading the displays
        // rebuilds the monitor list and would close that window and drop its edits.
        public void ReapplyEverything(bool refreshDisplays = true)
        {
            if (refreshDisplays)
            {
                UpdateMonitors(false);
                RemoveWrongProfileAssociations();
            }
            ReapplyAll();
            ScheduleHardwareGuard(ManualGuardDelays);
        }

        public void ReapplyAll()
        {
            try
            {
                foreach (var monitor in Monitors)
                {
                    monitor.ReapplyClamp();
                }
            }
            catch (Exception e)
            {
                Trace.WriteLine(e);
            }
        }

        private int _updateId = 0;
        private int _lastUpdateId = 0;
        public async Task DelayedUpdateMonitors()
        {
            int id = Interlocked.Increment(ref _updateId);
            await Task.Delay(1000);
            if (_updateId == id)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(UpdateMonitorsHard);
                _lastUpdateId = id;
            }
        }

        private readonly System.Windows.Threading.DispatcherTimer _sdrWhiteTimer;

        // Windows raises no event when "SDR content brightness" changes; poll it only while
        // a monitor is in HDR with "match SDR" on.
        private void PollSdrWhiteLevel()
        {
            var monitors = Monitors.Where(m => m.HdrActive && m.HdrMatchSdr).ToArray();
            if (monitors.Length == 0) return;
            try
            {
                var live = DisplayConfigManager.GetDisplays();
                foreach (var monitor in monitors) monitor.CheckSdrWhiteLevel(live);
            }
            catch (Exception e) { Trace.WriteLine(e); }
        }

        public void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() => { ActionScheduler.ClearAll(); foreach (var monitor in Monitors) monitor.Retire(); });
            Task.Run(DelayedUpdateMonitors);
        }

        public void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Resume) return;
            OnDisplaySettingsChanged(null, null);
        }

        public void OnHotkey(int id)
        {
            ActivePreset = Presets[id];
        }

        public void OnProperiesChanged(MonitorData monitor, string[] properties)
        {
            Config.SaveMonitorData(monitor);
            Config.SafeSave();

            var sameSourceProperties = ActivePreset.SettingsSourceMap.GetSameSourceProperties();
            if (properties.Any(p => sameSourceProperties.Contains(p)))
            {
                UpdateMonitors();
            }
            else
            {
                monitor?.ReapplyClamp();
            }
        }

        public void OnClampChanged(MonitorData monitor)
        {
            Config.SaveMonitorData(monitor);
            Config.SafeSave();

            if (ActivePreset.SettingsSourceMap.GetSameSourceProperties().Contains(nameof(MonitorData.Clamp)))
            {    
                UpdateMonitors();
            }
        }

        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
