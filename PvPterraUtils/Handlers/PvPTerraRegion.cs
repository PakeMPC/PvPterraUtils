using PvPterraUtils.Data;
using PvPterraUtils.Models;
using PvPterraUtils.Utils;
using System;
using System.Linq;
using Terraria;
using TShockAPI;

namespace PvPterraUtils.Handlers
{
    /// <summary>
    /// Vigila quién entra y sale de las arenas y mantiene a cada jugador dentro: el PvP según la
    /// fase, su equipo, los buffs y el reabastecimiento, y el castigo por huir. La partida en sí
    /// (sala de espera, inicio y final) está en <see cref="PvPTerraMatch"/>.
    /// </summary>
    public class PvPTerraRegion
    {
        /// <summary>
        /// Hasta cuántos bloques del borde de la arena vale la gracia al salir. Más lejos (un
        /// teletransporte, /home...) sale al momento, para que nadie se lleve el kit a su base.
        /// </summary>
        private const int ExitGraceMaxTiles = 50;

        /// <summary>
        /// Última pasada de <see cref="OnGameUpdate"/> (en UTC), para trabajar como mucho cada
        /// 500 ms.
        /// </summary>
        private static DateTime _lastCheck = DateTime.MinValue;

        /// <summary>
        /// Lo que hace falta de <see cref="OnGameUpdate"/> cuando no hay nadie conectado: las
        /// acciones diferidas (entre ellas, los comandos de la consola) y los cambios de arenas
        /// pendientes.
        /// </summary>
        /// <remarks>
        /// Sin jugadores dentro, Terraria no actualiza el mundo y no hay GameUpdate, pero su bucle
        /// principal sigue y lanza este evento en cada vuelta, en el mismo hilo. También lo lanza
        /// con jugadores; entonces no se hace nada aquí.
        /// </remarks>
        public static void OnEmptyServerTick()
        {
            if (Netplay.HasFullyConnectedClients) return;

            DateTime now = DateTime.UtcNow;
            if ((now - _lastCheck).TotalMilliseconds >= 500)
            {
                _lastCheck = now;
                // Por la cola, que escribe los errores en la consola: aquí nadie más los recoge, y
                // uno sin recoger cerraría el servidor.
                PvPTerraScheduler.Schedule(0, PvPTerraMatch.ApplyPendingChanges);
            }
            PvPTerraScheduler.RunDue();
        }

