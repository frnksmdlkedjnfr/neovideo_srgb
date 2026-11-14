using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace msovideo_srgb
{
    public class HardwareViewModel : INotifyPropertyChanged
    {
        // Serialize DDC transactions across monitors and event-triggered guard operations.
        public static readonly SemaphoreSlim Bus = new SemaphoreSlim(1, 1);
        private readonly Display display;
        public event PropertyChangedEventHandler PropertyChanged;
        public ObservableCollection<VcpSetting> Values { get; }
        public bool IsBusy { get; private set; }
        public string Status { get; private set; }
        public HardwareViewModel(Display value)
        {
            display = value;
            Values = new ObservableCollection<VcpSetting>(HardwareStore.Read(value.DevicePath));
        }
        public void Save() => HardwareStore.Save(display.DevicePath, Values);
        public async Task Run(string action, VcpSetting row = null)
        {
            if (IsBusy) return;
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
                        using (var device = DdcMonitor.Open(display))
                        {
                            var advertised = action == "scan" ? VcpCapabilities.Parse(device.Capabilities) : null;
                            foreach (var entry in snapshot)
                            {
                                if (action == "write" && entry != snapshot[index]) continue;
                                if (action == "guard" && !entry.IsSelected) continue;
                                if (action == "scan" && advertised.Count > 0 && !advertised.Contains(entry.CodeByte))
                                { entry.IsSupported = false; entry.Status = L.Get("Not advertised"); continue; }
                                entry.IsSupported = device.Read(entry.CodeByte, out uint value, out uint maximum);
                                if (!entry.IsSupported) { entry.Status = L.Get("Unavailable"); continue; }
                                entry.Maximum = maximum;
                                if (action == "write")
                                {
                                    device.Write(entry.CodeByte, entry.Value);
                                    if (!device.Read(entry.CodeByte, out value, out maximum) || value != entry.Value)
                                        throw new InvalidOperationException("VCP read-back does not match the requested value.");
                                    // Deliberate user adjustments become the new guarded target.
                                    if (entry.IsGuarded) entry.GuardValue = value;
                                }
                                entry.Value = value;
                                if (action == "guard") { entry.GuardValue = value; entry.IsGuarded = true; }
                                entry.Status = L.Get("Ready");
                            }
                        }
                    });
                }
                finally { Bus.Release(); }
                for (int i = 0; i < Values.Count; i++)
                {
                    Values[i].Value = snapshot[i].Value; Values[i].Maximum = snapshot[i].Maximum;
                    Values[i].IsSupported = snapshot[i].IsSupported; Values[i].Status = snapshot[i].Status;
                    Values[i].GuardValue = snapshot[i].GuardValue; Values[i].IsGuarded = snapshot[i].IsGuarded;
                }
                Save();
                Status = L.Get("Completed");
            }
            catch (Exception e) { Status = L.Get("DDC/CI operation failed") + ": " + e.Message; }
            finally { IsBusy = false; Notify(); }
        }
        public void Add()
        {
            if (IsBusy) return;
            for (int i = 0; i <= 255; i++)
                if (!Values.Any(v => v.CodeByte == i)) { Values.Add(new VcpSetting { Name = "VCP", Code = i.ToString("X2") }); break; }
        }
        public void Unguard()
        {
            foreach (var value in Values.Where(v => v.IsSelected)) value.IsGuarded = false;
            Save();
        }
        public static async Task<string> Restore(Display display, CancellationToken cancellation)
        {
            await Bus.WaitAsync(cancellation);
            try
            {
                var guarded = HardwareStore.Read(display.DevicePath).Where(v => v.IsGuarded).ToArray();
                if (guarded.Length == 0) return null;
                await Task.Run(() =>
                {
                    cancellation.ThrowIfCancellationRequested();
                    var failures = new System.Collections.Generic.List<Exception>();
                    using (var device = DdcMonitor.Open(display))
                        foreach (var value in guarded)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            try { VcpGuard.Restore(device, value); }
                            catch (Exception e) { failures.Add(new InvalidOperationException(value.Name + ": " + e.Message, e)); }
                        }
                    if (failures.Count > 0) throw new AggregateException(failures);
                }, cancellation);
                return L.Get("Guard values verified");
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
