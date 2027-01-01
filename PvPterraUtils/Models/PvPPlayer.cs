using System;
using TShockAPI;

namespace PvPterraUtils.Models
{
    /// <summary>
    /// Estado PvP de un jugador: dónde está, en qué equipo, si está en combate y qué hay que
    /// devolverle al salir de la arena (su inventario original y el dinero pendiente).
    /// </summary>
    /// <remarks>
    /// Hay uno por cada hueco de jugador, en <c>PvPterraCore.PvPPlayers</c>, con el mismo índice
    /// que <c>TShock.Players</c>. Vive en memoria; lo que tiene que sobrevivir a una desconexión o
    /// a un cierre del servidor (inventario original, vida y maná máximos, dinero pendiente y
    /// entrada pagada) también se guarda en disco: ver <c>PvPTerraInventory.PersistState</c>.
    /// </remarks>
    public class PvPPlayer
    {
        // Vínculo con el jugador de TShock
        /// <summary>
        /// Hueco del jugador: el mismo índice en <c>TShock.Players</c> y en
        /// <c>PvPterraCore.PvPPlayers</c>.
        /// </summary>
        public int Index { get; set; }
        /// <summary>
        /// El jugador de TShock que ocupa ahora el hueco.
        /// </summary>
        /// <remarks>
        /// Nota: es null desde que TShock procesa la salida del jugador, aunque este objeto siga en
        /// <c>PvPterraCore.PvPPlayers</c> hasta que otro ocupe el hueco. Por eso
        /// <c>OnPlayerLeave</c> le saca del PvP antes de que eso pase.
        /// </remarks>
        public TSPlayer TSPlayer => TShock.Players[Index];

        // Estado en las arenas.
        /// <summary>
        /// Está en el PvP para el plugin: dentro de una arena (también en la sala de espera o de
        /// espectador) o en el PvP Global. No implica que tenga el PvP activado: en la sala de
        /// espera y de espectador está apagado.
        /// </summary>
        public bool IsInPvP { get; set; }
        /// <summary>
        /// Juega en el PvP Global (siempre junto con <see cref="IsInPvP"/>). Quien está en una
        /// arena no está en el PvP Global: al entrar en ella lo deja, y al salir vuelve.
        /// </summary>
        public bool IsInGlobalPvP { get; set; }
        /// <summary>
        /// Región de TShock en la que está, sea una arena o no (si se solapan, la de mayor
        /// prioridad); vacía si no está en ninguna.
        /// </summary>
        public string CurrentRegion { get; set; }
        /// <summary>
        /// Equipo asignado: "Red", "Blue", "Green", "Yellow" o "Pink", o "None" sin equipo (en
        /// FFA, de espectador y fuera del PvP). Lo decide <c>PvPterraCore.AssignPlayerTeam</c>, y
        /// el plugin obliga al cliente a mantenerlo.
        /// </summary>
        public string Team { get; set; }
        /// <summary>
        /// Cuándo entró en la arena. Si hay más jugadores que plazas, la partida por equipos se
        /// llena por orden de llegada.
        /// </summary>
        public DateTime EntryTime { get; set; } = DateTime.UtcNow;
        /// <summary>
        /// En la sala de espera de una arena, sin PvP, hasta que haya jugadores suficientes. Solo
        /// tiene sentido junto con <see cref="IsInPvP"/>.
        /// </summary>
        /// <remarks>
        /// Nota: el valor inicial es <c>true</c>, porque el constructor llama a
        /// <see cref="ResetPvPState"/>. <c>EnterPvPRegion</c> lo pone también al entrar en una
        /// arena para pelear: solo se cobra y se da el kit a quien espera.
        /// </remarks>
        public bool IsWaitingForMatch { get; set; } = false;
        /// <summary>
        /// Mira la partida sin pelear: llegó con la partida empezada, lo eligió con /pvpteam o
        /// murió en una partida por equipos sin AllowBackOnDeath. No recibe daño de otros
        /// jugadores y no ocupa plaza.
        /// </summary>
        public bool IsSpectator { get; set; } = false;
        /// <summary>
        /// Ha empezado a pelear desde que entró: se le cobró la entrada y se le dieron el kit y
        /// los buffs de la arena (o entró en el PvP Global). Al salir, si lo hizo, se le quitan los
        /// buffs (con CleanBuffsOnEnter).
        /// </summary>
        public bool HasStartedMatch { get; set; }

