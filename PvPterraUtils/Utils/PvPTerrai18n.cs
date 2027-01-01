using System;
using System.Collections.Generic;
using TShockAPI;

namespace PvPterraUtils.Utils
{
    /// <summary>
    /// Textos del plugin, para los jugadores y para la consola, en español, inglés y portugués de
    /// Brasil. Cada texto tiene una clave en inglés, con un prefijo según su uso (Cmd_ para los
    /// comandos, Reg_ para las arenas, Log_ para la consola...), y se pide con
    /// <see cref="GetString"/>.
    /// </summary>
    /// <remarks>
    /// Un texto nuevo se añade en los tres idiomas, con la misma clave y en el mismo orden. Las
    /// etiquetas del chat de Terraria, como [c/FFD700:texto] o [i/s5:73], no se pueden anidar: una
    /// etiqueta se cierra en el primer ] que encuentra, salvo que vaya escapado (\]). Por eso los
    /// textos que empiezan por [PvPterra] o llevan iconos de monedas no van dentro de una etiqueta
    /// de color: se envían con su color (SendMessage con r, g, b).
    /// </remarks>
    public class PvPTerrai18n
    {
        /// <summary>
        /// Idioma activo: "es", "en" o "pt". Lo pone PvPTerraJson.LoadConfig con el
        /// PvPdefaultLang de la configuración, ya comprobado; hasta entonces vale "en".
        /// </summary>
        public static string CurrentLang = "en";

