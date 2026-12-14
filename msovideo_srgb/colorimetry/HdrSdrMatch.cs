using System;
using System.Collections.Generic;

namespace msovideo_srgb
{
    // Builds the MHC2 regamma LUT that makes SDR content shown in Windows HDR follow
    // the same tone curve as the SDR clamp. In HDR, Windows decodes SDR content with
    // the piecewise sRGB EOTF and scales it to the "SDR content brightness" level W;
    // the MHC2 LUT then receives PQ code values. Below W the LUT re-encodes each
    // level to W * target(v) instead of W * sRGB(v). Above W it is unchanged. The
    // optional base LUT (a measured Windows HDR calibration) is applied afterwards.
    //
    // MHC2 is one LUT for the whole output: native HDR content below W follows the
    // same curve. That is why the mode is a per-preset option.
    public static class HdrSdrMatch
    {
        private const double m1 = 2610.0 / 16384.0;
        private const double m2 = 2523.0 / 4096.0 * 128.0;
        private const double c1 = 3424.0 / 4096.0;
        private const double c2 = 2413.0 / 4096.0 * 32.0;
        private const double c3 = 2392.0 / 4096.0 * 32.0;

        public static double PqToNits(double e)
        {
            if (e <= 0) return 0;
            double p = Math.Pow(Math.Min(e, 1), 1 / m2);
            return 10000 * Math.Pow(Math.Max(p - c1, 0) / (c2 - c3 * p), 1 / m1);
        }

        public static double NitsToPq(double nits)
        {
            if (nits <= 0) return 0;
            double y = Math.Pow(Math.Min(nits, 10000) / 10000, m1);
            return Math.Pow((c1 + c2 * y) / (1 + c3 * y), m2);
        }

        public static double SrgbEncode(double linear)
        {
            if (linear <= 0) return 0;
            if (linear >= 1) return 1;
            return linear <= 0.0031308 ? linear * 12.92 : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055;
        }

        // target: SDR signal v (0..1) -> relative luminance (0..1, black subtracted),
        // the same curve the SDR clamp targets. blackNits lifts it to the display floor.
        public static double MapNits(double nits, double sdrWhite, Func<double, double> target, double blackNits = 0)
        {
            if (sdrWhite <= 0 || nits >= sdrWhite) return nits;
            double v = SrgbEncode(nits / sdrWhite);
            double black = Math.Max(0, Math.Min(blackNits, sdrWhite));
            return black + (sdrWhite - black) * Math.Max(0, Math.Min(1, target(v)));
        }

        public static double Sample(double[] lut, double x)
        {
            if (lut == null || lut.Length == 0) return x;
            if (x <= 0) return lut[0];
            if (x >= 1) return lut[lut.Length - 1];
            double index = x * (lut.Length - 1);
            int i = (int)index;
            double frac = index - i;
            return i + 1 < lut.Length ? lut[i] * (1 - frac) + lut[i + 1] * frac : lut[i];
        }

        // gains: per-channel factors in the output (BT.2020 PQ) RGB for a white point
        // change, max 1. baseLuts may be null for an identity base.
        public static double[][] ComposeLuts(double[][] baseLuts, int resolution, double sdrWhite, Func<double, double> target,
            double blackNits = 0, double[] gains = null)
        {
            if (resolution < 2) throw new ArgumentOutOfRangeException(nameof(resolution));
            var luts = new double[3][];
            for (int c = 0; c < 3; c++) luts[c] = new double[resolution];
            for (int j = 0; j < resolution; j++)
            {
                double x = j / (resolution - 1.0);
                double mapped = MapNits(PqToNits(x), sdrWhite, target, blackNits);
                for (int c = 0; c < 3; c++)
                {
                    double g = gains != null ? gains[c] : 1;
                    double y = j == 0 ? 0 : NitsToPq(mapped * g);
                    luts[c][j] = Sample(baseLuts?[c], y);
                }
            }
            return luts;
        }

