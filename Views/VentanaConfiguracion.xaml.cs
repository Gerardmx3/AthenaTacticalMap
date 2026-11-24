using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using AthenaTacticalMap.Models;

namespace AthenaTacticalMap.Views
{
    public partial class VentanaConfiguracion : Window
    {
        public VentanaConfiguracion(PerfilUsuario perfil)
        {
            InitializeComponent();
            TxtPerfilNombre.Text = perfil.NombrePerfil;
            TxtPerfilCompania.Text = perfil.NombreCompania;
        }

        private void MenuConfig_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (VistaPerfil == null || VistaGrabaciones == null) return;
            int index = MenuConfig.SelectedIndex;
            VistaPerfil.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
            VistaGrabaciones.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
            if (index == 1) CargarListaGestionGrabaciones();
        }

        private void CargarListaGestionGrabaciones()
        {
            string carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AthenaTacticalMap", "Grabaciones");
            if (!Directory.Exists(carpeta)) return;

            var archivos = Directory.GetFiles(carpeta, "*.json.br")
                .Select(f => new
                {
                    RutaCompleta = f,
                    NombreArchivo = Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(f))
                })
                .ToList();
            ListaGestionGrabaciones.ItemsSource = archivos;
        }

        private void BtnEliminarGrabaciones_Click(object sender, RoutedEventArgs e)
        {
            var seleccionados = ListaGestionGrabaciones.SelectedItems.Cast<dynamic>().ToList();
            if (seleccionados.Count == 0) return;

            if (MessageBox.Show($"¿Eliminar {seleccionados.Count} grabaciones?", "Confirmar", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                foreach (var item in seleccionados)
                {
                    try { File.Delete((string)item.RutaCompleta); } catch { }
                }
                CargarListaGestionGrabaciones();
            }
        }

        private void BtnRenombrarGrabacion_Click(object sender, RoutedEventArgs e)
        {
            if (ListaGestionGrabaciones.SelectedItem == null) return;
            MessageBox.Show("Función de renombrar en desarrollo.");
        }
    }
}