        /// <summary>
        /// Los textos, por idioma: para cada código de idioma, un diccionario de clave a texto.
        /// Los códigos de idioma no distinguen mayúsculas ("ES" vale como "es"); las claves sí.
        /// </summary>
        /// <remarks>
        /// Los tres idiomas tienen las mismas claves, en el mismo orden. Nota: una clave
        /// repetida en un idioma hace fallar la inicialización de la clase (el Add lanza
        /// ArgumentException), y desde entonces cualquier uso de PvPTerrai18n lanza
        /// TypeInitializationException: no sale ningún texto del plugin.
        /// </remarks>
        private static Dictionary<string, Dictionary<string, string>> _texts = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            // Español, el idioma de reserva: GetString lo usa cuando el idioma activo no tiene la
            // clave.
            { "es", new Dictionary<string, string>
                {
                    { "PvP_EnterZone", "[c/FF0000:Entraste en la zona PvP: {0}. El modo es {1}.]" },
                    { "Cmd_NotInPvP", "Actualmente no te encuentras en ninguna zona PvP." },
                    { "Cmd_TeamSet", "Preferencia de equipo establecida a: {0}." },
                    { "Cmd_TeamCleared", "Preferencia de equipo eliminada: al entrar se te asignará el equipo que toque." },
                    { "Cmd_InvalidTeam", "Equipo no válido. Usa: red, blue, green, yellow, pink, spectator o none." },
                    { "PvP_NeedAccount", "[PvPterra] El PvP no está disponible sin cuenta. Regístrate con /register e inicia sesión con /login." },

                    // --- Mensajes del Núcleo (Core) ---
                    { "Log_LeaveCombat", "[PvPterra] {0} se desconectó en combate. Kill otorgada a {1}." },
                    { "Core_FleeReward", "[PvPterra] {0} huyó del combate. ¡Has recibido la kill!" },
                    { "Core_FleeNotice", "[PvPterra] Te desconectaste en combate: la baja fue para {0}." },
                    { "Core_ReloadSuccess", "[PvPterra] Configuración JSON recargada correctamente desde el disco." },
                    { "Core_ReloadFailed", "[PvPterra] No se ha podido recargar PvPterraConfig.json: {0}. Sigue en uso la configuración anterior." },
                    { "Core_TeamReassigned", "[PvPterra] Espacios insuficientes en el equipo {0}. Se te reasignó a {1}." },
                    { "Global_EnterArena", "[PvPterra] Entras en una arena: dejas el PvP Global mientras estés dentro." },

                    // --- Rachas de bajas ---
                    { "Streak_3", "¡{0} hizo una triple kill!" },
                    { "Streak_5", "¡{0} ha hecho una penta kill!" },
                    { "Streak_10", "¡{0} es IMPARABLE! (10 muertes)" },
                    { "Streak_15", "¡{0} es DIVINO! (15 muertes)" },
                    { "Streak_20", "¡{0} es LEGENDARIO! (20 muertes)" },
                    { "Streak_End", "¡{0} ha terminado con la racha de {1}!" },

                    // --- Registros de Sistema (Consola) ---
                    { "Log_ConfigNew", "[PvPterra] Generando un PvPterraConfig.json nuevo con todas las opciones..." },
                    { "Log_ConfigLoadError", "[PvPterra] No se ha cargado PvPterraConfig.json: {0}. Sigue en uso la configuración anterior (al arrancar, la de por defecto) y el archivo no se toca hasta que se lea bien." },
                    { "Log_ConfigSaveError", "[PvPterra] Error al guardar JSON: {0}" },
                    { "Log_ConfigSaveBlocked", "[PvPterra] No se guarda PvPterraConfig.json: tiene un error y se sobrescribiría. Corrígelo y usa /reload; hasta entonces, los cambios solo están en memoria." },
                    { "Log_ConfigEmpty", "El archivo está vacío o incompleto." },
                    { "Log_ConfigMissingOptions", "[PvPterra] Opciones que no están en PvPterraConfig.json (valen por defecto): {0}" },
                    { "Log_ConfigInvalidMode", "[PvPterra] La arena '{0}' tiene un modo no válido ('{1}'): se juega como FFA." },
                    { "Log_ConfigInvalidReward", "[PvPterra] La recompensa de '{0}' no es válida ('{1}'): se usa 'none'." },
                    { "Log_ConfigInvalidLang", "[PvPterra] El idioma '{0}' no existe (es, en, pt): se usa el inglés." },
                    { "Log_ConfigInvalidValue", "[PvPterra] Valor no válido en {0}: '{1}'. Se usa {2}." },
                    { "Log_BackupSaveError", "[PvPterra] No se ha podido guardar la copia de estado de {0}: {1}" },
                    { "Log_PendingChangesError", "[PvPterra] No se han podido leer o guardar los cambios pendientes de las arenas: {0}" },
                    { "Log_BackupUnreadable", "[PvPterra] La copia de estado de {0} no se puede leer ({1}); se ha apartado como {2}." },
                    { "Log_LoginRecoverError", "[PvPterra] Error al recuperar el inventario de {0} al iniciar sesión: {1}" },
                    { "Log_DbError", "[PvPterra] Error en la base de datos del ranking: {0}" },
                    { "Log_SchedulerError", "[PvPterra] Error en una acción diferida: {0}\n{1}" },
                    { "Log_DeathEntry", "{0} mató a {1} en {2} (recompensa: {3})." },
                    { "Log_FarmedKill", "no cuenta, misma pareja hace menos de 5 minutos" },
                    { "Log_WriteError", "[PvPterra] No se ha podido escribir en pvpterra.log: {0}" },

                    // --- Mensajes de Combate y Bloqueos ---
                    { "Combat_TeamLocked", "[PvPterra] Tu equipo está bloqueado por las reglas de la arena. (Asignado: {0})" },
                    { "Combat_LoadoutLocked", "[PvPterra] No puedes cambiar de carga (Loadout) en la arena." },
                    { "Combat_SlotLocked", "[PvPterra] Este slot está bloqueado en la arena." },
                    { "Combat_StorageLocked", "[PvPterra] Con el kit de la arena no puedes usar huchas, cofres ni expositores." },
                    { "Combat_PvPLocked", "[PvPterra] No puedes cambiar el PvP mientras estés en una arena o en el PvP Global." },
                    { "Combat_KillReward", "[PvPterra] ¡Has recibido {0} por derrotar a {1}!" },
                    { "Combat_KillRewardExhausted", "[PvPterra] Demasiadas bajas en poco tiempo: esta no da dinero." },
                    { "Combat_DropLocked", "[PvPterra] Reglas de arena: No puedes arrojar objetos al suelo." },
                    { "Combat_PickupLocked", "[PvPterra] Reglas de arena: El contrabando está prohibido." },
                    { "Combat_CommandBlocked", "[PvPterra] No puedes usar /{0} mientras estés en el PvP." },

                    // --- Comandos de Usuario ---
                    { "Cmd_Info_Error", "Error al leer la información de la región actual." },
                    { "Cmd_Info_Title", "--- Información PvP: {0} ---" },
                    { "Cmd_Info_Mode", "Modo de Juego: {0}" },
                    { "Cmd_Info_Reward", "Recompensa por Kill / Costo de Entrada: {0}" },
                    { "Cmd_Info_Team", "Equipo Actual: {0}" },
                    { "Cmd_Info_TeamFFA", "Sin Equipo (FFA)" },
                    { "Cmd_Info_InCombat", "¡ESTÁS EN COMBATE! ({0}s restantes)" },
                    { "Cmd_Info_Attacker", "Último agresor: {0}" },
                    { "Cmd_Info_Safe", "Estado: Seguro (Puedes salir de la región sin penalización)." },
                    { "Cmd_Rank_Empty", "El ranking está vacío. ¡Ve a derramar algo de sangre!" },
                    { "Cmd_Rank_Global", "-- TOP 10 PvP GLOBAL --" },
                    { "Cmd_Rank_Region", "-- TOP 10 PvP ({0}) --" },
                    { "Cmd_Team_Syntax", "Sintaxis incorrecta. Uso: /pvpteam [color/none/spectator] [jugador?]" },
                    { "Cmd_Team_Options", "Opciones: red, blue, green, yellow, pink, none, spectator" },
                    { "Cmd_TeamPrefNextEntry", "Se aplicará la próxima vez que entres en una arena o en el PvP Global." },
                    { "Cmd_TeamTargetSet", "[PvPterra] Preferencia de equipo de {0}: {1}." },
                    { "Cmd_TeamTargetNotFound", "No se encuentra al jugador '{0}'." },
                    { "Cmd_TeamConsoleNeedsTarget", "Desde la consola, indica el jugador: /pvpteam [opción] [jugador]." },
                    { "Cmd_TeamNoPermissionOther", "No tienes permiso para cambiar la preferencia de otro jugador (pvpterra.admin.team)." },

                    // --- Comandos de Admin ---
                    { "Cmd_Active_Syntax", "Uso: /pvpactive [t/f] [modo] [recompensa] [--ignoreteam / --forceteam]" },
                    { "Cmd_Active_Off", "[PvPterra] El PvP Global ha sido desactivado." },
                    { "Cmd_Active_On", "[PvPterra] ¡PVP GLOBAL ACTIVADO!" },
                    { "Cmd_Active_Status", "Modo: {0} | Recompensa: {1}" },
                    { "Cmd_Active_Force", "[PvPterra] ¡Has sido forzado al combate global! Tu equipo es {0}." },
                    { "Cmd_Active_AlreadyOn", "[PvPterra] El PvP Global ya está activo. Apágalo con /pvpactive f para cambiarlo." },
                    { "Cmd_Active_AlreadyOff", "[PvPterra] El PvP Global no está activo." },
                    { "Cmd_Active_FlagsConflict", "Usa solo una de las dos opciones: --forceteam o --ignoreteam." },

                    // --- Gestión de Inventario y Economía ---
                    { "Inv_StoneEquipped", "[PvPterra] Se te ha equipado una Piedra de Carga para bloquear el contrabando." },
                    { "Inv_RecoverSuccess", "[PvPterra] ¡Tu inventario original ha sido recuperado de la copia de seguridad!" },
                    { "Inv_RecoverFailed", "[PvPterra] Tu copia de seguridad no se ha podido leer. Avisa a un administrador." },
                    { "Inv_RestoreSuccess", "[PvPterra] Se te ha devuelto tu inventario original." },
                    { "Inv_RewardPending", "[PvPterra] ¡Tus ganancias ({0}) han sido añadidas a tu inventario!" },
                    { "Inv_EscrowRefunded", "[PvPterra] La partida no llegó a terminar: se te devuelve la entrada ({0})." },
                    { "Inv_RestockSuccess", "[PvPterra] ¡Tus suministros han sido reabastecidos!" },

                    // --- Mensajes de Región y Estado de Partida ---
                    { "Reg_RespawnRestore", "[PvPterra] Has reaparecido. Tu inventario original ha sido restaurado." },
                    { "Reg_SpectatorEliminated", "[PvPterra] Has sido eliminado. Modo espectador activado (Usa la Scrying Orb)." },
                    { "Reg_FleeKill", "[PvPterra] ¡Fuiste asesinado por intentar huir del combate!" },
                    { "Reg_GraceStart", "[PvPterra] Has salido de '{0}'. El PvP sigue {1} s: vuelve antes y sigues en la partida. Si entras en combate fuera y no vuelves, cuenta como huir." },
                    { "Reg_GraceBack", "[PvPterra] Has vuelto a tiempo: sigues en la partida." },
                    { "Reg_LeaveRestore", "[PvPterra] Saliste de la zona PvP ({0}). Tu inventario ha sido restaurado." },
                    { "Reg_LeaveNoRestore", "[PvPterra] Saliste de la zona PvP ({0})." },
                    { "Reg_FFANeedFunds", "[PvPterra] Necesitas {0} para entrar al FFA." },
                    { "Reg_FFAEnter", "[PvPterra] ¡Has entrado al combate FFA!" },
                    { "Reg_WaitingPlayers", "[PvPterra] Esperando jugadores para {0} ({1}/{2})" },
                    { "Reg_WaitingChange", "[PvPterra] La arena se va a reconfigurar en cuanto termine la partida en curso. Espera un momento." },
                    { "Reg_KickNoFunds", "[PvPterra] Fuiste expulsado de la sala por no tener los {0} requeridos." },
                    { "Reg_MatchAbortedFunds", "[PvPterra] Un jugador no tenía fondos suficientes. Volviendo a la sala de espera..." },
                    { "Reg_MatchStarted", "[PvPterra] ¡Cupos llenos ({0}/{0})! ¡La partida {1} ha comenzado!" },
                    { "Reg_MatchEndWinner", "[PvPterra] ¡Batalla terminada! Ganadores: Equipo {0} ({1})" },
                    { "Reg_MatchEndTie", "[PvPterra] ¡La batalla ha terminado en Empate!" },
                    { "Reg_ResetTimer", "[PvPterra] Activando sala de espera en 5 segundos..." },
                    { "Reg_TeamRestored", "[PvPterra] ¡Tu equipo ha sido restaurado a la fuerza por la arena!" },
                    { "Reg_SpectatorInCourse", "[PvPterra] Hay una batalla en curso, entraste como espectador." },
                    { "Reg_SpectatorPref", "[PvPterra] Entraste en modo espectador (Preferencia guardada)." },
                    { "Reg_TeamFull", "[PvPterra] No puedes entrar. El equipo {0} ya está lleno o no participa." },
                    { "Reg_ArenaFull", "[PvPterra] No puedes entrar. Todas las vacantes de combate para {0} están llenas." },
                    { "Reg_InternalError", "[PvPterra] Error interno al activar tu PvP. Revisa la consola." },
                    { "Reg_StrictBuffs", "[PvPterra] Los buffs de esta arena son obligatorios: se te han vuelto a poner." },
                    { "Reg_ChangeApplied", "[PvPterra] Se ha aplicado el cambio pendiente de la arena '{0}'." },
                    { "Reg_ArenaClosed", "[PvPterra] '{0}' ha dejado de ser una arena." },
                    { "Log_EnterRegionError", "[PvPterra] ERROR CRÍTICO en EnterPvPRegion: {0}\n{1}" },

                    // --- Ayuda de Comandos de Región ---
                    { "Cmd_Reg_Help_Exist", "Opciones para regiones existentes:" },
                    { "Cmd_Reg_Help_Assign", "/pvpregion assign [nombre] [modo] [recompensa?]" },
                    { "Cmd_Reg_Help_Remove", "/pvpregion remove [nombre]" },
                    { "Cmd_Reg_Help_Redefine", "/pvpregion redefine [nombre] [modo] [recompensa]" },
                    { "Cmd_Reg_Help_New", "Opciones para crear regiones desde cero:" },
                    { "Cmd_Reg_Help_Set", "/pvpregion set [1/2]" },
                    { "Cmd_Reg_Help_Define", "/pvpregion define [nombre] [modo] [recompensa?]" },
                    { "Cmd_Reg_Help_Delete", "/pvpregion delete [nombre]" },

                    // --- Respuestas de Comandos de Región ---
                    { "Cmd_Reg_Assign_Syntax", "Uso: /pvpregion assign [nombre] [modo] [recompensa?]" },
                    { "Cmd_Reg_NotExist", "La región '{0}' no existe. Créala primero o usa /pvpregion define." },
                    { "Cmd_Reg_Assigned", "[PvPterra] '{0}' asignada. Modo: {1} | Recompensa: {2}." },
                    { "Cmd_Reg_Updated", "[PvPterra] '{0}' ya era una arena: se cambian su modo ({1}) y su recompensa ({2}); el resto de su configuración se mantiene." },
                    { "Cmd_Reg_InvalidMode", "Modo no válido: '{0}'. Usa FFA o de 2 a 5 equipos, como 2vs2 o 3vs3vs4." },
                    { "Cmd_Reg_InvalidReward", "Recompensa no válida: '{0}'. Usa none o una cantidad con su moneda: 50c, 20s, 5g o 1p." },
                    { "Cmd_Reg_Deferred", "[PvPterra] La arena '{0}' tiene una partida en curso: el cambio se aplicará cuando termine." },
                    { "Cmd_Reg_SaveFailed", "[PvPterra] El cambio está hecho, pero no se ha podido guardar en PvPterraConfig.json (mira la consola): se perderá al reiniciar o con /reload." },
                    { "Cmd_Reg_Define_Syntax", "Uso: /pvpregion define [nombre] [modo] [recompensa?]" },
                    { "Cmd_Reg_Defined", "[PvPterra] Creada y definida. Modo: {0} | Recompensa: {1}." },
                    { "Cmd_Reg_Remove_Syntax", "Uso: /pvpregion remove [nombre]" },
                    { "Cmd_Reg_Removed", "[PvPterra] Zona PvP removida de '{0}'. (La región física sigue intacta)." },
                    { "Cmd_Reg_NotAssigned", "La región '{0}' no estaba asignada como zona PvP." },
                    { "Cmd_Reg_Redefine_Syntax", "Uso: /pvpregion redefine [nombre] [XvsX/FFA] [Recompensa]" },
                    { "Cmd_Reg_Redefine_Example", "Ejemplo: /pvpregion redefine Arena 2vs2 5g" },
                    { "Cmd_Reg_Redefine_Error", "La región '{0}' no es una zona PvP. Usa /pvpregion assign primero." },
                    { "Cmd_Reg_Redefined", "[PvPterra] Región '{0}' actualizada -> Modo: {1} | Recompensa: {2}." },
                    { "Cmd_Reg_Set_Syntax", "Uso: /pvpregion set [1/2]" },
                    { "Cmd_Reg_Delete_Syntax", "Uso: /pvpregion delete [nombre]" },
                    { "Cmd_Reg_NoRegionPermission", "Para borrar regiones necesitas también el permiso tshock.admin.region." },
                    { "Cmd_Reg_DeleteFailed", "[PvPterra] TShock no ha borrado la región '{0}' (mira su mensaje): la arena no se ha tocado." },
                    { "Cmd_Reg_Deleted", "[PvPterra] Región física '{0}' DESTRUIDA del mapa y eliminada del PvP." },
                    { "Cmd_Reg_Unknown", "Subcomando no reconocido. Escribe /pvpregion para ver la ayuda." },

                    // --- Textos sueltos ---
                    { "Misc_Nothing", "Nada" },
                    { "Misc_GlobalPvP", "PvP Global" },
                }
            },

