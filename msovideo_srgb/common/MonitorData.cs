using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;

namespace msovideo_srgb
{
    public class MonitorData : INotifyPropertyChanged
    {
        public static readonly Func<Display, CalibrationApplicator>[] ApplicatorFactories = new Func<Display, CalibrationApplicator>[]
        {
            MHC2CalibrationApplicator.Init,
            NVAPICalibrationApplicator.Init,
            ADLCalibrationApplicator.Init,
        };

        public event PropertyChangedEventHandler PropertyChanged;

        private bool? _clamped;
        private int _applicator;

        private MainViewModel _viewModel;

        public MonitorData(MainViewModel viewModel, int number, Display display)
        {
            _clamped = false;
            _viewModel = viewModel;

            Number = number;
            Display = display;

            Edid = Display.GetEDID();
            WindowsHdrProfile = HardwareStore.HdrProfile(display.DevicePath);

            Applicators = ApplicatorFactories.Select(init => init(Display)).Where(a => a != null).ToArray();

            ICCProfileNameSDR = DisplayColorProfileManager.GetManagedProfileName(Display, false);

            Exceptions = new List<Exception>();
        }

        public int Number { get; }
        public EDID Edid { get; }
        public Display Display { get; }
        public CalibrationApplicator[] Applicators { get; }
        public string ICCProfileNameSDR { get; }
        public List<Exception> Exceptions { get; }

        public string WindowsHdrProfile { get; set; }
        public string HdrStatus { get; private set; }
        public string HardwareStatus { get; private set; }
        public string Status => string.Join("; ", new[] { HdrStatus, HardwareStatus }.Where(s => !string.IsNullOrWhiteSpace(s)));
        public void SetHardwareStatus(string message)
        {
            Application.Current.Dispatcher.Invoke(() => { if (retired) return; HardwareStatus = message; OnPropertyChanged(nameof(Status)); });
        }
        private volatile bool retired;
        public void Retire() { retired = true; ActionScheduler.Clear(Path); }
        private void SetHdrStatus(string message)
        {
            Application.Current.Dispatcher.Invoke(() => { HdrStatus = message; OnPropertyChanged(nameof(HdrStatus)); OnPropertyChanged(nameof(Status)); });
        }
        private void SuspendForHdr()
        {
            ActionScheduler.Clear(Path);
            ActionScheduler.Add(Path, () =>
            {
                if (retired) return;
                var live = DisplayConfigManager.GetDisplays().FirstOrDefault(d => string.Equals(d.DevicePath, Path, StringComparison.OrdinalIgnoreCase));
                if (live == null || !live.HdrActive) return;
                if (!live.IsSourceUnique) { SetHdrStatus(L.Get("Duplicate desktop mode – cannot clamp")); return; }
                var failures = new List<string>();
                foreach (var applicator in Applicators)
                {
                    try { applicator.SuspendSDRForHdr(); if (applicator.SupportHDR) applicator.UnapplyHDR(); }
                    catch (Exception e) { failures.Add(applicator.Name + ": " + e.Message); System.Diagnostics.Trace.WriteLine(e); }
                }
                try
                {
                    var expected = WindowsHdrProfile;
                    string match = null;
                    if (HdrMatchSdr)
                    {
                        expected = BuildHdrSdrMatchProfile(live, out match);
                    }
                    if (!string.IsNullOrWhiteSpace(expected))
                    {
                        if (!HdrProfilePolicy.SameContents(expected, HdrProfilePolicy.InstalledPath(expected)))
                        {
                            if (match != null) DisplayColorProfileManager.UninstallProfile(System.IO.Path.GetFileName(expected), true);
                            DisplayColorProfileManager.InstallProfile(expected);
                        }
                        DisplayColorProfileManager.SetDisplayUserScope(Display, DisplayColorProfileManager.WcsProfileManagementScope.CurrentUser);
                        // Always force a reload. Windows keeps the MHC2 LUT that is in the
                        // pipeline until the HDR default association actually changes, so an
                        // unchanged default left by an earlier session (or profile changes made
                        // during the mode switch) can leave HDR showing a stale calibration until
                        // something else, such as opening Settings > Display, reloads it.
                        DisplayColorProfileManager.ApplyProfile(Display, System.IO.Path.GetFileName(expected), true, true);
                    }
                    string active = DisplayColorProfileManager.GetProfile(Display, true);
                    string file = System.IO.Path.IsPathRooted(active ?? "") ? active : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "drivers", "color", active ?? "");
                    bool exists = !string.IsNullOrWhiteSpace(active) && System.IO.File.Exists(file);
                    string status = !exists ? L.Get("No Windows HDR profile found") :
                        string.IsNullOrWhiteSpace(expected) ? L.Get("Active HDR profile; select the expected profile to verify") + ": " + active :
                        HdrProfilePolicy.Matches(expected, active) && HdrProfilePolicy.SameContents(expected, file) ? L.Get("Windows HDR profile verified") + ": " + active : L.Get("Windows HDR profile mismatch") + ": " + active;
                    if (match != null) status = L.Get("HDR matched to SDR") + ": " + match + "\n" + status;
                    if (failures.Count > 0) status += "\n" + L.Get("Clamp suspension needs attention") + ": " + string.Join("; ", failures);
                    SetHdrStatus(status);
                }
                catch (Exception e) { SetHdrStatus(L.Get("HDR profile verification failed") + ": " + e.Message); }
            });
        }
        private double _appliedSdrWhite = -1;
        private double _pendingSdrWhite = -1;

