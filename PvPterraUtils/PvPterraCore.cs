using PvPterraUtils.Data;
using PvPterraUtils.Handlers;
using PvPterraUtils.Models;
using PvPterraUtils.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using Terraria;
using TerrariaApi.Server;
using TShockAPI;
using TShockAPI.Hooks;

namespace PvPterraUtils
{
    /// <summary>
    /// Punto de entrada del plugin. El servidor la instancia al cargar los plugins de
    /// ServerPlugins y después llama a <see cref="Initialize"/>, que registra los hooks y los
    /// comandos.
    /// </summary>
    /// <remarks>
    /// También guarda el estado que comparten las demás clases: la base de datos del ranking y
    /// el estado PvP de cada jugador. La lógica de cada área está en Handlers; aquí se decide el
    /// equipo de cada jugador (<see cref="AssignPlayerTeam"/>) y qué pasa cuando alguien se
    /// desconecta (<see cref="OnPlayerLeave"/>) o inicia sesión (<see cref="OnPlayerLogin"/>).
    /// <c>[ApiVersion(2, 1)]</c> es la versión de la API de servidor para la que está hecho;
    /// si no coincide con la del servidor, este ignora el plugin al cargarlo.
    /// </remarks>
    [ApiVersion(2, 1)]
    public class PvPterraCore : TerrariaPlugin
    {
        // Nombre, versión y autor salen en la consola al cargar el plugin
        // ("Plugin PvPterraUtils v1.1.0.0 (by PakeMPC) initiated.").
        public override string Name => "PvPterraUtils";
        public override Version Version => new Version(1, 1, 0, 0);
        public override string Author => "PakeMPC";
        public override string Description => "Advanced PvP management system with multiple tools.";

        /// <summary>
        /// Base de datos del ranking (SQLite). Se abre en <see cref="Initialize"/>.
        /// </summary>
        public static PvPTerraDatabase Database;
        /// <summary>
        /// Estado PvP de cada jugador, con el mismo índice que <c>TShock.Players</c>.
        /// </summary>
        /// <remarks>
        /// Nota: cuando un jugador se va, TShock pone su entrada de <c>TShock.Players</c> a null,
        /// pero la de este array sigue ahí hasta que otro jugador ocupa el hueco y
        /// <see cref="OnServerJoin"/> la sustituye. Por eso <see cref="OnPlayerLeave"/> le saca
        /// antes del PvP, y quien recorre este array se salta los que tienen TSPlayer en null.
        /// </remarks>
        public static PvPPlayer[] PvPPlayers;

        /// <summary>
        /// Avisos pendientes para cuando un jugador vuelva a iniciar sesión, por ID de cuenta: a
        /// quién fue la baja de su desconexión en combate. Viven en memoria: un reinicio del
        /// servidor los borra.
        /// </summary>
        private static readonly Dictionary<int, string> _pendingLeaveNotices = new Dictionary<int, string>();

        /// <summary>
        /// Reserva un hueco por cada jugador posible (<c>Main.maxPlayers</c>). Los objetos se
        /// crean en <see cref="Initialize"/>.
        /// </summary>
        /// <param name="game">Instancia del juego, que el servidor pasa a cada plugin.</param>
        public PvPterraCore(Main game) : base(game)
        {
            PvPPlayers = new PvPPlayer[Main.maxPlayers];
        }

