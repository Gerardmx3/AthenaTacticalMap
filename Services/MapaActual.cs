using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace AthenaTacticalMap.Services
{
    public sealed class MapaActual
    {
        private string _nombreMapa;
        private int _columnas;
        private int _filas;

        public string NombreMapa
        {
            get => _nombreMapa;
            set
            {
                _nombreMapa = MapManager.ValidarNombreMapa(value);
                (_columnas, _filas) = ObtenerDimensionesTiles();
            }
        }

        public double TamañoMundo { get; }
        public int TamañoTile => 256;
        public int Columnas => _columnas;
        public int Filas => _filas;
        public string CarpetaMapas { get; }

        public MapaActual(string worldName, double tamañoMundo = 30720, string? carpetaMapas = null)
        {
            _nombreMapa = MapManager.ValidarNombreMapa(worldName);
            if (!double.IsFinite(tamañoMundo) || tamañoMundo <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tamañoMundo), "El tamaño del mundo debe ser positivo y finito.");
            }

            TamañoMundo = tamañoMundo;
            CarpetaMapas = Path.GetFullPath(carpetaMapas ?? Path.Combine(AppContext.BaseDirectory, "Assets", "Maps"));
            (_columnas, _filas) = ObtenerDimensionesTiles();
        }

        public static bool TryCrear(string worldName, out MapaActual? mapa)
        {
            try
            {
                mapa = new MapaActual(worldName);
                return true;
            }
            catch (ArgumentException)
            {
                mapa = null;
                return false;
            }
        }

        public MapaActual ConTamañoMundo(double tamañoMundo)
        {
            return new MapaActual(NombreMapa, tamañoMundo, CarpetaMapas);
        }

        public BitmapImage CargarTile(int x, int y, int decodePixelWidth = 256)
        {
            return CargarTileCapa("sat", x, y, decodePixelWidth);
        }

        public BitmapImage CargarTileCapa(string capa, int x, int y, int decodePixelWidth = 256)
        {
            string ruta = ObtenerRutaCapa(capa, x, y);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = Math.Clamp(decodePixelWidth, 1, TamañoTile);
            bitmap.UriSource = new Uri(ruta, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }

        public string ObtenerRutaCapa(string capa, int x, int y)
        {
            if (x < 0 || x >= Columnas)
            {
                throw new ArgumentOutOfRangeException(nameof(x));
            }
            if (y < 0 || y >= Filas)
            {
                throw new ArgumentOutOfRangeException(nameof(y));
            }

            string carpetaCapa = capa?.Trim().ToLowerInvariant() switch
            {
                "sat" or "satellite" => "sat",
                "elevation" => "elevation",
                "roads" => "roads",
                "locations" => "locations",
                _ => throw new ArgumentException("La capa solicitada no es válida.", nameof(capa))
            };

            string ruta = Path.Combine(CarpetaMapas, NombreMapa, carpetaCapa, x.ToString(), $"{y}.webp");
            return new Uri(Path.GetFullPath(ruta), UriKind.Absolute).AbsoluteUri;
        }

        private (int Columnas, int Filas) ObtenerDimensionesTiles()
        {
            string carpetaSat = Path.Combine(CarpetaMapas, NombreMapa, "sat");
            if (!Directory.Exists(carpetaSat))
            {
                return (1, 1);
            }

            int maxColumna = -1;
            int maxFila = -1;
            foreach (string carpetaColumna in Directory.EnumerateDirectories(carpetaSat))
            {
                if (!int.TryParse(Path.GetFileName(carpetaColumna), out int columna) || columna < 0)
                {
                    continue;
                }

                foreach (string archivoFila in Directory.EnumerateFiles(carpetaColumna, "*.webp"))
                {
                    if (int.TryParse(Path.GetFileNameWithoutExtension(archivoFila), out int fila) && fila >= 0)
                    {
                        maxColumna = Math.Max(maxColumna, columna);
                        maxFila = Math.Max(maxFila, fila);
                    }
                }
            }

            return (Math.Max(maxColumna + 1, 1), Math.Max(maxFila + 1, 1));
        }
    }
}
