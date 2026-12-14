using System;
using msovideo_srgb;
using Xunit;

public class VcpTests
{
    [Fact]
    public void ParsesOnlyTopLevelVcpCodesNotParameterValues()
    {
        var codes = VcpCapabilities.Parse("(prot(monitor) cmds(01 02) vcp(10 12 16 18 1a 60(01 03 0F) D6(01 04 05)))");
        Assert.Equal(7, codes.Count);
        Assert.Contains((byte)0x1A, codes);
        Assert.Contains((byte)0x60, codes);
        Assert.DoesNotContain((byte)0x0F, codes);
        Assert.DoesNotContain((byte)0x04, codes);
    }
    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("(cmds(01 02))")]
    public void MissingCapabilitiesAllowFallbackProbes(string input) => Assert.Empty(VcpCapabilities.Parse(input));
    [Theory]
    [InlineData("0x1a", 26)] [InlineData("FF", 255)] [InlineData("10", 16)]
    public void VcpCodesAreHexadecimal(string text, byte value) => Assert.Equal(value, VcpSetting.ParseCode(text));
    [Theory]
    [InlineData("100")] [InlineData("-1")] [InlineData("gg")] [InlineData("")]
    public void InvalidVcpCodesAreRejected(string input) => Assert.Throws<ArgumentException>(() => VcpSetting.ParseCode(input));
    [Fact]
    public void ChangingCodeRequiresDisablingGuard()
    {
        var row = new VcpSetting { Code = "10", IsGuarded = true, IsSupported = true };
        Assert.Throws<InvalidOperationException>(() => row.Code = "12");
        Assert.True(row.IsGuarded);
        Assert.Equal("10", row.Code);
        row.IsGuarded = false;
        row.Code = "12";
        Assert.False(row.IsSupported);
    }
    [Fact]
    public void RestoreDriftAfterPowerLossAndVerifyReadBack()
    {
        using var device = new FakeDevice { Current = 50 };
        var row = new VcpSetting { Code = "12", IsGuarded = true, GuardValue = 70 };
        Assert.True(VcpGuard.Restore(device, row));
        Assert.Equal(70u, device.Current);
        Assert.Equal(1, device.Writes);
        Assert.Equal(2, device.Reads);
        Assert.Equal(70u, row.GuardValue);
    }
    [Fact]
    public void CorrectValueCausesNoWrites()
    {
        using var device = new FakeDevice { Current = 70 };
        Assert.False(VcpGuard.Restore(device, new VcpSetting { Code = "16", IsGuarded = true, GuardValue = 70 }));
        Assert.Equal(0, device.Writes);
    }
    [Fact]
    public void ForcedRestoreRewritesMatchingValue()
    {
        using var device = new FakeDevice { Current = 42 };
        Assert.True(VcpGuard.Restore(device, new VcpSetting { Code = "18", IsGuarded = true, GuardValue = 42 }, force: true));
        Assert.Equal(1, device.Writes);
        Assert.Equal(42u, device.Current);
    }
    [Fact]
    public void ForcedRestoreLeavesUnguardedValueAlone()
    {
        using var device = new FakeDevice { Current = 42 };
        Assert.False(VcpGuard.Restore(device, new VcpSetting { Code = "10", IsGuarded = false }, force: true));
        Assert.Equal(0, device.Reads);
        Assert.Equal(0, device.Writes);
    }
    [Fact]
    public void UnguardedValueCausesNoTraffic()
    {
        using var device = new FakeDevice();
        Assert.False(VcpGuard.Restore(device, new VcpSetting { Code = "10", IsGuarded = false }));
        Assert.Equal(0, device.Reads);
        Assert.Equal(0, device.Writes);
    }
    [Theory]
    [InlineData(false, 100, 50)]
    [InlineData(true, 0, 0)]
    [InlineData(true, 100, 101)]
    public void DisconnectedOrOutOfRangeNeverWrites(bool readable, uint maximum, uint expected)
    {
        using var device = new FakeDevice { Readable = readable, Maximum = maximum };
        Assert.Throws<InvalidOperationException>(() => VcpGuard.Restore(device, new VcpSetting { Code = "18", IsGuarded = true, GuardValue = expected }));
        Assert.Equal(0, device.Writes);
    }
    [Fact]
    public void FailedWriteReadBackIsReported()
    {
        using var device = new FakeDevice { IgnoreWrites = true };
        Assert.Throws<InvalidOperationException>(() => VcpGuard.Restore(device, new VcpSetting { Code = "1A", IsGuarded = true, GuardValue = 70 }));
    }
    private sealed class FakeDevice : IVcpDevice
    {
        public string Capabilities => "";
        public uint Current, Maximum = 100;
        public int Reads, Writes;
        public bool Readable = true, IgnoreWrites;
        public bool Read(byte code, out uint value, out uint maximum) { Reads++; value = Current; maximum = Maximum; return Readable; }
        public void Write(byte code, uint value) { Writes++; if (!IgnoreWrites) Current = value; }
        public void Dispose() { }
    }
}