        // Combate: para castigar a quien huye o se desconecta en mitad de una pelea.
        /// <summary>
        /// Última vez (en UTC) que dio o recibió daño de otro jugador de su misma partida. Base de
        /// <see cref="InCombat"/>.
        /// </summary>
        public DateTime LastCombatTime { get; set; }
        /// <summary>
        /// Nombre de personaje del último jugador que le hizo daño. Si este jugador se desconecta
        /// en combate, la baja es para él; y una muerte solo se le atribuye a otro jugador si es
        /// este.
        /// </summary>
        public string LastAttackerName { get; set; }

        // Reabastecimiento del kit (PvPItemsRestore y PvPotionsRestore).
        /// <summary>
        /// Último reabastecimiento de los objetos del kit (en UTC). El reloj se reinicia al entrar
        /// en la arena y al empezar la partida.
        /// </summary>
        public DateTime LastItemRestoreTime { get; set; } = DateTime.UtcNow;
        /// <summary>
        /// Igual que <see cref="LastItemRestoreTime"/>, para las pociones del kit.
        /// </summary>
        public DateTime LastPotionRestoreTime { get; set; } = DateTime.UtcNow;

        // Buffs de la arena: se reponen mientras pelea.
        /// <summary>
        /// Última vez (en UTC) que se le renovaron los buffs de la arena.
        /// </summary>
        public DateTime LastBuffRefresh { get; set; } = DateTime.MinValue;
        /// <summary>
        /// La próxima vez que se le pongan los buffs de la arena, sin avisarle: acaba de empezar
        /// o acaba de revivir, así que no se los ha quitado él.
        /// </summary>
        public bool SilentBuffApply { get; set; } = true;

        // Vida y maná máximos originales: la arena puede imponer otros, redondeados a múltiplos
        // de 20.
        /// <summary>
        /// Vida máxima que tenía antes de que la arena le cambiara el inventario, la vida o el
        /// maná; se le devuelve al restaurarlos.
        /// </summary>
        /// <remarks>
        /// También hace de marca: mayor que 0 significa que hay algo suyo guardado, pendiente de
        /// devolver. <c>RestoreOriginalInventory</c> no hace nada si vale 0, y la pone a 0 al
        /// terminar. Si lo guardado incluye el inventario, lo dice
        /// <see cref="HasSavedInventory"/>.
        /// </remarks>
        public int OriginalStatLifeMax { get; set; }
        /// <summary>
        /// Igual que <see cref="OriginalStatLifeMax"/>, para el maná máximo (sin hacer de marca).
        /// </summary>
        public int OriginalStatManaMax { get; set; }

        /// <summary>
        /// Monedas pendientes, en cobre: las recompensas por bajas conseguidas con el kit puesto
        /// y, en las partidas por equipos con kit, la apuesta que recuperan los ganadores.
        /// </summary>
        /// <remarks>
        /// Con el kit puesto no se pueden dar al momento: el kit sustituye el inventario entero,
        /// monedas incluidas, y se perderían al devolverle el suyo. Se pagan en
        /// <c>RestoreOriginalInventory</c>. Se guardan también en la copia del disco, así que
        /// sobreviven a una desconexión o a un cierre.
        /// </remarks>
        public int PendingCoinReward { get; set; } = 0;

        /// <summary>
        /// Entrada pagada en la partida por equipos en curso, en cobre; 0 si no hay. Es lo que
        /// recupera si gana, y lo que se le devuelve si el servidor se cierra antes de que la
        /// partida termine.
        /// </summary>
        /// <remarks>
        /// En FFA la entrada se gasta al entrar (no hay final de partida) y no se apunta aquí.
        /// Pasa a 0 cuando la entrada se resuelve: al ganar (se devuelve), al morir sin reingreso,
        /// al salir de la arena o al desconectarse (se pierde).
        /// </remarks>
        public int EscrowPaid { get; set; }

        /// <summary>
        /// En combate: dio o recibió daño de otro jugador hace menos de CombatTagDurationSeconds
        /// (15 s por defecto). Quien sale de la arena en combate, con enemigos vivos, muere al
        /// salir; quien se desconecta, cuenta como muerto.
        /// </summary>
        public bool InCombat
        {
            get
            {
                int seconds = Data.PvPTerraJson.Config?.CombatTagDurationSeconds ?? 15;
                return (DateTime.UtcNow - LastCombatTime).TotalSeconds < seconds;
            }
        }