            // Inglés: las mismas claves, en el mismo orden.
            { "en", new Dictionary<string, string>
                {
                    { "PvP_EnterZone", "[c/FF0000:You entered the PvP zone: {0}. Mode is {1}.]" },
                    { "Cmd_NotInPvP", "You are not currently in any PvP zone." },
                    { "Cmd_TeamSet", "Team preference set to: {0}." },
                    { "Cmd_TeamCleared", "Team preference cleared: you will be assigned a team when you enter." },
                    { "Cmd_InvalidTeam", "Invalid team. Use: red, blue, green, yellow, pink, spectator or none." },
                    { "PvP_NeedAccount", "[PvPterra] PvP is not available without an account. Register with /register and log in with /login." },

                    // --- Mensajes del Núcleo (Core) ---
                    { "Log_LeaveCombat", "[PvPterra] {0} disconnected during combat. Kill awarded to {1}." },
                    { "Core_FleeReward", "[PvPterra] {0} fled from combat. You received the kill!" },
                    { "Core_FleeNotice", "[PvPterra] You disconnected during combat: the kill went to {0}." },
                    { "Core_ReloadSuccess", "[PvPterra] JSON configuration reloaded successfully from disk." },
                    { "Core_ReloadFailed", "[PvPterra] PvPterraConfig.json could not be reloaded: {0}. The previous configuration is still in use." },
                    { "Core_TeamReassigned", "[PvPterra] Not enough slots in team {0}. You were reassigned to {1}." },
                    { "Global_EnterArena", "[PvPterra] You entered an arena: you leave Global PvP while you are inside." },

                    // --- Rachas de bajas ---
                    { "Streak_3", "{0} got a triple kill!" },
                    { "Streak_5", "{0} got a penta kill!" },
                    { "Streak_10", "{0} is UNSTOPPABLE! (10 kills)" },
                    { "Streak_15", "{0} is DIVINE! (15 kills)" },
                    { "Streak_20", "{0} is LEGENDARY! (20 kills)" },
                    { "Streak_End", "{0} has ended {1}'s kill streak!" },

                    // --- Registros de Sistema (Consola) ---
                    { "Log_ConfigNew", "[PvPterra] Generating a new PvPterraConfig.json with all options..." },
                    { "Log_ConfigLoadError", "[PvPterra] PvPterraConfig.json was not loaded: {0}. The previous configuration is still in use (the default one at startup) and the file will not be touched until it loads correctly." },
                    { "Log_ConfigSaveError", "[PvPterra] Error saving JSON: {0}" },
                    { "Log_ConfigSaveBlocked", "[PvPterra] PvPterraConfig.json is not saved: it has an error and would be overwritten. Fix it and use /reload; until then, changes are only kept in memory." },
                    { "Log_ConfigEmpty", "The file is empty or incomplete." },
                    { "Log_ConfigMissingOptions", "[PvPterra] Options missing from PvPterraConfig.json (using their default value): {0}" },
                    { "Log_ConfigInvalidMode", "[PvPterra] Arena '{0}' has an invalid mode ('{1}'): it is played as FFA." },
                    { "Log_ConfigInvalidReward", "[PvPterra] The reward of '{0}' is not valid ('{1}'): 'none' is used." },
                    { "Log_ConfigInvalidLang", "[PvPterra] Language '{0}' does not exist (es, en, pt): English is used." },
                    { "Log_ConfigInvalidValue", "[PvPterra] Invalid value in {0}: '{1}'. Using {2}." },
                    { "Log_BackupSaveError", "[PvPterra] The state backup of {0} could not be saved: {1}" },
                    { "Log_PendingChangesError", "[PvPterra] The pending arena changes could not be read or saved: {0}" },
                    { "Log_BackupUnreadable", "[PvPterra] The state backup of {0} cannot be read ({1}); it was moved aside as {2}." },
                    { "Log_LoginRecoverError", "[PvPterra] Error recovering the inventory of {0} on login: {1}" },
                    { "Log_DbError", "[PvPterra] Ranking database error: {0}" },
                    { "Log_SchedulerError", "[PvPterra] Error in a delayed action: {0}\n{1}" },
                    { "Log_DeathEntry", "{0} killed {1} in {2} (reward: {3})." },
                    { "Log_FarmedKill", "does not count, same pair less than 5 minutes ago" },
                    { "Log_WriteError", "[PvPterra] Could not write to pvpterra.log: {0}" },

                    // --- Mensajes de Combate y Bloqueos ---
                    { "Combat_TeamLocked", "[PvPterra] Your team is locked by arena rules. (Assigned: {0})" },
                    { "Combat_LoadoutLocked", "[PvPterra] You cannot change loadouts in the arena." },
                    { "Combat_SlotLocked", "[PvPterra] This slot is locked in the arena." },
                    { "Combat_StorageLocked", "[PvPterra] You can't use banks, chests or displays while you have the arena kit." },
                    { "Combat_PvPLocked", "[PvPterra] You cannot change your PvP while in an arena or in Global PvP." },
                    { "Combat_KillReward", "[PvPterra] You received {0} for defeating {1}!" },
                    { "Combat_KillRewardExhausted", "[PvPterra] Too many kills in a short time: this one gives no money." },
                    { "Combat_DropLocked", "[PvPterra] Arena rules: You cannot drop items on the ground." },
                    { "Combat_PickupLocked", "[PvPterra] Arena rules: Contraband is prohibited." },
                    { "Combat_CommandBlocked", "[PvPterra] You cannot use /{0} while in PvP." },

                    // --- Comandos de Usuario ---
                    { "Cmd_Info_Error", "Error reading current region information." },
                    { "Cmd_Info_Title", "--- PvP Information: {0} ---" },
                    { "Cmd_Info_Mode", "Game Mode: {0}" },
                    { "Cmd_Info_Reward", "Kill Reward / Entry Cost: {0}" },
                    { "Cmd_Info_Team", "Current Team: {0}" },
                    { "Cmd_Info_TeamFFA", "No Team (FFA)" },
                    { "Cmd_Info_InCombat", "YOU ARE IN COMBAT! ({0}s remaining)" },
                    { "Cmd_Info_Attacker", "Last attacker: {0}" },
                    { "Cmd_Info_Safe", "Status: Safe (You can leave the region without penalty)." },
                    { "Cmd_Rank_Empty", "The ranking is empty. Go spill some blood!" },
                    { "Cmd_Rank_Global", "-- TOP 10 GLOBAL PvP --" },
                    { "Cmd_Rank_Region", "-- TOP 10 PvP ({0}) --" },
                    { "Cmd_Team_Syntax", "Incorrect syntax. Usage: /pvpteam [color/none/spectator] [player?]" },
                    { "Cmd_Team_Options", "Options: red, blue, green, yellow, pink, none, spectator" },
                    { "Cmd_TeamPrefNextEntry", "It will apply the next time you enter an arena or Global PvP." },
                    { "Cmd_TeamTargetSet", "[PvPterra] Team preference of {0}: {1}." },
                    { "Cmd_TeamTargetNotFound", "Player '{0}' not found." },
                    { "Cmd_TeamConsoleNeedsTarget", "From the console, specify the player: /pvpteam [option] [player]." },
                    { "Cmd_TeamNoPermissionOther", "You do not have permission to change another player's preference (pvpterra.admin.team)." },

                    // --- Comandos de Admin ---
                    { "Cmd_Active_Syntax", "Usage: /pvpactive [t/f] [mode] [reward] [--ignoreteam / --forceteam]" },
                    { "Cmd_Active_Off", "[PvPterra] Global PvP has been disabled." },
                    { "Cmd_Active_On", "[PvPterra] GLOBAL PVP ACTIVATED!" },
                    { "Cmd_Active_Status", "Mode: {0} | Reward: {1}" },
                    { "Cmd_Active_Force", "[PvPterra] You have been forced into global combat! Your team is {0}." },
                    { "Cmd_Active_AlreadyOn", "[PvPterra] Global PvP is already active. Turn it off with /pvpactive f to change it." },
                    { "Cmd_Active_AlreadyOff", "[PvPterra] Global PvP is not active." },
                    { "Cmd_Active_FlagsConflict", "Use only one of the two options: --forceteam or --ignoreteam." },

                    // --- Gestión de Inventario y Economía ---
                    { "Inv_StoneEquipped", "[PvPterra] An Encumbering Stone has been equipped to block contraband." },
                    { "Inv_RecoverSuccess", "[PvPterra] Your original inventory has been recovered from the backup!" },
                    { "Inv_RecoverFailed", "[PvPterra] Your backup could not be read. Please tell an administrator." },
                    { "Inv_RestoreSuccess", "[PvPterra] Your original inventory has been returned." },
                    { "Inv_RewardPending", "[PvPterra] Your earnings ({0}) have been added to your inventory!" },
                    { "Inv_EscrowRefunded", "[PvPterra] The match did not finish: your entry fee is returned ({0})." },
                    { "Inv_RestockSuccess", "[PvPterra] Your supplies have been restocked!" },

                    // --- Mensajes de Región y Estado de Partida ---
                    { "Reg_RespawnRestore", "[PvPterra] You have respawned. Your original inventory has been restored." },
                    { "Reg_SpectatorEliminated", "[PvPterra] You have been eliminated. Spectator mode activated (Use the Scrying Orb)." },
                    { "Reg_FleeKill", "[PvPterra] You were killed for trying to flee from combat!" },
                    { "Reg_GraceStart", "[PvPterra] You left '{0}'. PvP stays on for {1} s: come back in time and you are still in the match. If you get into combat outside and don't come back, it counts as fleeing." },
                    { "Reg_GraceBack", "[PvPterra] You came back in time: you are still in the match." },
                    { "Reg_LeaveRestore", "[PvPterra] You left the PvP zone ({0}). Your inventory has been restored." },
                    { "Reg_LeaveNoRestore", "[PvPterra] You left the PvP zone ({0})." },
                    { "Reg_FFANeedFunds", "[PvPterra] You need {0} to enter FFA." },
                    { "Reg_FFAEnter", "[PvPterra] You have entered FFA combat!" },
                    { "Reg_WaitingPlayers", "[PvPterra] Waiting for players for {0} ({1}/{2})" },
                    { "Reg_WaitingChange", "[PvPterra] The arena will be reconfigured as soon as the current match ends. Please wait." },
                    { "Reg_KickNoFunds", "[PvPterra] You were kicked from the room for not having the required {0}." },
                    { "Reg_MatchAbortedFunds", "[PvPterra] A player did not have enough funds. Returning to the waiting room..." },
                    { "Reg_MatchStarted", "[PvPterra] Slots filled ({0}/{0})! The {1} match has started!" },
                    { "Reg_MatchEndWinner", "[PvPterra] Battle finished! Winners: Team {0} ({1})" },
                    { "Reg_MatchEndTie", "[PvPterra] The battle ended in a Tie!" },
                    { "Reg_ResetTimer", "[PvPterra] Activating waiting room in 5 seconds..." },
                    { "Reg_TeamRestored", "[PvPterra] Your team has been forcibly restored by the arena!" },
                    { "Reg_SpectatorInCourse", "[PvPterra] There is a battle in progress, you entered as a spectator." },
                    { "Reg_SpectatorPref", "[PvPterra] Entered spectator mode (Preference saved)." },
                    { "Reg_TeamFull", "[PvPterra] Cannot enter. Team {0} is full or not participating." },
                    { "Reg_ArenaFull", "[PvPterra] Cannot enter. All combat slots for {0} are full." },
                    { "Reg_InternalError", "[PvPterra] Internal error activating your PvP. Check the console." },
                    { "Reg_StrictBuffs", "[PvPterra] The buffs of this arena are mandatory: they have been applied again." },
                    { "Reg_ChangeApplied", "[PvPterra] The pending change of arena '{0}' has been applied." },
                    { "Reg_ArenaClosed", "[PvPterra] '{0}' is no longer an arena." },
                    { "Log_EnterRegionError", "[PvPterra] CRITICAL ERROR in EnterPvPRegion: {0}\n{1}" },

                    // --- Ayuda de Comandos de Región ---
                    { "Cmd_Reg_Help_Exist", "Options for existing regions:" },
                    { "Cmd_Reg_Help_Assign", "/pvpregion assign [name] [mode] [reward?]" },
                    { "Cmd_Reg_Help_Remove", "/pvpregion remove [name]" },
                    { "Cmd_Reg_Help_Redefine", "/pvpregion redefine [name] [mode] [reward]" },
                    { "Cmd_Reg_Help_New", "Options for creating regions from scratch:" },
                    { "Cmd_Reg_Help_Set", "/pvpregion set [1/2]" },
                    { "Cmd_Reg_Help_Define", "/pvpregion define [name] [mode] [reward?]" },
                    { "Cmd_Reg_Help_Delete", "/pvpregion delete [name]" },

                    // --- Respuestas de Comandos de Región ---
                    { "Cmd_Reg_Assign_Syntax", "Usage: /pvpregion assign [name] [mode] [reward?]" },
                    { "Cmd_Reg_NotExist", "The region '{0}' does not exist. Create it first or use /pvpregion define." },
                    { "Cmd_Reg_Assigned", "[PvPterra] '{0}' assigned. Mode: {1} | Reward: {2}." },
                    { "Cmd_Reg_Updated", "[PvPterra] '{0}' was already an arena: its mode ({1}) and reward ({2}) are changed; the rest of its settings are kept." },
                    { "Cmd_Reg_InvalidMode", "Invalid mode: '{0}'. Use FFA or 2 to 5 teams, like 2vs2 or 3vs3vs4." },
                    { "Cmd_Reg_InvalidReward", "Invalid reward: '{0}'. Use none or an amount with its coin: 50c, 20s, 5g or 1p." },
                    { "Cmd_Reg_Deferred", "[PvPterra] Arena '{0}' has a match in progress: the change will apply when it ends." },
                    { "Cmd_Reg_SaveFailed", "[PvPterra] The change is done, but it could not be saved to PvPterraConfig.json (see the console): it will be lost on restart or with /reload." },
                    { "Cmd_Reg_Define_Syntax", "Usage: /pvpregion define [name] [mode] [reward?]" },
                    { "Cmd_Reg_Defined", "[PvPterra] Created and defined. Mode: {0} | Reward: {1}." },
                    { "Cmd_Reg_Remove_Syntax", "Usage: /pvpregion remove [name]" },
                    { "Cmd_Reg_Removed", "[PvPterra] PvP zone removed from '{0}'. (The physical region remains intact)." },
                    { "Cmd_Reg_NotAssigned", "The region '{0}' was not assigned as a PvP zone." },
                    { "Cmd_Reg_Redefine_Syntax", "Usage: /pvpregion redefine [name] [XvsX/FFA] [Reward]" },
                    { "Cmd_Reg_Redefine_Example", "Example: /pvpregion redefine Arena 2vs2 5g" },
                    { "Cmd_Reg_Redefine_Error", "Region '{0}' is not a PvP zone. Use /pvpregion assign first." },
                    { "Cmd_Reg_Redefined", "[PvPterra] Region '{0}' updated -> Mode: {1} | Reward: {2}." },
                    { "Cmd_Reg_Set_Syntax", "Usage: /pvpregion set [1/2]" },
                    { "Cmd_Reg_Delete_Syntax", "Usage: /pvpregion delete [name]" },
                    { "Cmd_Reg_NoRegionPermission", "To delete regions you also need the tshock.admin.region permission." },
                    { "Cmd_Reg_DeleteFailed", "[PvPterra] TShock did not delete region '{0}' (see its message): the arena was not touched." },
                    { "Cmd_Reg_Deleted", "[PvPterra] Physical region '{0}' DESTROYED from the map and removed from PvP." },
                    { "Cmd_Reg_Unknown", "Unrecognized subcommand. Type /pvpregion to see help." },

                    // --- Textos sueltos ---
                    { "Misc_Nothing", "Nothing" },
                    { "Misc_GlobalPvP", "Global PvP" },
                }
            },

