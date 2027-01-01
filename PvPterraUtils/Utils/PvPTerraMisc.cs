using System;
using System.Collections.Generic;
using System.Globalization;
using TShockAPI;
using Terraria;

namespace PvPterraUtils.Utils
{

    /// <summary>
    /// Utilidades compartidas: el dinero (de texto a cobre y de cobre a iconos del chat), los modos
    /// de juego, los mensajes a un grupo de jugadores, y el PvP y el equipo de Terraria de un
    /// jugador.
    /// </summary>
    /// <remarks>
    /// El dinero se cuenta en cobre: 1 plata son 100 de cobre; 1 oro, 100 de plata, y 1
    /// platino, 100 de oro (1000000 de cobre).
    /// </remarks>
    public static class PvPTerraMisc
    {
        /// <summary>
        /// Colores de equipo en el orden en que se reparten: el primer equipo de un modo es Red, el
        /// segundo Blue, y así hasta cinco.
        /// </summary>
        public static readonly string[] TeamColors = { "Red", "Blue", "Green", "Yellow", "Pink" };

        /// <summary>
        /// Convierte un precio en cobre. Igual que <see cref="TryParseCoinString"/>, pero lo que no
        /// se entiende vale 0 (gratis).
        /// </summary>
        /// <param name="costString">Precio, como "50c", "20s", "5g", "1p" o "none".</param>
        /// <returns>La cantidad en cobre; 0 si no hay precio o no se entiende.</returns>
        public static int ParseCoinString(string costString)
        {
            return TryParseCoinString(costString, out int copper) ? copper : 0;
        }

        /// <summary>
        /// Lee un precio: un número entero sin signo seguido de la moneda, "c" (cobre), "s"
        /// (plata), "g" (oro) o "p" (platino), sin distinguir mayúsculas. "20s" son 2000 de cobre,
        /// y "5g", 50000. "none" (o vacío) es gratis.
        /// </summary>
        /// <remarks>
        /// Admite una sola moneda: "1g50s" no vale. Tampoco valen los números con signo, con
        /// decimales o sin moneda ("-5g", "1.5g", "10"), ni los que no caben en un int (más de
        /// unos 2147 platinos): así un precio mal escrito no se convierte en otro sin avisar.
        /// </remarks>
        /// <param name="text">Precio escrito.</param>
        /// <param name="copper">La cantidad en cobre; 0 si es gratis o no vale.</param>
        /// <returns><c>true</c> si el precio es válido (también "none").</returns>
        public static bool TryParseCoinString(string text, out int copper)
        {
            copper = 0;
            if (string.IsNullOrWhiteSpace(text)) return true;

            string s = text.Trim().ToLowerInvariant();
            if (s == "none") return true;
            if (s.Length < 2) return false;

            // La moneda es el último carácter: c = 1, s = 100, g = 10000 y p = 1000000 de cobre.
            long multiplier;
            switch (s[s.Length - 1])
            {
                case 'c': multiplier = 1; break;
                case 's': multiplier = 100; break;
                case 'g': multiplier = 10000; break;
                case 'p': multiplier = 1000000; break;
                default: return false;
            }

            // El número, solo con cifras: sin signo, sin espacios y sin decimales. Con más de 10
            // cifras no cabe en un int de ninguna forma.
            string number = s.Substring(0, s.Length - 1);
            if (number.Length == 0 || number.Length > 10) return false;
            foreach (char c in number)
            {
                if (c < '0' || c > '9') return false;
            }

            // Se calcula en long para detectar el desbordamiento antes de pasarlo a int.
            long value = long.Parse(number, CultureInfo.InvariantCulture) * multiplier;
            if (value > int.MaxValue) return false;

            copper = (int)value;
            return true;
        }

