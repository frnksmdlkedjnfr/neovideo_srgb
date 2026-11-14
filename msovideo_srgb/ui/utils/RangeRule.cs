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

        public override ValidationResult Validate(object valueObj, CultureInfo cultureInfo)
        {
            if (valueObj == null) return null;

            if (!double.TryParse(valueObj.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                || double.IsNaN(value) || double.IsInfinity(value))
                return new ValidationResult(false, L.Get("Input must be a finite number"));
            if (value < Min || value > Max)
                return new ValidationResult(false, $"{Min} ≤ value ≤ {Max}");

            return ValidationResult.ValidResult;
        }
    }
}
