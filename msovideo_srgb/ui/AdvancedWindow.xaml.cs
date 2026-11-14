using System.Windows;
using System.Windows.Controls;
using System.Linq;
using System;

namespace msovideo_srgb
{
    public partial class AdvancedWindow
    {
        private AdvancedViewModel _viewModel;

        public AdvancedWindow(MonitorData monitor)
        {
            _viewModel = new AdvancedViewModel(monitor);
            DataContext = _viewModel;
            InitializeComponent();
            Closed += (s, e) => _viewModel.EndPreview(DialogResult == true);
            Closing += (s, e) => { if (_viewModel.Hardware.IsBusy) e.Cancel = true; };
        }

        private static bool HasValidationErrors(DependencyObject element)
        {
            if (Validation.GetHasError(element)) return true;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(element); i++)
                if (HasValidationErrors(System.Windows.Media.VisualTreeHelper.GetChild(element, i))) return true;
            return false;
        }
        private void BrowseWindowsHdr_Click(object sender, RoutedEventArgs e)
        {
            var profile = BrowseProfiles();
            if (profile != null) _viewModel.WindowsHdrProfile = profile;
        }
        private async void VcpScan_Click(object sender, RoutedEventArgs e) => await _viewModel.Hardware.Run("scan");
        private async void VcpSet_Click(object sender, RoutedEventArgs e)
        {
            if (!HasValidationErrors(VcpGrid) && ((FrameworkElement)sender).DataContext is VcpSetting value)
                await _viewModel.Hardware.Run("write", value);
        }
        private async void VcpGuard_Click(object sender, RoutedEventArgs e)
        {
            if (!HasValidationErrors(VcpGrid)) await _viewModel.Hardware.Run("guard");
        }
        private void VcpUnguard_Click(object sender, RoutedEventArgs e) => _viewModel.Hardware.Unguard();
        private void VcpAdd_Click(object sender, RoutedEventArgs e) => _viewModel.Hardware.Add();
        private void VcpRemove_Click(object sender, RoutedEventArgs e)
        {
            foreach (var value in _viewModel.Hardware.Values.Where(v => v.IsSelected).ToArray()) _viewModel.Hardware.Values.Remove(value);
            _viewModel.Hardware.Save();
        }
        private static string BrowseProfiles()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "ICC Profiles|*.icc;*.icm"
            };

            var result = dlg.ShowDialog();

            return result == true ? dlg.FileName : null;
        }

        private void Dithering_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _viewModel.OnDitheringChanged();
        }

        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            var profilePath = BrowseProfiles();
            if (!string.IsNullOrEmpty(profilePath))
            {
                _viewModel.ProfilePath = profilePath;
            }
        }

        private void Browse_Click_HDR(object sender, RoutedEventArgs e)
        {
            var profilePath = BrowseProfiles();
            if (!string.IsNullOrEmpty(profilePath))
            {
                _viewModel.ProfilePathHDR = profilePath;
            }
        }

        private void OK_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (HasValidationErrors(this)) { MessageBox.Show(L.Get("Invalid input")); return; }
                _viewModel.ApplyChanges();
                _viewModel.Hardware.Save();
                DialogResult = true;
            }
            catch (Exception error) { MessageBox.Show(error.Message); }
        }

        public void OnWarningsChanged()
        {
            _viewModel.OnWarningsChanged();
        }

        public string[] ChangedProperties => _viewModel.ChangedProperties.ToArray();

        private void WarningsPanel_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_viewModel.WaitingWarningsVisibilityChange)
            {
                if (e.WidthChanged && WarningsTextBlock.Width != e.NewSize.Width)
                {
                    WarningsTextBlock.Width = e.NewSize.Width;
                }
                _viewModel.OnWarningsVisibilityChanged();
            }
        }
    }
}
