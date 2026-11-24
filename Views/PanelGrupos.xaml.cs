using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using AthenaTacticalMap.Models;
using AthenaTacticalMap.Services;

namespace AthenaTacticalMap.Views
{
    public partial class PanelGrupos : UserControl
    {
        public event Action<Grupo>? GrupoSeleccionado;
        
        private List<Grupo> _listaOriginal = new();

        public PanelGrupos()
        {
            InitializeComponent();
        }

        public void Inicializar(Jugador jugadorActual, GestorPermisos gestor, List<Grupo> todosLosGrupos)
        {
            ArgumentNullException.ThrowIfNull(jugadorActual);
            ArgumentNullException.ThrowIfNull(gestor);
            ArgumentNullException.ThrowIfNull(todosLosGrupos);

            _listaOriginal = gestor.ObtenerGruposVisibles(jugadorActual, todosLosGrupos).ToList();
            ListaGrupos.ItemsSource = _listaOriginal;
        }

        private void ListaGrupos_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ListaGrupos.SelectedItem is Grupo grupoSeleccionado)
            {
                PanelDetalles.Visibility = System.Windows.Visibility.Visible;
                TxtNombreEscuadron.Text = grupoSeleccionado.NombreEscuadron;
                TxtRadio.Text = grupoSeleccionado.Radio;
                TxtNumPersonas.Text = grupoSeleccionado.NumeroPersonas.ToString();

                GrupoSeleccionado?.Invoke(grupoSeleccionado);
            }
            else
            {
                PanelDetalles.Visibility = System.Windows.Visibility.Collapsed;
            }
        }
    }
}