# ESPAÑOL

> **NOTA: ES NECESARIO TENER SSC (Server-side Character) ACTIVADO PARA QUE EL PLUGIN FUNCIONE CORRECTAMENTE**
>
> **Versión de TShock:** hecho para TShock 6.2.1 (Terraria 1.4.5.8).
>
> **Para jugar en las arenas o en el PvP Global hace falta cuenta** (`/register` y `/login`): la copia de seguridad del inventario se guarda por cuenta.

PvPterraUtils es un sistema avanzado de gestión de PvP, arenas y control estricto de inventarios para servidores de Terraria (TShock). Diseñado para crear experiencias competitivas justas y equilibradas.

## ✨ Características Principales

* **⚔️ Arenas Dinámicas (FFA y Equipos):** Soporte para modos "Todos contra Todos" y batallas por equipos (Red, Blue, Green, Yellow, Pink).
* **🛡️ Gestión de Regiones PvP:** Te permite designar regiones con diferentes configuraciones y características de PvP (configurables en el archivo de configuración .json).
* **🌐 PvP Global:** Con `/pvpactive`, todos los jugadores que están fuera de las arenas pelean entre sí en todo el mapa. Las arenas siguen con sus partidas.
* **💰 Economía Integrada:** Cobra la entrada a las arenas (de la mochila y, si no llega, de la hucha) y otorga recompensas configurables por baja. En las partidas por equipos, los ganadores recuperan su entrada.
* **🔥 Rachas de Asesinatos (Killstreaks):** Anuncios en la partida para rachas destacadas (Triple, Penta, Unstoppable, Godlike).
* **👀 Modo Espectador Inteligente:** Puedes espectar cuando estás esperando a que acabe una batalla para entrar tú, o por decisión propia al usar /pvpteam spectator.
* **🔄 Reingreso Táctico (`AllowBackOnDeath`):** Opción configurable para permitir que los jugadores reaparezcan y vuelvan directamente a la batalla en curso.
* **🌍 Soporte Multi-Idioma (i18n):** Traducción de todos los mensajes, menús y logs en **Español (es)**, **Inglés (en)** y **Portugués de Brasil (pt)**.
* **📦 Inventarios personalizados:** Permite definir cantidades exactas de munición o consumibles para la arena; al empezar la partida se cambia el inventario del jugador por el kit, y se le devuelve el suyo al salir. Si el servidor se cae, se recupera al volver a entrar.
* **🏆 Ranking:** Sistema de ranking global y por arena (bajas - muertes). Matar varias veces seguidas al mismo jugador no da puntos ni dinero durante 5 minutos, y a partir de la cuarta recompensa en 2 minutos cada baja paga un 25 % menos.
* **🏃 Sin escapatoria:** Salir de la arena en combate te mata, y desconectarte en combate cuenta como morir a manos de tu último atacante (se te avisa al volver).
* **⏱️ Gracia al salir:** Si cruzas el borde de la arena peleando, pero sin estar en combate, el PvP, los buffs y el kit siguen 5 segundos (`PvPExitGracePeriod`). Si vuelves a tiempo, sigues en la partida; si entras en combate fuera y no vuelves, cuenta como huir. A más de 50 bloques de la arena (por ejemplo, con un teletransporte) sales al momento.
* **🔒 El kit no sale de la arena:** Con el kit puesto no se pueden usar la hucha ni los demás bancos, los cofres, los maniquíes ni los marcos. Comprar a un NPC con las monedas de la hucha sí funciona.


## 📜 Comandos del Jugador

| Comando | Parámetros | Permiso | Descripción |
| :--- | :--- | :--- | :--- |
| `/pvp info` | Ninguno | `pvpterra.user` | Muestra información de la zona actual (modo, recompensa, tiempo restante de combate). Solo desde el juego. |
| `/pvpranking` | `[región]` | `pvpterra.ranking` | Muestra el Top 10 de jugadores con más puntos (Global si no se define una región, o por región si es definida). |
| `/pvpteam` | `<color(red, blue, pink, etc.)/none/spectator> [jugador]`| `pvpterra.team` | Establece la preferencia de equipo para la próxima vez que entres a una arena. Con un jugador detrás, cambia la suya (hace falta `pvpterra.admin.team`); desde la consola, el jugador es obligatorio. |


