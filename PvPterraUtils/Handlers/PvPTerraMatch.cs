using Newtonsoft.Json;
using PvPterraUtils.Data;
using PvPterraUtils.Models;
using PvPterraUtils.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using Terraria;
using Terraria.ID;
using TShockAPI;

namespace PvPterraUtils.Handlers
{
    /// <summary>
    /// Un cambio de /pvpregion que espera a que termine la partida en curso de su arena.
    /// </summary>
    public class PendingArenaChange
    {
        /// <summary>Qué se cambia.</summary>
        public enum ChangeKind
        {
            /// <summary>Cambiar el modo y la recompensa (assign, define o redefine).</summary>
            Update,
            /// <summary>Dejar de ser arena (remove).</summary>
            Remove,
            /// <summary>Borrar la región de TShock y la arena (delete).</summary>
            Delete
        }

        /// <summary>Qué se cambia.</summary>
        public ChangeKind Kind;
        /// <summary>Modo nuevo (solo en Update).</summary>
        public string Mode;
        /// <summary>Recompensa nueva (solo en Update); null para heredar la global.</summary>
        public string Reward;
        /// <summary>Nombre del jugador que lo pidió, para avisarle cuando se aplique.</summary>
        public string RequestedBy;
        /// <summary>Mundo en el que se pidió: delete solo borra regiones de ese.</summary>
        public int WorldId;
        /// <summary>
        /// Viene de editar el JSON a mano: el archivo ya está como tiene que quedar, y al aplicarlo
        /// no se vuelve a escribir (perdería los comentarios).
        /// </summary>
        [JsonIgnore]
        public bool FromFile;
    }

    /// <summary>
    /// Partidas de las arenas: la sala de espera, el inicio (cobro, kit, buffs y PvP), el final
    /// (ganador, devolución de la apuesta y vuelta a la sala) y los cambios de /pvpregion que
    /// esperan a que termine la partida.
    /// </summary>
    /// <remarks>
    /// Todo corre en el hilo principal: lo llaman OnGameUpdate, los paquetes de los jugadores y
    /// las acciones diferidas de <see cref="PvPTerraScheduler"/>.
    /// </remarks>
    public static class PvPTerraMatch
    {
        /// <summary>
        /// Duración que se da a los buffs de la arena, en ticks (60 por segundo): 10 s. Se renuevan
        /// cada 5 s mientras se pelea, así que no se acaban dentro y se acaban solos al salir.
        /// </summary>
        public const int ArenaBuffTicks = 600;

        /// <summary>
        /// Cambios pendientes, por arena: los de /pvpregion y los del JSON editado a mano que
        /// llegaron con una partida en curso. Los primeros están también en el disco.
        /// </summary>
        private static Dictionary<string, PendingArenaChange> _pendingChanges =
            new Dictionary<string, PendingArenaChange>();

        /// <summary>
        /// Arenas cuya partida ha terminado y esperan los 5 s del reseteo, para no anunciar el
        /// final ni programar el reseteo dos veces.
        /// </summary>
        private static readonly HashSet<string> _resetScheduled = new HashSet<string>();

        // Consultas.

        /// <summary>
        /// Los jugadores conectados que están en una arena: luchando, esperando o de espectador.
        /// Se salta a los que ya se han ido (TSPlayer en null).
        /// </summary>
        /// <param name="regionName">Nombre de la arena.</param>
        /// <returns>Los jugadores.</returns>
        public static List<PvPPlayer> PlayersIn(string regionName)
        {
            return PvPterraCore.PvPPlayers
                .Where(p => p != null && p.TSPlayer != null && p.IsInPvP && !p.IsInGlobalPvP && p.CurrentRegion == regionName)
                .ToList();
        }

        /// <summary>
        /// Si hay una partida en curso en la arena: alguien está peleando en ella (ni esperando ni
        /// de espectador). Los muertos que siguen en la partida cuentan.
        /// </summary>
        /// <param name="regionName">Nombre de la arena.</param>
        /// <returns><c>true</c> si hay luchadores.</returns>
        public static bool IsMatchActive(string regionName)
        {
            return PlayersIn(regionName).Any(p => !p.IsSpectator && !p.IsWaitingForMatch);
        }

        /// <summary>
        /// Si la partida de una arena por equipos ya ha terminado y espera los 5 s del reseteo.
        /// </summary>
        /// <param name="regionName">Nombre de la arena.</param>
        /// <returns><c>true</c> si está terminando.</returns>
        public static bool IsEnding(string regionName)
        {
            return _resetScheduled.Contains(regionName);
        }