        // Per-channel gains in BT.2020 RGB that turn R=G=B (D65) into the target white, max 1.
        public static double[] WhiteGains(double x, double y)
        {
            var target = Bt2020FromXy(x, y);
            var d65 = Bt2020FromXy(0.3127, 0.3290);
            if (target == null || d65 == null) return new[] { 1.0, 1.0, 1.0 };
            var g = new[] { target[0] / d65[0], target[1] / d65[1], target[2] / d65[2] };
            double max = Math.Max(g[0], Math.Max(g[1], g[2]));
            if (max <= 0 || g[0] <= 0 || g[1] <= 0 || g[2] <= 0) return new[] { 1.0, 1.0, 1.0 };
            return new[] { g[0] / max, g[1] / max, g[2] / max };
        }

        private static double[] Bt2020FromXy(double x, double y)
        {
            if (y <= 0 || x <= 0 || x + y >= 1) return null;
            double X = x / y, Y = 1, Z = (1 - x - y) / y;
            return new[]
            {
                1.7166512 * X - 0.3556708 * Y - 0.2533663 * Z,
                -0.6666844 * X + 1.6164812 * Y + 0.0157685 * Z,
                0.0176399 * X - 0.0427706 * Y + 0.9421031 * Z,
            };
        }

        public sealed class Mhc2
        {
            public double MinLuminance;
            public double PeakLuminance;
            public double[,] Matrix; // 3x4, null when absent
            public double[][] Luts;  // null when absent
        }

        public static Dictionary<string, byte[]> ReadTags(byte[] icc)
        {
            var tags = new Dictionary<string, byte[]>();
            if (icc == null || icc.Length < 132) throw new FormatException("Not an ICC profile");
            uint count = U32(icc, 128);
            if (count > 1024 || 132 + 12L * count > icc.Length) throw new FormatException("Invalid ICC tag table");
            for (int i = 0; i < count; i++)
            {
                int entry = 132 + 12 * i;
                string sig = Ascii(icc, entry);
                uint offset = U32(icc, entry + 4), size = U32(icc, entry + 8);
                if ((long)offset + size > icc.Length || tags.ContainsKey(sig)) continue;
                var data = new byte[size];
                Buffer.BlockCopy(icc, (int)offset, data, 0, (int)size);
                tags[sig] = data;
            }
            return tags;
        }

        public static Mhc2 ReadMhc2(byte[] tag)
        {
            if (tag == null || tag.Length < 36 || Ascii(tag, 0) != "MHC2") throw new FormatException("Invalid MHC2 tag");
            int entries = (int)U32(tag, 8);
            var result = new Mhc2 { MinLuminance = S15(tag, 12), PeakLuminance = S15(tag, 16) };
            uint matrixOffset = U32(tag, 20);
            if (matrixOffset != 0)
            {
                if (matrixOffset + 48 > tag.Length) throw new FormatException("Invalid MHC2 matrix");
                result.Matrix = new double[3, 4];
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 4; c++)
                        result.Matrix[r, c] = S15(tag, (int)matrixOffset + 16 * r + 4 * c);
            }
            if (entries > 0)
            {
                result.Luts = new double[3][];
                for (int ch = 0; ch < 3; ch++)
                {
                    int offset = (int)U32(tag, 24 + 4 * ch);
                    if (offset + 8 + 4L * entries > tag.Length || Ascii(tag, offset) != "sf32") throw new FormatException("Invalid MHC2 LUT");
                    result.Luts[ch] = new double[entries];
                    for (int j = 0; j < entries; j++) result.Luts[ch][j] = S15(tag, offset + 8 + 4 * j);
                }
            }
            return result;
        }