        /// <summary>
        /// Hook GameUpdate: se ejecuta en cada tick del servidor, en su hilo principal. En cada
        /// tick ejecuta las acciones diferidas; además, como mucho una vez cada 500 ms, completa
        /// para cada jugador lo pendiente al revivir, le mantiene dentro de la arena o del PvP
        /// Global y detecta si entra en una arena o sale de ella.
        /// </summary>
        /// <param name="args">No se usa.</param>
        public static void OnGameUpdate(EventArgs args)
        {
            // Las acciones diferidas (reseteo de las partidas, recuperación al iniciar sesión...),
            // en cada tick y en este hilo. Sin nadie conectado las ejecuta OnEmptyServerTick.
            PvPTerraScheduler.RunDue();

            // Para no cargar la CPU, el resto se hace como mucho una vez cada 500 ms. Con la hora
            // UTC, que no retrocede al acabar el horario de verano.
            DateTime now = DateTime.UtcNow;
            if ((now - _lastCheck).TotalMilliseconds < 500)
                return;
            _lastCheck = now;

            // Cambios de /pvpregion que esperaban a que terminara una partida.
            PvPTerraMatch.ApplyPendingChanges();

            // Objetos del suelo reservados para quien ya no puede recogerlos.
            PvPTerraCombat.ReleaseReservedItems();

            ArenaRules globalRules = PvPTerraGlobal.Active ? PvPTerraGlobal.Rules : null;

            foreach (var pvpPlayer in PvPterraCore.PvPPlayers)
            {
                // Se saltan los huecos vacíos y los de quien ya se fue (TSPlayer en null).
                if (pvpPlayer == null || pvpPlayer.TSPlayer == null || !pvpPlayer.TSPlayer.Active)
                    continue;

                // Recién llegado: antes de entrar en ningún sitio, FinishLogin tiene que devolverle
                // lo que tuviera en la copia del disco.
                if (pvpPlayer.AwaitingLoginRecovery) continue;

                var tsPlayer = pvpPlayer.TSPlayer;
                bool isDead = tsPlayer.TPlayer.dead;

                // Al revivir: el inventario original, si quedó pendiente al morir o al salir.
                if (pvpPlayer.NeedsInventoryRestore && !isDead)
                {
                    pvpPlayer.NeedsInventoryRestore = false;
                    if (PvPTerraInventory.RestoreOriginalInventory(pvpPlayer))
                        tsPlayer.SendSuccessMessage(PvPTerrai18n.GetString("Reg_RespawnRestore"));
                }

                // Al revivir como espectador, tras morir en una partida por equipos sin
                // AllowBackOnDeath: se le da el inventario de espectador, con la Scrying Orb.
                if (pvpPlayer.IsSpectator && !isDead && pvpPlayer.IsInPvP)
                {
                    // Solo si aún no tiene la Scrying Orb en el primer hueco, para no aplicarlo dos
                    // veces (los espectadores no pueden mover objetos).
                    if (tsPlayer.TPlayer.inventory[0].type != 5644)
                    {
                        PvPTerraInventory.ApplySpectatorInventory(pvpPlayer);
                        tsPlayer.SendErrorMessage(PvPTerrai18n.GetString("Reg_SpectatorEliminated"));
                    }
                }

                // Al revivir con AllowBackOnDeath: al centro de la arena, si la partida sigue.
                if (pvpPlayer.PendingRespawnTeleport && !isDead)
                {
                    pvpPlayer.PendingRespawnTeleport = false;

                    // La partida sigue si alguien de esa arena está peleando. Él mismo cuenta,
                    // salvo que el reseteo de fin de partida ya le haya sacado.
                    bool isMatchActive = PvPTerraMatch.IsMatchActive(pvpPlayer.CurrentRegion);

                    if (isMatchActive && !string.IsNullOrEmpty(pvpPlayer.CurrentRegion))
                    {
                        var region = TShock.Regions.GetRegionByName(pvpPlayer.CurrentRegion);
                        if (region != null)
                        {
                            tsPlayer.Teleport(region.Area.Center.X * 16, region.Area.Center.Y * 16);
                            // 3 s sin vigilar su región: el viaje no cuenta como salida (ni castigo
                            // por huir).
                            pvpPlayer.IgnoreRegionChangesUntil = now.AddSeconds(3);
                        }
                    }
                    else
                    {
                        // La partida terminó mientras estaba muerto: sale de la arena. La pasada
                        // siguiente le devuelve su inventario antes de mirar en qué región está.
                        PvPTerraMatch.RemoveFromArena(pvpPlayer);
                        continue;
                    }
                }

                // En el PvP Global: equipo, PvP, buffs y reabastecimiento.
                if (pvpPlayer.IsInGlobalPvP && globalRules != null)
                {
                    EnforceAssignedTeam(pvpPlayer);
                    PvPTerraGlobal.Maintain(pvpPlayer, globalRules);
                }
                // Dentro de una arena: equipo, PvP según la fase, buffs y reabastecimiento.
                else if (pvpPlayer.IsInPvP)
                {
                    EnforceAssignedTeam(pvpPlayer);

                    // PvP según la fase: apagado en la sala de espera y de espectador, encendido en
                    // la partida. A los muertos no se les toca: su estado lo lleva Terraria.
                    bool isFighter = !pvpPlayer.IsWaitingForMatch && !pvpPlayer.IsSpectator;
                    if (!isDead && tsPlayer.TPlayer.hostile != isFighter)
                    {
                        tsPlayer.TPlayer.hostile = isFighter;
                        NetMessage.SendData((int)PacketTypes.TogglePvp, -1, -1, null, tsPlayer.Index);
                    }

                    // Buffs y reabastecimiento, solo durante la partida.
                    if (isFighter)
                    {
                        var rules = PvPTerraJson.GetArenaRules(pvpPlayer.CurrentRegion);
                        if (rules != null)
                        {
                            PvPTerraMatch.EnforceArenaBuffs(pvpPlayer, rules);
                            PvPTerraInventory.CheckAndRestock(pvpPlayer, rules);
                        }
                    }
                }

                // Cambios de región: salida de una arena, entrada en otra, o las dos.

                // Muertos y jugadores en los 3 s de gracia tras el teletransporte de reingreso: sus
                // cambios de región no cuentan (reaparecer o viajar no es salir de la arena).
                if (isDead || now < pvpPlayer.IgnoreRegionChangesUntil)
                {
                    // Si ha muerto fuera, en el margen para volver, ya no hay a qué volver.
                    if (isDead) pvpPlayer.ExitGraceUntil = DateTime.MinValue;
                    continue;
                }

                string currentRegionName = LookupRegion(pvpPlayer, now);

                if (pvpPlayer.CurrentRegion != currentRegionName)
                {
                    string oldRegion = pvpPlayer.CurrentRegion;
                    bool isNewRegionArena = !string.IsNullOrEmpty(currentRegionName)
                        && PvPTerraJson.Config.RegionConfigs.ContainsKey(currentRegionName);

                    if (pvpPlayer.IsInGlobalPvP)
                    {
                        // En el PvP Global, cambiar de región no es salir de nada. Si entra en una
                        // arena, deja el PvP Global (con su inventario de vuelta) y entra en ella.
                        if (isNewRegionArena)
                        {
                            PvPTerraGlobal.Leave(pvpPlayer);
                            tsPlayer.SendInfoMessage(PvPTerrai18n.GetString("Global_EnterArena"));
                            EnterPvPRegion(pvpPlayer, currentRegionName);
                        }
                        else
                        {
                            pvpPlayer.CurrentRegion = currentRegionName;
                        }
                    }
                    else
                    {
                        // La salida se decide por IsInPvP y no por la configuración: así se procesa
                        // aunque un administrador haya quitado la arena con el jugador dentro.
                        // Primero la salida, siempre; también al pasar de una arena a otra.
                        if (pvpPlayer.IsInPvP)
                        {
                            // Si acaba de cruzar el borde, puede seguir unos segundos más.
                            if (!isNewRegionArena && HoldExit(pvpPlayer, now)) continue;
                            ProcessRegionExit(pvpPlayer, oldRegion, tsPlayer);
                        }

                        // Después, la llegada: a una arena, o fuera, donde solo se apunta el nombre
                        // para detectar el próximo cambio.
                        if (isNewRegionArena)
                            EnterPvPRegion(pvpPlayer, currentRegionName);
                        else
                            pvpPlayer.CurrentRegion = currentRegionName;
                    }
                }
                else if (pvpPlayer.InExitGrace)
                {
                    // Ha vuelto a la arena a tiempo: sigue en la partida como si nada.
                    pvpPlayer.ExitGraceUntil = DateTime.MinValue;
                    tsPlayer.SendSuccessMessage(PvPTerrai18n.GetString("Reg_GraceBack"));
                }

                // Con el PvP Global encendido, quien está fuera de las arenas entra en él (al salir
                // de una arena, al revivir...).
                if (PvPTerraGlobal.Active && !pvpPlayer.IsInPvP)
                    PvPTerraGlobal.TryJoin(pvpPlayer, notifyNoAccount: false);
            }
        }

