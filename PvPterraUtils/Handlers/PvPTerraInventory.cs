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
    /// Lo último que el plugin le ha mandado a un jugador en un hueco.
    /// </summary>
    public class SentSlot
    {
        /// <summary>El valor que vale.</summary>
        public NetItem Value;
        /// <summary>Los que mandó justo antes y aún pueden volver en una respuesta atrasada.</summary>
        public readonly List<StaleValue> Stale = new List<StaleValue>();
    }

    /// <summary>
    /// Un valor de un hueco que ya no vale.
    /// </summary>
    public class StaleValue
    {
        /// <summary>El valor.</summary>
        public NetItem Value;
        /// <summary>Hasta cuándo puede llegar todavía (en UTC).</summary>
        public DateTime Until;
    }

    /// <summary>
    /// Inventarios de las arenas: cobro de la entrada, cambio del inventario por el kit o por el
    /// de espectador, devolución del original (también al iniciar sesión, si quedó una copia en
    /// disco) y reabastecimiento del kit durante la partida.
    /// </summary>
    /// <remarks>
    /// El original se guarda en <see cref="PvPPlayer.OriginalInventory"/>, con el reparto de
    /// índices descrito allí, y en disco (<see cref="PersistState"/>). Cambiar un hueco es
    /// cambiarlo en el servidor y enviar el paquete PlayerSlot (5); con SSC el cliente aplica
    /// esos cambios a su propio inventario, y sin SSC, en general, los descarta: por eso el
    /// plugin exige SSC.
    /// </remarks>
    public class PvPTerraInventory
    {
        // Cobro de la entrada.

        /// <summary>
        /// Cuenta el dinero del jugador, en cobre: el de la mochila y las ranuras de monedas
        /// (0-53) y el de la hucha.
        /// </summary>
        /// <param name="player">Jugador.</param>
        /// <param name="inventoryCopper">Dinero de la mochila y las ranuras de monedas.</param>
        /// <param name="bankCopper">Dinero de la hucha.</param>
        private static void CountCoins(TSPlayer player, out long inventoryCopper, out long bankCopper)
        {
            inventoryCopper = 0;
            bankCopper = 0;

            var inventory = player.TPlayer.inventory;
            for (int i = 0; i < 54; i++)
            {
                var item = inventory[i];
                if (item != null) inventoryCopper += PvPTerraMisc.CoinValue(item.type, item.stack);
            }

            var bank = player.TPlayer.bank?.item;
            if (bank == null) return;
            for (int i = 0; i < bank.Length; i++)
            {
                var item = bank[i];
                if (item != null) bankCopper += PvPTerraMisc.CoinValue(item.type, item.stack);
            }
        }

        /// <summary>
        /// Comprueba, sin quitar nada, si el jugador puede pagar la entrada con el dinero de la
        /// mochila y de la hucha.
        /// </summary>
        /// <param name="player">Jugador.</param>
        /// <param name="cost">Precio en cobre; 0 o menos es gratis.</param>
        /// <returns><c>true</c> si le llega o no hay nada que pagar; <c>false</c> si no le llega
        /// o el jugador no existe.</returns>
        public static bool HasEnoughEscrow(TSPlayer player, int cost)
        {
            if (player == null || player.TPlayer == null) return false;
            if (cost <= 0) return true;

            CountCoins(player, out long inventoryCopper, out long bankCopper);
            return inventoryCopper + bankCopper >= cost;
        }

        /// <summary>
        /// Cobra la entrada de una arena: primero con el dinero de la mochila y las ranuras de
        /// monedas, y lo que falte, de la hucha. El cambio se le devuelve con el mínimo de
        /// monedas, en el mismo sitio de donde salió.
        /// </summary>
        /// <param name="player">Jugador al que se cobra.</param>
        /// <param name="cost">Precio en cobre; 0 o menos es gratis.</param>
        /// <returns><c>true</c> si ha pagado o no había nada que pagar; <c>false</c> si no le
        /// llega o el jugador no existe, y entonces no se le quita nada.</returns>
        public static bool TryTakeEscrow(TSPlayer player, int cost)
        {
            if (player == null || player.TPlayer == null) return false;
            if (cost <= 0) return true;

            CountCoins(player, out long inventoryCopper, out long bankCopper);
            if (inventoryCopper + bankCopper < cost) return false;

            long fromInventory = Math.Min(inventoryCopper, cost);
            long fromBank = cost - fromInventory;

            // 1. Mochila: se quitan todas las monedas (0-53) y el cambio vuelve a las ranuras de
            // monedas (50-53).
            if (fromInventory > 0)
            {
                var inventory = player.TPlayer.inventory;
                for (int i = 0; i < 54; i++)
                {
                    if (inventory[i] != null && PvPTerraMisc.IsCoin(inventory[i].type))
                    {
                        inventory[i] = new Item();
                        SendSlot(player, i);
                    }
                }
                InjectCoins(player, (int)(inventoryCopper - fromInventory));
            }

            // 2. Hucha: se quitan todas sus monedas y el cambio vuelve a los huecos que han quedado
            // libres. Si no caben (la hucha estaba llena), lo que sobra va a las ranuras de
            // monedas.
            if (fromBank > 0)
            {
                var bank = player.TPlayer.bank.item;
                var freeSlots = new Queue<int>();
                var changed = new HashSet<int>();
                for (int i = 0; i < bank.Length; i++)
                {
                    if (bank[i] != null && PvPTerraMisc.IsCoin(bank[i].type))
                    {
                        bank[i] = new Item();
                        changed.Add(i);
                        freeSlots.Enqueue(i);
                    }
                }
                for (int i = 0; i < bank.Length; i++)
                {
                    if ((bank[i] == null || bank[i].type == 0) && !freeSlots.Contains(i)) freeSlots.Enqueue(i);
                }

                long leftover = 0;
                foreach (var (coinType, stack) in SplitCoins(bankCopper - fromBank))
                {
                    if (freeSlots.Count == 0)
                    {
                        leftover += PvPTerraMisc.CoinValue(coinType, stack);
                        continue;
                    }
                    int slot = freeSlots.Dequeue();
                    bank[slot] = NewCoinStack(coinType, stack);
                    changed.Add(slot);
                }
                if (leftover > 0) InjectCoins(player, (int)leftover);

                // Cada hueco va una sola vez, con su valor final (ver SendInventory).
                foreach (int slot in changed) SendSlot(player, PlayerItemSlotID.Bank1_0 + slot);
            }

            return true;
        }

        /// <summary>
        /// Reparte una cantidad en monedas, de mayor a menor: platino, oro, plata y cobre, solo las
        /// que salen.
        /// </summary>
        /// <param name="copper">Cantidad en cobre.</param>
        /// <returns>Pares de tipo de moneda y cantidad.</returns>
        private static List<(int Type, int Stack)> SplitCoins(long copper)
        {
            var coins = new List<(int Type, int Stack)>();
            if (copper <= 0) return coins;

            long plat = copper / 1000000;
            copper %= 1000000;
            long gold = copper / 10000;
            copper %= 10000;
            long silver = copper / 100;
            copper %= 100;

            if (plat > 0) coins.Add((74, (int)plat));
            if (gold > 0) coins.Add((73, (int)gold));
            if (silver > 0) coins.Add((72, (int)silver));
            if (copper > 0) coins.Add((71, (int)copper));
            return coins;
        }

        /// <summary>
        /// Crea un montón de monedas.
        /// </summary>
        private static Item NewCoinStack(int coinType, int stack)
        {
            var item = new Item();
            item.SetDefaults(coinType);
            item.stack = stack;
            return item;
        }

        /// <summary>
        /// Envía un hueco del inventario del jugador (índice de red) a todos los clientes.
        /// </summary>
        /// <remarks>
        /// Apunta lo que manda: si el hueco cambia otra vez antes de que el cliente conteste (le
        /// devuelve lo suyo y le da el kit en el mismo momento), su respuesta a lo primero llegará
        /// con el kit ya puesto, y hay que reconocerla (<see cref="IsStaleEcho"/>).
        /// </remarks>
        private static void SendSlot(TSPlayer player, int netSlot)
        {
            var pvpPlayer = PvPterraCore.PvPPlayers[player.Index];
            if (pvpPlayer != null)
            {
                var value = Snapshot(PvPTerraCombat.ServerItem(player, (short)netSlot));
                if (!pvpPlayer.SentSlots.TryGetValue(netSlot, out var sent))
                {
                    pvpPlayer.SentSlots[netSlot] = new SentSlot { Value = value };
                }
                else if (!IsSame(sent.Value, value.NetId, value.Stack, value.PrefixId))
                {
                    sent.Stale.Add(new StaleValue { Value = sent.Value, Until = DateTime.UtcNow.AddSeconds(3) });
                    sent.Value = value;
                }
            }
            NetMessage.SendData((int)PacketTypes.PlayerSlot, -1, -1, null, player.Index, netSlot);
        }

        /// <summary>
        /// El cliente ha devuelto un hueco con lo que tiene el servidor. Si era uno con valores
        /// viejos pendientes, ya ha recibido el nuevo, y los de los demás huecos estarán llegando
        /// con él: dejan de esperarse enseguida.
        /// </summary>
        /// <param name="pvpPlayer">El jugador.</param>
        /// <param name="netSlot">Hueco de red.</param>
        public static void OnSlotEcho(PvPPlayer pvpPlayer, int netSlot)
        {
            if (!pvpPlayer.SentSlots.TryGetValue(netSlot, out var echoed) || echoed.Stale.Count == 0) return;
            echoed.Stale.Clear();

            DateTime soon = DateTime.UtcNow.AddMilliseconds(300);
            foreach (var stale in pvpPlayer.SentSlots.Values.SelectMany(s => s.Stale))
            {
                if (stale.Until > soon) stale.Until = soon;
            }
        }

        /// <summary>
        /// Si lo que llega en un hueco es la respuesta del cliente a algo que el plugin le mandó
        /// antes y ya ha cambiado. Darla por buena le dejaría con lo suyo en vez del kit, o con el
        /// kit en vez de lo suyo.
        /// </summary>
        /// <param name="pvpPlayer">El jugador.</param>
        /// <param name="netSlot">Hueco de red.</param>
        /// <param name="netId">Tipo que trae.</param>
        /// <param name="stack">Cantidad que trae.</param>
        /// <param name="prefix">Prefijo que trae.</param>
        /// <returns><c>true</c> si es una respuesta atrasada: no se debe aplicar.</returns>
        public static bool IsStaleEcho(PvPPlayer pvpPlayer, int netSlot, int netId, int stack, byte prefix)
        {
            if (!pvpPlayer.SentSlots.TryGetValue(netSlot, out var sent) || sent.Stale.Count == 0) return false;

            DateTime now = DateTime.UtcNow;
            sent.Stale.RemoveAll(s => now >= s.Until);
            return sent.Stale.Any(s => IsSame(s.Value, netId, stack, prefix));
        }

        /// <summary>
        /// Si un objeto apuntado es el mismo que otro, o los dos son un hueco vacío.
        /// </summary>
        private static bool IsSame(NetItem item, int netId, int stack, byte prefix)
        {
            return item.NetId == netId && (netId == 0 || (item.Stack == stack && item.PrefixId == prefix));
        }

        // Cambio de inventario.

        /// <summary>
        /// Guarda lo que la arena le va a cambiar al jugador: la vida y el maná máximos y, si se
        /// pide, el inventario. Lo que ya estaba guardado no se vuelve a guardar: entonces lo que
        /// lleva puesto es de la arena, y pisaría lo suyo.
        /// </summary>
        /// <remarks>
        /// El inventario va a <see cref="PvPPlayer.OriginalInventory"/>: la mochila, las monedas,
        /// la munición y el cursor (0-58), la papelera (99), la armadura y los accesorios (100-109)
        /// y el equipo misceláneo (120-124), con la marca de favorito. La vanidad y los tintes no
        /// se tocan.
        /// </remarks>
        /// <param name="pvpPlayer">Jugador.</param>
        /// <param name="withInventory">Guardar también el inventario.</param>
        private static void SaveOriginals(PvPPlayer pvpPlayer, bool withInventory)
        {
            var player = pvpPlayer.TSPlayer.TPlayer;

            // La vida también hace de marca: mayor que 0 significa que hay algo que devolverle.
            if (pvpPlayer.OriginalStatLifeMax <= 0)
            {
                pvpPlayer.OriginalStatLifeMax = player.statLifeMax;
                pvpPlayer.OriginalStatManaMax = player.statManaMax;
            }

            if (!withInventory || pvpPlayer.HasSavedInventory) return;
            pvpPlayer.HasSavedInventory = true;
            var saved = pvpPlayer.OriginalInventory;

            for (int i = 0; i < 59; i++)
                saved[i] = Snapshot(player.inventory[i]);

            saved[99] = Snapshot(player.trashItem);

            for (int i = 0; i <= 9; i++)
                saved[100 + i] = Snapshot(player.armor[i]);

            for (int i = 0; i <= 4; i++)
                saved[120 + i] = Snapshot(player.miscEquips[i]);

            // Los buffs ya no se guardan: lo que hubiera en 200-243 de un guardado antiguo se
            // borra, para que nadie lo tome por datos de ahora.
            for (int i = 200; i < 244 && i < saved.Length; i++)
                saved[i] = new NetItem();
        }

        /// <summary>
        /// Vacía en el servidor los huecos que guarda <see cref="SaveOriginals"/>. No los envía:
        /// eso lo hace <see cref="SendInventory"/> cuando ya están puestos los objetos nuevos.
        /// </summary>
        private static void ClearInventory(Player player)
        {
            for (int i = 0; i < 59; i++) player.inventory[i] = new Item();
            player.trashItem = new Item();
            for (int i = 0; i <= 9; i++) player.armor[i] = new Item();
            for (int i = 0; i <= 4; i++) player.miscEquips[i] = new Item();
        }

        /// <summary>
        /// Envía de una vez los huecos que cambia la arena: mochila, monedas, munición, cursor,
        /// papelera, armadura, accesorios y equipo misceláneo.
        /// </summary>
        /// <remarks>
        /// Cada hueco va una sola vez, con su valor final. El cliente devuelve los huecos que le
        /// cambian: si recibiera primero uno vacío y luego el definitivo, con mala conexión
        /// devolvería también el vacío.
        /// </remarks>
        private static void SendInventory(TSPlayer player)
        {
            for (int i = 0; i < 59; i++) SendSlot(player, i);
            SendSlot(player, PlayerItemSlotID.TrashItem);
            for (int i = 0; i <= 9; i++) SendSlot(player, PlayerItemSlotID.Armor0 + i);
            for (int i = 0; i <= 4; i++) SendSlot(player, PlayerItemSlotID.Misc0 + i);
        }

        /// <summary>
        /// Copia de un objeto para guardarla: tipo, cantidad, prefijo y marca de favorito.
        /// </summary>
        private static NetItem Snapshot(Item item)
        {
            return (item != null && item.type != 0) ? new NetItem(item) : new NetItem();
        }

        /// <summary>
        /// El objeto guardado, listo para ponerlo en un hueco; un hueco vacío si no hay nada.
        /// </summary>
        private static Item FromSnapshot(NetItem saved)
        {
            return saved.NetId != 0 ? saved.ToItem() : new Item();
        }

        /// <summary>
        /// Prepara al jugador al empezar la partida (o al entrar en el PvP Global): le pone la vida
        /// y el maná de las reglas y, si hay kit, le cambia el inventario por él. Guarda antes lo
        /// que le cambia, en memoria y en disco. Sin nada que cambiar, solo actualiza la copia del
        /// disco.
        /// </summary>
        /// <remarks>
        /// Se llama después de cobrar la entrada, para que el dinero apostado no quede en la
        /// copia. Sin AllowPickUp, pone además la Encumbering Stone en el hueco 40, que se deja
        /// libre al repartir el kit.
        /// </remarks>
        /// <param name="pvpPlayer">Jugador.</param>
        /// <param name="rules">Reglas de la arena o del PvP Global.</param>
        public static void ApplyPvPInventory(PvPPlayer pvpPlayer, ArenaRules rules)
        {
            var tsPlayer = pvpPlayer.TSPlayer;

            // 1. Lo suyo, a la copia.
            bool changesStats = rules.HealthActive || rules.ManaActive;
            if (rules.KitActive || changesStats) SaveOriginals(pvpPlayer, rules.KitActive);

            // 2. Vida máxima de la arena: entre 1 y 500, redondeada hacia arriba a un múltiplo de
            // 20 (queda entre 20 y 500). Empieza con la vida llena.
            if (rules.HealthActive)
            {
                int rawHealth = Math.Clamp(rules.Health, 1, 500);
                int roundedHealth = ((rawHealth + 19) / 20) * 20;
                tsPlayer.TPlayer.statLifeMax = roundedHealth;
                tsPlayer.TPlayer.statLife = roundedHealth;
            }

            // 3. Maná máximo de la arena: entre 1 y 200, redondeado igual (de 20 a 200), y lleno.
            if (rules.ManaActive)
            {
                int rawMana = Math.Clamp(rules.Mana, 1, 200);
                int roundedMana = ((rawMana + 19) / 20) * 20;
                tsPlayer.TPlayer.statManaMax = roundedMana;
                tsPlayer.TPlayer.statMana = roundedMana;
            }

            // 4. Se envían al cliente: PlayerHp (16) lleva la vida y la vida máxima, y PlayerMana
            // (42), el maná y el maná máximo. Con SSC el cliente los acepta para su propio jugador.
            if (changesStats)
            {
                NetMessage.SendData((int)PacketTypes.PlayerHp, -1, -1, null, tsPlayer.Index);
                NetMessage.SendData((int)PacketTypes.PlayerMana, -1, -1, null, tsPlayer.Index);
            }

            // 5. Copia en disco, por si el servidor se cae. Sin kit, el inventario no se toca.
            PersistState(pvpPlayer);
            if (!rules.KitActive) return;

            // 6. Inventario vacío y objetos del kit, de izquierda a derecha desde el hueco 0. Las
            // entradas que no se pueden leer se saltan sin gastar hueco. Si va la piedra, el hueco
            // 40 se deja libre.
            ClearInventory(tsPlayer.TPlayer);
            bool giveStone = !rules.AllowPickUp;
            int currentSlot = 0;
            foreach (string itemData in rules.KitItems ?? new List<string>())
            {
                if (giveStone && currentSlot == 40) currentSlot++;
                if (currentSlot > 49) break;

                ParseItemData(itemData, out int itemId, out int stack);
                if (itemId <= 0) continue;

                tsPlayer.TPlayer.inventory[currentSlot] = NewKitItem(itemId, stack);
                currentSlot++;
            }

            // 7. Pociones del kit, de derecha a izquierda desde el hueco 49, en el siguiente hueco
            // libre (saltando los ocupados y el de la piedra). Sin hueco, no se dan más.
            int potionSlot = 49;
            foreach (string potionData in rules.KitPotions ?? new List<string>())
            {
                ParseItemData(potionData, out int potionId, out int stack);
                if (potionId <= 0) continue;

                while (potionSlot >= 0 &&
                       (tsPlayer.TPlayer.inventory[potionSlot].type != 0 || (giveStone && potionSlot == 40)))
                    potionSlot--;
                if (potionSlot < 0) break;

                tsPlayer.TPlayer.inventory[potionSlot] = NewKitItem(potionId, stack);
                potionSlot--;
            }

            // 8. Sin AllowPickUp, la Encumbering Stone (4346) en el hueco 40, el primero de la
            // última fila: mientras la lleva en la mochila, el cliente no recoge objetos del suelo,
            // salvo los de ItemID.Sets.IgnoresEncumberingStone (corazones, estrellas de maná,
            // nébulas...).
            if (giveStone)
            {
                tsPlayer.TPlayer.inventory[40] = NewKitItem(4346, 1);
                tsPlayer.SendInfoMessage(PvPTerrai18n.GetString("Inv_StoneEquipped"));
            }

            PvPTerraStorage.Lock(pvpPlayer);
            SendInventory(tsPlayer);
        }

        /// <summary>
        /// Crea un objeto del kit: la cantidad pedida si está entre 1 y el máximo del objeto; si
        /// no, el máximo.
        /// </summary>
        private static Item NewKitItem(int itemId, int stack)
        {
            var item = new Item();
            item.SetDefaults(itemId);
            item.stack = (stack > 0 && stack <= item.maxStack) ? stack : item.maxStack;
            return item;
        }

        /// <summary>
        /// Cambia el inventario por el de espectador: guarda el suyo en memoria y en disco, lo
        /// vacía y le da solo la Scrying Orb (5644). Si llevaba el kit, el suyo ya está guardado:
        /// solo pierde el kit.
        /// </summary>
        /// <remarks>
        /// No cambia la vida ni el maná. Se llama al entrar como espectador y, tras morir en una
        /// partida por equipos sin AllowBackOnDeath, al revivir.
        /// </remarks>
        /// <param name="pvpPlayer">Jugador.</param>
        public static void ApplySpectatorInventory(PvPPlayer pvpPlayer)
        {
            var tsPlayer = pvpPlayer.TSPlayer;

            // 1. Lo suyo, a la copia y a disco. La vida y el maná no se cambian, pero se guardan,
            // porque la vida hace de marca.
            SaveOriginals(pvpPlayer, withInventory: true);
            PersistState(pvpPlayer);

            // 2. Inventario vacío, con la Scrying Orb (5644) en el hueco 0.
            ClearInventory(tsPlayer.TPlayer);
            tsPlayer.TPlayer.inventory[0] = NewKitItem(5644, 1);
            PvPTerraStorage.Lock(pvpPlayer);
            SendInventory(tsPlayer);
        }

        /// <summary>
        /// Guarda en disco lo que hay que devolverle al jugador si se desconecta o el servidor se
        /// cierra: su inventario original y su vida y maná máximos (si se le cambiaron), las
        /// monedas pendientes y la entrada de una partida por equipos sin terminar. Si no queda
        /// nada de eso, borra la copia.
        /// </summary>
        /// <remarks>
        /// Se llama cada vez que alguna de esas cosas cambia. Si el jugador ya no está (su TSPlayer
        /// es null) o no tiene cuenta, no hace nada.
        /// </remarks>
        /// <param name="pvpPlayer">Jugador.</param>
        public static void PersistState(PvPPlayer pvpPlayer)
        {
            var account = pvpPlayer?.TSPlayer?.Account;
            if (account == null) return;

            if (pvpPlayer.OriginalStatLifeMax <= 0 && pvpPlayer.EscrowPaid <= 0 && pvpPlayer.PendingCoinReward <= 0)
            {
                PvPTerraJson.DeleteInventoryBackup(account);
                return;
            }

            bool hasInventory = pvpPlayer.HasSavedInventory;
            PvPTerraJson.SaveInventoryBackup(account, new InventoryBackup
            {
                HasInventory = hasInventory,
                Items = hasInventory ? pvpPlayer.OriginalInventory : null,
                OriginalLife = pvpPlayer.OriginalStatLifeMax,
                OriginalMana = pvpPlayer.OriginalStatManaMax,
                PendingCoins = pvpPlayer.PendingCoinReward,
                EscrowPaid = pvpPlayer.EscrowPaid
            });
        }

        /// <summary>
        /// Al iniciar sesión, devuelve lo que quedó en la copia del disco: el inventario original
        /// y la vida y el maná (el jugador se desconectó con los de la arena puestos, o el servidor
        /// se cerró durante la partida), las monedas pendientes y, si la partida por equipos no
        /// llegó a terminar, la entrada que pagó.
        /// </summary>
        /// <remarks>
        /// Se llama desde <c>PvPterraCore.OnPlayerLogin</c>, cuando el jugador ya está en el
        /// mundo y TShock ha aplicado el personaje guardado en el SSC (que puede ser el kit).
        /// </remarks>
        /// <param name="tsPlayer">Jugador que acaba de iniciar sesión.</param>
        public static void CheckAndRecoverInventoryOnLogin(TSPlayer tsPlayer)
        {
            if (tsPlayer == null || !tsPlayer.IsLoggedIn || tsPlayer.Account == null) return;
            var pvpPlayer = PvPterraCore.PvPPlayers[tsPlayer.Index];
            if (pvpPlayer == null) return;

            var backup = PvPTerraJson.LoadInventoryBackup(tsPlayer.Account, out bool unreadable);
            if (unreadable)
            {
                tsPlayer.SendErrorMessage(PvPTerrai18n.GetString("Inv_RecoverFailed"));
                return;
            }
            if (backup == null) return;

            int refund = Math.Max(0, backup.EscrowPaid);
            pvpPlayer.PendingCoinReward += Math.Max(0, backup.PendingCoins);
            pvpPlayer.EscrowPaid = 0;

            if (backup.HasInventory || backup.OriginalLife > 0)
            {
                // Vida y maná máximos originales, desde la copia; si no los trae (valen 0), los
                // actuales. Así queda puesta la marca que RestoreOriginalInventory necesita.
                pvpPlayer.OriginalStatLifeMax = backup.OriginalLife > 0 ? backup.OriginalLife : tsPlayer.TPlayer.statLifeMax;
                pvpPlayer.OriginalStatManaMax = backup.OriginalMana > 0 ? backup.OriginalMana : tsPlayer.TPlayer.statManaMax;

                // La copia del disco, si trae inventario (en una arena sin kit no lo trae), pasa a
                // ser el guardado, con el tamaño de siempre aunque sea de una versión con menos
                // huecos.
                if (backup.HasInventory)
                {
                    var items = new NetItem[NetItem.MaxInventory];
                    Array.Copy(backup.Items, items, Math.Min(backup.Items.Length, items.Length));
                    pvpPlayer.OriginalInventory = items;
                    pvpPlayer.HasSavedInventory = true;
                }

                // Devuelve lo guardado, paga lo pendiente, guarda el SSC y borra la copia.
                if (RestoreOriginalInventory(pvpPlayer))
                    tsPlayer.SendSuccessMessage(PvPTerrai18n.GetString("Inv_RecoverSuccess"));
            }
            else
            {
                // Solo había dinero: se paga y se borra la copia.
                PayPendingCoins(pvpPlayer);
                PersistState(pvpPlayer);
            }

            // La entrada de una partida que no terminó (el servidor se cerró o se cayó).
            if (refund > 0)
            {
                InjectCoins(tsPlayer, refund);
                tsPlayer.SendSuccessMessage(PvPTerrai18n.GetString("Inv_EscrowRefunded",
                    PvPTerraMisc.CopperToIconTag(refund)));
            }

            if (Main.ServerSideCharacter) tsPlayer.SaveServerCharacter();
        }

        /// <summary>
        /// Devuelve lo que guardó <see cref="SaveOriginals"/>: la vida y el maná máximos y, si la
        /// arena le cambió el inventario, la mochila, las monedas, la munición, el cursor, la
        /// papelera, la armadura, los accesorios y el equipo misceláneo. Después paga las monedas
        /// pendientes, guarda el personaje en el SSC y borra la copia del disco.
        /// </summary>
        /// <remarks>
        /// No hace nada si no hay nada guardado (<see cref="PvPPlayer.OriginalStatLifeMax"/> en 0),
        /// por ejemplo en una arena sin kit ni vida propias. Los buffs no se tocan: ni se guardaron
        /// ni se devuelven. No avisa al jugador de la devolución: lo hace quien llama, con el aviso
        /// que corresponde a cada caso.
        /// </remarks>
        /// <param name="pvpPlayer">Jugador.</param>
        /// <returns><c>true</c> si ha devuelto el inventario; <c>false</c> si no había nada que
        /// devolver o solo eran la vida y el maná.</returns>
        public static bool RestoreOriginalInventory(PvPPlayer pvpPlayer)
        {
            var tsPlayer = pvpPlayer?.TSPlayer;
            if (tsPlayer == null || pvpPlayer.OriginalStatLifeMax <= 0) return false;

            var backup = pvpPlayer.OriginalInventory;
            bool hadInventory = pvpPlayer.HasSavedInventory;
            if (hadInventory && (backup == null || backup.Length < 125)) return false;

            var player = tsPlayer.TPlayer;

            // 0. Si acaba de mover monedas a un banco, se decide ahora, con el kit aún puesto.
            PvPTerraStorage.SettleCoins(pvpPlayer);

            // 1. Vida y maná máximos originales; la vida y el maná actuales no se tocan.
            player.statLifeMax = pvpPlayer.OriginalStatLifeMax;
            player.statManaMax = pvpPlayer.OriginalStatManaMax;
            NetMessage.SendData((int)PacketTypes.PlayerHp, -1, -1, null, tsPlayer.Index);
            NetMessage.SendData((int)PacketTypes.PlayerMana, -1, -1, null, tsPlayer.Index);

            // 2. Mochila, monedas, munición y cursor (0-58), papelera (99), armadura y accesorios
            // (100-109) y equipo misceláneo (120-124). Se envían más abajo, ya con las monedas.
            if (hadInventory)
            {
                for (int i = 0; i < 59; i++) player.inventory[i] = FromSnapshot(backup[i]);
                player.trashItem = FromSnapshot(backup[99]);
                for (int i = 0; i < 10; i++) player.armor[i] = FromSnapshot(backup[100 + i]);
                for (int i = 0; i < 5; i++) player.miscEquips[i] = FromSnapshot(backup[120 + i]);
            }

            // 3. Monedas pendientes (recompensas conseguidas con el kit y apuesta ganada), sobre
            // las ya devueltas, y todo al cliente.
            PayPendingCoins(pvpPlayer);
            if (hadInventory) SendInventory(tsPlayer);

            // 4. Se quita la marca: ya no hay nada guardado.
            pvpPlayer.OriginalStatLifeMax = 0;
            pvpPlayer.OriginalStatManaMax = 0;
            pvpPlayer.HasSavedInventory = false;
            if (hadInventory) PvPTerraStorage.Unlock(pvpPlayer);

            // 5. El personaje se guarda en el SSC antes de borrar la copia del disco: si el
            // servidor se cayera justo después, TShock ya tiene lo devuelto. SaveServerCharacter
            // copia el personaje del servidor en la caché de TShock (CopyCharacter) y lo escribe en
            // su base de datos.
            if (Main.ServerSideCharacter && tsPlayer.IsLoggedIn) tsPlayer.SaveServerCharacter();

            // 6. La copia del disco se borra (o se queda solo con la entrada pendiente, si la hay).
            PersistState(pvpPlayer);
            return hadInventory;
        }

        /// <summary>
        /// Paga las monedas pendientes, si las hay, y se lo dice al jugador.
        /// </summary>
        /// <param name="pvpPlayer">Jugador.</param>
        private static void PayPendingCoins(PvPPlayer pvpPlayer)
        {
            int pending = pvpPlayer.PendingCoinReward;
            if (pending <= 0) return;

            pvpPlayer.PendingCoinReward = 0;
            InjectCoins(pvpPlayer.TSPlayer, pending);

            // En dorado. El texto lleva iconos de monedas: no puede ir dentro de una etiqueta de
            // color, que se cerraría en el primer ']' de los iconos.
            string icons = PvPTerraMisc.CopperToIconTag(pending);
            pvpPlayer.TSPlayer.SendMessage(PvPTerrai18n.GetString("Inv_RewardPending", icons), 255, 215, 0);
        }

        /// <summary>
        /// Suma monedas a las de las ranuras de monedas (50-53) y deja el total con el mínimo de
        /// monedas, una ranura por tipo.
        /// </summary>
        /// <remarks>
        /// Paga al momento las recompensas por baja sin kit, la apuesta que recuperan los
        /// ganadores sin kit y, al devolver el inventario, las monedas pendientes.
        /// </remarks>
        /// <param name="player">Jugador.</param>
        /// <param name="addedCopper">Cantidad en cobre; 0 o menos no hace nada.</param>
        public static void InjectCoins(TSPlayer player, int addedCopper)
        {
            if (player == null || addedCopper <= 0) return;

            // 1. Dinero que ya tiene en las ranuras de monedas, en cobre; las ranuras se vacían.
            long total = addedCopper;
            for (int i = 50; i < 54; i++)
            {
                var item = player.TPlayer.inventory[i];
                if (item != null) total += PvPTerraMisc.CoinValue(item.type, item.stack);
                player.TPlayer.inventory[i] = new Item();
            }

            // 2. Una ranura por tipo: cobre 50, plata 51, oro 52 y platino 53.
            foreach (var (coinType, stack) in SplitCoins(total))
                player.TPlayer.inventory[50 + (coinType - 71)] = NewCoinStack(coinType, stack);

            // 3. Se envían las cuatro ranuras.
            for (int i = 50; i < 54; i++)
                SendSlot(player, i);
        }

        // Reabastecimiento del kit durante la partida.

        /// <summary>
        /// Repone el kit cuando toca: los objetos cada ItemsRestore y las pociones cada
        /// PotionsRestore. Rellena lo que tenga a medias y vuelve a dar lo que le falte; si ha
        /// repuesto algo, se lo dice. Sin kit no hace nada: el inventario es el suyo.
        /// </summary>
        /// <remarks>
        /// La llama <c>OnGameUpdate</c>, cada 500 ms, para los luchadores en partida.
        /// </remarks>
        /// <param name="pvpPlayer">Jugador.</param>
        /// <param name="rules">Reglas de la arena o del PvP Global.</param>
        public static void CheckAndRestock(PvPPlayer pvpPlayer, ArenaRules rules)
        {
            if (rules == null || !rules.KitActive) return;

            var tsPlayer = pvpPlayer.TSPlayer;
            bool didRestock = false;
            DateTime now = DateTime.UtcNow;

            // 1. Objetos, si ha pasado el tiempo desde la última reposición.
            PvPTerraMisc.TryParseSeconds(rules.ItemsRestore, out int itemSeconds);
            if (itemSeconds > 0 && (now - pvpPlayer.LastItemRestoreTime).TotalSeconds >= itemSeconds)
            {
                foreach (string itemData in rules.KitItems ?? new List<string>())
                {
                    if (RestockSingleItem(tsPlayer, itemData)) didRestock = true;
                }
                // El reloj vuelve a empezar, haya repuesto algo o no.
                pvpPlayer.LastItemRestoreTime = now;
            }

            // 2. Pociones, igual.
            PvPTerraMisc.TryParseSeconds(rules.PotionsRestore, out int potionSeconds);
            if (potionSeconds > 0 && (now - pvpPlayer.LastPotionRestoreTime).TotalSeconds >= potionSeconds)
            {
                foreach (string potionData in rules.KitPotions ?? new List<string>())
                {
                    if (RestockSingleItem(tsPlayer, potionData)) didRestock = true;
                }
                pvpPlayer.LastPotionRestoreTime = now;
            }

            // Aviso solo si se ha repuesto algo, en verde.
            if (didRestock)
            {
                tsPlayer.SendMessage(PvPTerrai18n.GetString("Inv_RestockSuccess"), 0, 255, 0);
            }
        }

        /// <summary>
        /// Repone una entrada del kit en la mochila (0-49): si el jugador tiene ese objeto, rellena
        /// el primer hueco que lo tenga; si no lo tiene, se lo da en el primer hueco vacío.
        /// </summary>
        /// <param name="tsPlayer">Jugador.</param>
        /// <param name="itemData">Entrada del kit: "id" o "id:cantidad".</param>
        /// <returns><c>true</c> si ha cambiado algo.</returns>
        private static bool RestockSingleItem(TSPlayer tsPlayer, string itemData)
        {
            ParseItemData(itemData, out int itemId, out int targetStack);
            if (itemId <= 0) return false;

            // Cantidad objetivo: la del kit si está entre 1 y el máximo del objeto; si no, el
            // máximo.
            int max = NewKitItem(itemId, targetStack).stack;

            // 1. Si lo tiene, se rellena el primer hueco que lo tenga, y no se mira más.
            for (int i = 0; i <= 49; i++)
            {
                if (tsPlayer.TPlayer.inventory[i].type == itemId)
                {
                    if (tsPlayer.TPlayer.inventory[i].stack < max)
                    {
                        tsPlayer.TPlayer.inventory[i].stack = max;
                        SendSlot(tsPlayer, i);
                        return true;
                    }
                    return false;
                }
            }

            // 2. Si no lo tiene, se le da en el primer hueco vacío; sin hueco libre, no se le da.
            for (int i = 0; i <= 49; i++)
            {
                if (tsPlayer.TPlayer.inventory[i].type == 0)
                {
                    tsPlayer.TPlayer.inventory[i] = NewKitItem(itemId, max);
                    SendSlot(tsPlayer, i);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Lee una entrada del kit: "3106:50" (objeto y cantidad) o "3106" (solo el objeto).
        /// </summary>
        /// <param name="data">Entrada del kit.</param>
        /// <param name="itemId">ID del objeto; 0 si no se puede leer.</param>
        /// <param name="stack">Cantidad; 0 si no viene o no se puede leer.</param>
        public static void ParseItemData(string data, out int itemId, out int stack)
        {
            itemId = 0; stack = 0;
            if (string.IsNullOrWhiteSpace(data)) return;

            var parts = data.Split(':');
            if (int.TryParse(parts[0], out int parsedId)) itemId = parsedId;
            if (parts.Length > 1 && int.TryParse(parts[1], out int parsedStack)) stack = parsedStack;
        }
    }
}