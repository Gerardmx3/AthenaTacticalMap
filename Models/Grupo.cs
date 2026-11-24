namespace AthenaTacticalMap.Models
{
    public class Grupo
    {
        public string Id { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public string Bando { get; set; } = string.Empty;
        public string LiderId { get; set; } = string.Empty;
        public string Radio { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
        public string NombreEscuadron { get; set; } = string.Empty;
        public int NumeroPersonas { get; set; }
    }
}