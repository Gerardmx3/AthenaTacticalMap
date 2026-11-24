using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AthenaTacticalMap.Models;

namespace AthenaTacticalMap.Services
{
    public class GestorGrabacion
    {
        private GrabacionMision? _grabacionActual;
        private readonly Dictionary<string, SnapshotJugador> _ultimoEstadoPorJugador = new(StringComparer.Ordinal);
        private DateTime _tiempoInicio;
        public bool EstaGrabando { get; private set; }

        public void IniciarGrabacion()
        {
            _grabacionActual = new GrabacionMision { FechaInicio = DateTime.UtcNow };
            _tiempoInicio = DateTime.UtcNow;
            _ultimoEstadoPorJugador.Clear();
            EstaGrabando = true;
        }

        public void RegistrarSnapshot(IEnumerable<Jugador> jugadoresVisibles)
        {
            if (!EstaGrabando || _grabacionActual == null) return;

            double timestamp = (DateTime.UtcNow - _tiempoInicio).TotalSeconds;

            foreach (var jugador in jugadoresVisibles)
            {
                var snapshot = new SnapshotJugador
                {
                    Timestamp = Math.Round(timestamp, 2),
                    Id = jugador.Id,
                    Nombre = jugador.Nombre,
                    Bando = jugador.Bando,
                    PosX = jugador.PosX,
                    PosY = jugador.PosY,
                    EstaVivo = jugador.EstaVivo
                };

                if (_ultimoEstadoPorJugador.TryGetValue(jugador.Id, out var anterior) &&
                    anterior.PosX == snapshot.PosX &&
                    anterior.PosY == snapshot.PosY &&
                    anterior.EstaVivo == snapshot.EstaVivo)
                {
                    continue;
                }

                _grabacionActual.Snapshots.Add(snapshot);
                _ultimoEstadoPorJugador[jugador.Id] = snapshot;
            }
        }

        public string DetenerYGuardar()
        {
            if (!EstaGrabando || _grabacionActual == null) return string.Empty;

            EstaGrabando = false;
            _grabacionActual.DuracionSegundos = (DateTime.UtcNow - _tiempoInicio).TotalSeconds;

            try
            {
                string carpetaGrabaciones = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AthenaTacticalMap", "Grabaciones");
                Directory.CreateDirectory(carpetaGrabaciones);
                string nombreArchivo = $"Mision_{DateTime.Now:yyyyMMdd_HHmmss}.json.br";
                string rutaCompleta = System.IO.Path.Combine(carpetaGrabaciones, nombreArchivo);

                var opciones = new JsonSerializerOptions { WriteIndented = false };
                string json = JsonSerializer.Serialize(_grabacionActual, opciones);
                byte[] datosJson = Encoding.UTF8.GetBytes(json);

                using (var archivo = File.Create(rutaCompleta))
                using (var compresor = new BrotliStream(archivo, CompressionLevel.Optimal))
                {
                    compresor.Write(datosJson, 0, datosJson.Length);
                }

                return rutaCompleta;
            }
            catch (Exception ex)
            {
                throw new IOException("No se pudo guardar la grabación.", ex);
            }
            finally
            {
                _grabacionActual = null;
                _ultimoEstadoPorJugador.Clear();
            }
        }
    }
}