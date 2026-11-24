using System;
using System.IO;
using System.Text.Json;
using AthenaTacticalMap.Models;

namespace AthenaTacticalMap.Services
{
    public class GestorPerfil
    {
        private readonly string _rutaArchivo;

        public GestorPerfil()
        {
            string carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AthenaTacticalMap");
            Directory.CreateDirectory(carpeta);
            _rutaArchivo = Path.Combine(carpeta, "perfil.json");
        }

        public bool ExistePerfil() => File.Exists(_rutaArchivo);

        public PerfilUsuario CargarPerfil()
        {
            if (!ExistePerfil()) return new PerfilUsuario();
            try
            {
                string json = File.ReadAllText(_rutaArchivo);
                return JsonSerializer.Deserialize<PerfilUsuario>(json) ?? new PerfilUsuario();
            }
            catch { return new PerfilUsuario(); }
        }

        public void GuardarPerfil(PerfilUsuario perfil)
        {
            try
            {
                string json = JsonSerializer.Serialize(perfil, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_rutaArchivo, json);
            }
            catch (Exception ex)
            {
                throw new IOException("No se pudo guardar el perfil.", ex);
            }
        }
    }
}