            // Portugués de Brasil: las mismas claves, en el mismo orden.
            { "pt", new Dictionary<string, string>
                {
                    { "PvP_EnterZone", "[c/FF0000:Você entrou na zona PvP: {0}. O modo é {1}.]" },
                    { "Cmd_NotInPvP", "Você não está em nenhuma zona PvP no momento." },
                    { "Cmd_TeamSet", "Preferência de equipe definida para: {0}." },
                    { "Cmd_TeamCleared", "Preferência de equipe removida: ao entrar, você receberá a equipe que couber." },
                    { "Cmd_InvalidTeam", "Equipe inválida. Use: red, blue, green, yellow, pink, spectator ou none." },
                    { "PvP_NeedAccount", "[PvPterra] O PvP não está disponível sem conta. Registre-se com /register e entre com /login." },

                    // --- Mensajes del Núcleo (Core) ---
                    { "Log_LeaveCombat", "[PvPterra] {0} se desconectou em combate. Kill concedida a {1}." },
                    { "Core_FleeReward", "[PvPterra] {0} fugiu do combate. Você recebeu a kill!" },
                    { "Core_FleeNotice", "[PvPterra] Você se desconectou em combate: a kill foi para {0}." },
                    { "Core_ReloadSuccess", "[PvPterra] Configuração JSON recarregada do disco com sucesso." },
                    { "Core_ReloadFailed", "[PvPterra] Não foi possível recarregar o PvPterraConfig.json: {0}. A configuração anterior continua em uso." },
                    { "Core_TeamReassigned", "[PvPterra] Não há vagas suficientes na equipe {0}. Você foi realocado para {1}." },
                    { "Global_EnterArena", "[PvPterra] Você entrou em uma arena: deixa o PvP Global enquanto estiver dentro." },

                    // --- Rachas de bajas ---
                    { "Streak_3", "{0} fez uma triple kill!" },
                    { "Streak_5", "{0} fez uma penta kill!" },
                    { "Streak_10", "{0} está IMPARÁVEL! (10 abates)" },
                    { "Streak_15", "{0} é DIVINO! (15 abates)" },
                    { "Streak_20", "{0} é LENDÁRIO! (20 abates)" },
                    { "Streak_End", "{0} acabou com a sequência de {1}!" },

                    // --- Registros de Sistema (Consola) ---
                    { "Log_ConfigNew", "[PvPterra] Gerando um novo PvPterraConfig.json com todas as opções..." },
                    { "Log_ConfigLoadError", "[PvPterra] O PvPterraConfig.json não foi carregado: {0}. A configuração anterior continua em uso (a padrão, ao iniciar) e o arquivo não será alterado até ser lido corretamente." },
                    { "Log_ConfigSaveError", "[PvPterra] Erro ao salvar o JSON: {0}" },
                    { "Log_ConfigSaveBlocked", "[PvPterra] O PvPterraConfig.json não é salvo: ele tem um erro e seria sobrescrito. Corrija-o e use /reload; até lá, as alterações ficam só na memória." },
                    { "Log_ConfigEmpty", "O arquivo está vazio ou incompleto." },
                    { "Log_ConfigMissingOptions", "[PvPterra] Opções que não estão no PvPterraConfig.json (usam o valor padrão): {0}" },
                    { "Log_ConfigInvalidMode", "[PvPterra] A arena '{0}' tem um modo inválido ('{1}'): será jogada como FFA." },
                    { "Log_ConfigInvalidReward", "[PvPterra] A recompensa de '{0}' é inválida ('{1}'): será usado 'none'." },
                    { "Log_ConfigInvalidLang", "[PvPterra] O idioma '{0}' não existe (es, en, pt): será usado o inglês." },
                    { "Log_ConfigInvalidValue", "[PvPterra] Valor inválido em {0}: '{1}'. Será usado {2}." },
                    { "Log_BackupSaveError", "[PvPterra] Não foi possível salvar a cópia de estado de {0}: {1}" },
                    { "Log_PendingChangesError", "[PvPterra] Não foi possível ler ou salvar as alterações pendentes das arenas: {0}" },
                    { "Log_BackupUnreadable", "[PvPterra] A cópia de estado de {0} não pode ser lida ({1}); ela foi separada como {2}." },
                    { "Log_LoginRecoverError", "[PvPterra] Erro ao recuperar o inventário de {0} ao entrar: {1}" },
                    { "Log_DbError", "[PvPterra] Erro no banco de dados do ranking: {0}" },
                    { "Log_SchedulerError", "[PvPterra] Erro em uma ação adiada: {0}\n{1}" },
                    { "Log_DeathEntry", "{0} matou {1} em {2} (recompensa: {3})." },
                    { "Log_FarmedKill", "não conta, mesma dupla há menos de 5 minutos" },
                    { "Log_WriteError", "[PvPterra] Não foi possível escrever no pvpterra.log: {0}" },

                    // --- Mensajes de Combate y Bloqueos ---
                    { "Combat_TeamLocked", "[PvPterra] Sua equipe está bloqueada pelas regras da arena. (Atribuída: {0})" },
                    { "Combat_LoadoutLocked", "[PvPterra] Você não pode trocar de equipamento (Loadout) na arena." },
                    { "Combat_SlotLocked", "[PvPterra] Este slot está bloqueado na arena." },
                    { "Combat_StorageLocked", "[PvPterra] Com o kit da arena você não pode usar cofrinhos, baús nem expositores." },
                    { "Combat_PvPLocked", "[PvPterra] Você não pode mudar o PvP enquanto estiver em uma arena ou no PvP Global." },
                    { "Combat_KillReward", "[PvPterra] Você recebeu {0} por derrotar {1}!" },
                    { "Combat_KillRewardExhausted", "[PvPterra] Kills demais em pouco tempo: esta não dá dinheiro." },
                    { "Combat_DropLocked", "[PvPterra] Regras da arena: você não pode jogar itens no chão." },
                    { "Combat_PickupLocked", "[PvPterra] Regras da arena: o contrabando é proibido." },
                    { "Combat_CommandBlocked", "[PvPterra] Você não pode usar /{0} enquanto estiver no PvP." },

                    // --- Comandos de Usuario ---
                    { "Cmd_Info_Error", "Erro ao ler as informações da região atual." },
                    { "Cmd_Info_Title", "--- Informações PvP: {0} ---" },
                    { "Cmd_Info_Mode", "Modo de Jogo: {0}" },
                    { "Cmd_Info_Reward", "Recompensa por Kill / Custo de Entrada: {0}" },
                    { "Cmd_Info_Team", "Equipe Atual: {0}" },
                    { "Cmd_Info_TeamFFA", "Sem Equipe (FFA)" },
                    { "Cmd_Info_InCombat", "VOCÊ ESTÁ EM COMBATE! ({0}s restantes)" },
                    { "Cmd_Info_Attacker", "Último agressor: {0}" },
                    { "Cmd_Info_Safe", "Estado: Seguro (você pode sair da região sem penalidade)." },
                    { "Cmd_Rank_Empty", "O ranking está vazio. Vá derramar um pouco de sangue!" },
                    { "Cmd_Rank_Global", "-- TOP 10 PvP GLOBAL --" },
                    { "Cmd_Rank_Region", "-- TOP 10 PvP ({0}) --" },
                    { "Cmd_Team_Syntax", "Sintaxe incorreta. Uso: /pvpteam [cor/none/spectator] [jogador?]" },
                    { "Cmd_Team_Options", "Opções: red, blue, green, yellow, pink, none, spectator" },
                    { "Cmd_TeamPrefNextEntry", "Será aplicada na próxima vez que você entrar em uma arena ou no PvP Global." },
                    { "Cmd_TeamTargetSet", "[PvPterra] Preferência de equipe de {0}: {1}." },
                    { "Cmd_TeamTargetNotFound", "Jogador '{0}' não encontrado." },
                    { "Cmd_TeamConsoleNeedsTarget", "No console, indique o jogador: /pvpteam [opção] [jogador]." },
                    { "Cmd_TeamNoPermissionOther", "Você não tem permissão para mudar a preferência de outro jogador (pvpterra.admin.team)." },

                    // --- Comandos de Admin ---
                    { "Cmd_Active_Syntax", "Uso: /pvpactive [t/f] [modo] [recompensa] [--ignoreteam / --forceteam]" },
                    { "Cmd_Active_Off", "[PvPterra] O PvP Global foi desativado." },
                    { "Cmd_Active_On", "[PvPterra] PVP GLOBAL ATIVADO!" },
                    { "Cmd_Active_Status", "Modo: {0} | Recompensa: {1}" },
                    { "Cmd_Active_Force", "[PvPterra] Você foi colocado no combate global! Sua equipe é {0}." },
                    { "Cmd_Active_AlreadyOn", "[PvPterra] O PvP Global já está ativo. Desative-o com /pvpactive f para alterá-lo." },
                    { "Cmd_Active_AlreadyOff", "[PvPterra] O PvP Global não está ativo." },
                    { "Cmd_Active_FlagsConflict", "Use só uma das duas opções: --forceteam ou --ignoreteam." },

                    // --- Gestión de Inventario y Economía ---
                    { "Inv_StoneEquipped", "[PvPterra] Uma Pedra de Carga (Encumbering Stone) foi colocada para bloquear o contrabando." },
                    { "Inv_RecoverSuccess", "[PvPterra] Seu inventário original foi recuperado da cópia de segurança!" },
                    { "Inv_RecoverFailed", "[PvPterra] Não foi possível ler sua cópia de segurança. Avise um administrador." },
                    { "Inv_RestoreSuccess", "[PvPterra] Seu inventário original foi devolvido." },
                    { "Inv_RewardPending", "[PvPterra] Seus ganhos ({0}) foram adicionados ao seu inventário!" },
                    { "Inv_EscrowRefunded", "[PvPterra] A partida não chegou ao fim: sua entrada foi devolvida ({0})." },
                    { "Inv_RestockSuccess", "[PvPterra] Seus suprimentos foram reabastecidos!" },

                    // --- Mensajes de Región y Estado de Partida ---
                    { "Reg_RespawnRestore", "[PvPterra] Você reapareceu. Seu inventário original foi restaurado." },
                    { "Reg_SpectatorEliminated", "[PvPterra] Você foi eliminado. Modo espectador ativado (use a Scrying Orb)." },
                    { "Reg_FleeKill", "[PvPterra] Você foi morto por tentar fugir do combate!" },
                    { "Reg_GraceStart", "[PvPterra] Você saiu de '{0}'. O PvP continua por {1} s: volte antes e você segue na partida. Se entrar em combate fora e não voltar, conta como fuga." },
                    { "Reg_GraceBack", "[PvPterra] Você voltou a tempo: continua na partida." },
                    { "Reg_LeaveRestore", "[PvPterra] Você saiu da zona PvP ({0}). Seu inventário foi restaurado." },
                    { "Reg_LeaveNoRestore", "[PvPterra] Você saiu da zona PvP ({0})." },
                    { "Reg_FFANeedFunds", "[PvPterra] Você precisa de {0} para entrar no FFA." },
                    { "Reg_FFAEnter", "[PvPterra] Você entrou no combate FFA!" },
                    { "Reg_WaitingPlayers", "[PvPterra] Aguardando jogadores para {0} ({1}/{2})" },
                    { "Reg_WaitingChange", "[PvPterra] A arena será reconfigurada assim que a partida em andamento terminar. Aguarde." },
                    { "Reg_KickNoFunds", "[PvPterra] Você foi expulso da sala por não ter os {0} necessários." },
                    { "Reg_MatchAbortedFunds", "[PvPterra] Um jogador não tinha fundos suficientes. Voltando para a sala de espera..." },
                    { "Reg_MatchStarted", "[PvPterra] Vagas preenchidas ({0}/{0})! A partida {1} começou!" },
                    { "Reg_MatchEndWinner", "[PvPterra] Batalha encerrada! Vencedores: Equipe {0} ({1})" },
                    { "Reg_MatchEndTie", "[PvPterra] A batalha terminou empatada!" },
                    { "Reg_ResetTimer", "[PvPterra] Reativando a sala de espera em 5 segundos..." },
                    { "Reg_TeamRestored", "[PvPterra] Sua equipe foi restaurada à força pela arena!" },
                    { "Reg_SpectatorInCourse", "[PvPterra] Há uma batalha em andamento; você entrou como espectador." },
                    { "Reg_SpectatorPref", "[PvPterra] Você entrou no modo espectador (preferência salva)." },
                    { "Reg_TeamFull", "[PvPterra] Você não pode entrar. A equipe {0} está cheia ou não participa." },
                    { "Reg_ArenaFull", "[PvPterra] Você não pode entrar. Todas as vagas de combate para {0} estão preenchidas." },
                    { "Reg_InternalError", "[PvPterra] Erro interno ao ativar seu PvP. Verifique o console." },
                    { "Reg_StrictBuffs", "[PvPterra] Os buffs desta arena são obrigatórios: eles foram aplicados de novo." },
                    { "Reg_ChangeApplied", "[PvPterra] A alteração pendente da arena '{0}' foi aplicada." },
                    { "Reg_ArenaClosed", "[PvPterra] '{0}' deixou de ser uma arena." },
                    { "Log_EnterRegionError", "[PvPterra] ERRO CRÍTICO em EnterPvPRegion: {0}\n{1}" },

                    // --- Ayuda de Comandos de Región ---
                    { "Cmd_Reg_Help_Exist", "Opções para regiões existentes:" },
                    { "Cmd_Reg_Help_Assign", "/pvpregion assign [nome] [modo] [recompensa?]" },
                    { "Cmd_Reg_Help_Remove", "/pvpregion remove [nome]" },
                    { "Cmd_Reg_Help_Redefine", "/pvpregion redefine [nome] [modo] [recompensa]" },
                    { "Cmd_Reg_Help_New", "Opções para criar regiões do zero:" },
                    { "Cmd_Reg_Help_Set", "/pvpregion set [1/2]" },
                    { "Cmd_Reg_Help_Define", "/pvpregion define [nome] [modo] [recompensa?]" },
                    { "Cmd_Reg_Help_Delete", "/pvpregion delete [nome]" },

                    // --- Respuestas de Comandos de Región ---
                    { "Cmd_Reg_Assign_Syntax", "Uso: /pvpregion assign [nome] [modo] [recompensa?]" },
                    { "Cmd_Reg_NotExist", "A região '{0}' não existe. Crie-a primeiro ou use /pvpregion define." },
                    { "Cmd_Reg_Assigned", "[PvPterra] '{0}' atribuída. Modo: {1} | Recompensa: {2}." },
                    { "Cmd_Reg_Updated", "[PvPterra] '{0}' já era uma arena: seu modo ({1}) e sua recompensa ({2}) foram alterados; o resto da configuração foi mantido." },
                    { "Cmd_Reg_InvalidMode", "Modo inválido: '{0}'. Use FFA ou de 2 a 5 equipes, como 2vs2 ou 3vs3vs4." },
                    { "Cmd_Reg_InvalidReward", "Recompensa inválida: '{0}'. Use none ou uma quantia com sua moeda: 50c, 20s, 5g ou 1p." },
                    { "Cmd_Reg_Deferred", "[PvPterra] A arena '{0}' tem uma partida em andamento: a alteração será aplicada quando ela terminar." },
                    { "Cmd_Reg_SaveFailed", "[PvPterra] A alteração foi feita, mas não foi possível salvá-la no PvPterraConfig.json (veja o console): ela será perdida ao reiniciar ou com /reload." },
                    { "Cmd_Reg_Define_Syntax", "Uso: /pvpregion define [nome] [modo] [recompensa?]" },
                    { "Cmd_Reg_Defined", "[PvPterra] Criada e definida. Modo: {0} | Recompensa: {1}." },
                    { "Cmd_Reg_Remove_Syntax", "Uso: /pvpregion remove [nome]" },
                    { "Cmd_Reg_Removed", "[PvPterra] Zona PvP removida de '{0}'. (A região física permanece intacta)." },
                    { "Cmd_Reg_NotAssigned", "A região '{0}' não estava atribuída como zona PvP." },
                    { "Cmd_Reg_Redefine_Syntax", "Uso: /pvpregion redefine [nome] [XvsX/FFA] [Recompensa]" },
                    { "Cmd_Reg_Redefine_Example", "Exemplo: /pvpregion redefine Arena 2vs2 5g" },
                    { "Cmd_Reg_Redefine_Error", "A região '{0}' não é uma zona PvP. Use /pvpregion assign primeiro." },
                    { "Cmd_Reg_Redefined", "[PvPterra] Região '{0}' atualizada -> Modo: {1} | Recompensa: {2}." },
                    { "Cmd_Reg_Set_Syntax", "Uso: /pvpregion set [1/2]" },
                    { "Cmd_Reg_Delete_Syntax", "Uso: /pvpregion delete [nome]" },
                    { "Cmd_Reg_NoRegionPermission", "Para apagar regiões você também precisa da permissão tshock.admin.region." },
                    { "Cmd_Reg_DeleteFailed", "[PvPterra] O TShock não apagou a região '{0}' (veja a mensagem dele): a arena não foi alterada." },
                    { "Cmd_Reg_Deleted", "[PvPterra] Região física '{0}' DESTRUÍDA do mapa e removida do PvP." },
                    { "Cmd_Reg_Unknown", "Subcomando não reconhecido. Digite /pvpregion para ver a ajuda." },

                    // --- Textos sueltos ---
                    { "Misc_Nothing", "Nada" },
                    { "Misc_GlobalPvP", "PvP Global" },
                }
            }
        };

