using PvPterraUtils.Data;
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
    /// Paquetes de los jugadores que están en el PvP: lleva las muertes (rachas, ranking,
    /// recompensa y qué pasa con el muerto) y la marca de combate, y rechaza lo que las reglas no
    /// permiten: cambiar de equipo, de equipamiento o el PvP, tocar ciertos huecos y tirar o
    /// recoger objetos.
    /// </summary>
    /// <remarks>
    /// Rechazar es marcar args.Handled, para que el juego no aplique el paquete, y reenviar al
    /// cliente el estado bueno (snap-back), porque él ya ha hecho el cambio en su pantalla.
    /// </remarks>
    public class PvPTerraCombat
    {
        /// <summary>
        /// Recompensas cobradas por cada cuenta en los últimos 2 minutos, para los rendimientos
        /// decrecientes: a partir de la cuarta, cada baja paga un 25 % menos.
        /// </summary>
        private static readonly Dictionary<string, List<DateTime>> _recentRewards = new Dictionary<string, List<DateTime>>();

        /// <summary>
        /// Hook NetGetData. PvPterraCore lo registra con la prioridad más baja (int.MinValue):
        /// recibe cada paquete después de TShock y de los demás plugins, y antes de que lo aplique
        /// el juego. Reparte según el tipo de paquete.
        /// </summary>
        /// <remarks>
        /// La edición de bloques no se mira aquí: TShock ya rechaza la que no tiene permiso
        /// (Bouncer.OnTileEdit) antes de que el paquete llegue a este hook.
        /// </remarks>
        /// <param name="args">
        /// Paquete recibido; marcar Handled hace que el juego no lo aplique.
        /// </param>
        public static void OnGetData(GetDataEventArgs args)
        {
            // No se sale si el paquete ya viene marcado (Handled), por ejemplo por TShock: los
            // bloqueos actúan también sobre lo que otro ya ha rechazado. El daño y la muerte, en
            // cambio, no cuentan si vienen marcados.
            switch (args.MsgID)
            {
                case PacketTypes.PlayerHurtV2:
                    // 117: daño a un jugador.
                    if (args.Handled) return;
                    HandlePlayerDamage(args);
                    break;

                case PacketTypes.PlayerDeathV2:
                    // 118: muerte de un jugador.
                    if (args.Handled) return;
                    HandlePlayerDeath(args);
                    break;

                case PacketTypes.PlayerSlot:
                    // 5: cambio de un hueco del inventario.
                    HandleInventorySlot(args);
                    break;

                // Bloqueos con snap-back.

                // 147 (SyncLoadout): cambio de equipamiento (loadout).
                case (PacketTypes)147:
                    HandleLoadoutChange(args);
                    break;

                // 45 (PlayerTeam) y 157 (TeamChangeFromUI, el botón de equipo): cambio de color de
                // equipo. El servidor trata los dos igual.
                case PacketTypes.PlayerTeam:
                case (PacketTypes)157:
                    HandleTeamChange(args);
                    break;

                // 30: el botón del PvP (espadas cruzadas).
                case PacketTypes.TogglePvp:
                    HandlePvPToggle(args);
                    break;

                // 21: tirar un objeto (índice 400) o recoger parte de él (índice del objeto). 151:
                // recogerlo entero; el cliente manda ese cuando el objeto se queda vacío.
                case PacketTypes.ItemDrop:
                case PacketTypes.SyncItemDespawn:
                    HandleItemDropOrPickup(args);
                    break;

                // Cofres, maniquíes, percheros, marcos, expositores de armas, platos, frascos y
                // anclajes: con el kit no se usan.
                case PacketTypes.ChestGetContents:                // 31
                case PacketTypes.ChestItem:                       // 32
                case PacketTypes.ForceItemIntoNearestChest:       // 85
                case (PacketTypes)89:
                case (PacketTypes)121:
                case (PacketTypes)122:
                case (PacketTypes)123:
                case (PacketTypes)124:
                case (PacketTypes)133:
                case (PacketTypes)149:
                case (PacketTypes)156:
                    PvPTerraStorage.OnStoragePacket(args);
                    break;
            }
        }

        /// <summary>
        /// Hook NetSendData. Cuando el servidor va a reservarle un objeto del suelo (ItemOwner, 22)
        /// a un jugador que no puede recogerlo, se lo busca a otro.
        /// </summary>
        /// <remarks>
        /// El cliente solo recoge lo que el servidor le reserva: sin reserva, ni lo intenta. Con la
        /// Encumbering Stone el servidor ya no se lo reserva; esto hace lo mismo para quien no la
        /// lleva (sin kit), con la misma marca que pone la piedra, <c>preventAllItemPickups</c>.
        /// Terraria la borra en cada tick, así que no hay que quitarla.
        /// </remarks>
        /// <param name="args">Paquete que se va a enviar; Handled lo cancela.</param>
        public static void OnSendData(SendDataEventArgs args)
        {
            if (args.MsgId != PacketTypes.ItemOwner || args.Handled) return;
            if (args.number < 0 || args.number >= Main.maxItems) return;

            var item = Main.item[args.number];
            if (!IsReservedForLocked(item)) return;

            args.Handled = true;
            foreach (var p in PvPterraCore.PvPPlayers)
            {
                if (IsPickupLocked(p)) p.TSPlayer.TPlayer.preventAllItemPickups = true;
            }
            item.playerIndexTheItemIsReservedFor = 255;
            item.FindOwner();
        }

        /// <summary>
        /// Deja sin dueño los objetos del suelo que ya estaban reservados para alguien que ahora no
        /// puede recoger: los tenía antes de empezar a pelear. La llama OnGameUpdate en cada pasada.
        /// </summary>
        public static void ReleaseReservedItems()
        {
            for (int i = 0; i < Main.maxItems; i++)
            {
                var item = Main.item[i];
                if (!IsReservedForLocked(item)) continue;

                // Con el contador a 0, el servidor le busca otro dueño enseguida.
                item.playerIndexTheItemIsReservedFor = 255;
                item.timeSinceTheItemHasBeenReservedForSomeone = 0;
                NetMessage.SendData((int)PacketTypes.ItemOwner, -1, -1, null, i);
            }
        }

        /// <summary>
        /// Si un objeto del suelo está reservado para un jugador que no puede recogerlo. Los que la
        /// Encumbering Stone deja recoger (corazones, estrellas...) no cuentan.
        /// </summary>
        private static bool IsReservedForLocked(WorldItem item)
        {
            if (item == null || !item.active || item.type == 0 || item.instanced) return false;
            int owner = item.playerIndexTheItemIsReservedFor;
            return owner >= 0 && owner < PvPterraCore.PvPPlayers.Length
                && !ItemID.Sets.IgnoresEncumberingStone[item.type]
                && IsPickupLocked(PvPterraCore.PvPPlayers[owner]);
        }

        /// <summary>
        /// Si un jugador no puede recoger objetos: está en el PvP con AllowPickUp en false. En la
        /// sala de espera sí puede, con su inventario.
        /// </summary>
        private static bool IsPickupLocked(PvPPlayer p)
        {
            if (p == null || p.TSPlayer == null || !p.IsInPvP || p.IsWaitingForMatch) return false;
            var rules = PvPterraCore.GetRules(p);
            return rules != null && !rules.AllowPickUp;
        }

        /// <summary>
        /// Si dos jugadores están en la misma partida y peleando: los dos en el PvP Global, o los
        /// dos en la misma arena; en ningún caso en la sala de espera ni de espectadores.
        /// </summary>
        private static bool SameMatch(PvPPlayer a, PvPPlayer b)
        {
            if (a == null || b == null || !a.IsInPvP || !b.IsInPvP) return false;
            if (a.IsSpectator || b.IsSpectator || a.IsWaitingForMatch || b.IsWaitingForMatch) return false;
            if (a.IsInGlobalPvP || b.IsInGlobalPvP) return a.IsInGlobalPvP && b.IsInGlobalPvP;
            return a.CurrentRegion == b.CurrentRegion;
        }

        /// <summary>
        /// PlayerTeam (45) o TeamChangeFromUI (157): en el PvP, rechaza cambiar de color de equipo
        /// y le devuelve el asignado.
        /// </summary>
        /// <param name="args">Paquete recibido.</param>
        private static void HandleTeamChange(GetDataEventArgs args)
        {
            var pvpPlayer = PvPterraCore.PvPPlayers[args.Msg.whoAmI];
            if (pvpPlayer == null || pvpPlayer.TSPlayer == null || !pvpPlayer.IsInPvP) return;

            using (var reader = new BinaryReader(new MemoryStream(args.Msg.readBuffer, args.Index, args.Length)))
            {
                // Jugador (el servidor usa siempre al remitente) y color que ha elegido.
                reader.ReadByte();
                byte newTeamId = reader.ReadByte();

                // Color que le toca según el plugin (0 si no tiene equipo).
                int assignedTeamId = PvPTerraMisc.GetTeamIdFromName(pvpPlayer.Team);
                if (newTeamId == assignedTeamId) return;

                // Se rechaza, se le avisa y se le devuelve el color asignado, en el servidor y en
                // todos los clientes.
                args.Handled = true;
                pvpPlayer.TSPlayer.SendErrorMessage(PvPTerrai18n.GetString("Combat_TeamLocked", pvpPlayer.Team));
                pvpPlayer.TSPlayer.TPlayer.team = assignedTeamId;
                NetMessage.SendData((int)PacketTypes.PlayerTeam, -1, -1, null, pvpPlayer.TSPlayer.Index);
            }
        }

        /// <summary>
        /// SyncLoadout (147): en el PvP no se puede cambiar de equipamiento (loadout): se rechaza
        /// y se le devuelve al primero.
        /// </summary>
        /// <param name="args">Paquete recibido.</param>
        private static void HandleLoadoutChange(GetDataEventArgs args)
        {
            var pvpPlayer = PvPterraCore.PvPPlayers[args.Msg.whoAmI];
            if (pvpPlayer == null || pvpPlayer.TSPlayer == null || !pvpPlayer.IsInPvP) return;

            args.Handled = true;
            pvpPlayer.TSPlayer.SendErrorMessage(PvPTerrai18n.GetString("Combat_LoadoutLocked"));

            // Snap-back al equipamiento 0. El servidor no llegó a aplicar el cambio: basta con el
            // índice. El 147 va a todos; el cliente del jugador, al recibirlo, vuelve al 0.
            pvpPlayer.TSPlayer.TPlayer.CurrentLoadoutIndex = 0;
            NetMessage.SendData(147, -1, -1, null, pvpPlayer.TSPlayer.Index);
        }

        /// <summary>
        /// PlayerSlot (5), que el cliente manda al cambiar un hueco de su inventario. En el PvP
        /// rechaza: lo que llega con un objeto que se le acaba de impedir recoger; cualquier cambio
        /// de un espectador; y tocar la vanidad, los tintes, la papelera o la piedra del kit (hueco
        /// 40). Con el kit puesto, dentro o fuera del PvP, también mover objetos entre la
        /// mochila y los bancos (<see cref="PvPTerraStorage"/>).
        /// </summary>
        /// <remarks>
        /// Con SSC, el cliente también devuelve cada hueco que le cambia el servidor. Esos ecos
        /// traen lo que el servidor ya tiene ahí, así que no cambian nada y se dejan pasar. Si el
        /// servidor ha vuelto a cambiar el hueco mientras tanto, el eco llega atrasado y se ignora.
        /// </remarks>
        /// <param name="args">Paquete recibido.</param>
        private static void HandleInventorySlot(GetDataEventArgs args)
        {
            var pvpPlayer = PvPterraCore.PvPPlayers[args.Msg.whoAmI];
            if (pvpPlayer == null || pvpPlayer.TSPlayer == null) return;

            using (var reader = new BinaryReader(new MemoryStream(args.Msg.readBuffer, args.Index, args.Length)))
            {
                // Jugador, hueco (índice de red) y objeto: cantidad, prefijo y tipo.
                reader.ReadByte();
                short slotId = reader.ReadInt16();
                short stack = reader.ReadInt16();
                byte prefix = reader.ReadByte();
                short netId = reader.ReadInt16();

                // 0. Eco de un hueco que le cambió el servidor: trae lo mismo que ya hay.
                Item current = ServerItem(pvpPlayer.TSPlayer, slotId);
                if (current != null && current.type == netId
                    && (netId == 0 || (current.stack == stack && current.prefix == prefix)))
                {
                    PvPTerraInventory.OnSlotEcho(pvpPlayer, slotId);
                    PvPTerraStorage.OnSlotEcho(pvpPlayer, slotId);
                    return;
                }

                // Eco atrasado: no se aplica ni se contesta. El cliente devolverá también el valor
                // nuevo en cuanto lo reciba.
                if (PvPTerraInventory.IsStaleEcho(pvpPlayer, slotId, netId, stack, prefix))
                {
                    args.Handled = true;
                    return;
                }

                bool storageLocked = PvPTerraStorage.IsLocked(pvpPlayer);
                if (!pvpPlayer.IsInPvP && !storageLocked) return;

                // Huecos bloqueados en el PvP: la vanidad (69-78), los tintes (79-88 y 94-98), la
                // papelera (499) y el 40 mientras tenga la piedra del kit. Sin kit, o esperando, lo
                // que hay en el 40 es del jugador y puede moverlo.
                var rules = PvPterraCore.GetRules(pvpPlayer);
                bool isStoneSlot = rules != null && !rules.AllowPickUp && slotId == 40
                    && pvpPlayer.HasSavedInventory && current != null && current.type == 4346;
                bool isVanityOrDye = (slotId >= 69 && slotId <= 88) || (slotId >= 94 && slotId <= 98);
                bool slotLocked = pvpPlayer.IsInPvP && !pvpPlayer.IsSpectator
                    && (isVanityOrDye || slotId == PlayerItemSlotID.TrashItem || isStoneSlot);

                // Mover algo a esos huecos, o sacarlo, se deshace entero, con el hueco de la mochila
                // que ha cambiado a la vez. Con el kit puesto, lo mismo con los bancos.
                if (PvPTerraStorage.OnSlotChange(pvpPlayer, slotId, current, netId, stack, storageLocked, slotLocked))
                {
                    args.Handled = true;
                    return;
                }
                if (!pvpPlayer.IsInPvP) return;

                // Recogida rechazada: el cliente ya metió el objeto en su inventario y ahora
                // manda los huecos cambiados. Durante un momento, lo que llega con ese objeto (o
                // con monedas, si eran monedas) se deshace con la copia del servidor.
                if (DateTime.UtcNow < pvpPlayer.RejectedPickupUntil
                    && RollBackPickupSlot(pvpPlayer, slotId, current, stack, netId))
                {
                    args.Handled = true;
                    return;
                }

                // Un espectador no puede tocar nada.
                if (pvpPlayer.IsSpectator)
                {
                    args.Handled = true;
                    SyncFullInventory(pvpPlayer.TSPlayer);
                }
            }
        }

        /// <summary>
        /// El objeto que el servidor tiene en un hueco de red de un jugador.
        /// </summary>
        /// <param name="player">El jugador.</param>
        /// <param name="slotId">Hueco de red, tal como llega del cliente.</param>
        /// <returns>El objeto, o <c>null</c> si ese hueco no existe.</returns>
        internal static Item ServerItem(TSPlayer player, short slotId)
        {
            try
            {
                return new PlayerItemSlotID.SlotReference(player.TPlayer, slotId).Item;
            }
            catch (IndexOutOfRangeException)
            {
                return null;
            }
        }

        /// <summary>
        /// Decide si un hueco que llega justo después de una recogida rechazada trae el objeto
        /// recogido y, si es así, le reenvía al cliente lo que el servidor tiene en ese hueco.
        /// </summary>
        /// <remarks>
        /// Mira la mochila (0-58) y la Void Vault, que es donde puede ir lo recogido. Se rechaza un
        /// hueco que gana el objeto recogido (aparece o aumenta); con monedas, cualquier cambio en
        /// las monedas, porque al recogerlas se juntan y cambian de tipo (100 de cobre son 1 de
        /// plata). Un hueco que llega igual que el del servidor, o que solo baja, se deja pasar.
        /// </remarks>
        /// <param name="pvpPlayer">El jugador.</param>
        /// <param name="slotId">Hueco de red.</param>
        /// <param name="current">Lo que el servidor tiene en ese hueco; null si no existe.</param>
        /// <param name="stack">Cantidad que trae.</param>
        /// <param name="netId">Tipo que trae.</param>
        /// <returns><c>true</c> si se ha deshecho.</returns>
        private static bool RollBackPickupSlot(PvPPlayer pvpPlayer, short slotId, Item current, short stack, short netId)
        {
            bool inBackpack = slotId >= 0 && slotId <= 58;
            bool inVoidVault = slotId >= PlayerItemSlotID.Bank4_0 && slotId < PlayerItemSlotID.Bank4_0 + Chest.AbsoluteMaxItemsWeCanEverReachInAChestForNow;
            if (!inBackpack && !inVoidVault) return false;

            if (current == null) return false;
            if (current.type == netId && current.stack == stack) return false;

            int pickedType = pvpPlayer.RejectedPickupType;
            bool pickedCoins = PvPTerraMisc.IsCoin(pickedType);
            bool involvesPicked = netId == pickedType || current.type == pickedType
                || (pickedCoins && (PvPTerraMisc.IsCoin(netId) || PvPTerraMisc.IsCoin(current.type)));
            bool grows = netId != 0 && (netId != current.type || stack > current.stack);
            if (!involvesPicked || !(grows || pickedCoins)) return false;

            NetMessage.SendData((int)PacketTypes.PlayerSlot, -1, -1, null, pvpPlayer.TSPlayer.Index, slotId);
            return true;
        }

        /// <summary>
        /// Reenvía al cliente los huecos 0-98: mochila, monedas, munición, cursor, armadura y
        /// vanidad, tintes, equipo misceláneo y sus tintes.
        /// </summary>
        /// <param name="player">Jugador.</param>
        private static void SyncFullInventory(TSPlayer player)
        {
            // Huecos de red 0-98; no incluye la papelera (499) ni los bancos.
            for (int i = 0; i <= 98; i++)
                NetMessage.SendData((int)PacketTypes.PlayerSlot, -1, -1, null, player.Index, i);
        }

        /// <summary>
        /// TogglePvp (30): en el PvP no se puede cambiar el PvP: se rechaza y se le deja como toca
        /// en su fase: encendido peleando y apagado en la sala de espera o de espectador.
        /// </summary>
        /// <param name="args">Paquete recibido.</param>
        private static void HandlePvPToggle(GetDataEventArgs args)
        {
            var pvpPlayer = PvPterraCore.PvPPlayers[args.Msg.whoAmI];
            if (pvpPlayer == null || pvpPlayer.TSPlayer == null || !pvpPlayer.IsInPvP) return;

            args.Handled = true;
            pvpPlayer.TSPlayer.SendErrorMessage(PvPTerrai18n.GetString("Combat_PvPLocked"));

            // Snap-back: el PvP de su fase y su color de equipo, en el servidor y en los clientes.
            bool shouldBeHostile = pvpPlayer.IsInGlobalPvP || (!pvpPlayer.IsWaitingForMatch && !pvpPlayer.IsSpectator);
            PvPTerraMisc.SyncPvPState(pvpPlayer.TSPlayer, shouldBeHostile, pvpPlayer.Team);
        }

        /// <summary>
        /// PlayerHurtV2 (117): daño a un jugador, con su causa. A un espectador no le llega el daño
        /// de otros jugadores. Si los dos pelean en la misma partida, la víctima y el atacante
        /// quedan en combate (la marca que castiga huir) y se apunta el atacante.
        /// </summary>
        /// <remarks>
        /// En PvP, el paquete lo manda el cliente del atacante. Si la causa dice otro jugador, no
        /// se apunta nada: así un cliente no puede cargarle un golpe a un tercero.
        /// </remarks>
        /// <param name="args">Paquete recibido.</param>
        private static void HandlePlayerDamage(GetDataEventArgs args)
        {
            using (var reader = new BinaryReader(new MemoryStream(args.Msg.readBuffer, args.Index, args.Length)))
            {
                // Víctima y causa del daño.
                byte victimId = reader.ReadByte();
                var deathReason = Terraria.DataStructures.PlayerDeathReason.FromReader(reader);

                // Solo si la causa es un jugador.
                int attackerId = deathReason._sourcePlayerIndex;
                if (attackerId < 0 || attackerId >= Main.maxPlayers || victimId >= Main.maxPlayers) return;

                var victim = PvPterraCore.PvPPlayers[victimId];
                if (victim == null || victim.TSPlayer == null || !victim.IsInPvP) return;

                // Los espectadores no reciben daño de otros jugadores: el juego no lo aplica ni lo
                // reenvía.
                if (victim.IsSpectator)
                {
                    args.Handled = true;
                    return;
                }

                // El atacante tiene que ser quien manda el paquete, y estar en la misma partida.
                if (attackerId != args.Msg.whoAmI) return;
                var attacker = PvPterraCore.PvPPlayers[attackerId];
                if (attacker?.TSPlayer == null || !SameMatch(victim, attacker)) return;

                // Marca de combate de los dos, con el nombre del atacante para la víctima.
                victim.LastCombatTime = DateTime.UtcNow;
                victim.LastAttackerName = attacker.TSPlayer.Name;
                attacker.LastCombatTime = DateTime.UtcNow;
            }
        }

        /// <summary>
        /// PlayerDeathV2 (118), que manda el cliente del que muere. Si lo mató otro jugador de su
        /// partida: racha y anuncios, baja en el ranking y recompensa. Después, sea cual sea la
        /// causa, según el modo y AllowBackOnDeath: en FFA sale de la arena o vuelve al revivir;
        /// por equipos pasa a espectador o vuelve al revivir. En el PvP Global revive y sigue. Por
        /// último se mira si la partida ha terminado.
        /// </summary>
        /// <remarks>
        /// <para>
        /// El muerto es quien manda el paquete (args.Msg.whoAmI), como hace el juego: el número de
        /// jugador que viene dentro no se usa, para que nadie pueda cargarle su muerte a otro.
        /// </para>
        /// <para>
        /// La causa también la pone el cliente: solo se le da la baja a otro jugador si es el
        /// último que le hizo daño, en su misma partida, y la víctima sigue en combate.
        /// </para>
        /// </remarks>
        /// <param name="args">Paquete recibido.</param>
        private static void HandlePlayerDeath(GetDataEventArgs args)
        {
            var victim = PvPterraCore.PvPPlayers[args.Msg.whoAmI];
            if (victim == null || victim.TSPlayer == null || !victim.IsInPvP) return;

            // Las muertes en la sala de espera o de espectador (lava, caídas...) no tocan la
            // partida.
            if (victim.IsWaitingForMatch || victim.IsSpectator) return;

            int claimedKiller;
            using (var reader = new BinaryReader(new MemoryStream(args.Msg.readBuffer, args.Index, args.Length)))
            {
                reader.ReadByte();
                var deathReason = Terraria.DataStructures.PlayerDeathReason.FromReader(reader);
                claimedKiller = deathReason._sourcePlayerIndex;
            }

            // 1. Quién le mató, si fue otro jugador de su partida y es el último que le hizo daño.
            PvPPlayer killer = null;
            if (claimedKiller >= 0 && claimedKiller < Main.maxPlayers && claimedKiller != victim.Index)
            {
                var candidate = PvPterraCore.PvPPlayers[claimedKiller];
                if (candidate?.TSPlayer != null && candidate.TSPlayer.Active && SameMatch(victim, candidate)
                    && victim.InCombat && victim.LastAttackerName == candidate.TSPlayer.Name)
                {
                    killer = candidate;
                }
            }

            // 2. Racha, anuncios, ranking y recompensa.
            if (killer != null)
            {
                killer.KillStreak++;
                CheckAndBroadcastStreak(killer);

                // Si el muerto llevaba una racha de 3 o más, se anuncia quién la cortó.
                if (victim.KillStreak >= 3)
                {
                    Announce(killer, PvPTerrai18n.GetString("Streak_End", killer.TSPlayer.Name, victim.TSPlayer.Name), 255, 100, 100);
                }

                RegisterKill(killer, victim);
            }
            victim.KillStreak = 0;

            // 3. En el PvP Global no se sale de nada: revive y sigue.
            if (victim.IsInGlobalPvP) return;

            // 4. Qué pasa con el muerto en la arena, según el modo y AllowBackOnDeath.
            var rules = PvPTerraJson.GetArenaRules(victim.CurrentRegion);
            bool isFFA = rules != null && rules.IsFFA;
            bool allowBack = rules?.AllowBackOnDeath ?? PvPTerraJson.Config.AllowBackOnDeath;
            string deathRegion = victim.CurrentRegion;

            if (isFFA)
            {
                if (!allowBack)
                {
                    // FFA sin reingreso: sale de la arena; recupera su inventario al revivir.
                    PvPTerraMatch.RemoveFromArena(victim);
                }
                else
                {
                    // Con reingreso: al revivir vuelve al centro de la arena.
                    victim.PendingRespawnTeleport = true;
                }
            }
            else
            {
                // Por equipos: sin reingreso pasa a espectador y pierde la entrada; con él, vuelve.
                // Si llevaba el kit, lo cambia por el inventario de espectador al revivir; el suyo
                // sigue guardado hasta que salga o acabe la partida.
                if (!allowBack)
                {
                    victim.IsSpectator = true;
                    victim.EscrowPaid = 0;
                    PvPTerraInventory.PersistState(victim);
                }
                else
                {
                    victim.PendingRespawnTeleport = true;
                }
            }

            // 5. CheckMatchWinner cuenta los vivos con TPlayer.dead, que el juego pone al aplicar
            // este paquete, después del hook: por eso se mira en el siguiente tick, en el hilo
            // principal.
            PvPTerraScheduler.Schedule(0, () => PvPTerraMatch.CheckMatchWinner(deathRegion));
        }

        /// <summary>
        /// Envía un anuncio a la partida de un jugador: a los de su arena o a todo el PvP Global.
        /// </summary>
        private static void Announce(PvPPlayer player, string message, byte r, byte g, byte b)
        {
            if (player.IsInGlobalPvP)
                PvPTerraMisc.BroadcastToGlobal(message, r, g, b);
            else
                PvPTerraMisc.BroadcastToRegion(player.CurrentRegion, message, r, g, b);
        }

        /// <summary>
        /// Anuncia en la partida del que mató las rachas de 3, 5, 10, 15 y 20 bajas.
        /// </summary>
        /// <param name="killer">El que acaba de sumar una baja.</param>
        private static void CheckAndBroadcastStreak(PvPPlayer killer)
        {
            string message = "";
            switch (killer.KillStreak)
            {
                case 3: message = PvPTerrai18n.GetString("Streak_3", killer.TSPlayer.Name); break;
                case 5: message = PvPTerrai18n.GetString("Streak_5", killer.TSPlayer.Name); break;
                case 10: message = PvPTerrai18n.GetString("Streak_10", killer.TSPlayer.Name); break;
                case 15: message = PvPTerrai18n.GetString("Streak_15", killer.TSPlayer.Name); break;
                case 20: message = PvPTerrai18n.GetString("Streak_20", killer.TSPlayer.Name); break;
            }

            if (!string.IsNullOrEmpty(message))
                Announce(killer, message, 255, 215, 0);
        }

        /// <summary>
        /// Registra una baja: en el ranking y con su recompensa, si cuenta (la misma pareja no
        /// cuenta dos veces en 5 minutos), y en el registro de bajas. La usan las muertes y las
        /// desconexiones en combate.
        /// </summary>
        /// <param name="killer">Quien mató (o el último atacante de quien se desconecta).</param>
        /// <param name="victim">El muerto.</param>
        public static void RegisterKill(PvPPlayer killer, PvPPlayer victim)
        {
            string region = victim.IsInGlobalPvP ? string.Empty : victim.CurrentRegion;
            string killerAccount = killer.TSPlayer.Account?.Name ?? killer.TSPlayer.Name;
            string victimAccount = victim.TSPlayer.Account?.Name ?? victim.TSPlayer.Name;

            bool counts = PvPterraCore.Database.RegisterKill(killerAccount, victimAccount, region);
            int paid = counts ? GiveKillReward(killer, victim, killerAccount) : 0;

            string place = victim.IsInGlobalPvP ? PvPTerrai18n.GetString("Misc_GlobalPvP") : region;
            WriteLog(PvPTerrai18n.GetString("Log_DeathEntry", killer.TSPlayer.Name, victim.TSPlayer.Name, place,
                counts ? PvPTerraMisc.CopperToText(paid) : PvPTerrai18n.GetString("Log_FarmedKill")));
        }

        /// <summary>
        /// Da la baja de quien deja el combate, al salir de la arena o al desconectarse, a su
        /// último atacante, si sigue conectado: ranking, recompensa y aviso.
        /// </summary>
        /// <remarks>
        /// Hay que llamarla antes de <see cref="PvPPlayer.ResetPvPState"/>, que borra la arena y el
        /// último atacante.
        /// </remarks>
        /// <param name="victim">Quien deja el combate.</param>
        /// <returns>Quien se lleva la baja, o <c>null</c> si no es para nadie.</returns>
        public static PvPPlayer CreditLastAttacker(PvPPlayer victim)
        {
            if (string.IsNullOrEmpty(victim.LastAttackerName)) return null;

            var killer = PvPterraCore.PvPPlayers.FirstOrDefault(p => p?.TSPlayer != null && p.TSPlayer.Active
                && p.TSPlayer.Name == victim.LastAttackerName);
            if (killer == null) return null;

            RegisterKill(killer, victim);
            killer.TSPlayer.SendSuccessMessage(PvPTerrai18n.GetString("Core_FleeReward", victim.TSPlayer.Name));
            return killer;
        }

        /// <summary>
        /// Paga la recompensa por una baja que cuenta: la de la partida del muerto, con los
        /// rendimientos decrecientes. Con el kit puesto va a PendingCoinReward y se paga al
        /// devolverle su inventario; sin kit, se le da al momento. Avisa al que mató y le pone
        /// encima los textos flotantes de los puntos y del dinero.
        /// </summary>
        /// <param name="killer">Quien cobra.</param>
        /// <param name="victim">El muerto; su partida decide la recompensa.</param>
        /// <param name="killerAccount">Cuenta de quien cobra.</param>
        /// <returns>Lo pagado, en cobre.</returns>
        private static int GiveKillReward(PvPPlayer killer, PvPPlayer victim, string killerAccount)
        {
            var killerTS = killer.TSPlayer;

            // "+1 pts" en verde, 32 píxeles más arriba: la baja ha contado.
            ShowCombatText(killerTS, "+1 pts", new Microsoft.Xna.Framework.Color(50, 255, 50), -32f);

            var rules = PvPterraCore.GetRules(victim);
            int baseReward = rules?.RewardCopper ?? 0;
            if (baseReward <= 0) return 0;

            // Rendimientos decrecientes: a partir de la cuarta recompensa en 2 minutos, un 25 %
            // menos cada vez, hasta 0.
            int reward = (int)Math.Round(baseReward * TakeRewardFactor(killerAccount));
            if (reward <= 0)
            {
                killerTS.SendInfoMessage(PvPTerrai18n.GetString("Combat_KillRewardExhausted"));
                return 0;
            }

            // Con el kit puesto, a la cuenta pendiente: lo que entrase ahora en el inventario del
            // kit se perdería al devolverle el suyo.
            if (killer.HasSavedInventory)
            {
                killer.PendingCoinReward += reward;
                PvPTerraInventory.PersistState(killer);
            }
            else
            {
                PvPTerraInventory.InjectCoins(killerTS, reward);
            }

            // Aviso, con los iconos de las monedas, y la cantidad en dorado sobre el jugador.
            killerTS.SendSuccessMessage(PvPTerrai18n.GetString("Combat_KillReward",
                PvPTerraMisc.CopperToIconTag(reward), victim.TSPlayer.Name));
            ShowCombatText(killerTS, "+" + PvPTerraMisc.CopperToText(reward), new Microsoft.Xna.Framework.Color(255, 215, 0), 0f);
            return reward;
        }

        /// <summary>
        /// Apunta una recompensa cobrada y devuelve el factor que le toca: 1 para las tres
        /// primeras en 2 minutos, y 0,75, 0,5, 0,25 y 0 para las siguientes.
        /// </summary>
        /// <param name="killerAccount">Cuenta de quien cobra.</param>
        /// <returns>El factor.</returns>
        private static double TakeRewardFactor(string killerAccount)
        {
            DateTime now = DateTime.UtcNow;
            TimeSpan window = TimeSpan.FromMinutes(2);

            // Se olvidan las cuentas sin recompensas recientes.
            foreach (var key in _recentRewards.Where(kv => kv.Value.All(t => now - t > window)).Select(kv => kv.Key).ToList())
                _recentRewards.Remove(key);

            if (!_recentRewards.TryGetValue(killerAccount, out var times))
                _recentRewards[killerAccount] = times = new List<DateTime>();
            times.RemoveAll(t => now - t > window);

            int previous = times.Count;
            times.Add(now);
            return previous < 3 ? 1.0 : Math.Max(0.0, 1.0 - 0.25 * (previous - 2));
        }

        /// <summary>
        /// Texto flotante sobre un jugador, para todos los clientes (paquete 119). El color va
        /// empaquetado en un entero (PackedValue), en el parámetro number.
        /// </summary>
        private static void ShowCombatText(TSPlayer player, string text, Microsoft.Xna.Framework.Color color, float offsetY)
        {
            NetMessage.SendData((int)PacketTypes.CreateCombatTextExtended, -1, -1,
                Terraria.Localization.NetworkText.FromLiteral(text),
                (int)color.PackedValue,
                player.TPlayer.position.X,
                player.TPlayer.position.Y + offsetY);
        }

        /// <summary>
        /// Añade una línea, con la fecha y la hora del servidor, al registro de bajas
        /// (PvPterraConfig/pvpterra.log). Si no se puede escribir, se avisa en la consola.
        /// </summary>
        /// <param name="line">Línea, ya traducida.</param>
        public static void WriteLog(string line)
        {
            try
            {
                Directory.CreateDirectory(PvPTerraJson.ConfigDirectory);
                File.AppendAllText(PvPTerraJson.LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {line}{Environment.NewLine}");
            }
            catch (Exception ex)
            {
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_WriteError", ex.Message));
            }
        }

        /// <summary>
        /// ItemDrop (21). Con el índice 400 el cliente pide crear un objeto en el suelo (tirarlo):
        /// si no se deja tirar, se rechaza. Con el índice de un objeto que ya existe y menos
        /// cantidad, lo está recogiendo: si no se deja recoger, se rechaza también. Cuando lo recoge
        /// entero manda un SyncItemDespawn (151), que solo lleva el índice.
        /// </summary>
        /// <param name="args">Paquete recibido.</param>
        private static void HandleItemDropOrPickup(GetDataEventArgs args)
        {
            var pvpPlayer = PvPterraCore.PvPPlayers[args.Msg.whoAmI];
            if (pvpPlayer == null || pvpPlayer.TSPlayer == null || !pvpPlayer.IsInPvP) return;

            // Las reglas de su arena o del PvP Global.
            var rules = PvPterraCore.GetRules(pvpPlayer);
            if (rules == null) return;

            short itemIndex, stack, netId;
            using (var reader = new BinaryReader(new MemoryStream(args.Msg.readBuffer, args.Index, args.Length)))
            {
                itemIndex = reader.ReadInt16();
                if (args.MsgID == PacketTypes.SyncItemDespawn)
                {
                    stack = 0;
                    netId = 0;
                }
                else
                {
                    // Posición (x, y), velocidad (x, y), cantidad, prefijo, opciones y tipo.
                    reader.ReadSingle(); reader.ReadSingle();
                    reader.ReadSingle(); reader.ReadSingle();
                    stack = reader.ReadInt16();
                    reader.ReadByte();
                    reader.ReadByte();
                    netId = reader.ReadInt16();
                }
            }

            // 400: el índice con que el cliente pide un objeto nuevo (Player.DropSelectedItem).
            if (itemIndex == 400)
            {
                // Aunque se deje tirar, no lo que se acaba de devolver a su sitio: lo duplicaría.
                if (rules.AllowDrop && !PvPTerraStorage.IsHeld(pvpPlayer, netId)) return;

                args.Handled = true;
                pvpPlayer.TSPlayer.SendErrorMessage(PvPTerrai18n.GetString("Combat_DropLocked"));

                // Snap-back: mochila, monedas, munición y cursor (0-58).
                for (int i = 0; i < 59; i++)
                    NetMessage.SendData((int)PacketTypes.PlayerSlot, -1, -1, null, pvpPlayer.TSPlayer.Index, i);
                return;
            }

            // Otro índice: recoger.
            if (!IsPickupLocked(pvpPlayer)) return;
            RejectPickup(args, pvpPlayer, itemIndex, stack, netId);
        }

        /// <summary>
        /// Rechaza que un jugador recoja un objeto del suelo, salvo los que la Encumbering Stone
        /// también deja recoger (corazones, estrellas, nébulas...). Es el segundo candado: lo normal
        /// es que el servidor no se lo reserve (<see cref="OnSendData"/>) y no llegue a intentarlo.
        /// Queda para el que ya iba a recogerlo cuando empezó a pelear.
        /// </summary>
        /// <remarks>
        /// El cliente ya ha metido el objeto en su inventario: el objeto se le vuelve a mandar al
        /// suelo, se le reenvía la mochila y, durante 1,5 s, los huecos que mande con ese objeto se
        /// deshacen (<see cref="RollBackPickupSlot"/>). Además, durante 5 s, el objeto no puede
        /// volver a ser suyo (grabDelayPlayer y grabDelayTime): el servidor no se lo reserva y su
        /// cliente no lo intenta recoger.
        /// </remarks>
        private static void RejectPickup(GetDataEventArgs args, PvPPlayer pvpPlayer, short itemIndex, short stack, short netId)
        {
            if (itemIndex < 0 || itemIndex >= Main.maxItems) return;
            var worldItem = Main.item[itemIndex];
            if (worldItem == null || !worldItem.active || worldItem.type == 0) return;

            // Solo si es recoger: el objeto llega vacío o con menos cantidad.
            bool isPickup = netId == 0 || (netId == worldItem.type && stack < worldItem.stack);
            if (!isPickup) return;
            if (ItemID.Sets.IgnoresEncumberingStone[worldItem.type]) return;

            args.Handled = true;
            int index = pvpPlayer.TSPlayer.Index;

            // 1. Lo que el cliente mande ahora con ese objeto se deshace.
            pvpPlayer.RejectedPickupType = worldItem.type;
            pvpPlayer.RejectedPickupUntil = DateTime.UtcNow.AddSeconds(1.5);

            // 2. El objeto se queda sin dueño, como cuando un jugador renuncia a él (paquete 39):
            // con el contador de la reserva a 0, para que el servidor le busque otro. Durante 5 s
            // (300 ticks) no puede volver a ser suyo: el servidor se lo salta al buscar dueño y su
            // cliente no lo intenta recoger. Se le vuelve a mandar el objeto al suelo, y a todos
            // que no tiene dueño y la espera (el paquete 22 lleva las dos cosas).
            worldItem.playerIndexTheItemIsReservedFor = 255;
            worldItem.timeSinceTheItemHasBeenReservedForSomeone = 0;
            worldItem.grabDelayPlayer = index;
            worldItem.grabDelayTime = 300;
            NetMessage.SendData((int)PacketTypes.ItemDrop, index, -1, null, itemIndex);
            NetMessage.SendData((int)PacketTypes.ItemOwner, -1, -1, null, itemIndex);

            // 3. Su mochila, como la tiene el servidor (sin el objeto).
            for (int i = 0; i < 59; i++)
                NetMessage.SendData((int)PacketTypes.PlayerSlot, -1, -1, null, index, i);

            // 4. Aviso, como mucho cada 3 s.
            if ((DateTime.UtcNow - pvpPlayer.LastPickupNotice).TotalSeconds >= 3)
            {
                pvpPlayer.LastPickupNotice = DateTime.UtcNow;
                pvpPlayer.TSPlayer.SendErrorMessage(PvPTerrai18n.GetString("Combat_PickupLocked"));
            }
        }
    }
}