        // Sala de espera e inicio.

        /// <summary>
        /// Decide qué pasa en la sala de espera de una arena: si hay jugadores suficientes, empieza
        /// la partida (cobra la entrada, da el kit y los buffs y enciende el PvP); si no, avisa de
        /// cuántos faltan. Se llama cuando alguien entra en la arena y cuando termina una partida.
        /// </summary>
        /// <remarks>
        /// En FFA cada jugador empieza en cuanto hay al menos dos en la arena. En los modos por
        /// equipos la partida empieza cuando hay tantos jugadores como suman los cupos, por orden
        /// de llegada, y mientras dura no entra nadie más (los que llegan, de espectadores). Si
        /// alguien no puede pagar, se le expulsa y se vuelve a evaluar, como mucho diez veces.
        /// </remarks>
        /// <param name="regionName">Nombre de la arena.</param>
        public static void UpdateMatchState(string regionName)
        {
            var rules = PvPTerraJson.GetArenaRules(regionName);
            if (rules == null) return;

            // Con un cambio de /pvpregion pendiente no empieza nadie: la arena se vacía y el cambio
            // se aplica.
            if (_pendingChanges.ContainsKey(regionName))
            {
                foreach (var p in PlayersIn(regionName).Where(p => p.IsWaitingForMatch))
                    p.TSPlayer.SendInfoMessage(PvPTerrai18n.GetString("Reg_WaitingChange"));
                return;
            }

            // Cada pasada devuelve true si ha expulsado a alguien por no poder pagar.
            for (int pass = 0; pass < 10; pass++)
            {
                bool someoneKicked = rules.IsFFA ? EvaluateFFA(regionName, rules) : EvaluateTeams(regionName, rules);
                if (!someoneKicked) break;
            }
        }

        /// <summary>
        /// Una pasada de la sala de espera en FFA.
        /// </summary>
        /// <returns><c>true</c> si ha expulsado a alguien y hay que volver a evaluar.</returns>
        private static bool EvaluateFFA(string regionName, ArenaRules rules)
        {
            // Los de la arena, esperando o peleando, sin espectadores.
            var allPlayers = PlayersIn(regionName).Where(p => !p.IsSpectator).ToList();
            var waiting = allPlayers.Where(p => p.IsWaitingForMatch).ToList();

            // Con menos de dos en total, los que esperan siguen esperando: "Esperando jugadores
            // para FFA (1/2)".
            if (allPlayers.Count < 2)
            {
                foreach (var p in waiting)
                    p.TSPlayer.SendInfoMessage(PvPTerrai18n.GetString("Reg_WaitingPlayers", rules.Mode, allPlayers.Count, 2));
                return false;
            }
            if (waiting.Count == 0) return false;

            // 1. Antes de cobrar a nadie, se comprueba que todos puedan pagar la entrada.
            var cannotPay = waiting.Where(p => !PvPTerraInventory.HasEnoughEscrow(p.TSPlayer, rules.RewardCopper)).ToList();
            if (cannotPay.Count > 0)
            {
                foreach (var p in cannotPay)
                    KickToSpawn(p, PvPTerrai18n.GetString("Reg_FFANeedFunds", PvPTerraMisc.CopperToIconTag(rules.RewardCopper)));
                return true;
            }

            // 2. Todos pueden pagar: cobro, kit, buffs y empieza su partida. En FFA la entrada se
            // gasta al entrar: no hay final en el que recuperarla.
            foreach (var p in waiting)
            {
                if (StartFighting(p, rules, isTeamMatch: false))
                    p.TSPlayer.SendSuccessMessage(PvPTerrai18n.GetString("Reg_FFAEnter"));
                else
                    KickToSpawn(p, PvPTerrai18n.GetString("Reg_FFANeedFunds", PvPTerraMisc.CopperToIconTag(rules.RewardCopper)));
            }
            return false;
        }

