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
        private readonly Dictionary<ushort, byte> colorSlots = new();
        private RemoteGuns remoteGuns;

        public override void Initialize(IClientApi clientApi)
        {
            sender = clientApi.NetClient.GetNetworkSender<PortalServerPacket>(this);

            var receiver = clientApi.NetClient.GetNetworkReceiver<PortalClientPacket>(this, CreatePacket);
            receiver.RegisterPacketHandler<SessionInfo>(PortalClientPacket.Session, OnSession);
            receiver.RegisterPacketHandler<PortalEvent>(PortalClientPacket.PortalEvents, Apply);
            receiver.RegisterPacketHandler<GunState>(PortalClientPacket.GunState, OnGunState);
            receiver.RegisterPacketHandler<GunShot>(PortalClientPacket.GunShots, OnGunShot);

            clientApi.ClientManager.ConnectEvent += OnConnect;
            clientApi.ClientManager.DisconnectEvent += OnDisconnect;
            clientApi.ClientManager.PlayerDisconnectEvent += player => ForgetPlayer(player.Id);

            PortalSync.LocalPlaced += OnLocalPlaced;
            PortalSync.LocalRemoved += OnLocalRemoved;
            PortalSync.LocalCleared += OnLocalCleared;

            RemoteGuns.LocalStateChanged += OnLocalGunState;
            RemoteGuns.LocalShot += OnLocalShot;
        }

        private static IPacketData CreatePacket(PortalClientPacket id)
        {
            switch (id)
            {
                case PortalClientPacket.Session:
                    return new SessionInfo();
                case PortalClientPacket.PortalEvents:
                    return new PacketDataCollection<PortalEvent>();
                case PortalClientPacket.GunState:
                    return new PacketDataCollection<GunState>();
                case PortalClientPacket.GunShots:
                    return new PacketDataCollection<GunShot>();
                default:
                    return null;
            }
        }

        #region ПОДКЛЮЧЕНИЕ
        private void OnConnect()
        {
            Send(() => sender.SendSingleData(PortalServerPacket.Hello, new Hello()));

            remoteGuns = RemoteGuns.Create(ClientApi.ClientManager, OwnerOf);
            remoteGuns.ResendLocalState();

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
            colorSlots.Clear();
            remoteGuns?.ForgetAll();

            PortalRules.PrivatePortals = false;
            PortalColors.SetProvider(null);
        }

        private void OnSession(SessionInfo session)
        {
            myId = session.YourId;
            PortalRules.PrivatePortals = session.PrivatePortals;

            colorSlots.Clear();
            foreach (var pair in session.ColorSlots)
                colorSlots[pair.Key] = pair.Value;

            PortalColors.SetProvider(ColorFor);
        }

        private void ForgetPlayer(ushort player)
        {
            PortalManager.ClearRemoteRecords(OwnerOf(player));
            seqFilter.Forget(player);
            knownPlayers.Remove(player);
            remoteGuns?.Forget(player);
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

        #region ПУШКА
        private void OnLocalGunState(GunState state)
        {
            Send(() => sender.SendSingleData(PortalServerPacket.GunState, state));
        }

        private void OnLocalShot(GunShot shot)
        {
            Send(() => sender.SendCollectionData(PortalServerPacket.GunShots, shot));
        }

        private void OnGunState(GunState state)
        {
            if (state.PlayerId == myId)
                return;
            remoteGuns?.SetState(state);
        }

        private void OnGunShot(GunShot shot)
        {
            if (shot.PlayerId == myId)
                return;
            remoteGuns?.Fire(shot);
        }
        #endregion ПУШКА

        #region ЦВЕТА
        private static string OwnerOf(ushort player) => OwnerPrefix + player;

        private Color ColorFor(string owner, bool blue)
        {
            ushort? player = owner == PortalRecord.LocalOwner ? myId : PlayerOf(owner);
            return PlayerColors.For(SlotOf(player), blue);
        }

        private int SlotOf(ushort? player)
        {
            if (player == null)
                return 0;
            if (colorSlots.TryGetValue(player.Value, out byte slot))
                return slot;
            return player.Value;
        }

        private static ushort? PlayerOf(string owner)
        {
            if (owner != null && owner.StartsWith(OwnerPrefix) && ushort.TryParse(owner.Substring(OwnerPrefix.Length), out ushort player))
                return player;
            return null;
        }
        #endregion ЦВЕТА
    }
}
