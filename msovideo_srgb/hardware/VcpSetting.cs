using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace msovideo_srgb
{
    public class VcpSetting : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        private string _name, _code;
        private uint _value, _maximum;
        private bool _guarded, _supported, _hasReading;
        private string _status;
        public string Name { get => _name; set { _name = value; Changed(); } }
        public string Code
        {
            get => _code;
            set
            {
                ParseCode(value);
                if (string.Equals(_code, value, StringComparison.OrdinalIgnoreCase)) return;
                _code = value; IsGuarded = false; IsSupported = false; HasReading = false; Changed();
            }
        }
        public byte CodeByte => ParseCode(Code);
        public uint Value { get => _value; set { if (value > 65535) throw new ArgumentOutOfRangeException(nameof(Value)); _value = value; Changed(); Changed(nameof(EditableValue)); } }
        public string EditableValue
        {
            get => HasReading ? Value.ToString(CultureInfo.InvariantCulture) : "";
            set
            {
                if (!HasReading) throw new InvalidOperationException(L.Get("Read monitor values first"));
                if (!uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out uint parsed) || parsed > 65535)
                    throw new ArgumentException("VCP value must be 0–65535.");
                Value = parsed;
            }
        }
        public bool HasReading { get => _hasReading; set { _hasReading = value; Changed(); Changed(nameof(EditableValue)); Changed(nameof(CanToggleGuard)); } }
        public uint Maximum { get => _maximum; set { _maximum = value; Changed(); } }
        public bool IsGuarded { get => _guarded; set { _guarded = value; Changed(); Changed(nameof(CanToggleGuard)); } }
        public bool CanToggleGuard => HasReading || IsGuarded;
        public uint GuardValue { get; set; }
        public bool IsSupported { get => _supported; set { _supported = value; Changed(); } }
        public string Status { get => _status; set { _status = value; Changed(); } }
        public static byte ParseCode(string code)
        {
            string hex = (code ?? "").Trim();
            if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) hex = hex.Substring(2);
            if (!byte.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte result))
                throw new ArgumentException("VCP code must be 00–FF (hex).");
            return result;
        }
        public VcpSetting Copy() => new VcpSetting { Name = Name, Code = Code, Value = Value, Maximum = Maximum,
            HasReading = HasReading, IsSupported = IsSupported, GuardValue = GuardValue, IsGuarded = IsGuarded, Status = Status };
        private void Changed([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