        /// <summary>
        /// Una pasada de la sala de espera en un modo por equipos.
        /// </summary>
        /// <returns><c>true</c> si ha expulsado a alguien y hay que volver a evaluar.</returns>
        private static bool EvaluateTeams(string regionName, ArenaRules rules)
        {
            // Con una partida en curso no hay nada que decidir.
            if (IsMatchActive(regionName)) return false;

            int requiredPlayers = rules.TeamSizes.Sum();

            // Los espectadores no ocupan plaza; los demás, por orden de llegada.
            var players = PlayersIn(regionName).Where(p => !p.IsSpectator).OrderBy(p => p.EntryTime).ToList();

            // Faltan jugadores: todos a la sala de espera, con el PvP apagado.
            if (players.Count < requiredPlayers)
            {
                foreach (var p in players)
                {
                    if (!p.IsWaitingForMatch || p.TSPlayer.TPlayer.hostile)
                    {
                        p.TSPlayer.TPlayer.hostile = false;
                        NetMessage.SendData((int)PacketTypes.TogglePvp, -1, -1, null, p.TSPlayer.Index);
                    }
                    p.IsWaitingForMatch = true;
                    p.IsSpectator = false;
                    p.TSPlayer.SendInfoMessage(PvPTerrai18n.GetString("Reg_WaitingPlayers", rules.Mode, players.Count, requiredPlayers));
                }
                return false;
            }

            // Hay jugadores suficientes. Si alguno de los que van a jugar no puede pagar, no
            // empieza nadie: se le expulsa y se vuelve a evaluar.
            var starters = players.Take(requiredPlayers).ToList();
            var cannotPay = starters.Where(p => !PvPTerraInventory.HasEnoughEscrow(p.TSPlayer, rules.RewardCopper)).ToList();
            if (cannotPay.Count > 0)
            {
                string costIcons = PvPTerraMisc.CopperToIconTag(rules.RewardCopper);
                foreach (var p in cannotPay)
                    KickToSpawn(p, PvPTerrai18n.GetString("Reg_KickNoFunds", costIcons));
                foreach (var p in players.Except(cannotPay))
                    p.TSPlayer.SendWarningMessage(PvPTerrai18n.GetString("Reg_MatchAbortedFunds"));
                return true;
            }

            // Empieza la partida para los primeros en llegar; el resto sigue en la sala.
            foreach (var p in starters)
            {
                if (!p.IsWaitingForMatch) continue;
                if (StartFighting(p, rules, isTeamMatch: true))
                    p.TSPlayer.SendSuccessMessage(PvPTerrai18n.GetString("Reg_MatchStarted", requiredPlayers, rules.Mode));
                else
                    KickToSpawn(p, PvPTerrai18n.GetString("Reg_KickNoFunds", PvPTerraMisc.CopperToIconTag(rules.RewardCopper)));
            }
            return false;
        }

        /// <summary>
        /// Pone a pelear a un jugador de la sala de espera: le cobra la entrada, le quita los buffs
        /// (con CleanBuffsOnEnter), le da el kit y los buffs de la arena y le enciende el PvP.
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <param name="rules">Reglas de la arena.</param>
        /// <param name="isTeamMatch">Si es una partida por equipos: entonces la entrada se apunta
        /// para devolvérsela si gana, o si el servidor se cierra antes del final.</param>
        /// <returns><c>false</c> si ya no puede pagar; entonces no se le ha cambiado
        /// nada.</returns>
        private static bool StartFighting(PvPPlayer p, ArenaRules rules, bool isTeamMatch)
        {
            // 1. Cobro de la entrada, antes del kit: así el dinero apostado no queda en la copia
            // del inventario.
            if (!PvPTerraInventory.TryTakeEscrow(p.TSPlayer, rules.RewardCopper)) return false;

            p.IsWaitingForMatch = false;
            p.IsSpectator = false;
            p.HasStartedMatch = true;
            p.EscrowPaid = isTeamMatch ? rules.RewardCopper : 0;

            // 2. Buffs fuera, para que nadie entre con ventaja.
            if (PvPTerraJson.Config.CleanBuffsOnEnter) ClearBuffs(p.TSPlayer);

            // 3. Vida, maná y kit de la arena. Guarda lo que le cambia y deja en el disco la copia,
            // también con la entrada pagada.
            PvPTerraInventory.ApplyPvPInventory(p, rules);

            // 4. Buffs de la arena, sin aviso.
            p.SilentBuffApply = true;
            EnforceArenaBuffs(p, rules);

            // 5. PvP encendido.
            p.TSPlayer.TPlayer.hostile = true;
            NetMessage.SendData((int)PacketTypes.TogglePvp, -1, -1, null, p.TSPlayer.Index);

            // 6. Los relojes del reabastecimiento empiezan ahora.
            p.LastItemRestoreTime = DateTime.UtcNow;
            p.LastPotionRestoreTime = DateTime.UtcNow;
            return true;
        }