        /// <summary>
        /// Gracia al salir (PvPExitGracePeriod): quien pelea y cruza el borde sin estar en combate
        /// sigue en la partida unos segundos, con el PvP, los buffs y el kit, por si vuelve.
        /// </summary>
        /// <remarks>
        /// Así no se puede entrar y salir para esquivar un golpe. Si en ese margen entra en combate
        /// y no vuelve, su salida cuenta como huida (<see cref="ProcessRegionExit"/>). No hay gracia
        /// para quien sale ya en combate (muere), para los que esperan o miran, si la partida ha
        /// terminado, ni lejos de la arena.
        /// </remarks>
        /// <param name="p">El jugador, fuera de su arena.</param>
        /// <param name="now">Hora actual, en UTC.</param>
        /// <returns><c>true</c> si todavía no hay que procesar su salida.</returns>
        private static bool HoldExit(PvPPlayer p, DateTime now)
        {
            int seconds = PvPTerraJson.Config.PvPExitGracePeriod;
            string arena = p.CurrentRegion;
            if (seconds <= 0 || p.IsWaitingForMatch || p.IsSpectator) return false;
            if (PvPTerraJson.GetArenaRules(arena) == null || PvPTerraMatch.IsEnding(arena)) return false;
            if (!IsNearRegion(p.TSPlayer, arena, ExitGraceMaxTiles)) return false;

            // Ya estaba fuera: hasta que se le acabe el tiempo.
            if (p.InExitGrace) return now < p.ExitGraceUntil;

            // Acaba de cruzar el borde.
            if (IsFleeing(p, arena)) return false;
            p.ExitGraceUntil = now.AddSeconds(seconds);
            p.TSPlayer.SendWarningMessage(PvPTerrai18n.GetString("Reg_GraceStart", arena, seconds));
            return true;
        }

