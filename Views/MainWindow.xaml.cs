using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using AthenaTacticalMap.Models;
using AthenaTacticalMap.Services;

namespace AthenaTacticalMap.Views
{
    public partial class MainWindow : Window
    {
        private readonly SimuladorDatosArma _simuladorDatosArma = new();
        private readonly ServicioArma _servicioArma;
        private readonly Jugador _jugadorActual;
        private readonly GestorGrabacion _gestorGrabacion = new();
        private readonly MapManager _mapManager;
        private readonly MapViewportController _viewportController;
        private readonly PerfilUsuario _perfil;
        private readonly DispatcherTimer _timerGrabacion;
        private readonly DispatcherTimer _timerReproduccion;
        private readonly DispatcherTimer _viewportAnimationTimer;
        private readonly DispatcherTimer _viewportRefreshTimer;
        private readonly Stopwatch _viewportAnimationStopwatch = new();

        private GrabacionMision? _grabacionCargada;
        private string _rutaGrabacionActual = string.Empty;
        private Point _centroVistaDestino;
        private double _zoomInicio;
        private double _zoomDestino;
        private double _tiempoActualReplay = 0;

        private bool _panActivo = false;
        private bool _dockVisible = true;
        private bool _esModoGrabacion = false;
        private List<Jugador> _jugadoresActivos = new();
        private List<Jugador> _listaJugadoresActual = new();

        private const double MAP_SIZE = 2048;
        private const double SeparacionMinimaCuadriculaPixeles = 40;
        private static readonly double[] EspaciadosCuadricula = { 1000, 500, 200, 100, 50, 20 };
        private double _gridSize = 1000;
        private double _worldSize = 30720;
        private double _worldSizeAtGridRender = double.NaN;
        private readonly List<Line> _gridLines = new();
        private readonly List<(TextBlock Este, TextBlock Norte)> _gridLabels = new();
        private TiledMapViewer? _tiledMapViewer;
        private bool _datosArmaRealesRecibidos;
        private string _worldNameRecibido = string.Empty;
        private CancellationTokenSource? _descargaMapaCancellation;
        private string? _mapaDescargando;
        private string? _mapaDescargaFallida;

        public string NombreMapaActual => _mapManager.MapaActual;

        private bool _dibujandoLinea = false;
        private bool _lineaRecta = false;
        private Polyline? _lineaActual;
        private Polyline? _lineaActualHit;
        private Point _puntoInicioLinea;
        private readonly List<UIElement> _anotaciones = new();
        private UIElement? _anotacionHoverActual;
        private readonly List<TimelineAnnotation> _anotacionesTimeline = new();
        private readonly Dictionary<string, string> _coloresGrupo = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _radiosGrupo = new(StringComparer.Ordinal);

        private sealed record TimelineAnnotation(string RutaGrabacion, double Tiempo, string Nota);
        private sealed record MarkerAnnotationData(Point Position, string TipoMarcador, string Descripcion,
            string ColorHex, double Direccion, double Escala, bool IncluirTimestamp, string Canal);
        private sealed record ArmaPayload(string? WorldName, double? WorldSize, double? GridSize, List<JsonElement> Players);

        public MainWindow(PerfilUsuario perfil)
        {
            InitializeComponent();
            ListaGrupos.AddHandler(MenuItem.ClickEvent, new RoutedEventHandler(ListaGruposMenuItem_Click));
            AplicarTema("Sistema");
            _perfil = perfil;
            _mapManager = new MapManager();
            if (_mapManager.MapaActualDatos != null)
            {
                _worldSize = _mapManager.MapaActualDatos.TamañoMundo;
            }
            ControlesReproduccion.Visibility = Visibility.Collapsed;
            BarraTimeline.Visibility = Visibility.Collapsed;

            _viewportController = new MapViewportController(MapScrollViewer, MapScaleTransform, MapCanvas);
            ActualizarLimiteZoomMapa();
            _tiledMapViewer = new TiledMapViewer(MapaTilesCanvas, MapScrollViewer, MapScaleTransform,
                MAP_SIZE, MAP_SIZE, _mapManager);

            _timerGrabacion = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timerGrabacion.Tick += TimerGrabacion_Tick;

            _timerReproduccion = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _timerReproduccion.Tick += TimerReproduccion_Tick;

            _viewportAnimationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _viewportAnimationTimer.Tick += ViewportAnimation_Tick;
            _viewportRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            _viewportRefreshTimer.Tick += ViewportRefresh_Tick;
            Loaded += (_, _) =>
            {
                _tiledMapViewer?.Actualizar();
                _viewportRefreshTimer.Start();
            };

            if (!string.IsNullOrEmpty(_perfil.NombrePerfil))
                TxtAvatarInicial.Text = _perfil.NombrePerfil.Substring(0, 1).ToUpper();

            _jugadorActual = new Jugador { Id = "1", Nombre = _perfil.NombrePerfil, Rol = RolJugador.Capitan, GrupoId = "a1", Bando = "BLUFOR", PosX = 500, PosY = 500, TipoMarker = "b_inf" };
            _jugadoresActivos.Add(_jugadorActual);
            _listaJugadoresActual = _jugadoresActivos;
            AplicarFiltroBandos();

            DibujarLineasCuadricula();
            MapScrollViewer.ScrollChanged += (_, _) =>
            {
                ActualizarCuadriculaEnVista();
                _viewportRefreshTimer.Start();
            };
            MapScaleTransform.Changed += (_, _) =>
            {
                ActualizarCuadriculaEnVista();
                _viewportRefreshTimer.Start();
            };

            TxtConfigPerfil.Text = _perfil.NombrePerfil;
            TxtConfigCompania.Text = _perfil.NombreCompania;

            _simuladorDatosArma.DatosRecibidos += SimuladorDatosArma_DatosRecibidos;
            Closed += (_, _) =>
            {
                _simuladorDatosArma.Detener();
                _viewportAnimationTimer.Stop();
                _viewportRefreshTimer.Stop();
                _descargaMapaCancellation?.Cancel();
            };
            _simuladorDatosArma.Iniciar();

            _servicioArma = new ServicioArma();
            _servicioArma.DatosRecibidos += ServicioArma_DatosRecibidos;
            _servicioArma.ServidorIniciado += () =>
            {
                TextoMapa.Text = "🟡 Esperando conexión con Arma 3...";
                TextoMapa.Foreground = System.Windows.Media.Brushes.Gold;
            };
            _servicioArma.Iniciar();
            this.Closed += (s, e) => _servicioArma.Detener();
        }

        private void SimuladorDatosArma_DatosRecibidos(PaqueteDatosArma paquete)
        {
            if (_datosArmaRealesRecibidos)
            {
                return;
            }

            if (paquete.WorldSize > 0 && double.IsFinite(paquete.WorldSize) && _worldSize != paquete.WorldSize)
            {
                _worldSize = paquete.WorldSize;
                ActualizarCuadriculaDinamica();
            }

            _listaJugadoresActual = paquete.Jugadores;
            _jugadoresActivos = paquete.Jugadores;
            AplicarFiltroBandos();
        }

        // --- REPRODUCCI�N ---
        private void BtnModoGrabacion_Click(object sender, RoutedEventArgs e)
        {
            _esModoGrabacion = !_esModoGrabacion;
            _timerReproduccion.Stop();
            OcultarPaneles();

            if (_esModoGrabacion)
            {
                BarraGrabacion.Visibility = Visibility.Collapsed;
                PanelGrabaciones.Visibility = Visibility.Visible;
                ListaGrabaciones.Visibility = Visibility.Collapsed;
                BtnToggleListaGrabaciones.Content = "▼";
                BarraTimeline.Visibility = Visibility.Visible;
                ControlesReproduccion.Visibility = Visibility.Visible;
                CargarListaGrabaciones();
                ListaGrabaciones.SelectedItem = null;
                return;
            }

            PanelGrabaciones.Visibility = Visibility.Collapsed;
            ListaGrabaciones.Visibility = Visibility.Collapsed;
            BarraTimeline.Visibility = Visibility.Collapsed;
            ControlesReproduccion.Visibility = Visibility.Collapsed;
            BarraGrabacion.Visibility = Visibility.Visible;
        }

        private void BtnToggleListaGrabaciones_Click(object sender, RoutedEventArgs e)
        {
            bool mostrarLista = ListaGrabaciones.Visibility != Visibility.Visible;
            ListaGrabaciones.Visibility = mostrarLista ? Visibility.Visible : Visibility.Collapsed;
            BtnToggleListaGrabaciones.Content = mostrarLista ? "▲" : "▼";

            if (mostrarLista)
            {
                _timerReproduccion.Stop();
                CargarListaGrabaciones();
                ListaGrabaciones.SelectedItem = null;
            }

            if (_esModoGrabacion)
            {
                BarraGrabacion.Visibility = Visibility.Collapsed;
                BarraTimeline.Visibility = Visibility.Visible;
                ControlesReproduccion.Visibility = Visibility.Visible;
            }
        }

        private void CargarListaGrabaciones()
        {
            string carpeta = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AthenaTacticalMap", "Grabaciones");
            if (!Directory.Exists(carpeta)) Directory.CreateDirectory(carpeta);

            var archivos = Directory.GetFiles(carpeta, "*.json.br")
                                    .Select(f => new
                                    {
                                        RutaCompleta = f,
                                        NombreArchivo = System.IO.Path.GetFileNameWithoutExtension(
                                            System.IO.Path.GetFileNameWithoutExtension(f))
                                    })
                                    .OrderByDescending(f => f.NombreArchivo)
                                    .ToList();
            ListaGrabaciones.ItemsSource = archivos;
        }

        private void ListaGrabaciones_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            dynamic? seleccionado = ListaGrabaciones.SelectedItem;
            if (seleccionado == null) return;

            try
            {
                string ruta = (string)seleccionado.RutaCompleta;
                string json;

                if (ruta.EndsWith(".br", StringComparison.OrdinalIgnoreCase))
                {
                    using var archivo = File.OpenRead(ruta);
                    using var descompresor = new BrotliStream(archivo, CompressionMode.Decompress);
                    using var lector = new StreamReader(descompresor);
                    json = lector.ReadToEnd();
                }
                else
                {
                    json = File.ReadAllText(ruta);
                }

                _grabacionCargada = JsonSerializer.Deserialize<GrabacionMision>(json);

                if (_grabacionCargada != null)
                {
                    _rutaGrabacionActual = ruta;
                    _tiempoActualReplay = 0;
                    SliderTiempo.Maximum = _grabacionCargada.DuracionSegundos;
                    SliderTiempo.Value = 0;
                    TxtInfoTiempo.Text = $"Tiempo: 00:00 / {TimeSpan.FromSeconds(_grabacionCargada.DuracionSegundos):mm\\:ss}";
                    DibujarAnotacionesTimeline();
                    ActualizarFrameReplay(0);
                    ListaGrabaciones.Visibility = Visibility.Collapsed;
                    BtnToggleListaGrabaciones.Content = "▼";
                    PanelGrabaciones.Visibility = Visibility.Visible;
                    BarraGrabacion.Visibility = Visibility.Collapsed;
                    BarraTimeline.Visibility = Visibility.Visible;
                    ControlesReproduccion.Visibility = Visibility.Visible;
                }
            }
            catch { MessageBox.Show("Error al leer el archivo de grabaci�n."); }
        }