        /// <summary>
        /// Saca de la arena a un jugador de la sala de espera que no puede pagar la entrada: al
        /// spawn, fuera del PvP y sin color de equipo.
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <param name="message">Aviso, ya traducido.</param>
        private static void KickToSpawn(PvPPlayer p, string message)
        {
            p.TSPlayer.Teleport(Main.spawnTileX * 16, Main.spawnTileY * 16);
            p.TSPlayer.SendErrorMessage(message);
            p.ResetPvPState();
            PvPTerraMisc.SyncPvPState(p.TSPlayer, false, "None");
        }

        // Buffs de la arena.

        /// <summary>
        /// Quita todos los buffs del jugador, en el servidor y en su cliente: el paquete PlayerBuff
        /// (50) con la lista vacía hace que el cliente los borre (con SSC lo acepta para su propio
        /// jugador).
        /// </summary>
        /// <param name="player">Jugador.</param>
        public static void ClearBuffs(TSPlayer player)
        {
            if (player == null) return;
            for (int i = 0; i < Player.maxBuffs; i++)
            {
                player.TPlayer.buffType[i] = 0;
                player.TPlayer.buffTime[i] = 0;
            }
            NetMessage.SendData((int)PacketTypes.PlayerBuff, -1, -1, null, player.Index);
        }

        /// <summary>
        /// Mantiene los buffs de la arena a un luchador: pone los que le falten y, cada 5 s,
        /// renueva todos a 10 s. Si se ha quitado alguno, se le avisa de que son obligatorios.
        /// </summary>
        /// <remarks>
        /// Se ponen con el paquete PlayerAddBuff (55), que lleva la duración. Como solo duran 10 s
        /// y se renuevan dentro, al salir de la arena se acaban solos. El aviso no sale justo
        /// después de empezar ni de revivir (<see cref="PvPPlayer.SilentBuffApply"/>), ni en los
        /// 2 s siguientes a ponerlos, mientras el cliente aún no ha devuelto su lista de buffs.
        /// </remarks>
        /// <param name="p">El luchador.</param>
        /// <param name="rules">Reglas de la arena o del PvP Global.</param>
        public static void EnforceArenaBuffs(PvPPlayer p, ArenaRules rules)
        {
            if (rules?.Buffs == null || rules.Buffs.Count == 0) return;

            var player = p.TSPlayer.TPlayer;
            if (player.dead)
            {
                p.SilentBuffApply = true;
                return;
            }

            DateTime now = DateTime.UtcNow;
            double sinceRefresh = (now - p.LastBuffRefresh).TotalSeconds;
            bool refreshAll = sinceRefresh >= 5;
            bool removedByPlayer = false;

            foreach (int buffId in rules.Buffs)
            {
                if (buffId <= 0 || buffId >= BuffID.Count) continue;

                bool missing = player.FindBuffIndex(buffId) == -1;
                if (missing || refreshAll)
                {
                    p.TSPlayer.SetBuff(buffId, ArenaBuffTicks, bypass: true);
                    if (missing && sinceRefresh > 2) removedByPlayer = true;
                }
            }

            if (refreshAll || removedByPlayer) p.LastBuffRefresh = now;

            if (removedByPlayer && !p.SilentBuffApply)
                p.TSPlayer.SendWarningMessage(PvPTerrai18n.GetString("Reg_StrictBuffs"));
            p.SilentBuffApply = false;
        }

        // Final de la partida.

