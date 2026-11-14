using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using msovideo_srgb;
using Xunit;

// Only the non-Windows storage layer is linked into this test target.
namespace msovideo_srgb { public static class L { public static string Get(string key) => key; } }

public class ModeAndPersistenceTests
{
    [Fact]
    public void HdrSdrTransitionSuspendsAndRestoresWithoutLosingRequest()
    {
        bool requested = true;
        Assert.True(ClampModePolicy.ApplySdr(false, requested, true));
        Assert.False(ClampModePolicy.ApplySdr(true, requested, true));
        Assert.True(ClampModePolicy.ApplySdr(false, requested, true));
        Assert.False(ClampModePolicy.ApplySdr(false, false, true));
        Assert.False(ClampModePolicy.ApplySdr(false, true, false));
    }
    [Fact]
    public void SameFilenameDoesNotVerifyDifferentProfileContents()
    {
        string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(folder);
        try
        {
            string a = Path.Combine(folder, "selected.icc"), b = Path.Combine(folder, "installed.icc");
            File.WriteAllText(a, "new calibration"); File.WriteAllText(b, "old calibration");
            Assert.False(HdrProfilePolicy.SameContents(a, b));
            File.Copy(a, b, true);
            Assert.True(HdrProfilePolicy.SameContents(a, b));
            File.Delete(a);
            Assert.False(HdrProfilePolicy.SameContents(a, b));
        }
        finally { Directory.Delete(folder, true); }
    }
    [Fact]
    public void HardwareTargetsPersistPerDisplayOutsidePresets()
    {
        string a = "display-A-" + Guid.NewGuid(), b = "display-B-" + Guid.NewGuid();
        HardwareStore.Save(a, new[] { new VcpSetting { Name = "Contrast", Code = "12", Value = 80,
            IsGuarded = true, GuardValue = 80 } });
        HardwareStore.Save(b, new[] { new VcpSetting { Name = "Contrast", Code = "12", Value = 60 } });
        HardwareStore.SetHdrProfile(a, "a.icc");
        HardwareStore.SetHdrProfile(b, "b.icc");
        var first = Assert.Single(HardwareStore.Read(a));
        Assert.True(first.IsGuarded);
        Assert.False(first.HasReading);
        Assert.Equal("80", first.EditableValue);
        Assert.Equal(80u, first.GuardValue);
        Assert.False(Assert.Single(HardwareStore.Read(b)).IsGuarded);
        Assert.Equal("a.icc", HardwareStore.HdrProfile(a));
        Assert.Equal("b.icc", HardwareStore.HdrProfile(b));
        first.IsGuarded = false;
        first.Code = "16";
        HardwareStore.Save(a, new[] { first });
        Assert.False(Assert.Single(HardwareStore.Read(a)).IsGuarded);
        Assert.Equal("a.icc", HardwareStore.HdrProfile(a));
    }
    [Fact]
    public void AllUiResourceKeysExistInBothChineseDictionaries()
    {
        XNamespace key = "http://schemas.microsoft.com/winfx/2006/xaml";
        var dictionaries = new[] { "en", "zh-Hans", "zh-Hant" }.Select(lang => XDocument.Load(Path.Combine(AppContext.BaseDirectory, "localization", lang + ".xaml"))
            .Root.Elements().ToDictionary(e => (string)e.Attribute(key + "Key"), e => e.Value)).ToArray();
        Assert.Equal(dictionaries[0].Keys.OrderBy(k => k), dictionaries[1].Keys.OrderBy(k => k));
        Assert.Equal(dictionaries[0].Keys.OrderBy(k => k), dictionaries[2].Keys.OrderBy(k => k));
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "ui"), "*.xaml"))
            foreach (Match match in Regex.Matches(File.ReadAllText(file), @"\{local:Loc Key='([^']+)'\}"))
                foreach (var dict in dictionaries) Assert.True(dict.ContainsKey(match.Groups[1].Value), match.Groups[1].Value);
        Assert.All(dictionaries.SelectMany(d => d.Values), value => Assert.False(string.IsNullOrWhiteSpace(value)));
        Assert.Equal("進階", dictionaries[2]["Advanced"]);
        Assert.Equal("高级", dictionaries[1]["Advanced"]);
    }
}
