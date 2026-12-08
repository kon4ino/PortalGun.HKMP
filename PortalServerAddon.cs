using System.Collections.Generic;
using System.Linq;
using Hkmp.Api.Server;
using Hkmp.Api.Server.Networking;
using Hkmp.Networking.Packet;
using Hkmp.Networking.Packet.Data;
using PortalGun.HKMP.Network;
using PortalGun.Portals;

namespace PortalGun.HKMP
{
    internal sealed class PortalServerAddon : ServerAddon
    {
        protected override string Name => PortalGunHkmpMod.AddonName;
        protected override string Version => PortalGunHkmpMod.AddonVersion;
        public override bool NeedsNetwork => true;

        private IServerAddonNetworkSender<PortalClientPacket> sender;
        private readonly SeqFilter seqFilter = new();
        private readonly Dictionary<(ushort player, bool blue), PortalEvent> placed = new();

        public override void Initialize(IServerApi serverApi)
        {
            sender = serverApi.NetServer.GetNetworkSender<PortalClientPacket>(this);

            var receiver = serverApi.NetServer.GetNetworkReceiver<PortalServerPacket>(this, CreatePacket);
            receiver.RegisterPacketHandler<Hello>(PortalServerPacket.Hello, (player, _) => OnHello(player));
            receiver.RegisterPacketHandler<PacketDataCollection<PortalEvent>>(PortalServerPacket.PortalEvents, OnPortalEvents);

            serverApi.ServerManager.PlayerDisconnectEvent += player => ForgetPlayer(player.Id);
            PortalSync.HostSettingsChanged += SendSessionToEveryone;
        }

        private static IPacketData CreatePacket(PortalServerPacket id)
        {
            switch (id)
            {
                case PortalServerPacket.Hello:
                    return new Hello();
                case PortalServerPacket.PortalEvents:
                    return new PacketDataCollection<PortalEvent>();
                default:
                    return null;
            }
        }

        private void OnHello(ushort player)
        {
            ForgetDisconnectedPlayers();
            SendSession(player);

            foreach (var pair in placed)
            {
                if (pair.Key.player != player)
                    sender.SendCollectionData(PortalClientPacket.PortalEvents, pair.Value, player);
            }
        }

        private void OnPortalEvents(ushort player, PacketDataCollection<PortalEvent> events)
        {
            ushort[] others = ConnectedPlayers().Where(id => id != player).ToArray();

            foreach (PortalEvent portalEvent in events.DataInstances.OfType<PortalEvent>())
            {
                portalEvent.PlayerId = player;
                Remember(portalEvent);

                if (others.Length > 0)
                    sender.SendCollectionData(PortalClientPacket.PortalEvents, portalEvent, others);
            }
        }

        private void Remember(PortalEvent portalEvent)
        {
            ushort player = portalEvent.PlayerId;

            switch (portalEvent.Kind)
            {
                case PortalEventKind.Placed:
                    if (seqFilter.Accept(player, portalEvent.Blue, portalEvent.Seq))
                        placed[(player, portalEvent.Blue)] = portalEvent;
                    break;

                case PortalEventKind.Removed:
                    if (seqFilter.Accept(player, portalEvent.Blue, portalEvent.Seq))
                        placed.Remove((player, portalEvent.Blue));
                    break;

                case PortalEventKind.Cleared:
                    if (seqFilter.Accept(player, true, portalEvent.Seq))
                        placed.Remove((player, true));
                    if (seqFilter.Accept(player, false, portalEvent.Seq))
                        placed.Remove((player, false));
                    break;
            }
        }

        private void ForgetPlayer(ushort player)
        {
            seqFilter.Forget(player);
            placed.Remove((player, true));
            placed.Remove((player, false));
        }

        private void ForgetDisconnectedPlayers()
        {
            var connected = new HashSet<ushort>(ConnectedPlayers());
            List<ushort> gone = placed.Keys.Select(key => key.player).Where(player => !connected.Contains(player)).Distinct().ToList();

            foreach (ushort player in gone)
                ForgetPlayer(player);
        }

        private IEnumerable<ushort> ConnectedPlayers() => ServerApi.ServerManager.Players.Select(player => player.Id);

        #region НАСТРОЙКИ ХОСТА
        private void SendSessionToEveryone()
        {
            if (!ServerApi.NetServer.IsStarted)
                return;

            foreach (ushort player in ConnectedPlayers())
                SendSession(player);
        }

        private void SendSession(ushort player)
        {
            var session = new SessionInfo
            {
                YourId = player,
                PrivatePortals = PortalGunMod.GS.PrivatePortals
            };
            sender.SendSingleData(PortalClientPacket.Session, session, player);
        }
        #endregion НАСТРОЙКИ ХОСТА
    }
}
