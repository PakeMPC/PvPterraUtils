using PvPterraUtils.Data;
using PvPterraUtils.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using TShockAPI;

namespace PvPterraUtils.Handlers
{
    /// <summary>
    /// Comandos del plugin: los de jugador (/pvp, /pvpranking y /pvpteam) y los de administrador
    /// (/pvpactive, /pvpregion y /pvpreload). PvPterraCore los registra con sus permisos y les
    /// pasa los argumentos.
    /// </summary>
    public class PvPTerraCommands
    {
        // Comandos de jugador.

        /// <summary>
        /// /pvp (permiso pvpterra.user): muestra al jugador su arena (o el PvP Global), el modo, la
        /// recompensa (en una arena, también el precio de entrada), su equipo y si está en
        /// combate, con los segundos que le quedan y su último agresor.
        /// </summary>
        /// <remarks>
        /// No mira los parámetros: "/pvp" y "/pvp info" hacen lo mismo. Solo desde el juego (se
        /// registra con AllowServer en false).
        /// </remarks>
        /// <param name="args">Argumentos del comando; solo se usa el jugador.</param>
        public static void InfoCommand(CommandArgs args)
        {
            if (args.Player == null || args.Player.Index < 0) return;
            var pvpPlayer = PvPterraCore.PvPPlayers[args.Player.Index];

            // Solo para quien está en el PvP: luchando, esperando o de espectador.
            if (pvpPlayer == null || !pvpPlayer.IsInPvP)
            {
                args.Player.SendInfoMessage(PvPTerrai18n.GetString("Cmd_NotInPvP"));
                return;
            }

            // Las reglas de su arena o del PvP Global; null si la arena ya no existe.
            var rules = PvPterraCore.GetRules(pvpPlayer);
            if (rules == null)
            {
                args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Info_Error"));
                return;
            }

            // Nombre, modo y recompensa.
            string title = rules.IsGlobal ? PvPTerrai18n.GetString("Misc_GlobalPvP") : pvpPlayer.CurrentRegion;
            args.Player.SendMessage(PvPTerrai18n.GetString("Cmd_Info_Title", title), 255, 165, 0);
            args.Player.SendMessage(PvPTerrai18n.GetString("Cmd_Info_Mode", rules.Mode), 255, 255, 255);
            args.Player.SendMessage(PvPTerrai18n.GetString("Cmd_Info_Reward", PvPTerraMisc.CopperToIconTag(rules.RewardCopper)), 255, 215, 0);

            // Equipo; "None" se muestra como sin equipo.
            string teamText = pvpPlayer.Team == "None" ? PvPTerrai18n.GetString("Cmd_Info_TeamFFA") : pvpPlayer.Team;
            args.Player.SendMessage(PvPTerrai18n.GetString("Cmd_Info_Team", teamText), 173, 216, 230);

            // En combate: tiempo que queda y último agresor. Si no, puede salir sin castigo.
            if (pvpPlayer.InCombat)
            {
                args.Player.SendMessage(PvPTerrai18n.GetString("Cmd_Info_InCombat", pvpPlayer.CombatSecondsLeft), 255, 0, 0);
                args.Player.SendMessage(PvPTerrai18n.GetString("Cmd_Info_Attacker", pvpPlayer.LastAttackerName), 255, 100, 100);
            }
            else
            {
                args.Player.SendMessage(PvPTerrai18n.GetString("Cmd_Info_Safe"), 0, 255, 0);
            }
        }