        /// <summary>
        /// Carga la configuración, abre la base de datos, prepara el estado de cada jugador y
        /// registra los hooks y los comandos.
        /// </summary>
        /// <remarks>
        /// Orden de los hooks: el servidor ejecuta primero los de prioridad más alta. Si no se
        /// indica, la prioridad es el <c>Order</c> del plugin, que vale 1 por defecto (TShock usa
        /// 0), así que estos hooks corren antes que los de TShock. NetGetData es la excepción.
        /// </remarks>
        public override void Initialize()
        {
            // 1. Configuración: lee PvPterraConfig.json, o lo crea con los valores por defecto. Si
            // tiene un error, se avisa en la consola y se usa la de por defecto, sin tocar el
            // archivo.
            PvPTerraJson.LoadConfig();
            // Y los cambios de arenas que esperaban al final de una partida cuando se cerró.
            PvPTerraMatch.LoadPendingChanges();

            // 2. Base de datos del ranking: abre (o crea) el SQLite y arranca la cola de bajas.
            Database = new PvPTerraDatabase();

            // 3. Un estado PvP vacío para cada hueco de jugador.
            for (int i = 0; i < Main.maxPlayers; i++)
                PvPPlayers[i] = new PvPPlayer(i);

            // 4. Hooks del servidor.
            // Salida de un jugador: castigo si se va en mitad de un combate, y fuera del PvP.
            ServerApi.Hooks.ServerLeave.Register(this, OnPlayerLeave);
            // Cada tick: acciones diferidas, entradas y salidas de las arenas y el estado de cada
            // jugador dentro de ellas (PvPTerraRegion solo hace esto último cada 500 ms).
            ServerApi.Hooks.GameUpdate.Register(this, PvPTerraRegion.OnGameUpdate);
            // Conexión de un jugador: su hueco empieza con un estado PvP limpio.
            ServerApi.Hooks.ServerJoin.Register(this, OnServerJoin);
            // Paquetes del cliente: daño, muertes, inventario, loadout, equipo, PvP y objetos del
            // suelo. int.MinValue es la prioridad más baja: este manejador se ejecuta el último,
            // después de TShock y del resto de plugins.
            ServerApi.Hooks.NetGetData.Register(this, PvPTerraCombat.OnGetData, int.MinValue);
            // Paquetes que envía el servidor: para no reservar objetos del suelo a quien no puede
            // recogerlos.
            ServerApi.Hooks.NetSendData.Register(this, PvPTerraCombat.OnSendData);
            // Con el mundo cargado, y después de TShock (que entonces carga las regiones).
            ServerApi.Hooks.GamePostInitialize.Register(this, OnPostInitialize, int.MinValue);
            // Sin jugadores no hay GameUpdate: para que los comandos de la consola funcionen igual.
            Main.OnTickForThirdPartySoftwareOnly += PvPTerraRegion.OnEmptyServerTick;

            // /reload de TShock vuelve a leer la configuración; al iniciar sesión se recupera lo
            // que quedó en la copia del disco; y algunos comandos se bloquean en el PvP.
            GeneralHooks.ReloadEvent += OnReload;
            PlayerHooks.PlayerPostLogin += OnPlayerLogin;
            PlayerHooks.PlayerCommand += OnPlayerCommand;

            RegisterCommands();
        }

        /// <summary>
        /// Registra los comandos de chat. La implementación de cada uno está en
        /// <see cref="PvPTerraCommands"/>.
        /// </summary>
        /// <remarks>
        /// Los de administración valen con pvpterra.admin o con su permiso propio
        /// (pvpterra.admin.region, .active o .reload): TShock deja usar un comando a quien tenga
        /// cualquiera de sus permisos. Se ejecutan en el siguiente tick, en el hilo principal,
        /// porque los que se escriben en la consola llegan desde el hilo de la consola.
        /// </remarks>
        private void RegisterCommands()
        {
            // Comandos de jugador, cada uno con su propio permiso. /pvp solo tiene sentido en el
            // juego; /pvpteam vale en la consola si se indica el jugador.
            Commands.ChatCommands.Add(new Command(new List<string> { "pvpterra.team" }, TeamCommand, "pvpteam"));
            Commands.ChatCommands.Add(new Command(new List<string> { "pvpterra.ranking" }, RankingCommand, "pvpranking"));
            Commands.ChatCommands.Add(new Command(new List<string> { "pvpterra.user" }, InfoCommand, "pvp") { AllowServer = false });

            // Comandos de administración.
            Commands.ChatCommands.Add(new Command(new List<string> { "pvpterra.admin", "pvpterra.admin.region" }, RegionCommand, "pvpregion"));
            Commands.ChatCommands.Add(new Command(new List<string> { "pvpterra.admin", "pvpterra.admin.active" }, ActiveCommand, "pvpactive"));
            Commands.ChatCommands.Add(new Command(new List<string> { "pvpterra.admin", "pvpterra.admin.reload" }, ReloadCommand, "pvpreload"));
        }

