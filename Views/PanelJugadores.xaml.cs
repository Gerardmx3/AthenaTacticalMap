using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using AthenaTacticalMap.Models;

namespace AthenaTacticalMap.Views
{
    public partial class PanelJugadores : UserControl
    {
        private List<Jugador> _listaOriginal = new();

        public PanelJugadores()
        {
            InitializeComponent();
        }

        public void CargarJugadores(IEnumerable<Jugador> jugadores)
        {
            _listaOriginal = jugadores.ToList();
            ListaJugadores.ItemsSource = _listaOriginal;
        }

        private void TxtBuscador_TextChanged(object sender, TextChangedEventArgs e)
        {
            string filtro = TxtBuscador.Text.ToLower();
            if (string.IsNullOrWhiteSpace(filtro))
            {
                ListaJugadores.ItemsSource = _listaOriginal;
            }
            else
            {
                ListaJugadores.ItemsSource = _listaOriginal.Where(j => j.Nombre.ToLower().Contains(filtro)).ToList();
            }
        }
    }
}