        /// <summary>
        /// /pvpranking [arena] (permiso pvpterra.ranking): muestra los 10 mejores por puntos, del
        /// servidor entero (sumando todas las arenas y el PvP Global) o de una arena.
        /// </summary>
        /// <remarks>
        /// El nombre de la arena se compara tal cual, con mayúsculas: si no coincide, sale el
        /// aviso de ranking vacío. Se imprime del décimo al primero, para que el primero quede
        /// abajo, justo encima del título.
        /// </remarks>
        /// <param name="args">Argumentos del comando: juntos forman el nombre de la arena.</param>
        public static void RankingCommand(CommandArgs args)
        {
            // Los parámetros, unidos con espacios, son el nombre de la arena; sin ellos, global.
            string targetRegion = args.Parameters.Count > 0 ? string.Join(" ", args.Parameters) : "";

            var topPlayers = PvPterraCore.Database.GetTopPlayers(10, targetRegion);
            if (topPlayers.Count == 0)
            {
                args.Player.SendInfoMessage(PvPTerrai18n.GetString("Cmd_Rank_Empty"));
                return;
            }

            // 1. Una línea de separación encima.
            args.Player.SendMessage("---------------------------------------", 255, 255, 0);

            // 2. Las líneas del ranking, del décimo al primero. AsEnumerable() hace que se use el
            // Reverse de LINQ, que las devuelve al revés sin tocar la lista.
            foreach (string line in topPlayers.AsEnumerable().Reverse())
                args.Player.SendMessage(line, 255, 255, 255);

            // 3. El título va debajo, como pie: global, o con el nombre de la arena en mayúsculas.
            if (string.IsNullOrEmpty(targetRegion))
                args.Player.SendMessage(PvPTerrai18n.GetString("Cmd_Rank_Global"), 255, 255, 0);
            else
                args.Player.SendMessage(PvPTerrai18n.GetString("Cmd_Rank_Region", targetRegion.ToUpper()), 255, 255, 0);
        }

        /// <summary>
        /// /pvpteam [color/none/spectator] [jugador] (permiso pvpterra.team): guarda el equipo que
        /// el jugador prefiere para la próxima vez que entre en una arena (o en el PvP Global).
        /// </summary>
        /// <remarks>
        /// Colores: red, blue, green, yellow y pink. "none" quita la preferencia y "spectator"
        /// hace que entre como espectador. Con un jugador detrás, cambia la preferencia de ese
        /// jugador; hace falta además el permiso pvpterra.admin.team (o pvpterra.admin). Desde la
        /// consola, el jugador es obligatorio. Dentro de una arena no cambia el equipo de la
        /// partida en curso.
        /// </remarks>
        /// <param name="args">Argumentos del comando: el equipo, sin distinguir mayúsculas, y el
        /// jugador.</param>
        public static void TeamCommand(CommandArgs args)
        {
            if (args.Parameters.Count == 0)
            {
                args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Team_Syntax"));
                args.Player.SendInfoMessage(PvPTerrai18n.GetString("Cmd_Team_Options"));
                return;
            }

            // Se compara en minúsculas con las opciones válidas.
            string chosenTeam = args.Parameters[0].ToLowerInvariant();
            var validTeams = new List<string> { "red", "blue", "green", "yellow", "pink", "none", "spectator" };
            if (!validTeams.Contains(chosenTeam))
            {
                args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_InvalidTeam"));
                return;
            }

            // A quién: a sí mismo, o al jugador indicado (con permiso de administrador).
            TSPlayer target = args.Player;
            if (args.Parameters.Count > 1)
            {
                if (!args.Player.HasPermission("pvpterra.admin.team") && !args.Player.HasPermission("pvpterra.admin"))
                {
                    args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_TeamNoPermissionOther"));
                    return;
                }

                string targetName = string.Join(" ", args.Parameters.Skip(1));
                var found = TSPlayer.FindByNameOrID(targetName);
                if (found.Count == 0)
                {
                    args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_TeamTargetNotFound", targetName));
                    return;
                }
                if (found.Count > 1)
                {
                    args.Player.SendMultipleMatchError(found.Select(p => p.Name));
                    return;
                }
                target = found[0];
            }
            else if (args.Player.Index < 0)
            {
                args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_TeamConsoleNeedsTarget"));
                return;
            }

            var pvpPlayer = PvPterraCore.PvPPlayers[target.Index];
            if (pvpPlayer == null) return;

            // Primera letra en mayúscula ("red" queda "Red"), como los colores de AssignPlayerTeam.
            chosenTeam = char.ToUpper(chosenTeam[0]) + chosenTeam.Substring(1);
            pvpPlayer.PreferredTeam = chosenTeam;

            if (chosenTeam == "None")
                target.SendSuccessMessage(PvPTerrai18n.GetString("Cmd_TeamCleared"));
            else
                target.SendSuccessMessage(PvPTerrai18n.GetString("Cmd_TeamSet", chosenTeam));

            if (target != args.Player)
                args.Player.SendSuccessMessage(PvPTerrai18n.GetString("Cmd_TeamTargetSet", target.Name, chosenTeam));

            // Dentro del PvP no cambia nada ahora: se aplica la próxima vez que entre.
            if (pvpPlayer.IsInPvP)
                target.SendInfoMessage(PvPTerrai18n.GetString("Cmd_TeamPrefNextEntry"));
        }

