using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TShockAPI;
using TShockAPI.DB;
using PvPterraUtils.Handlers;
using PvPterraUtils.Utils;

namespace PvPterraUtils.Data
{
    /// <summary>
    /// Configuración global del plugin: lo que se lee de PvPterraConfig.json. Cada campo público
    /// es una clave del archivo, con el mismo nombre.
    /// </summary>
    /// <remarks>
    /// <para>
    /// El valor inicial de cada campo es el que queda cuando el archivo no trae esa clave. Al
    /// leerlas no se distingue entre mayúsculas y minúsculas, y una clave que no corresponde a
    /// ningún campo es un error (así una clave mal escrita no se pierde sin avisar).
    /// </para>
    /// <para>
    /// Las opciones globales sirven para el PvP Global y como valor por defecto de las arenas:
    /// en una arena manda su propio valor si lo trae (ver <see cref="RegionSettings"/>), y si
    /// no, el de aquí.
    /// </para>
    /// </remarks>
    public class PvPConfig
    {
        /// <summary>
        /// Idioma de los textos del plugin, para los jugadores y para la consola: "es", "en" o
        /// "pt". Un valor que no existe se avisa al cargar y se cambia por "en".
        /// </summary>
        public string PvPdefaultLang = "en";
        /// <summary>
        /// Recompensa (y precio de entrada) por defecto: la de las arenas que no traen
        /// PvPreward y la del PvP Global si /pvpactive no la indica.
        /// </summary>
        public string DefaultReward = "none";
        /// <summary>
        /// Reingreso tras morir: quien muere vuelve a la arena al revivir, mientras la partida
        /// siga. Vale para las arenas que no traen el suyo.
        /// </summary>
        public bool AllowBackOnDeath = false;
        /// <summary>
        /// Buffs por defecto, por su ID: los de las arenas que no traen PvPbuffs (o la traen
        /// vacía) y los del PvP Global. Por defecto, BuffID.Shine (11) y BuffID.NightOwl (12).
        /// </summary>
        /// <remarks>
        /// ObjectCreationHandling.Replace hace que la lista del archivo sustituya a la de este
        /// inicializador. Sin él, Newtonsoft.Json añade los elementos del archivo a los que la
        /// lista ya tiene (11, 12, 11, 12...).
        /// </remarks>
        [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<int> DefaultPvPBuffs = new List<int> { 11, 12 };
        /// <summary>
        /// Quitar los buffs al entrar en combate: al empezar la partida (con kit o sin él) y al
        /// entrar en el PvP Global. Quien ha peleado los pierde también al salir, para que no se
        /// lleve fuera los de la arena ni los de las pociones del kit.
        /// </summary>
        /// <remarks>
        /// Solo existe como opción global. Los buffs no se guardan ni se devuelven: el servidor no
        /// sabe cuánto le queda a cada uno.
        /// </remarks>
        public bool CleanBuffsOnEnter = true;
        /// <summary>
        /// Segundos que un jugador sigue en combate después de dar o recibir daño de otro.
        /// Mientras dura, salir de la arena o desconectarse tiene castigo.
        /// </summary>
        public int CombatTagDurationSeconds = 15;
        /// <summary>
        /// Segundos de gracia al salir de una arena peleando, sin estar en combate: el PvP, los
        /// buffs y el kit siguen, y si vuelve a tiempo sigue en la partida. Con 0, sale al momento.
        /// </summary>
        /// <remarks>
        /// Evita que se entre y salga por el borde para esquivar un golpe o apagar el PvP. Solo
        /// existe como opción global.
        /// </remarks>
        public int PvPExitGracePeriod = 5;
        /// <summary>
        /// Imponer <see cref="PvPHealth"/> como vida máxima, en las arenas que no traen el suyo y
        /// en el PvP Global. Vale con kit y sin él.
        /// </summary>
        public bool PvPHealthActive = false;
        /// <summary>
        /// Vida máxima: entre 1 y 500, redondeada hacia arriba a un múltiplo de 20.
        /// </summary>
        public int PvPHealth = 400;
        /// <summary>
        /// Imponer <see cref="PvPMana"/> como maná máximo.
        /// </summary>
        public bool PvPManaActive = false;
        /// <summary>
        /// Maná máximo: entre 1 y 200, redondeado igual que la vida.
        /// </summary>
        public int PvPMana = 200;

        // Kit: el inventario de arena que sustituye al del jugador mientras dura la partida.
        /// <summary>
        /// Usar el kit, en las arenas que no traen el suyo y en el PvP Global.
        /// </summary>
        public bool PvPinventoryActive = false;
        /// <summary>
        /// Objetos del kit, para las arenas sin lista propia. Cada entrada es "ID" o "ID:cantidad"
        /// ("40:500" son 500 flechas de madera); sin cantidad, o con una que el objeto no admite,
        /// se da el máximo de ese objeto. Se colocan desde el primer hueco de la mochila.
        /// </summary>
        [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<string> PvPinventoryItems = new List<string>();
        /// <summary>
        /// Cada cuánto se reponen los objetos del kit durante la partida: "30s", "2m", "1h" o un
        /// número de segundos. Con "none" no se reponen.
        /// </summary>
        public string PvPItemsRestore = "none";
        /// <summary>
        /// Pociones del kit, con el formato de <see cref="PvPinventoryItems"/>. Se colocan desde
        /// el último hueco de la mochila hacia atrás.
        /// </summary>
        [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<string> PvPinventoryPotions = new List<string>();
        /// <summary>
        /// Cada cuánto se reponen las pociones del kit, con el formato de
        /// <see cref="PvPItemsRestore"/>.
        /// </summary>
        public string PvPotionsRestore = "none";

        // Contrabando: recoger y tirar objetos.
        /// <summary>
        /// Dejar recoger objetos del suelo. En <c>false</c>, el servidor rechaza lo que se recoge
        /// y, con kit, se da además la Encumbering Stone.
        /// </summary>
        public bool AllowPickUp = false;
        /// <summary>
        /// Dejar tirar objetos al suelo.
        /// </summary>
        public bool AllowDrop = false;

        /// <summary>
        /// Comandos que no se pueden usar mientras se está en el PvP (en una arena, de cualquier
        /// forma, o en el PvP Global), sin la barra y en minúsculas. Por defecto, "pay", para que
        /// nadie pase dinero a otro en mitad de una partida.
        /// </summary>
        [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<string> BlockedCommandsInPvP = new List<string> { "pay" };

        /// <summary>
        /// Las arenas: la clave es el nombre de la región de TShock, tal cual (distingue
        /// mayúsculas y minúsculas), y el valor, su configuración.
        /// </summary>
        public Dictionary<string, RegionSettings> RegionConfigs = new Dictionary<string, RegionSettings>();
    }

    /// <summary>
    /// Configuración de una arena: una entrada de <see cref="PvPConfig.RegionConfigs"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Manda la arena: cada opción que la arena trae se usa tal cual, y la que no trae (la clave
    /// no está en el archivo) toma el valor global. Las listas vacías y los tiempos "none"
    /// cuentan como "no trae": para quitar en una arena la reposición global, se pone "0s".
    /// </para>
    /// <para>
    /// /pvpregion crea las arenas con el modo y la recompensa: lo demás queda heredado y no se
    /// escribe en el archivo (NullValueHandling.Ignore).
    /// </para>
    /// </remarks>
    public class RegionSettings
    {
        /// <summary>
        /// Modo de juego: "FFA" (cada uno por su cuenta) o los cupos de cada equipo separados por
        /// "vs", como "2vs2" o "3vs3vs4", con cinco equipos como máximo.
        /// </summary>
        public string Mode = "FFA";
        /// <summary>
        /// Precio de la arena: un número y la moneda ("50c", "20s", "5g" o "1p"), o "none". Es a
        /// la vez la entrada que paga cada luchador al empezar la partida y la recompensa por cada
        /// baja. Sin valor, el DefaultReward global.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string PvPreward;
        /// <summary>
        /// Reingreso tras morir. Sin reingreso, en FFA sale de la arena y por equipos pasa a
        /// espectador.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? AllowBackOnDeath;
        /// <summary>
        /// Buffs de la arena, por su ID: se le ponen al luchador al empezar la partida y se le
        /// reponen mientras pelea.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore, ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<int> PvPbuffs;
        /// <summary>
        /// Imponer <see cref="PvPHealth"/> como vida máxima durante la partida.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? PvPHealthActive;
        /// <summary>
        /// Vida máxima en la arena: entre 1 y 500, redondeada hacia arriba a un múltiplo de 20.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? PvPHealth;
        /// <summary>
        /// Imponer <see cref="PvPMana"/> como maná máximo durante la partida.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? PvPManaActive;
        /// <summary>
        /// Maná máximo en la arena: entre 1 y 200, redondeado igual que la vida.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? PvPMana;

        // Kit de esta arena.
        /// <summary>
        /// Usar el kit: al empezar la partida se guarda el inventario del jugador y se le da el
        /// kit; se le devuelve el suyo cuando sale o la partida termina.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? PvPinventoryActive;
        /// <summary>
        /// Objetos del kit de esta arena, con el formato de la lista global.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore, ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<string> PvPinventoryItems;
        /// <summary>
        /// Cada cuánto se reponen los objetos del kit en esta arena.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string PvPItemsRestore;
        /// <summary>
        /// Pociones del kit de esta arena.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore, ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<string> PvPinventoryPotions;
        /// <summary>
        /// Cada cuánto se reponen las pociones del kit en esta arena.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string PvPotionsRestore;

        // Contrabando en esta arena.
        /// <summary>
        /// Dejar recoger objetos del suelo.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? AllowPickUp;
        /// <summary>
        /// Dejar tirar objetos al suelo.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? AllowDrop;
    }

    /// <summary>
    /// Las reglas que valen de verdad en una arena o en el PvP Global: la configuración de la
    /// arena con lo que no trae ya relleno con el valor global. No se guarda en el archivo: se
    /// calcula cada vez a partir de <see cref="PvPTerraJson.Config"/>.
    /// </summary>
    public class ArenaRules
    {
        /// <summary>Nombre de la arena; vacío en el PvP Global.</summary>
        public string Name;
        /// <summary>Si son las reglas del PvP Global.</summary>
        public bool IsGlobal;
        /// <summary>Modo, escrito de forma canónica ("FFA", "2vs2"...).</summary>
        public string Mode;
        /// <summary>Cupo de cada equipo; vacío en FFA.</summary>
        public List<int> TeamSizes;
        /// <summary>Si se juega sin equipos.</summary>
        public bool IsFFA => TeamSizes == null || TeamSizes.Count == 0;
        /// <summary>Recompensa, tal como está escrita ("5g", "none").</summary>
        public string Reward;
        /// <summary>Recompensa en cobre.</summary>
        public int RewardCopper;
        /// <summary>Reingreso tras morir.</summary>
        public bool AllowBackOnDeath;
        /// <summary>Buffs de la arena.</summary>
        public List<int> Buffs;
        /// <summary>Imponer la vida máxima.</summary>
        public bool HealthActive;
        /// <summary>Vida máxima.</summary>
        public int Health;
        /// <summary>Imponer el maná máximo.</summary>
        public bool ManaActive;
        /// <summary>Maná máximo.</summary>
        public int Mana;
        /// <summary>Usar el kit.</summary>
        public bool KitActive;
        /// <summary>Objetos del kit.</summary>
        public List<string> KitItems;
        /// <summary>Tiempo de reposición de los objetos.</summary>
        public string ItemsRestore;
        /// <summary>Pociones del kit.</summary>
        public List<string> KitPotions;
        /// <summary>Tiempo de reposición de las pociones.</summary>
        public string PotionsRestore;
        /// <summary>Dejar recoger objetos.</summary>
        public bool AllowPickUp;
        /// <summary>Dejar tirar objetos.</summary>
        public bool AllowDrop;
    }

    /// <summary>
    /// Copia en disco del estado de arena de un jugador, en Backups/&lt;ID de cuenta&gt;.json:
    /// su inventario original, si se le cambió, y el dinero que todavía hay que darle o
    /// devolverle. Sirve por si se desconecta o el servidor se cierra mientras está en una arena.
    /// </summary>
    /// <remarks>
    /// Se escribe al cambiarle el inventario, al cobrarle la entrada de una partida por equipos
    /// y cada vez que cambia su dinero pendiente; se borra cuando ya no queda nada que devolver.
    /// Si sigue en el disco cuando el jugador inicia sesión, se le devuelve entonces.
    /// </remarks>
    public class InventoryBackup
    {
        /// <summary>
        /// Nombre de la cuenta. En las copias antiguas, que se llamaban como la cuenta, sirve para
        /// comprobar que la copia es de quien la recupera.
        /// </summary>
        public string AccountName { get; set; }
        /// <summary>
        /// ID de la cuenta, que es también el nombre del archivo. 0 en las copias antiguas.
        /// </summary>
        public int AccountId { get; set; }
        /// <summary>
        /// Si la copia trae un inventario. <c>false</c> cuando solo guarda dinero (una partida por
        /// equipos sin kit). Las copias antiguas no tienen esta clave y siempre traían inventario:
        /// por eso el valor por defecto es <c>true</c>.
        /// </summary>
        public bool HasInventory { get; set; } = true;
        /// <summary>
        /// Vida máxima que tenía el jugador. Una copia que no lo traiga se lee como 0, y al
        /// recuperarla se usa la vida máxima que tenga entonces.
        /// </summary>
        public int OriginalLife { get; set; }
        /// <summary>
        /// Maná máximo que tenía; se trata igual que <see cref="OriginalLife"/>.
        /// </summary>
        public int OriginalMana { get; set; }
        /// <summary>
        /// Monedas pendientes de pagar, en cobre: recompensas conseguidas con el kit y apuestas
        /// ganadas.
        /// </summary>
        public int PendingCoins { get; set; }
        /// <summary>
        /// Entrada pagada en una partida por equipos que aún no ha terminado, en cobre. Si al
        /// iniciar sesión sigue aquí, la partida no llegó a terminar (el servidor se cerró o se
        /// cayó) y se le devuelve.
        /// </summary>
        public int EscrowPaid { get; set; }
        /// <summary>
        /// El inventario guardado, con el reparto de índices de
        /// <c>PvPPlayer.OriginalInventory</c>: mochila, monedas, munición y cursor (0-58),
        /// papelera (99), armadura y accesorios (100-109) y equipo misceláneo (120-124).
        /// </summary>
        public NetItem[] Items { get; set; }
    }

    /// <summary>
    /// Resultado de <see cref="PvPTerraJson.LoadConfig"/>.
    /// </summary>
    public class ConfigLoadResult
    {
        /// <summary>Si el archivo se ha leído y la configuración nueva está en uso.</summary>
        public bool Success;
        /// <summary>El error, si no se ha podido leer.</summary>
        public string Error;
        /// <summary>Valores que se han corregido al cargar, ya traducidos.</summary>
        public List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// Lectura y escritura de los archivos JSON del plugin: la configuración
    /// (PvPterraConfig.json) y las copias de estado de los jugadores (carpeta Backups).
    /// </summary>
    public static class PvPTerraJson
    {
        // Rutas, dentro de la carpeta de TShock (TShock.SavePath: "tshock", salvo que se cambie
        // con -configpath). Se calculan al inicializarse la clase; el plugin no la usa hasta
        // Initialize, cuando TShock ya ha fijado SavePath.
        /// <summary>
        /// Carpeta del plugin. La base de datos y el registro de bajas también van aquí.
        /// </summary>
        public static string ConfigDirectory = Path.Combine(TShock.SavePath, "PvPterraConfig");
        /// <summary>
        /// Archivo de configuración.
        /// </summary>
        public static string ConfigPath = Path.Combine(ConfigDirectory, "PvPterraConfig.json");
        /// <summary>
        /// Carpeta de las copias de estado: un archivo por cada jugador que tiene algo pendiente.
        /// </summary>
        public static string BackupsDirectory = Path.Combine(ConfigDirectory, "Backups");
        /// <summary>
        /// Cambios de arenas que esperan a que termine una partida. Solo existe mientras los hay.
        /// </summary>
        public static string PendingChangesPath = Path.Combine(ConfigDirectory, "PendingChanges.json");
        /// <summary>
        /// Registro de bajas y desconexiones en combate.
        /// </summary>
        public static string LogPath = Path.Combine(ConfigDirectory, "pvpterra.log");

        /// <summary>
        /// Configuración en uso, de donde la lee el resto del plugin. <see cref="LoadConfig"/>
        /// la sustituye por un objeto nuevo solo si el archivo se ha leído bien.
        /// </summary>
        public static PvPConfig Config;

        /// <summary>
        /// El archivo de configuración tiene un error: la última carga falló. Mientras dure, no se
        /// escribe en él, para no sustituirlo por la configuración en memoria y perder lo que el
        /// administrador estaba editando.
        /// </summary>
        public static bool ConfigFileHasErrors { get; private set; }

        /// <summary>
        /// Lee PvPterraConfig.json y, si está bien, lo pone en uso y aplica su idioma. Si el
        /// archivo no existe, lo crea con los valores por defecto. Se llama al arrancar el plugin,
        /// con /reload y con /pvpreload.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Si la lectura falla (JSON roto, un valor de otro tipo, una clave que no existe, un
        /// archivo vacío), la configuración anterior sigue en uso y el archivo no se toca; al
        /// arrancar, sin configuración anterior, se usa la de por defecto, sin arenas.
        /// </para>
        /// <para>
        /// No vuelve a escribir el archivo al leerlo: se conservan sus comentarios. Las opciones
        /// que no trae se avisan en la consola y toman su valor por defecto.
        /// </para>
        /// </remarks>
        /// <returns>Si se ha leído, el error si no, y los valores corregidos.</returns>
        public static ConfigLoadResult LoadConfig()
        {
            var result = new ConfigLoadResult();
            try
            {
                // 1. Carpetas del plugin y de las copias, si no existen.
                Directory.CreateDirectory(ConfigDirectory);
                Directory.CreateDirectory(BackupsDirectory);

                // 2. Sin archivo (primer arranque): se crea con los valores por defecto.
                if (!File.Exists(ConfigPath))
                {
                    TShock.Log.ConsoleInfo(PvPTerrai18n.GetString("Log_ConfigNew"));
                    Config = new PvPConfig();
                    ConfigFileHasErrors = false;
                    PvPTerrai18n.CurrentLang = Config.PvPdefaultLang;
                    SaveConfig();
                    result.Success = true;
                    return result;
                }

                // 3. Lectura. Un archivo vacío es un error: puede haberse cortado al guardarse.
                string json = File.ReadAllText(ConfigPath);
                if (string.IsNullOrWhiteSpace(json))
                    throw new InvalidDataException(PvPTerrai18n.GetString("Log_ConfigEmpty"));

                // MissingMemberHandling.Error: una clave que no existe (mal escrita) es un error.
                // Los comentarios se siguen admitiendo.
                var settings = new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error };
                var newConfig = JsonConvert.DeserializeObject<PvPConfig>(json, settings);
                if (newConfig == null)
                    throw new InvalidDataException(PvPTerrai18n.GetString("Log_ConfigEmpty"));

                // 4. Valores que no valen: se corrigen y se avisa.
                Validate(newConfig, result.Warnings);

                // 5. En uso, con su idioma.
                Config = newConfig;
                ConfigFileHasErrors = false;
                PvPTerrai18n.CurrentLang = Config.PvPdefaultLang;
                result.Success = true;

                // 6. Opciones que el archivo no trae: valen por defecto; se avisa en la consola.
                var missing = FindMissingOptions(json);
                if (missing.Count > 0)
                    TShock.Log.ConsoleInfo(PvPTerrai18n.GetString("Log_ConfigMissingOptions", string.Join(", ", missing)));
            }
            catch (Exception ex)
            {
                // La configuración anterior sigue en uso (o la de por defecto, al arrancar), y el
                // archivo queda protegido hasta que se lea bien.
                result.Success = false;
                result.Error = ex.Message.TrimEnd('.', ' ');
                ConfigFileHasErrors = true;
                if (Config == null) Config = new PvPConfig();
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_ConfigLoadError", result.Error));
            }

            foreach (string warning in result.Warnings)
                TShock.Log.ConsoleError(warning);

            return result;
        }

        /// <summary>
        /// Corrige los valores que no se pueden usar y apunta un aviso por cada uno.
        /// </summary>
        /// <param name="config">Configuración recién leída.</param>
        /// <param name="warnings">Lista donde se añaden los avisos, ya traducidos.</param>
        private static void Validate(PvPConfig config, List<string> warnings)
        {
            // Idioma: uno de los que hay.
            string lang = config.PvPdefaultLang?.Trim().ToLowerInvariant();
            if (lang == null || !PvPTerrai18n.HasLanguage(lang))
            {
                warnings.Add(PvPTerrai18n.GetString("Log_ConfigInvalidLang", config.PvPdefaultLang ?? "null"));
                lang = "en";
            }
            config.PvPdefaultLang = lang;

            // Recompensa por defecto.
            if (!PvPTerraMisc.TryParseCoinString(config.DefaultReward, out _))
            {
                warnings.Add(PvPTerrai18n.GetString("Log_ConfigInvalidReward", "DefaultReward", config.DefaultReward));
                config.DefaultReward = "none";
            }

            // Tiempo en combate: al menos un segundo.
            if (config.CombatTagDurationSeconds < 1)
            {
                warnings.Add(PvPTerrai18n.GetString("Log_ConfigInvalidValue", "CombatTagDurationSeconds",
                    config.CombatTagDurationSeconds, 15));
                config.CombatTagDurationSeconds = 15;
            }

            // Gracia al salir de una arena: 0 (sin ella) o más.
            if (config.PvPExitGracePeriod < 0)
            {
                warnings.Add(PvPTerrai18n.GetString("Log_ConfigInvalidValue", "PvPExitGracePeriod",
                    config.PvPExitGracePeriod, 5));
                config.PvPExitGracePeriod = 5;
            }

            // Tiempos de reposición globales.
            config.PvPItemsRestore = CheckRestoreTime("PvPItemsRestore", config.PvPItemsRestore, "none", warnings);
            config.PvPotionsRestore = CheckRestoreTime("PvPotionsRestore", config.PvPotionsRestore, "none", warnings);

            // Listas a null ("Clave": null en el archivo): vacías.
            if (config.DefaultPvPBuffs == null) config.DefaultPvPBuffs = new List<int>();
            if (config.PvPinventoryItems == null) config.PvPinventoryItems = new List<string>();
            if (config.PvPinventoryPotions == null) config.PvPinventoryPotions = new List<string>();
            if (config.BlockedCommandsInPvP == null) config.BlockedCommandsInPvP = new List<string>();
            config.BlockedCommandsInPvP = config.BlockedCommandsInPvP
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim().TrimStart('/').ToLowerInvariant())
                .ToList();
            if (config.RegionConfigs == null) config.RegionConfigs = new Dictionary<string, RegionSettings>();

            // Cada arena: modo y recompensa válidos.
            foreach (string name in config.RegionConfigs.Keys.ToList())
            {
                var arena = config.RegionConfigs[name];
                if (arena == null)
                {
                    warnings.Add(PvPTerrai18n.GetString("Log_ConfigInvalidMode", name, "null"));
                    config.RegionConfigs[name] = arena = new RegionSettings();
                }

                if (PvPTerraMisc.TryParseMode(arena.Mode, out string normalizedMode, out _))
                {
                    arena.Mode = normalizedMode;
                }
                else
                {
                    warnings.Add(PvPTerrai18n.GetString("Log_ConfigInvalidMode", name, arena.Mode ?? "null"));
                    arena.Mode = "FFA";
                }

                if (arena.PvPreward != null && !PvPTerraMisc.TryParseCoinString(arena.PvPreward, out _))
                {
                    warnings.Add(PvPTerrai18n.GetString("Log_ConfigInvalidReward", name, arena.PvPreward));
                    arena.PvPreward = "none";
                }

                arena.PvPItemsRestore = CheckRestoreTime(name + ".PvPItemsRestore", arena.PvPItemsRestore, null, warnings);
                arena.PvPotionsRestore = CheckRestoreTime(name + ".PvPotionsRestore", arena.PvPotionsRestore, null, warnings);
            }
        }

        /// <summary>
        /// Comprueba un tiempo de reposición y, si no vale, avisa y devuelve el de sustitución.
        /// </summary>
        /// <param name="key">Clave, para el aviso.</param>
        /// <param name="value">Valor leído.</param>
        /// <param name="replacement">Valor que se usa si no vale.</param>
        /// <param name="warnings">Lista de avisos.</param>
        /// <returns>El valor, o el de sustitución.</returns>
        private static string CheckRestoreTime(string key, string value, string replacement, List<string> warnings)
        {
            if (value == null || PvPTerraMisc.TryParseSeconds(value, out _)) return value;
            warnings.Add(PvPTerrai18n.GetString("Log_ConfigInvalidValue", key, value, replacement ?? "-"));
            return replacement;
        }

        /// <summary>
        /// Opciones globales que el archivo no trae: los campos públicos de
        /// <see cref="PvPConfig"/> que no aparecen como clave de primer nivel.
        /// </summary>
        /// <param name="json">Contenido del archivo.</param>
        /// <returns>Sus nombres; vacía si no falta ninguna o no se puede comprobar.</returns>
        private static List<string> FindMissingOptions(string json)
        {
            var missing = new List<string>();
            try
            {
                var root = JObject.Parse(json, new JsonLoadSettings { CommentHandling = CommentHandling.Ignore });
                var present = new HashSet<string>(root.Properties().Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
                foreach (var field in typeof(PvPConfig).GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (!present.Contains(field.Name)) missing.Add(field.Name);
                }
            }
            catch (JsonException)
            {
                // Si ya se ha podido deserializar, esto no debería fallar; si falla, no se avisa.
            }
            return missing;
        }

        /// <summary>
        /// Las reglas de una arena: su configuración, con lo que no trae relleno con el valor
        /// global.
        /// </summary>
        /// <param name="regionName">Nombre de la arena.</param>
        /// <returns>Las reglas, o null si esa región no es una arena.</returns>
        public static ArenaRules GetArenaRules(string regionName)
        {
            if (Config == null || string.IsNullOrEmpty(regionName)) return null;
            if (!Config.RegionConfigs.TryGetValue(regionName, out var arena) || arena == null) return null;

            var global = Config;
            var rules = new ArenaRules { Name = regionName, IsGlobal = false };
            SetMode(rules, arena.Mode);
            SetReward(rules, arena.PvPreward ?? global.DefaultReward);
            rules.AllowBackOnDeath = arena.AllowBackOnDeath ?? global.AllowBackOnDeath;
            rules.Buffs = PickList(arena.PvPbuffs, global.DefaultPvPBuffs);
            rules.HealthActive = arena.PvPHealthActive ?? global.PvPHealthActive;
            rules.Health = arena.PvPHealth ?? global.PvPHealth;
            rules.ManaActive = arena.PvPManaActive ?? global.PvPManaActive;
            rules.Mana = arena.PvPMana ?? global.PvPMana;
            rules.KitActive = arena.PvPinventoryActive ?? global.PvPinventoryActive;
            rules.KitItems = PickList(arena.PvPinventoryItems, global.PvPinventoryItems);
            rules.KitPotions = PickList(arena.PvPinventoryPotions, global.PvPinventoryPotions);
            rules.ItemsRestore = PickTime(arena.PvPItemsRestore, global.PvPItemsRestore);
            rules.PotionsRestore = PickTime(arena.PvPotionsRestore, global.PvPotionsRestore);
            rules.AllowPickUp = arena.AllowPickUp ?? global.AllowPickUp;
            rules.AllowDrop = arena.AllowDrop ?? global.AllowDrop;
            return rules;
        }

        /// <summary>
        /// Las reglas del PvP Global: las opciones globales, con el modo y la recompensa que se
        /// eligieron con /pvpactive.
        /// </summary>
        /// <param name="mode">Modo del PvP Global.</param>
        /// <param name="reward">Recompensa por baja.</param>
        /// <returns>Las reglas.</returns>
        public static ArenaRules GetGlobalRules(string mode, string reward)
        {
            var global = Config ?? new PvPConfig();
            var rules = new ArenaRules { Name = string.Empty, IsGlobal = true };
            SetMode(rules, mode);
            SetReward(rules, reward ?? global.DefaultReward);
            rules.AllowBackOnDeath = true;
            rules.Buffs = global.DefaultPvPBuffs ?? new List<int>();
            rules.HealthActive = global.PvPHealthActive;
            rules.Health = global.PvPHealth;
            rules.ManaActive = global.PvPManaActive;
            rules.Mana = global.PvPMana;
            rules.KitActive = global.PvPinventoryActive;
            rules.KitItems = global.PvPinventoryItems ?? new List<string>();
            rules.KitPotions = global.PvPinventoryPotions ?? new List<string>();
            rules.ItemsRestore = global.PvPItemsRestore;
            rules.PotionsRestore = global.PvPotionsRestore;
            rules.AllowPickUp = global.AllowPickUp;
            rules.AllowDrop = global.AllowDrop;
            return rules;
        }

        /// <summary>
        /// Pone el modo en las reglas; uno que no se puede leer se juega como FFA.
        /// </summary>
        private static void SetMode(ArenaRules rules, string mode)
        {
            if (PvPTerraMisc.TryParseMode(mode, out string normalized, out List<int> sizes))
            {
                rules.Mode = normalized;
                rules.TeamSizes = sizes;
            }
            else
            {
                rules.Mode = "FFA";
                rules.TeamSizes = new List<int>();
            }
        }

        /// <summary>
        /// Pone la recompensa en las reglas; una que no se puede leer es gratis.
        /// </summary>
        private static void SetReward(ArenaRules rules, string reward)
        {
            if (PvPTerraMisc.TryParseCoinString(reward, out int copper))
            {
                rules.Reward = string.IsNullOrWhiteSpace(reward) ? "none" : reward.Trim();
                rules.RewardCopper = copper;
            }
            else
            {
                rules.Reward = "none";
                rules.RewardCopper = 0;
            }
        }

        /// <summary>
        /// La lista de la arena si trae elementos; si no, la global.
        /// </summary>
        private static List<T> PickList<T>(List<T> arena, List<T> global)
        {
            return (arena != null && arena.Count > 0) ? arena : (global ?? new List<T>());
        }

        /// <summary>
        /// El tiempo de la arena si trae uno que no sea "none"; si no, el global.
        /// </summary>
        private static string PickTime(string arena, string global)
        {
            return (!string.IsNullOrWhiteSpace(arena) && !arena.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
                ? arena : global;
        }

        /// <summary>
        /// Escribe <see cref="Config"/> en PvPterraConfig.json. La llaman <see cref="LoadConfig"/>
        /// al crear el archivo y /pvpregion al cambiar una arena.
        /// </summary>
        /// <remarks>
        /// No escribe nada si el archivo tiene un error (<see cref="ConfigFileHasErrors"/>): lo
        /// dice en la consola y devuelve <c>false</c>. El archivo queda con sangría y sin
        /// comentarios.
        /// </remarks>
        /// <returns><c>true</c> si se ha guardado.</returns>
        public static bool SaveConfig()
        {
            if (ConfigFileHasErrors)
            {
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_ConfigSaveBlocked"));
                return false;
            }

            try
            {
                Directory.CreateDirectory(ConfigDirectory);
                WriteAllTextAtomic(ConfigPath, JsonConvert.SerializeObject(Config, Formatting.Indented));
                return true;
            }
            catch (Exception ex)
            {
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_ConfigSaveError", ex.Message));
                return false;
            }
        }

        /// <summary>
        /// Escribe un archivo sin dejarlo nunca a medias: primero en un archivo temporal al lado
        /// y después lo mueve encima del bueno. Si el servidor se corta en mitad, el archivo
        /// bueno sigue entero.
        /// </summary>
        /// <param name="path">Archivo de destino.</param>
        /// <param name="content">Contenido.</param>
        private static void WriteAllTextAtomic(string path, string content)
        {
            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, content);
            File.Move(tempPath, path, overwrite: true);
        }

        /// <summary>
        /// Guarda los cambios de arenas que esperan a que termine una partida, para que no se
        /// pierdan si el servidor se cierra o se cae antes. Sin ninguno, borra el archivo.
        /// </summary>
        /// <param name="changes">Los cambios, por arena.</param>
        public static void SavePendingChanges(Dictionary<string, PendingArenaChange> changes)
        {
            try
            {
                if (changes.Count == 0)
                {
                    if (File.Exists(PendingChangesPath)) File.Delete(PendingChangesPath);
                    return;
                }
                Directory.CreateDirectory(ConfigDirectory);
                WriteAllTextAtomic(PendingChangesPath, JsonConvert.SerializeObject(changes, Formatting.Indented));
            }
            catch (Exception ex)
            {
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_PendingChangesError", ex.Message));
            }
        }

        /// <summary>
        /// Lee los cambios de arenas que quedaron pendientes al cerrarse el servidor.
        /// </summary>
        /// <returns>Los cambios, por arena; vacío si no hay o no se pueden leer (se escribe en la
        /// consola).</returns>
        public static Dictionary<string, PendingArenaChange> LoadPendingChanges()
        {
            try
            {
                if (File.Exists(PendingChangesPath))
                {
                    var changes = JsonConvert.DeserializeObject<Dictionary<string, PendingArenaChange>>(File.ReadAllText(PendingChangesPath));
                    if (changes != null) return changes;
                }
            }
            catch (Exception ex)
            {
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_PendingChangesError", ex.Message));
            }
            return new Dictionary<string, PendingArenaChange>();
        }

        // Copias de estado de los jugadores.

        /// <summary>
        /// Ruta de la copia de una cuenta: Backups/&lt;ID&gt;.json. El ID es un número, así que no
        /// puede salirse de la carpeta ni coincidir con la copia de otra cuenta.
        /// </summary>
        private static string BackupPath(int accountId)
        {
            return Path.Combine(BackupsDirectory, accountId.ToString(CultureInfo.InvariantCulture) + ".json");
        }

        /// <summary>
        /// Ruta de una copia antigua, que se llamaba como la cuenta. Solo si el nombre es un
        /// nombre de archivo sencillo; si no, null.
        /// </summary>
        private static string LegacyBackupPath(string accountName)
        {
            if (string.IsNullOrEmpty(accountName) || accountName == "." || accountName == "..") return null;
            if (accountName.Trim() != accountName || accountName.EndsWith(".")) return null;
            // Los caracteres que no admite Linux ni Windows en un nombre de archivo.
            if (accountName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            if (accountName.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0) return null;
            return Path.Combine(BackupsDirectory, accountName + ".json");
        }

        /// <summary>
        /// Si una cuenta tiene algo pendiente de devolver en el disco.
        /// </summary>
        /// <param name="account">Cuenta del jugador.</param>
        /// <returns><c>true</c> si hay una copia con su ID o una antigua con su nombre.</returns>
        public static bool HasInventoryBackup(UserAccount account)
        {
            if (account == null) return false;
            string legacyPath = LegacyBackupPath(account.Name);
            return File.Exists(BackupPath(account.ID)) || (legacyPath != null && File.Exists(legacyPath));
        }

        /// <summary>
        /// Guarda en disco la copia de estado de una cuenta, sustituyendo la que hubiera.
        /// </summary>
        /// <param name="account">Cuenta del jugador.</param>
        /// <param name="backup">Copia que se guarda.</param>
        /// <returns><c>true</c> si se ha guardado. Si falla, se escribe en la consola.</returns>
        public static bool SaveInventoryBackup(UserAccount account, InventoryBackup backup)
        {
            if (account == null || backup == null) return false;
            try
            {
                Directory.CreateDirectory(BackupsDirectory);
                backup.AccountName = account.Name;
                backup.AccountId = account.ID;
                WriteAllTextAtomic(BackupPath(account.ID), JsonConvert.SerializeObject(backup, Formatting.Indented));
                return true;
            }
            catch (Exception ex)
            {
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_BackupSaveError", account.Name, ex.Message));
                return false;
            }
        }

        /// <summary>
        /// Lee del disco la copia de estado de una cuenta. Si no hay copia con su ID, busca una
        /// copia antigua con el nombre de la cuenta, y solo la acepta si dentro dice que es de esa
        /// misma cuenta.
        /// </summary>
        /// <remarks>
        /// Una copia que no se puede leer (cortada, o que dice traer inventario y no lo trae) se
        /// aparta con otro nombre, para que no vuelva a fallar en cada inicio de sesión, y se
        /// avisa en la consola.
        /// </remarks>
        /// <param name="account">Cuenta del jugador.</param>
        /// <param name="unreadable"><c>true</c> si había una copia y no se ha podido leer.</param>
        /// <returns>La copia, o null si no hay ninguna o no se puede leer.</returns>
        public static InventoryBackup LoadInventoryBackup(UserAccount account, out bool unreadable)
        {
            unreadable = false;
            if (account == null) return null;

            string path = BackupPath(account.ID);
            bool legacy = false;
            if (!File.Exists(path))
            {
                path = LegacyBackupPath(account.Name);
                if (path == null || !File.Exists(path)) return null;
                legacy = true;
            }

            InventoryBackup backup;
            try
            {
                backup = JsonConvert.DeserializeObject<InventoryBackup>(File.ReadAllText(path));
                if (backup == null || (backup.HasInventory && backup.Items == null))
                    throw new InvalidDataException(PvPTerrai18n.GetString("Log_ConfigEmpty"));
            }
            catch (Exception ex)
            {
                unreadable = true;
                string brokenPath = path + ".unreadable-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                try { File.Move(path, brokenPath); } catch (Exception) { brokenPath = path; }
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_BackupUnreadable", account.Name, ex.Message, brokenPath));
                return null;
            }

            // Una copia antigua con otro dueño (en Windows, "pake" y "Pake" comparten archivo) no
            // es de esta cuenta.
            if (legacy && !string.Equals(backup.AccountName, account.Name, StringComparison.Ordinal))
                return null;

            return backup;
        }

        /// <summary>
        /// Borra del disco la copia de estado de una cuenta, y la antigua con su nombre si existe
        /// y es suya.
        /// </summary>
        /// <param name="account">Cuenta del jugador.</param>
        public static void DeleteInventoryBackup(UserAccount account)
        {
            if (account == null) return;
            try
            {
                string path = BackupPath(account.ID);
                if (File.Exists(path)) File.Delete(path);

                string legacyPath = LegacyBackupPath(account.Name);
                if (legacyPath != null && File.Exists(legacyPath))
                {
                    var legacy = JsonConvert.DeserializeObject<InventoryBackup>(File.ReadAllText(legacyPath));
                    if (legacy != null && string.Equals(legacy.AccountName, account.Name, StringComparison.Ordinal))
                        File.Delete(legacyPath);
                }
            }
            catch (Exception ex)
            {
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_BackupSaveError", account.Name, ex.Message));
            }
        }
    }
}