using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AthenaTacticalMap.Services
{
    public sealed class TiledMapViewer
    {
        private readonly Canvas _canvas;
        private readonly ScrollViewer _scrollViewer;
        private readonly ScaleTransform _scaleTransform;
        private readonly double _canvasWidth;
        private readonly double _canvasHeight;
        private readonly Dictionary<string, Image> _visibleImages = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, byte> _pendingTiles = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, DateTime> _tileRetryAfter = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _visibleTileKeys = new(StringComparer.OrdinalIgnoreCase);
        private readonly MapManager _mapManager;
        private MapaActual? _mapa;
        private CancellationTokenSource _mapCancellation = new();
        private int _mapGeneration;

        public TiledMapViewer(Canvas canvas, ScrollViewer scrollViewer, ScaleTransform scaleTransform,
            double canvasWidth, double canvasHeight, MapManager mapManager)
        {
            _canvas = canvas;
            _scrollViewer = scrollViewer;
            _scaleTransform = scaleTransform;
            _canvasWidth = canvasWidth;
            _canvasHeight = canvasHeight;
            _mapManager = mapManager;
            _mapa = mapManager.MapaActualDatos;
            _mapManager.MapaCambiado += MapaManager_MapaCambiado;
        }

        public void CambiarMapa(string worldName)
        {
            _mapManager.CargarMapa(worldName);
        }

        private void MapaManager_MapaCambiado(MapaActual? mapa)
        {
            _mapCancellation.Cancel();
            _mapCancellation.Dispose();
            _mapCancellation = new CancellationTokenSource();
            _mapa = mapa;
            _mapGeneration++;
            _visibleTileKeys.Clear();
            _tileRetryAfter.Clear();
            _visibleImages.Clear();
            _canvas.Children.Clear();
            if (mapa != null)
            {
                Actualizar();
            }
        }

        public void Actualizar()
        {
            MapaActual? mapa = _mapa;
            double escala = _scaleTransform.ScaleX;
            if (mapa == null || !double.IsFinite(escala) || escala <= 0 ||
                _scrollViewer.ViewportWidth <= 0 || _scrollViewer.ViewportHeight <= 0)
            {
                return;
            }

            double vistaIzquierda = _scrollViewer.HorizontalOffset / escala;
            double vistaArriba = _scrollViewer.VerticalOffset / escala;
            double vistaDerecha = vistaIzquierda + _scrollViewer.ViewportWidth / escala;
            double vistaAbajo = vistaArriba + _scrollViewer.ViewportHeight / escala;
            MapTileMetadata metadata = mapa.MetadataTiles;
            var visibles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int z = CalcularNivelZoom(metadata, escala);
            int tilesPorLado = 1 << z;
            int minX = Math.Clamp((int)Math.Floor(vistaIzquierda / _canvasWidth * tilesPorLado), 0, tilesPorLado - 1);
            int minY = Math.Clamp((int)Math.Floor(vistaArriba / _canvasHeight * tilesPorLado), 0, tilesPorLado - 1);
            int maxX = Math.Clamp((int)Math.Floor(vistaDerecha / _canvasWidth * tilesPorLado), 0, tilesPorLado - 1);
            int maxY = Math.Clamp((int)Math.Floor(vistaAbajo / _canvasHeight * tilesPorLado), 0, tilesPorLado - 1);
            int generation = _mapGeneration;
            CancellationToken cancellationToken = _mapCancellation.Token;
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    for (int parentZ = metadata.MinZoom; parentZ < z; parentZ++)
                    {
                        int parentX = x >> (z - parentZ);
                        int parentY = y >> (z - parentZ);
                        string parentKey = CrearClave(parentZ, parentX, parentY);
                        if (File.Exists(mapa.ObtenerRutaTileXYZ(parentZ, parentX, parentY)))
                        {
                            visibles.Add(parentKey);
                            if (!_visibleImages.ContainsKey(parentKey))
                            {
                                _ = CargarTileXYZAsync(mapa, parentZ, parentX, parentY, parentKey, generation, cancellationToken);
                            }
                        }
                    }

                    string key = CrearClave(z, x, y);
                    visibles.Add(key);
                    if (!_visibleImages.ContainsKey(key))
                    {
                        _ = CargarTileXYZAsync(mapa, z, x, y, key, generation, cancellationToken);
                    }
                }
            }

            _visibleTileKeys.Clear();
            _visibleTileKeys.UnionWith(visibles);
            foreach (string key in _visibleImages.Keys.Where(key => !visibles.Contains(key)).ToArray())
            {
                _canvas.Children.Remove(_visibleImages[key]);
                _visibleImages.Remove(key);
            }
        }

        private int CalcularNivelZoom(MapTileMetadata metadata, double escala)
        {
            double zoomContinuo = Math.Log2(_canvasWidth * escala / metadata.TileSize);
            if (!double.IsFinite(zoomContinuo))
            {
                return metadata.MinZoom;
            }

            int nivelSolicitado = (int)Math.Floor(zoomContinuo);
            return Math.Clamp(nivelSolicitado, metadata.MinZoom, metadata.MaxZoom);
        }

        private async Task CargarTileXYZAsync(MapaActual mapa, int z, int x, int y, string key, int generation,
            CancellationToken cancellationToken)
        {
            if (_tileRetryAfter.TryGetValue(key, out DateTime retryAfter))
            {
                if (retryAfter == DateTime.MaxValue || retryAfter > DateTime.UtcNow)
                {
                    return;
                }
                _tileRetryAfter.TryRemove(key, out _);
            }

            if (!_pendingTiles.TryAdd(key, 0))
            {
                return;
            }

            try
            {
                string ruta = await _mapManager.ObtenerTileXYZAsync(mapa, z, x, y, cancellationToken).ConfigureAwait(false);
                _tileRetryAfter.TryRemove(key, out _);
                BitmapImage bitmap = await Task.Run(() => CargarBitmap(ruta)).ConfigureAwait(false);
                await _canvas.Dispatcher.InvokeAsync(() =>
                {
                    if (generation != _mapGeneration || !ReferenceEquals(_mapa, mapa) || !_visibleTileKeys.Contains(key) ||
                        _visibleImages.ContainsKey(key))
                    {
                        return;
                    }

                    int tilesPorLado = 1 << z;
                    double tileWidth = _canvasWidth / tilesPorLado;
                    double tileHeight = _canvasHeight / tilesPorLado;
                    AgregarImagenTile(key, bitmap, x * tileWidth, y * tileHeight, tileWidth, tileHeight, z);
                });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                _tileRetryAfter[key] = DateTime.MaxValue;
                Debug.WriteLine($"[METIS - TILE] Tile XYZ no disponible: {mapa.NombreMapa}/{z}/{x}/{y}");
            }
            catch (TaskCanceledException ex)
            {
                _tileRetryAfter[key] = DateTime.UtcNow.AddSeconds(20);
                AppLogger.Error($"Se agotó el tiempo de espera al descargar el tile '{mapa.NombreMapa}/{z}/{x}/{y}'.", ex);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is IOException || ex is InvalidOperationException ||
                                       ex is NotSupportedException || ex is FormatException || ex is ArgumentException ||
                                       ex is System.Runtime.InteropServices.COMException)
            {
                _tileRetryAfter[key] = DateTime.UtcNow.AddSeconds(20);
                AppLogger.Error($"No se pudo obtener el tile XYZ '{mapa.NombreMapa}/{z}/{x}/{y}'.", ex);
            }
            finally
            {
                _pendingTiles.TryRemove(key, out _);
            }
        }

        private void AgregarImagenTile(string key, BitmapImage bitmap, double left, double top,
            double width, double height, int zIndex)
        {
            var image = new Image
            {
                Source = bitmap,
                Width = width,
                Height = height,
                Stretch = Stretch.Fill,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(image, left);
            Canvas.SetTop(image, top);
            Panel.SetZIndex(image, zIndex);
            _canvas.Children.Add(image);
            _visibleImages[key] = image;
        }

        private static BitmapImage CargarBitmap(string ruta)
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(Path.GetFullPath(ruta), UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }

        private static string CrearClave(int z, int x, int y)
        {
            return $"xyz|{z}|{x}|{y}";
        }
    }
}