        // Comandos de administrador.

        /// <summary>
        /// /pvpactive [t/f] [modo] [recompensa] [--forceteam / --ignoreteam] (permiso
        /// pvpterra.admin o pvpterra.admin.active): enciende o apaga el PvP Global.
        /// </summary>
        /// <remarks>
        /// <para>
        /// El primer parámetro decide: t (true, on, 1) enciende y f (false, off, 0) apaga. El
        /// modo (FFA si no se indica) y la recompensa por baja (la DefaultReward si no se indica)
        /// se validan como en /pvpregion. Las opciones con -- pueden ir en cualquier posición.
        /// </para>
        /// <para>
        /// No toca las arenas: ver <see cref="PvPTerraGlobal"/>. Para cambiar el modo con el PvP
        /// Global encendido, se apaga y se vuelve a encender.
        /// </para>
        /// </remarks>
        /// <param name="args">Argumentos del comando.</param>
        public static void ActiveCommand(CommandArgs args)
        {
            // Las opciones, en cualquier posición; el resto, por orden.
            bool forceTeam = args.Parameters.Any(p => p.Equals("--forceteam", StringComparison.OrdinalIgnoreCase));
            bool ignoreTeam = args.Parameters.Any(p => p.Equals("--ignoreteam", StringComparison.OrdinalIgnoreCase));
            var positional = args.Parameters.Where(p => !p.StartsWith("--")).ToList();

            bool? turnOn = null;
            if (positional.Count > 0)
            {
                switch (positional[0].ToLowerInvariant())
                {
                    case "t": case "true": case "on": case "1": turnOn = true; break;
                    case "f": case "false": case "off": case "0": turnOn = false; break;
                }
            }
            if (turnOn == null)
            {
                args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Active_Syntax"));
                return;
            }

            // Apagar.
            if (turnOn == false)
            {
                if (!PvPTerraGlobal.Active)
                {
                    args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Active_AlreadyOff"));
                    return;
                }
                PvPTerraGlobal.Deactivate();
                return;
            }

            // Encender.
            if (PvPTerraGlobal.Active)
            {
                args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Active_AlreadyOn"));
                return;
            }
            if (forceTeam && ignoreTeam)
            {
                args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Active_FlagsConflict"));
                return;
            }

            string mode = positional.Count > 1 ? positional[1] : "FFA";
            if (!PvPTerraMisc.TryParseMode(mode, out string normalizedMode, out _))
            {
                args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_InvalidMode", mode));
                return;
            }

            string reward = positional.Count > 2 ? positional[2] : PvPTerraJson.Config.DefaultReward;
            if (!PvPTerraMisc.TryParseCoinString(reward, out _))
            {
                args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_InvalidReward", reward));
                return;
            }

            PvPTerraGlobal.Activate(normalizedMode, reward.Trim().ToLowerInvariant(), forceTeam, ignoreTeam);
        }

        /// <summary>
        /// /pvpreload (permiso pvpterra.admin o pvpterra.admin.reload): vuelve a leer
        /// PvPterraConfig.json, sin el resto de /reload de TShock.
        /// </summary>
        /// <param name="args">Argumentos del comando; no se usan.</param>
        public static void ReloadCommand(CommandArgs args)
        {
            ReportReload(args.Player, PvPTerraMatch.ReloadConfig());
        }