        /// <summary>
        /// Si el jugador está a esa distancia, o menos, del borde de una región (o dentro).
        /// </summary>
        /// <param name="player">El jugador.</param>
        /// <param name="regionName">Nombre de la región.</param>
        /// <param name="maxTiles">Distancia máxima, en bloques, en horizontal y en vertical.</param>
        /// <returns><c>false</c> también si la región ya no existe.</returns>
        private static bool IsNearRegion(TSPlayer player, string regionName, int maxTiles)
        {
            var region = TShock.Regions.GetRegionByName(regionName);
            if (region == null) return false;

            var area = region.Area;
            return player.TileX >= area.Left - maxTiles && player.TileX <= area.Right + maxTiles
                && player.TileY >= area.Top - maxTiles && player.TileY <= area.Bottom + maxTiles;
        }

        /// <summary>
        /// Si salir ahora de la arena es huir: está peleando, en combate, y quedan enemigos vivos.
        /// El que ya murió en la partida y revive fuera es espectador, y no huye.
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <param name="arena">La arena de la que sale.</param>
        /// <returns><c>true</c> si es una huida.</returns>
        private static bool IsFleeing(PvPPlayer p, string arena)
        {
            if (p.IsWaitingForMatch || p.IsSpectator || !p.InCombat || p.TSPlayer.TPlayer.dead) return false;

            // Si la arena ya no está en la configuración, rules es null: se trata como FFA. Por
            // equipos, enemigo es otro equipo; en FFA, cualquiera.
            var rules = PvPTerraJson.GetArenaRules(arena);
            bool byTeams = rules != null && !rules.IsFFA;
            return PvPTerraMatch.PlayersIn(arena).Any(e =>
                e != p && !e.IsSpectator && !e.IsWaitingForMatch && !e.TSPlayer.TPlayer.dead
                && (!byTeams || e.Team != p.Team));
        }

        /// <summary>
        /// Región de TShock en la que está el jugador; si se solapan varias, la de mayor Z
        /// (prioridad). Para no buscarla en cada pasada, se reutiliza la última si no se ha movido
        /// de bloque y no han pasado 3 s.
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <param name="now">Hora actual, en UTC.</param>
        /// <returns>El nombre de la región, o vacío si no está en ninguna.</returns>
        private static string LookupRegion(PvPPlayer p, DateTime now)
        {
            var tsPlayer = p.TSPlayer;
            if (tsPlayer.TileX == p.LastLookupTileX && tsPlayer.TileY == p.LastLookupTileY
                && (now - p.LastLookupTime).TotalSeconds < 3)
                return p.LastLookupRegion;

            var top = TShock.Regions.GetTopRegion(TShock.Regions.InAreaRegion(tsPlayer.TileX, tsPlayer.TileY));
            p.LastLookupRegion = top != null ? top.Name : string.Empty;
            p.LastLookupTileX = tsPlayer.TileX;
            p.LastLookupTileY = tsPlayer.TileY;
            p.LastLookupTime = now;
            return p.LastLookupRegion;
        }

        /// <summary>
        /// Devuelve al jugador al equipo que le asignó el plugin si el cliente lo ha cambiado.
        /// Corre en cada pasada de <see cref="OnGameUpdate"/> para los que están en el PvP. Es el
        /// único sitio que lo hace en cada pasada; <c>PvPTerraCombat.HandleTeamChange</c>, además,
        /// rechaza el cambio en cuanto llega.
        /// </summary>
        /// <param name="pvpPlayer">El jugador.</param>
        private static void EnforceAssignedTeam(PvPPlayer pvpPlayer)
        {
            int assignedTeam = PvPTerraMisc.GetTeamIdFromName(pvpPlayer.Team);

            if (pvpPlayer.TSPlayer.TPlayer.team != assignedTeam)
            {
                // Se corrige en el servidor y se envía a los clientes, para que lo vean al momento.
                pvpPlayer.TSPlayer.TPlayer.team = assignedTeam;
                NetMessage.SendData((int)PacketTypes.PlayerTeam, -1, -1, null, pvpPlayer.TSPlayer.Index);
                pvpPlayer.TSPlayer.SendErrorMessage(PvPTerrai18n.GetString("Reg_TeamRestored"));
            }
        }

