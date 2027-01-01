using PvPterraUtils.Models;
using PvPterraUtils.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Terraria;
using Terraria.ID;
using TerrariaApi.Server;
using TShockAPI;

namespace PvPterraUtils.Handlers
{
    /// <summary>
    /// Un cambio de un hueco que ha mandado el cliente de un jugador que lleva el kit.
    /// </summary>
    public class SlotChange
    {
        /// <summary>Hueco de red.</summary>
        public short Slot;
        /// <summary>Lo que había en el servidor antes del cambio (una copia).</summary>
        public Item Before;
        /// <summary>Tipo que trae; 0 si se queda vacío.</summary>
        public int Type;
        /// <summary>Cantidad que trae.</summary>
        public int Stack;
        /// <summary>Cuándo llegó (en UTC).</summary>
        public DateTime Time;
    }

    /// <summary>
    /// Lo que <see cref="PvPTerraStorage"/> recuerda de cada jugador.
    /// </summary>
    public class StorageState
    {
        /// <summary>Últimos cambios de huecos, del más antiguo al más reciente.</summary>
        public readonly List<SlotChange> Changes = new List<SlotChange>();
        /// <summary>Tipos de objeto que traía el kit cuando se le dio.</summary>
        public readonly HashSet<int> KitTypes = new HashSet<int>();
        /// <summary>Tipos que no se pueden mover hasta que el cliente confirme la
        /// corrección.</summary>
        public readonly HashSet<int> Held = new HashSet<int>();
        /// <summary>Huecos corregidos que el cliente aún no ha confirmado.</summary>
        public readonly HashSet<short> Awaiting = new HashSet<short>();
        /// <summary>Hasta cuándo se retienen, como mucho (en UTC).</summary>
        public DateTime HeldUntil = DateTime.MinValue;
        /// <summary>Hasta cuándo sigue el bloqueo tras devolverle lo suyo (en UTC).</summary>
        public DateTime LockedUntil = DateTime.MinValue;
        /// <summary>Ha movido monedas de un banco y falta mirar si era una compra.</summary>
        public bool CoinsPending;
        /// <summary>Último aviso, para no repetirlo en cada intento (en UTC).</summary>
        public DateTime LastNotice = DateTime.MinValue;
    }

    /// <summary>
    /// Impide que los objetos del kit salgan de la arena: mientras un jugador lo lleva puesto no
    /// puede guardar ni sacar nada de sus bancos (hucha, caja fuerte, forja y bóveda del vacío) ni
    /// de los cofres, maniquíes y marcos del mundo.
    /// </summary>
    /// <remarks>
    /// <para>
    /// También guarda los huecos que no se pueden tocar en el PvP, con kit o sin él: la vanidad, los
    /// tintes, la papelera y la piedra del kit. El problema es el mismo.
    /// </para>
    /// <para>
    /// Los bancos los lleva el cliente: cuando llega el paquete, él ya ha movido el objeto, y el
    /// hueco de la mochila llega antes que el del banco. Rechazar solo el del banco perdería el
    /// objeto (al guardar) o lo duplicaría (al sacar). Por eso se recuerdan los últimos cambios y se
    /// deshace el movimiento entero: los huecos afectados vuelven a estar como en un mismo momento
    /// anterior. Hasta que el cliente confirma la corrección (con SSC devuelve cada hueco que se le
    /// cambia), lo que mande con esos objetos también se rechaza.
    /// </para>
    /// <para>
    /// Las monedas son la excepción: comprar a un NPC paga también con las de los bancos, y eso
    /// tiene que funcionar. Se aceptan y, un momento después, se mira si era un pago o un traslado.
    /// </para>
    /// </remarks>
    public static class PvPTerraStorage
    {
        /// <summary>
        /// Con qué tipo se apuntan todas las monedas: al moverlas se juntan y cambian de tipo.
        /// </summary>
        private const int Coins = ItemID.CopperCoin;

        /// <summary>
        /// Cuánto tiempo se recuerdan los cambios.
        /// </summary>
        private static readonly TimeSpan Memory = TimeSpan.FromSeconds(3);

        /// <summary>
        /// Margen que se deshace por delante del último cambio del mismo movimiento: el cliente
        /// manda los huecos de un fotograma seguidos, pero pueden llegar separados.
        /// </summary>
        private static readonly TimeSpan Burst = TimeSpan.FromMilliseconds(300);

        // Consultas y principio y final del bloqueo.