        /// <summary>
        /// Aplica los cambios de arenas que quedaron pendientes la última vez: al arrancar no hay
        /// ninguna partida en curso.
        /// </summary>
        private void OnPostInitialize(EventArgs args)
        {
            PvPTerraMatch.ApplyPendingChanges();
        }

        /// <summary>
        /// Las reglas que valen para un jugador: las de su arena o las del PvP Global.
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <returns>Las reglas, o null si no está en el PvP o su arena ya no existe.</returns>
        public static ArenaRules GetRules(PvPPlayer p)
        {
            if (p == null || !p.IsInPvP) return null;
            if (p.IsInGlobalPvP) return PvPTerraGlobal.Rules;
            return PvPTerraJson.GetArenaRules(p.CurrentRegion);
        }

        /// <summary>
        /// Salida de un jugador. Si estaba peleando y en combate, la baja (ranking y recompensa)
        /// es para su último atacante, y se le avisará cuando vuelva. En cualquier caso sale del
        /// PvP, y si peleaba en una arena se mira si con eso termina la partida.
        /// </summary>
        /// <remarks>
        /// Este hook corre antes que el de TShock (ver <see cref="Initialize"/>), así que aquí
        /// <c>TSPlayer</c> todavía existe. Justo después, TShock lo pone a null y, si el servidor
        /// usa SSC y el jugador estaba identificado, guarda el personaje tal como está: con el kit
        /// de la arena, si lo llevaba. Lo suyo vuelve al iniciar sesión otra vez, desde la copia
        /// del disco (<see cref="OnPlayerLogin"/>). La entrada de una partida por equipos se
        /// pierde, salvo que el servidor se esté apagando: entonces se le devuelve al volver.
        /// </remarks>
        /// <param name="args">Índice del jugador que se va.</param>
        private void OnPlayerLeave(LeaveEventArgs args)
        {
            if (args.Who < 0 || args.Who >= PvPPlayers.Length) return;
            var pvpPlayer = PvPPlayers[args.Who];
            if (pvpPlayer == null || pvpPlayer.TSPlayer == null) return;

            // Antes de que TShock guarde el personaje: las monedas que acabe de mover a un banco.
            PvPTerraStorage.SettleCoins(pvpPlayer);
            if (!pvpPlayer.IsInPvP) return;

            string region = pvpPlayer.CurrentRegion;
            bool wasFighter = !pvpPlayer.IsSpectator && !pvpPlayer.IsWaitingForMatch;
            bool wasGlobal = pvpPlayer.IsInGlobalPvP;

            // 1. Desconectarse en combate cuenta como morir a manos del último atacante.
            if (wasFighter && pvpPlayer.InCombat)
            {
                var killer = PvPTerraCombat.CreditLastAttacker(pvpPlayer);
                if (killer != null)
                {
                    string line = PvPTerrai18n.GetString("Log_LeaveCombat", pvpPlayer.TSPlayer.Name, killer.TSPlayer.Name);
                    TShock.Log.ConsoleInfo(line);
                    PvPTerraCombat.WriteLog(line);

                    if (pvpPlayer.TSPlayer.Account != null)
                        _pendingLeaveNotices[pvpPlayer.TSPlayer.Account.ID] = killer.TSPlayer.Name;
                }
            }

            // 2. Fuera del PvP. Lo que hay que devolverle se queda en la copia del disco; la
            // entrada pagada se pierde, salvo si el servidor se está apagando.
            int escrow = pvpPlayer.EscrowPaid;
            pvpPlayer.ResetPvPState();
            if (TShock.ShuttingDown) pvpPlayer.EscrowPaid = escrow;
            PvPTerraInventory.PersistState(pvpPlayer);

            // 3. Si peleaba en una arena, se mira si con su salida termina la partida.
            if (wasFighter && !wasGlobal)
                PvPTerraMatch.CheckMatchWinner(region);
        }

        /// <summary>
        /// Responde a <c>/reload</c> de TShock volviendo a leer PvPterraConfig.json, para aplicar
        /// los cambios sin reiniciar el servidor. La base de datos y las copias no se recargan.
        /// </summary>
        private void OnReload(ReloadEventArgs e)
        {
            var player = e.Player;
            PvPTerraScheduler.Schedule(0, () => PvPTerraCommands.ReportReload(player, PvPTerraMatch.ReloadConfig()));
        }

