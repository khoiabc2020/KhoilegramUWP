using System;
using Khoilegram.Common;
using Khoilegram.Entities;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.Controls
{
    public class PhoneTextBox : TextBox
    {
        private bool _updatingCountry;
        private bool _replacingText;
        private int _textVersion;

        public PhoneTextBox()
        {
            DefaultStyleKey = typeof(PhoneTextBox);
            Text = "+";
            TextChanged += OnTextChanged;
            Paste += OnPaste;
        }

        private static string FormatInput(string digits, Country country)
        {
            if (country == null || digits.Length <= country.PhoneCode.Length) return "+" + digits;
            var formatted = PhoneNumber.Format(digits);
            var prefix = "+" + country.PhoneCode + " ";
            return formatted.StartsWith(prefix, StringComparison.Ordinal)
                ? formatted : prefix + digits.Substring(country.PhoneCode.Length);
        }

        private static int CaretAfterDigits(string formatted, int count)
        {
            int position = 1;
            while (position < formatted.Length && count > 0)
                if (char.IsDigit(formatted[position++])) count--;
            return position;
        }

        private void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            ++_textVersion;
            if (_replacingText || !PhoneNumber.TryGetInputDigits(Text, out var digits))
            {
                return;
            }

            var country = Country.FindByPhonePrefix(digits, Country);
            if (country != null && digits.Length > country.PhoneCode.Length)
            {
                var formatted = FormatInput(digits, country);
                if (formatted != Text)
                {
                    int caret = SelectionStart, count = 0;
                    for (int i = 0; i < caret && i < Text.Length; i++)
                        if (char.IsDigit(Text[i])) count++;
                    int position = CaretAfterDigits(formatted, count);
                    _replacingText = true;
                    try { Text = formatted; Select(position, 0); }
                    finally { _replacingText = false; }
                }
            }
            if (ReferenceEquals(country, Country))
            {
                return;
            }

            // Update the picker without moving the caret during native input.
            _updatingCountry = true;
            try
            {
                Country = country;
            }
            finally
            {
                _updatingCountry = false;
            }
        }

        private async void OnPaste(object sender, TextControlPasteEventArgs e)
        {
            var version = _textVersion;
            var start = SelectionStart;
            var length = SelectionLength;
            var original = Text;
            try
            {
                var clipboard = Clipboard.GetContent();
                if (!clipboard.Contains(StandardDataFormats.Text))
                {
                    return;
                }

                e.Handled = true;
                var pasted = (await clipboard.GetTextAsync())?.Trim();
                if (version != _textVersion || SelectionStart != start || SelectionLength != length ||
                    !PhoneNumber.TryGetInputDigits(pasted, out var digits) || digits.Length == 0)
                {
                    return;
                }

                if (pasted.StartsWith("+", StringComparison.Ordinal) || pasted.StartsWith("00", StringComparison.Ordinal))
                {
                    var wholeNumber = FormatInput(digits, Country.FindByPhonePrefix(digits, Country));
                    Text = wholeNumber;
                    Select(wholeNumber.Length, 0);
                }
                else
                {
                    if (start == 0 && length == 0 && original.StartsWith("+", StringComparison.Ordinal)) start = 1;
                    var merged = original.Remove(start, length).Insert(start, digits);
                    if (!PhoneNumber.TryGetInputDigits(merged, out var number) ||
                        !PhoneNumber.TryGetInputDigits(merged.Substring(0, start + digits.Length), out var before)) return;
                    var formatted = FormatInput(number, Country.FindByPhonePrefix(number, Country));
                    Text = formatted;
                    Select(CaretAfterDigits(formatted, before.Length), 0);
                }
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("phone.input.paste", $"hresult=0x{error.HResult:X8}");
            }
        }

        public Country Country
        {
            get { return (Country)GetValue(CountryProperty); }
            set { SetValue(CountryProperty, value); }
        }

        public static readonly DependencyProperty CountryProperty =
            DependencyProperty.Register("Country", typeof(Country), typeof(PhoneTextBox), new PropertyMetadata(null, OnCountryChanged));

        private static void OnCountryChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((PhoneTextBox)d).OnCountryChange((Country)e.NewValue, (Country)e.OldValue);
        }

        private void OnCountryChange(Country newValue, Country oldValue)
        {
            if (_updatingCountry || newValue == null || newValue.PhoneCode == oldValue?.PhoneCode ||
                !PhoneNumber.TryGetInputDigits(Text, out var digits))
            {
                return;
            }

            var oldCode = Country.FindByPhonePrefix(digits, oldValue)?.PhoneCode;
            if (oldCode == newValue.PhoneCode)
            {
                return;
            }

            var nationalNumber = oldCode == null ? digits : digits.Substring(oldCode.Length);
            var updated = FormatInput(newValue.PhoneCode + nationalNumber, newValue);
            _replacingText = true;
            try
            {
                Text = updated;
                Select(updated.Length, 0);
            }
            finally
            {
                _replacingText = false;
            }
        }
    }
}
