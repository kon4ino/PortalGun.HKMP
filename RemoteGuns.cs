using System;
using System.Collections.Generic;
using System.Reflection;
using Hkmp.Api.Client;
using MonoMod.RuntimeDetour;
using PortalGun.Aim;
using PortalGun.Gun;
using PortalGun.HKMP.Network;
using PortalGun.Portals;
using UnityEngine;

namespace PortalGun.HKMP
{
    internal sealed class RemoteGuns : MonoBehaviour
    {
        private delegate void SpawnBeam(Transform parent, Vector2 from, Vector2 to, Color color, bool followMuzzle);

        public static bool SpawningRemoteBeam;

        public static event Action<GunState> LocalStateChanged;
        public static event Action<GunShot> LocalShot;

        private static RemoteGuns instance;
        private static Hook spawnHook;

        private readonly Dictionary<ushort, RemoteGun> guns = new();
        private readonly Dictionary<ushort, GunState> states = new();
        private IClientManager clientManager;
        private GunState lastSent;
        private Func<ushort, string> ownerOf;

        public static RemoteGuns Create(IClientManager clientManager, Func<ushort, string> ownerOf)
        {
            if (instance == null)
            {
                var go = new GameObject("PortalGun RemoteGuns");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<RemoteGuns>();
            }

            instance.clientManager = clientManager;
            instance.ownerOf = ownerOf;
            HookShots();
            return instance;
        }

        private static void HookShots()
        {
            if (spawnHook != null)
                return;

            MethodInfo spawn = typeof(ShotBeam).GetMethod("Spawn", BindingFlags.Public | BindingFlags.Static);
            spawnHook = new Hook(spawn, typeof(RemoteGuns).GetMethod(nameof(OnSpawnBeam), BindingFlags.NonPublic | BindingFlags.Static));
        }

        private static void OnSpawnBeam(SpawnBeam orig, Transform parent, Vector2 from, Vector2 to, Color color, bool followMuzzle)
        {
            orig(parent, from, to, color, followMuzzle);

            if (SpawningRemoteBeam)
                return;

            LocalShot?.Invoke(new GunShot
            {
                Blue = PortalManager.IsBlue,
                EndX = to.x,
                EndY = to.y
            });
        }

        #region МОЯ ПУШКА
        private void Update()
        {
            GunState state = ReadLocalState();
            if (state.SameAs(lastSent))
                return;

            lastSent = state;
            LocalStateChanged?.Invoke(state);
        }

        public void ResendLocalState()
        {
            lastSent = null;
        }

        private static GunState ReadLocalState()
        {
            HeroController hero = HeroController.instance;
            bool hasHero = AimHandler.HasHero && hero != null;

            return new GunState
            {
                Out = hasHero && PortalGunMod.GS.ShowGun,
                Blue = PortalManager.IsBlue,
                FacingRight = hasHero && AimHandler.LooksRight(hero),
                Aim = (byte)(Mathf.RoundToInt(AimHandler.Degrees / 45f) % 8)
            };
        }
        #endregion МОЯ ПУШКА

        #region ЧУЖИЕ ПУШКИ
        public void SetState(GunState state)
        {
            states[state.PlayerId] = state;
            GunFor(state.PlayerId).State = state;
        }

        public void Fire(GunShot shot)
        {
            if (!clientManager.TryGetPlayer(shot.PlayerId, out IClientPlayer player) || !player.IsInLocalScene)
                return;

            GunFor(shot.PlayerId).Fire(transform, shot);
        }

        public void Forget(ushort player)
        {
            states.Remove(player);
            if (guns.TryGetValue(player, out RemoteGun gun))
            {
                Destroy(gun.gameObject);
                guns.Remove(player);
            }
        }

        public void ForgetAll()
        {
            foreach (RemoteGun gun in guns.Values)
            {
                if (gun != null)
                    Destroy(gun.gameObject);
            }

            guns.Clear();
            states.Clear();
            lastSent = null;
        }

        private RemoteGun GunFor(ushort player)
        {
            if (guns.TryGetValue(player, out RemoteGun gun) && gun != null)
                return gun;

            gun = RemoteGun.Create(transform, ownerOf(player));
            if (states.TryGetValue(player, out GunState state))
                gun.State = state;

            guns[player] = gun;
            return gun;
        }

        private void LateUpdate()
        {
            foreach (var pair in guns)
            {
                GameObject playerObject = null;
                if (clientManager != null
                    && clientManager.TryGetPlayer(pair.Key, out IClientPlayer player)
                    && player.IsInLocalScene)
                {
                    playerObject = player.PlayerObject;
                }

                pair.Value.UpdateFor(playerObject);
            }
        }
        #endregion ЧУЖИЕ ПУШКИ
    }
}
