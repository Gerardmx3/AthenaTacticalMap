using System.Collections.Generic;

namespace AthenaTacticalMap.Models
{
    public class PaqueteDatosArma
    {
        public string Version { get; set; } = "1.0";
        public double Timestamp { get; set; }
        public double GridSize { get; set; }
        public double WorldSize { get; set; }
        public List<Jugador> Jugadores { get; set; } = new();
    }
}
