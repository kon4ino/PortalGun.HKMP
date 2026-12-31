using System.Collections.Generic;
using Hkmp.Networking.Packet;

namespace PortalGun.HKMP.Network
{
    internal enum PortalServerPacket
    {
        Hello,
        PortalEvents,
        GunState,
        GunShots
    }

    internal enum PortalClientPacket
    {
        Session,
        PortalEvents,
        GunState,
        GunShots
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
        public Dictionary<ushort, byte> ColorSlots = new();

        public bool IsReliable => true;
        public bool DropReliableDataIfNewerExists => true;

        public void WriteData(IPacket packet)
        {
            packet.Write(YourId);
            packet.Write(PrivatePortals);

            packet.Write((ushort)ColorSlots.Count);
            foreach (var pair in ColorSlots)
            {
                packet.Write(pair.Key);
                packet.Write(pair.Value);
            }
        }

        public void ReadData(IPacket packet)
        {
            YourId = packet.ReadUShort();
            PrivatePortals = packet.ReadBool();

            ColorSlots.Clear();
            ushort count = packet.ReadUShort();
            for (int i = 0; i < count; i++)
            {
                ushort player = packet.ReadUShort();
                ColorSlots[player] = packet.ReadByte();
            }
        }
    }

    internal sealed class Hello : IPacketData
    {
        public bool IsReliable => true;
        public bool DropReliableDataIfNewerExists => true;

        public void WriteData(IPacket packet) { }

        public void ReadData(IPacket packet) { }
    }

    internal sealed class GunState : IPacketData
    {
        public ushort PlayerId;
        public bool Out;
        public bool Blue;
        public bool FacingRight;
        public byte Aim;

        public float Degrees => Aim * 45f;

        public bool IsReliable => true;
        public bool DropReliableDataIfNewerExists => true;

        public void WriteData(IPacket packet)
        {
            packet.Write(PlayerId);
            packet.Write(Out);
            packet.Write(Blue);
            packet.Write(FacingRight);
            packet.Write(Aim);
        }

        public void ReadData(IPacket packet)
        {
            PlayerId = packet.ReadUShort();
            Out = packet.ReadBool();
            Blue = packet.ReadBool();
            FacingRight = packet.ReadBool();
            Aim = packet.ReadByte();
        }

        public bool SameAs(GunState other)
        {
            return other != null
                && Out == other.Out
                && Blue == other.Blue
                && FacingRight == other.FacingRight
                && Aim == other.Aim;
        }
    }

    internal sealed class GunShot : IPacketData
    {
        public ushort PlayerId;
        public bool Blue;
        public float EndX, EndY;

        public bool IsReliable => true;
        public bool DropReliableDataIfNewerExists => false;

        public void WriteData(IPacket packet)
        {
            packet.Write(PlayerId);
            packet.Write(Blue);
            packet.Write(EndX);
            packet.Write(EndY);
        }

        public void ReadData(IPacket packet)
        {
            PlayerId = packet.ReadUShort();
            Blue = packet.ReadBool();
            EndX = packet.ReadFloat();
            EndY = packet.ReadFloat();
        }
    }
}