        /// <summary>
        /// Lee un tiempo de la configuración: "30s", "2m", "1h" o un número de segundos. "none"
        /// (o vacío) es sin tiempo.
        /// </summary>
        /// <param name="text">Tiempo escrito.</param>
        /// <param name="seconds">Los segundos; 0 con "none" o si no vale.</param>
        /// <returns><c>true</c> si el tiempo es válido (también "none").</returns>
        public static bool TryParseSeconds(string text, out int seconds)
        {
            seconds = 0;
            if (string.IsNullOrWhiteSpace(text)) return true;

            string s = text.Trim().ToLowerInvariant();
            if (s == "none") return true;

            // La unidad, si la hay, es la última letra: s, m o h.
            int multiplier = 1;
            char last = s[s.Length - 1];
            if (last == 's' || last == 'm' || last == 'h')
            {
                multiplier = last == 'h' ? 3600 : (last == 'm' ? 60 : 1);
                s = s.Substring(0, s.Length - 1);
            }

            if (!int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int value)) return false;
            long total = (long)value * multiplier;
            if (total > int.MaxValue) return false;

            seconds = (int)total;
            return true;
        }

        /// <summary>
        /// Convierte una cantidad de cobre en etiquetas de objeto del chat, una por moneda, de la
        /// mayor a la menor: 1050075 da "[i/s1:74] [i/s5:73] [i/s75:71]" (1 platino, 5 oro y 75
        /// cobre). En el chat, cada etiqueta se ve como el icono de la moneda con su cantidad.
        /// </summary>
        /// <param name="totalCopper">Cantidad en cobre.</param>
        /// <returns>Las etiquetas, separadas por espacios; "Nada", traducido, si la cantidad es 0
        /// o menos.</returns>
        public static string CopperToIconTag(long totalCopper)
        {
            if (totalCopper <= 0) return PvPTerrai18n.GetString("Misc_Nothing");

            // Reparto en monedas, de mayor a menor: 100 de cada una hacen una de la siguiente.
            long plat = totalCopper / 1000000;
            totalCopper %= 1000000;
            long gold = totalCopper / 10000;
            totalCopper %= 10000;
            long silver = totalCopper / 100;
            long copper = totalCopper % 100;

            var tags = new List<string>();

            // Una etiqueta por cada moneda que haya ([i/sN:ID]: el objeto ID con cantidad N), con
            // los IDs 74 platino, 73 oro, 72 plata y 71 cobre.
            if (plat > 0) tags.Add($"[i/s{plat}:74]");
            if (gold > 0) tags.Add($"[i/s{gold}:73]");
            if (silver > 0) tags.Add($"[i/s{silver}:72]");
            if (copper > 0) tags.Add($"[i/s{copper}:71]");

            return string.Join(" ", tags);
        }

        /// <summary>
        /// Escribe una cantidad de cobre como texto corto, con el formato de los precios: 1050075
        /// da "1p 5g 75c". Sirve para los textos flotantes y el registro, donde no hay iconos.
        /// </summary>
        /// <param name="totalCopper">Cantidad en cobre.</param>
        /// <returns>El texto; "0" si la cantidad es 0 o menos.</returns>
        public static string CopperToText(long totalCopper)
        {
            if (totalCopper <= 0) return "0";

            var parts = new List<string>();
            long plat = totalCopper / 1000000;
            long gold = totalCopper / 10000 % 100;
            long silver = totalCopper / 100 % 100;
            long copper = totalCopper % 100;
            if (plat > 0) parts.Add(plat + "p");
            if (gold > 0) parts.Add(gold + "g");
            if (silver > 0) parts.Add(silver + "s");
            if (copper > 0) parts.Add(copper + "c");
            return string.Join(" ", parts);
        }

        /// <summary>
        /// Si un objeto es una moneda: 71 cobre, 72 plata, 73 oro o 74 platino.
        /// </summary>
        /// <param name="itemType">Tipo del objeto.</param>
        /// <returns><c>true</c> si es una moneda.</returns>
        public static bool IsCoin(int itemType)
        {
            return itemType >= 71 && itemType <= 74;
        }