        // Called periodically while HDR is on: Windows sends no event when the "SDR content
        // brightness" slider moves, so the matched profile is rebuilt once the value has
        // stayed the same for two polls.
        public void CheckSdrWhiteLevel(IEnumerable<Display> liveDisplays)
        {
            if (retired || !HdrActive || !HdrMatchSdr) return;
            var live = liveDisplays.FirstOrDefault(d => string.Equals(d.DevicePath, Path, StringComparison.OrdinalIgnoreCase));
            if (live == null || !live.HdrActive || live.SdrWhiteLevel <= 0) return;
            double white = live.SdrWhiteLevel;
            if (Math.Abs(white - _appliedSdrWhite) < 0.5) { _pendingSdrWhite = -1; return; }
            if (Math.Abs(white - _pendingSdrWhite) < 0.5) { _pendingSdrWhite = -1; SuspendForHdr(); }
            else _pendingSdrWhite = white;
        }

        public string HdrSdrMatchProfileName
        {
            get
            {
                string name = Display.HaveFriendlyDeviceName ? Display.FriendlyDeviceName : Display.DeviceID;
                name = new string((name ?? "").Where(c => !System.IO.Path.GetInvalidFileNameChars().Contains(c)).ToArray());
                uint hash = 2166136261;
                foreach (char c in (Path ?? "").ToUpperInvariant()) hash = (hash ^ c) * 16777619;
                return $"yesvideo_srgb HDR SDR match {name} {hash:x8}.icm";
            }
        }