        /// <summary>
        /// Le dice a quien ha recargado la configuración cómo ha ido: el éxito y los valores que se
        /// han corregido, o el error (y que sigue en uso la configuración anterior).
        /// </summary>
        /// <param name="player">Quien ha recargado.</param>
        /// <param name="result">Resultado de la carga.</param>
        public static void ReportReload(TSPlayer player, ConfigLoadResult result)
        {
            if (player == null) return;
            if (!result.Success)
            {
                player.SendErrorMessage(PvPTerrai18n.GetString("Core_ReloadFailed", result.Error));
                return;
            }

            player.SendSuccessMessage(PvPTerrai18n.GetString("Core_ReloadSuccess"));
            foreach (string warning in result.Warnings)
                player.SendWarningMessage(warning);
        }

        /// <summary>
        /// /pvpregion (permiso pvpterra.admin o pvpterra.admin.region): convierte regiones de
        /// TShock en arenas y las gestiona. Sin parámetros, muestra la ayuda.
        /// </summary>
        /// <remarks>
        /// <para>Sobre regiones que ya existen: assign, remove y redefine.</para>
        /// <para>
        /// Para crear la región: set 1, set 2 y define. set, define (cuando crea la región) y
        /// delete usan /region de TShock, así que necesitan también el permiso
        /// tshock.admin.region.
        /// </para>
        /// <para>
        /// El modo y la recompensa se validan. Si la arena tiene una partida en curso, el cambio
        /// (también quitarla o borrarla) se aplaza hasta que termine, y se avisa. Los cambios se
        /// guardan en el JSON al aplicarse.
        /// </para>
        /// </remarks>
        /// <param name="args">Argumentos del comando.</param>
        public static void RegionCommand(CommandArgs args)
        {
            // Sin parámetros: la ayuda.
            if (args.Parameters.Count == 0)
            {
                args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_Help_Exist"));
                args.Player.SendInfoMessage(PvPTerrai18n.GetString("Cmd_Reg_Help_Assign"));
                args.Player.SendInfoMessage(PvPTerrai18n.GetString("Cmd_Reg_Help_Remove"));
                args.Player.SendInfoMessage(PvPTerrai18n.GetString("Cmd_Reg_Help_Redefine"));

                args.Player.SendMessage("-----------------------------------------", 150, 150, 150);

                args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_Help_New"));
                args.Player.SendInfoMessage(PvPTerrai18n.GetString("Cmd_Reg_Help_Set"));
                args.Player.SendInfoMessage(PvPTerrai18n.GetString("Cmd_Reg_Help_Define"));
                args.Player.SendInfoMessage(PvPTerrai18n.GetString("Cmd_Reg_Help_Delete"));
                return;
            }

            // El subcomando no distingue mayúsculas; los nombres de región, sí.
            string subCmd = args.Parameters[0].ToLowerInvariant();
            var configs = PvPTerraJson.Config.RegionConfigs;

            switch (subCmd)
            {
                // assign [nombre] [modo] [recompensa?]: hace arena una región de TShock que ya
                // existe. Sin recompensa, la DefaultReward.
                case "assign":
                {
                    if (args.Parameters.Count < 3)
                    {
                        args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_Assign_Syntax"));
                        return;
                    }

                    string name = args.Parameters[1];
                    if (!ValidateModeAndReward(args.Player, args.Parameters[2], args.Parameters.Count >= 4 ? args.Parameters[3] : null,
                            out string mode, out string reward))
                        return;

                    // La región tiene que existir en TShock, con el nombre exacto.
                    if (TShock.Regions.GetRegionByName(name) == null)
                    {
                        args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_NotExist", name));
                        return;
                    }

                    AssignOrUpdate(args.Player, name, mode, reward, isDefine: false);
                    break;
                }

                // define [nombre] [modo] [recompensa?]: como assign, pero si la región no existe la
                // crea con los puntos marcados con set.
                case "define":
                {
                    if (args.Parameters.Count < 3)
                    {
                        args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_Define_Syntax"));
                        return;
                    }

                    string name = args.Parameters[1];
                    if (!ValidateModeAndReward(args.Player, args.Parameters[2], args.Parameters.Count >= 4 ? args.Parameters[3] : null,
                            out string mode, out string reward))
                        return;

                    // Si no existe, la crea /region define. Si no la crea (faltan los puntos o el
                    // permiso), TShock ya ha dado su error y aquí se sale sin más.
                    if (TShock.Regions.GetRegionByName(name) == null)
                    {
                        Commands.HandleCommand(args.Player, $"/region define \"{name}\"");
                        if (TShock.Regions.GetRegionByName(name) == null) return;
                    }

                    AssignOrUpdate(args.Player, name, mode, reward, isDefine: true);
                    break;
                }

                // remove [nombre]: la región deja de ser arena; la región de TShock se queda.
                case "remove":
                {
                    if (args.Parameters.Count < 2)
                    {
                        args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_Remove_Syntax"));
                        return;
                    }

                    string name = args.Parameters[1];
                    if (!configs.ContainsKey(name))
                    {
                        args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_NotAssigned", name));
                        return;
                    }

                    var change = new PendingArenaChange { Kind = PendingArenaChange.ChangeKind.Remove };
                    if (PvPTerraMatch.RequestChange(name, change, args.Player))
                        args.Player.SendSuccessMessage(PvPTerrai18n.GetString("Cmd_Reg_Removed", name));
                    break;
                }

                // redefine [nombre] [modo] [recompensa]: cambia solo el modo y la recompensa; el
                // resto de la configuración se queda. Aquí la recompensa es obligatoria.
                case "redefine":
                {
                    if (args.Parameters.Count < 4)
                    {
                        args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_Redefine_Syntax"));
                        args.Player.SendInfoMessage(PvPTerrai18n.GetString("Cmd_Reg_Redefine_Example"));
                        return;
                    }

                    string name = args.Parameters[1];
                    if (!ValidateModeAndReward(args.Player, args.Parameters[2], args.Parameters[3], out string mode, out string reward))
                        return;

                    if (!configs.ContainsKey(name))
                    {
                        args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_Redefine_Error", name));
                        return;
                    }

                    var change = new PendingArenaChange { Kind = PendingArenaChange.ChangeKind.Update, Mode = mode, Reward = reward };
                    if (PvPTerraMatch.RequestChange(name, change, args.Player))
                        args.Player.SendSuccessMessage(PvPTerrai18n.GetString("Cmd_Reg_Redefined", name, mode, RewardText(reward)));
                    break;
                }

                // set [1/2]: lo pasa a /region set de TShock; el siguiente bloque que golpee el
                // jugador marca ese punto.
                case "set":
                    if (args.Parameters.Count > 1)
                        Commands.HandleCommand(args.Player, $"/region set {args.Parameters[1]}");
                    else
                        args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_Set_Syntax"));
                    break;

                // delete [nombre]: borra la región de TShock y, si era arena, su configuración.
                case "delete":
                {
                    if (args.Parameters.Count < 2)
                    {
                        args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_Delete_Syntax"));
                        return;
                    }

                    string name = args.Parameters[1];

                    // Borrar regiones de TShock es cosa de tshock.admin.region.
                    if (!args.Player.HasPermission("tshock.admin.region"))
                    {
                        args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_NoRegionPermission"));
                        return;
                    }

                    bool isArena = configs.ContainsKey(name);
                    if (TShock.Regions.GetRegionByName(name) == null && !isArena)
                    {
                        args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_NotExist", name));
                        return;
                    }

                    // Con una partida en curso, todo se aplaza hasta que termine.
                    if (isArena && (PvPTerraMatch.IsMatchActive(name) || PvPTerraMatch.HasPendingChange(name)))
                    {
                        PvPTerraMatch.RequestChange(name, new PendingArenaChange { Kind = PendingArenaChange.ChangeKind.Delete }, args.Player);
                        return;
                    }

                    // Si no, la región se borra ahora con /region delete, y se comprueba que de
                    // verdad se ha borrado antes de quitar la arena.
                    if (TShock.Regions.GetRegionByName(name) != null)
                    {
                        Commands.HandleCommand(args.Player, $"/region delete \"{name}\"");
                        if (TShock.Regions.GetRegionByName(name) != null)
                        {
                            args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_DeleteFailed", name));
                            return;
                        }
                    }

                    if (isArena)
                        PvPTerraMatch.RequestChange(name, new PendingArenaChange { Kind = PendingArenaChange.ChangeKind.Remove }, args.Player);

                    args.Player.SendSuccessMessage(PvPTerrai18n.GetString("Cmd_Reg_Deleted", name));
                    break;
                }

                // Subcomando desconocido.
                default:
                    args.Player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_Unknown"));
                    break;
            }
        }