## 🛠️ Comandos de Administrador

*Cada comando vale con el permiso* `pvpterra.admin` *o con su permiso propio.*

| Comando | Parámetros | Permiso propio | Descripción |
| :--- | :--- | :--- | :--- |
|  `/pvpactive` | `<t/f> [modo] [recompensa] [--forceteam / --ignoreteam]` | `pvpterra.admin.active` | Activa (`t`) o desactiva (`f`) el PvP Global. Sin modo, FFA; sin recompensa, la `DefaultReward`. |
| `/pvpregion assign` | `[nombre] [modo] [recompensa?]` | `pvpterra.admin.region` | Convierte una región de TShock existente en una Arena PvP. Si ya era arena, cambia solo su modo y su recompensa. |
| `/pvpregion define` | `[nombre] [modo] [recompensa?]` | `pvpterra.admin.region` | Crea una nueva región de TShock y la define como Arena PvP. |
| `/pvpregion redefine`| `[nombre] [modo] [recompensa]` | `pvpterra.admin.region` | Actualiza las reglas (modo/recompensa) de una arena existente. |
| `/pvpregion remove` | `[nombre]` | `pvpterra.admin.region` | Quita las propiedades PvP de una región (mantiene la región física). |
| `/pvpregion delete` | `[nombre]` | `pvpterra.admin.region` | Destruye completamente la región del servidor y del plugin (necesita también `tshock.admin.region`). |
| `/pvpregion set` | `[1/2]` | `pvpterra.admin.region` | Herramienta de selección para crear regiones con `/pvpregion define`. |
| `/pvpreload` | Ninguno | `pvpterra.admin.reload` | Vuelve a leer `PvPterraConfig.json` (el `/reload` de TShock también lo hace). |

> **PvP Global (`/pvpactive`):** afecta a los jugadores con cuenta que están fuera de las arenas, también a los que se conectan después. Quien entra en una arena deja el PvP Global mientras esté dentro y vuelve a él al salir. Usa las opciones globales del JSON (kit, buffs, recoger y tirar objetos). La recompensa es solo por baja: no se cobra entrada. Para cambiar el modo, se apaga y se vuelve a encender.
>
> * `--forceteam`: Ignora la preferencia de los jugadores (`/pvpteam`) y los fuerza a dividirse equitativamente en los equipos que exija el modo (ej. si es 2vs2, forzará a mitades iguales de Rojos y Azules; en un 1vs3, uno de cada cuatro al primer equipo).
> * `--ignoreteam`: Permite que los jugadores conserven el equipo que eligieron con `/pvpteam` al entrar al evento global, incluso si eso hace que los equipos queden disparejos.
> * Sin opciones: se respeta la preferencia mientras no descompense los equipos.

> **`/pvpregion` con una partida en curso:** el cambio (también quitar o borrar la arena) se aplaza hasta que la partida termine, y se avisa. En FFA, hasta que no quede nadie peleando; mientras tanto no empieza nadie nuevo. Lo mismo pasa si quitas la arena del JSON, o le cambias el modo o la recompensa, y haces `/reload`. Si el servidor se cierra antes, el cambio se aplica al volver a encenderlo.

> **Nota:** Modos soportados: `FFA` (todos contra todos) o de 2 a 5 equipos: `2vs2`, `3vs3vs4`, `4vs4vs5vs2`, `1vs1vs2vs7vs10`, etc. Recompensas soportadas: un número entero y una moneda, ej. `50c` (50 cobre), `50s` (50 plata), `1g` (1 oro), `1p` (1 platino), o `none` (ninguna). Lo que no sigue ese formato se rechaza.


## 🔧 Configuración (`PvPterraConfig.json`)

El archivo JSON permite un control granular de la experiencia global y de cada región individual. Se puede modificar en vivo y usar el comando `/reload` de TShock (o `/pvpreload`) para aplicar los cambios sin reiniciar el servidor.