        private string BuildHdrSdrMatchProfile(Display live, out string summary)
        {
            double sdrWhite = live.SdrWhiteLevel;
            _appliedSdrWhite = sdrWhite;
            _pendingSdrWhite = -1;
            if (sdrWhite <= 0) throw new InvalidOperationException(L.Get("Windows SDR content brightness unavailable"));

            byte[] baseIcc = null;
            HdrSdrMatch.Mhc2 baseMhc2 = null;
            if (!string.IsNullOrWhiteSpace(WindowsHdrProfile))
            {
                baseIcc = System.IO.File.ReadAllBytes(WindowsHdrProfile);
                if (!HdrSdrMatch.ReadTags(baseIcc).TryGetValue("MHC2", out var baseTag))
                    throw new ICCProfileException(L.Get("The Windows HDR profile has no MHC2 tag") + ": " + System.IO.Path.GetFileName(WindowsHdrProfile));
                baseMhc2 = HdrSdrMatch.ReadMhc2(baseTag);
            }

            var target = SdrTargetCurve(out string curve, out double[] white);
            double[] gains = white != null ? HdrSdrMatch.WhiteGains(white[0], white[1]) : null;
            int resolution = (int)Math.Min(4096, Math.Max(CurveResolution, baseMhc2?.Luts?[0].Length ?? 0));
            var luts = HdrSdrMatch.ComposeLuts(baseMhc2?.Luts, resolution, sdrWhite, target, 0, gains);

            double minLuminance, peakLuminance;
            double[,] matrix;
            if (baseMhc2 != null)
            {
                minLuminance = baseMhc2.MinLuminance;
                peakLuminance = baseMhc2.PeakLuminance;
                matrix = baseMhc2.Matrix;
            }
            else
            {
                var caps = DisplayColorCapabilities.GetColorCapabilities(Display);
                minLuminance = caps?.MinLuminance ?? 0;
                peakLuminance = caps?.PeakLuminance > 0 ? caps.Value.PeakLuminance : 1000;
                matrix = new double[,] { { 1, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 } };
            }

            var mhc2 = new HdrSdrMatch.Mhc2 { MinLuminance = minLuminance, PeakLuminance = peakLuminance, Matrix = matrix, Luts = luts };
            string baseName = baseIcc != null ? System.IO.Path.GetFileName(WindowsHdrProfile) : L.Get("no Windows HDR calibration");
            string description = $"SDR match for {System.IO.Path.GetFileNameWithoutExtension(baseName)} ({curve}, {sdrWhite:0} nits)";

            var tags = baseIcc == null ? HdrSdrMatch.NeutralHdrTags(minLuminance, peakLuminance) : new List<KeyValuePair<string, byte[]>>();
            tags.Add(new KeyValuePair<string, byte[]>("desc", HdrSdrMatch.DescriptionTag(description, HdrSdrMatch.IsVersion4(baseIcc))));
            tags.Add(new KeyValuePair<string, byte[]>("MHC2", HdrSdrMatch.WriteMhc2(mhc2)));

            string path = System.IO.Path.Combine(ICCProfileGenerator.ProfilesPath, HdrSdrMatchProfileName);
            System.IO.File.WriteAllBytes(path, HdrSdrMatch.AssembleProfile(baseIcc, tags));

            string whiteText = gains == null ? "" : $", {L.Get("white")} {white[0]:0.0000}, {white[1]:0.0000}";
            summary = $"{curve}, {L.Get("SDR content brightness")} {sdrWhite:0} nits{whiteText}; {L.Get("base")}: {baseName}";
            return path;
        }

        // The tone curve and white the SDR clamp targets, as SDR signal (0..1) -> relative
        // luminance (0..1, black subtracted). white is null when no shift from D65 is wanted.
        private Func<double, double> SdrTargetCurve(out string label, out double[] white)
        {
            white = null;
            if (UseIcc && !string.IsNullOrWhiteSpace(ProfilePath) && !HdrProfilePolicy.IsHdrCalibrationProfile(ProfilePath))
            {
                var profile = ICCMatrixProfile.FromFile(ProfilePath);

                Colorimetry.Point targetWhite = TargetWhitePoint;
                Matrix rgbGains = Matrix.One3x1();
                if (!targetWhite.Equals(Colorimetry.NativeWhite))
                {
                    rgbGains = Colorimetry.RGBGainsForWhite(profile.matrixXYZ, targetWhite);
                    white = new[] { targetWhite.X, targetWhite.Y };
                }
                else if (profile.whitePoint != null)
                {
                    double sum = profile.whitePoint[0] + profile.whitePoint[1] + profile.whitePoint[2];
                    if (sum > 0) white = new[] { profile.whitePoint[0] / sum, profile.whitePoint[1] / sum };
                }

                if (CalibrateGamma)
                {
                    double luminance = profile.Luminance(rgbGains);
                    if (LimitLuminance) luminance = Math.Min(luminance, MaxLuminance);
                    var gamma = SdrGamma(profile.tagBlack * profile.luminance / luminance);
                    label = SdrGammaLabel();
                    return v => gamma.SampleAt(v);
                }

                double[] weights = { profile.matrixXYZ[1, 0], profile.matrixXYZ[1, 1], profile.matrixXYZ[1, 2] };
                double weightSum = weights.Sum();
                bool useVcgt = !UseVcgt;
                label = L.Get("measured SDR response");
                return v =>
                {
                    double y = 0;
                    for (int i = 0; i < 3; i++)
                    {
                        double black = profile.TrcSample(i, 0, useVcgt);
                        double top = profile.TrcSample(i, 1, useVcgt);
                        y += weights[i] * (top > black ? (profile.TrcSample(i, v, useVcgt) - black) / (top - black) : v);
                    }
                    return weightSum > 0 ? y / weightSum : v;
                };
            }

            if (!TargetWhitePoint.Equals(Colorimetry.NativeWhite)) white = new[] { TargetWhitePoint.X, TargetWhitePoint.Y };
            double edidGamma = Edid != null && Edid.Gamma > 0 ? Edid.Gamma : 2.2;
            var edidCurve = new GammaToneCurve(edidGamma);
            label = $"EDID gamma {edidGamma:0.0#}";
            return v => edidCurve.SampleAt(v);
        }

