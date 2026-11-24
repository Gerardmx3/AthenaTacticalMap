using System.Windows;
using System.Windows.Controls;

namespace AthenaTacticalMap.Views
{
    public partial class ColorPickerDialog : Window
    {
        public string SelectedColor => (SelectorColor.SelectedItem as ComboBoxItem)?.Tag as string ?? "#FFE53935";

        public ColorPickerDialog()
        {
            InitializeComponent();
        }

        private void Aceptar_Click(object sender, RoutedEventArgs e)
        {
            if (SelectorColor.SelectedItem is not ComboBoxItem { Tag: string })
            {
                MessageBox.Show(this, "Selecciona un color válido.", "Cambiar color",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            DialogResult = true;
        }
    }
}
