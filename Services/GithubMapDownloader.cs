using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AthenaTacticalMap.Services
{
    public sealed class GithubMapDownloader
    {
        private const string BaseUrl = "https://jetelain.github.io/Arma3Map";
        private const string CatalogUrl = BaseUrl + "/maps/all.json";
        private const string MetadataFileName = "tileset.json";
        private const string CatalogCacheFileName = "maps-all.json";
        private static readonly HttpClient HttpClient = new();
        private static readonly SemaphoreSlim TileDownloadSemaphore = new(6, 6);

        public sealed record ProgresoDescarga(string NombreMapa, int ArchivosProcesados, int TotalArchivos, double Porcentaje);

        public async Task<MapTileMetadata> ObtenerMetadataAsync(string worldName, string carpetaMapa,
            string carpetaCache, CancellationToken cancellationToken = default)
        {
            string nombreMapa = MapManager.ValidarNombreMapa(worldName);
            string rutaMetadataMapa = Path.Combine(carpetaMapa, MetadataFileName);
            if (File.Exists(rutaMetadataMapa))
            {
                byte[] contenidoMetadata = await File.ReadAllBytesAsync(rutaMetadataMapa, cancellationToken).ConfigureAwait(false);
                MapTileMetadata? metadataLocal = JsonSerializer.Deserialize<MapTileMetadata>(QuitarMarcaUtf8(contenidoMetadata));
                if (metadataLocal != null)
                {
                    metadataLocal.Validate(nombreMapa);
                    return metadataLocal;
                }
            }

            Directory.CreateDirectory(carpetaCache);
            string rutaCatalogo = Path.Combine(carpetaCache, CatalogCacheFileName);
            byte[] contenidoCatalogo;
            try
            {
                contenidoCatalogo = QuitarMarcaUtf8(
                    await HttpClient.GetByteArrayAsync(CatalogUrl, cancellationToken).ConfigureAwait(false));
                await File.WriteAllBytesAsync(rutaCatalogo, contenidoCatalogo, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException) when (File.Exists(rutaCatalogo))
            {
                contenidoCatalogo = QuitarMarcaUtf8(
                    await File.ReadAllBytesAsync(rutaCatalogo, cancellationToken).ConfigureAwait(false));
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested && File.Exists(rutaCatalogo))
            {
                contenidoCatalogo = QuitarMarcaUtf8(
                    await File.ReadAllBytesAsync(rutaCatalogo, cancellationToken).ConfigureAwait(false));
            }

            using JsonDocument catalogo = JsonDocument.Parse(contenidoCatalogo);
            if (catalogo.RootElement.ValueKind != JsonValueKind.Object ||
                !TryObtenerPropiedad(catalogo.RootElement, nombreMapa, out JsonElement entrada))
            {
                throw new InvalidOperationException($"El mapa '{nombreMapa}' no aparece en el catálogo de Arma3Map.");
            }

            MapTileMetadata metadata = JsonSerializer.Deserialize<MapTileMetadata>(entrada.GetRawText(),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException($"No se pudieron leer los metadatos del mapa '{nombreMapa}'.");
            metadata = metadata with { WorldName = nombreMapa };
            metadata.Validate(nombreMapa);
            Directory.CreateDirectory(carpetaMapa);
            await File.WriteAllTextAsync(rutaMetadataMapa, JsonSerializer.Serialize(metadata), cancellationToken)
                .ConfigureAwait(false);
            return metadata;
        }

        public async Task DescargarTileAsync(MapTileMetadata metadata, string carpetaMapa, int z, int x, int y,
            CancellationToken cancellationToken = default)
        {
            metadata.Validate(metadata.WorldName);
            if (z < metadata.MinZoom || z > metadata.MaxZoom || x < 0 || y < 0 ||
                x >= (1L << z) || y >= (1L << z))
            {
                throw new ArgumentOutOfRangeException(nameof(z), "Las coordenadas del tile están fuera de los niveles del mapa.");
            }

            string rutaTile = Path.Combine(carpetaMapa, "tiles", z.ToString(), x.ToString(), $"{y}.png");
            if (File.Exists(rutaTile) && new FileInfo(rutaTile).Length > 0)
            {
                return;
            }

            string patron = metadata.TilePattern
                .Replace("{z}", z.ToString(), StringComparison.Ordinal)
                .Replace("{x}", x.ToString(), StringComparison.Ordinal)
                .Replace("{y}", y.ToString(), StringComparison.Ordinal);
            string url = BaseUrl + patron;
            await TileDownloadSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (File.Exists(rutaTile) && new FileInfo(rutaTile).Length > 0)
                {
                    return;
                }

                using HttpResponseMessage respuesta = await HttpClient.GetAsync(url,
                    HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                respuesta.EnsureSuccessStatusCode();
                await using Stream streamRed = await respuesta.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                Directory.CreateDirectory(Path.GetDirectoryName(rutaTile)!);
                string rutaTemporal = rutaTile + ".download";
                try
                {
                    await using (var archivo = new FileStream(rutaTemporal, FileMode.Create, FileAccess.Write, FileShare.None,
                        81920, FileOptions.Asynchronous | FileOptions.SequentialScan))
                    {
                        await streamRed.CopyToAsync(archivo, 81920, cancellationToken).ConfigureAwait(false);
                    }

                    byte[] firma = new byte[8];
                    await using (var archivo = new FileStream(rutaTemporal, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        int leidos = await archivo.ReadAsync(firma, cancellationToken).ConfigureAwait(false);
                        if (leidos != firma.Length || firma[0] != 0x89 || firma[1] != 0x50 || firma[2] != 0x4E ||
                            firma[3] != 0x47 || firma[4] != 0x0D || firma[5] != 0x0A || firma[6] != 0x1A || firma[7] != 0x0A)
                        {
                            throw new InvalidDataException($"El servidor no devolvió un tile PNG válido para '{metadata.WorldName}' ({z}/{x}/{y}).");
                        }
                    }

                    File.Move(rutaTemporal, rutaTile, overwrite: true);
                }
                finally
                {
                    if (File.Exists(rutaTemporal))
                    {
                        File.Delete(rutaTemporal);
                    }
                }
            }
            finally
            {
                TileDownloadSemaphore.Release();
            }
        }

        public async Task PrepararMapaAsync(string worldName, string carpetaMapa, string carpetaCache,
            IProgress<ProgresoDescarga>? progreso = null, CancellationToken cancellationToken = default)
        {
            string nombreMapa = MapManager.ValidarNombreMapa(worldName);
            MapTileMetadata metadata = await ObtenerMetadataAsync(nombreMapa, carpetaMapa, carpetaCache, cancellationToken)
                .ConfigureAwait(false);
            progreso?.Report(new ProgresoDescarga(nombreMapa, 1, 2, 50));
            string tileInicial = Path.Combine(carpetaMapa, "tiles", metadata.MinZoom.ToString(), "0", "0.png");
            if (!File.Exists(tileInicial) || new FileInfo(tileInicial).Length == 0)
            {
                await DescargarTileAsync(metadata, carpetaMapa, metadata.MinZoom, 0, 0, cancellationToken).ConfigureAwait(false);
            }
            progreso?.Report(new ProgresoDescarga(nombreMapa, 2, 2, 100));
        }

        private static byte[] QuitarMarcaUtf8(byte[] contenido)
        {
            if (contenido.Length >= 3 && contenido[0] == 0xEF && contenido[1] == 0xBB && contenido[2] == 0xBF)
            {
                return contenido.AsSpan(3).ToArray();
            }

            return contenido;
        }

        private static bool TryObtenerPropiedad(JsonElement elemento, string nombre, out JsonElement valor)
        {
            foreach (JsonProperty propiedad in elemento.EnumerateObject())
            {
                if (string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
                {
                    valor = propiedad.Value;
                    return true;
                }
            }

            valor = default;
            return false;
        }
    }
}
