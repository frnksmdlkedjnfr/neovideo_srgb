using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using msovideo_srgb;
using Xunit;

// The hardware view model has no WPF dependency. These shims make any accidental
// use of the real device factory fail immediately in portable tests.
namespace msovideo_srgb
{
    public class Display { public string DevicePath { get; set; } public bool HdrActive { get; set; } }
    public static class DdcMonitor { public static IVcpDevice Open(Display display) => throw new Exception("Unexpected native DDC access"); }
}

public class HardwareInteractionTests
{
    private sealed class Device : IVcpDevice
    {
        public uint Current = 73;
        public bool Available = true;
        public int Reads, Writes;
        public string Capabilities => "(vcp(10 12 16 18 1A))";
        public bool Read(byte code, out uint value, out uint maximum) { Reads++; value = Current; maximum = 100; return Available; }
        public void Write(byte code, uint value) { Writes++; Current = value; }
        public void Dispose() { }
    }
    [Fact]
    public async Task OpeningRefreshRecordsLiveValuesAndNeverAppliesDefaults()
    {
        var device = new Device();
        var row = new VcpSetting { Name = "Brightness", Code = "10", Value = 0 };
        List<VcpSetting> recorded = null;
        var vm = new HardwareViewModel(new Display { DevicePath = Guid.NewGuid().ToString() }, d => device,
            new[] { row }, (path, values) => recorded = values.Select(v => v.Copy()).ToList());
        Assert.Equal("", row.EditableValue);
        await vm.RefreshAsync();
        Assert.Equal(0, device.Writes);
        Assert.Equal(73u, row.Value);
        Assert.Equal("73", row.EditableValue);
        Assert.Equal(73u, Assert.Single(recorded).Value);
        Assert.False(row.IsGuarded);
        device.Current = 61;
        await vm.RefreshAsync();
        Assert.Equal(61u, row.Value);
        Assert.Equal(0, device.Writes);
    }
    [Fact]
    public void RefreshNeverWritesEvenWithPersistedGuardTargets()
    {
        var device = new Device();
        var row = new VcpSetting { Code = "12", Value = 0, GuardValue = 20, IsGuarded = true };
        VcpOperations.Refresh(device, new[] { row });
        Assert.Equal(0, device.Writes);
        Assert.Equal(0u, row.Value);
        Assert.Equal(20u, row.GuardValue);
    }
    [Fact]
    public async Task CheckingGuardUsesAnExplicitManualTargetWithoutWriting()
    {
        var device = new Device();
        var row = new VcpSetting { Code = "12", Value = 1 };
        var vm = new HardwareViewModel(new Display { DevicePath = Guid.NewGuid().ToString() }, d => device,
            new[] { row }, (path, values) => { });
        await vm.RefreshAsync();
        row.EditableValue = "5";
        device.Current = 64;
        await vm.SetGuardAsync(row, true);
        Assert.True(row.IsGuarded);
        Assert.Equal(5u, row.GuardValue);
        Assert.Equal(5u, row.Value);
        Assert.Equal(0, device.Writes);
        int reads = device.Reads;
        await vm.SetGuardAsync(row, false);
        Assert.False(row.IsGuarded);
        Assert.Equal(reads, device.Reads);
        Assert.Equal(0, device.Writes);
        Assert.False(VcpGuard.Restore(device, row));
        Assert.Equal(reads, device.Reads);
    }
    [Fact]
    public async Task ExplicitApplyIsTheOnlyEditingOperationThatWrites()
    {
        var device = new Device();
        var row = new VcpSetting { Code = "10" };
        var vm = new HardwareViewModel(new Display { DevicePath = Guid.NewGuid().ToString() }, d => device,
            new[] { row }, (path, values) => { });
        await vm.RefreshAsync();
        row.EditableValue = "60";
        Assert.Equal(0, device.Writes);
        await vm.ApplyAsync(row);
        Assert.Equal(1, device.Writes);
        Assert.Equal(60u, device.Current);
    }
    [Fact]
    public void UnreadAndUnavailableValuesCannotBeApplied()
    {
        var device = new Device { Available = false };
        var row = new VcpSetting { Code = "10", Value = 50 };
        Assert.Throws<InvalidOperationException>(() => VcpOperations.Apply(device, row));
        VcpOperations.Refresh(device, new[] { row });
        Assert.Equal("", row.EditableValue);
        Assert.False(row.HasReading);
        Assert.Throws<InvalidOperationException>(() => VcpOperations.CaptureGuard(device, row));
        Assert.False(row.IsGuarded);
        Assert.Equal(0, device.Writes);
    }
    [Fact]
    public async Task GuardCanBeDisabledEvenWhenMonitorCannotBeRead()
    {
        var device = new Device { Available = false };
        var row = new VcpSetting { Code = "12", IsGuarded = true, GuardValue = 50 };
        var vm = new HardwareViewModel(new Display { DevicePath = Guid.NewGuid().ToString() }, d => device,
            new[] { row }, (path, values) => { });
        Assert.True(row.CanToggleGuard);
        await vm.SetGuardAsync(row, false);
        Assert.False(row.IsGuarded);
        Assert.False(row.CanToggleGuard);
        Assert.Equal(0, device.Reads);
        Assert.Equal(0, device.Writes);
    }
    [Fact]
    public void ApplyRetainsRangeChecksAfterRemovingMaxColumn()
    {
        var device = new Device();
        var row = new VcpSetting { Code = "10", Value = 101, Maximum = 100, IsSupported = true, HasReading = true };
        Assert.Throws<ArgumentOutOfRangeException>(() => VcpOperations.Apply(device, row));
        Assert.Equal(0, device.Writes);
    }
    [Theory]
    [InlineData(null, false)]
    [InlineData("1", false)]
    [InlineData("2", true)]
    public void UpgradeDisarmsLegacyGuards(string version, bool armed)
    {
        var xml = new XElement("vcp", new XAttribute("name", "Contrast"), new XAttribute("code", "12"),
            new XAttribute("guarded", true), new XAttribute("guardValue", 0));
        if (version != null) xml.SetAttributeValue("guardVersion", version);
        var setting = HardwareStore.ReadSetting(xml);
        Assert.Equal(armed, setting.IsGuarded);
        Assert.False(setting.HasReading);
        Assert.Equal(armed ? "0" : "", setting.EditableValue);
    }
}
