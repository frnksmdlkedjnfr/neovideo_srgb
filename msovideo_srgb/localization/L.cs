using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace msovideo_srgb
{
    public static class L
    {
        private static ResourceDictionary current;
        public static LanguageSource Source { get; } = new LanguageSource();
        public static string Get(string key) => Application.Current?.TryFindResource(key) as string ?? key;
        public static void SetLanguage(string preference)
        {
            string name = string.IsNullOrEmpty(preference) || preference == "auto" ? CultureInfo.InstalledUICulture.Name : preference;
            string lang = name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
                ? (name.IndexOf("Hant", StringComparison.OrdinalIgnoreCase) >= 0 || name.EndsWith("TW", StringComparison.OrdinalIgnoreCase) || name.EndsWith("HK", StringComparison.OrdinalIgnoreCase) || name.EndsWith("MO", StringComparison.OrdinalIgnoreCase) ? "zh-Hant" : "zh-Hans") : "en";
            var next = new ResourceDictionary { Source = new Uri("/yesvideo_srgb;component/localization/" + lang + ".xaml", UriKind.Relative) };
            if (current != null) Application.Current.Resources.MergedDictionaries.Remove(current);
            Application.Current.Resources.MergedDictionaries.Add(next);
            current = next;
            Source.Refresh();
        }
    }
    public sealed class LanguageSource : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public int Revision { get; private set; }
        internal void Refresh() { Revision++; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Revision))); }
    }
    public sealed class TranslationConverter : IValueConverter
    {
        public string Key { get; set; }
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => L.Get(Key);
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
    [MarkupExtensionReturnType(typeof(object))]
    public class LocExtension : MarkupExtension
    {
        public string Key { get; set; }
        public override object ProvideValue(IServiceProvider serviceProvider) => new Binding(nameof(LanguageSource.Revision))
        {
            Source = L.Source,
            Mode = BindingMode.OneWay,
            Converter = new TranslationConverter { Key = Key }
        }.ProvideValue(serviceProvider);
    }
}
