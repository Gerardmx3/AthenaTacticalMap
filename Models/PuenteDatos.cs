using System.Text.Json;

namespace AthenaTacticalMap.Models
{
    public class MensajePuente
    {
        public string Version { get; set; } = "1.0";
        public string Tipo { get; set; } = string.Empty; // "hello", "update", "event"
        public string Payload { get; set; } = string.Empty;
    }
}