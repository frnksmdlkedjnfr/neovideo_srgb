using System;
using msovideo_srgb;
using Xunit;

public class CalibrationTests
{
    [Theory]
    [InlineData(.3127, .329)]
    [InlineData(.3457, .3585)]
    [InlineData(.28, .29)]
    public void WhiteSlidersRoundTripCoordinates(double x, double y)
    {
        double warm = WhitePointAdjustment.Warm(x, y), tint = WhitePointAdjustment.Tint(x, y);
        Assert.Equal(x, WhitePointAdjustment.X(warm, tint), 12);
        Assert.Equal(y, WhitePointAdjustment.Y(warm, tint), 12);
    }
    [Fact]
    public void WarmAndTintAxesAreIndependent()
    {
        Assert.Equal(17, WhitePointAdjustment.Warm(WhitePointAdjustment.X(17, -22), WhitePointAdjustment.Y(17, -22)), 9);
        Assert.Equal(-22, WhitePointAdjustment.Tint(WhitePointAdjustment.X(17, -22), WhitePointAdjustment.Y(17, -22)), 9);
        Assert.True(WhitePointAdjustment.X(10, 0) > .3127);
        Assert.True(WhitePointAdjustment.Y(10, 0) > .329);
        Assert.True(WhitePointAdjustment.X(0, 10) > .3127);
        Assert.True(WhitePointAdjustment.Y(0, 10) < .329);
    }
    [Fact]
    public void D65AndD50CctArePlausible()
    {
        Assert.InRange(WhitePointAdjustment.EstimateCct(.3127, .329).Value, 6400, 6600);
        Assert.InRange(WhitePointAdjustment.EstimateCct(.3457, .3585).Value, 4900, 5100);
    }
    [Theory]
    [InlineData(double.NaN, .329)]
    [InlineData(.3127, double.PositiveInfinity)]
    [InlineData(.9, .9)]
    [InlineData(.3127, 0)]
    public void InvalidCoordinatesHaveNoCct(double x, double y)
    {
        Assert.False(WhitePointAdjustment.IsValid(x, y));
        Assert.Null(WhitePointAdjustment.EstimateCct(x, y));
    }
    [Fact]
    public void StronglyTintedWhiteHasNoMeaningfulCct() => Assert.Null(WhitePointAdjustment.EstimateCct(.3, .6));
    [Theory]
    [InlineData("HDR.icc", "hdr.ICC", true)]
    [InlineData("/profiles/HDR.icc", "/installed/hdr.icc", true)]
    [InlineData("", "", false)]
    [InlineData("HDR.icc", "SDR.icc", false)]
    [InlineData("HDR.icc", null, false)]
    public void HdrVerificationRequiresExpectedProfile(string expected, string actual, bool matches) =>
        Assert.Equal(matches, HdrProfilePolicy.Matches(expected, actual));
}
