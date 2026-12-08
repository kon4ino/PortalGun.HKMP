using Hkmp.Api.Client;
using Hkmp.Api.Server;
using Modding;

//mod by ino_ (kon4ino), 1.0.0.0

namespace PortalGun.HKMP
{
    public class PortalGunHkmpMod : Mod
    {
        internal const string AddonName = "PortalGun";
        internal const string AddonVersion = "1.0.0";

        private static bool registered;

        public PortalGunHkmpMod() : base("PortalGun.HKMP") { }
        public override string GetVersion() => "1.0.0.0";

        public override void Initialize()
        {
            if (registered)
                return;
            registered = true;

            ClientAddon.RegisterAddon(new PortalClientAddon());
            ServerAddon.RegisterAddon(new PortalServerAddon());
        }
    }
}