        /// <summary>
        /// Comprueba si la partida de una arena por equipos ha terminado: termina cuando quedan
        /// vivos luchadores de un solo equipo, o de ninguno (empate). Anuncia el resultado,
        /// devuelve la apuesta a los ganadores que siguen vivos y, 5 s después, vacía la
        /// partida: todos vuelven a la sala de espera con su inventario.
        /// </summary>
        /// <remarks>
        /// Se llama cuando un jugador muere, cuando alguien sale de la arena y cuando un luchador
        /// se desconecta. En FFA no hace nada: allí no hay final. Tampoco si no había partida
        /// (sale alguien de la sala de espera). Mientras espera el reseteo, no vuelve a anunciar
        /// nada.
        /// </remarks>
        /// <param name="regionName">Nombre de la arena.</param>
        public static void CheckMatchWinner(string regionName)
        {
            var rules = PvPTerraJson.GetArenaRules(regionName);
            if (rules == null || rules.IsFFA) return;
            if (_resetScheduled.Contains(regionName)) return;

            // Sin partida en curso no hay final que anunciar. Los que han muerto en ella siguen
            // contando: así, si caen los últimos a la vez, es un empate.
            var players = PlayersIn(regionName);
            if (!players.Any(p => p.HasStartedMatch)) return;

            // 1. Luchadores que siguen vivos.
            var fighters = players
                .Where(p => !p.IsWaitingForMatch && !p.IsSpectator && !p.TSPlayer.TPlayer.dead)
                .ToList();

            // 2. Equipos que quedan. Sin equipo ("None"), cada jugador cuenta como un equipo.
            var activeTeams = fighters
                .Select(p => p.Team.Equals("none", StringComparison.OrdinalIgnoreCase) ? p.TSPlayer.Name : p.Team)
                .Distinct()
                .ToList();

            // 3. Termina si queda un equipo, o ninguno (empate).
            if (!((activeTeams.Count <= 1 && fighters.Count > 0) || (fighters.Count == 0 && activeTeams.Count == 0)))
                return;

            string winnerTeam = activeTeams.Count == 1 ? activeTeams[0] : string.Empty;
            string winnerNames = "";

            if (activeTeams.Count == 1)
            {
                // Los ganadores son los que siguen vivos en el equipo ganador.
                var winners = fighters
                    .Where(p => (p.Team.Equals("none", StringComparison.OrdinalIgnoreCase) ? p.TSPlayer.Name : p.Team) == winnerTeam)
                    .ToList();
                winnerNames = string.Join(", ", winners.Select(p => p.TSPlayer.Name));

                // Recuperan la entrada que pagaron (la apuntada al empezar, aunque la arena haya
                // cambiado de precio). Con el kit puesto, al devolverles el inventario; sin kit, al
                // momento.
                foreach (var winner in winners)
                {
                    int refund = winner.EscrowPaid;
                    winner.EscrowPaid = 0;
                    if (refund <= 0) continue;

                    if (winner.HasSavedInventory)
                    {
                        winner.PendingCoinReward += refund;
                    }
                    else
                    {
                        PvPTerraInventory.InjectCoins(winner.TSPlayer, refund);
                        winner.TSPlayer.SendMessage(PvPTerrai18n.GetString("Inv_RewardPending",
                            PvPTerraMisc.CopperToIconTag(refund)), 255, 215, 0);
                    }
                    PvPTerraInventory.PersistState(winner);
                }
            }

            // Anuncio traducido, en dorado, a los que están en la arena: ganadores o empate.
            string announcement = activeTeams.Count == 1
                ? PvPTerrai18n.GetString("Reg_MatchEndWinner", winnerTeam.ToUpper(), winnerNames)
                : PvPTerrai18n.GetString("Reg_MatchEndTie");
            PvPTerraMisc.BroadcastToRegion(regionName, announcement, 255, 215, 0);
            PvPTerraMisc.BroadcastToRegion(regionName, PvPTerrai18n.GetString("Reg_ResetTimer"), 255, 255, 0);

            // 4. 5 s después, se vacía la partida, en el hilo principal.
            _resetScheduled.Add(regionName);
            PvPTerraScheduler.Schedule(5000, () => ResetArena(regionName));
        }

        /// <summary>
        /// Saca de la arena a quien no sale andando: el que muere en FFA sin reingreso, y el que
        /// seguía muerto cuando su partida terminó. Estado de fuera, sin PvP ni color de equipo, y
        /// lo que tenga guardado se le devuelve en cuanto esté vivo.
        /// </summary>
        /// <param name="p">El jugador.</param>
        public static void RemoveFromArena(PvPPlayer p)
        {
            p.ResetPvPState();
            PvPTerraMisc.SyncPvPState(p.TSPlayer, false, "None");
            if (p.OriginalStatLifeMax > 0) p.NeedsInventoryRestore = true;
            PvPTerraInventory.PersistState(p);
        }

