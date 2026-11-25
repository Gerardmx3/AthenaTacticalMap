using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AthenaTacticalMap.Services
{
    public class MapViewportController
    {
        private readonly ScrollViewer _scrollViewer;
        private readonly ScaleTransform _scaleTransform;
        private readonly FrameworkElement _canvasElement;

        private Point _start;
        private Point _origin;
        private bool _isPanning;
        private double _maxZoom = 20.0;
        public const double MinZoom = 0.2;
        public const double DigitalZoomFactor = 32.0;
        public double MaxZoom => _maxZoom;

        public MapViewportController(ScrollViewer scrollViewer, ScaleTransform scaleTransform, FrameworkElement canvasElement)
        {
            _scrollViewer = scrollViewer ?? throw new ArgumentNullException(nameof(scrollViewer));
            _scaleTransform = scaleTransform ?? throw new ArgumentNullException(nameof(scaleTransform));
            _canvasElement = canvasElement ?? throw new ArgumentNullException(nameof(canvasElement));
        }

        public void SetMaxZoom(double maxZoom)
        {
            if (!double.IsFinite(maxZoom) || maxZoom < MinZoom)
            {
                throw new ArgumentOutOfRangeException(nameof(maxZoom));
            }

            _maxZoom = maxZoom;
        }

        public void ZoomAt(Point viewportPosition, double requestedScale)
        {
            if (!double.IsFinite(requestedScale))
            {
                return;
            }

            double oldScale = _scaleTransform.ScaleX;
            double newScale = Math.Clamp(requestedScale, MinZoom, _maxZoom);
            if (Math.Abs(newScale - oldScale) < double.Epsilon)
            {
                return;
            }

            double mapX = (_scrollViewer.HorizontalOffset + viewportPosition.X) / oldScale;
            double mapY = (_scrollViewer.VerticalOffset + viewportPosition.Y) / oldScale;
            _scaleTransform.ScaleX = newScale;
            _scaleTransform.ScaleY = newScale;
            _scrollViewer.UpdateLayout();

            double maxOffsetX = Math.Max(0, _scrollViewer.ExtentWidth - _scrollViewer.ViewportWidth);
            double maxOffsetY = Math.Max(0, _scrollViewer.ExtentHeight - _scrollViewer.ViewportHeight);
            _scrollViewer.ScrollToHorizontalOffset(Math.Clamp(mapX * newScale - viewportPosition.X, 0, maxOffsetX));
            _scrollViewer.ScrollToVerticalOffset(Math.Clamp(mapY * newScale - viewportPosition.Y, 0, maxOffsetY));
        }

        public void StartPan(Point startPosition, Point currentOffset)
        {
            _start = startPosition;
            _origin = currentOffset;
            _isPanning = true;
        }

        public void DoPan(Point currentPosition)
        {
            if (!_isPanning || _scrollViewer == null) return;
            double dx = currentPosition.X - _start.X;
            double dy = currentPosition.Y - _start.Y;
            _scrollViewer.ScrollToHorizontalOffset(_origin.X - dx);
            _scrollViewer.ScrollToVerticalOffset(_origin.Y - dy);
        }

        public void StopPan()
        {
            _isPanning = false;
        }

        public void CenterOn(double x, double y)
        {
            if (_scrollViewer == null || _scaleTransform == null) return;
            double scale = _scaleTransform.ScaleX;
            double targetOffsetX = (x * scale) - (_scrollViewer.ViewportWidth / 2);
            double targetOffsetY = (y * scale) - (_scrollViewer.ViewportHeight / 2);
            _scrollViewer.ScrollToHorizontalOffset(Math.Max(0, Math.Min(targetOffsetX, _scrollViewer.ExtentWidth)));
            _scrollViewer.ScrollToVerticalOffset(Math.Max(0, Math.Min(targetOffsetY, _scrollViewer.ExtentHeight)));
        }

        // Nota: El zoom y panning ya se manejan desde los eventos de MainWindow, 
        // pero mantenemos esta estructura para futuras implementaciones.
    }
}