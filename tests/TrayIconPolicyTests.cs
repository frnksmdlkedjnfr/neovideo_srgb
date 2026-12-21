using msovideo_srgb;
using Xunit;

public class TrayIconPolicyTests
{
    private const string Exe = @"C:\Applications\neovideo_srgb\v1.0.7\yesvideo_srgb.exe";

    [Fact]
    public void MatchesLiteralPathIgnoringCase()
    {
        Assert.True(TrayIconPolicy.SameExecutable(@"c:\applications\NEOVIDEO_SRGB\v1.0.7\yesvideo_srgb.exe", Exe));
    }

    [Fact]
    public void DoesNotMatchAnOlderInstallFolder()
    {
        Assert.False(TrayIconPolicy.SameExecutable(@"C:\Applications\neovideo_srgb\v1.0.6\yesvideo_srgb.exe", Exe));
        Assert.False(TrayIconPolicy.SameExecutable(@"C:\Applications\yesvideo_srgb\yesvideo_srgb.exe", Exe));
    }

    [Fact]
    public void MatchesKnownFolderGuidForm()
    {
        const string programFiles = @"C:\Program Files\neovideo_srgb\yesvideo_srgb.exe";
        Assert.True(TrayIconPolicy.SameExecutable(@"{6D809377-6AF0-444B-8957-A3773F02200E}\neovideo_srgb\yesvideo_srgb.exe", programFiles));
        Assert.False(TrayIconPolicy.SameExecutable(@"{6D809377-6AF0-444B-8957-A3773F02200E}\other\yesvideo_srgb.exe", programFiles));
        Assert.False(TrayIconPolicy.SameExecutable(@"{6D809377-6AF0-444B-8957-A3773F02200E}", programFiles));
    }

    [Fact]
    public void RejectsMissingValues()
    {
        Assert.False(TrayIconPolicy.SameExecutable(null, Exe));
        Assert.False(TrayIconPolicy.SameExecutable("", Exe));
    }

    [Fact]
    public void PromotesOnFirstRun()
    {
        Assert.True(TrayIconPolicy.ShouldPromote(Exe, null, null));
        Assert.True(TrayIconPolicy.ShouldPromote(Exe, "", null));
    }

    [Fact]
    public void LeavesAnIconItAlreadyPromoted()
    {
        Assert.False(TrayIconPolicy.ShouldPromote(Exe, Exe.ToUpperInvariant(), 1));
    }

    [Fact]
    public void NewFolderFollowsWhatTheUserDidWithThePreviousIcon()
    {
        const string previous = @"C:\Applications\neovideo_srgb\v1.0.6\yesvideo_srgb.exe";
        Assert.False(TrayIconPolicy.ShouldPromote(Exe, previous, 0));
        Assert.True(TrayIconPolicy.ShouldPromote(Exe, previous, 1));
        Assert.True(TrayIconPolicy.ShouldPromote(Exe, previous, null));
    }
}
