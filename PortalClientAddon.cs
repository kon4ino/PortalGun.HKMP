using System;
using System.Collections.Generic;
using System.Linq;
using Hkmp.Api.Client;
using Hkmp.Api.Client.Networking;
using Hkmp.Networking.Packet;
using Hkmp.Networking.Packet.Data;
using PortalGun.HKMP.Network;
using PortalGun.Portals;
using UnityEngine;

namespace PortalGun.HKMP
{
    internal sealed class PortalClientAddon : ClientAddon
    {
        private const string OwnerPrefix = "hkmp:";

        protected override string Name => PortalGunHkmpMod.AddonName;
        protected override string Version => PortalGunHkmpMod.AddonVersion;
        public override bool NeedsNetwork => true;

        private IClientAddonNetworkSender<PortalServerPacket> sender;
        private readonly SeqFilter seqFilter = new();
        private readonly HashSet<ushort> knownPlayers = new();
        private ushort? myId;
        private uint nextSeq = 1;

        public override void Initialize(IClientApi clientApi)
        {
            sender = clientApi.NetClient.GetNetworkSender<PortalServerPacket>(this);

            var receiver = clientApi.NetClient.GetNetworkReceiver<PortalClientPacket>(this, CreatePacket);
            receiver.RegisterPacketHandler<SessionInfo>(PortalClientPacket.Session, OnSession);
            receiver.RegisterPacketHandler<PacketDataCollection<PortalEvent>>(PortalClientPacket.PortalEvents, OnPortalEvents);

            clientApi.ClientManager.ConnectEvent += OnConnect;
            clientApi.ClientManager.DisconnectEvent += OnDisconnect;
            clientApi.ClientManager.PlayerDisconnectEvent += player => ForgetPlayer(player.Id);

            PortalSync.LocalPlaced += OnLocalPlaced;
            PortalSync.LocalRemoved += OnLocalRemoved;
            PortalSync.LocalCleared += OnLocalCleared;
        }

        private static IPacketData CreatePacket(PortalClientPacket id)
        {
            switch (id)
            {
                case PortalClientPacket.Session:
                    return new SessionInfo();
                case PortalClientPacket.PortalEvents:
                    return new PacketDataCollection<PortalEvent>();
                default:
                    return null;
            }
        }

        #region ПОДКЛЮЧЕНИЕ
        private void OnConnect()
        {
            Send(() => sender.SendSingleData(PortalServerPacket.Hello, new Hello()));

            foreach (PortalRecord record in PortalManager.Records.Where(record => record.IsLocal).ToList())
                OnLocalPlaced(record);
        }

        private void OnDisconnect()
        {
            foreach (ushort player in knownPlayers)
                PortalManager.ClearRemoteRecords(OwnerOf(player));

            knownPlayers.Clear();
            seqFilter.Clear();
            myId = null;

            PortalRules.PrivatePortals = false;
            PortalColors.SetProvider(null);
        }

        private void OnSession(SessionInfo session)
        {
            myId = session.YourId;
            PortalRules.PrivatePortals = session.PrivatePortals;
            PortalColors.SetProvider(ColorFor);
        }

        private void ForgetPlayer(ushort player)
        {
            PortalManager.ClearRemoteRecords(OwnerOf(player));
            seqFilter.Forget(player);
            knownPlayers.Remove(player);
        }
        #endregion ПОДКЛЮЧЕНИЕ

        #region МОИ ПОРТАЛЫ
        private void OnLocalPlaced(PortalRecord record)
        {
            SendEvent(new PortalEvent
            {
                Kind = PortalEventKind.Placed,
                Blue = record.Blue,
                Scene = record.Scene,
                X = record.X,
                Y = record.Y,
                NX = record.NX,
                NY = record.NY,
                EntryGate = record.EntryGate ?? ""
            });
        }

        private void OnLocalRemoved(bool blue) => SendEvent(new PortalEvent { Kind = PortalEventKind.Removed, Blue = blue });

        private void OnLocalCleared() => SendEvent(new PortalEvent { Kind = PortalEventKind.Cleared });

        private void SendEvent(PortalEvent portalEvent)
        {
            Send(() =>
            {
                portalEvent.Seq = nextSeq++;
                sender.SendCollectionData(PortalServerPacket.PortalEvents, portalEvent);
            });
        }

        private void Send(Action send)
        {
            if (!ClientApi.NetClient.IsConnected)
                return;

            try
            {
                send();
            }
            catch (Exception e)
            {
                Logger.Warn($"[PortalGun] failed to send data: {e.Message}");
            }
        }
        #endregion МОИ ПОРТАЛЫ

        #region ЧУЖИЕ ПОРТАЛЫ
        private void OnPortalEvents(PacketDataCollection<PortalEvent> events)
        {
            foreach (PortalEvent portalEvent in events.DataInstances.OfType<PortalEvent>())
                Apply(portalEvent);
        }

        private void Apply(PortalEvent portalEvent)
        {
            ushort player = portalEvent.PlayerId;
            if (player == myId)
                return;

            knownPlayers.Add(player);
            string owner = OwnerOf(player);

            switch (portalEvent.Kind)
            {
                case PortalEventKind.Placed:
                    if (seqFilter.Accept(player, portalEvent.Blue, portalEvent.Seq))
                        PortalManager.SetRemoteRecord(ToRecord(owner, portalEvent));
                    break;

                case PortalEventKind.Removed:
                    if (seqFilter.Accept(player, portalEvent.Blue, portalEvent.Seq))
                        PortalManager.RemoveRemoteRecord(owner, portalEvent.Blue);
                    break;

                case PortalEventKind.Cleared:
                    if (seqFilter.Accept(player, true, portalEvent.Seq))
                        PortalManager.RemoveRemoteRecord(owner, true);
                    if (seqFilter.Accept(player, false, portalEvent.Seq))
                        PortalManager.RemoveRemoteRecord(owner, false);
                    break;
            }
        }

        private static PortalRecord ToRecord(string owner, PortalEvent portalEvent)
        {
            return new PortalRecord
            {
                Owner = owner,
                Blue = portalEvent.Blue,
                Scene = portalEvent.Scene,
                X = portalEvent.X,
                Y = portalEvent.Y,
                NX = portalEvent.NX,
                NY = portalEvent.NY,
                EntryGate = string.IsNullOrEmpty(portalEvent.EntryGate) ? null : portalEvent.EntryGate
            };
        }
        #endregion ЧУЖИЕ ПОРТАЛЫ

        #region ЦВЕТА
        private static string OwnerOf(ushort player) => OwnerPrefix + player;

        private Color ColorFor(string owner, bool blue)
        {
            int slot = owner == PortalRecord.LocalOwner ? (myId ?? 0) : SlotOf(owner);
            return PlayerColors.For(slot, blue);
        }

        private static int SlotOf(string owner)
        {
            if (owner != null && owner.StartsWith(OwnerPrefix) && ushort.TryParse(owner.Substring(OwnerPrefix.Length), out ushort player))
                return player;
            return 0;
        }
        #endregion ЦВЕТА
    }
}
