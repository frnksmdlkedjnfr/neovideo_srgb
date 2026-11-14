using System;

namespace msovideo_srgb
{
    // Fine adjustment around D65 in CIE xy: +warm is yellow, +tint is magenta.
    // The axes are orthogonal; values are coordinates, not measured display output.
    public static class WhitePointAdjustment
    {
        public static bool IsValid(double x, double y) =>
            !double.IsNaN(x) && !double.IsNaN(y) && x > 0 && y > 0 && x + y < 1;
        public static double Warm(double x, double y) => ((x - .3127) + (y - .3290)) / .0005;
        public static double Tint(double x, double y) => ((x - .3127) - (y - .3290)) / .0003;
        public static double X(double warm, double tint) => .3127 + .00025 * warm + .00015 * tint;
        public static double Y(double warm, double tint) => .3290 + .00025 * warm - .00015 * tint;

        public static double? EstimateCct(double x, double y)
        {
            if (!IsValid(x, y) || Math.Abs(y - .1858) < 1e-8) return null;
            double n = (x - .3320) / (y - .1858);
            double k = -449 * n * n * n + 3525 * n * n - 6823.3 * n + 5520.33;
            if (k < 2500 || k > 25000) return null;
            double px = k <= 4000
                ? -.2661239e9 / Math.Pow(k, 3) - .2343580e6 / (k * k) + .8776956e3 / k + .179910
                : -3.0258469e9 / Math.Pow(k, 3) + 2.1070379e6 / (k * k) + .2226347e3 / k + .240390;
            double py = k <= 4000
                ? -.9549476 * px * px * px - 1.37418593 * px * px + 2.09137015 * px - .16748867
                : 3.0817580 * px * px * px - 5.87338670 * px * px + 3.75112997 * px - .37001483;
            double d = -2 * x + 12 * y + 3, pd = -2 * px + 12 * py + 3;
            double du = 4 * x / d - 4 * px / pd, dv = 6 * y / d - 6 * py / pd;
            return du * du + dv * dv <= .0004 ? (double?)k : null;
        }
    }
}
