using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using msovideo_srgb;
using Xunit;

public class HdrSdrMatchTests
{
    private static double Srgb(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    private static readonly Func<double, double> Gamma22 = v => Math.Pow(v, 2.2);

    [Theory]
    [InlineData(0.0001)]
    [InlineData(0.1)]
    [InlineData(100)]
    [InlineData(280)]
    [InlineData(1000)]
    [InlineData(10000)]
    public void PqRoundTrips(double nits)
    {
        Assert.Equal(nits, HdrSdrMatch.PqToNits(HdrSdrMatch.NitsToPq(nits)), 6);
    }

    [Fact]
    public void PqMatchesSt2084ReferenceValues()
    {
        Assert.Equal(0.5081, HdrSdrMatch.NitsToPq(100), 4);
        Assert.Equal(0.7518, HdrSdrMatch.NitsToPq(1000), 4);
        Assert.Equal(1.0, HdrSdrMatch.NitsToPq(10000), 10);
        Assert.Equal(0.0, HdrSdrMatch.NitsToPq(0));
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.25)]
    [InlineData(0.5)]
    [InlineData(0.8)]
    public void SdrLevelsFollowTargetCurve(double v)
    {
        const double white = 280;
        double windowsNits = white * Srgb(v);
        Assert.Equal(white * Math.Pow(v, 2.2), HdrSdrMatch.MapNits(windowsNits, white, Gamma22), 6);
    }

    [Theory]
    [InlineData(280)]
    [InlineData(281)]
    [InlineData(1000)]
    public void LevelsAtOrAboveSdrWhiteAreUnchanged(double nits)
    {
        Assert.Equal(nits, HdrSdrMatch.MapNits(nits, 280, Gamma22), 9);
    }

    [Fact]
    public void BlackFloorLiftsShadows()
    {
        Assert.Equal(0.1, HdrSdrMatch.MapNits(0, 200, Gamma22, 0.1), 9);
        Assert.Equal(200, HdrSdrMatch.MapNits(200, 200, Gamma22, 0.1), 9);
    }

    [Fact]
    public void IdentityBaseLutIsMonotonicAndUntouchedAboveSdrWhite()
    {
        const double white = 240;
        var luts = HdrSdrMatch.ComposeLuts(null, 4096, white, Gamma22);
        Assert.Equal(3, luts.Length);
        Assert.Equal(0, luts[0][0]);
        double whiteCode = HdrSdrMatch.NitsToPq(white);
        for (int j = 1; j < 4096; j++)
        {
            Assert.True(luts[1][j] >= luts[1][j - 1] - 1e-12);
            double x = j / 4095.0;
            if (x > whiteCode + 1e-6) Assert.Equal(x, luts[1][j], 6);
        }
        Assert.Equal(1.0, luts[2][4095], 6);
    }

    [Fact]
    public void BaseLutIsAppliedAfterTheSdrMapping()
    {
        var curve = Enumerable.Range(0, 1024).Select(i => Math.Pow(i / 1023.0, 1.1)).ToArray();
        var baseLuts = new[] { curve, curve, curve };
        var luts = HdrSdrMatch.ComposeLuts(baseLuts, 1024, 200, Gamma22);
        for (int j = 0; j < 1024; j++)
        {
            double x = j / 1023.0;
            double expected = j == 0 ? curve[0] : HdrSdrMatch.Sample(curve, HdrSdrMatch.NitsToPq(HdrSdrMatch.MapNits(HdrSdrMatch.PqToNits(x), 200, Gamma22)));
            Assert.Equal(expected, luts[0][j], 9);
        }
    }

    [Fact]
    public void D65NeedsNoWhiteGain()
    {
        var gains = HdrSdrMatch.WhiteGains(0.3127, 0.3290);
        foreach (var g in gains) Assert.Equal(1.0, g, 9);
    }

    [Fact]
    public void WarmWhiteLowersBlue()
    {
        var gains = HdrSdrMatch.WhiteGains(0.3457, 0.3585);
        Assert.Equal(1.0, gains[0], 9);
        Assert.True(gains[2] < 0.8);
        Assert.True(gains.All(g => g > 0 && g <= 1));
    }

    [Fact]
    public void WhiteGainsScaleLutChannels()
    {
        var gains = new[] { 1.0, 0.9, 0.7 };
        var luts = HdrSdrMatch.ComposeLuts(null, 1024, 200, Gamma22, 0, gains);
        Assert.Equal(1.0, luts[0][1023], 6);
        Assert.Equal(HdrSdrMatch.NitsToPq(10000 * 0.7), luts[2][1023], 6);
    }

