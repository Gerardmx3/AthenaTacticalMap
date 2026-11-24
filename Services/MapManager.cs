using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AthenaTacticalMap.Services
{
    public sealed class MapManager
    {
        private const double TamañoMundoPredeterminado = 30720;

        public sealed record ProgresoImportacion(string NombreMapa, int ArchivosProcesados, int TotalArchivos, double Porcentaje);

        public List<string> MapasDisponibles { get; private set; } = new();
        public string MapaActual { get; private set; } = string.Empty;
        public string CarpetaMapas { get; }
        public MapaActual? MapaActualDatos { get; private set; }

        public event Action<MapaActual>? MapaCambiado;

        public MapManager(string? carpetaMapas = null)
        {
            string carpetaPredeterminada = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AthenaTacticalMap",
                "Maps");
            CarpetaMapas = Path.GetFullPath(carpetaMapas ?? carpetaPredeterminada);
            Directory.CreateDirectory(CarpetaMapas);
            ActualizarMapasDisponibles();
        }

        public void ActualizarMapasDisponibles()
        {
            Directory.CreateDirectory(CarpetaMapas);
            MapasDisponibles = Directory.EnumerateDirectories(CarpetaMapas)
                .Select(Path.GetFileName)
                .Where(nombre => !string.IsNullOrWhiteSpace(nombre))
                .Select(nombre => nombre!)
                .OrderBy(nombre => nombre, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public MapaActual CargarMapa(string worldName, double? tamañoMundo = null)
        {
            string nombreSolicitado = ValidarNombreMapa(worldName);
            string? carpetaExistente = Directory.EnumerateDirectories(CarpetaMapas)
                .Select(Path.GetFileName)
                .FirstOrDefault(nombre => string.Equals(nombre, nombreSolicitado, StringComparison.OrdinalIgnoreCase));
            string nombreCarpeta = carpetaExistente ?? nombreSolicitado;
            Directory.CreateDirectory(Path.Combine(CarpetaMapas, nombreCarpeta));

            double tamaño = tamañoMundo ??
                (string.Equals(MapaActual, nombreCarpeta, StringComparison.OrdinalIgnoreCase) && MapaActualDatos != null
                    ? MapaActualDatos.TamañoMundo
                    : TamañoMundoPredeterminado);
            EstablecerMapaActual(nombreCarpeta, tamaño, notificar: true);
            ActualizarMapasDisponibles();
            return MapaActualDatos!;
        }

        public string ImportarMapaDesdeCarpeta(string carpetaOrigen, string worldName, IProgress<ProgresoImportacion>? progreso = null)
        {
            string origen = Path.GetFullPath(carpetaOrigen);
            if (!Directory.Exists(origen))
            {
                throw new DirectoryNotFoundException($"No existe la carpeta seleccionada: {origen}");
            }

            string nombreMapa = ValidarNombreMapa(worldName);
            string destino = Path.GetFullPath(Path.Combine(CarpetaMapas, nombreMapa));
            ValidarRutasNoSuperpuestas(origen, destino);

            string[] archivos = Directory.EnumerateFiles(origen, "*", SearchOption.AllDirectories).ToArray();
            if (archivos.Length == 0)
            {
                throw new InvalidDataException("La carpeta seleccionada no contiene archivos para importar.");
            }

            long totalBytes = archivos.Sum(archivo => new FileInfo(archivo).Length);
            long bytesProcesados = 0;
            int archivosProcesados = 0;
            byte[] buffer = new byte[81920];

            foreach (string archivoOrigen in archivos)
            {
                string rutaRelativa = Path.GetRelativePath(origen, archivoOrigen);
                string archivoDestino = Path.Combine(destino, rutaRelativa);
                Directory.CreateDirectory(Path.GetDirectoryName(archivoDestino)!);

                using (var streamOrigen = new FileStream(archivoOrigen, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var streamDestino = new FileStream(archivoDestino, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    int leidos;
                    while ((leidos = streamOrigen.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        streamDestino.Write(buffer, 0, leidos);
                        bytesProcesados += leidos;
                        progreso?.Report(new ProgresoImportacion(nombreMapa, archivosProcesados, archivos.Length,
                            totalBytes == 0 ? 100 : bytesProcesados * 100d / totalBytes));
                    }
                }

                archivosProcesados++;
                progreso?.Report(new ProgresoImportacion(nombreMapa, archivosProcesados, archivos.Length,
                    totalBytes == 0 ? 100 : bytesProcesados * 100d / totalBytes));
            }

            ActualizarMapasDisponibles();
            return nombreMapa;
        }

        public static string ValidarNombreMapa(string worldName)
        {
            string nombre = worldName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(nombre) || nombre is "." or ".." ||
                nombre.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || nombre.Contains('/') || nombre.Contains('\\'))
            {
                throw new ArgumentException("El nombre del mapa no es válido.", nameof(worldName));
            }

            return nombre;
        }

        private void EstablecerMapaActual(string nombreMapa, double tamañoMundo, bool notificar)
        {
            var mapa = new MapaActual(nombreMapa, tamañoMundo, CarpetaMapas);
            MapaActual = nombreMapa;
            MapaActualDatos = mapa;
            if (notificar)
            {
                MapaCambiado?.Invoke(mapa);
            }
        }

        private static void ValidarRutasNoSuperpuestas(string origen, string destino)
        {
            string separador = Path.DirectorySeparatorChar.ToString();
            string origenNormalizado = origen.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + separador;
            string destinoNormalizado = destino.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + separador;
            if (origenNormalizado.StartsWith(destinoNormalizado, StringComparison.OrdinalIgnoreCase) ||
                destinoNormalizado.StartsWith(origenNormalizado, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("La carpeta de origen y la de destino no pueden coincidir ni estar una dentro de la otra.");
            }
        }
    }
}
