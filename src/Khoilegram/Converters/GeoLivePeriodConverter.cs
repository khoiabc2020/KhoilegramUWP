using System;
using Khoilegram.Common;
using Windows.UI.Xaml.Data;

namespace Khoilegram.Converters
{
    public class GeoLivePeriodConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            return Locale.FormatTtl(System.Convert.ToInt32(value));
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
    }
}
