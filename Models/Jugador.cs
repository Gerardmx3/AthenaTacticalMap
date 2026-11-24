namespace AthenaTacticalMap.Models
{
    public enum RolJugador { Raso, Lider, Capitan }

    public class Jugador
    {
        public string Id { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public string Bando { get; set; } = string.Empty;
        public RolJugador Rol { get; set; } = RolJugador.Raso;
        public double PosX { get; set; }
        public double PosY { get; set; }
        public bool EstaVivo { get; set; } = true;
        public string GrupoId { get; set; } = string.Empty;
        public string TipoMarker { get; set; } = "b_inf";
        public string ColorMarcador { get; set; } = string.Empty;
        public bool TieneColorMarcador { get; set; }
    }
}