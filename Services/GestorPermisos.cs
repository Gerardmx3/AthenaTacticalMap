using System;
using System.Collections.Generic;
using System.Linq;
using AthenaTacticalMap.Models;

namespace AthenaTacticalMap.Services
{
    public class GestorPermisos
    {
        public IEnumerable<Jugador> ObtenerJugadoresVisibles(Jugador observador, IEnumerable<Jugador> todosLosJugadores)
        {
            ArgumentNullException.ThrowIfNull(observador);
            ArgumentNullException.ThrowIfNull(todosLosJugadores);

            return todosLosJugadores.Where(jugador => observador.Rol switch
            {
                RolJugador.Capitan => true,
                RolJugador.Lider =>
                    !string.IsNullOrWhiteSpace(observador.GrupoId) &&
                    observador.GrupoId == jugador.GrupoId,
                RolJugador.Raso =>
                    !string.IsNullOrWhiteSpace(observador.Id) &&
                    observador.Id == jugador.Id,
                _ => false
            }).ToArray();
        }

        public IEnumerable<Grupo> ObtenerGruposVisibles(Jugador observador, IEnumerable<Grupo> todosLosGrupos)
        {
            ArgumentNullException.ThrowIfNull(observador);
            ArgumentNullException.ThrowIfNull(todosLosGrupos);

            if (observador.Rol == RolJugador.Capitan)
            {
                return todosLosGrupos.ToArray();
            }

            if (observador.Rol != RolJugador.Lider || string.IsNullOrWhiteSpace(observador.GrupoId))
            {
                return Array.Empty<Grupo>();
            }

            return todosLosGrupos
                .Where(grupo => grupo.Id == observador.GrupoId)
                .ToArray();
        }
    }
}