using System;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;
using static System.Double;

namespace msovideo_srgb
{
    public class RangeRule : ValidationRule
    {
        public int Min { get; set; }
        public int Max { get; set; }
        // Boxes that update their source on every keystroke get the parsed number written
        // back (.NET 4.5+), so "2." would snap to "2" and "0.30" to "0.3" while typing.
        // Hold such unfinished text back. Turn off for boxes that commit on LostFocus.
        public bool HoldPartialInput { get; set; } = true;

        public override ValidationResult Validate(object valueObj, CultureInfo cultureInfo)
        {
            string text = valueObj?.ToString() ?? "";
            if (HoldPartialInput && (text.EndsWith(".") || (text.Contains(".") && text.EndsWith("0"))))
                return new ValidationResult(false, L.Get("Finish typing the number"));

            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                || double.IsNaN(value) || double.IsInfinity(value))
                return new ValidationResult(false, L.Get("Input must be a finite number"));
            if (value < Min || value > Max)
                return new ValidationResult(false, $"{Min} ≤ value ≤ {Max}");

            return ValidationResult.ValidResult;
        }
    }
}
