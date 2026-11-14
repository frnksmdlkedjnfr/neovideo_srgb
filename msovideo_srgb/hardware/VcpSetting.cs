using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace msovideo_srgb
{
    public class VcpSetting : INotifyPropertyChanged
    {
        public const string GuardNotReadyKey = "This control is not ready. Try Auto-detect / Read several times, or enter a valid value manually before enabling Guard.";
        public event PropertyChangedEventHandler PropertyChanged;
        private string _name, _code, _status;
        private uint _value, _maximum;
        private bool _guarded, _supported, _hasReading;
        public string Name
        {
            get => _name;
            set { if (_name == value) return; EnsureEditable(); _name = value; Changed(); }
        }
        public string Code
        {
            get => _code;
            set
            {
                if (string.Equals(_code, value, StringComparison.OrdinalIgnoreCase)) return;
                EnsureEditable(); ParseCode(value);
                _code = value; HasManualValue = false; IsSupported = false; HasReading = false;
                _maximum = 0; Status = L.Get("Unavailable"); Changed(); NotifyState();
            }
        }
        public byte CodeByte => ParseCode(Code);
        public uint Value
        {
            get => _value;
            set
            {
                if (_value == value) return;
                EnsureEditable();
                if (value > 65535) throw new ArgumentOutOfRangeException(nameof(Value));
                _value = value; Changed(); Changed(nameof(EditableValue));
            }
        }
        public string EditableValue
        {
            get => HasReading || HasManualValue || IsGuarded ? Value.ToString(CultureInfo.InvariantCulture) : "";
            set
            {
                EnsureEditable();
                if (!uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out uint parsed) || parsed > 65535)
                    throw new ArgumentException("VCP value must be 0–65535.");
                if (Maximum > 0 && parsed > Maximum) throw new ArgumentOutOfRangeException(nameof(Value), "0–" + Maximum);
                Value = parsed;
                HasManualValue = true;
                Status = L.Get("Ready (manual value)");
                NotifyState();
            }
        }
        public bool HasManualValue { get; private set; }
        public bool HasReading { get => _hasReading; set { _hasReading = value; NotifyState(); } }
        public uint Maximum { get => _maximum; set { _maximum = value; Changed(); } }
        public bool IsGuarded { get => _guarded; set { _guarded = value; NotifyState(); } }
        public bool IsReady => HasManualValue || (HasReading && IsSupported);
        public bool CanToggleGuard => IsGuarded || IsReady; // Unchecking must work even after a failed read.
        public bool CanEdit => !IsGuarded;
        public bool CanApply => CanEdit && HasReading && IsSupported;
        public uint GuardValue { get; set; }
        public bool IsSupported { get => _supported; set { _supported = value; NotifyState(); } }
        public string Status { get => _status; set { _status = value; Changed(); } }
        public void EnsureEditable()
        {
            if (IsGuarded) throw new InvalidOperationException(L.Get("Disable Guard before editing this control"));
        }
        internal void AcceptReading(uint value, uint maximum)
        {
            // A refresh may update availability, but must not replace a locked target.
            if (!IsGuarded) { _value = value; HasManualValue = false; }
            _maximum = maximum; _hasReading = true; _supported = true;
            Status = L.Get("Ready"); NotifyState();
        }
        internal void RejectReading()
        {
            _hasReading = false; _supported = false;
            Status = L.Get(HasManualValue ? "Ready (manual value)" : "Unavailable");
            NotifyState();
        }
        internal void ApplyState(VcpSetting state)
        {
            _value = state.Value; _maximum = state.Maximum;
            _hasReading = state.HasReading; _supported = state.IsSupported;
            HasManualValue = state.HasManualValue; _guarded = state.IsGuarded;
            GuardValue = state.GuardValue; Status = state.Status;
            NotifyState();
        }
        public static byte ParseCode(string code)
        {
            string hex = (code ?? "").Trim();
            if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) hex = hex.Substring(2);
            if (!byte.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte result))
                throw new ArgumentException("VCP code must be 00–FF (hex).");
            return result;
        }
        public VcpSetting Copy() => new VcpSetting { Name = Name, Code = Code, Value = Value, Maximum = Maximum,
            HasReading = HasReading, HasManualValue = HasManualValue, IsSupported = IsSupported,
            GuardValue = GuardValue, IsGuarded = IsGuarded, Status = Status };
        private void NotifyState()
        {
            foreach (var name in new[] { nameof(Value), nameof(EditableValue), nameof(Maximum), nameof(HasReading),
                nameof(HasManualValue), nameof(IsSupported), nameof(IsGuarded), nameof(IsReady), nameof(CanToggleGuard), nameof(CanEdit), nameof(CanApply) }) Changed(name);
        }
        private void Changed([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
