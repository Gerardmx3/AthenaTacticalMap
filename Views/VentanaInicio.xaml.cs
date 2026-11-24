using System.Windows;
using Microsoft.Win32;
using AthenaTacticalMap.Models;
using AthenaTacticalMap.Services;

namespace AthenaTacticalMap.Views
{
    public partial class VentanaInicio : Window
    {
        private string _rutaAvatar = string.Empty;

        public VentanaInicio() { InitializeComponent(); }

        private void BtnAvatar_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog { Filter = "Imagenes|*.jpg;*.jpeg;*.png" };
            if (ofd.ShowDialog() == true)
            {
                _rutaAvatar = ofd.FileName;
                MessageBox.Show("Imagen seleccionada.");
            }
        }

        private void BtnComenzar_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtNombre.Text) || string.IsNullOrWhiteSpace(TxtCompania.Text))
            {
                MessageBox.Show("Por favor, rellena todos los campos.", "Atencion");
                return;
            }

            var perfil = new PerfilUsuario { NombrePerfil = TxtNombre.Text, NombreCompania = TxtCompania.Text, RutaAvatar = _rutaAvatar };
            new GestorPerfil().GuardarPerfil(perfil);
            new MainWindow(perfil).Show();
            this.Close();
        }
    }
}