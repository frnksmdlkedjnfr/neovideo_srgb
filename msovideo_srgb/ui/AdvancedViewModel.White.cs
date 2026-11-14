using System;
using System.Windows.Threading;

namespace msovideo_srgb
{
    public partial class AdvancedViewModel
    {
        public HardwareViewModel Hardware { get; }
        private string windowsHdrProfile;
        public string WindowsHdrProfile { get => windowsHdrProfile; set { windowsHdrProfile = value; OnPropertyChanged(); } }
        public string HdrStatus => _monitor.HdrStatus;
        private DispatcherTimer preview;
        private bool previewApplied;
        public double WhiteWarm { get => WhitePointAdjustment.Warm(CustomWhiteX, CustomWhiteY); set => SetWhite(value, WhiteTint, false); }
        public double WhiteTint { get => WhitePointAdjustment.Tint(CustomWhiteX, CustomWhiteY); set => SetWhite(WhiteWarm, value, false); }
        public double HdrWhiteWarm { get => WhitePointAdjustment.Warm(CustomWhiteHdrX, CustomWhiteHdrY); set => SetWhite(value, HdrWhiteTint, true); }
        public double HdrWhiteTint { get => WhitePointAdjustment.Tint(CustomWhiteHdrX, CustomWhiteHdrY); set => SetWhite(HdrWhiteWarm, value, true); }
        public double WarmMin => Math.Min(-100, WhiteWarm);
        public double WarmMax => Math.Max(100, WhiteWarm);
        public double TintMin => Math.Min(-100, WhiteTint);
        public double TintMax => Math.Max(100, WhiteTint);
        public double HdrWarmMin => Math.Min(-100, HdrWhiteWarm);
        public double HdrWarmMax => Math.Max(100, HdrWhiteWarm);
        public double HdrTintMin => Math.Min(-100, HdrWhiteTint);
        public double HdrTintMax => Math.Max(100, HdrWhiteTint);
        public string WhiteCct => Cct(CustomWhiteX, CustomWhiteY);
        public string HdrWhiteCct => Cct(CustomWhiteHdrX, CustomWhiteHdrY);
        private static string Cct(double x, double y)
        {
            var cct = WhitePointAdjustment.EstimateCct(x, y);
            return L.Get("Estimated CCT") + ": " + (cct.HasValue ? $"≈ {cct.Value:0} K" : L.Get("Outside estimation range"));
        }
        private void SetWhite(double warm, double tint, bool hdr)
        {
            double x = WhitePointAdjustment.X(warm, tint), y = WhitePointAdjustment.Y(warm, tint);
            if (!WhitePointAdjustment.IsValid(x, y)) return;
            if (hdr) { _customWhiteHdrX = x; _customWhiteHdrY = y; }
            else { _customWhiteX = x; _customWhiteY = y; }
            foreach (var property in new[] { nameof(CustomWhiteX), nameof(CustomWhiteY), nameof(CustomWhiteHdrX), nameof(CustomWhiteHdrY) }) OnPropertyChanged(property);
            NotifyWhiteAdjustments();
        }
        private void NotifyWhiteAdjustments()
        {
            foreach (var property in new[] { "WhiteWarm", "WhiteTint", "HdrWhiteWarm", "HdrWhiteTint", "WhiteCct", "HdrWhiteCct",
                "WarmMin", "WarmMax", "TintMin", "TintMax", "HdrWarmMin", "HdrWarmMax", "HdrTintMin", "HdrTintMax" }) OnPropertyChanged(property);
            // Preview only SDR clamp; all HDR changes remain in the Windows HDR profile.
            if (_monitor.HdrActive || !_monitor.Clamp || TargetWhite != 4 || !WhitePointAdjustment.IsValid(CustomWhiteX, CustomWhiteY)) return;
            if (preview == null)
            {
                preview = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                preview.Tick += (s, e) =>
                {
                    preview.Stop();
                    var x = _monitor.CustomWhiteX; var y = _monitor.CustomWhiteY; var white = _monitor.TargetWhite;
                    try
                    {
                        _monitor.CustomWhiteX = CustomWhiteX; _monitor.CustomWhiteY = CustomWhiteY; _monitor.TargetWhite = 4;
                        _monitor.ReapplyClamp(); previewApplied = true;
                    }
                    finally { _monitor.CustomWhiteX = x; _monitor.CustomWhiteY = y; _monitor.TargetWhite = white; }
                };
            }
            preview.Stop(); preview.Start();
        }
        private void MonitorPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MonitorData.HdrStatus)) OnPropertyChanged(nameof(HdrStatus));
        }
        public void EndPreview(bool accepted)
        {
            _monitor.PropertyChanged -= MonitorPropertyChanged;
            preview?.Stop();
            if (previewApplied && !accepted) _monitor.ReapplyClamp();
        }
    }
}
