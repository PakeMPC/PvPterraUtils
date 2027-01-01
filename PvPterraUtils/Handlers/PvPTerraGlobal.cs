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
    /// El PvP Global: con /pvpactive, todos los jugadores con cuenta que están fuera de las
    /// arenas pelean entre sí en todo el mapa, con un modo y una recompensa comunes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// No toca las arenas: quien está en una sigue con su partida, y quien entra en una deja el
    /// PvP Global mientras esté dentro (se le devuelve su inventario si llevaba el kit global) y
    /// vuelve a él al salir. Quien se conecta mientras está activo entra al iniciar sesión.
    /// </para>
    /// <para>
    /// Usa las opciones globales de la configuración (kit, buffs, recoger y tirar objetos). La
    /// recompensa es solo por baja: no se cobra entrada, porque no se elige entrar. No hay final:
    /// quien muere revive y sigue.
    /// </para>
    /// </remarks>
    public static class PvPTerraGlobal
    {
        /// <summary>
        /// Si el PvP Global está encendido.
        /// </summary>
        public static bool Active { get; private set; }
        /// <summary>
        /// Modo del PvP Global ("FFA", "2vs2"...): sus números dicen cuántos equipos hay y en qué
        /// proporción se reparten los jugadores.
        /// </summary>
        public static string Mode { get; private set; } = "FFA";
        /// <summary>
        /// Recompensa por baja ("1g", "none"...).
        /// </summary>
        public static string Reward { get; private set; } = "none";
        /// <summary>
        /// Opción --forceteam: se ignora la preferencia de /pvpteam y se reparte a todos por igual
        /// entre los equipos del modo.
        /// </summary>
        public static bool ForceTeam { get; private set; }
        /// <summary>
        /// Opción --ignoreteam: cada uno se queda en el equipo que eligió con /pvpteam, aunque los
        /// equipos queden descompensados.
        /// </summary>
        public static bool IgnoreTeam { get; private set; }

        /// <summary>
        /// Las reglas del PvP Global: las opciones globales con el modo y la recompensa de
        /// /pvpactive.
        /// </summary>
        public static ArenaRules Rules => PvPTerraJson.GetGlobalRules(Mode, Reward);

        /// <summary>
        /// Enciende el PvP Global y mete en él a todos los que pueden entrar.
        /// </summary>
        /// <param name="mode">Modo, ya validado.</param>
        /// <param name="reward">Recompensa, ya validada.</param>
        /// <param name="forceTeam">Opción --forceteam.</param>
        /// <param name="ignoreTeam">Opción --ignoreteam.</param>
        public static void Activate(string mode, string reward, bool forceTeam, bool ignoreTeam)
        {
            Active = true;
            Mode = mode;
            Reward = reward;
            ForceTeam = forceTeam;
            IgnoreTeam = ignoreTeam;

            // Anuncio a los jugadores conectados y a la consola, con el modo y la recompensa.
            TShock.Utils.Broadcast(PvPTerrai18n.GetString("Cmd_Active_On"), 255, 0, 0);
            string rewardIcons = PvPTerraMisc.CopperToIconTag(Rules.RewardCopper);
            TShock.Utils.Broadcast(PvPTerrai18n.GetString("Cmd_Active_Status", Mode, rewardIcons), 255, 255, 0);

            foreach (var p in PvPterraCore.PvPPlayers)
                TryJoin(p, notifyNoAccount: true);
        }

        /// <summary>
        /// Apaga el PvP Global y saca de él a todos los que estaban, sin tocar las arenas.
        /// </summary>
        public static void Deactivate()
        {
            Active = false;
            foreach (var p in PvPterraCore.PvPPlayers.Where(p => p != null && p.IsInGlobalPvP))
                Leave(p);

            ForceTeam = false;
            IgnoreTeam = false;
            TShock.Utils.Broadcast(PvPTerrai18n.GetString("Cmd_Active_Off"), 255, 255, 255);
        }

        /// <summary>
        /// Mete a un jugador en el PvP Global, si está encendido y el jugador puede entrar: está
        /// conectado y vivo, no está en ninguna arena y no tiene un inventario pendiente de
        /// devolver, ni guardado ni por mirar en el disco. Hace falta cuenta.
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <param name="notifyNoAccount">Avisarle si no entra por no tener cuenta.</param>
        /// <returns><c>true</c> si ha entrado.</returns>
        public static bool TryJoin(PvPPlayer p, bool notifyNoAccount)
        {
            if (!Active || p == null || p.TSPlayer == null || !p.TSPlayer.Active) return false;
            if (p.IsInPvP || p.NeedsInventoryRestore || p.OriginalStatLifeMax > 0) return false;
            if (p.AwaitingLoginRecovery) return false;
            if (p.TSPlayer.TPlayer.dead) return false;

            var tsPlayer = p.TSPlayer;
            if (!tsPlayer.IsLoggedIn || tsPlayer.Account == null)
            {
                if (notifyNoAccount) tsPlayer.SendErrorMessage(PvPTerrai18n.GetString("PvP_NeedAccount"));
                return false;
            }

            var rules = Rules;

            // 1. Estado: en el PvP Global, peleando desde ya.
            string region = p.CurrentRegion;
            p.ResetPvPState();
            p.CurrentRegion = region;
            p.IsInPvP = true;
            p.IsInGlobalPvP = true;
            p.IsWaitingForMatch = false;
            p.IsSpectator = false;
            p.HasStartedMatch = true;
            p.EntryTime = DateTime.UtcNow;

            // 2. Equipo, según el modo y las opciones de /pvpactive.
            PvPterraCore.AssignPlayerTeam(p, rules.Mode, string.Empty);

            // 3. Buffs fuera (CleanBuffsOnEnter), vida, maná y kit globales si los hay, y buffs
            // globales.
            if (PvPTerraJson.Config.CleanBuffsOnEnter) PvPTerraMatch.ClearBuffs(tsPlayer);
            PvPTerraInventory.ApplyPvPInventory(p, rules);
            p.SilentBuffApply = true;
            PvPTerraMatch.EnforceArenaBuffs(p, rules);

            // 4. PvP encendido y su color de equipo.
            PvPTerraMisc.SyncPvPState(tsPlayer, true, p.Team);
            p.LastItemRestoreTime = DateTime.UtcNow;
            p.LastPotionRestoreTime = DateTime.UtcNow;

            string teamText = p.Team == "None" ? PvPTerrai18n.GetString("Cmd_Info_TeamFFA") : p.Team;
            tsPlayer.SendWarningMessage(PvPTerrai18n.GetString("Cmd_Active_Force", teamText));
            return true;
        }

        /// <summary>
        /// Saca a un jugador del PvP Global: PvP apagado, sin equipo, con su inventario de vuelta
        /// (si llevaba el kit global; si está muerto, al revivir) y sin los buffs (con
        /// CleanBuffsOnEnter).
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <returns><c>true</c> si se le ha devuelto el inventario.</returns>
        public static bool Leave(PvPPlayer p)
        {
            if (p == null || !p.IsInGlobalPvP) return false;

            var tsPlayer = p.TSPlayer;
            string region = p.CurrentRegion;
            p.ResetPvPState();
            p.CurrentRegion = region;
            if (tsPlayer == null) return false;

            PvPTerraMisc.SyncPvPState(tsPlayer, false, "None");
            if (PvPTerraJson.Config.CleanBuffsOnEnter) PvPTerraMatch.ClearBuffs(tsPlayer);

            if (tsPlayer.TPlayer.dead)
            {
                if (p.OriginalStatLifeMax > 0) p.NeedsInventoryRestore = true;
                return false;
            }

            bool restored = PvPTerraInventory.RestoreOriginalInventory(p);
            if (restored) tsPlayer.SendSuccessMessage(PvPTerrai18n.GetString("Inv_RestoreSuccess"));
            return restored;
        }

        /// <summary>
        /// Mantiene a un jugador del PvP Global en cada pasada de OnGameUpdate: PvP encendido,
        /// buffs globales y reabastecimiento del kit. El equipo lo vigila
        /// <c>PvPTerraRegion.EnforceAssignedTeam</c>.
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <param name="rules">Las reglas del PvP Global.</param>
        public static void Maintain(PvPPlayer p, ArenaRules rules)
        {
            var player = p.TSPlayer.TPlayer;
            if (player.dead)
            {
                p.SilentBuffApply = true;
                return;
            }

            if (!player.hostile)
            {
                player.hostile = true;
                NetMessage.SendData((int)PacketTypes.TogglePvp, -1, -1, null, p.TSPlayer.Index);
            }

            PvPTerraMatch.EnforceArenaBuffs(p, rules);
            PvPTerraInventory.CheckAndRestock(p, rules);
        }
    }
}