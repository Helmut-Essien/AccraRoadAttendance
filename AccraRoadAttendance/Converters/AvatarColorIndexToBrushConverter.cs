using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace AccraRoadAttendance.Converters
{
    /// <summary>
    /// Maps a stable avatar colour index (0..n) to the themed AvatarBrush1..6 resources.
    /// </summary>
    public sealed class AvatarColorIndexToBrushConverter : IValueConverter
    {
        private const int PaletteSize = 6;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var index = value is int i ? i : 0;
            var slot = ((index % PaletteSize) + PaletteSize) % PaletteSize + 1;
            var key = $"AvatarBrush{slot}";
            if (Application.Current?.TryFindResource(key) is Brush brush)
                return brush;
            return Brushes.Gray;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => Binding.DoNothing;
    }
}