    [Fact]
    public void Mhc2RoundTrips()
    {
        var source = new HdrSdrMatch.Mhc2
        {
            MinLuminance = 0.05,
            PeakLuminance = 1470,
            Matrix = new double[,] { { 1.01, -0.01, 0, 0 }, { 0.002, 0.998, 0, 0 }, { 0, 0.01, 0.99, 0 } },
            Luts = new[] { new[] { 0, 0.5, 1.0 }, new[] { 0, 0.4, 0.9 }, new[] { 0, 0.3, 0.8 } },
        };
        var read = HdrSdrMatch.ReadMhc2(HdrSdrMatch.WriteMhc2(source));
        Assert.Equal(0.05, read.MinLuminance, 4);
        Assert.Equal(1470, read.PeakLuminance, 4);
        Assert.Equal(-0.01, read.Matrix[0, 1], 4);
        Assert.Equal(0.99, read.Matrix[2, 2], 4);
        Assert.Equal(0.3, read.Luts[2][1], 4);
        Assert.Equal(0.9, read.Luts[1][2], 4);
    }

    private static byte[] NeutralProfile(double peak = 1000)
    {
        var tags = HdrSdrMatch.NeutralHdrTags(0, peak);
        tags.Add(new KeyValuePair<string, byte[]>("desc", HdrSdrMatch.DescriptionTag("test", true)));
        tags.Add(new KeyValuePair<string, byte[]>("MHC2", HdrSdrMatch.WriteMhc2(new HdrSdrMatch.Mhc2
        {
            PeakLuminance = peak,
            Matrix = new double[,] { { 1, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 } },
            Luts = HdrSdrMatch.ComposeLuts(null, 256, 200, Gamma22),
        })));
        return HdrSdrMatch.AssembleProfile(null, tags);
    }

    private static void AssertValidProfileId(byte[] icc)
    {
        var temp = (byte[])icc.Clone();
        for (int i = 44; i < 48; i++) temp[i] = 0;
        for (int i = 64; i < 68; i++) temp[i] = 0;
        for (int i = 84; i < 100; i++) temp[i] = 0;
        using (var md5 = MD5.Create()) Assert.Equal(md5.ComputeHash(temp), icc.Skip(84).Take(16).ToArray());
    }

    [Fact]
    public void NeutralProfileIsAWindowsHdrProfile()
    {
        var icc = NeutralProfile();
        Assert.Equal((uint)icc.Length, (uint)(icc[0] << 24 | icc[1] << 16 | icc[2] << 8 | icc[3]));
        Assert.True(HdrProfilePolicy.IsHdrCalibrationProfile(icc));
        Assert.Equal(256, HdrSdrMatch.ReadMhc2(HdrSdrMatch.ReadTags(icc)["MHC2"]).Luts[0].Length);
        AssertValidProfileId(icc);
    }

    [Fact]
    public void DerivedProfileKeepsBaseTagsAndReplacesMhc2()
    {
        var baseIcc = NeutralProfile(1470);
        var newMhc2 = HdrSdrMatch.WriteMhc2(new HdrSdrMatch.Mhc2 { PeakLuminance = 1470, Luts = HdrSdrMatch.ComposeLuts(null, 1024, 300, Gamma22) });
        var derived = HdrSdrMatch.AssembleProfile(baseIcc, new List<KeyValuePair<string, byte[]>>
        {
            new KeyValuePair<string, byte[]>("desc", HdrSdrMatch.DescriptionTag("derived", HdrSdrMatch.IsVersion4(baseIcc))),
            new KeyValuePair<string, byte[]>("MHC2", newMhc2),
        });
        var baseTags = HdrSdrMatch.ReadTags(baseIcc);
        var tags = HdrSdrMatch.ReadTags(derived);
        Assert.Equal(baseTags.Keys.OrderBy(k => k), tags.Keys.OrderBy(k => k));
        Assert.Equal(baseTags["rXYZ"], tags["rXYZ"]);
        Assert.Equal(baseTags["lumi"], tags["lumi"]);
        Assert.Equal(1024, HdrSdrMatch.ReadMhc2(tags["MHC2"]).Luts[0].Length);
        Assert.Equal(baseIcc.Skip(4).Take(76), derived.Skip(4).Take(76));
        Assert.True(HdrProfilePolicy.IsHdrCalibrationProfile(derived));
        AssertValidProfileId(derived);
    }

    [Fact]
    public void Version2DescriptionUsesTextDescriptionType()
    {
        var desc = HdrSdrMatch.DescriptionTag("abc", false);
        Assert.Equal("desc", System.Text.Encoding.ASCII.GetString(desc, 0, 4));
        Assert.Equal(4, desc[11]);
        Assert.Equal("abc", System.Text.Encoding.ASCII.GetString(desc, 12, 3));
    }

    [Fact]
    public void RejectsNonIccBase()
    {
        Assert.Throws<FormatException>(() => HdrSdrMatch.AssembleProfile(new byte[200], new List<KeyValuePair<string, byte[]>>()));
        Assert.Throws<FormatException>(() => HdrSdrMatch.ReadMhc2(new byte[10]));
    }
}
