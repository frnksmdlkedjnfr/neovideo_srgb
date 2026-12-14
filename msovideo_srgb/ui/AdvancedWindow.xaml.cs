using System.Windows;
using System.Windows.Controls;
using System.Linq;
using System;

namespace msovideo_srgb
{
    public partial class AdvancedWindow
    {
        private AdvancedViewModel _viewModel;

        public AdvancedWindow(MonitorData monitor, HardwareViewModel hardware = null)
        {
            _viewModel = new AdvancedViewModel(monitor, hardware);
            DataContext = _viewModel;
            InitializeComponent();
            Loaded += async (s, e) => await _viewModel.Hardware.RefreshAsync();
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
        private void ResetWhite_Click(object sender, RoutedEventArgs e)
        {
            if ((string)((FrameworkElement)sender).Tag == "Warm") _viewModel.WhiteWarm = 0;
            else _viewModel.WhiteTint = 0;
        }
        // Enter commits the box instead of pressing the default OK button.
        private void CommitOnEnter(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            var box = (TextBox)sender;
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            box.SelectAll();
            e.Handled = true;
        }
        private void BrowseWindowsHdr_Click(object sender, RoutedEventArgs e)
        {
            var profile = BrowseProfiles();
            if (profile != null) _viewModel.WindowsHdrProfile = profile;
        }
        private async void VcpScan_Click(object sender, RoutedEventArgs e)
        {
            VcpGrid.CancelEdit(DataGridEditingUnit.Cell);
            VcpGrid.CancelEdit(DataGridEditingUnit.Row);
            await _viewModel.Hardware.RefreshAsync();
        }
        private async void VcpSet_Click(object sender, RoutedEventArgs e)
        {
            if (VcpGrid.CommitEdit(DataGridEditingUnit.Cell, true) && VcpGrid.CommitEdit(DataGridEditingUnit.Row, true)
                && !HasValidationErrors(VcpGrid) && VcpGrid.SelectedItem is VcpSetting value)
                await _viewModel.Hardware.ApplyAsync(value);
        }
        private void VcpGrid_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
        {
            if (e.Row.Item is VcpSetting row && row.IsGuarded) e.Cancel = true;
        }
        private async void VcpGuard_Changed(object sender, RoutedEventArgs e)
        {
            if (!(sender is CheckBox box) || !(box.DataContext is VcpSetting row) || (box.IsChecked == true) == row.IsGuarded) return;
            bool enabling = box.IsChecked == true;
            bool valid = !enabling || (VcpGrid.CommitEdit(DataGridEditingUnit.Cell, true)
                && VcpGrid.CommitEdit(DataGridEditingUnit.Row, true) && !HasValidationErrors(VcpGrid));
            bool accepted = valid && await _viewModel.Hardware.SetGuardAsync(row, enabling);
            await box.Dispatcher.InvokeAsync(() =>
            {
                box.GetBindingExpression(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty)?.UpdateTarget();
                if (enabling && !accepted && (!valid || !row.IsReady))
                    new MessageWindow { Owner = this, Title = L.Get("Guard"), Message = L.Get(VcpSetting.GuardNotReadyKey) }.ShowDialog();
            });
        }
        private void VcpAdd_Click(object sender, RoutedEventArgs e) => _viewModel.Hardware.Add();
        private async void VcpRemove_Click(object sender, RoutedEventArgs e)
        {
            try { await _viewModel.Hardware.RemoveAsync(VcpGrid.SelectedItem as VcpSetting); }
            catch (Exception error) { MessageBox.Show(error.Message); }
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