        /// <summary>
        /// Si el jugador no puede usar los bancos ni los cofres: lleva el kit (o el inventario de
        /// espectador), se le ha quitado hace menos de 2 s (aún puede llegar algo que mandó antes)
        /// o acaba de conectarse con el kit de otra sesión puesto.
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <returns><c>true</c> si está bloqueado.</returns>
        public static bool IsLocked(PvPPlayer p)
        {
            return p.HasSavedInventory
                || (p.AwaitingLoginRecovery && p.HasBackupToRecover)
                || DateTime.UtcNow < p.Storage.LockedUntil;
        }

        /// <summary>
        /// Empieza el bloqueo: se llama con el kit (o el inventario de espectador) ya puesto en el
        /// servidor. Apunta qué trae y cierra el cofre o el maniquí que tuviera abierto.
        /// </summary>
        /// <param name="p">El jugador.</param>
        public static void Lock(PvPPlayer p)
        {
            var state = p.Storage;
            var player = p.TSPlayer.TPlayer;
            state.Changes.Clear();
            state.CoinsPending = false;
            Release(state);

            state.KitTypes.Clear();
            foreach (var item in player.inventory.Concat(player.armor.Take(10)).Concat(player.miscEquips))
            {
                if (item != null && item.type != 0) state.KitTypes.Add(Key(item.type));
            }

            // El servidor solo sabe de los cofres del mundo; un banco abierto no se ve desde aquí.
            if (player.chest >= 0)
            {
                player.chest = -1;
                NetMessage.SendData((int)PacketTypes.ChestOpen, p.TSPlayer.Index, -1, null, -1);
                NetMessage.SendData((int)PacketTypes.SyncPlayerChestIndex, -1, p.TSPlayer.Index, null, p.TSPlayer.Index, -1);
            }
            if (player.tileEntityAnchor.InUse)
            {
                player.tileEntityAnchor.Clear();
                NetMessage.SendData(122, -1, -1, null, -1, p.TSPlayer.Index);
            }
        }

        /// <summary>
        /// Termina el bloqueo, con lo suyo ya devuelto. Sigue 2 s más, por lo que el cliente mandó
        /// antes de enterarse.
        /// </summary>
        /// <param name="p">El jugador.</param>
        public static void Unlock(PvPPlayer p)
        {
            p.Storage.Changes.Clear();
            p.Storage.CoinsPending = false;
            Release(p.Storage);
            p.Storage.LockedUntil = DateTime.UtcNow.AddSeconds(2);
        }

        // Huecos del jugador (paquete 5).

        /// <summary>
        /// El cliente ha mandado un hueco igual que el del servidor: si era uno corregido, lo
        /// confirma. Con todos confirmados, los objetos retenidos se pueden volver a mover.
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <param name="slotId">Hueco de red.</param>
        public static void OnSlotEcho(PvPPlayer p, short slotId)
        {
            var state = p.Storage;
            if (state.Awaiting.Remove(slotId) && state.Awaiting.Count == 0) Release(state);
        }

        /// <summary>
        /// Si un objeto es de un movimiento que se acaba de deshacer y el cliente aún no lo sabe:
        /// puede intentar tirarlo o guardarlo como si lo tuviera.
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <param name="netId">Tipo del objeto.</param>
        /// <returns><c>true</c> si está retenido.</returns>
        public static bool IsHeld(PvPPlayer p, int netId)
        {
            return netId != 0 && DateTime.UtcNow < p.Storage.HeldUntil && p.Storage.Held.Contains(Key(netId));
        }