        private void BtnPlay_Click(object sender, RoutedEventArgs e)
        {
            if (_grabacionCargada != null) _timerReproduccion.Start();
        }

        private void BtnPausa_Click(object sender, RoutedEventArgs e)
        {
            _timerReproduccion.Stop();
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e)
        {
            _timerReproduccion.Stop();
            _tiempoActualReplay = 0;
            SliderTiempo.Value = 0;
        }

        private void SliderTiempo_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _tiempoActualReplay = e.NewValue;
            TxtInfoTiempo.Text = $"Tiempo: {TimeSpan.FromSeconds(_tiempoActualReplay):mm\\:ss} / {TimeSpan.FromSeconds(SliderTiempo.Maximum):mm\\:ss}";
            ActualizarFrameReplay(_tiempoActualReplay);
        }

        private void TimerReproduccion_Tick(object? sender, EventArgs e)
        {
            if (_grabacionCargada == null) return;

            _tiempoActualReplay += 0.05;
            if (_tiempoActualReplay >= _grabacionCargada.DuracionSegundos)
            {
                _tiempoActualReplay = _grabacionCargada.DuracionSegundos;
                _timerReproduccion.Stop();
            }
            SliderTiempo.Value = _tiempoActualReplay;
        }

        private void ActualizarFrameReplay(double tiempo)
        {
            if (_grabacionCargada == null) return;

            var snapshotsEnTiempo = _grabacionCargada.Snapshots
                .Where(s => s.Timestamp <= tiempo)
                .GroupBy(s => s.Id)
                .Select(g => g.OrderByDescending(s => s.Timestamp).First())
                .ToList();

            _listaJugadoresActual = snapshotsEnTiempo.Select(s => new Jugador
            {
                Id = s.Id,
                Nombre = s.Nombre,
                Bando = s.Bando,
                PosX = s.PosX,
                PosY = s.PosY,
                EstaVivo = s.EstaVivo,
                TipoMarker = s.Bando == "BLUFOR" ? "b_inf" : "o_inf"
            }).ToList();

            AplicarFiltroBandos();
        }

        private void FiltroBando_Changed(object sender, RoutedEventArgs e)
        {
            AplicarFiltroBandos();
        }

        private void ListaJugadores_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ListaJugadores.SelectedItem is Jugador jugador)
            {
                CentrarVistaEnJugador(jugador);
            }
        }

        private void ListaGrupos_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ListaGrupos.SelectedItem is Grupo grupo)
            {
                CentrarVistaEnGrupo(grupo);
            }
        }

        private void ListaGruposMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is not MenuItem menuItem)
            {
                return;
            }

            if (Equals(menuItem.Header, "Cambiar Color"))
            {
                GrupoCambiarColor_Click(menuItem, e);
            }
            else if (Equals(menuItem.Header, "Editar Radio"))
            {
                GrupoEditarRadio_Click(menuItem, e);
            }
        }

        private void CentrarVistaEnJugador(Jugador jugador)
        {
            ArgumentNullException.ThrowIfNull(jugador);
            AnimarVistaAlCentro(new Point(jugador.PosX, jugador.PosY), 1.5);
        }

        private void CentrarVistaEnGrupo(Grupo grupo)
        {
            ArgumentNullException.ThrowIfNull(grupo);

            var jugadoresGrupo = _listaJugadoresActual
                .Where(jugador => jugador.GrupoId == grupo.Id)
                .ToList();
            var lider = jugadoresGrupo.FirstOrDefault(jugador => jugador.Id == grupo.LiderId)
                ?? jugadoresGrupo.FirstOrDefault(jugador => jugador.Rol == RolJugador.Lider);
            if (lider == null)
            {
                return;
            }

            double metrosPorPixel = _worldSize / MAP_SIZE;
            var jugadoresCercanos = jugadoresGrupo
                .Where(jugador => Math.Sqrt(
                    Math.Pow((jugador.PosX - lider.PosX) * metrosPorPixel, 2) +
                    Math.Pow((jugador.PosY - lider.PosY) * metrosPorPixel, 2)) < 500)
                .ToList();
            if (jugadoresCercanos.Count == 0)
            {
                return;
            }

            double minimoX = jugadoresCercanos.Min(jugador => jugador.PosX);
            double maximoX = jugadoresCercanos.Max(jugador => jugador.PosX);
            double minimoY = jugadoresCercanos.Min(jugador => jugador.PosY);
            double maximoY = jugadoresCercanos.Max(jugador => jugador.PosY);
            double ancho = Math.Max(maximoX - minimoX, 1);
            double alto = Math.Max(maximoY - minimoY, 1);
            double escalaX = MapScrollViewer.ViewportWidth / ancho;
            double escalaY = MapScrollViewer.ViewportHeight / alto;
            double escalaFinal = Math.Clamp(Math.Min(escalaX, escalaY) * 0.9,
                MapViewportController.MinZoom, _viewportController.MaxZoom);

            AnimarVistaAlCentro(new Point((minimoX + maximoX) / 2, (minimoY + maximoY) / 2), escalaFinal);
        }

        private void AnimarVistaAlCentro(Point centro, double escala)
        {
            _viewportAnimationTimer.Stop();
            _zoomInicio = MapScaleTransform.ScaleX;
            _zoomDestino = Math.Clamp(escala, MapViewportController.MinZoom, _viewportController.MaxZoom);
            _centroVistaDestino = centro;
            _viewportAnimationStopwatch.Restart();
            _viewportAnimationTimer.Start();
        }

        private void ViewportAnimation_Tick(object? sender, EventArgs e)
        {
            const double duracionSegundos = 0.35;
            double progreso = Math.Clamp(_viewportAnimationStopwatch.Elapsed.TotalSeconds / duracionSegundos, 0, 1);
            double progresoSuave = 1 - Math.Pow(1 - progreso, 3);
            double escala = _zoomInicio + (_zoomDestino - _zoomInicio) * progresoSuave;

            MapScaleTransform.ScaleX = escala;
            MapScaleTransform.ScaleY = escala;
            ActualizarCuadriculaDinamica();
            MapScrollViewer.UpdateLayout();

            double offsetX = _centroVistaDestino.X * escala - MapScrollViewer.ViewportWidth / 2;
            double offsetY = _centroVistaDestino.Y * escala - MapScrollViewer.ViewportHeight / 2;
            double maxOffsetX = Math.Max(0, MapScrollViewer.ExtentWidth - MapScrollViewer.ViewportWidth);
            double maxOffsetY = Math.Max(0, MapScrollViewer.ExtentHeight - MapScrollViewer.ViewportHeight);
            MapScrollViewer.ScrollToHorizontalOffset(Math.Clamp(offsetX, 0, maxOffsetX));
            MapScrollViewer.ScrollToVerticalOffset(Math.Clamp(offsetY, 0, maxOffsetY));

            if (progreso >= 1)
            {
                _viewportAnimationTimer.Stop();
                _viewportAnimationStopwatch.Stop();
            }
        }

        private void AplicarFiltroBandos()
        {
            if (MapaUnidades == null || CheckBlufor == null || CheckOpfor == null || CheckIndfor == null || CheckCiv == null)
            {
                return;
            }

            var bandosHabilitados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (CheckBlufor.IsChecked == true) bandosHabilitados.Add("BLUFOR");
            if (CheckOpfor.IsChecked == true) bandosHabilitados.Add("OPFOR");
            if (CheckIndfor.IsChecked == true) bandosHabilitados.Add("INDFOR");
            if (CheckCiv.IsChecked == true) bandosHabilitados.Add("CIV");

            var jugadoresFiltrados = _listaJugadoresActual
                .Where(jugador => bandosHabilitados.Contains(jugador.Bando))
                .ToList();
            foreach (var jugador in jugadoresFiltrados)
            {
                if (_coloresGrupo.TryGetValue(jugador.GrupoId, out string? colorGrupo))
                {
                    jugador.ColorMarcador = colorGrupo;
                    jugador.TieneColorMarcador = true;
                }
                else
                {
                    jugador.ColorMarcador = string.Empty;
                    jugador.TieneColorMarcador = false;
                }
            }

            MapaUnidades.ItemsSource = jugadoresFiltrados;
            ListaJugadores.ItemsSource = jugadoresFiltrados;
            ListaGrupos.ItemsSource = jugadoresFiltrados
                .Where(jugador => !string.IsNullOrWhiteSpace(jugador.GrupoId))
                .GroupBy(jugador => jugador.GrupoId)
                .Select(grupo => new Grupo
                {
                    Id = grupo.Key,
                    Nombre = grupo.Key,
                    NombreEscuadron = grupo.Key,
                    Bando = grupo.First().Bando,
                    LiderId = grupo.FirstOrDefault(jugador => jugador.Rol == RolJugador.Lider)?.Id ?? string.Empty,
                    Radio = _radiosGrupo.TryGetValue(grupo.Key, out string? radio) ? radio : string.Empty,
                    Color = _coloresGrupo.TryGetValue(grupo.Key, out string? color) ? color : string.Empty,
                    NumeroPersonas = grupo.Count()
                })
                .ToList();
        }

        private void GrupoCambiarColor_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement elemento ||
                (elemento.Tag as Grupo ?? elemento.DataContext as Grupo) is not Grupo grupo)
            {
                return;
            }

            var selector = new ColorPickerDialog { Owner = this };
            if (selector.ShowDialog() != true)
            {
                return;
            }

            grupo.Color = selector.SelectedColor;
            _coloresGrupo[grupo.Id] = grupo.Color;
            AplicarFiltroBandos();
        }

        private void GrupoEditarRadio_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement elemento ||
                (elemento.Tag as Grupo ?? elemento.DataContext as Grupo) is not Grupo grupo)
            {
                return;
            }

            string radio = Microsoft.VisualBasic.Interaction.InputBox(
                "Introduce la radio del grupo:", "Editar Radio", grupo.Radio);
            if (string.IsNullOrWhiteSpace(radio))
            {
                return;
            }

            grupo.Radio = radio.Trim();
            _radiosGrupo[grupo.Id] = grupo.Radio;
            ListaGrupos.Items.Refresh();
        }

        private ContextMenu CrearMenuContextualAnotacion(UIElement elemento)
        {
            Brush fondo = Application.Current.TryFindResource("PanelBackground") as Brush ?? Brushes.DimGray;
            Brush texto = Application.Current.TryFindResource("TextPrimary") as Brush ?? Brushes.White;
            Brush borde = Application.Current.TryFindResource("BorderColor") as Brush ?? Brushes.Gray;
            var menu = new ContextMenu
            {
                PlacementTarget = elemento,
                Background = fondo,
                Foreground = texto,
                BorderBrush = borde,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4)
            };

            if (elemento is Polyline linea)
            {
                var controles = new StackPanel { MinWidth = 160, Margin = new Thickness(6) };
                controles.Children.Add(new TextBlock
                {
                    Text = "Color de línea",
                    Foreground = texto,
                    Margin = new Thickness(0, 0, 0, 5)
                });

                var colores = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
                colores.Children.Add(CrearBotonColorLinea(linea, Brushes.Yellow, "Amarillo"));
                colores.Children.Add(CrearBotonColorLinea(linea, Brushes.Black, "Negro"));
                colores.Children.Add(CrearBotonColorLinea(linea, Brushes.Blue, "Azul"));
                colores.Children.Add(CrearBotonColorLinea(linea, Brushes.Red, "Rojo"));
                controles.Children.Add(colores);

                controles.Children.Add(new TextBlock
                {
                    Text = "Grosor",
                    Foreground = texto,
                    Margin = new Thickness(0, 0, 0, 2)
                });
                var slider = new Slider
                {
                    Minimum = 0.5,
                    Maximum = 12,
                    Value = Math.Clamp(linea.StrokeThickness, 0.5, 12),
                    TickFrequency = 0.5,
                    IsSnapToTickEnabled = false,
                    Tag = linea,
                    Foreground = texto,
                    Margin = new Thickness(0, 0, 0, 8)
                };
                slider.ValueChanged += LineaGrosorSlider_ValueChanged;
                controles.Children.Add(slider);

                var eliminarLinea = new Button
                {
                    Content = "×  Eliminar línea",
                    Tag = linea,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(8, 5, 8, 5),
                    Background = new SolidColorBrush(Color.FromRgb(150, 35, 35)),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand
                };
                eliminarLinea.Click += LineaEliminarButton_Click;
                controles.Children.Add(eliminarLinea);
                menu.Items.Add(new Border { Background = fondo, Child = controles });
                return menu;
            }

            var estiloMenu = new Style(typeof(MenuItem));
            estiloMenu.Setters.Add(new Setter(Control.ForegroundProperty, texto));
            estiloMenu.Setters.Add(new Setter(Control.BackgroundProperty, fondo));
            estiloMenu.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 6, 18, 6)));
            var resaltado = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            resaltado.Setters.Add(new Setter(Control.BackgroundProperty,
                Application.Current.TryFindResource("Accent") as Brush ?? Brushes.DarkOliveGreen));
            resaltado.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
            estiloMenu.Triggers.Add(resaltado);
            menu.Resources.Add(typeof(MenuItem), estiloMenu);

            if (elemento is Grid)
            {
                var editar = new MenuItem { Header = "Editar marcador", Tag = elemento };
                editar.Click += MarcadorEditarMenu_Click;
                menu.Items.Add(editar);
                var eliminarMarcador = new MenuItem { Header = "Eliminar marcador", Tag = elemento };
                eliminarMarcador.Click += AnotacionEliminar_Click;
                menu.Items.Add(eliminarMarcador);
            }
            return menu;
        }

        private static Button CrearBotonColorLinea(Polyline linea, Brush color, string nombre)
        {
            var boton = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(0),
                Background = color,
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(1),
                ToolTip = nombre,
                Tag = linea,
                Cursor = Cursors.Hand
            };
            boton.Click += (_, _) => linea.Stroke = color;
            return boton;
        }

        private void LineaGrosorSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (sender is Slider { Tag: Polyline linea } slider)
            {
                linea.StrokeThickness = slider.Value;
                if (linea.Tag is Polyline hitTarget)
                {
                    hitTarget.StrokeThickness = Math.Max(16, slider.Value + 14);
                }
            }
        }

        private void LineaEliminarButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: Polyline linea })
            {
                EliminarAnotacion(linea);
            }
        }

        private static FrameworkElement? ObtenerAnotacionMenuTarget(object sender)
        {
            return (sender as MenuItem)?.Tag as FrameworkElement;
        }

        private void AnotacionEliminar_Click(object sender, RoutedEventArgs e)
        {
            if (ObtenerAnotacionMenuTarget(sender) is UIElement elemento)
            {
                EliminarAnotacion(elemento);
            }
        }

        private void EliminarAnotacion(UIElement elemento)
        {
            if (VisualTreeHelper.GetParent(elemento) is not Panel panel)
            {
                return;
            }

            if (elemento is Polyline linea && linea.Tag is Polyline hitTarget)
            {
                panel.Children.Remove(hitTarget);
            }
            panel.Children.Remove(elemento);
            _anotaciones.Remove(elemento);
        }

        private void AnotacionCambiarGrosor_Click(object sender, RoutedEventArgs e)
        {
            if (ObtenerAnotacionMenuTarget(sender) is not Polyline linea)
            {
                return;
            }

            string valor = Microsoft.VisualBasic.Interaction.InputBox(
                "Introduce el grosor de la línea (0.5 a 25):", "Cambiar Grosor", linea.StrokeThickness.ToString("0.##"));
            if (string.IsNullOrWhiteSpace(valor))
            {
                return;
            }

            if (!double.TryParse(valor, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.CurrentCulture, out double grosor) ||
                !double.IsFinite(grosor) || grosor < 0.5 || grosor > 25)
            {
                MessageBox.Show(this, "El grosor debe ser un número entre 0.5 y 25.", "Cambiar Grosor",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            linea.StrokeThickness = grosor;
        }

        private void AnotacionCambiarColor_Click(object sender, RoutedEventArgs e)
        {
            if (ObtenerAnotacionMenuTarget(sender) is not FrameworkElement elemento)
            {
                return;
            }

            var selector = new ColorPickerDialog { Owner = this };
            if (selector.ShowDialog() != true)
            {
                return;
            }

            var color = (Color)ColorConverter.ConvertFromString(selector.SelectedColor)!;
            if (elemento is Shape forma)
            {
                forma.Stroke = new SolidColorBrush(color);
                if (forma is Ellipse)
                {
                    forma.Fill = new SolidColorBrush(color);
                }
            }
            else if (elemento is Grid marcador)
            {
                var indicador = marcador.Children.OfType<Ellipse>().FirstOrDefault();
                if (indicador != null)
                {
                    indicador.Fill = new SolidColorBrush(color);
                }
                if (marcador.Tag is MarkerAnnotationData datos)
                {
                    marcador.Tag = datos with { ColorHex = selector.SelectedColor };
                }
            }
        }

        private void AnotacionEditar_Click(object sender, RoutedEventArgs e)
        {
            if (ObtenerAnotacionMenuTarget(sender) is not Grid marcador)
            {
                return;
            }

            string? descripcionActual = marcador.Children.OfType<TextBlock>().FirstOrDefault()?.Text;
            string nuevaDescripcion = Microsoft.VisualBasic.Interaction.InputBox(
                "Descripción del marcador:", "Editar descripción", descripcionActual ?? string.Empty);
            if (string.IsNullOrWhiteSpace(nuevaDescripcion))
            {
                return;
            }

            if (marcador.Tag is MarkerAnnotationData datos)
            {
                marcador.Tag = datos with { Descripcion = nuevaDescripcion, IncluirTimestamp = false };
            }
            foreach (var hijo in marcador.Children.OfType<FrameworkElement>())
            {
                hijo.Tag = nuevaDescripcion;
            }
            var texto = marcador.Children.OfType<TextBlock>().FirstOrDefault();
            if (texto != null)
            {
                texto.Text = nuevaDescripcion;
            }
        }

        private void AgregarAnotacionTimeline_Click(object sender, RoutedEventArgs e)
        {
            if (_grabacionCargada == null)
            {
                MessageBox.Show(this, "Carga una grabación antes de añadir anotaciones.", "Añadir Anotación",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string nota = Microsoft.VisualBasic.Interaction.InputBox(
                "Texto de la anotación:", "Añadir Anotación", string.Empty);
            if (string.IsNullOrWhiteSpace(nota))
            {
                return;
            }

            _anotacionesTimeline.Add(new TimelineAnnotation(_rutaGrabacionActual, SliderTiempo.Value, nota.Trim()));
            DibujarAnotacionesTimeline();
        }

        private void TimelineAnnotationsCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            DibujarAnotacionesTimeline();
        }

        private void DibujarAnotacionesTimeline()
        {
            if (TimelineAnnotationsCanvas == null || SliderTiempo.Maximum <= 0)
            {
                return;
            }

            TimelineAnnotationsCanvas.Children.Clear();
            Track? track = BuscarVisualDescendiente<Track>(SliderTiempo);
            double posicionInicio = 8;
            double anchoUtil = Math.Max(0, TimelineAnnotationsCanvas.ActualWidth - 16);
            double anchoThumb = 0;
            if (track?.Thumb != null && track.ActualWidth > 0)
            {
                posicionInicio = track.TransformToVisual(TimelineAnnotationsCanvas).Transform(new Point(0, 0)).X + track.Thumb.ActualWidth / 2;
                anchoThumb = track.Thumb.ActualWidth;
                anchoUtil = Math.Max(0, track.ActualWidth - anchoThumb);
            }

            foreach (var anotacion in _anotacionesTimeline.Where(anotacion =>
                         string.Equals(anotacion.RutaGrabacion, _rutaGrabacionActual, StringComparison.OrdinalIgnoreCase)))
            {
                double proporcion = Math.Clamp(
                    (anotacion.Tiempo - SliderTiempo.Minimum) / (SliderTiempo.Maximum - SliderTiempo.Minimum), 0, 1);
                var marca = new Ellipse
                {
                    Width = 10,
                    Height = 10,
                    Fill = Brushes.Orange,
                    Stroke = Brushes.White,
                    StrokeThickness = 1,
                    Cursor = Cursors.Hand,
                    ToolTip = $"{TimeSpan.FromSeconds(anotacion.Tiempo):mm\\:ss} — {anotacion.Nota}",
                    Tag = anotacion
                };
                marca.MouseLeftButtonDown += AnotacionTimeline_Click;
                Canvas.SetLeft(marca, posicionInicio + proporcion * anchoUtil - marca.Width / 2);
                Canvas.SetTop(marca, Math.Max(0, (TimelineAnnotationsCanvas.ActualHeight - marca.Height) / 2));
                TimelineAnnotationsCanvas.Children.Add(marca);
            }
        }

        private static T? BuscarVisualDescendiente<T>(DependencyObject elemento) where T : DependencyObject
        {
            for (int indice = 0; indice < VisualTreeHelper.GetChildrenCount(elemento); indice++)
            {
                DependencyObject hijo = VisualTreeHelper.GetChild(elemento, indice);
                if (hijo is T resultado)
                {
                    return resultado;
                }

                T? descendiente = BuscarVisualDescendiente<T>(hijo);
                if (descendiente != null)
                {
                    return descendiente;
                }
            }

            return null;
        }

        private void AnotacionTimeline_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is Ellipse { Tag: TimelineAnnotation anotacion })
            {
                SliderTiempo.Value = Math.Clamp(anotacion.Tiempo, SliderTiempo.Minimum, SliderTiempo.Maximum);
                e.Handled = true;
            }
        }

        // --- RESTO DE M�TODOS ---
        private void BtnConfiguracion_Click(object sender, RoutedEventArgs e)
        {
            BarraSuperior.Visibility = Visibility.Collapsed;
            ContenedorMapa.Visibility = Visibility.Collapsed;
            PanelConfiguracion.Visibility = Visibility.Visible;
            BtnConfigPerfil_Click(this, new RoutedEventArgs());
        }

        private void BtnVolverConfig_Click(object sender, RoutedEventArgs e)
        {
            PanelConfiguracion.Visibility = Visibility.Collapsed;
            BarraSuperior.Visibility = Visibility.Visible;
            ContenedorMapa.Visibility = Visibility.Visible;
        }

        private void BtnConfigPerfil_Click(object sender, RoutedEventArgs e)
        {
            VistaConfigPerfil.Visibility = Visibility.Visible;
            VistaConfigGrabaciones.Visibility = Visibility.Collapsed;
            VistaConfigMapas.Visibility = Visibility.Collapsed;
            VistaConfigApariencia.Visibility = Visibility.Collapsed;
        }

        private void BtnConfigGrabaciones_Click(object sender, RoutedEventArgs e)
        {
            VistaConfigPerfil.Visibility = Visibility.Collapsed;
            VistaConfigGrabaciones.Visibility = Visibility.Visible;
            VistaConfigMapas.Visibility = Visibility.Collapsed;
            VistaConfigApariencia.Visibility = Visibility.Collapsed;
            CargarListaGestionGrabaciones();
        }

        private void BtnConfigMapas_Click(object sender, RoutedEventArgs e)
        {
            VistaConfigPerfil.Visibility = Visibility.Collapsed;
            VistaConfigGrabaciones.Visibility = Visibility.Collapsed;
            VistaConfigMapas.Visibility = Visibility.Visible;
            VistaConfigApariencia.Visibility = Visibility.Collapsed;
            ActualizarListaConfigMapas();
        }

        private void BtnAplicarMapa_Click(object sender, RoutedEventArgs e)
        {
            if (ListaConfigMapas.SelectedItem is not string nombreMapa)
            {
                MessageBox.Show(this, "Selecciona un mapa de la lista.", "Gestión de Mapas", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                _tiledMapViewer?.CambiarMapa(nombreMapa);
                _worldSize = _mapManager.MapaActualDatos?.TamañoMundo ?? _worldSize;
                RedibujarCuadricula(_gridSize);
                ActualizarListaConfigMapas();
            }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is UnauthorizedAccessException)
            {
                MessageBox.Show(this, $"No se pudo cargar el mapa: {ex.Message}", "Gestión de Mapas", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ActualizarListaConfigMapas()
        {
            _mapManager.ActualizarMapasDisponibles();
            ListaConfigMapas.ItemsSource = null;
            ListaConfigMapas.ItemsSource = _mapManager.MapasDisponibles;
            TxtMapaConfigActual.Text = string.IsNullOrWhiteSpace(_mapManager.MapaActual)
                ? "Mapa actual: ninguno"
                : $"Mapa actual: {_mapManager.MapaActual}";
        }

        private void BtnEliminarMapa_Click(object sender, RoutedEventArgs e)
        {
            if (ListaConfigMapas.SelectedItem is not string nombreMapa)
            {
                MessageBox.Show(this, "Selecciona un mapa de la lista.", "Gestión de Mapas", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            MessageBoxResult confirmacion = MessageBox.Show(this,
                $"¿Eliminar '{nombreMapa}' y todos sus tiles de la caché local? Esta acción no se puede deshacer.",
                "Eliminar mapa", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirmacion != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                _mapManager.EliminarMapa(nombreMapa);
                if (string.Equals(_worldNameRecibido, nombreMapa, StringComparison.OrdinalIgnoreCase))
                {
                    _mapaDescargaFallida = nombreMapa;
                }

                if (_mapManager.MapaActualDatos == null)
                {
                    _worldSize = 30720;
                    ActualizarLimiteZoomMapa();
                    RedibujarCuadricula(_gridSize);
                    TextoMapa.Text = $"Mapa '{nombreMapa}' eliminado de la caché local.";
                    TextoMapa.Foreground = Brushes.Gold;
                }

                ActualizarListaConfigMapas();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                AppLogger.Error($"No se pudo eliminar la caché del mapa '{nombreMapa}'.", ex);
                MessageBox.Show(this, $"No se pudo eliminar el mapa: {ex.Message}",
                    "Error al eliminar mapa", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void RestaurarEstadoConexionArma()
        {
            if (_datosArmaRealesRecibidos)
            {
                TextoMapa.Text = $"🟢 Conectado a Arma 3 · {NombreMapaActual} · {_jugadoresActivos.Count} jugadores";
                TextoMapa.Foreground = Brushes.LightGreen;
            }
            else
            {
                TextoMapa.Text = "🟡 Esperando conexión con Arma 3...";
                TextoMapa.Foreground = Brushes.Gold;
            }
        }

        private void BtnConfigApariencia_Click(object sender, RoutedEventArgs e)
        {
            VistaConfigPerfil.Visibility = Visibility.Collapsed;
            VistaConfigGrabaciones.Visibility = Visibility.Collapsed;
            VistaConfigMapas.Visibility = Visibility.Collapsed;
            VistaConfigApariencia.Visibility = Visibility.Visible;
        }

        private void BtnCerrarSesion_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(
                    "¿Estás seguro de que quieres cerrar sesión?",
                    "Cerrar Sesión",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            string rutaPerfil = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "AthenaTacticalMap",
                "perfil.json");
            File.Delete(rutaPerfil);

            new VentanaInicio().Show();
            Close();
        }

        private void Tema_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton radio || radio.IsChecked != true)
            {
                return;
            }

            AplicarTema(radio.Name switch
            {
                "RadioClaro" => "Claro",
                "RadioOscuro" => "Oscuro",
                "RadioSistema" => "Sistema",
                _ => throw new ArgumentException("El control de tema no es válido.", nameof(sender))
            });
        }

        private void AplicarTema(string tema)
        {
            bool usarTemaClaro = tema switch
            {
                "Claro" => true,
                "Oscuro" => false,
                "Sistema" => SistemaUsaTemaClaro(),
                _ => throw new ArgumentOutOfRangeException(nameof(tema), tema, "Tema desconocido.")
            };

            string nombreDiccionario = usarTemaClaro ? "LightTheme.xaml" : "DarkTheme.xaml";
            var diccionarios = Application.Current.Resources.MergedDictionaries;
            for (int i = diccionarios.Count - 1; i >= 0; i--)
            {
                string? origen = diccionarios[i].Source?.OriginalString;
                if (origen?.EndsWith("Themes/LightTheme.xaml", StringComparison.OrdinalIgnoreCase) == true ||
                    origen?.EndsWith("Themes/DarkTheme.xaml", StringComparison.OrdinalIgnoreCase) == true)
                {
                    diccionarios.RemoveAt(i);
                }
            }

            diccionarios.Add(new ResourceDictionary
            {
                Source = new Uri($"/Themes/{nombreDiccionario}", UriKind.Relative)
            });
        }

        private static bool SistemaUsaTemaClaro()
        {
            using RegistryKey? personalizacion = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? valor = personalizacion?.GetValue("AppsUseLightTheme");
            return valor is not int appsUseLightTheme || appsUseLightTheme != 0;
        }


        private void CargarListaGestionGrabaciones()
        {
            string carpeta = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AthenaTacticalMap", "Grabaciones");
            if (!Directory.Exists(carpeta)) return;

            var archivos = Directory.GetFiles(carpeta, "*.json.br")
                                    .Select(f => new
                                    {
                                        RutaCompleta = f,
                                        NombreArchivo = System.IO.Path.GetFileNameWithoutExtension(
                                            System.IO.Path.GetFileNameWithoutExtension(f))
                                    }).ToList();
            ListaConfigGrabaciones.ItemsSource = archivos;
        }

        private void BtnEliminarGrabaciones_Click(object sender, RoutedEventArgs e)
        {
            var seleccionados = ListaConfigGrabaciones.SelectedItems.Cast<dynamic>().ToList();
            if (seleccionados.Count == 0) return;
            if (MessageBox.Show($"�Eliminar {seleccionados.Count} grabaciones?", "Confirmar", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                foreach (var item in seleccionados) { try { File.Delete((string)item.RutaCompleta); } catch { } }
                CargarListaGestionGrabaciones();
            }
        }

        private void DibujarLineasCuadricula()
        {
            RedibujarCuadricula(_gridSize);
        }

        private void RedibujarCuadricula(double gridSize)
        {
            if (gridSize <= 0 || !double.IsFinite(gridSize) || _worldSize <= 0 || !double.IsFinite(_worldSize))
            {
                return;
            }

            _gridSize = gridSize;
            _worldSizeAtGridRender = _worldSize;
            ActualizarLineasCuadriculaVisibles();
            TxtEscala.Text = $"Grid: {FormatearDistancia(gridSize)} | Mundo: {FormatearDistancia(_worldSize)}";
            ActualizarEtiquetasCuadricula();
        }

        private void ViewportRefresh_Tick(object? sender, EventArgs e)
        {
            _viewportRefreshTimer.Stop();
            _tiledMapViewer?.Actualizar();
        }

        private void ActualizarCuadriculaEnVista()
        {
            ActualizarCuadriculaDinamica();
            ActualizarLineasCuadriculaVisibles();
            ActualizarEtiquetasCuadricula();
        }

        private void ActualizarCuadriculaDinamica()
        {
            if (_worldSize <= 0 || !double.IsFinite(_worldSize) || MapScaleTransform.ScaleX <= 0)
            {
                return;
            }

            double metrosPorPixel = _worldSize / (MAP_SIZE * MapScaleTransform.ScaleX);
            double distanciaObjetivo = metrosPorPixel * SeparacionMinimaCuadriculaPixeles;
            double nuevoEspaciado = CalcularEspaciadoLegible(distanciaObjetivo);
            if (Math.Abs(nuevoEspaciado - _gridSize) >= 0.001 ||
                Math.Abs(_worldSizeAtGridRender - _worldSize) >= 0.001)
            {
                RedibujarCuadricula(nuevoEspaciado);
            }
        }

        private void ActualizarLineasCuadriculaVisibles()
        {
            double scale = MapScaleTransform.ScaleX;
            double gridSpacing = _gridSize / _worldSize * MAP_SIZE;
            if (_worldSize <= 0 || gridSpacing <= 0 || !double.IsFinite(gridSpacing) ||
                !double.IsFinite(scale) || scale <= 0 || MapScrollViewer.ViewportWidth <= 0 || MapScrollViewer.ViewportHeight <= 0)
            {
                return;
            }

            double minX = Math.Clamp(MapScrollViewer.HorizontalOffset / scale, 0, MAP_SIZE);
            double minY = Math.Clamp(MapScrollViewer.VerticalOffset / scale, 0, MAP_SIZE);
            double maxX = Math.Clamp((MapScrollViewer.HorizontalOffset + MapScrollViewer.ViewportWidth) / scale, 0, MAP_SIZE);
            double maxY = Math.Clamp((MapScrollViewer.VerticalOffset + MapScrollViewer.ViewportHeight) / scale, 0, MAP_SIZE);
            int maxGridIndex = (int)Math.Floor(_worldSize / _gridSize);
            int firstX = Math.Max(0, (int)Math.Ceiling(CanvasToWorldMeters(minX, isNorthing: false) / _gridSize));
            int lastX = Math.Min(maxGridIndex, (int)Math.Floor(CanvasToWorldMeters(maxX, isNorthing: false) / _gridSize));
            int firstNorthing = Math.Max(0, (int)Math.Ceiling(CanvasToWorldMeters(maxY, isNorthing: true) / _gridSize));
            int lastNorthing = Math.Min(maxGridIndex, (int)Math.Floor(CanvasToWorldMeters(minY, isNorthing: true) / _gridSize));
            int countX = Math.Max(0, lastX - firstX + 1);
            int countNorthing = Math.Max(0, lastNorthing - firstNorthing + 1);
            int visibleLineCount = countX + countNorthing;
            var brush = new SolidColorBrush(Color.FromRgb(190, 200, 210));

            while (_gridLines.Count < visibleLineCount)
            {
                var line = new Line
                {
                    Stroke = brush,
                    IsHitTestVisible = false
                };
                _gridLines.Add(line);
                GridOverlay.Children.Add(line);
            }

            for (int index = 0; index < _gridLines.Count; index++)
            {
                Line line = _gridLines[index];
                if (index < countX)
                {
                    double x = WorldMetersToCanvas((firstX + index) * _gridSize, isNorthing: false);
                    line.X1 = x;
                    line.X2 = x;
                    line.Y1 = minY;
                    line.Y2 = maxY;
                    AplicarEstiloLineaCuadricula(line, firstX + index, scale);
                    line.Visibility = Visibility.Visible;
                }
                else if (index < visibleLineCount)
                {
                    int northingIndex = firstNorthing + index - countX;
                    double y = WorldMetersToCanvas(northingIndex * _gridSize, isNorthing: true);
                    line.X1 = minX;
                    line.X2 = maxX;
                    line.Y1 = y;
                    line.Y2 = y;
                    AplicarEstiloLineaCuadricula(line, northingIndex, scale);
                    line.Visibility = Visibility.Visible;
                }
                else
                {
                    line.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void AplicarEstiloLineaCuadricula(Line line, int gridIndex, double scale)
        {
            double metrosDesdeOrigen = gridIndex * _gridSize;
            bool esLineaPrincipal = Math.Abs(metrosDesdeOrigen % 1000) < 0.001;
            bool esLineaSecundaria = Math.Abs(metrosDesdeOrigen % 500) < 0.001;
            line.StrokeThickness = (esLineaPrincipal ? 0.8 : esLineaSecundaria ? 0.6 : 0.4) / scale;
            line.Opacity = esLineaPrincipal ? 0.32 : esLineaSecundaria ? 0.20 : 0.12;
        }

        private static double CalcularEspaciadoLegible(double distanciaObjetivo)
        {
            if (!double.IsFinite(distanciaObjetivo) || distanciaObjetivo <= 0)
            {
                return EspaciadosCuadricula[0];
            }

            for (int index = EspaciadosCuadricula.Length - 1; index >= 0; index--)
            {
                if (EspaciadosCuadricula[index] >= distanciaObjetivo)
                {
                    return EspaciadosCuadricula[index];
                }
            }

            return EspaciadosCuadricula[0];
        }

        private void ActualizarEtiquetasCuadricula()
        {
            double gridSpacing = _gridSize / _worldSize * MAP_SIZE;
            double scale = MapScaleTransform.ScaleX;
            if (_gridSize <= 0 || _worldSize <= 0 || gridSpacing <= 0 ||
                !double.IsFinite(gridSpacing) || !double.IsFinite(scale) || scale <= 0)
            {
                return;
            }

            double minX = Math.Clamp(MapScrollViewer.HorizontalOffset / scale, 0, MAP_SIZE);
            double minY = Math.Clamp(MapScrollViewer.VerticalOffset / scale, 0, MAP_SIZE);
            double maxX = Math.Clamp((MapScrollViewer.HorizontalOffset + MapScrollViewer.ViewportWidth) / scale, 0, MAP_SIZE);
            double maxY = Math.Clamp((MapScrollViewer.VerticalOffset + MapScrollViewer.ViewportHeight) / scale, 0, MAP_SIZE);
            int maxGridIndex = (int)Math.Floor(_worldSize / _gridSize);
            int firstX = Math.Max(0, (int)Math.Ceiling(CanvasToWorldMeters(minX, isNorthing: false) / _gridSize));
            int lastX = Math.Min(maxGridIndex, (int)Math.Floor(CanvasToWorldMeters(maxX, isNorthing: false) / _gridSize));
            int firstY = Math.Max(0, (int)Math.Ceiling(CanvasToWorldMeters(maxY, isNorthing: true) / _gridSize));
            int lastY = Math.Min(maxGridIndex, (int)Math.Floor(CanvasToWorldMeters(minY, isNorthing: true) / _gridSize));
            int countX = Math.Max(0, lastX - firstX + 1);
            int countY = Math.Max(0, lastY - firstY + 1);
            int labelCount = Math.Max(countX, countY);

            while (_gridLabels.Count < labelCount)
            {
                var este = CrearEtiquetaCuadricula();
                var norte = CrearEtiquetaCuadricula();
                _gridLabels.Add((este, norte));
                GridLabelsOverlay.Children.Add(este);
                GridLabelsOverlay.Children.Add(norte);
            }

            for (int index = 0; index < _gridLabels.Count; index++)
            {
                (TextBlock este, TextBlock norte) = _gridLabels[index];
                if (index < countX)
                {
                    int gridIndex = firstX + index;
                    double coordenadaEste = gridIndex * _gridSize;
                    este.Text = FormatearReferenciaCuadricula(coordenadaEste);
                    double xCanvas = WorldMetersToCanvas(coordenadaEste, isNorthing: false);
                    Canvas.SetLeft(este, xCanvas * scale - MapScrollViewer.HorizontalOffset + 2);
                    Canvas.SetTop(este, 2);
                    este.Visibility = Visibility.Visible;
                }
                else
                {
                    este.Visibility = Visibility.Collapsed;
                }

                int northIndex = firstY + index;
                if (index < countY)
                {
                    double coordenadaNorte = northIndex * _gridSize;
                    norte.Text = FormatearReferenciaCuadricula(coordenadaNorte);
                    Canvas.SetLeft(norte, 2);
                    double yCanvas = WorldMetersToCanvas(coordenadaNorte, isNorthing: true);
                    Canvas.SetTop(norte, yCanvas * scale - MapScrollViewer.VerticalOffset + 2);
                    norte.Visibility = Visibility.Visible;
                }
                else
                {
                    norte.Visibility = Visibility.Collapsed;
                }
            }
        }

        private static TextBlock CrearEtiquetaCuadricula()
        {
            return new TextBlock
            {
                Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.FromArgb(205, 0, 0, 0)),
                Padding = new Thickness(3, 1, 3, 1),
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                IsHitTestVisible = false
            };
        }

        private static string FormatearDistancia(double distancia)
        {
            return distancia >= 1000
                ? $"{distancia / 1000:0.#} km"
                : $"{distancia:0} m";
        }

        private string FormatearReferenciaCuadricula(double coordenadaMundo)
        {
            double precisionReferencia = _gridSize >= 1000 ? 1000 : _gridSize >= 100 ? 100 : 10;
            int digitos = precisionReferencia == 1000 ? 2 : precisionReferencia == 100 ? 3 : 4;
            int referencia = (int)Math.Floor(Math.Clamp(coordenadaMundo, 0, _worldSize) / precisionReferencia);
            return referencia.ToString($"D{digitos}");
        }

        private double CanvasToWorldMeters(double position, bool isNorthing)
        {
            double canvasPosition = Math.Clamp(isNorthing ? MAP_SIZE - position : position, 0, MAP_SIZE);
            return canvasPosition / MAP_SIZE * _worldSize;
        }

        private double WorldMetersToCanvas(double meters, bool isNorthing)
        {
            double worldPosition = Math.Clamp(meters / _worldSize, 0, 1) * MAP_SIZE;
            return isNorthing ? MAP_SIZE - worldPosition : worldPosition;
        }

        private void MapCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            var posMap = e.GetPosition(MapCanvas);
            var posScreen = e.GetPosition(MapScrollViewer);
            ActualizarAnotacionHover(posMap);

            LineaNorte.X1 = posMap.X; LineaNorte.Y1 = 0; LineaNorte.X2 = posMap.X; LineaNorte.Y2 = MAP_SIZE;
            LineaEste.X1 = 0; LineaEste.Y1 = posMap.Y; LineaEste.X2 = MAP_SIZE; LineaEste.Y2 = posMap.Y;
            Canvas.SetLeft(CentroCrosshair, posMap.X - 10); Canvas.SetTop(CentroCrosshair, posMap.Y - 10);
            Canvas.SetLeft(CentroPunto, posMap.X - CentroPunto.Width / 2);
            Canvas.SetTop(CentroPunto, posMap.Y - CentroPunto.Height / 2);
            ActualizarColorReticula();

            if (MapCanvas.IsMouseOver)
            {
                LineaNorte.Visibility = Visibility.Visible;
                LineaEste.Visibility = Visibility.Visible;
                CentroCrosshair.Visibility = Visibility.Visible;
                CentroPunto.Visibility = Visibility.Visible;
            }

            double easting = CanvasToWorldMeters(posMap.X, isNorthing: false);
            double northing = CanvasToWorldMeters(posMap.Y, isNorthing: true);
            TxtCoordenadas.Text = $"Easting (X): {FormatearReferenciaCuadricula(easting)}, Northing (Y): {FormatearReferenciaCuadricula(northing)}";

            if (_panActivo && MapCanvas.IsMouseCaptured) _viewportController.DoPan(posScreen);

            if (_dibujandoLinea && _lineaActual != null)
            {
                if (_lineaRecta) { if (_lineaActual.Points.Count >= 2) _lineaActual.Points[1] = posMap; else _lineaActual.Points.Add(posMap); }
                else { _lineaActual.Points.Add(posMap); }
            }
        }

        private void MapCanvas_MouseEnter(object sender, MouseEventArgs e)
        {
            MapCanvas.Cursor = Cursors.None;
            LineaNorte.Visibility = Visibility.Collapsed;
            LineaEste.Visibility = Visibility.Collapsed;
            CentroCrosshair.Visibility = Visibility.Collapsed;
            CentroPunto.Visibility = Visibility.Collapsed;
        }

        private void MapCanvas_MouseLeave(object sender, MouseEventArgs e)
        {
            MapCanvas.Cursor = Cursors.Arrow;
            LineaNorte.Visibility = Visibility.Collapsed;
            LineaEste.Visibility = Visibility.Collapsed;
            CentroCrosshair.Visibility = Visibility.Collapsed;
            CentroPunto.Visibility = Visibility.Collapsed;
        }

        private void MapCanvas_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Right && !TieneMenuContextual(e.OriginalSource as DependencyObject))
            {
                _panActivo = true; MapCanvas.CaptureMouse();
                _viewportController.StartPan(e.GetPosition(MapScrollViewer), new Point(MapScrollViewer.HorizontalOffset, MapScrollViewer.VerticalOffset));
                MapCanvas.Cursor = Cursors.SizeAll;
            }
        }

        private void MapCanvas_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Right && _panActivo)
            {
                _panActivo = false; MapCanvas.ReleaseMouseCapture(); _viewportController.StopPan(); MapCanvas.Cursor = Cursors.None;
            }
        }

        private static bool TieneMenuContextual(DependencyObject? elemento)
        {
            while (elemento != null)
            {
                if (elemento is FrameworkElement frameworkElement && frameworkElement.ContextMenu != null)
                {
                    return true;
                }
                elemento = VisualTreeHelper.GetParent(elemento);
            }
            return false;
        }

        private void MapCanvas_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            double zoomFactor = e.Delta > 0 ? 1.12 : 1 / 1.12;
            double requestedScale = MapScaleTransform.ScaleX * zoomFactor;
            _viewportController.ZoomAt(e.GetPosition(MapScrollViewer), requestedScale);
            ActualizarCuadriculaDinamica();
            _viewportRefreshTimer.Start();
            e.Handled = true;
        }

        private void MapCanvas_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            UIElement? anotacion = EncontrarAnotacionEn(posicion: e.GetPosition(MapCanvas));
            if (anotacion is FrameworkElement elemento && elemento.ContextMenu is ContextMenu menu)
            {
                menu.PlacementTarget = elemento;
                menu.Placement = PlacementMode.MousePoint;
                menu.IsOpen = true;
                e.Handled = true;
            }
        }

        private void MapCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(MapCanvas);
            if (Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl))
            {
                _dibujandoLinea = true;
                _lineaRecta = Keyboard.IsKeyDown(Key.LeftAlt) || Keyboard.IsKeyDown(Key.RightAlt) ||
                    Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
                _puntoInicioLinea = pos;

                var puntos = new PointCollection { pos };
                _lineaActual = new Polyline
                {
                    Stroke = Brushes.Black,
                    StrokeThickness = 2,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Points = puntos,
                    IsHitTestVisible = false
                };
                _lineaActualHit = new Polyline
                {
                    Stroke = Brushes.Transparent,
                    StrokeThickness = 16,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Points = puntos,
                    IsHitTestVisible = true,
                    Tag = _lineaActual
                };
                _lineaActual.Tag = _lineaActualHit;
                _lineaActual.ContextMenu = CrearMenuContextualAnotacion(_lineaActual);
                _lineaActualHit.ContextMenu = _lineaActual.ContextMenu;
                LineasOverlay.Children.Add(_lineaActual);
                LineasOverlay.Children.Add(_lineaActualHit);
                MapCanvas.CaptureMouse();
            }
            else if (e.ClickCount == 2)
            {
                var dialogo = new MarkerDialog { Owner = this };
                if (dialogo.ShowDialog() == true)
                {
                    ColocarMarcador(pos, dialogo);
                }
            }
        }

        private void MapCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_dibujandoLinea)
            {
                _dibujandoLinea = false;
                if (_lineaActual != null && _lineaActualHit != null)
                {
                    _lineaActualHit.MouseEnter += Linea_MouseEnter;
                    _lineaActualHit.MouseLeave += Linea_MouseLeave;
                    _lineaActualHit.MouseLeftButtonDown += Linea_MouseLeftButtonDown;
                    _anotaciones.Add(_lineaActual);
                }
                _lineaActual = null;
                _lineaActualHit = null;
                MapCanvas.ReleaseMouseCapture();
            }
        }

        private void MapCanvas_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (TieneMenuContextual(e.OriginalSource as DependencyObject))
            {
                return;
            }

            var pos = e.GetPosition(MapCanvas);
            var hit = VisualTreeHelper.HitTest(AnotacionesOverlay, pos);
            if (hit?.VisualHit is FrameworkElement fe && fe.Tag is string nombre)
            {
                string nuevo = Microsoft.VisualBasic.Interaction.InputBox("Nombre del marcador:", "Editar", nombre);
                if (!string.IsNullOrWhiteSpace(nuevo) && fe.Parent is Grid g)
                {
                    foreach (var child in g.Children)
                    {
                        if (child is TextBlock tb) { tb.Text = nuevo; fe.Tag = nuevo; break; }
                    }
                }
            }
        }

        private void ColocarMarcador(Point pos, MarkerDialog datos)
        {
            var grid = new Grid { Background = Brushes.Transparent };
            var configuracion = new MarkerAnnotationData(pos, datos.TipoMarcador, datos.Descripcion,
                datos.ColorHex, datos.Direccion, datos.Escala, datos.IncluirTimestamp, datos.Canal);
            grid.ContextMenu = CrearMenuContextualAnotacion(grid);
            grid.MouseEnter += Anotacion_MouseEnter;
            grid.MouseLeave += Anotacion_MouseLeave;
            grid.MouseLeftButtonDown += Marcador_MouseLeftButtonDown;
            ActualizarVisualMarcador(grid, configuracion);
            AnotacionesOverlay.Children.Add(grid);
            _anotaciones.Add(grid);
        }

        private void ActualizarVisualMarcador(Grid grid, MarkerAnnotationData datos)
        {
            string descripcion = string.IsNullOrWhiteSpace(datos.Descripcion)
                ? datos.TipoMarcador
                : datos.Descripcion;
            if (datos.IncluirTimestamp)
            {
                descripcion = $"{descripcion} {DateTime.Now:HH:mm}";
            }

            Color color = (Color)ColorConverter.ConvertFromString(datos.ColorHex)!;
            double tamano = 24 * datos.Escala;
            grid.Tag = datos;
            grid.ToolTip = $"Visible para: {datos.Canal}";
            grid.Children.Clear();

            var indicadorColor = new Ellipse
            {
                Width = 15 * datos.Escala,
                Height = 15 * datos.Escala,
                Fill = new SolidColorBrush(color),
                Opacity = 0.7,
                Tag = descripcion,
                ContextMenu = grid.ContextMenu
            };
            var icono = new Image
            {
                Width = tamano,
                Height = tamano,
                Stretch = Stretch.Uniform,
                Source = (ImageSource)new MarkerToImageConverter().Convert(
                    datos.TipoMarcador, typeof(ImageSource), null!, System.Globalization.CultureInfo.InvariantCulture),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(datos.Direccion),
                Tag = descripcion,
                ContextMenu = grid.ContextMenu
            };
            var texto = new TextBlock
            {
                Text = descripcion,
                Foreground = Brushes.White,
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, -14),
                Tag = descripcion,
                ContextMenu = grid.ContextMenu
            };
            grid.Children.Add(indicadorColor);
            grid.Children.Add(icono);
            grid.Children.Add(texto);
            Canvas.SetLeft(grid, datos.Position.X - tamano / 2);
            Canvas.SetTop(grid, datos.Position.Y - tamano / 2);
        }

        private void Marcador_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is Grid marcador)
            {
                AbrirEdicionMarcador(marcador);
                e.Handled = true;
            }
        }

        private void AbrirEdicionMarcador(Grid marcador)
        {
            if (marcador.Tag is not MarkerAnnotationData datos)
            {
                return;
            }

            var dialogo = new MarkerDialog { Owner = this };
            dialogo.CargarEdicion(datos.TipoMarcador, datos.Descripcion, datos.ColorHex, datos.Direccion,
                datos.Escala, datos.IncluirTimestamp, datos.Canal);
            if (dialogo.ShowDialog() != true)
            {
                return;
            }

            if (dialogo.EliminarSolicitado)
            {
                AnotacionesOverlay.Children.Remove(marcador);
                _anotaciones.Remove(marcador);
            }
            else
            {
                ActualizarVisualMarcador(marcador, datos with
                {
                    TipoMarcador = dialogo.TipoMarcador,
                    Descripcion = dialogo.Descripcion,
                    ColorHex = dialogo.ColorHex,
                    Direccion = dialogo.Direccion,
                    Escala = dialogo.Escala,
                    IncluirTimestamp = dialogo.IncluirTimestamp,
                    Canal = dialogo.Canal
                });
            }
        }

        private void ActualizarAnotacionHover(Point posicion)
        {
            UIElement? anotacion = _dibujandoLinea || _panActivo
                ? null
                : EncontrarAnotacionEn(posicion);
            if (ReferenceEquals(anotacion, _anotacionHoverActual))
            {
                return;
            }

            if (_anotacionHoverActual is FrameworkElement anterior)
            {
                anterior.Effect = null;
            }
            _anotacionHoverActual = anotacion;
            if (_anotacionHoverActual is FrameworkElement actual)
            {
                actual.Effect = new DropShadowEffect
                {
                    Color = Colors.White,
                    ShadowDepth = 0,
                    BlurRadius = 15,
                    Opacity = 0.8
                };
            }
        }

        private UIElement? EncontrarAnotacionEn(Point posicion)
        {
            for (int indice = _anotaciones.Count - 1; indice >= 0; indice--)
            {
                UIElement anotacion = _anotaciones[indice];
                if (anotacion is Polyline linea && EstaCercaDeLinea(linea, posicion))
                {
                    return linea;
                }
                if (anotacion is Grid marcador && EstaDentroDeMarcador(marcador, posicion))
                {
                    return marcador;
                }
            }
            return null;
        }

        private bool EstaCercaDeLinea(Polyline linea, Point posicion)
        {
            double tolerancia = Math.Max(10, linea.StrokeThickness / 2 + 8);
            double toleranciaCuadrada = tolerancia * tolerancia;
            for (int indice = 1; indice < linea.Points.Count; indice++)
            {
                if (DistanciaPuntoSegmentoCuadrada(posicion, linea.Points[indice - 1], linea.Points[indice]) <= toleranciaCuadrada)
                {
                    return true;
                }
            }
            return linea.Points.Count == 1 &&
                DistanciaPuntoSegmentoCuadrada(posicion, linea.Points[0], linea.Points[0]) <= toleranciaCuadrada;
        }

        private static double DistanciaPuntoSegmentoCuadrada(Point punto, Point inicio, Point fin)
        {
            double dx = fin.X - inicio.X;
            double dy = fin.Y - inicio.Y;
            double largoCuadrado = dx * dx + dy * dy;
            if (largoCuadrado <= double.Epsilon)
            {
                dx = punto.X - inicio.X;
                dy = punto.Y - inicio.Y;
                return dx * dx + dy * dy;
            }

            double proporcion = Math.Clamp(((punto.X - inicio.X) * dx + (punto.Y - inicio.Y) * dy) / largoCuadrado, 0, 1);
            double cercanoX = inicio.X + proporcion * dx;
            double cercanoY = inicio.Y + proporcion * dy;
            dx = punto.X - cercanoX;
            dy = punto.Y - cercanoY;
            return dx * dx + dy * dy;
        }

        private static bool EstaDentroDeMarcador(Grid marcador, Point posicion)
        {
            double izquierda = Canvas.GetLeft(marcador);
            double arriba = Canvas.GetTop(marcador);
            if (double.IsNaN(izquierda) || double.IsNaN(arriba))
            {
                return false;
            }

            double ancho = marcador.ActualWidth > 0 ? marcador.ActualWidth : marcador.DesiredSize.Width;
            double alto = marcador.ActualHeight > 0 ? marcador.ActualHeight : marcador.DesiredSize.Height;
            const double margen = 8;
            return new Rect(izquierda - margen, arriba - margen, ancho + margen * 2, alto + margen * 2).Contains(posicion);
        }

        private static void Anotacion_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is FrameworkElement elemento)
            {
                elemento.Effect = new DropShadowEffect { Color = Colors.White, ShadowDepth = 0, BlurRadius = 15, Opacity = 0.8 };
            }
        }

        private static void Anotacion_MouseLeave(object sender, MouseEventArgs e)
        {
            if (sender is FrameworkElement elemento)
            {
                elemento.Effect = null;
            }
        }

        private void MarcadorEditarMenu_Click(object sender, RoutedEventArgs e)
        {
            if (ObtenerAnotacionMenuTarget(sender) is Grid marcador)
            {
                AbrirEdicionMarcador(marcador);
            }
        }

        private static void Linea_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is Polyline hitTarget && hitTarget.Tag is FrameworkElement linea)
            {
                Anotacion_MouseEnter(linea, e);
            }
        }

        private static void Linea_MouseLeave(object sender, MouseEventArgs e)
        {
            if (sender is Polyline hitTarget && hitTarget.Tag is FrameworkElement linea)
            {
                Anotacion_MouseLeave(linea, e);
            }
        }

        private static void Linea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is Polyline hitTarget && hitTarget.Tag is FrameworkElement linea &&
                linea.ContextMenu is ContextMenu menu)
            {
                menu.PlacementTarget = hitTarget;
                menu.IsOpen = true;
                e.Handled = true;
            }
        }

        private void ActualizarColorReticula()
        {
            Brush color = Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl)
                ? Brushes.LimeGreen
                : new SolidColorBrush(Color.FromRgb(255, 106, 95));
            LineaNorte.Stroke = color;
            LineaEste.Stroke = color;
            CentroCrosshair.Stroke = color;
            CentroPunto.Fill = color;
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl)
            {
                ActualizarColorReticula();
            }
        }

        private void MainWindow_PreviewKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl)
            {
                ActualizarColorReticula();
            }
        }

        private void AyudaCreditos_Click(object sender, RoutedEventArgs e)
        {
            new CreditosDialog { Owner = this }.ShowDialog();
        }

        private void BtnJugadores_Click(object sender, RoutedEventArgs e)
        {
            bool yaVisible = PanelJugadores.Visibility == Visibility.Visible;
            OcultarPaneles(); if (!yaVisible) PanelJugadores.Visibility = Visibility.Visible;
        }

        private void BtnGrupos_Click(object sender, RoutedEventArgs e)
        {
            bool yaVisible = PanelGrupos.Visibility == Visibility.Visible;
            OcultarPaneles(); if (!yaVisible) PanelGrupos.Visibility = Visibility.Visible;
        }

        private void OcultarPaneles()
        {
            PanelJugadores.Visibility = Visibility.Collapsed; PanelGrupos.Visibility = Visibility.Collapsed; PanelGrabaciones.Visibility = Visibility.Collapsed;
        }

        private void DockHitArea_MouseEnter(object sender, MouseEventArgs e)
        {
            if (!_dockVisible) { _dockVisible = true; var anim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)); DockTransform.BeginAnimation(TranslateTransform.XProperty, anim); }
        }

        private void DockHitArea_MouseLeave(object sender, MouseEventArgs e)
        {
            if (_dockVisible) { _dockVisible = false; var anim = new DoubleAnimation(70, TimeSpan.FromMilliseconds(180)); DockTransform.BeginAnimation(TranslateTransform.XProperty, anim); }
        }

        private void BtnComenzarGrabacion_Click(object sender, RoutedEventArgs e)
        {
            _gestorGrabacion.IniciarGrabacion();
            _timerGrabacion.Start();
            BtnComenzarGrabacion.IsEnabled = false;
            BtnDetenerGrabacion.IsEnabled = true;
        }

        private void BtnDetenerGrabacion_Click(object sender, RoutedEventArgs e)
        {
            _timerGrabacion.Stop();
            _gestorGrabacion.RegistrarSnapshot(_jugadoresActivos);

            try
            {
                string ruta = _gestorGrabacion.DetenerYGuardar();
                if (!string.IsNullOrEmpty(ruta))
                {
                    MessageBox.Show($"Grabaci�n guardada en:\n{ruta}", "Grabaci�n");
                    CargarListaGrabaciones();
                    CargarListaGestionGrabaciones();
                }
            }
            catch (IOException ex)
            {
                MessageBox.Show(ex.Message, "Error al guardar la grabaci�n", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                BtnComenzarGrabacion.IsEnabled = true;
                BtnDetenerGrabacion.IsEnabled = false;
            }
        }

        private void TimerGrabacion_Tick(object? sender, EventArgs e)
        {
            _gestorGrabacion.RegistrarSnapshot(_jugadoresActivos);
        }

        private void BtnNotificaciones_Click(object sender, RoutedEventArgs e) { }
        private void MenuSalir_Click(object sender, RoutedEventArgs e) { Close(); }

        private async void MenuReconectarArma_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not MenuItem menuItem)
            {
                return;
            }

            menuItem.IsEnabled = false;
            TextoMapa.Text = "🟡 Reconectando con Arma 3...";
            TextoMapa.Foreground = System.Windows.Media.Brushes.Gold;

            try
            {
                await _servicioArma.ReiniciarAsync();
            }
            catch (Exception ex)
            {
                TextoMapa.Text = $"Error al reiniciar la conexión: {ex.Message}";
                TextoMapa.Foreground = System.Windows.Media.Brushes.Red;
            }
            finally
            {
                menuItem.IsEnabled = true;
            }
        }

        private async void ServicioArma_DatosRecibidos(string jsonData)
        {
            try
            {
                Debug.WriteLine($"[METIS - APP C#] Datos recibidos de Arma 3: {jsonData}");
                using var doc = JsonDocument.Parse(jsonData);
                ArmaPayload payload = LeerPayloadArma(doc.RootElement);
                string? nombreMapa = string.IsNullOrWhiteSpace(payload.WorldName)
                    ? null
                    : MapManager.ValidarNombreMapa(payload.WorldName);
                if (nombreMapa != null)
                {
                    _worldNameRecibido = nombreMapa;
                }

                bool mapaNoInstalado = nombreMapa != null && !_mapManager.EstaMapaInstalado(nombreMapa);
                string? avisoMapa = ActualizarMapaDesdePayload(payload, permitirCargarMapa: !mapaNoInstalado);

                var jugadores = payload.Players.Select(ParsearJugadorArma).ToList();
                _datosArmaRealesRecibidos = true;
                _listaJugadoresActual = jugadores;
                _jugadoresActivos = jugadores;
                AplicarFiltroBandos();

                if (mapaNoInstalado)
                {
                    if (string.Equals(_mapaDescargando, nombreMapa, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(_mapaDescargaFallida, nombreMapa, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    _descargaMapaCancellation?.Cancel();
                    var cancellation = new CancellationTokenSource();
                    _descargaMapaCancellation = cancellation;
                    _mapaDescargando = nombreMapa;
                    await DescargarMapaAsync(nombreMapa!, payload.WorldSize, cancellation);
                    return;
                }

                if (_descargaMapaCancellation != null)
                {
                    _descargaMapaCancellation.Cancel();
                    _descargaMapaCancellation = null;
                    _mapaDescargando = null;
                    PanelProgresoDescarga.Visibility = Visibility.Collapsed;
                }
                _mapaDescargaFallida = null;

                TextoMapa.Text = avisoMapa ?? $"🟢 Conectado a Arma 3 · {NombreMapaActual} · {jugadores.Count} jugadores";
                TextoMapa.Foreground = avisoMapa == null
                    ? System.Windows.Media.Brushes.LightGreen
                    : System.Windows.Media.Brushes.Gold;
            }
            catch (Exception ex) when (ex is JsonException || ex is InvalidOperationException || ex is FormatException ||
                                       ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.WriteLine($"[METIS - APP C#] Error al procesar datos: {ex}");
                TextoMapa.Text = $"Error al procesar datos de Arma 3: {ex.Message}";
                TextoMapa.Foreground = System.Windows.Media.Brushes.Red;
            }
        }

        private async Task DescargarMapaAsync(string nombreMapa, double? tamañoMundo, CancellationTokenSource cancellation)
        {
            bool descargaFallida = false;
            try
            {
                PanelProgresoDescarga.Visibility = Visibility.Visible;
                BarraProgresoDescarga.Value = 0;
                TextoProgresoDescarga.Text = $"Descargando {nombreMapa}...";
                TextoMapa.Text = $"Descargando mapa {nombreMapa}...";
                TextoMapa.Foreground = Brushes.Gold;

                var progreso = new Progress<GithubMapDownloader.ProgresoDescarga>(estado =>
                {
                    if (ReferenceEquals(_descargaMapaCancellation, cancellation))
                    {
                        BarraProgresoDescarga.Value = estado.Porcentaje;
                        TextoProgresoDescarga.Text = $"{estado.NombreMapa}: {estado.ArchivosProcesados}/{estado.TotalArchivos} archivos · {estado.Porcentaje:F0}%";
                    }
                });

                await _mapManager.DescargarMapaAsync(nombreMapa, progreso, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_descargaMapaCancellation, cancellation))
                {
                    return;
                }

                _mapManager.CargarMapa(nombreMapa, tamañoMundo);
                _worldSize = _mapManager.MapaActualDatos?.TamañoMundo ?? _worldSize;
                ActualizarLimiteZoomMapa();
                RedibujarCuadricula(_gridSize);
                ActualizarListaConfigMapas();
                TextoMapa.Text = $"🟢 Conectado a Arma 3 · {NombreMapaActual} · {_jugadoresActivos.Count} jugadores";
                TextoMapa.Foreground = Brushes.LightGreen;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is IOException ||
                                       ex is InvalidDataException || ex is UnauthorizedAccessException || ex is ArgumentException ||
                                       ex is InvalidOperationException || ex is JsonException)
            {
                if (ReferenceEquals(_descargaMapaCancellation, cancellation))
                {
                    descargaFallida = true;
                    _mapaDescargaFallida = nombreMapa;
                    AppLogger.Error($"No se pudo preparar la caché inicial del mapa '{nombreMapa}' desde Arma3Map.", ex);
                    TextoMapa.Text = $"No se pudo descargar el mapa {nombreMapa}: {ex.Message}";
                    TextoMapa.Foreground = Brushes.Red;
                }
            }
            finally
            {
                if (ReferenceEquals(_descargaMapaCancellation, cancellation))
                {
                    _descargaMapaCancellation = null;
                    _mapaDescargando = null;
                    PanelProgresoDescarga.Visibility = Visibility.Collapsed;
                    if (cancellation.IsCancellationRequested && !descargaFallida)
                    {
                        RestaurarEstadoConexionArma();
                    }
                }

                cancellation.Dispose();
            }
        }

        private ArmaPayload LeerPayloadArma(JsonElement root)
        {
            string? worldName = null;
            double? worldSize = null;
            double? gridSize = null;
            var players = new List<JsonElement>();

            if (root.ValueKind == JsonValueKind.Object)
            {
                worldName = ObtenerPropiedad(root, "worldName")?.GetString();
                worldSize = ObtenerNumeroOpcional(root, "worldSize");
                gridSize = ObtenerNumeroOpcional(root, "gridSize");
                JsonElement? playerArray = ObtenerPropiedad(root, "players") ?? ObtenerPropiedad(root, "jugadores");
                if (playerArray is not JsonElement array || array.ValueKind != JsonValueKind.Array)
                {
                    throw new JsonException("El payload debe incluir un array 'players'.");
                }

                players.AddRange(array.EnumerateArray());
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                if (root.GetArrayLength() == 0)
                {
                    return new ArmaPayload(null, null, null, players);
                }

                if (root[0].ValueKind == JsonValueKind.String && root.GetArrayLength() >= 2 &&
                    root[1].ValueKind == JsonValueKind.Array &&
                    (root[1].GetArrayLength() == 0 || root[1][0].ValueKind == JsonValueKind.Array))
                {
                    worldName = root[0].GetString();
                    players.AddRange(root[1].EnumerateArray());
                }
                else if (root[0].ValueKind == JsonValueKind.Array)
                {
                    players.AddRange(root.EnumerateArray());
                }
                else if (root.GetArrayLength() >= 4)
                {
                    players.Add(root);
                }
                else
                {
                    throw new JsonException("El array recibido no contiene jugadores reconocibles.");
                }
            }
            else
            {
                throw new JsonException("El payload de Arma 3 debe ser un objeto o un array.");
            }

            return new ArmaPayload(worldName, worldSize, gridSize, players);
        }

        private static JsonElement? ObtenerPropiedad(JsonElement elemento, string nombre)
        {
            foreach (JsonProperty propiedad in elemento.EnumerateObject())
            {
                if (string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
                {
                    return propiedad.Value;
                }
            }

            return null;
        }

        private static double? ObtenerNumeroOpcional(JsonElement elemento, string nombre)
        {
            JsonElement? valor = ObtenerPropiedad(elemento, nombre);
            if (valor == null)
            {
                return null;
            }

            double numero;
            if (valor.Value.ValueKind == JsonValueKind.Number)
            {
                numero = valor.Value.GetDouble();
            }
            else if (valor.Value.ValueKind == JsonValueKind.String &&
                double.TryParse(valor.Value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double numeroTexto))
            {
                numero = numeroTexto;
            }
            else
            {
                throw new JsonException($"La propiedad '{nombre}' debe ser un número.");
            }

            if (!double.IsFinite(numero) || numero <= 0)
            {
                throw new JsonException($"La propiedad '{nombre}' debe ser positiva y finita.");
            }

            return numero;
        }

        private void ActualizarLimiteZoomMapa()
        {
            MapTileMetadata? metadata = _mapManager.MapaActualDatos?.MetadataTiles;
            double maxZoom = metadata == null
                ? 20.0
                : metadata.TileSize * Math.Pow(2, metadata.MaxZoom) / MAP_SIZE * MapViewportController.DigitalZoomFactor;
            _viewportController.SetMaxZoom(Math.Max(MapViewportController.MinZoom, maxZoom));
            if (MapScaleTransform.ScaleX > _viewportController.MaxZoom)
            {
                MapScaleTransform.ScaleX = _viewportController.MaxZoom;
                MapScaleTransform.ScaleY = _viewportController.MaxZoom;
                _viewportRefreshTimer.Start();
            }
        }

        private string? ActualizarMapaDesdePayload(ArmaPayload payload, bool permitirCargarMapa = true)
        {
            string? nombreMundo = string.IsNullOrWhiteSpace(payload.WorldName)
                ? null
                : MapManager.ValidarNombreMapa(payload.WorldName);
            bool mapaCambio = nombreMundo != null &&
                !string.Equals(_mapManager.MapaActual, nombreMundo, StringComparison.OrdinalIgnoreCase);
            bool tamañoCambio = nombreMundo != null && payload.WorldSize is double tamañoRecibido &&
                _mapManager.MapaActualDatos?.TamañoMundo != tamañoRecibido;

            if (permitirCargarMapa && nombreMundo != null && (mapaCambio || tamañoCambio))
            {
                _mapManager.CargarMapa(nombreMundo, payload.WorldSize);
                ActualizarLimiteZoomMapa();
            }

            MapaActual? mapaActual = _mapManager.MapaActualDatos;
            double tamañoAnterior = _worldSize;
            if (mapaActual != null && (nombreMundo == null ||
                string.Equals(mapaActual.NombreMapa, nombreMundo, StringComparison.OrdinalIgnoreCase)))
            {
                _worldSize = mapaActual.MetadataTiles.WorldSize;
            }

            if (payload.WorldSize is double tamañoMundo && double.IsFinite(tamañoMundo) && tamañoMundo > 0)
            {
                _worldSize = tamañoMundo;
            }

            if (mapaCambio || Math.Abs(tamañoAnterior - _worldSize) >= 0.001 ||
                Math.Abs(_worldSizeAtGridRender - _worldSize) >= 0.001)
            {
                ActualizarCuadriculaDinamica();
            }

            return null;
        }

        private Jugador ParsearJugadorArma(JsonElement jugadorJson)
        {
            if (jugadorJson.ValueKind != JsonValueKind.Array || jugadorJson.GetArrayLength() < 4 ||
                jugadorJson[0].ValueKind != JsonValueKind.String || jugadorJson[1].ValueKind != JsonValueKind.String ||
                jugadorJson[2].ValueKind != JsonValueKind.Number || jugadorJson[3].ValueKind != JsonValueKind.Number)
            {
                throw new JsonException("Cada jugador debe tener el formato [nombre, bando, x, y].");
            }

            string nombre = jugadorJson[0].GetString()?.Trim() ?? string.Empty;
            string bandoArma = jugadorJson[1].GetString()?.Trim() ?? string.Empty;
            double coordenadaMundoX = jugadorJson[2].GetDouble();
            double coordenadaMundoY = jugadorJson[3].GetDouble();
            if (string.IsNullOrWhiteSpace(nombre) || !double.IsFinite(coordenadaMundoX) || !double.IsFinite(coordenadaMundoY))
            {
                throw new JsonException("El nombre y las coordenadas del jugador deben ser válidos.");
            }

            string bando = bandoArma.ToUpperInvariant() switch
            {
                "WEST" or "BLUFOR" => "BLUFOR",
                "EAST" or "OPFOR" => "OPFOR",
                "GUER" or "INDFOR" => "INDFOR",
                "CIV" => "CIV",
                _ => "INDFOR"
            };
            string grupoId = jugadorJson.GetArrayLength() > 4 && jugadorJson[4].ValueKind == JsonValueKind.String
                ? jugadorJson[4].GetString() ?? string.Empty
                : string.Empty;

            return new Jugador
            {
                Id = nombre,
                Nombre = nombre,
                GrupoId = grupoId,
                Bando = bando,
                PosX = WorldMetersToCanvas(coordenadaMundoX, isNorthing: false),
                PosY = WorldMetersToCanvas(coordenadaMundoY, isNorthing: true),
                TipoMarker = bando switch
                {
                    "BLUFOR" => "b_inf",
                    "OPFOR" => "o_inf",
                    "CIV" => "c_unknown",
                    _ => "n_inf"
                }
            };
        }
    }
}