        /// <summary>
        /// Valor en cobre de un montón de monedas; 0 si el objeto no es una moneda.
        /// </summary>
        /// <param name="itemType">Tipo del objeto.</param>
        /// <param name="stack">Cantidad.</param>
        /// <returns>El valor en cobre.</returns>
        public static long CoinValue(int itemType, int stack)
        {
            switch (itemType)
            {
                case 71: return stack;
                case 72: return stack * 100L;
                case 73: return stack * 10000L;
                case 74: return stack * 1000000L;
                default: return 0;
            }
        }

        /// <summary>
        /// Lee un modo de juego: "FFA" (sin distinguir mayúsculas) o de 2 a 5 equipos con su cupo,
        /// separados por "vs" o "v", como "2vs2" o "3vs3vs4". Los espacios no cuentan ("2 VS 2"
        /// vale).
        /// </summary>
        /// <param name="mode">Modo escrito.</param>
        /// <param name="normalized">El modo escrito de forma canónica: "FFA" o "2vs2"; null si no
        /// vale.</param>
        /// <param name="teamSizes">El cupo de cada equipo, en orden; vacío en FFA.</param>
        /// <returns><c>true</c> si el modo es válido.</returns>
        public static bool TryParseMode(string mode, out string normalized, out List<int> teamSizes)
        {
            normalized = null;
            teamSizes = new List<int>();
            if (string.IsNullOrWhiteSpace(mode)) return false;

            string m = mode.Trim().ToLowerInvariant().Replace(" ", "");
            if (m == "ffa")
            {
                normalized = "FFA";
                return true;
            }

            // Separador: "vs" o, si no aparece, "v".
            string separator = m.Contains("vs") ? "vs" : (m.Contains("v") ? "v" : null);
            if (separator == null) return false;

            // De 2 a 5 equipos (hay cinco colores), cada uno con un cupo de 1 a 255.
            string[] parts = m.Split(new[] { separator }, StringSplitOptions.None);
            if (parts.Length < 2 || parts.Length > TeamColors.Length) return false;

            foreach (string part in parts)
            {
                if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int size)
                    || size < 1 || size > 255)
                {
                    teamSizes.Clear();
                    return false;
                }
                teamSizes.Add(size);
            }

            normalized = string.Join("vs", teamSizes);
            return true;
        }

        /// <summary>
        /// El cupo de cada equipo de un modo: "1vs2vs3" da [1, 2, 3]. Vacío en FFA y en un modo que
        /// no se puede leer, que se juega como FFA.
        /// </summary>
        /// <param name="mode">Modo de juego.</param>
        /// <returns>Los cupos, en orden.</returns>
        public static List<int> ParseTeamSizes(string mode)
        {
            TryParseMode(mode, out _, out List<int> sizes);
            return sizes;
        }

        /// <summary>
        /// Escapa el texto que va dentro de una etiqueta del chat ([c/...:texto]): un ']' la
        /// cerraría antes de tiempo, así que se escribe como "\]", que el chat muestra como ']'.
        /// </summary>
        /// <param name="text">Texto, como un nombre de jugador.</param>
        /// <returns>El texto, listo para ir dentro de la etiqueta.</returns>
        public static string EscapeChatTag(string text)
        {
            return string.IsNullOrEmpty(text) ? text : text.Replace("]", "\\]");
        }

        /// <summary>
        /// Envía un mensaje a los jugadores conectados que están en una región de TShock, según
        /// la región que el plugin tiene apuntada para cada uno (CurrentRegion). En una arena son
        /// los que luchan, los de la sala de espera y los espectadores.
        /// </summary>
        /// <param name="regionName">Nombre de la región, tal cual (distingue mayúsculas).</param>
        /// <param name="message">Mensaje, ya traducido.</param>
        /// <param name="r">Componente rojo del color del mensaje.</param>
        /// <param name="g">Componente verde.</param>
        /// <param name="b">Componente azul. Por defecto, los tres valen 255: blanco.</param>
        public static void BroadcastToRegion(string regionName, string message, byte r = 255, byte g = 255, byte b = 255)
        {
            foreach (var pvpPlayer in PvPterraCore.PvPPlayers)
            {
                // Un jugador que se ha ido sigue en PvPPlayers hasta que otro ocupa su hueco; como
                // ya no tiene TSPlayer, se salta.
                if (pvpPlayer != null && pvpPlayer.TSPlayer != null && !pvpPlayer.IsInGlobalPvP
                    && pvpPlayer.CurrentRegion == regionName)
                {
                    pvpPlayer.TSPlayer.SendMessage(message, r, g, b);
                }
            }
        }

        /// <summary>
        /// Envía un mensaje a todos los que juegan en el PvP Global.
        /// </summary>
        /// <param name="message">Mensaje, ya traducido.</param>
        /// <param name="r">Componente rojo del color del mensaje.</param>
        /// <param name="g">Componente verde.</param>
        /// <param name="b">Componente azul.</param>
        public static void BroadcastToGlobal(string message, byte r = 255, byte g = 255, byte b = 255)
        {
            foreach (var pvpPlayer in PvPterraCore.PvPPlayers)
            {
                if (pvpPlayer != null && pvpPlayer.TSPlayer != null && pvpPlayer.IsInGlobalPvP)
                {
                    pvpPlayer.TSPlayer.SendMessage(message, r, g, b);
                }
            }
        }

        /// <summary>
        /// Pone el PvP (las espadas cruzadas) y el equipo de Terraria de un jugador, en el
        /// servidor y en los clientes: TogglePvp (30) y PlayerTeam (45) van a todos, también al
        /// propio jugador, que los aplica a su personaje.
        /// </summary>
        /// <remarks>
        /// No salen los avisos del chat de Terraria de PvP activado o de cambio de equipo: el
        /// servidor solo los envía cuando el cambio lo pide un cliente.
        /// </remarks>
        /// <param name="player">Jugador; si es null o su personaje no está activo, no se hace
        /// nada.</param>
        /// <param name="isHostile">PvP encendido o apagado.</param>
        /// <param name="teamName">Nombre del equipo, como en <see cref="GetTeamIdFromName"/>;
        /// cualquier otro valor, como "None", lo deja sin equipo.</param>
        public static void SyncPvPState(TSPlayer player, bool isHostile, string teamName)
        {
            if (player == null || !player.Active) return;

            // 1. PvP: hostile en el servidor y TogglePvp (30) a todos los clientes.
            player.TPlayer.hostile = isHostile;
            NetMessage.SendData((int)PacketTypes.TogglePvp, -1, -1, null, player.Index);

            // 2. Equipo de Terraria, que decide el color y quién puede herir a quién: en PvP, los
            // del mismo equipo no se hacen daño. El 0 es sin equipo (blanco): puede herir a
            // cualquiera, y cualquiera puede herirlo.
            player.TPlayer.team = GetTeamIdFromName(teamName);
            NetMessage.SendData((int)PacketTypes.PlayerTeam, -1, -1, null, player.Index);
        }

        /// <summary>
        /// Traduce un nombre de equipo al número que usa Terraria: "Red" 1, "Green" 2, "Blue" 3,
        /// "Yellow" 4 y "Pink" 5, sin distinguir mayúsculas.
        /// </summary>
        /// <param name="teamName">Nombre del equipo, como el de PvPPlayer.Team.</param>
        /// <returns>De 1 a 5, o 0 (sin equipo) con cualquier otro valor: null, "None" (el
        /// FFA)...</returns>
        public static int GetTeamIdFromName(string teamName)
        {
            switch (teamName?.ToLowerInvariant())
            {
                case "red": return 1;
                case "green": return 2;
                case "blue": return 3;
                case "yellow": return 4;
                case "pink": return 5;
                default: return 0;
            }
        }
    }
}