        /// <summary>
        /// Entrada en una arena. Hace falta cuenta. Si hay una partida por equipos en curso, o el
        /// jugador lo eligió con /pvpteam, entra como espectador. Si no, se le asigna equipo, pasa
        /// a la sala de espera y <see cref="PvPTerraMatch.UpdateMatchState"/> decide si la partida
        /// empieza.
        /// </summary>
        /// <remarks>
        /// Sin cuenta, o sin sitio en ningún equipo, vuelve al spawn. Cualquier excepción se
        /// escribe en la consola y el jugador recibe un aviso de error interno.
        /// </remarks>
        /// <param name="pvpPlayer">El jugador que entra.</param>
        /// <param name="regionName">Nombre de la arena.</param>
        private static void EnterPvPRegion(PvPPlayer pvpPlayer, string regionName)
        {
            try
            {
                var rules = PvPTerraJson.GetArenaRules(regionName);
                var tsPlayer = pvpPlayer?.TSPlayer;
                if (rules == null || tsPlayer == null || tsPlayer.TPlayer == null || !tsPlayer.Active) return;

                // 1. Sin cuenta no hay arena: la copia de su inventario va por el ID de la cuenta.
                if (!tsPlayer.IsLoggedIn || tsPlayer.Account == null)
                {
                    tsPlayer.Teleport(Main.spawnTileX * 16, Main.spawnTileY * 16);
                    tsPlayer.SendErrorMessage(PvPTerrai18n.GetString("PvP_NeedAccount"));
                    return;
                }

                // 2. Espectador: si hay una partida por equipos en curso (en FFA se entra siempre)
                // o si lo eligió con /pvpteam.
                bool isMatchActive = !rules.IsFFA && PvPTerraMatch.IsMatchActive(regionName);

                if (isMatchActive || pvpPlayer.PreferredTeam.Equals("Spectator", StringComparison.OrdinalIgnoreCase))
                {
                    pvpPlayer.CurrentRegion = regionName;
                    pvpPlayer.IsInPvP = true;
                    pvpPlayer.IsSpectator = true;

                    // No espera: no ocupa plaza en la partida.
                    pvpPlayer.IsWaitingForMatch = false;
                    pvpPlayer.Team = "None";

                    PvPTerraMisc.SyncPvPState(tsPlayer, false, "None");
                    PvPTerraInventory.ApplySpectatorInventory(pvpPlayer);

                    if (isMatchActive)
                        tsPlayer.SendErrorMessage(PvPTerrai18n.GetString("Reg_SpectatorInCourse"));
                    else
                        tsPlayer.SendInfoMessage(PvPTerrai18n.GetString("Reg_SpectatorPref"));
                    return;
                }

                // 3. Equipo. Si no queda sitio en ninguno, vuelve al spawn.
                if (!PvPterraCore.AssignPlayerTeam(pvpPlayer, rules.Mode, regionName))
                {
                    tsPlayer.Teleport(Main.spawnTileX * 16, Main.spawnTileY * 16);

                    if (!string.IsNullOrEmpty(pvpPlayer.PreferredTeam) && !pvpPlayer.PreferredTeam.Equals("none", StringComparison.OrdinalIgnoreCase))
                        tsPlayer.SendErrorMessage(PvPTerrai18n.GetString("Reg_TeamFull", pvpPlayer.PreferredTeam.ToUpper()));
                    else
                        tsPlayer.SendErrorMessage(PvPTerrai18n.GetString("Reg_ArenaFull", rules.Mode));
                    return;
                }

                pvpPlayer.CurrentRegion = regionName;
                pvpPlayer.IsInPvP = true;
                pvpPlayer.IsWaitingForMatch = true;

                // Relojes del reabastecimiento, desde la entrada.
                pvpPlayer.LastItemRestoreTime = DateTime.UtcNow;
                pvpPlayer.LastPotionRestoreTime = DateTime.UtcNow;

                // 4. Loadout 1 (índice 0): se fija en el servidor y se envía a los clientes
                // (paquete 147, SyncLoadout).
                if (tsPlayer.TPlayer.CurrentLoadoutIndex != 0)
                {
                    tsPlayer.TPlayer.CurrentLoadoutIndex = 0;
                    NetMessage.SendData(147, -1, -1, null, tsPlayer.Index);
                }

                // 5. Color de equipo, con el PvP apagado mientras espera. Los buffs de la arena se
                // ponen al empezar la partida.
                PvPTerraMisc.SyncPvPState(tsPlayer, false, pvpPlayer.Team);
                tsPlayer.SendInfoMessage(PvPTerrai18n.GetString("PvP_EnterZone", regionName, rules.Mode));

                // 6. Hora de llegada (el orden para entrar en la partida) y decisión de la sala.
                pvpPlayer.EntryTime = DateTime.UtcNow;
                PvPTerraMatch.UpdateMatchState(regionName);
            }
            catch (Exception ex)
            {
                // Detalle del error para el administrador, en la consola, y un aviso corto para el
                // jugador.
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_EnterRegionError", ex.Message, ex.StackTrace));
                pvpPlayer?.TSPlayer?.SendErrorMessage(PvPTerrai18n.GetString("Reg_InternalError"));
            }
        }

