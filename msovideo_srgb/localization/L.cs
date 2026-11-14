using System;
using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace msovideo_srgb
{
    public static class L
    {
        private static ResourceDictionary current;
        public static string Get(string key) => Application.Current?.TryFindResource(key) as string ?? key;
        public static void SetLanguage(string preference)
        {
            string name = preference == "auto" ? CultureInfo.InstalledUICulture.Name : preference;
            string lang = name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
                ? (name.IndexOf("Hant", StringComparison.OrdinalIgnoreCase) >= 0 || name.EndsWith("TW", StringComparison.OrdinalIgnoreCase) || name.EndsWith("HK", StringComparison.OrdinalIgnoreCase) || name.EndsWith("MO", StringComparison.OrdinalIgnoreCase) ? "zh-Hant" : "zh-Hans") : "en";
            var next = new ResourceDictionary { Source = new Uri("/yesvideo_srgb;component/localization/" + lang + ".xaml", UriKind.Relative) };
            if (current != null) Application.Current.Resources.MergedDictionaries.Remove(current);
            Application.Current.Resources.MergedDictionaries.Add(next);
            current = next;
        }
    }
    [MarkupExtensionReturnType(typeof(object))]
    public class LocExtension : MarkupExtension
    {
        public string Key { get; set; }
        public override object ProvideValue(IServiceProvider serviceProvider) => new DynamicResourceExtension(Key).ProvideValue(serviceProvider);
    }
}
