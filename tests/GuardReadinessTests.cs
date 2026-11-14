using System;
using System.Threading.Tasks;
using msovideo_srgb;
using Xunit;

public class GuardReadinessTests
{
    private sealed class Device : IVcpDevice
    {
        public uint Current = 73;
        public bool Available = true;
        public int Reads, Writes, Opens;
        public string Capabilities => "";
        public bool Read(byte code, out uint value, out uint maximum) { Reads++; value = Current; maximum = 100; return Available; }
        public void Write(byte code, uint value) { Writes++; Current = value; }
        public void Dispose() { }
    }
    private static HardwareViewModel Model(Device device, VcpSetting row) => new HardwareViewModel(
        new Display { DevicePath = Guid.NewGuid().ToString() }, d => { device.Opens++; return device; },
        new[] { row }, (path, values) => { });

    [Fact]
    public async Task NonReadyCannotBeGuardedEvenIfOldHasReadingFlagIsTrue()
    {
        var device = new Device();
        var row = new VcpSetting { Code = "10", HasReading = true, IsSupported = false };
        var vm = Model(device, row);
        Assert.False(row.IsReady);
        Assert.False(row.CanToggleGuard);
        Assert.False(await vm.SetGuardAsync(row, true));
        Assert.False(row.IsGuarded);
        Assert.Equal(0, device.Opens);
        Assert.Equal(VcpSetting.GuardNotReadyKey, vm.Status);
    }
    [Fact]
    public async Task FailedGuardRecheckDisablesTheCheckboxAndProvidesRecoveryInstructions()
    {
        var device = new Device();
        var row = new VcpSetting { Code = "10" };
        var vm = Model(device, row);
        await vm.RefreshAsync();
        device.Available = false;
        Assert.False(await vm.SetGuardAsync(row, true));
        Assert.False(row.IsGuarded);
        Assert.False(row.CanToggleGuard);
        Assert.Contains(VcpSetting.GuardNotReadyKey, vm.Status);
        Assert.Equal(0, device.Writes);
    }
    [Fact]
    public async Task RetryingReadMakesAnUnavailableControlReady()
    {
        var device = new Device { Available = false };
        var row = new VcpSetting { Code = "12" };
        var vm = Model(device, row);
        await vm.RefreshAsync(); Assert.False(row.CanToggleGuard);
        device.Available = true;
        await vm.RefreshAsync(); Assert.True(row.CanToggleGuard);
        Assert.True(await vm.SetGuardAsync(row, true));
        Assert.Equal(73u, row.GuardValue);
        Assert.Equal(0, device.Writes);
    }
    [Theory]
    [InlineData("0", 0u)] [InlineData("55", 55u)] [InlineData("65535", 65535u)]
    public async Task ValidManualValueAllowsGuardWithoutOpeningOrWritingHardware(string text, uint target)
    {
        var device = new Device { Available = false };
        var row = new VcpSetting { Code = "10" };
        var vm = Model(device, row);
        row.EditableValue = text;
        Assert.True(row.IsReady);
        Assert.True(row.CanToggleGuard);
        Assert.True(await vm.SetGuardAsync(row, true));
        Assert.Equal(target, row.GuardValue);
        Assert.Equal(0, device.Opens);
        Assert.Equal(0, device.Writes);
    }
    [Theory]
    [InlineData("")] [InlineData("-1")] [InlineData("65536")] [InlineData("NaN")] [InlineData("3.5")]
    public void InvalidManualInputDoesNotEnableGuard(string text)
    {
        var row = new VcpSetting { Code = "10" };
        Assert.Throws<ArgumentException>(() => row.EditableValue = text);
        Assert.False(row.IsReady);
        Assert.False(row.CanToggleGuard);
    }
    [Fact]
    public async Task GuardLocksNameCodeAndValueUntilUnchecked()
    {
        var device = new Device();
        var row = new VcpSetting { Name = "Contrast", Code = "12" };
        var vm = Model(device, row);
        await vm.RefreshAsync(); Assert.True(await vm.SetGuardAsync(row, true));
        Assert.False(row.CanEdit);
        Assert.False(row.CanApply);
        Assert.Throws<InvalidOperationException>(() => row.Name = "Changed");
        Assert.Throws<InvalidOperationException>(() => row.Code = "16");
        Assert.Throws<InvalidOperationException>(() => row.Value = 60);
        Assert.Throws<InvalidOperationException>(() => row.EditableValue = "60");
        await vm.ApplyAsync(row);
        Assert.Contains("Disable Guard before editing", vm.Status);
        Assert.Equal(0, device.Writes);
        device.Current = 50;
        await vm.RefreshAsync();
        Assert.Equal("Contrast", row.Name);
        Assert.Equal("12", row.Code);
        Assert.Equal(73u, row.Value);
        Assert.Equal(73u, row.GuardValue);
        Assert.True(await vm.SetGuardAsync(row, false));
        Assert.True(row.CanEdit);
        row.Name = "Changed"; row.Code = "16"; row.EditableValue = "60";
        Assert.Equal(60u, row.Value);
    }
}
