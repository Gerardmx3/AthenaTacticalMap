using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AthenaTacticalMap.Services
{
    public sealed class MapManager
    {
        private readonly GithubMapDownloader _githubMapDownloader = new();

        public List<string> MapasDisponibles { get; private set; } = new();
        public string MapaActual { get; private set; } = string.Empty;
        public string CarpetaMapas { get; }
        public MapaActual? MapaActualDatos { get; private set; }

        public event Action<MapaActual?>? MapaCambiado;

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
                .Where(EsMapaXYZValido)
                .Select(Path.GetFileName)
                .Where(nombre => !string.IsNullOrWhiteSpace(nombre))
                .Select(nombre => nombre!)
                .OrderBy(nombre => nombre, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public bool EstaMapaInstalado(string worldName)
        {
            string nombreMapa = ValidarNombreMapa(worldName);
            string? carpetaExistente = Directory.EnumerateDirectories(CarpetaMapas)
                .FirstOrDefault(carpeta => string.Equals(Path.GetFileName(carpeta), nombreMapa, StringComparison.OrdinalIgnoreCase));
            return carpetaExistente != null && EsMapaXYZValido(carpetaExistente);
        }

        public void EliminarMapa(string worldName)
        {
            string nombreMapa = ValidarNombreMapa(worldName);
            string? carpetaExistente = Directory.EnumerateDirectories(CarpetaMapas)
                .FirstOrDefault(carpeta => string.Equals(Path.GetFileName(carpeta), nombreMapa, StringComparison.OrdinalIgnoreCase));
            if (carpetaExistente == null)
            {
                throw new DirectoryNotFoundException($"No se encontró la caché del mapa '{nombreMapa}'.");
            }

            string rutaCompleta = Path.GetFullPath(carpetaExistente);
            string raizCompleta = Path.GetFullPath(CarpetaMapas).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!rutaCompleta.StartsWith(raizCompleta, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("La ruta del mapa está fuera de la carpeta de caché.");
            }

            if (string.Equals(MapaActual, nombreMapa, StringComparison.OrdinalIgnoreCase))
            {
                MapaActual = string.Empty;
                MapaActualDatos = null;
                MapaCambiado?.Invoke(null);
            }

            Directory.Delete(rutaCompleta, recursive: true);
            ActualizarMapasDisponibles();
        }

        public MapaActual CargarMapa(string worldName, double? tamañoMundo = null)
        {
            string nombreSolicitado = ValidarNombreMapa(worldName);
            string? carpetaExistente = Directory.EnumerateDirectories(CarpetaMapas)
                .Select(Path.GetFileName)
                .FirstOrDefault(nombre => string.Equals(nombre, nombreSolicitado, StringComparison.OrdinalIgnoreCase));
            string nombreCarpeta = carpetaExistente ?? nombreSolicitado;
            Directory.CreateDirectory(Path.Combine(CarpetaMapas, nombreCarpeta));

            MapTileMetadata? metadataTiles = LeerMetadataTilesLocal(nombreCarpeta);
            if (metadataTiles == null)
            {
                throw new InvalidOperationException($"El mapa '{nombreCarpeta}' no tiene una caché XYZ válida.");
            }

            double tamaño = tamañoMundo ?? metadataTiles.WorldSize;
            EstablecerMapaActual(nombreCarpeta, tamaño, metadataTiles, notificar: true);
            ActualizarMapasDisponibles();
            return MapaActualDatos!;
        }

        public async Task DescargarMapaAsync(string worldName,
            IProgress<GithubMapDownloader.ProgresoDescarga>? progreso = null,
            CancellationToken cancellationToken = default)
        {
            string nombreMapa = ValidarNombreMapa(worldName);
            string? carpetaExistente = Directory.EnumerateDirectories(CarpetaMapas)
                .Select(Path.GetFileName)
                .FirstOrDefault(nombre => string.Equals(nombre, nombreMapa, StringComparison.OrdinalIgnoreCase));
            string nombreCarpeta = carpetaExistente ?? nombreMapa;
            string destino = Path.Combine(CarpetaMapas, nombreCarpeta);
            Directory.CreateDirectory(destino);
            await _githubMapDownloader.PrepararMapaAsync(nombreMapa, destino, CarpetaMapas, progreso, cancellationToken)
                .ConfigureAwait(false);
            ActualizarMapasDisponibles();
        }

        public async Task<string> ObtenerTileXYZAsync(MapaActual mapa, int z, int x, int y,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(mapa);
            string rutaTile = mapa.ObtenerRutaTileXYZ(z, x, y);
            if (File.Exists(rutaTile) && new FileInfo(rutaTile).Length > 0)
            {
                return rutaTile;
            }

            MapTileMetadata metadata = mapa.MetadataTiles ??
                LeerMetadataTilesLocal(mapa.NombreMapa) ??
                throw new InvalidOperationException($"No hay metadata XYZ disponible para el mapa '{mapa.NombreMapa}'.");
            await _githubMapDownloader.DescargarTileAsync(metadata,
                Path.Combine(CarpetaMapas, mapa.NombreMapa), z, x, y, cancellationToken).ConfigureAwait(false);
            return rutaTile;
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

        private MapTileMetadata? LeerMetadataTilesLocal(string nombreMapa)
        {
            string rutaMetadata = Path.Combine(CarpetaMapas, nombreMapa, "tileset.json");
            if (!File.Exists(rutaMetadata))
            {
                return null;
            }

            MapTileMetadata? metadata = JsonSerializer.Deserialize<MapTileMetadata>(File.ReadAllBytes(rutaMetadata));
            if (metadata == null)
            {
                throw new InvalidDataException($"Los metadatos de tiles del mapa '{nombreMapa}' están vacíos o no son válidos.");
            }

            metadata.Validate(nombreMapa);
            return metadata;
        }

        private bool EsMapaXYZValido(string carpetaMapa)
        {
            string? nombreMapa = Path.GetFileName(carpetaMapa);
            if (string.IsNullOrWhiteSpace(nombreMapa))
            {
                return false;
            }

            try
            {
                MapTileMetadata? metadata = LeerMetadataTilesLocal(nombreMapa);
                if (metadata == null)
                {
                    return false;
                }

                string primerTile = Path.Combine(carpetaMapa, "tiles", metadata.MinZoom.ToString(), "0", "0.png");
                return File.Exists(primerTile) && new FileInfo(primerTile).Length > 0;
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is InvalidDataException ||
                                       ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                return false;
            }
        }

        private void EstablecerMapaActual(string nombreMapa, double tamañoMundo, MapTileMetadata metadataTiles, bool notificar)
        {
            var mapa = new MapaActual(nombreMapa, tamañoMundo, CarpetaMapas, metadataTiles);
            MapaActual = nombreMapa;
            MapaActualDatos = mapa;
            if (notificar)
            {
                MapaCambiado?.Invoke(mapa);
            }
        }
    }
}
