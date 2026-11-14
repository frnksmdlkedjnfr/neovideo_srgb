using System;
using System.Collections.Generic;
using msovideo_srgb;
using Xunit;

public class CompatibilityTests
{
    [Fact]
    public void Nvapi104FallsBackOnlyAfterSuccessfulCleanup()
    {
        var calls = new List<string>();
        Assert.True(NvapiFallback.Apply(() => { calls.Add("primary"); throw new ExternalAPIException("NVAPI", -104); },
            () => calls.Add("clear"), () => calls.Add("MHC2")));
        Assert.Equal(new[] { "primary", "clear", "MHC2" }, calls);
    }
    [Fact]
    public void FailedCleanupPreventsDoubleCalibration()
    {
        bool fallback = false;
        Assert.Throws<InvalidOperationException>(() => NvapiFallback.Apply(() => { throw new ExternalAPIException("NVAPI", -104); },
            () => { throw new InvalidOperationException("cleanup failed"); }, () => fallback = true));
        Assert.False(fallback);
    }
    [Fact]
    public void OtherDriverErrorsAreNotHidden()
    {
        bool cleanup = false;
        Assert.Throws<ExternalAPIException>(() => NvapiFallback.Apply(() => { throw new ExternalAPIException("NVAPI", -1); },
            () => cleanup = true, () => { }));
        Assert.False(cleanup);
    }
    [Fact]
    public void HealthyNvapiDoesNotInvokeFallback() => Assert.False(NvapiFallback.Apply(() => { },
        () => throw new Exception("unexpected cleanup"), () => throw new Exception("unexpected fallback")));
    [Theory]
    [InlineData(1u, 50u, 100u, true)]
    [InlineData(0u, 50u, 100u, false)]
    [InlineData(2u, 50u, 100u, false)]
    [InlineData(1u, 50u, 0u, false)]
    [InlineData(1u, 101u, 100u, false)]
    public void OnlyWin32SetParameterRepliesAreWritable(uint type, uint current, uint maximum, bool allowed) =>
        Assert.Equal(allowed, VcpValuePolicy.IsWritable(type, current, maximum));
}