        /// <summary>
        /// Segundos que le quedan en combate; 0 si no lo está.
        /// </summary>
        public int CombatSecondsLeft
        {
            get
            {
                int seconds = Data.PvPTerraJson.Config?.CombatTagDurationSeconds ?? 15;
                double left = seconds - (DateTime.UtcNow - LastCombatTime).TotalSeconds;
                return left > 0 ? (int)Math.Ceiling(left) : 0;
            }
        }

        // Inventario original.
        /// <summary>
        /// Su inventario está guardado en <see cref="OriginalInventory"/>: lleva puesto el kit o el
        /// de espectador. Si es <c>false</c> con <see cref="OriginalStatLifeMax"/> mayor que 0, la
        /// arena solo le ha cambiado la vida o el maná, y el inventario que lleva es el suyo.
        /// </summary>
        public bool HasSavedInventory { get; set; }
        /// <summary>
        /// Copia del inventario original mientras lleva el de la arena (el kit o el de espectador).
        /// También se guarda en disco, en Backups/&lt;ID de cuenta&gt;.json, por si el servidor se
        /// cae.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Tiene el tamaño de los inventarios de TShock (<c>NetItem.MaxInventory</c>, 350 en
        /// TShock 6.1), pero un reparto propio: salvo 0-58, los índices no son los de TShock.
        /// </para>
        /// <para>0-58: mochila (0-49), monedas (50-53), munición (54-57) y cursor (58).</para>
        /// <para>99: papelera.</para>
        /// <para>100-109: armadura y accesorios (<c>armor[0..9]</c>).</para>
        /// <para>120-124: equipo misceláneo (<c>miscEquips[0..4]</c>).</para>
        /// <para>
        /// Los buffs no se guardan (el servidor no sabe cuánto le queda a cada uno); las copias
        /// antiguas los tenían en 200-243, y ahora se ignoran. La vanidad y los tintes no se
        /// guardan porque no se tocan.
        /// </para>
        /// </remarks>
        public NetItem[] OriginalInventory { get; set; }

        /// <summary>
        /// Equipo que el jugador quiere, elegido con /pvpteam: un color, "None" o "Spectator",
        /// con la primera letra en mayúscula (el valor inicial, "none", es la excepción). Se
        /// compara sin distinguir mayúsculas y se aplica la próxima vez que entra en una arena.
        /// </summary>
        /// <remarks>
        /// Dura mientras siga conectado: <see cref="ResetPvPState"/> no la borra.
        /// </remarks>
        public string PreferredTeam { get; set; } = "none";

        /// <summary>
        /// Hay que devolverle el inventario original en cuanto reviva: murió en FFA sin
        /// AllowBackOnDeath, murió (o el plugin le mató) al salir de la arena, o la partida
        /// terminó mientras estaba muerto.
        /// </summary>
        public bool NeedsInventoryRestore { get; set; } = false;

        /// <summary>
        /// Acaba de iniciar sesión y aún no se ha mirado si tiene algo suyo en la copia del disco.
        /// Mientras tanto no entra en ninguna arena ni en el PvP Global: se guardaría lo que lleva
        /// puesto, que puede ser el kit con el que se desconectó, encima de esa copia.
        /// </summary>
        public bool AwaitingLoginRecovery { get; set; }
        /// <summary>
        /// Al iniciar sesión tenía una copia en el disco: puede llevar puesto el kit de la sesión
        /// anterior hasta que se le devuelva lo suyo.
        /// </summary>
        public bool HasBackupToRecover { get; set; }

        /// <summary>
        /// Lo que hace falta para que los objetos del kit no salgan por los bancos ni los cofres.
        /// </summary>
        public Handlers.StorageState Storage { get; } = new Handlers.StorageState();

        /// <summary>
        /// Lo último que le ha mandado el plugin en cada hueco de red, para reconocer las
        /// respuestas atrasadas de su cliente.
        /// </summary>
        public System.Collections.Generic.Dictionary<int, Handlers.SentSlot> SentSlots { get; }
            = new System.Collections.Generic.Dictionary<int, Handlers.SentSlot>();

        // Reingreso tras morir (AllowBackOnDeath).
        /// <summary>
        /// Al revivir vuelve al centro de la arena si la partida sigue; si ya terminó, deja de
        /// contar en ella y se le devuelve el inventario.
        /// </summary>
        public bool PendingRespawnTeleport { get; set; } = false;
        /// <summary>
        /// Hasta cuándo (en UTC) no se vigilan sus cambios de región: 3 s después del
        /// teletransporte de reingreso, para que el viaje no cuente como salida de la arena.
        /// </summary>
        public DateTime IgnoreRegionChangesUntil { get; set; } = DateTime.MinValue;

