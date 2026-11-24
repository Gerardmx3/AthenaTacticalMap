using System;
using System.Windows;
using System.Windows.Controls;

namespace AthenaTacticalMap.Views
{
    public partial class MarkerDialog : Window
    {
        private static readonly string[] Marcadores =
        {
            "b_air", "b_antiair", "b_armor", "b_art", "b_hq", "b_inf", "b_installation",
            "b_maint", "b_mech_inf", "b_med", "b_mortar", "b_motor_inf", "b_naval", "b_plane",
            "b_recon", "b_service", "b_support", "b_uav", "b_unknown",
            "o_air", "o_antiair", "o_armor", "o_art", "o_hq", "o_inf", "o_installation",
            "o_maint", "o_mech_inf", "o_med", "o_mortar", "o_motor_inf", "o_naval", "o_plane",
            "o_recon", "o_service", "o_signal", "o_support", "o_uav", "o_unknown",
            "n_air", "n_antiair", "n_armor", "n_art", "n_hq", "n_inf", "n_installation",
            "n_maint", "n_mech_inf", "n_med", "n_mortar", "n_motor_inf", "n_naval", "n_plane",
            "n_recon", "n_service", "n_support", "n_uav", "n_unknown",
            "c_air", "c_car", "c_plane", "c_ship", "c_unknown",
            "group_0", "group_1", "group_2", "group_3", "group_4", "group_5", "group_6",
            "group_7", "group_8", "group_9", "group_10", "group_11",
            "respawn_air_ca", "respawn_armor_ca", "respawn_inf_ca", "respawn_motor_ca",
            "respawn_naval_ca", "respawn_para_ca", "respawn_plane_ca", "respawn_unknown_ca",
            "u_installation"
        };

        public string Descripcion => TxtDescripcion.Text.Trim();
        public string TipoMarcador => SelectorMarcador.SelectedItem as string ?? "b_inf";
        public string ColorHex => (SelectorColor.SelectedItem as ComboBoxItem)?.Tag as string ?? "#FF2040FF";
        public double Direccion => SliderDireccion.Value;
        public double Escala => SliderEscala.Value;
        public bool IncluirTimestamp => CheckTimestamp.IsChecked == true;
        public string Canal => (SelectorCanal.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Canal lateral";
        public bool EliminarSolicitado { get; private set; }

        public MarkerDialog()
        {
            InitializeComponent();
            SelectorMarcador.ItemsSource = Marcadores;
            SelectorMarcador.SelectedItem = "b_inf";
            TxtDescripcion.Focus();
        }

        public void CargarEdicion(string tipo, string descripcion, string colorHex, double direccion,
            double escala, bool incluirTimestamp, string canal)
        {
            TxtTitulo.Text = "EDITAR MARCADOR";
            BtnEliminar.Visibility = Visibility.Visible;
            TxtDescripcion.Text = descripcion;
            SelectorMarcador.SelectedItem = tipo;
            SelectorColor.SelectedItem = SelectorColor.Items
                .OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag as string, colorHex, StringComparison.OrdinalIgnoreCase));
            SliderDireccion.Value = Math.Clamp(direccion, SliderDireccion.Minimum, SliderDireccion.Maximum);
            SliderEscala.Value = Math.Clamp(escala, SliderEscala.Minimum, SliderEscala.Maximum);
            CheckTimestamp.IsChecked = incluirTimestamp;
            SelectorCanal.SelectedItem = SelectorCanal.Items
                .OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Content?.ToString(), canal, StringComparison.Ordinal));
        }

        private void SliderDireccion_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (TxtDireccion != null)
            {
                TxtDireccion.Text = $"{Math.Round(e.NewValue):0}°";
            }
        }

        private void SliderEscala_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (TxtEscala != null)
            {
                TxtEscala.Text = e.NewValue.ToString("0.0");
            }
        }

        private void Aceptar_Click(object sender, RoutedEventArgs e)
        {
            if (SelectorMarcador.SelectedItem == null)
            {
                MessageBox.Show(this, "Selecciona un símbolo para el marcador.", "Marcador",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            DialogResult = true;
        }

        private void Eliminar_Click(object sender, RoutedEventArgs e)
        {
            EliminarSolicitado = true;
            DialogResult = true;
        }
    }
}