* **Manda la arena:** cada opción que una arena trae se usa tal cual; la que no trae (la clave no está) toma el valor global. Las listas vacías y los tiempos `"none"` cuentan como "no trae"; para quitar en una arena la reposición global, pon `"0s"`. Las opciones globales son también las del PvP Global.
* El archivo admite comentarios (`//`) y el plugin **no lo reescribe al leerlo**. Solo se reescribe al crearlo y cuando `/pvpregion` cambia una arena (entonces se pierden los comentarios).
* Una clave que no existe (mal escrita) o un JSON roto son un error: se avisa en la consola (y a quien hizo `/reload`), **sigue en uso la configuración anterior** y el archivo no se toca hasta que se lea bien. Los valores que no valen (un modo o una recompensa mal escritos, un idioma que no existe) se corrigen y se avisa.
* Las arenas que crea `/pvpregion` solo llevan `Mode` y `PvPreward`; lo demás lo heredan.

```json
{
  "PvPdefaultLang": "es",          // Idioma del plugin (es, en, pt).
  "DefaultReward": "none",         // Recompensa por defecto (arenas sin PvPreward y PvP Global).
  "AllowBackOnDeath": false,       // Reingreso: el jugador muerto vuelve a la batalla mientras siga.
  "DefaultPvPBuffs": [11, 12],     // Buffs por defecto (arenas sin PvPbuffs y PvP Global).
  "CleanBuffsOnEnter": true,       // Quitar los buffs al empezar a pelear, y al salir a quien peleó.
  "CombatTagDurationSeconds": 15,  // Tiempo "en batalla" tras dar o recibir daño (castigo por huir).
  "PvPExitGracePeriod": 5,         // Segundos para volver a la arena sin dejar la partida (0: sales al momento).
  "PvPHealthActive": false,        // Imponer una vida máxima (con kit o sin él).
  "PvPHealth": 400,                // Vida máxima (se redondea a múltiplos de 20).
  "PvPManaActive": false,          // Imponer un maná máximo (con kit o sin él).
  "PvPMana": 200,                  // Maná máximo (se redondea a múltiplos de 20).
  "PvPinventoryActive": false,     // Usar un inventario especial (kit) durante la partida.
  "PvPinventoryItems": [],         // Objetos del kit (formato "ID:Cantidad" o "ID").
  "PvPItemsRestore": "none",       // Cada cuánto se reponen los objetos (ej: "10s", "1m", "1h").
  "PvPinventoryPotions": [],       // Pociones del kit.
  "PvPotionsRestore": "none",      // Cada cuánto se reponen las pociones (ej: "30s").
  "AllowPickUp": false,            // Recoger objetos del suelo (en false, el servidor lo impide; con kit, también la Encumbering Stone).
  "AllowDrop": false,              // Tirar objetos al suelo.
  "BlockedCommandsInPvP": ["pay"], // Comandos que no se pueden usar en el PvP (sin la barra).

  "RegionConfigs": {               // Configuraciones específicas por región.
    "test": {                      // Nombre de la región (distingue mayúsculas).
      "Mode": "2vs2",              // Modo de juego de esta arena.
      "PvPreward": "20s",          // Entrada y recompensa por baja de esta arena.
      "AllowBackOnDeath": true,    // Opcional: lo que no se ponga, se hereda del global.
      "PvPbuffs": [],
      "PvPinventoryActive": true,
      "PvPItemsRestore": "0s"      // "0s": sin reposición en esta arena aunque el global la tenga.
    }
  }
}
```

---
# ENGLISH

> **NOTE: SSC (Server Side Characters) MUST BE ENABLED FOR THE PLUGIN TO WORK CORRECTLY**
>
> **TShock version:** built for TShock 6.2.1 (Terraria 1.4.5.8).
>
> **An account is required to play in the arenas or in Global PvP** (`/register` and `/login`): the inventory backup is stored per account.

PvPterraUtils is an advanced PvP management, arena, and strict inventory control system for Terraria servers (TShock). Designed to create fair and balanced competitive experiences.

## ✨ Key Features