        /// <summary>
        /// Da un estado PvP nuevo al hueco del jugador que se conecta, para que no herede nada de
        /// quien lo ocupó antes.
        /// </summary>
        private void OnServerJoin(JoinEventArgs args)
        {
            PvPPlayers[args.Who] = new PvPPlayer(args.Who);
        }

        /// <summary>
        /// Al iniciar sesión: devuelve lo que quedó en la copia del disco, le dice a quién fue la
        /// baja si se desconectó en combate y, con el PvP Global encendido, le mete en él.
        /// </summary>
        /// <remarks>
        /// TShock lanza este evento cuando ya ha cargado el personaje SSC. En dos de sus tres
        /// caminos (inicio de sesión automático por UUID y contraseña al conectar) lo hace aún
        /// durante la conexión, antes de que el jugador aparezca en el mundo. Por eso el trabajo se
        /// programa para 1,5 s después y, si el jugador aún no está en el mundo (State 10, que
        /// pone el juego cuando aparece), se vuelve a intentar cada medio segundo hasta que
        /// aparezca o se vaya. Mientras tanto no entra en ninguna arena ni en el PvP Global
        /// (<see cref="PvPPlayer.AwaitingLoginRecovery"/>). Todo corre en el hilo principal
        /// (<see cref="PvPTerraScheduler"/>).
        /// </remarks>
        private void OnPlayerLogin(PlayerPostLoginEventArgs args)
        {
            var player = args.Player;
            if (player == null) return;

            if (player.Index >= 0 && player.Index < PvPPlayers.Length && PvPPlayers[player.Index] != null)
            {
                PvPPlayers[player.Index].AwaitingLoginRecovery = true;
                PvPPlayers[player.Index].HasBackupToRecover = PvPTerraJson.HasInventoryBackup(player.Account);
            }
            PvPTerraScheduler.Schedule(1500, () => FinishLogin(player));
        }

        /// <summary>
        /// El trabajo de <see cref="OnPlayerLogin"/>, cuando el jugador ya está en el mundo.
        /// </summary>
        /// <param name="player">El jugador.</param>
        private static void FinishLogin(TSPlayer player)
        {
            // Si se ha ido, o su hueco ya es de otro, no hay nada que hacer.
            if (!player.Active || player.Index < 0 || TShock.Players[player.Index] != player) return;

            if (player.State < 10)
            {
                PvPTerraScheduler.Schedule(500, () => FinishLogin(player));
                return;
            }

            var pvpPlayer = PvPPlayers[player.Index];
            try
            {
                PvPTerraInventory.CheckAndRecoverInventoryOnLogin(player);
                if (pvpPlayer != null) pvpPlayer.AwaitingLoginRecovery = false;

                if (player.Account != null && _pendingLeaveNotices.TryGetValue(player.Account.ID, out string killerName))
                {
                    _pendingLeaveNotices.Remove(player.Account.ID);
                    player.SendWarningMessage(PvPTerrai18n.GetString("Core_FleeNotice", killerName));
                }

                PvPTerraGlobal.TryJoin(pvpPlayer, notifyNoAccount: true);
            }
            catch (Exception ex)
            {
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_LoginRecoverError", player.Name, ex.Message));
            }
            finally
            {
                if (pvpPlayer != null) pvpPlayer.AwaitingLoginRecovery = false;
            }
        }

        /// <summary>
        /// Bloquea los comandos de BlockedCommandsInPvP (como /pay) a quien está en el PvP: en una
        /// arena, de cualquier forma, o en el PvP Global.
        /// </summary>
        /// <param name="e">El comando que se va a ejecutar; Handled lo cancela.</param>
        private void OnPlayerCommand(PlayerCommandEventArgs e)
        {
            if (e.Handled || e.Player == null || e.Player.Index < 0 || e.Player.Index >= PvPPlayers.Length) return;

            var pvpPlayer = PvPPlayers[e.Player.Index];
            if (pvpPlayer == null || !pvpPlayer.IsInPvP) return;

            var blocked = PvPTerraJson.Config?.BlockedCommandsInPvP;
            if (blocked == null || !blocked.Contains(e.CommandName)) return;

            e.Handled = true;
            e.Player.SendErrorMessage(PvPTerrai18n.GetString("Combat_CommandBlocked", e.CommandName));
        }

