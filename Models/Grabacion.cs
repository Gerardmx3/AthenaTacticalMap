using System;
using System.Collections.Generic;

namespace AthenaTacticalMap.Models
{
    public class GrabacionMision
    {
        public string Version { get; set; } = "1.0";
        public DateTime FechaInicio { get; set; }
        public double DuracionSegundos { get; set; }
        public double PesoArchivoKB { get; set; }
        public List<SnapshotJugador> Snapshots { get; set; } = new();
        public List<double> MarcasTiempo { get; set; } = new();
    }

    public class SnapshotJugador
    {
        public double Timestamp { get; set; }
        public string Id { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public string Bando { get; set; } = string.Empty;   // ← Esta es la propiedad que faltaba
        public double PosX { get; set; }
        public double PosY { get; set; }
        public bool EstaVivo { get; set; }
    }
}