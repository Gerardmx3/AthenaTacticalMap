namespace AthenaTacticalMap.Models
{
    public enum CanalAnotacion { Personal, Grupo, Global }

    public class Anotacion
    {
        public string Id { get; set; } = string.Empty;
        public double Timestamp { get; set; }
        public string AutorId { get; set; } = string.Empty;
        public string GrupoId { get; set; } = string.Empty;
        public CanalAnotacion Canal { get; set; }
        public string Texto { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
    }
}