        /// <summary>
        /// Mira un cambio de un hueco de un jugador que lleva el kit o está en el PvP: recuerda los
        /// de la mochila y el equipo, y deshace los que llevan algo a un hueco bloqueado, o lo sacan.
        /// </summary>
        /// <param name="p">El jugador.</param>
        /// <param name="slotId">Hueco de red.</param>
        /// <param name="current">Lo que el servidor tiene en él; null si no existe.</param>
        /// <param name="netId">Tipo que trae.</param>
        /// <param name="stack">Cantidad que trae.</param>
        /// <param name="storageLocked">Si tiene bloqueados los bancos y la papelera
        /// (<see cref="IsLocked"/>).</param>
        /// <param name="slotLocked">Si ese hueco está bloqueado por otra regla del PvP.</param>
        /// <returns><c>true</c> si se ha deshecho: el paquete no se debe aplicar.</returns>
        public static bool OnSlotChange(PvPPlayer p, short slotId, Item current, int netId, int stack,
            bool storageLocked, bool slotLocked)
        {
            bool isBank = IsBankSlot(slotId);
            bool isTrash = slotId == PlayerItemSlotID.TrashItem;
            if (current == null || slotId < 0 || (slotId >= PlayerItemSlotID.Bank1_0 && !isBank && !isTrash)) return false;

            var state = p.Storage;
            DateTime now = DateTime.UtcNow;
            if (now >= state.HeldUntil) Release(state);
            state.Changes.RemoveAll(c => now - c.Time > Memory);

            int oldKey = Key(current.type);
            int newKey = Key(netId);

            // 1. Objetos retenidos: el cliente aún no ha recibido la corrección.
            if (state.Held.Contains(oldKey) || state.Held.Contains(newKey))
            {
                RollBack(p, now - Burst, slotId, oldKey, newKey);
                return true;
            }

            var change = new SlotChange { Slot = slotId, Before = current.Clone(), Type = netId, Stack = stack, Time = now };

            // 2. Los que no están bloqueados. Los de la mochila, el equipo y el cursor se apuntan; si
            // otra regla los rechaza después, también vale: el cliente ya lo ha hecho.
            if (!slotLocked && !(storageLocked && (isBank || isTrash)))
            {
                if (!isBank && !isTrash) state.Changes.Add(change);
                return false;
            }

            // 3. Monedas de un banco: se aceptan y se mira luego, con el resto del movimiento.
            if (isBank && (oldKey == Coins || oldKey == 0) && (newKey == Coins || newKey == 0))
            {
                state.Changes.Add(change);
                if (!state.CoinsPending)
                {
                    state.CoinsPending = true;
                    PvPTerraScheduler.Schedule(200, () => SettleCoins(p));
                }
                return false;
            }

            // 4. Lo demás: qué gana y qué pierde el hueco, y el último cambio de la mochila que lo
            // explica (pierde lo que el banco gana, o al revés).
            int gained = newKey != oldKey || stack > current.stack ? newKey : 0;
            int lost = newKey != oldKey || stack < current.stack ? oldKey : 0;
            bool onlyPrefix = gained == 0 && lost == 0; // Dos iguales con distinto prefijo.
            var move = state.Changes.LastOrDefault(c => !IsBankSlot(c.Slot)
                && ((gained != 0 && Loses(c, gained)) || (lost != 0 && Gains(c, lost))
                    || (onlyPrefix && Key(c.Before.type) == newKey && Key(c.Type) == newKey)));

            // Algo que no sale de la mochila ni es del kit: recogido del suelo con la bolsa del
            // vacío, o suyo y guardado justo antes de empezar. Se deja.
            if (isBank && move == null && lost == 0 && !state.KitTypes.Contains(gained)) return false;

            RollBack(p, move != null ? move.Time - Burst : DateTime.MaxValue, slotId, oldKey, newKey);
            if (isBank)
                Notify(p);
            else
                p.TSPlayer.SendErrorMessage(PvPTerrai18n.GetString("Combat_SlotLocked"));
            return true;
        }

        /// <summary>
        /// Decide sobre las monedas que han entrado o salido de los bancos: si se han llevado de la
        /// mochila al banco, o al revés, se deshace; si el banco ha perdido más de lo que ha ganado
        /// la mochila, es un pago y se queda.
        /// </summary>
        /// <remarks>
        /// Se llama 200 ms después del primer cambio, y antes de devolverle lo suyo o de que se
        /// desconecte, para que nada quede a medias.
        /// </remarks>
        /// <param name="p">El jugador.</param>
        public static void SettleCoins(PvPPlayer p)
        {
            var state = p.Storage;
            if (!state.CoinsPending) return;
            state.CoinsPending = false;
            if (p.TSPlayer == null) return;

            var first = state.Changes.FirstOrDefault(c => IsBankSlot(c.Slot));
            if (first == null) return;

            DateTime since = first.Time - Burst;
            long bank = 0, ownGain = 0, ownLoss = 0;
            foreach (var c in state.Changes.Where(c => c.Time >= since))
            {
                long delta = PvPTerraMisc.CoinValue(c.Type, c.Stack) - PvPTerraMisc.CoinValue(c.Before.type, c.Before.stack);
                if (IsBankSlot(c.Slot)) bank += delta;
                else if (delta > 0) ownGain += delta;
                else ownLoss -= delta;
            }

            bool deposited = bank > 0 && ownLoss > 0;
            bool withdrawn = bank < 0 && ownGain >= -bank;
            if (deposited || withdrawn)
            {
                RollBack(p, since, -1, Coins);
                Notify(p);
            }
            else
            {
                state.Changes.RemoveAll(c => IsBankSlot(c.Slot));
            }
        }

        // Cofres, maniquíes y marcos del mundo.