        public static byte[] WriteMhc2(Mhc2 mhc2)
        {
            int entries = mhc2.Luts != null ? mhc2.Luts[0].Length : 0;
            int matrixSize = mhc2.Matrix != null ? 48 : 0;
            int lutSize = 8 + 4 * entries;
            var buf = new byte[36 + matrixSize + (entries > 0 ? 3 * lutSize : 0)];
            PutAscii(buf, 0, "MHC2");
            PutU32(buf, 8, (uint)entries);
            PutS15(buf, 12, mhc2.MinLuminance);
            PutS15(buf, 16, mhc2.PeakLuminance);
            PutU32(buf, 20, (uint)(mhc2.Matrix != null ? 36 : 0));
            if (mhc2.Matrix != null)
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 4; c++)
                        PutS15(buf, 36 + 16 * r + 4 * c, mhc2.Matrix[r, c]);
            for (int ch = 0; ch < 3; ch++)
            {
                int offset = 36 + matrixSize + ch * lutSize;
                PutU32(buf, 24 + 4 * ch, entries > 0 ? (uint)offset : 0);
                if (entries == 0) continue;
                PutAscii(buf, offset, "sf32");
                for (int j = 0; j < entries; j++) PutS15(buf, offset + 8 + 4 * j, mhc2.Luts[ch][j]);
            }
            return buf;
        }

        public static byte[] DescriptionTag(string text, bool v4)
        {
            text = text ?? "";
            if (v4)
            {
                var utf16 = System.Text.Encoding.BigEndianUnicode.GetBytes(text);
                var buf = new byte[28 + utf16.Length];
                PutAscii(buf, 0, "mluc");
                PutU32(buf, 8, 1);
                PutU32(buf, 12, 12);
                PutAscii(buf, 16, "enUS");
                PutU32(buf, 20, (uint)utf16.Length);
                PutU32(buf, 24, 28);
                Buffer.BlockCopy(utf16, 0, buf, 28, utf16.Length);
                return buf;
            }
            var ascii = System.Text.Encoding.ASCII.GetBytes(text);
            // textDescriptionType: ASCII part, empty Unicode part, empty ScriptCode part (67 bytes).
            var desc = new byte[12 + ascii.Length + 1 + 8 + 3 + 67];
            PutAscii(desc, 0, "desc");
            PutU32(desc, 8, (uint)(ascii.Length + 1));
            Buffer.BlockCopy(ascii, 0, desc, 12, ascii.Length);
            return desc;
        }

        private static byte[] XyzTag(double x, double y, double z)
        {
            var buf = new byte[20];
            PutAscii(buf, 0, "XYZ ");
            PutS15(buf, 8, x); PutS15(buf, 12, y); PutS15(buf, 16, z);
            return buf;
        }

        private static byte[] Sf32Tag(double[] values)
        {
            var buf = new byte[8 + 4 * values.Length];
            PutAscii(buf, 0, "sf32");
            for (int i = 0; i < values.Length; i++) PutS15(buf, 8 + 4 * i, values[i]);
            return buf;
        }

        // Tags for a neutral Windows HDR profile (BT.2020 colorants, identity TRCs),
        // used when no measured Windows HDR calibration is selected.
        public static List<KeyValuePair<string, byte[]>> NeutralHdrTags(double minLuminance, double peakLuminance)
        {
            var identity = new byte[12];
            PutAscii(identity, 0, "curv");
            return new List<KeyValuePair<string, byte[]>>
            {
                new KeyValuePair<string, byte[]>("wtpt", XyzTag(0.9642, 1.0, 0.8249)),
                new KeyValuePair<string, byte[]>("chad", Sf32Tag(new[] { 1.0479298, 0.0229469, -0.0501922, 0.0296278, 0.9904344, -0.0170738, -0.0092430, 0.0150551, 0.7518742 })),
                new KeyValuePair<string, byte[]>("rXYZ", XyzTag(0.6734, 0.2790, -0.0019)),
                new KeyValuePair<string, byte[]>("gXYZ", XyzTag(0.1656, 0.6753, 0.0300)),
                new KeyValuePair<string, byte[]>("bXYZ", XyzTag(0.1251, 0.0457, 0.7969)),
                new KeyValuePair<string, byte[]>("rTRC", identity),
                new KeyValuePair<string, byte[]>("gTRC", identity),
                new KeyValuePair<string, byte[]>("bTRC", identity),
                new KeyValuePair<string, byte[]>("lumi", XyzTag(0, peakLuminance, 0)),
            };
        }

        // Copies baseIcc (header and tags, in order) and replaces or appends the given
        // tags; null baseIcc builds a v4.3 display profile from the tags alone. The
        // profile ID is recomputed.
        public static byte[] AssembleProfile(byte[] baseIcc, IList<KeyValuePair<string, byte[]>> replace)
        {
            var header = new byte[128];
            var tags = new List<KeyValuePair<string, byte[]>>();
            if (baseIcc != null)
            {
                if (baseIcc.Length < 132 || Ascii(baseIcc, 36) != "acsp") throw new FormatException("Not an ICC profile");
                Buffer.BlockCopy(baseIcc, 0, header, 0, 128);
                uint count = U32(baseIcc, 128);
                if (count > 1024 || 132 + 12L * count > baseIcc.Length) throw new FormatException("Invalid ICC tag table");
                for (int i = 0; i < count; i++)
                {
                    int entry = 132 + 12 * i;
                    uint offset = U32(baseIcc, entry + 4), size = U32(baseIcc, entry + 8);
                    if ((long)offset + size > baseIcc.Length) throw new FormatException("Invalid ICC tag");
                    var data = new byte[size];
                    Buffer.BlockCopy(baseIcc, (int)offset, data, 0, (int)size);
                    tags.Add(new KeyValuePair<string, byte[]>(Ascii(baseIcc, entry), data));
                }
            }
            else
            {
                header[8] = 0x04; header[9] = 0x30;
                PutAscii(header, 12, "mntr");
                PutAscii(header, 16, "RGB ");
                PutAscii(header, 20, "XYZ ");
                var now = DateTime.UtcNow;
                PutU16(header, 24, now.Year); PutU16(header, 26, now.Month); PutU16(header, 28, now.Day);
                PutU16(header, 30, now.Hour); PutU16(header, 32, now.Minute); PutU16(header, 34, now.Second);
                PutAscii(header, 36, "acsp");
                PutAscii(header, 40, "MSFT");
                PutS15(header, 68, 0.9642); PutS15(header, 72, 1.0); PutS15(header, 76, 0.8249);
            }
            PutAscii(header, 80, "msov");

            foreach (var tag in replace)
            {
                int index = tags.FindIndex(t => t.Key == tag.Key);
                if (index >= 0) tags[index] = tag; else tags.Add(tag);
            }

            int tableSize = 4 + 12 * tags.Count;
            int total = 128 + tableSize;
            foreach (var tag in tags) total += (tag.Value.Length + 3) & ~3;
            var icc = new byte[total];
            Buffer.BlockCopy(header, 0, icc, 0, 128);
            PutU32(icc, 0, (uint)total);
            PutU32(icc, 128, (uint)tags.Count);
            int pos = 128 + tableSize;
            for (int i = 0; i < tags.Count; i++)
            {
                PutAscii(icc, 132 + 12 * i, tags[i].Key);
                PutU32(icc, 136 + 12 * i, (uint)pos);
                PutU32(icc, 140 + 12 * i, (uint)tags[i].Value.Length);
                Buffer.BlockCopy(tags[i].Value, 0, icc, pos, tags[i].Value.Length);
                pos += (tags[i].Value.Length + 3) & ~3;
            }

            var temp = (byte[])icc.Clone();
            for (int i = 44; i < 48; i++) temp[i] = 0;
            for (int i = 64; i < 68; i++) temp[i] = 0;
            for (int i = 84; i < 100; i++) temp[i] = 0;
            using (var md5 = System.Security.Cryptography.MD5.Create())
                Buffer.BlockCopy(md5.ComputeHash(temp), 0, icc, 84, 16);
            return icc;
        }

        public static bool IsVersion4(byte[] icc) => icc == null || (icc.Length > 8 && icc[8] >= 4);

        private static void PutAscii(byte[] data, int offset, string s)
        {
            for (int i = 0; i < 4; i++) data[offset + i] = (byte)s[i];
        }

        private static void PutU16(byte[] data, int offset, int value)
        {
            data[offset] = (byte)(value >> 8); data[offset + 1] = (byte)value;
        }

        private static void PutU32(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)(value >> 24); data[offset + 1] = (byte)(value >> 16);
            data[offset + 2] = (byte)(value >> 8); data[offset + 3] = (byte)value;
        }

        private static void PutS15(byte[] data, int offset, double value) =>
            PutU32(data, offset, unchecked((uint)(int)Math.Round(value * 65536.0)));

        private static string Ascii(byte[] data, int offset) =>
            offset >= 0 && offset + 4 <= data.Length ? new string(new[] { (char)data[offset], (char)data[offset + 1], (char)data[offset + 2], (char)data[offset + 3] }) : "";

        private static uint U32(byte[] data, int offset) =>
            (uint)(data[offset] << 24 | data[offset + 1] << 16 | data[offset + 2] << 8 | data[offset + 3]);

        private static double S15(byte[] data, int offset) => (int)U32(data, offset) / 65536.0;
    }
}
