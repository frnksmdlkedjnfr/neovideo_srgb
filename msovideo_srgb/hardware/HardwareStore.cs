using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace msovideo_srgb
{
    // Hardware values belong to a physical display, never a shared preset.
    public static class HardwareStore
    {
        private static readonly object Sync = new object();
        private static readonly string FilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "hardware.xml");
        private static XElement Load() => File.Exists(FilePath) ? XElement.Load(FilePath) : new XElement("hardware");
        public static string HdrProfile(string path)
        {
            lock (Sync) return (string)Load().Elements("hdr").FirstOrDefault(e => (string)e.Attribute("path") == path)?.Attribute("profile") ?? "";
        }
        public static void SetHdrProfile(string path, string profile)
        {
            lock (Sync)
            {
                var root = Load();
                root.Elements("hdr").Where(e => (string)e.Attribute("path") == path).Remove();
                root.Add(new XElement("hdr", new XAttribute("path", path), new XAttribute("profile", profile ?? "")));
                string temp = FilePath + ".tmp";
                root.Save(temp);
                if (File.Exists(FilePath)) File.Replace(temp, FilePath, null); else File.Move(temp, FilePath);
            }
        }
        public static List<VcpSetting> Read(string path)
        {
            lock (Sync)
            {
                var monitor = Load().Elements("monitor").FirstOrDefault(e => (string)e.Attribute("path") == path);
                return monitor?.Elements("vcp").Select(e => new VcpSetting {
                    Name = (string)e.Attribute("name"), Code = (string)e.Attribute("code"),
                    Value = (uint?)e.Attribute("value") ?? 0, GuardValue = (uint?)e.Attribute("guardValue") ?? 0,
                    IsGuarded = (bool?)e.Attribute("guarded") ?? false,
                    IsSelected = (bool?)e.Attribute("selected") ?? false }).ToList() ?? Defaults();
            }
        }
        public static List<VcpSetting> Defaults() => new List<VcpSetting> {
            new VcpSetting { Name = L.Get("Brightness"), Code = "10" }, new VcpSetting { Name = L.Get("Contrast"), Code = "12" },
            new VcpSetting { Name = L.Get("Red gain"), Code = "16" }, new VcpSetting { Name = L.Get("Green gain"), Code = "18" },
            new VcpSetting { Name = L.Get("Blue gain"), Code = "1A" } };
        public static void Save(string path, IEnumerable<VcpSetting> values)
        {
            lock (Sync)
            {
                var root = Load();
                root.Elements("monitor").Where(e => (string)e.Attribute("path") == path).Remove();
                root.Add(new XElement("monitor", new XAttribute("path", path), values.Select(v => new XElement("vcp",
                    new XAttribute("name", v.Name ?? "VCP"), new XAttribute("code", v.CodeByte.ToString("X2", CultureInfo.InvariantCulture)),
                    new XAttribute("value", v.Value), new XAttribute("selected", v.IsSelected),
                    new XAttribute("guarded", v.IsGuarded), new XAttribute("guardValue", v.GuardValue)))));
                string temp = FilePath + ".tmp";
                root.Save(temp);
                if (File.Exists(FilePath)) File.Replace(temp, FilePath, null); else File.Move(temp, FilePath);
            }
        }
    }
}
