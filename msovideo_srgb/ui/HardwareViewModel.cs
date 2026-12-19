using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace msovideo_srgb
{
    public class HardwareViewModel : INotifyPropertyChanged
    {
        public static readonly SemaphoreSlim Bus = new SemaphoreSlim(1, 1);
        private static readonly HashSet<string> Baselines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Display display;
        private readonly Func<Display, IVcpDevice> open;
        private readonly Action<string, IEnumerable<VcpSetting>> save;
        public event PropertyChangedEventHandler PropertyChanged;
        public ObservableCollection<VcpSetting> Values { get; }
        public bool IsBusy { get; private set; }
        public string Status { get; private set; }
        public HardwareViewModel(Display value, Func<Display, IVcpDevice> factory = null,
            IEnumerable<VcpSetting> initial = null, Action<string, IEnumerable<VcpSetting>> persist = null)
        {
            display = value;
            open = factory ?? (d => DdcMonitor.Open(d));
            save = persist ?? HardwareStore.Save;
            Values = new ObservableCollection<VcpSetting>(initial ?? HardwareStore.Read(value.DevicePath));
            foreach (var row in Values) row.PropertyChanged += RowChanged;
            Values.CollectionChanged += (s, e) =>
            {
                if (e.OldItems != null) foreach (VcpSetting row in e.OldItems) row.PropertyChanged -= RowChanged;
                if (e.NewItems != null) foreach (VcpSetting row in e.NewItems) row.PropertyChanged += RowChanged;
            };
        }
        private async void RowChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(VcpSetting.Code)) return;
            try
            {
                await Bus.WaitAsync();
                try { Save(); } finally { Bus.Release(); }
            }
            catch (Exception error) { Status = L.Get("DDC/CI operation failed") + ": " + ExceptionText.Describe(error); Notify(); }
        }
        public void Save() => save(display.DevicePath, Values);
        public Task RefreshAsync() => Execute("read", null);
        public Task ApplyAsync(VcpSetting row) => Execute("write", row);
        public Task<bool> SetGuardAsync(VcpSetting row, bool enabled)
        {
            if (enabled && row != null && !row.IsReady)
            {
                Status = L.Get(VcpSetting.GuardNotReadyKey); Notify();
                return Task.FromResult(false);
            }
            return Execute(enabled ? "guard" : "unguard", row);
        }
        private async Task<bool> Execute(string action, VcpSetting row)
        {
            if (IsBusy || (action != "read" && (row == null || !Values.Contains(row)))) return false;
            IsBusy = true; Notify();
            var snapshot = Values.Select(v => v.Copy()).ToList();
            int index = row == null ? -1 : Values.IndexOf(row);
            try
            {
                if (snapshot.Select(v => v.CodeByte).Distinct().Count() != snapshot.Count)
                    throw new InvalidOperationException("Duplicate VCP code.");
                await Bus.WaitAsync();
                try
                {
                    await Task.Run(() =>
                    {
                        if (action == "unguard") snapshot[index].IsGuarded = false;
                        else if (action == "guard" && snapshot[index].HasManualValue) VcpOperations.CaptureGuard(null, snapshot[index]);
                        else using (var device = open(display))
                        {
                            if (action == "read") VcpOperations.Refresh(device, snapshot);
                            else if (action == "guard") VcpOperations.CaptureGuard(device, snapshot[index]);
                            else if (action == "write") VcpOperations.Apply(device, snapshot[index]);
                        }
                    });
                    // Keep storage changes inside the same gate as background guard
                    // writes, so an unchecked guard cannot be restored by stale work.
                    save(display.DevicePath, snapshot);
                    if ((action == "read" || action == "guard") && snapshot.Any(v => v.HasReading)) Baselines.Add(display.DevicePath);
                }
                finally { Bus.Release(); }
                for (int i = 0; i < Values.Count; i++) Values[i].ApplyState(snapshot[i]);
                Status = L.Get(action == "read" ? "Current monitor values recorded" : "Completed");
                return true;
            }
            catch (Exception e)
            {
                if (action == "guard" && !snapshot[index].IsGuarded)
                {
                    snapshot[index].RejectReading();
                    row.ApplyState(snapshot[index]);
                }
                if (action == "read") foreach (var value in Values) value.RejectReading();
                Status = L.Get("DDC/CI operation failed") + ": " + ExceptionText.Describe(e);
                return false;
            }
            finally { IsBusy = false; Notify(); }
        }
        public void Add()
        {
            if (IsBusy) return;
            for (int i = 0; i <= 255; i++)
                if (!Values.Any(v => v.CodeByte == i)) { Values.Add(new VcpSetting { Name = "VCP", Code = i.ToString("X2") }); break; }
        }
        public async Task RemoveAsync(VcpSetting row)
        {
            if (IsBusy || row == null) return;
            IsBusy = true; Notify();
            try
            {
                await Bus.WaitAsync();
                try { Values.Remove(row); Save(); } finally { Bus.Release(); }
            }
            catch (Exception error) { Status = L.Get("DDC/CI operation failed") + ": " + ExceptionText.Describe(error); }
            finally { IsBusy = false; Notify(); }
        }
        public static async Task RecordInitialReadings(Display display)
        {
            await Bus.WaitAsync();
            try
            {
                var values = HardwareStore.Read(display.DevicePath);
                await Task.Run(() => { using (var device = DdcMonitor.Open(display)) VcpOperations.Refresh(device, values); });
                HardwareStore.Save(display.DevicePath, values);
                if (values.Any(v => v.HasReading)) Baselines.Add(display.DevicePath);
            }
            finally { Bus.Release(); }
        }
        public static async Task<string> Restore(Display display, CancellationToken cancellation, bool force = false)
        {
            // Guard values are SDR picture settings. In HDR the monitor runs its own picture
            // mode and ignores gain writes, so a restore would only fail its read-back.
            if (display.HdrActive) return L.Get("VCP guard paused in HDR");
            await Bus.WaitAsync(cancellation);
            try
            {
                var values = HardwareStore.Read(display.DevicePath);
                var guarded = values.Where(v => v.IsGuarded).ToArray();
                if (guarded.Length == 0) return null;
                bool needsBaseline = !Baselines.Contains(display.DevicePath);
                await Task.Run(() =>
                {
                    cancellation.ThrowIfCancellationRequested();
                    var failures = new List<Exception>();
                    using (var device = DdcMonitor.Open(display))
                    {
                        if (needsBaseline) VcpOperations.Refresh(device, values);
                        else foreach (var value in guarded)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            try { VcpGuard.Restore(device, value, force); }
                            catch (Exception e) { failures.Add(new InvalidOperationException(value.Name + ": " + e.Message, e)); }
                        }
                    }
                    if (failures.Count > 0) throw new AggregateException(failures);
                }, cancellation);
                if (needsBaseline)
                {
                    HardwareStore.Save(display.DevicePath, values);
                    if (values.Any(v => v.HasReading)) Baselines.Add(display.DevicePath);
                    return L.Get("Current monitor values recorded");
                }
                return L.Get(force ? "Guard values reapplied" : "Guard values verified");
            }
            finally { Bus.Release(); }
        }
        private void Notify()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBusy)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        }
    }
}