* **⚔️ Dynamic Arenas (FFA & Teams):** Support for "Free For All" modes and team battles (Red, Blue, Green, Yellow, Pink).
* **🛡️ PvP Region Management:** Allows you to designate regions with different PvP settings and characteristics, all configurable via the `.json` file.
* **🌐 Global PvP:** With `/pvpactive`, every player outside the arenas fights the others across the whole map. Arenas keep their own matches.
* **💰 Integrated Economy:** Charges an entry fee for the arenas (from the inventory and, if it is not enough, from the piggy bank) and grants configurable rewards per kill. In team matches, the winners get their entry fee back.
* **🔥 Killstreaks:** Match announcements for notable streaks (Triple, Penta, Unstoppable, Godlike).
* **👀 Smart Spectator Mode:** Spectate while waiting for a battle to end or by choice using the `/pvpteam spectator` command.
* **🔄 Tactical Re-entry (AllowBackOnDeath):** Configurable option to allow dead players to respawn and return directly to the ongoing battle.
* **🌍 Multi-language Support (i18n):** Translation of all messages and logs in **Spanish (es)**, **English (en)**, and **Brazilian Portuguese (pt)**.
* **📦 Custom Inventories:** Define exact amounts of ammo or consumables for the arena. When the match starts, the player's inventory is swapped for the kit, and their own is returned when they leave. If the server crashes, it is recovered on the next login.
* **🏆 Ranking:** Global and per-arena ranking (kills - deaths). Killing the same player again within 5 minutes gives no points or money, and from the fourth reward within 2 minutes each kill pays 25% less.
* **🏃 No escape:** Leaving the arena while in combat kills you, and disconnecting while in combat counts as dying to your last attacker (you are told when you come back).
* **⏱️ Exit grace period:** If you cross the arena border during a match, but not in combat, PvP, buffs and the kit stay on for 5 seconds (`PvPExitGracePeriod`). Come back in time and you are still in the match; if you get into combat outside and don't come back, it counts as fleeing. More than 50 tiles away from the arena (for example, after a teleport) you leave at once.
* **🔒 The kit stays in the arena:** While wearing the kit, players can't use the piggy bank or the other banks, chests, mannequins or item frames. Buying from an NPC with the coins in the piggy bank still works.

## 📜 Player Commands

| Command | Parameters | Permission | Description |
| :--- | :--- | :--- | :--- |
| `/pvp info` | None | `pvpterra.user` | Displays info about the current zone (mode, reward, remaining combat time). In-game only. |
| `/pvpranking` | `[region]` | `pvpterra.ranking` | Displays the Top 10 players (Global or by specific region). |
| `/pvpteam` | `<color/none/spectator> [player]`| `pvpterra.team` | Sets your team preference (red, blue, pink, etc.) for the next time you enter an arena. With a player name, sets theirs (requires `pvpterra.admin.team`); from the console the player is mandatory. |

## 🛠️ Admin Commands

*Each command works with the* `pvpterra.admin` *permission or with its own permission.*

