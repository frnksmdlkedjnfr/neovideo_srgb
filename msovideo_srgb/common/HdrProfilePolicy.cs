using System;
using System.IO;
using System.Security.Cryptography;
using System.Linq;

namespace msovideo_srgb
{
    public static class HdrProfilePolicy
    {
        public static bool SameContents(string expectedFile, string installedFile)
        {
            if (!File.Exists(expectedFile) || !File.Exists(installedFile)) return false;
            using (var expected = File.OpenRead(expectedFile))
            using (var installed = File.OpenRead(installedFile))
            using (var sha = SHA256.Create()) return sha.ComputeHash(expected).SequenceEqual(sha.ComputeHash(installed));
        }
        public static bool Matches(string expected, string actual) =>
            !string.IsNullOrWhiteSpace(expected) && !string.IsNullOrWhiteSpace(actual) &&
            string.Equals(Path.GetFileName(expected), Path.GetFileName(actual), StringComparison.OrdinalIgnoreCase);
    }
}