        /// <summary>
        /// Comprueba el modo y la recompensa que se han escrito y los deja en su forma canónica.
        /// Si alguno no vale, se lo dice al administrador.
        /// </summary>
        /// <param name="player">Quien ejecuta el comando.</param>
        /// <param name="modeText">Modo escrito.</param>
        /// <param name="rewardText">Recompensa escrita; null si no se ha indicado.</param>
        /// <param name="mode">El modo, como "FFA" o "2vs2".</param>
        /// <param name="reward">La recompensa en minúsculas, o null si no se ha indicado.</param>
        /// <returns><c>true</c> si los dos valen.</returns>
        private static bool ValidateModeAndReward(TSPlayer player, string modeText, string rewardText, out string mode, out string reward)
        {
            reward = null;
            if (!PvPTerraMisc.TryParseMode(modeText, out mode, out _))
            {
                player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_InvalidMode", modeText));
                return false;
            }

            if (rewardText != null)
            {
                if (!PvPTerraMisc.TryParseCoinString(rewardText, out _))
                {
                    player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_InvalidReward", rewardText));
                    return false;
                }
                reward = rewardText.Trim().ToLowerInvariant();
            }
            return true;
        }

        /// <summary>
        /// La recompensa para mostrarla: la indicada, o la DefaultReward si no se indicó.
        /// </summary>
        private static string RewardText(string reward)
        {
            return reward ?? PvPTerraJson.Config.DefaultReward;
        }

