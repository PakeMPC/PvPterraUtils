using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using TShockAPI;

namespace PvPterraUtils.Utils
{
    /// <summary>
    /// Acciones diferidas que se ejecutan en el hilo principal del servidor, el único desde el que
    /// se puede tocar el estado del juego (jugadores, inventarios, PvP).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Sustituye a los <c>Task.Run</c> con <c>Task.Delay</c>: tras un <c>await</c>, el código
    /// seguía en un hilo del pool, y Terraria y TShock no están preparados para que se les toque
    /// desde dos hilos a la vez.
    /// </para>
    /// <para>
    /// <see cref="Schedule"/> se puede llamar desde cualquier hilo (por ejemplo, desde un comando
    /// escrito en la consola, que TShock ejecuta en el hilo de la consola): la acción entra en una
    /// cola segura entre hilos. <see cref="RunDue"/> la saca y la ejecuta en el hilo principal;
    /// la llama <c>PvPTerraRegion.OnGameUpdate</c> en cada tick (60 por segundo) o, sin nadie
    /// conectado, <c>PvPTerraRegion.OnEmptyServerTick</c>.
    /// </para>
    /// </remarks>
    public static class PvPTerraScheduler
    {
        /// <summary>
        /// Una acción y el momento a partir del cual se puede ejecutar.
        /// </summary>
        private struct DelayedAction
        {
            public DateTime When;
            public Action Action;
        }

        /// <summary>
        /// Acciones recién programadas, desde cualquier hilo. ConcurrentQueue admite que se llene
        /// desde un hilo y se vacíe desde otro.
        /// </summary>
        private static readonly ConcurrentQueue<DelayedAction> _incoming = new ConcurrentQueue<DelayedAction>();

        /// <summary>
        /// Acciones que esperan su momento. Solo la toca el hilo principal.
        /// </summary>
        private static readonly List<DelayedAction> _pending = new List<DelayedAction>();

        /// <summary>
        /// Programa una acción para dentro de un tiempo. Con 0, se ejecuta en el siguiente tick.
        /// </summary>
        /// <param name="delayMilliseconds">Espera mínima, en milisegundos.</param>
        /// <param name="action">Lo que se va a ejecutar, en el hilo principal.</param>
        public static void Schedule(int delayMilliseconds, Action action)
        {
            if (action == null) return;
            _incoming.Enqueue(new DelayedAction
            {
                When = DateTime.UtcNow.AddMilliseconds(Math.Max(0, delayMilliseconds)),
                Action = action
            });
        }

        /// <summary>
        /// Ejecuta las acciones a las que les ha llegado su momento, por orden de programación. Se
        /// llama en cada tick desde el hilo principal.
        /// </summary>
        /// <remarks>
        /// Una acción que programa otra la deja para un tick posterior. Si una acción lanza una
        /// excepción, se escribe en la consola y se sigue con las demás.
        /// </remarks>
        public static void RunDue()
        {
            // 1. Lo recién programado pasa a la lista de espera.
            while (_incoming.TryDequeue(out var incoming))
                _pending.Add(incoming);

            if (_pending.Count == 0) return;

            // 2. Se separan las que ya tocan, sin alterar el orden de las demás.
            DateTime now = DateTime.UtcNow;
            List<Action> due = null;
            for (int i = 0; i < _pending.Count;)
            {
                if (_pending[i].When <= now)
                {
                    (due ??= new List<Action>()).Add(_pending[i].Action);
                    _pending.RemoveAt(i);
                }
                else
                {
                    i++;
                }
            }

            if (due == null) return;

            // 3. Se ejecutan.
            foreach (var action in due)
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_SchedulerError", ex.Message, ex.StackTrace));
                }
            }
        }
    }
}