        private ToneCurve SdrGamma(double tagBlack)
        {
            switch (SelectedGamma)
            {
                case 0:
                    return new SrgbEOTF();
                case 1:
                    return new GammaToneCurve(2.4, tagBlack, 0);
                case 2:
                    return new GammaToneCurve(CustomGamma, tagBlack, CustomPercentage / 100);
                case 3:
                    return new GammaToneCurve(CustomGamma, tagBlack, CustomPercentage / 100, true);
                case 4:
                    return new LstarEOTF();
                default:
                    throw new NotSupportedException("Unsupported gamma type " + SelectedGamma);
            }
        }

        private string SdrGammaLabel()
        {
            switch (SelectedGamma)
            {
                case 0: return "sRGB";
                case 1: return "BT.1886";
                case 2: return $"{L.Get("Absolute")} {CustomGamma:0.0#} ({CustomPercentage:0}%)";
                case 3: return $"{L.Get("Relative")} {CustomGamma:0.0#} ({CustomPercentage:0}%)";
                case 4: return "L*";
                default: return "?";
            }
        }

        private void UpdateClamp(bool doClamp)
        {
            if (retired) return;
            if (HdrActive) { SuspendForHdr(); return; }
            ActionScheduler.Clear(Path);
            ActionScheduler.SetPriority(Path, -Number);

            if (DitheringApplicator >= 0 && DitheringApplicator < Applicators.Length && Applicators[DitheringApplicator].RequiresDitheringRestore)
            {
                Dithering dithering = new Dithering(DitheringState, DitheringBits, DitheringMode);
                ActionScheduler.Add(Path, () => Applicators[DitheringApplicator].Dithering = dithering, HandleNonCriticalException);
            }

            foreach (var applicator in Applicators)
            {
                if (applicator == ActiveApplicator) continue;

                ActionScheduler.Add(Path, applicator.Prepare, HandleNonCriticalException);
                ActionScheduler.Add(Path, applicator.UnapplySDR, HandleNonCriticalException);
                if (applicator.SupportHDR)
                {
                    ActionScheduler.Add(Path, applicator.UnapplyHDR, HandleNonCriticalException);
                }
            }

            if (ActiveApplicator == null) return;

            ActionScheduler.Add(Path, ActiveApplicator.Prepare, HandleClampException);

            if (!doClamp || !CanClampSDR || !(UseEdid || UseIcc))
            {
                ActionScheduler.Add(Path, ActiveApplicator.UnapplySDR, HandleClampException);
            }
            if (ActiveApplicator.SupportHDR && (!doClamp || !CanClampHDR || !(UseIccHDR || OverrideMetadataHDR)))
            {
                ActionScheduler.Add(Path, ActiveApplicator.UnapplyHDR, HandleClampException);
            }
            if (!ActiveApplicator.HandleProfile)
            {
                ActionScheduler.Add(Path, () => DisplayColorProfileManager.UnapplyProfile(Display, ICCProfileNameSDR, hdr: false, force: false), HandleNonCriticalException);
            }

            if (!doClamp || !CanClamp) return;

            if (CanClampSDR)
            {
                Calibration calibration = null;
                ReportSettings reportSettings = new ReportSettings();

                if (Edid != null)
                {
                    reportSettings.ManufacturerId = Edid.ManufacturerId;
                    reportSettings.ProductCodeId = Edid.ProductCodeId;
                }

                reportSettings.IncludeMHC2 = ActiveApplicator.ProfileIncludeMHC2;
                reportSettings.CurvesResolution = ActiveApplicator.SupportCurveResolution ? CurveResolution : 256;
                reportSettings.ReportWhiteD65 = ReportWhiteD65 || AcmActive;
                reportSettings.ReportColorSpaceSRGB = ReportColorSpaceSRGB && !AcmActive;
                reportSettings.ReportGammaSRGB = ReportGammaSRGB && !AcmActive;

                if (ExcludeHdrMetadata)
                {
                    if (AcmActive)
                    {
                        var colorCapabilities = DisplayColorCapabilities.GetColorCapabilities(Display);
                        if (colorCapabilities != null)
                        {
                            reportSettings.PeakLuminanceOverride = colorCapabilities?.PeakLuminance;
                            reportSettings.MaxFullFrameLuminanceOverride = colorCapabilities?.MaxFullFrameLuminance;
                            reportSettings.MinLuminanceOverride = colorCapabilities?.MinLuminance;
                        }
                    }
                    else
                    {
                        reportSettings.PeakLuminanceOverride = -1;
                        reportSettings.MinLuminanceOverride = -1;
                    }
                }

                if (UseEdid)
                {
                    calibration = new Calibration(Edid, TargetColorSpace, TargetWhitePoint);
                }
                else if (UseIcc)
                {
                    if (HdrProfilePolicy.IsHdrCalibrationProfile(ProfilePath))
                    {
                        throw new ICCProfileException(L.Get("The SDR ICC profile is a Windows HDR profile") + ": " + System.IO.Path.GetFileName(ProfilePath));
                    }

                    var profile = ICCMatrixProfile.FromFile(ProfilePath);

                    Matrix rgbGains = Matrix.One3x1();
                    if (!TargetWhitePoint.Equals(Colorimetry.NativeWhite))
                    {
                        rgbGains = Colorimetry.RGBGainsForWhite(profile.matrixXYZ, TargetWhitePoint);
                    }

                    double luminance = profile.Luminance(rgbGains);
                    if (LimitLuminance)
                    {
                        luminance = Math.Min(luminance, MaxLuminance);
                    }

                    ToneCurve gamma = null;
                    if (CalibrateGamma)
                    {
                        var tagBlack = profile.tagBlack;

                        tagBlack *= profile.luminance / luminance;

                        gamma = SdrGamma(tagBlack);
                    }

                    if (ActiveApplicator.SupportMatrixOptimization && OptimizeMatrix)
                    {
                        reportSettings.OptimizeMatrix = true;
                        reportSettings.OptimizeMatrixAcmMode = AcmActive;
                    }

                    calibration = new Calibration(profile, TargetColorSpace, TargetWhitePoint, luminance, UseVcgt, gamma);
                }

                if (calibration != null)
                {
                    bool usedFallback = false;
                    ActionScheduler.Add(Path, () => usedFallback = ApplySdrIfCurrent(calibration, reportSettings), HandleClampException);

                    if (!ActiveApplicator.HandleProfile && (!ActiveApplicator.ProfileOptional || CreateProfile))
                    {
                        ActionScheduler.Add(Path, () =>
                        {
                            if (retired || usedFallback) return;
                            ColorProfileFactory.CreateProfile(ICCProfileNameSDR, calibration, reportSettings);
                            DisplayColorProfileManager.ApplyProfile(Display, ICCProfileNameSDR, hdr: false, force: false);
                        }, HandleNonCriticalException);
                    }
                }
            }

        }