        /// <summary>
        /// Elige el equipo de un jugador que entra en una arena, o en el PvP Global, y lo guarda en
        /// <see cref="PvPPlayer.Team"/>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// En una arena: se respeta la preferencia de /pvpteam si cabe en el cupo de ese equipo
        /// (un color que no es del modo, como Pink en un 2vs2, se acepta con el cupo del primer
        /// equipo); si no, va al equipo del modo con menos jugadores que aún tenga sitio.
        /// </para>
        /// <para>
        /// En el PvP Global no hay cupos: los números del modo dicen cuántos equipos hay y en qué
        /// proporción se reparten. Con --forceteam se ignora la preferencia y se reparte por igual;
        /// con --ignoreteam cada uno se queda en el color que eligió; sin opciones, se respeta la
        /// preferencia mientras no descompense los equipos.
        /// </para>
        /// </remarks>
        /// <param name="pvpPlayer">El jugador que entra.</param>
        /// <param name="mode">Modo de juego: "FFA", "2vs2"...</param>
        /// <param name="regionName">Nombre de la arena, o vacío para el PvP Global.</param>
        /// <returns>
        /// <c>false</c> si no queda cupo en ningún equipo del modo (solo en arenas). En los modos
        /// sin equipos (FFA) devuelve siempre <c>true</c>, con el equipo "None".
        /// </returns>
        public static bool AssignPlayerTeam(PvPPlayer pvpPlayer, string mode, string regionName)
        {
            var teamSizes = PvPTerraMisc.ParseTeamSizes(mode);

            // Modo sin equipos (FFA): cada jugador por su cuenta, sin color.
            if (teamSizes.Count == 0)
            {
                pvpPlayer.Team = "None";
                return true;
            }

            string[] colors = PvPTerraMisc.TeamColors;
            bool isGlobal = string.IsNullOrEmpty(regionName);

            // Quienes ya están en la misma partida, sin espectadores y sin contar al propio
            // jugador. Se salta a los que ya se han ido (TSPlayer en null).
            var others = PvPPlayers
                .Where(p => p != null && p != pvpPlayer && p.TSPlayer != null && p.IsInPvP && !p.IsSpectator
                    && (isGlobal ? p.IsInGlobalPvP : (!p.IsInGlobalPvP && p.CurrentRegion == regionName)))
                .ToList();
            int CountIn(string color) => others.Count(p => p.Team.Equals(color, StringComparison.OrdinalIgnoreCase));

            // Color preferido ("none" y "spectator" no son colores) y su posición en el modo.
            int preferredIndex = Array.FindIndex(colors, c => c.Equals(pvpPlayer.PreferredTeam, StringComparison.OrdinalIgnoreCase));
            bool hasPreference = preferredIndex != -1;
            bool preferenceInMode = hasPreference && preferredIndex < teamSizes.Count;

            if (isGlobal)
            {
                bool forceTeam = PvPTerraGlobal.ForceTeam;
                bool ignoreTeam = PvPTerraGlobal.IgnoreTeam;

                // --ignoreteam: el color que eligió, sea o no del modo.
                if (ignoreTeam && hasPreference)
                {
                    pvpPlayer.Team = colors[preferredIndex];
                    return true;
                }

                // Reparto proporcional: el equipo con menos jugadores respecto a su número en el
                // modo (en un 2vs2, mitades iguales; en un 1vs3, uno de cada cuatro al primero).
                int best = 0;
                for (int i = 1; i < teamSizes.Count; i++)
                {
                    if ((double)CountIn(colors[i]) / teamSizes[i] < (double)CountIn(colors[best]) / teamSizes[best])
                        best = i;
                }

                // Sin opciones: la preferencia, si es del modo y no deja su equipo por delante de
                // los demás.
                if (!forceTeam && preferenceInMode)
                {
                    double preferredRatio = (double)CountIn(colors[preferredIndex]) / teamSizes[preferredIndex];
                    double bestRatio = (double)CountIn(colors[best]) / teamSizes[best];
                    if (preferredRatio <= bestRatio)
                    {
                        pvpPlayer.Team = colors[preferredIndex];
                        return true;
                    }
                }

                pvpPlayer.Team = colors[best];
                if (!forceTeam && hasPreference)
                    pvpPlayer.TSPlayer.SendWarningMessage(PvPTerrai18n.GetString("Core_TeamReassigned", pvpPlayer.PreferredTeam, pvpPlayer.Team));
                return true;
            }

            // Arena. Caso A: tiene un color preferido y cabe en su cupo. Un color que no es del
            // modo se acepta, a propósito, con el cupo del primer equipo.
            if (hasPreference)
            {
                int capacity = preferenceInMode ? teamSizes[preferredIndex] : teamSizes[0];
                if (CountIn(colors[preferredIndex]) < capacity)
                {
                    pvpPlayer.Team = colors[preferredIndex];
                    return true;
                }
            }

            // Caso B: reparto equilibrado, solo entre los colores del modo (Red y Blue en un 2vs2):
            // el equipo con menos jugadores entre los que aún tienen sitio.
            int bestTeamIndex = -1;
            int minPlayers = int.MaxValue;
            for (int i = 0; i < teamSizes.Count; i++)
            {
                int count = CountIn(colors[i]);
                if (count < teamSizes[i] && count < minPlayers)
                {
                    minPlayers = count;
                    bestTeamIndex = i;
                }
            }

            // No queda cupo en ningún equipo del modo.
            if (bestTeamIndex == -1) return false;

            pvpPlayer.Team = colors[bestTeamIndex];

            // Avisa al jugador si no se pudo respetar su preferencia.
            if (hasPreference)
                pvpPlayer.TSPlayer.SendWarningMessage(PvPTerrai18n.GetString("Core_TeamReassigned", pvpPlayer.PreferredTeam, pvpPlayer.Team));
            return true;
        }

