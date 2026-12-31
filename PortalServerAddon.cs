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
        private readonly Dictionary<ushort, GunState> guns = new();
        private readonly Dictionary<ushort, byte> colorSlots = new();

        public override void Initialize(IServerApi serverApi)
        {
            sender = serverApi.NetServer.GetNetworkSender<PortalClientPacket>(this);

            var receiver = serverApi.NetServer.GetNetworkReceiver<PortalServerPacket>(this, CreatePacket);
            receiver.RegisterPacketHandler<Hello>(PortalServerPacket.Hello, (player, _) => OnHello(player));
            receiver.RegisterPacketHandler<PortalEvent>(PortalServerPacket.PortalEvents, OnPortalEvent);
            receiver.RegisterPacketHandler<GunState>(PortalServerPacket.GunState, OnGunState);
            receiver.RegisterPacketHandler<GunShot>(PortalServerPacket.GunShots, OnGunShot);

            serverApi.ServerManager.PlayerDisconnectEvent += player => OnPlayerLeft(player.Id);
            PortalSync.HostSettingsChanged += () => SendSessionToEveryone();
        }

        private static IPacketData CreatePacket(PortalServerPacket id)
        {
            switch (id)
            {
                case PortalServerPacket.Hello:
                    return new Hello();
                case PortalServerPacket.PortalEvents:
                    return new PacketDataCollection<PortalEvent>();
                case PortalServerPacket.GunState:
                    return new GunState();
                case PortalServerPacket.GunShots:
                    return new PacketDataCollection<GunShot>();
                default:
                    return null;
            }
        }

        private void OnHello(ushort player)
        {
            ForgetDisconnectedPlayers();
            GiveColorSlot(player);
            SendSessionToEveryone();

            foreach (var pair in placed)
            {
                if (pair.Key.player != player)
                    sender.SendCollectionData(PortalClientPacket.PortalEvents, pair.Value, player);
            }

            foreach (var pair in guns)
            {
                if (pair.Key != player)
                    sender.SendCollectionData(PortalClientPacket.GunState, pair.Value, player);
            }
        }

        private void OnPortalEvent(ushort player, PortalEvent portalEvent)
        {
            portalEvent.PlayerId = player;
            Remember(portalEvent);

            ushort[] others = ConnectedPlayers().Where(id => id != player).ToArray();
            if (others.Length > 0)
                sender.SendCollectionData(PortalClientPacket.PortalEvents, portalEvent, others);
        }

        private void OnGunState(ushort player, GunState state)
        {
            state.PlayerId = player;
            guns[player] = state;

            ushort[] others = OthersThan(player);
            if (others.Length > 0)
                sender.SendCollectionData(PortalClientPacket.GunState, state, others);
        }

        private void OnGunShot(ushort player, GunShot shot)
        {
            shot.PlayerId = player;

            ushort[] others = OthersThan(player);
            if (others.Length > 0)
                sender.SendCollectionData(PortalClientPacket.GunShots, shot, others);
        }

        private ushort[] OthersThan(ushort player) => ConnectedPlayers().Where(id => id != player).ToArray();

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

        private void OnPlayerLeft(ushort player)
        {
            ForgetPlayer(player);
            SendSessionToEveryone(except: player);
        }

        private void ForgetPlayer(ushort player)
        {
            seqFilter.Forget(player);
            placed.Remove((player, true));
            placed.Remove((player, false));
            guns.Remove(player);
            colorSlots.Remove(player);
        }

        private void ForgetDisconnectedPlayers()
        {
            var connected = new HashSet<ushort>(ConnectedPlayers());

            var known = new HashSet<ushort>();
            foreach (var key in placed.Keys)
                known.Add(key.player);
            foreach (ushort player in guns.Keys)
                known.Add(player);
            foreach (ushort player in colorSlots.Keys)
                known.Add(player);

            foreach (ushort player in known)
            {
                if (!connected.Contains(player))
                    ForgetPlayer(player);
            }
        }

        private void GiveColorSlot(ushort player)
        {
            if (colorSlots.ContainsKey(player))
                return;

            byte slot = 0;
            while (colorSlots.ContainsValue(slot))
                slot++;

            colorSlots[player] = slot;
        }

        private IEnumerable<ushort> ConnectedPlayers() => ServerApi.ServerManager.Players.Select(player => player.Id);

        #region НАСТРОЙКИ ХОСТА
        private void SendSessionToEveryone(ushort? except = null)
        {
            if (!ServerApi.NetServer.IsStarted)
                return;

            foreach (ushort player in ConnectedPlayers())
            {
                if (player != except)
                    SendSession(player);
            }
        }

        private void SendSession(ushort player)
        {
            var session = new SessionInfo
            {
                YourId = player,
                PrivatePortals = PortalGunMod.GS.PrivatePortals,
                ColorSlots = new Dictionary<ushort, byte>(colorSlots)
            };
            sender.SendSingleData(PortalClientPacket.Session, session, player);
        }
        #endregion НАСТРОЙКИ ХОСТА
    }
}