        /// <summary>
        /// Paquetes con los que se abre o se llena un cofre, un maniquí, un perchero, un marco, un
        /// expositor de armas, un plato, un frasco o un anclaje: a un jugador bloqueado se le
        /// rechazan. A los demás, solo si es con un objeto retenido (<see cref="IsHeld"/>).
        /// </summary>
        /// <param name="args">Paquete recibido.</param>
        public static void OnStoragePacket(GetDataEventArgs args)
        {
            var p = PvPterraCore.PvPPlayers[args.Msg.whoAmI];
            if (p == null || p.TSPlayer == null) return;
            bool locked = IsLocked(p);
            if (!locked && DateTime.UtcNow >= p.Storage.HeldUntil) return;
            int index = p.TSPlayer.Index;

            using (var reader = new BinaryReader(new MemoryStream(args.Msg.readBuffer, args.Index, args.Length)))
            {
                switch ((int)args.MsgID)
                {
                    // 31: abrir un cofre. El cliente espera la respuesta: si no llega, no se abre.
                    case 31:
                        if (!locked) return;
                        break;

                    // 32: cambiar un hueco de un cofre abierto. El de la mochila llega después.
                    case 32:
                    {
                        short chestId = reader.ReadInt16();
                        byte chestSlot = reader.ReadByte();
                        reader.ReadInt16();
                        reader.ReadByte();
                        int type = reader.ReadInt16();
                        if (chestId < 0 || chestId >= Main.maxChests) return;
                        if (!locked && !IsHeld(p, type)) return;
                        var chest = Main.chest[chestId];
                        if (chest == null || chestSlot >= chest.maxItems) return;

                        RollBack(p, DateTime.UtcNow - Burst, -1, Key(type), Key(chest.item[chestSlot]?.type ?? 0));
                        if (chest.item[chestSlot] != null)
                            NetMessage.SendData((int)PacketTypes.ChestItem, index, -1, null, chestId, chestSlot);
                        break;
                    }

                    // 85: guardar en los cofres cercanos, sin abrirlos. El cliente bloquea los huecos
                    // que manda hasta que se los devuelven.
                    case 85:
                    {
                        // Los guarda el servidor, con lo que él tiene en cada hueco.
                        if (!locked) return;
                        int count = Math.Min(reader.ReadInt32(), 400);
                        for (int i = 0; i < count; i++)
                        {
                            short slotId = reader.ReadInt16();
                            if (PvPTerraCombat.ServerItem(p.TSPlayer, slotId) != null) SendSlot(p, slotId);
                        }
                        break;
                    }

                    // 122: abrir (o, con -1, cerrar) un maniquí o un perchero.
                    case 122:
                        if (!locked || reader.ReadInt32() == -1) return;
                        break;

                    // 121 y 124: cambiar lo que lleva: jugador, entidad, hueco y tipo.
                    case 121:
                    case 124:
                        reader.ReadByte();
                        reader.ReadInt32();
                        reader.ReadByte();
                        if (!locked && !IsHeld(p, reader.ReadUInt16())) return;
                        break;

                    // 89, 123, 133, 149 y 156: poner lo que lleva en la mano en un marco, un expositor
                    // de armas, un plato, un frasco o un anclaje: posición (x, y) y tipo. El hueco de
                    // la mochila llega después.
                    default:
                    {
                        reader.ReadInt16();
                        reader.ReadInt16();
                        int type = reader.ReadInt16();
                        if (!locked && !IsHeld(p, type)) return;
                        RollBack(p, DateTime.UtcNow - Burst, -1, Key(type));
                        break;
                    }
                }
            }

            args.Handled = true;
            if (locked) Notify(p);
        }

        // Deshacer un movimiento.

