using System;
using System.Text.Json.Serialization;

namespace AthenaTacticalMap.Services
{
    public sealed record MapTileMetadata
    {
        [JsonPropertyName("worldName")]
        public string WorldName { get; init; } = string.Empty;

        [JsonPropertyName("tilePattern")]
        public string TilePattern { get; init; } = string.Empty;

        [JsonPropertyName("minZoom")]
        public int MinZoom { get; init; }

        [JsonPropertyName("maxZoom")]
        public int MaxZoom { get; init; }

        [JsonPropertyName("defaultZoom")]
        public int DefaultZoom { get; init; }

        [JsonPropertyName("tileSize")]
        public int TileSize { get; init; }

        [JsonPropertyName("worldSize")]
        public double WorldSize { get; init; }

        public void Validate(string expectedWorldName)
        {
            if ((!string.IsNullOrWhiteSpace(WorldName) &&
                 !string.Equals(WorldName, expectedWorldName, StringComparison.OrdinalIgnoreCase)) ||
                string.IsNullOrWhiteSpace(TilePattern) || !TilePattern.StartsWith("/maps/", StringComparison.Ordinal) ||
                !TilePattern.Contains("{z}", StringComparison.Ordinal) ||
                !TilePattern.Contains("{x}", StringComparison.Ordinal) ||
                !TilePattern.Contains("{y}", StringComparison.Ordinal) ||
                MinZoom < 0 || MaxZoom < MinZoom || MaxZoom > 24 ||
                DefaultZoom < MinZoom || DefaultZoom > MaxZoom ||
                TileSize <= 0 || TileSize > 2048 ||
                !double.IsFinite(WorldSize) || WorldSize <= 0)
            {
                throw new InvalidOperationException($"Los metadatos de tiles para '{expectedWorldName}' no son válidos.");
            }
        }
    }
}