| Command | Parameters | Own permission | Description |
| :--- | :--- | :--- | :--- |
| `/pvpactive` | `<t/f> [mode] [reward] [--forceteam / --ignoreteam]` | `pvpterra.admin.active` | Enables (`t`) or disables (`f`) Global PvP. Without a mode, FFA; without a reward, the `DefaultReward`. |
| `/pvpregion assign` | `[name] [mode] [reward?]` | `pvpterra.admin.region` | Converts an existing TShock region into a PvP Arena. If it already was an arena, only its mode and reward change. |
| `/pvpregion define` | `[name] [mode] [reward?]` | `pvpterra.admin.region` | Creates a new TShock region and defines it as a PvP Arena. |
| `/pvpregion redefine`| `[name] [mode] [reward]` | `pvpterra.admin.region` | Updates the rules (mode/reward) for an existing arena. |
| `/pvpregion remove` | `[name]` | `pvpterra.admin.region` | Removes PvP properties from a region (the physical region remains). |
| `/pvpregion delete` | `[name]` | `pvpterra.admin.region` | Completely destroys the region from the server and the plugin (also requires `tshock.admin.region`). |
| `/pvpregion set` | `[1/2]` | `pvpterra.admin.region` | Selection tool to create regions with `/pvpregion define`. |
| `/pvpreload` | None | `pvpterra.admin.reload` | Reloads `PvPterraConfig.json` (TShock's `/reload` does it too). |

> **Global PvP (`/pvpactive`):** affects players with an account who are outside the arenas, including those who join later. Entering an arena suspends Global PvP for that player until they leave it. It uses the global JSON options (kit, buffs, picking up and dropping items). The reward is per kill only: there is no entry fee. To change the mode, turn it off and on again.
>
> * `--forceteam`: Ignores player preferences and forces an even split across the teams required by the mode (in a 1vs3, one in four goes to the first team).
> * `--ignoreteam`: Allows players to keep the team chosen via `/pvpteam` during the global event, even if teams end up uneven.
> * No option: preferences are kept as long as they do not unbalance the teams.

> **`/pvpregion` during a match:** the change (also removing or deleting the arena) is postponed until the match ends, and you are told. In FFA, until nobody is fighting; meanwhile nobody new starts. The same happens if you remove the arena from the JSON file, or change its mode or reward there, and run `/reload`. If the server closes before that, the change is applied when it starts again.

> **Note:** Supported modes: `FFA` or 2 to 5 teams (`2vs2`, `3vs3vs4`, etc.). Supported rewards: a whole number and a coin, e.g. `50c` (50 copper), `50s` (50 silver), `1g` (1 gold), `1p` (1 platinum), or `none`. Anything else is rejected.

## 🔧 Configuration (PvPterraConfig.json)

The JSON file allows granular control over the global experience and individual regions. Use `/reload` (or `/pvpreload`) to apply changes without restarting the server.

* **The arena rules:** every option an arena sets is used as is; an option it does not set (the key is missing) takes the global value. Empty lists and `"none"` times count as "not set"; to disable the global restock in one arena, use `"0s"`. The global options are also the Global PvP ones.
* The file allows comments (`//`) and the plugin **does not rewrite it when loading**. It is only written when it is created and when `/pvpregion` changes an arena (comments are lost then).
* An unknown (misspelled) key or broken JSON is an error: it is reported in the console (and to whoever ran `/reload`), **the previous configuration stays in use** and the file is not touched until it loads correctly. Invalid values (a misspelled mode or reward, an unknown language) are corrected with a warning.
* Arenas created by `/pvpregion` only contain `Mode` and `PvPreward`; everything else is inherited.

```json
{
  "PvPdefaultLang": "es",          // Plugin language (es, en, pt).
  "DefaultReward": "none",         // Default reward (arenas without PvPreward and Global PvP).
  "AllowBackOnDeath": false,       // Re-entry: dead players return to the battle while it goes on.
  "DefaultPvPBuffs": [11, 12],     // Default buffs (arenas without PvPbuffs and Global PvP).
  "CleanBuffsOnEnter": true,       // Remove buffs when the fight starts, and on leaving for those who fought.
  "CombatTagDurationSeconds": 15,  // Time "in combat" after dealing or taking damage (flee penalty).
  "PvPExitGracePeriod": 5,         // Seconds to come back to the arena without leaving the match (0: you leave at once).
  "PvPHealthActive": false,        // Enforce a maximum health (with or without a kit).
  "PvPHealth": 400,                // Max health (rounded to multiples of 20).
  "PvPManaActive": false,          // Enforce a maximum mana (with or without a kit).
  "PvPMana": 200,                  // Max mana (rounded to multiples of 20).
  "PvPinventoryActive": false,     // Use a special inventory (kit) during the match.
  "PvPinventoryItems": [],         // Kit items (Format: "ID:Stack" or "ID").
  "PvPItemsRestore": "none",       // Item restock time (e.g., "10s", "1m", "1h").
  "PvPinventoryPotions": [],       // Kit potions.
  "PvPotionsRestore": "none",      // Potion restock time (e.g., "30s").
  "AllowPickUp": false,            // Pick up items (if false, the server blocks it; with a kit, the Encumbering Stone too).
  "AllowDrop": false,              // Drop items on the ground.
  "BlockedCommandsInPvP": ["pay"], // Commands that cannot be used in PvP (without the slash).

  "RegionConfigs": {               // Region-specific configurations.
    "test": {                      // Region name (case-sensitive).
      "Mode": "2vs2",              // Game mode for this arena.
      "PvPreward": "20s",          // Entry fee and kill reward for this arena.
      "AllowBackOnDeath": true,    // Optional: whatever is not set is inherited from the global value.
      "PvPbuffs": [],
      "PvPinventoryActive": true,
      "PvPItemsRestore": "0s"      // "0s": no restock in this arena even if the global value has one.
    }
  }
}
```