        /// <summary>
        /// Si hay textos para un idioma.
        /// </summary>
        /// <param name="lang">Código de idioma, sin distinguir mayúsculas.</param>
        /// <returns><c>true</c> para "es", "en" y "pt".</returns>
        public static bool HasLanguage(string lang)
        {
            return lang != null && _texts.ContainsKey(lang);
        }

        /// <summary>
        /// Devuelve el texto de una clave en el idioma activo, con los argumentos puestos en sus
        /// marcadores ({0}, {1}...) mediante string.Format.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Si el idioma activo no tiene la clave, usa la española. Si tampoco está en español, lo
        /// avisa en la consola y devuelve la clave entre corchetes ("[Clave]").
        /// </para>
        /// <para>
        /// Sin argumentos, el texto sale tal cual, con los marcadores sin rellenar. Con argumentos,
        /// tienen que llegar para todos los marcadores del texto: si faltan, string.Format lanza
        /// FormatException.
        /// </para>
        /// </remarks>
        /// <param name="key">Clave del texto, tal cual (distingue mayúsculas).</param>
        /// <param name="args">Valores para los marcadores, en orden.</param>
        /// <returns>El texto traducido, o la clave entre corchetes si no existe.</returns>
        public static string GetString(string key, params object[] args)
        {
            // 1. En el idioma activo; si no, en español.
            if ((_texts.TryGetValue(CurrentLang ?? "en", out var texts) && texts.TryGetValue(key, out string text))
                || _texts["es"].TryGetValue(key, out text))
            {
                return args.Length > 0 ? string.Format(text, args) : text;
            }

            // 2. Tampoco está en español: aviso en la consola, que no pasa por el i18n (es el
            // propio GetString el que falla), y la clave entre corchetes, para que se vea dónde
            // falta.
            TShock.Log.ConsoleError($"[PvPterraUtils] Missing translation key: {key}");
            return $"[{key}]";
        }
    }
}