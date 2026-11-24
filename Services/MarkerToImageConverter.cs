using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace AthenaTacticalMap.Services
{
    public class MarkerToImageConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string tipo = value as string ?? string.Empty;
            if (string.IsNullOrWhiteSpace(tipo) ||
                !tipo.All(caracter => char.IsLetterOrDigit(caracter) || caracter == '_'))
            {
                tipo = "b_unknown";
            }

            return CargarImagen(tipo) ?? CargarImagen("b_unknown")!;
        }

        private static BitmapImage? CargarImagen(string tipo)
        {
            var uri = new Uri($"pack://application:,,,/Assets/Markers/NATO/{tipo}.png", UriKind.Absolute);
            var recurso = Application.GetResourceStream(uri);
            if (recurso == null)
            {
                return null;
            }

            using Stream flujo = recurso.Stream;
            var imagen = new BitmapImage();
            imagen.BeginInit();
            imagen.CacheOption = BitmapCacheOption.OnLoad;
            imagen.StreamSource = flujo;
            imagen.EndInit();
            imagen.Freeze();
            return imagen;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => Binding.DoNothing;
    }
}