        /// <summary>
        /// Vacía la partida de una arena 5 s después de su final: los muertos salen de la arena,
        /// los vivos vuelven a la sala de espera con su inventario, se aplica el cambio de
        /// /pvpregion que estuviera pendiente y se mira si puede empezar la siguiente.
        /// </summary>
        /// <param name="regionName">Nombre de la arena.</param>
        private static void ResetArena(string regionName)
        {
            _resetScheduled.Remove(regionName);

            foreach (var p in PlayersIn(regionName))
            {
                // Los muertos salen de la arena, para no ocupar plaza en la siguiente, y recuperan
                // el inventario al revivir. Su entrada ya está perdida.
                if (p.TSPlayer.TPlayer.dead)
                {
                    RemoveFromArena(p);
                    continue;
                }

                // Espectadores por preferencia (/pvpteam spectator): siguen de espectadores, con su
                // inventario de espectador, y sin esperar, para no ocupar plaza.
                if (p.PreferredTeam.Equals("Spectator", StringComparison.OrdinalIgnoreCase))
                {
                    p.IsSpectator = true;
                    p.IsWaitingForMatch = false;
                    p.HasStartedMatch = false;
                    p.TSPlayer.TPlayer.hostile = false;
                    NetMessage.SendData((int)PacketTypes.TogglePvp, -1, -1, null, p.TSPlayer.Index);
                    continue;
                }

                // Los demás (luchadores vivos y espectadores que no lo eligieron), a la sala de
                // espera, con el PvP apagado.
                bool fought = p.HasStartedMatch;
                p.IsSpectator = false;
                p.IsWaitingForMatch = true;
                p.HasStartedMatch = false;
                p.EscrowPaid = 0;
                p.TSPlayer.TPlayer.hostile = false;
                NetMessage.SendData((int)PacketTypes.TogglePvp, -1, -1, null, p.TSPlayer.Index);

                // Inventario original de vuelta y, si peleó, sin los buffs de la partida.
                if (PvPTerraInventory.RestoreOriginalInventory(p))
                    p.TSPlayer.SendSuccessMessage(PvPTerrai18n.GetString("Inv_RestoreSuccess"));
                else
                    PvPTerraInventory.PersistState(p);
                if (fought && PvPTerraJson.Config.CleanBuffsOnEnter) ClearBuffs(p.TSPlayer);
            }

            // La sala queda lista: se aplica el cambio pendiente, si lo hay, y puede empezar la
            // siguiente partida.
            ApplyPendingChange(regionName);
            UpdateMatchState(regionName);
        }

        // Cambios de /pvpregion.

        /// <summary>
        /// Pide un cambio de /pvpregion sobre una arena: si no tiene una partida en curso, se
        /// aplica ya; si la tiene, se aplaza hasta que termine (sustituyendo a otro cambio
        /// pendiente).
        /// </summary>
        /// <param name="regionName">Nombre de la arena.</param>
        /// <param name="change">El cambio.</param>
        /// <param name="requester">Quien lo pide, para avisarle.</param>
        /// <returns><c>true</c> si se ha aplicado ya; <c>false</c> si se ha aplazado.</returns>
        public static bool RequestChange(string regionName, PendingArenaChange change, TSPlayer requester)
        {
            change.RequestedBy = requester?.Name;
            change.WorldId = Main.worldID;
            if (!IsMatchActive(regionName) && !_resetScheduled.Contains(regionName))
            {
                // Sustituye al que siguiera esperando a que se arregle el JSON.
                _pendingChanges.Remove(regionName);
                ApplyChange(regionName, change, requester, deferred: false);
                SavePendingChanges();
                return true;
            }

            _pendingChanges[regionName] = change;
            SavePendingChanges();
            requester?.SendWarningMessage(PvPTerrai18n.GetString("Cmd_Reg_Deferred", regionName));
            return false;
        }

        /// <summary>
        /// Lee los cambios que esperaban al final de una partida cuando el servidor se cerró. La
        /// llama Initialize; se aplican con el mundo ya cargado (<see cref="ApplyPendingChanges"/>).
        /// </summary>
        public static void LoadPendingChanges()
        {
            _pendingChanges = PvPTerraJson.LoadPendingChanges();
        }

        /// <summary>
        /// Guarda en el disco los cambios pendientes, salvo los que ya están en el JSON.
        /// </summary>
        private static void SavePendingChanges()
        {
            PvPTerraJson.SavePendingChanges(_pendingChanges.Where(c => !c.Value.FromFile).ToDictionary(c => c.Key, c => c.Value));
        }