        private bool ApplySdrIfCurrent(Calibration calibration, ReportSettings reportSettings)
        {
            if (retired) return false;
            var current = DisplayConfigManager.GetDisplays().FirstOrDefault(d => d.DevicePath == Path);
            if (current == null || current.HdrActive)
            {
                ActionScheduler.Clear(Path);
                _viewModel.OnDisplaySettingsChanged(null, EventArgs.Empty);
                return false;
            }
            var fallback = Applicators.OfType<MHC2CalibrationApplicator>().FirstOrDefault(a => a.CanClamp);
            if (!(ActiveApplicator is NVAPICalibrationApplicator) || fallback == null)
            {
                ActiveApplicator.ApplySDR(calibration, reportSettings);
                return false;
            }
            return NvapiFallback.Apply(
                () => ActiveApplicator.ApplySDR(calibration, reportSettings),
                ActiveApplicator.UnapplySDR,
                () =>
                {
                    fallback.Prepare();
                    reportSettings.IncludeMHC2 = true;
                    fallback.ApplySDR(calibration, reportSettings);
                    SetHdrStatus(L.Get("NVAPI -104: using MHC2 fallback"));
                });
        }
        public void ReapplyClamp()
        {
            try
            {
                Exceptions.Clear();
                _viewModel.OnExceptionsClear();
                var clamped = ClampModePolicy.ApplySdr(HdrActive, Clamp, CanClamp);
                UpdateClamp(clamped);
                _clamped = clamped;
                OnPropertyChanged(nameof(CanClamp));
                OnPropertyChanged(nameof(Clamped));
            }
            catch (Exception e)
            {
                HandleClampException(e);
            }
        }