        /// <summary>
        /// Salida de una arena: castigo si huye en combate (muere, y la baja es de su último
        /// atacante), vuelta al estado de fuera, inventario original de vuelta (o pendiente hasta
        /// que reviva), comprobación de si la partida termina con su salida y, si peleó, sin los
        /// buffs de la partida.
        /// </summary>
        /// <param name="pvpPlayer">El jugador que sale.</param>
        /// <param name="oldRegion">La arena de la que sale.</param>
        /// <param name="tsPlayer">Su jugador de TShock.</param>
        private static void ProcessRegionExit(PvPPlayer pvpPlayer, string oldRegion, TSPlayer tsPlayer)
        {
            // 1. Huida en combate: si sale estando en combate y quedan enemigos vivos, muere. Vale
            // también con el PvP Global encendido: las arenas no dependen de él.
            bool fledInCombat = IsFleeing(pvpPlayer, oldRegion);
            if (fledInCombat)
            {
                // La baja, como al desconectarse en combate, es del último atacante. La muerte va
                // con KillPlayer (118), que el cliente aplica siempre: un golpe normal
                // (DamagePlayer, 117) se puede esquivar con la armadura sagrada y otros.
                PvPTerraCombat.CreditLastAttacker(pvpPlayer);
                tsPlayer.KillPlayer();
                tsPlayer.SendErrorMessage(PvPTerrai18n.GetString("Reg_FleeKill"));
            }

            // 2. Estado de fuera de las arenas, también en el cliente (PvP apagado, sin equipo).
            // Lo que se necesita del estado de antes se lee primero. La entrada pagada se pierde.
            bool fought = pvpPlayer.HasStartedMatch;
            pvpPlayer.ResetPvPState();
            PvPTerraMisc.SyncPvPState(tsPlayer, false, "None");

            // 3. De vuelta lo que se le guardó: el inventario (por el kit o por ser espectador) y
            // la vida y el maná. Lo decide la marca, aunque la arena ya no exista. Si el castigo le
            // mata, se le devuelve al revivir.
            if (tsPlayer.TPlayer.dead || fledInCombat)
            {
                if (pvpPlayer.OriginalStatLifeMax > 0) pvpPlayer.NeedsInventoryRestore = true;
                PvPTerraInventory.PersistState(pvpPlayer);
            }
            else if (PvPTerraInventory.RestoreOriginalInventory(pvpPlayer))
            {
                tsPlayer.SendSuccessMessage(PvPTerrai18n.GetString("Reg_LeaveRestore", oldRegion));
            }
            else
            {
                PvPTerraInventory.PersistState(pvpPlayer);
                tsPlayer.SendSuccessMessage(PvPTerrai18n.GetString("Reg_LeaveNoRestore", oldRegion));
            }

            // 4. Comprueba si la partida termina con su salida.
            PvPTerraMatch.CheckMatchWinner(oldRegion);

            // 5. Si peleó, sin buffs (CleanBuffsOnEnter): así no se lleva fuera los de las pociones
            // del kit. Los de la arena se acaban solos en unos segundos.
            if (fought && PvPTerraJson.Config.CleanBuffsOnEnter)
                PvPTerraMatch.ClearBuffs(tsPlayer);
        }
    }
}