        /// <summary>
        /// Deja los huecos que tienen que ver con esos objetos como estaban en un momento anterior,
        /// se los manda al cliente y retiene los objetos hasta que lo confirme.
        /// </summary>
        /// <remarks>
        /// Para no perder ni duplicar nada se deshace todo lo relacionado: si uno de esos huecos
        /// tenía otro objeto, también los cambios de ese otro. Los cambios sueltos de otros objetos
        /// no se tocan. Lo que se haya gastado de ellos en esas décimas de segundo vuelve.
        /// </remarks>
        /// <param name="p">El jugador.</param>
        /// <param name="since">Desde cuándo se deshace (en UTC).</param>
        /// <param name="rejectedSlot">Hueco cuyo paquete se rechaza, para devolvérselo; -1 si no
        /// hay.</param>
        /// <param name="keys">Tipos de los objetos movidos; los 0 no cuentan.</param>
        private static void RollBack(PvPPlayer p, DateTime since, short rejectedSlot, params int[] keys)
        {
            var state = p.Storage;
            state.Held.UnionWith(keys.Where(k => k != 0));

            // 1. Qué cambios se deshacen: los de esos objetos, los posteriores en los mismos huecos y,
            // repitiendo, los de los objetos que aparezcan en ellos.
            var undone = new List<SlotChange>();
            var pending = state.Changes.Where(c => c.Time >= since).ToList();
            bool found;
            do
            {
                found = false;
                foreach (var c in pending.ToList())
                {
                    int before = Key(c.Before.type), after = Key(c.Type);
                    bool related = state.Held.Contains(before) || state.Held.Contains(after)
                        || undone.Any(u => u.Slot == c.Slot && state.Changes.IndexOf(u) < state.Changes.IndexOf(c));
                    if (!related) continue;

                    undone.Add(c);
                    pending.Remove(c);
                    state.Held.UnionWith(new[] { before, after }.Where(k => k != 0));
                    found = true;
                }
            } while (found);

            // 2. Cada hueco vuelve a lo que tenía antes del primero de sus cambios deshechos. El
            // cliente lo confirmará, salvo que ya lo tenga así.
            foreach (var slotChanges in undone.OrderBy(c => state.Changes.IndexOf(c)).GroupBy(c => c.Slot).ToList())
            {
                var original = slotChanges.First().Before;
                var last = slotChanges.Last();
                var slot = new PlayerItemSlotID.SlotReference(p.TSPlayer.TPlayer, slotChanges.Key);
                slot.Item = original.Clone();
                SendSlot(p, slotChanges.Key);
                if (last.Type != original.type || last.Stack != original.stack) state.Awaiting.Add(slotChanges.Key);
            }
            state.Changes.RemoveAll(undone.Contains);

            // 3. El hueco rechazado, el último: cuando el cliente lo confirme, ya tendrá los demás.
            if (rejectedSlot >= 0)
            {
                SendSlot(p, rejectedSlot);
                state.Awaiting.Add(rejectedSlot);
            }

            // 4. Si no hay nada que confirmar (un cofre o un marco), 1 s: lo que tarda en llegar el
            // hueco de la mochila. Si lo hay, hasta que lo confirme, como mucho 3 s.
            state.HeldUntil = DateTime.UtcNow.AddSeconds(state.Awaiting.Count == 0 ? 1 : 3);
        }

        /// <summary>
        /// Deja de retener objetos.
        /// </summary>
        private static void Release(StorageState state)
        {
            state.Held.Clear();
            state.Awaiting.Clear();
            state.HeldUntil = DateTime.MinValue;
        }

        // Ayudas.

        /// <summary>
        /// Si un hueco de red es de uno de los cuatro bancos. La papelera (499) está entre el segundo
        /// y el tercero.
        /// </summary>
        private static bool IsBankSlot(int slotId)
        {
            return slotId >= PlayerItemSlotID.Bank1_0 && slotId < PlayerItemSlotID.Loadout1_Armor_0
                && slotId != PlayerItemSlotID.TrashItem;
        }

        /// <summary>
        /// El tipo con que se apunta un objeto: el suyo o, si es una moneda, <see cref="Coins"/>.
        /// </summary>
        private static int Key(int type)
        {
            return PvPTerraMisc.IsCoin(type) ? Coins : type;
        }

        /// <summary>
        /// Si en ese cambio el hueco pierde objetos de ese tipo.
        /// </summary>
        private static bool Loses(SlotChange c, int key)
        {
            return Key(c.Before.type) == key && (Key(c.Type) != key || c.Stack < c.Before.stack);
        }

        /// <summary>
        /// Si en ese cambio el hueco gana objetos de ese tipo.
        /// </summary>
        private static bool Gains(SlotChange c, int key)
        {
            return Key(c.Type) == key && (Key(c.Before.type) != key || c.Stack > c.Before.stack);
        }

        /// <summary>
        /// Envía un hueco del jugador a todos los clientes, como lo tiene el servidor.
        /// </summary>
        private static void SendSlot(PvPPlayer p, short slotId)
        {
            NetMessage.SendData((int)PacketTypes.PlayerSlot, -1, -1, null, p.TSPlayer.Index, slotId);
        }

        /// <summary>
        /// Le dice por qué no puede, como mucho cada 3 s.
        /// </summary>
        private static void Notify(PvPPlayer p)
        {
            if ((DateTime.UtcNow - p.Storage.LastNotice).TotalSeconds < 3) return;
            p.Storage.LastNotice = DateTime.UtcNow;
            p.TSPlayer.SendErrorMessage(PvPTerrai18n.GetString("Combat_StorageLocked"));
        }
    }
}