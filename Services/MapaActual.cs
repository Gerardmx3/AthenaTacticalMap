using System;
using System.IO;

namespace AthenaTacticalMap.Services
{
    public sealed class MapaActual
    {
        public string NombreMapa { get; }
        public double TamañoMundo { get; }
        public string CarpetaMapas { get; }
        public MapTileMetadata MetadataTiles { get; }

        public MapaActual(string worldName, double tamañoMundo, string carpetaMapas, MapTileMetadata metadataTiles)
        {
            NombreMapa = MapManager.ValidarNombreMapa(worldName);
            if (!double.IsFinite(tamañoMundo) || tamañoMundo <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tamañoMundo), "El tamaño del mundo debe ser positivo y finito.");
            }

            TamañoMundo = tamañoMundo;
            CarpetaMapas = Path.GetFullPath(carpetaMapas ?? Path.Combine(AppContext.BaseDirectory, "Assets", "Maps"));
            MetadataTiles = metadataTiles;
            MetadataTiles.Validate(NombreMapa);
        }

        public string ObtenerRutaTileXYZ(int z, int x, int y)
        {
            if (z < MetadataTiles.MinZoom || z > MetadataTiles.MaxZoom || x < 0 || y < 0 ||
                x >= (1L << z) || y >= (1L << z))
            {
                throw new ArgumentOutOfRangeException(nameof(z), "Las coordenadas del tile están fuera de los niveles del mapa.");
            }

            return Path.Combine(CarpetaMapas, NombreMapa, "tiles", z.ToString(), x.ToString(), $"{y}.png");
        }
    }
}