        /// <summary>
        /// assign y define: si la región aún no es arena, la crea con el modo y la recompensa (lo
        /// demás, heredado de la configuración global); si ya lo es, cambia solo esos dos valores y
        /// avisa de que ya existía. El cambio se aplaza si tiene una partida en curso.
        /// </summary>
        /// <param name="player">Quien ejecuta el comando.</param>
        /// <param name="name">Nombre de la región.</param>
        /// <param name="mode">Modo, ya validado.</param>
        /// <param name="reward">Recompensa, ya validada; null para heredar la
        /// DefaultReward.</param>
        /// <param name="isDefine">Si viene de define (cambia el texto de la confirmación).</param>
        private static void AssignOrUpdate(TSPlayer player, string name, string mode, string reward, bool isDefine)
        {
            var configs = PvPTerraJson.Config.RegionConfigs;
            if (configs.ContainsKey(name))
            {
                var change = new PendingArenaChange { Kind = PendingArenaChange.ChangeKind.Update, Mode = mode, Reward = reward };
                if (PvPTerraMatch.RequestChange(name, change, player))
                    player.SendSuccessMessage(PvPTerrai18n.GetString("Cmd_Reg_Updated", name, mode, RewardText(reward)));
                return;
            }

            // Arena nueva. Quien ya esté dentro no cuenta hasta que salga y vuelva a entrar:
            // OnGameUpdate solo reacciona a los cambios de región.
            configs[name] = new RegionSettings { Mode = mode, PvPreward = reward };
            if (!PvPTerraMatch.SaveConfig())
                player.SendErrorMessage(PvPTerrai18n.GetString("Cmd_Reg_SaveFailed"));

            if (isDefine)
                player.SendSuccessMessage(PvPTerrai18n.GetString("Cmd_Reg_Defined", mode, RewardText(reward)));
            else
                player.SendSuccessMessage(PvPTerrai18n.GetString("Cmd_Reg_Assigned", name, mode, RewardText(reward)));
        }
    }
}