        private void HandleClampException(Exception e)
        {
            if (retired) return;
            try
            {
                var current = DisplayConfigManager.GetDisplays().FirstOrDefault(d => d.DevicePath == Path);
                if (current == null || current.HdrActive != HdrActive)
                {
                    ActionScheduler.Clear(Path);
                    _viewModel.OnDisplaySettingsChanged(null, EventArgs.Empty);
                    return;
                }
            }
            catch (Exception queryError) { System.Diagnostics.Trace.WriteLine(queryError); }
            Exceptions.Add(e);

            Application.Current.Dispatcher.Invoke(() =>
            {
                ActionScheduler.Clear(Path);
            });

            _viewModel.OnException();

            try
            {
                _clamped = false;
                if (Clamp || ActiveApplicator?.IsCalibrationActiveSDR == true || ActiveApplicator?.IsCalibrationActiveHDR == true)
                {
                    _clamped = null;
                }
            }
            catch
            {
                _clamped = null;
            }

            Application.Current.Dispatcher.Invoke(() =>
            {
                OnPropertyChanged(nameof(Clamped));
            });
        }

        private void HandleNonCriticalException(Exception e)
        {
            if (retired) return;
            Exceptions.Add(e);
            _viewModel.OnNonCriticalException();
        }

        public bool? Clamped
        {
            set
            {
                try
                {
                    Exceptions.Clear();
                    _viewModel.OnExceptionsClear();
                    Clamp = value == true;
                    UpdateClamp(value == true);
                    _clamped = ClampModePolicy.ApplySdr(HdrActive, Clamp, CanClamp);
                    OnPropertyChanged(nameof(Clamped));
                }
                catch (Exception e)
                {
                    HandleClampException(e);
                    return;
                }
                finally
                {
                    _viewModel.OnClampChanged(this);
                }
            }
            get => _clamped;
        }

        public CalibrationApplicator ActiveApplicator => Applicator >= 0 && Applicator < Applicators.Length ? Applicators[Applicator] : null;

        public bool CanClamp => !HdrActive && ActiveApplicator != null && ActiveApplicator.CanClamp && CanClampSDR;

        public bool CanClampSDR => ActiveApplicator != null && !HdrActive && ActiveApplicator.CanClampSDR && (UseEdid || (UseIcc && ProfilePath != ""));

        public bool CanClampHDR => false; // HDR calibration belongs to Windows.

        public string Name => Display.HaveFriendlyDeviceName ? Display.FriendlyDeviceName : Display.DeviceID;
        public string Path => Display.DevicePath;

        public bool HdrActive => Display.HdrActive;
        public bool AcmActive => Display.AcmActive;

        public string Mode => HdrActive && AcmActive ? "HDR/ACM" : HdrActive ? "HDR" : AcmActive ? "ACM" : "SDR";

        public bool UseEdid
        {
            set => UseIcc = !value;
            get => !UseIcc;
        }