        /// <summary>
        /// Escribe la configuración en uso en el JSON. Puede llevar arenas que se quitaron o
        /// cambiaron a mano y siguen como estaban hasta que termine su partida: desde ahora, el
        /// archivo ya no tiene esos cambios, y se guardan con los demás pendientes.
        /// </summary>
        /// <returns><c>true</c> si se ha guardado.</returns>
        public static bool SaveConfig()
        {
            if (!PvPTerraJson.SaveConfig()) return false;
            foreach (var change in _pendingChanges.Values) change.FromFile = false;
            SavePendingChanges();
            return true;
        }

        /// <summary>
        /// Vuelve a leer el JSON (/reload y /pvpreload). Si a una arena con una partida en curso se
        /// la ha quitado del archivo, o se le ha cambiado el modo o la recompensa, sigue como estaba
        /// hasta que termine, igual que con /pvpregion. Las demás cambian al momento.
        /// </summary>
        /// <returns>El resultado de la carga, con un aviso por cada arena que espera.</returns>
        public static ConfigLoadResult ReloadConfig()
        {
            var before = PvPTerraJson.Config?.RegionConfigs;
            var result = PvPTerraJson.LoadConfig();
            if (!result.Success || before == null) return result;

            var configs = PvPTerraJson.Config.RegionConfigs;
            foreach (var (name, old) in before)
            {
                bool exists = configs.TryGetValue(name, out var arena);
                if (exists && arena.Mode == old.Mode && arena.PvPreward == old.PvPreward)
                {
                    // Igual que ahora: si esperaba un cambio del archivo, se ha echado atrás.
                    if (_pendingChanges.TryGetValue(name, out var undone) && undone.FromFile) _pendingChanges.Remove(name);
                    continue;
                }

                var change = new PendingArenaChange
                {
                    Kind = exists ? PendingArenaChange.ChangeKind.Update : PendingArenaChange.ChangeKind.Remove,
                    Mode = arena?.Mode,
                    Reward = arena?.PvPreward,
                    WorldId = Main.worldID,
                    FromFile = true
                };

                if (!IsMatchActive(name) && !IsEnding(name))
                {
                    RelocatePlayers(name, change.Kind);
                    continue;
                }

                // Sigue como estaba. Si ya esperaba a borrarse del todo, eso es lo que vale.
                if (exists)
                {
                    arena.Mode = old.Mode;
                    arena.PvPreward = old.PvPreward;
                }
                else
                {
                    configs[name] = old;
                }
                if (!_pendingChanges.TryGetValue(name, out var waiting) || waiting.Kind != PendingArenaChange.ChangeKind.Delete)
                    _pendingChanges[name] = change;
                result.Warnings.Add(PvPTerrai18n.GetString("Cmd_Reg_Deferred", name));
                TShock.Log.ConsoleInfo(PvPTerrai18n.GetString("Cmd_Reg_Deferred", name));
            }
            SavePendingChanges();
            return result;
        }

        /// <summary>
        /// Si una arena tiene un cambio pendiente.
        /// </summary>
        public static bool HasPendingChange(string regionName)
        {
            return _pendingChanges.ContainsKey(regionName);
        }

        /// <summary>
        /// Aplica los cambios pendientes de las arenas que ya no tienen partida en curso. La llama
        /// OnGameUpdate en cada pasada; en las arenas FFA, que no tienen final, es lo que aplica el
        /// cambio cuando el último luchador sale. También al arrancar, con los que quedaron de la
        /// vez anterior.
        /// </summary>
        public static void ApplyPendingChanges()
        {
            if (_pendingChanges.Count == 0) return;
            foreach (string regionName in _pendingChanges.Keys.ToList())
            {
                if (!IsMatchActive(regionName) && !_resetScheduled.Contains(regionName))
                    ApplyPendingChange(regionName);
            }
        }

        /// <summary>
        /// Aplica el cambio pendiente de una arena, si lo tiene. Mientras el JSON tenga un error no
        /// se podría guardar: espera a que se arregle.
        /// </summary>
        private static void ApplyPendingChange(string regionName)
        {
            if (!_pendingChanges.TryGetValue(regionName, out var change)) return;
            if (PvPTerraJson.ConfigFileHasErrors) return;
            _pendingChanges.Remove(regionName);

            // Una región con el mismo nombre en otro mundo no es la que se pidió borrar.
            if (change.Kind == PendingArenaChange.ChangeKind.Delete && change.WorldId != Main.worldID)
                change.Kind = PendingArenaChange.ChangeKind.Remove;

            var requester = TShock.Players.FirstOrDefault(p => p != null && p.Active && p.Name == change.RequestedBy);
            ApplyChange(regionName, change, requester, deferred: true);
            SavePendingChanges();
        }

