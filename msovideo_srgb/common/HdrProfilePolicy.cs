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

        public static string InstalledPath(string profile) =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "drivers", "color", Path.GetFileName(profile ?? ""));

        // A Windows HDR (PQ) calibration profile carries an MHC2 tag and identity
        // TRCs: its tone response lives in the MHC2 regamma LUT. Used as an SDR
        // source it describes a linear panel, so the SDR clamp must refuse it.
        public static bool IsHdrCalibrationProfile(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
                return IsHdrCalibrationProfile(File.ReadAllBytes(path));
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static bool IsHdrCalibrationProfile(byte[] data)
        {
            if (data == null || data.Length < 132) return false;
            if (Ascii(data, 0x24) != "acsp" || Ascii(data, 0x0C) != "mntr") return false;
            uint count = U32(data, 128);
            if (count > 1024 || 132 + 12L * count > data.Length) return false;
            bool mhc2 = false, hdrCalibrationApp = false;
            int identityTrcs = 0;
            for (int i = 0; i < count; i++)
            {
                int entry = 132 + 12 * i;
                string sig = Ascii(data, entry);
                long offset = U32(data, entry + 4), size = U32(data, entry + 8);
                if (offset + size > data.Length) continue;
                if (sig == "MHC2") mhc2 = true;
                else if (sig == "MSCA") hdrCalibrationApp = true; // written by the Windows HDR Calibration app
                else if ((sig == "rTRC" || sig == "gTRC" || sig == "bTRC") && IsIdentityCurve(data, (int)offset, (int)size)) identityTrcs++;
            }
            return mhc2 && (identityTrcs == 3 || hdrCalibrationApp);
        }

        private static bool IsIdentityCurve(byte[] data, int offset, int size)
        {
            if (size < 12 || Ascii(data, offset) != "curv") return false;
            uint entries = U32(data, offset + 8);
            if (entries == 0) return true; // ICC: an empty curve is the identity
            return entries == 1 && size >= 14 && data[offset + 12] == 1 && data[offset + 13] == 0; // gamma 1.0
        }

        private static string Ascii(byte[] data, int offset) =>
            offset + 4 <= data.Length ? new string(new[] { (char)data[offset], (char)data[offset + 1], (char)data[offset + 2], (char)data[offset + 3] }) : "";

        private static uint U32(byte[] data, int offset) =>
            (uint)(data[offset] << 24 | data[offset + 1] << 16 | data[offset + 2] << 8 | data[offset + 3]);
    }
}