        [Persistent("applicator", 0)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Applicator))]
        public int Applicator
        {
            get => _applicator;
            set
            {
                _applicator = value;
                OnPropertyChanged(nameof(ActiveApplicator));
            }
        }

        [Persistent("clamp", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Clamp))]
        public bool Clamp { get; set; }

        [Persistent("target", 0)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Target))]
        public int Target { set; get; }

        [Persistent("resolution", 2)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Resolution))]
        public int Resolution { set; get; }

        [Persistent("use_icc", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.UseIcc))]
        public bool UseIcc { set; get; }

        [Persistent("icc_path", "")]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.ProfilePath))]
        public string ProfilePath { set; get; }

        [Persistent("limit_luminance", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.LimitLuminance))]
        public bool LimitLuminance { set; get; }

        [Persistent("max_luminance", 80)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.LimitLuminance))]
        public int MaxLuminance { set; get; }

        [Persistent("calibrate_gamma", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Gamma))]
        public bool CalibrateGamma { set; get; }

        [Persistent("selected_gamma", 0)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Gamma))]
        public int SelectedGamma { set; get; }

        [Persistent("custom_gamma", 2.2)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Gamma))]
        public double CustomGamma { set; get; }

        [Persistent("custom_percentage", 100)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Gamma))]
        public double CustomPercentage { set; get; }

        [Persistent("use_vcgt", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Gamma))]
        public bool UseVcgt { set; get; }

        [Persistent("optimize_matrix", true)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.OptimizeMatrix))]
        public bool OptimizeMatrix { set; get; }

        [Persistent("target_white", 0)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.TargetWhite))]
        public int TargetWhite { set; get; }

        [Persistent("custom_white_x", 0.3127)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.TargetWhite))]
        public double CustomWhiteX { set; get; }

        [Persistent("custom_white_y", 0.3290)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.TargetWhite))]
        public double CustomWhiteY { set; get; }

        [Persistent("create_profile", true)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Report))]
        public bool CreateProfile { set; get; }

        [Persistent("report_white_d65", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Report))]
        public bool ReportWhiteD65 { set; get; }

        [Persistent("report_color_space_srgb", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Report))]
        public bool ReportColorSpaceSRGB { set; get; }

        [Persistent("report_gamma_srgb", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Report))]
        public bool ReportGammaSRGB { set; get; }

        [Persistent("exclude_hdr_metadata", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Report))]
        public bool ExcludeHdrMetadata { set; get; }

        [Persistent("hdr_match_sdr", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.HdrMatchSdr))]
        public bool HdrMatchSdr { set; get; }

        [Persistent("use_icc_hdr", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.UseIccHDR))]
        public bool UseIccHDR { set; get; }

        [Persistent("icc_path_hdr", "")]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.ProfilePathHDR))]
        public string ProfilePathHDR { set; get; }

        [Persistent("calibrate_gamma_hdr", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.GammaHDR))]
        public bool CalibrateGammaHDR { set; get; }

        [Persistent("target_peak", 10000)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.GammaHDR))]
        public int TargetPeak { set; get; }

        [Persistent("bpc_threshold", 80)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.GammaHDR))]
        public double BPCThreshold { set; get; }

        [Persistent("target_white_hdr", 0)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.TargetWhiteHDR))]
        public int TargetWhiteHDR { set; get; }

        [Persistent("custom_white_hdr_x", 0.3127)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.TargetWhiteHDR))]
        public double CustomWhiteHdrX { set; get; }

        [Persistent("custom_white_hdr_y", 0.3290)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.TargetWhiteHDR))]
        public double CustomWhiteHdrY { set; get; }

        [Persistent("override_metadata_hdr", false)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.OverrideMetadataHDR))]
        public bool OverrideMetadataHDR { set; get; }

        [Persistent("peak_luminance_hdr", 10000)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.OverrideMetadataHDR))]
        public int PeakLuminanceHDR { set; get; }

        [Persistent("max_full_frame_luminance_hdr", 10000)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.OverrideMetadataHDR))]
        public int MaxFullFrameLuminanceHDR { set; get; }

        [Persistent("min_luminance_hdr", 0)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.OverrideMetadataHDR))]
        public double MinLuminanceHDR { set; get; }

        [Persistent("dithering_applicaton", -1)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Dithering))]
        public int DitheringApplicator { set; get; }

        [Persistent("dithering_state", -1)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Dithering))]
        public int DitheringState { set; get; }

        [Persistent("dithering_bits", -1)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Dithering))]
        public int DitheringBits { set; get; }

        [Persistent("dithering_mode", -1)]
        [BindToProperty(typeof(SettingsSourceMap), nameof(SettingsSourceMap.Dithering))]
        public int DitheringMode { set; get; }

        private Colorimetry.ColorSpace TargetColorSpace => !AcmActive ? Colorimetry.ColorSpaces[Target] : Colorimetry.Native;

        private uint[] Resolutions = new uint[] { 256, 1024, 4096 };
        private uint CurveResolution => Resolutions[Resolution];

        private Colorimetry.Point[] TargerWhites = new Colorimetry.Point[] { Colorimetry.NativeWhite, Colorimetry.D50_xy, Colorimetry.D65, Colorimetry.D93 };
        private Colorimetry.Point TargetWhitePoint => TargetWhite < TargerWhites.Length ? TargerWhites[TargetWhite] : new Colorimetry.Point { X = CustomWhiteX, Y = CustomWhiteY };
        private Colorimetry.Point TargetWhitePointHDR => TargetWhiteHDR < TargerWhites.Length ? TargerWhites[TargetWhiteHDR] : new Colorimetry.Point { X = CustomWhiteHdrX, Y = CustomWhiteHdrY };

        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