        /// <summary>
        /// Aplica un cambio de /pvpregion: lo hace en la configuración, la guarda y coloca a los
        /// jugadores que estén en la arena (sala de espera y espectadores).
        /// </summary>
        /// <param name="regionName">Nombre de la arena.</param>
        /// <param name="change">El cambio.</param>
        /// <param name="requester">Quien lo pidió, si sigue conectado; null si no.</param>
        /// <param name="deferred">Si estaba aplazado: entonces se avisa a quien lo pidió y en la
        /// consola. Si no, el aviso lo da el propio comando.</param>
        private static void ApplyChange(string regionName, PendingArenaChange change, TSPlayer requester, bool deferred)
        {
            var configs = PvPTerraJson.Config.RegionConfigs;

            if (change.Kind == PendingArenaChange.ChangeKind.Update)
            {
                // Modo y recompensa nuevos; el resto de la configuración de la arena se queda. Si
                // la arena ya no existe (otro cambio la quitó), se crea.
                if (!configs.TryGetValue(regionName, out var arena) || arena == null)
                    configs[regionName] = arena = new RegionSettings();
                arena.Mode = change.Mode;
                arena.PvPreward = change.Reward;
            }
            else
            {
                // Remove y delete: deja de ser arena. Delete borra además la región de TShock (el
                // permiso para hacerlo se comprobó al pedirlo).
                configs.Remove(regionName);
                if (change.Kind == PendingArenaChange.ChangeKind.Delete)
                    TShock.Regions.DeleteRegion(regionName);
            }

            if (!change.FromFile && !SaveConfig())
                requester?.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_SaveFailed"));

            RelocatePlayers(regionName, change.Kind);

            // Aviso a los que siguen en la arena y, si estaba aplazado, a quien lo pidió y a la
            // consola.
            string notice = PvPTerrai18n.GetString("Reg_ChangeApplied", regionName);
            PvPTerraMisc.BroadcastToRegion(regionName, notice, 255, 255, 0);
            if (deferred)
            {
                requester?.SendSuccessMessage(notice);
                TShock.Log.ConsoleInfo(notice);
            }
        }

        /// <summary>
        /// Coloca a los que están en una arena que acaba de cambiar. Si sigue siendo arena, los de
        /// la sala de espera se reparten otra vez, con el modo nuevo, y los que no caben vuelven al
        /// spawn; si ya no lo es, salen todos.
        /// </summary>
        /// <param name="regionName">Nombre de la arena.</param>
        /// <param name="kind">Qué ha cambiado.</param>
        private static void RelocatePlayers(string regionName, PendingArenaChange.ChangeKind kind)
        {
            var playersInside = PlayersIn(regionName);
            if (kind != PendingArenaChange.ChangeKind.Update)
            {
                foreach (var p in playersInside)
                    ForceExitArena(p, regionName);
                return;
            }

            var rules = PvPTerraJson.GetArenaRules(regionName);
            foreach (var p in playersInside.Where(p => p.IsWaitingForMatch).OrderBy(p => p.EntryTime))
            {
                if (PvPterraCore.AssignPlayerTeam(p, rules.Mode, regionName))
                    PvPTerraMisc.SyncPvPState(p.TSPlayer, false, p.Team);
                else
                    KickToSpawn(p, PvPTerrai18n.GetString("Reg_ArenaFull", rules.Mode));
            }
            UpdateMatchState(regionName);
        }

        /// <summary>
        /// Saca de una arena que ha dejado de serlo a un jugador que estaba dentro: le devuelve su
        /// inventario (o lo deja pendiente, si está muerto), le pone el estado de fuera y le avisa.
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <param name="regionName">Nombre de la arena.</param>
        private static void ForceExitArena(PvPPlayer p, string regionName)
        {
            var tsPlayer = p.TSPlayer;
            p.ResetPvPState();
            PvPTerraMisc.SyncPvPState(tsPlayer, false, "None");

            if (tsPlayer.TPlayer.dead)
            {
                if (p.OriginalStatLifeMax > 0) p.NeedsInventoryRestore = true;
                PvPTerraInventory.PersistState(p);
            }
            else if (!PvPTerraInventory.RestoreOriginalInventory(p))
            {
                PvPTerraInventory.PersistState(p);
            }

            tsPlayer.SendInfoMessage(PvPTerrai18n.GetString("Reg_ArenaClosed", regionName));
        }
    }
}