        /// <summary>
        /// Hasta cuándo (en UTC) puede volver a la arena de la que acaba de salir peleando, sin
        /// dejar la partida (PvPExitGracePeriod). Mientras tanto <see cref="CurrentRegion"/> sigue
        /// siendo la arena. <c>MinValue</c> si no está en ese margen.
        /// </summary>
        public DateTime ExitGraceUntil { get; set; } = DateTime.MinValue;
        /// <summary>
        /// Está fuera de la arena, en el margen para volver.
        /// </summary>
        public bool InExitGrace => ExitGraceUntil > DateTime.MinValue;

        /// <summary>
        /// Bajas seguidas sin morir. Se anuncia al llegar a 3, 5, 10, 15 y 20, y también cuando
        /// alguien corta una racha de 3 o más.
        /// </summary>
        public int KillStreak { get; set; } = 0;

        // Recogida de objetos rechazada (AllowPickUp en false): el cliente ya ha metido el objeto
        // en su inventario y va a mandar los huecos cambiados; durante un momento se rechazan.
        /// <summary>
        /// Tipo del último objeto que se le impidió recoger.
        /// </summary>
        public int RejectedPickupType { get; set; }
        /// <summary>
        /// Hasta cuándo (en UTC) se deshacen los huecos que le llegan con ese objeto.
        /// </summary>
        public DateTime RejectedPickupUntil { get; set; } = DateTime.MinValue;
        /// <summary>
        /// Último aviso de recogida rechazada, para no repetirlo en cada intento.
        /// </summary>
        public DateTime LastPickupNotice { get; set; } = DateTime.MinValue;

        // Búsqueda de región: solo se repite si se ha movido de bloque o han pasado 3 s.
        /// <summary>Bloque (X) de la última búsqueda de región.</summary>
        public int LastLookupTileX { get; set; } = -1;
        /// <summary>Bloque (Y) de la última búsqueda de región.</summary>
        public int LastLookupTileY { get; set; } = -1;
        /// <summary>Región encontrada en la última búsqueda.</summary>
        public string LastLookupRegion { get; set; } = string.Empty;
        /// <summary>Cuándo (en UTC) se hizo la última búsqueda.</summary>
        public DateTime LastLookupTime { get; set; } = DateTime.MinValue;

        /// <summary>
        /// Estado inicial de un hueco: fuera del PvP, sin equipo y sin preferencia.
        /// </summary>
        /// <param name="index">Hueco del jugador en <c>TShock.Players</c>.</param>
        public PvPPlayer(int index)
        {
            Index = index;
            ResetPvPState();

            // Del tamaño de los inventarios de TShock: 350 en TShock 6.1 (antes de los loadouts,
            // 260). El reparto de los índices es propio: ver OriginalInventory.
            OriginalInventory = new NetItem[NetItem.MaxInventory];
        }


        /// <summary>
        /// Devuelve al jugador al estado de fuera del PvP. Se llama al salir de una arena o del
        /// PvP Global, al expulsarle por no poder pagar la entrada y al desconectarse.
        /// </summary>
        /// <remarks>
        /// No toca lo que tiene que sobrevivir a la salida: el inventario original y su marca
        /// (<see cref="OriginalStatLifeMax"/>), el dinero pendiente,
        /// <see cref="NeedsInventoryRestore"/> y la preferencia de /pvpteam. La entrada pagada
        /// (<see cref="EscrowPaid"/>) sí se borra: salir es perderla.
        /// Nota: deja <see cref="IsSpectator"/> y <see cref="HasStartedMatch"/> en <c>false</c>;
        /// si hace falta saber qué era, hay que leerlo antes de llamar a este método.
        /// </remarks>
        public void ResetPvPState()
        {
            IsInPvP = false;
            IsInGlobalPvP = false;
            CurrentRegion = string.Empty;
            Team = "None";
            EscrowPaid = 0;
            HasStartedMatch = false;
            LastAttackerName = string.Empty;
            LastCombatTime = DateTime.MinValue;
            KillStreak = 0;
            SilentBuffApply = true;

            // Si vuelve a entrar en una arena, empieza en la sala de espera.
            IsWaitingForMatch = true;
            IsSpectator = false;
            PendingRespawnTeleport = false;
            ExitGraceUntil = DateTime.MinValue;

            // La próxima pasada vuelve a buscar su región.
            LastLookupTime = DateTime.MinValue;
        }
    }
}