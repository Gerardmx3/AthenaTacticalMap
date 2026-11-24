using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Threading;
using AthenaTacticalMap.Models;

namespace AthenaTacticalMap.Services
{
    public class SimuladorDatosArma
    {
        private const double WorldSize = 30720;
        private const double MapCanvasSize = 2048;
        private const double MovementRange = 35;

        private readonly DispatcherTimer _timer;
        private readonly Random _random = new();
        private readonly Stopwatch _stopwatch = new();
        private readonly List<Jugador> _jugadores = new()
        {
            new Jugador { Id = "sim-blu-1", Nombre = "Alpha 1", Bando = "BLUFOR", Rol = RolJugador.Lider, GrupoId = "blu-alpha", PosX = 350, PosY = 450, TipoMarker = "b_inf" },
            new Jugador { Id = "sim-blu-2", Nombre = "Alpha 2", Bando = "BLUFOR", Rol = RolJugador.Raso, GrupoId = "blu-alpha", PosX = 650, PosY = 700, TipoMarker = "b_inf" },
            new Jugador { Id = "sim-opf-1", Nombre = "Bravo 1", Bando = "OPFOR", Rol = RolJugador.Lider, GrupoId = "opf-bravo", PosX = 1350, PosY = 1250, TipoMarker = "o_inf" },
            new Jugador { Id = "sim-opf-2", Nombre = "Bravo 2", Bando = "OPFOR", Rol = RolJugador.Raso, GrupoId = "opf-bravo", PosX = 1650, PosY = 1600, TipoMarker = "o_inf" }
        };

        public event Action<PaqueteDatosArma>? DatosRecibidos;

        public SimuladorDatosArma()
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += Timer_Tick;
        }

        public void Iniciar()
        {
            if (_timer.IsEnabled) return;

            _stopwatch.Restart();
            _timer.Start();
        }

        public void Detener()
        {
            _timer.Stop();
            _stopwatch.Stop();
        }

        private void Timer_Tick(object? sender, EventArgs e)
        {
            foreach (var jugador in _jugadores)
            {
                jugador.PosX = LimitarCoordenada(jugador.PosX + SiguienteDesplazamiento());
                jugador.PosY = LimitarCoordenada(jugador.PosY + SiguienteDesplazamiento());
            }

            var paquete = new PaqueteDatosArma
            {
                Timestamp = _stopwatch.Elapsed.TotalSeconds,
                GridSize = 1000,
                WorldSize = WorldSize,
                Jugadores = _jugadores.Select(jugador => new Jugador
                {
                    Id = jugador.Id,
                    Nombre = jugador.Nombre,
                    Bando = jugador.Bando,
                    Rol = jugador.Rol,
                    GrupoId = jugador.GrupoId,
                    PosX = jugador.PosX,
                    PosY = jugador.PosY,
                    EstaVivo = jugador.EstaVivo,
                    TipoMarker = jugador.TipoMarker
                }).ToList()
            };

            DatosRecibidos?.Invoke(paquete);
        }

        private double SiguienteDesplazamiento()
        {
            return (_random.NextDouble() * 2 - 1) * MovementRange;
        }

        private static double LimitarCoordenada(double coordenada)
        {
            return Math.Clamp(coordenada, 0, MapCanvasSize);
        }
    }
}