        /// <summary>
        /// Da de baja los hooks, apunta las bajas que quedaban en la cola y cierra la base de
        /// datos. El servidor solo lo llama al apagarse: TShock no descarga plugins en caliente, y
        /// <c>/reload</c> no pasa por aquí.
        /// </summary>
        /// <param name="disposing">
        /// <c>true</c> al llamarlo desde <c>Dispose()</c>; <c>false</c> desde el finalizador.
        /// </param>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                // En TShock 6 los hooks de ServerApi se dan de baja con Deregister.
                ServerApi.Hooks.ServerLeave.Deregister(this, OnPlayerLeave);
                ServerApi.Hooks.GameUpdate.Deregister(this, PvPTerraRegion.OnGameUpdate);
                ServerApi.Hooks.ServerJoin.Deregister(this, OnServerJoin);
                ServerApi.Hooks.NetGetData.Deregister(this, PvPTerraCombat.OnGetData);
                ServerApi.Hooks.NetSendData.Deregister(this, PvPTerraCombat.OnSendData);
                ServerApi.Hooks.GamePostInitialize.Deregister(this, OnPostInitialize);
                Main.OnTickForThirdPartySoftwareOnly -= PvPTerraRegion.OnEmptyServerTick;
                GeneralHooks.ReloadEvent -= OnReload;
                PlayerHooks.PlayerPostLogin -= OnPlayerLogin;
                PlayerHooks.PlayerCommand -= OnPlayerCommand;
                Database?.Shutdown();
            }
            base.Dispose(disposing);
        }

        // Puentes hacia PvPTerraCommands, que implementa cada comando. Los de administración se
        // ejecutan en el siguiente tick, en el hilo principal (ver RegisterCommands).
        private void InfoCommand(CommandArgs args) { PvPTerraCommands.InfoCommand(args); }
        private void RankingCommand(CommandArgs args) { PvPTerraCommands.RankingCommand(args); }
        private void TeamCommand(CommandArgs args) { PvPTerraCommands.TeamCommand(args); }
        private void RegionCommand(CommandArgs args) { PvPTerraScheduler.Schedule(0, () => PvPTerraCommands.RegionCommand(args)); }
        private void ActiveCommand(CommandArgs args) { PvPTerraScheduler.Schedule(0, () => PvPTerraCommands.ActiveCommand(args)); }
        private void ReloadCommand(CommandArgs args) { PvPTerraScheduler.Schedule(0, () => PvPTerraCommands.ReloadCommand(args)); }
    }
}