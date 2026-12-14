using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using msovideo_srgb;
using Xunit;

public class HdrSwitchTests
{
    // Minimal ICC display profile: header, tag table and the tags the policy reads.
    private static byte[] Profile(bool mhc2, byte[] trc, string deviceClass = "mntr", bool msca = false)
    {
        var tags = new List<(string sig, byte[] data)>
        {
            ("rTRC", trc), ("gTRC", trc), ("bTRC", trc),
        };
        if (mhc2) tags.Add(("MHC2", Encoding.ASCII.GetBytes("MHC2").Concat4(new byte[32])));
        if (msca) tags.Add(("MSCA", Encoding.ASCII.GetBytes("text").Concat4(new byte[12])));
        int offset = 132 + 12 * tags.Count;
        var body = new MemoryStream();
        var table = new MemoryStream();
        foreach (var (sig, data) in tags)
        {
            table.Write(Encoding.ASCII.GetBytes(sig));
            table.Write(BigEndian((uint)(offset + body.Length)));
            table.Write(BigEndian((uint)data.Length));
            body.Write(data);
            while (body.Length % 4 != 0) body.WriteByte(0);
        }
        var header = new byte[128];
        Encoding.ASCII.GetBytes(deviceClass).CopyTo(header, 0x0C);
        Encoding.ASCII.GetBytes("RGB XYZ ").CopyTo(header, 0x10);
        Encoding.ASCII.GetBytes("acsp").CopyTo(header, 0x24);
        var result = new MemoryStream();
        result.Write(header);
        result.Write(BigEndian((uint)tags.Count));
        result.Write(table.ToArray());
        result.Write(body.ToArray());
        return result.ToArray();
    }

    private static byte[] BigEndian(uint value) => new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };
    private static byte[] Curve(params byte[] payload)
    {
        uint entries = payload.Length == 0 ? 0u : payload.Length == 2 ? 1u : (uint)(payload.Length / 2);
        return Encoding.ASCII.GetBytes("curv").Concat4(new byte[4]).Concat4(BigEndian(entries)).Concat4(payload);
    }

    [Fact]
    public void WindowsHdrCalibrationProfileIsRejectedAsSdrSource()
    {
        Assert.True(HdrProfilePolicy.IsHdrCalibrationProfile(Profile(mhc2: true, trc: Curve())));
        Assert.True(HdrProfilePolicy.IsHdrCalibrationProfile(Profile(mhc2: true, trc: Curve(1, 0))));
        // Windows HDR Calibration app: MHC2 + MSCA with a nominal gamma 2.2 TRC
        Assert.True(HdrProfilePolicy.IsHdrCalibrationProfile(Profile(mhc2: true, trc: Curve(2, 0x33), msca: true)));
    }

    [Fact]
    public void MeasuredSdrProfilesStayUsable()
    {
        // gamma 2.2 (u8Fixed8 0x0233) with MHC2, as the generated SDR profiles carry
        Assert.False(HdrProfilePolicy.IsHdrCalibrationProfile(Profile(mhc2: true, trc: Curve(2, 0x33))));
        // identity curves without MHC2: not a Windows HDR calibration profile
        Assert.False(HdrProfilePolicy.IsHdrCalibrationProfile(Profile(mhc2: false, trc: Curve())));
        // sampled curve with MHC2
        Assert.False(HdrProfilePolicy.IsHdrCalibrationProfile(Profile(mhc2: true, trc: Curve(0, 0, 0x40, 0, 0xFF, 0xFF))));
        Assert.False(HdrProfilePolicy.IsHdrCalibrationProfile(Profile(mhc2: true, trc: Curve(), deviceClass: "scnr")));
    }

    [Fact]
    public void TruncatedOrMissingFilesAreNotClassifiedAsHdr()
    {
        var data = Profile(mhc2: true, trc: Curve());
        Assert.False(HdrProfilePolicy.IsHdrCalibrationProfile(data.AsSpan(0, 140).ToArray()));
        Assert.False(HdrProfilePolicy.IsHdrCalibrationProfile((byte[])null));
        Assert.False(HdrProfilePolicy.IsHdrCalibrationProfile(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".icc")));
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".icc");
        try { File.WriteAllBytes(file, data); Assert.True(HdrProfilePolicy.IsHdrCalibrationProfile(file)); }
        finally { File.Delete(file); }
    }

    [Fact]
    public void InstalledPathUsesTheWindowsColorFolder()
    {
        string installed = HdrProfilePolicy.InstalledPath(@"E:\Backups\Colour Profiles\hdr.icc");
        Assert.Equal("hdr.icc", Path.GetFileName(installed));
        Assert.EndsWith(Path.Combine("spool", "drivers", "color", "hdr.icc"), installed);
    }

    [Fact]
    public void AggregateGuardFailuresShowTheirCauses()
    {
        var error = new AggregateException(
            new InvalidOperationException("Green gain: VCP value unavailable or outside the supported range."),
            new AggregateException(new InvalidOperationException("Blue gain: VCP read-back does not match the guarded value.")),
            new InvalidOperationException("Green gain: VCP value unavailable or outside the supported range."));
        Assert.Equal("Green gain: VCP value unavailable or outside the supported range.; Blue gain: VCP read-back does not match the guarded value.",
            ExceptionText.Describe(error));
        Assert.Equal("plain", ExceptionText.Describe(new Exception("plain")));
        Assert.Equal("", ExceptionText.Describe(null));
    }
}

internal static class ByteArrayExtensions
{
    public static byte[] Concat4(this byte[] first, byte[] second)
    {
        var result = new byte[first.Length + second.Length];
        first.CopyTo(result, 0);
        second.CopyTo(result, first.Length);
        return result;
    }
}
