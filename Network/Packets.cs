using Hkmp.Networking.Packet;

namespace PortalGun.HKMP.Network
{
    internal enum PortalServerPacket
    {
        Hello,
        PortalEvents
    }

    internal enum PortalClientPacket
    {
        Session,
        PortalEvents
    }

    internal enum PortalEventKind : byte
    {
        Placed,
        Removed,
        Cleared
    }

    internal sealed class PortalEvent : IPacketData
    {
        public PortalEventKind Kind;
        public ushort PlayerId;
        public uint Seq;
        public bool Blue;
        public string Scene = "";
        public float X, Y;
        public float NX, NY;
        public string EntryGate = "";

        public bool IsReliable => true;
        public bool DropReliableDataIfNewerExists => false;

        public void WriteData(IPacket packet)
        {
            packet.Write((byte)Kind);
            packet.Write(PlayerId);
            packet.Write(Seq);
            packet.Write(Blue);

            if (Kind != PortalEventKind.Placed)
                return;

            packet.Write(Scene ?? "");
            packet.Write(X);
            packet.Write(Y);
            packet.Write(NX);
            packet.Write(NY);
            packet.Write(EntryGate ?? "");
        }

        public void ReadData(IPacket packet)
        {
            Kind = (PortalEventKind)packet.ReadByte();
            PlayerId = packet.ReadUShort();
            Seq = packet.ReadUInt();
            Blue = packet.ReadBool();

            if (Kind != PortalEventKind.Placed)
                return;

            Scene = packet.ReadString();
            X = packet.ReadFloat();
            Y = packet.ReadFloat();
            NX = packet.ReadFloat();
            NY = packet.ReadFloat();
            EntryGate = packet.ReadString();
        }
    }

    internal sealed class SessionInfo : IPacketData
    {
        public ushort YourId;
        public bool PrivatePortals;

        public bool IsReliable => true;
        public bool DropReliableDataIfNewerExists => true;

        public void WriteData(IPacket packet)
        {
            packet.Write(YourId);
            packet.Write(PrivatePortals);
        }

        public void ReadData(IPacket packet)
        {
            YourId = packet.ReadUShort();
            PrivatePortals = packet.ReadBool();
        }
    }

    internal sealed class Hello : IPacketData
    {
        public bool IsReliable => true;
        public bool DropReliableDataIfNewerExists => true;

        public void WriteData(IPacket packet) { }

        public void ReadData(IPacket packet) { }
    }
}
