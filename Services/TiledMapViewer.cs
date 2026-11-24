using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows;

namespace AthenaTacticalMap.Services
{
    public sealed class TiledMapViewer
    {
        private const int CacheCapacity = 192;

        private readonly Canvas _canvas;
        private readonly ScrollViewer _scrollViewer;
        private readonly ScaleTransform _scaleTransform;
        private readonly double _canvasWidth;
        private readonly double _canvasHeight;
        private readonly Dictionary<string, Image> _visibleImages = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, CacheEntry> _tileCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<string> _cacheOrder = new();
        private readonly HashSet<string> _missingTiles = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, bool> _layerVisibility = new(StringComparer.OrdinalIgnoreCase)
        {
            ["sat"] = true,
            ["elevation"] = false,
            ["roads"] = false,
            ["locations"] = false
        };
        private readonly MapManager _mapManager;
        private MapaActual? _mapa;

        private sealed record CacheEntry(BitmapImage Bitmap, LinkedListNode<string> OrderNode);
        private sealed record LayerDefinition(string Name, double Opacity, int ZIndex);

        private static readonly LayerDefinition[] Layers =
        {
            new("sat", 1.0, 0),
            new("elevation", 0.48, 1),
            new("roads", 0.88, 2),
            new("locations", 0.76, 3)
        };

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

        private void MapaManager_MapaCambiado(MapaActual mapa)
        {
            _mapa = mapa;
            _visibleImages.Clear();
            _canvas.Children.Clear();
            _missingTiles.Clear();
            _tileCache.Clear();
            _cacheOrder.Clear();
            Actualizar();
        }

        public void EstablecerCapaVisible(string capa, bool visible)
        {
            if (!_layerVisibility.ContainsKey(capa))
            {
                throw new ArgumentException("La capa solicitada no es válida.", nameof(capa));
            }

            _layerVisibility[capa] = visible;
            Actualizar();
        }

        public void Actualizar()
        {
            MapaActual? mapa = _mapa;
            double escala = _scaleTransform.ScaleX;
            if (mapa == null || mapa.Columnas <= 0 || mapa.Filas <= 0 || !double.IsFinite(escala) || escala <= 0 ||
                _scrollViewer.ViewportWidth <= 0 || _scrollViewer.ViewportHeight <= 0)
            {
                return;
            }

            double vistaIzquierda = _scrollViewer.HorizontalOffset / escala;
            double vistaArriba = _scrollViewer.VerticalOffset / escala;
            double vistaDerecha = vistaIzquierda + _scrollViewer.ViewportWidth / escala;
            double vistaAbajo = vistaArriba + _scrollViewer.ViewportHeight / escala;
            int minX = Math.Clamp((int)Math.Floor(vistaIzquierda / _canvasWidth * mapa.Columnas), 0, mapa.Columnas - 1);
            int minY = Math.Clamp((int)Math.Floor(vistaArriba / _canvasHeight * mapa.Filas), 0, mapa.Filas - 1);
            int maxX = Math.Clamp((int)Math.Floor(vistaDerecha / _canvasWidth * mapa.Columnas), 0, mapa.Columnas - 1);
            int maxY = Math.Clamp((int)Math.Floor(vistaAbajo / _canvasHeight * mapa.Filas), 0, mapa.Filas - 1);

            var visibles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var capa in Layers)
            {
                if (!_layerVisibility[capa.Name])
                {
                    continue;
                }

                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        int decodeWidth = Math.Clamp((int)Math.Ceiling(_canvasWidth / mapa.Columnas * escala), 1, mapa.TamañoTile);
                        string clave = CrearClave(capa.Name, x, y, decodeWidth);
                        visibles.Add(clave);
                        if (_visibleImages.ContainsKey(clave))
                        {
                            continue;
                        }

                        BitmapImage? bitmap = ObtenerBitmap(capa.Name, x, y, decodeWidth);
                        if (bitmap == null)
                        {
                            continue;
                        }

                        double left = x * _canvasWidth / mapa.Columnas;
                        double top = y * _canvasHeight / mapa.Filas;
                        double width = Math.Min(_canvasWidth / mapa.Columnas, _canvasWidth - left);
                        double height = Math.Min(_canvasHeight / mapa.Filas, _canvasHeight - top);
                        var image = new Image
                        {
                            Source = bitmap,
                            Width = width,
                            Height = height,
                            Stretch = Stretch.Fill,
                            Opacity = capa.Opacity,
                            IsHitTestVisible = false
                        };
                        Canvas.SetLeft(image, left);
                        Canvas.SetTop(image, top);
                        Panel.SetZIndex(image, capa.ZIndex);
                        _canvas.Children.Add(image);
                        _visibleImages.Add(clave, image);
                    }
                }
            }

            foreach (string key in _visibleImages.Keys.Where(key => !visibles.Contains(key)).ToArray())
            {
                _canvas.Children.Remove(_visibleImages[key]);
                _visibleImages.Remove(key);
            }
        }

        private BitmapImage? ObtenerBitmap(string capa, int x, int y, int decodeWidth)
        {
            MapaActual? mapa = _mapa;
            if (mapa == null)
            {
                return null;
            }

            string ruta = mapa.ObtenerRutaCapa(capa, x, y);
            if (_tileCache.TryGetValue(ruta, out CacheEntry? entrada))
            {
                _cacheOrder.Remove(entrada.OrderNode);
                _cacheOrder.AddFirst(entrada.OrderNode);
                return entrada.Bitmap;
            }
            if (_missingTiles.Contains(ruta))
            {
                return null;
            }

            try
            {
                BitmapImage bitmap = capa == "sat"
                    ? mapa.CargarTile(x, y, decodeWidth)
                    : mapa.CargarTileCapa(capa, x, y, decodeWidth);
                var node = _cacheOrder.AddFirst(ruta);
                _tileCache.Add(ruta, new CacheEntry(bitmap, node));
                while (_tileCache.Count > CacheCapacity)
                {
                    LinkedListNode<string>? oldest = _cacheOrder.Last;
                    if (oldest == null)
                    {
                        break;
                    }
                    _tileCache.Remove(oldest.Value);
                    _cacheOrder.RemoveLast();
                }
                return bitmap;
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidOperationException || ex is NotSupportedException ||
                                       ex is FormatException || ex is ArgumentException || ex is System.Runtime.InteropServices.COMException)
            {
                _missingTiles.Add(ruta);
                AppLogger.Error($"No se pudo cargar el tile de la capa '{capa}' desde '{ruta}'.", ex);
                Debug.WriteLine($"[METIS - TILE] No se pudo cargar '{ruta}': {ex}");
                return null;
            }
        }

        private string CrearClave(string capa, int x, int y, int decodeWidth)
        {
            return $"{_mapa?.NombreMapa}|{capa}|{x}|{y}|{decodeWidth}";
        }
    }
}
