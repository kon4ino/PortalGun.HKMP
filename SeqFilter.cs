using System.Collections.Generic;

namespace PortalGun.HKMP
{
    internal sealed class SeqFilter
    {
        private readonly Dictionary<(ushort player, bool blue), uint> lastSeq = new();

        public bool Accept(ushort player, bool blue, uint seq)
        {
            if (lastSeq.TryGetValue((player, blue), out uint last) && seq <= last)
                return false;

            lastSeq[(player, blue)] = seq;
            return true;
        }

        public void Forget(ushort player)
        {
            lastSeq.Remove((player, true));
            lastSeq.Remove((player, false));
        }

        public void Clear() => lastSeq.Clear();
    }
}
