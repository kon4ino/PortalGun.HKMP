using PortalGun.Audio;
using PortalGun.Gun;
using PortalGun.HKMP.Network;
using PortalGun.Portals;
using PortalGun.Utils;
using UnityEngine;
using UnityEngine.Rendering;

namespace PortalGun.HKMP
{
    internal sealed class RemoteGun : MonoBehaviour
    {
        #region НАСТРОЙКИ ВИДА
        private const float PixelsPerUnit = 170f;
        private static readonly Vector2 Pivot = new(0.5f, 0.45f);
        private static readonly Vector2 MuzzleLocal = new(0.8f, 0.07f);
        private static readonly Vector2 HoldOffset = new(0.12f, -0.18f);
        private const float TurnTime = 0.05f;
        private const float ColorChangeSpeed = 10f;
        private const float RecoilDistance = 0.12f;
        private const float RecoilAngle = 6f;
        private const float RecoilRecovery = 18f;
        private const float ShotVolume = 0.2f;
        #endregion НАСТРОЙКИ ВИДА

        private static Sprite bodySprite, glowSprite, coreSprite;

        public string Owner;
        public GunState State;

        private SpriteRenderer bodyRenderer, glowRenderer, coreRenderer;
        private SortingGroup sortingGroup;
        private GameObject gun;
        private Color currentColor;
        private bool wasVisible;
        private float displayAngle, angleVelocity;
        private float displaySide = 1f, sideVelocity;
        private float recoil;

        public Vector2 Muzzle { get; private set; }

        public static RemoteGun Create(Transform parent, string owner)
        {
            var go = new GameObject("PortalGun RemoteGun " + owner);
            go.transform.SetParent(parent, false);
            var remote = go.AddComponent<RemoteGun>();
            remote.Owner = owner;
            return remote;
        }

        private void Awake()
        {
            if (bodySprite == null)
            {
                bodySprite = ResourceLoader.LoadSprite("gunbody.png", Pivot, PixelsPerUnit);
                glowSprite = ResourceLoader.LoadSprite("gunglow.png", Pivot, PixelsPerUnit);
                coreSprite = ResourceLoader.LoadSprite("guncore.png", Pivot, PixelsPerUnit);
            }

            gun = new GameObject("Gun");
            gun.transform.SetParent(transform, false);

            bodyRenderer = gun.AddComponent<SpriteRenderer>();
            bodyRenderer.sprite = bodySprite;
            glowRenderer = CreateLayer("Glow", glowSprite, 1);
            coreRenderer = CreateLayer("Core", coreSprite, 2);
            sortingGroup = gun.AddComponent<SortingGroup>();

            gun.SetActive(false);
        }

        private SpriteRenderer CreateLayer(string name, Sprite sprite, int order)
        {
            var layer = new GameObject(name);
            layer.transform.SetParent(gun.transform, false);
            var renderer = layer.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            return renderer;
        }

        public void UpdateFor(GameObject player)
        {
            bool visible = State != null && State.Out && player != null && player.activeInHierarchy;

            MeshRenderer playerRenderer = visible ? player.GetComponent<MeshRenderer>() : null;
            if (playerRenderer != null && !playerRenderer.enabled)
                visible = false;

            gun.SetActive(visible);
            if (!visible)
            {
                wasVisible = false;
                return;
            }

            float targetAngle = State.Degrees;
            bool pointsLeft = PointsLeft(targetAngle, State.FacingRight);
            float targetSide = pointsLeft ? -1f : 1f;

            Color targetColor = PortalColors.For(Owner, State.Blue);
            if (!wasVisible)
            {
                displayAngle = targetAngle;
                angleVelocity = 0f;
                displaySide = targetSide;
                sideVelocity = 0f;
                recoil = 0f;
                currentColor = targetColor;
                wasVisible = true;
            }

            UpdateTurn(targetAngle, targetSide);

            if (playerRenderer != null)
            {
                sortingGroup.sortingLayerID = playerRenderer.sortingLayerID;
                sortingGroup.sortingOrder = playerRenderer.sortingOrder;
            }

            Vector2 origin = OriginOf(player);
            Vector2 position = origin + new Vector2(HoldOffset.x * displaySide, HoldOffset.y);
            float angle = displayAngle;

            if (recoil > 0.001f)
            {
                float radians = targetAngle * Mathf.Deg2Rad;
                position -= new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * (RecoilDistance * recoil);
                angle += RecoilAngle * recoil * targetSide;
                recoil *= Mathf.Exp(-RecoilRecovery * Time.deltaTime);
            }
            else
            {
                recoil = 0f;
            }

            gun.transform.position = new Vector3(position.x, position.y, player.transform.position.z - 0.001f);
            gun.transform.rotation = Quaternion.Euler(0f, 0f, angle);

            bool displayLeft = Mathf.Abs(Mathf.DeltaAngle(displayAngle, targetAngle)) < 1f
                ? pointsLeft
                : Mathf.Cos(displayAngle * Mathf.Deg2Rad) < 0f;
            bodyRenderer.flipY = glowRenderer.flipY = coreRenderer.flipY = displayLeft;

            Vector2 muzzle = new(MuzzleLocal.x, displayLeft ? -MuzzleLocal.y : MuzzleLocal.y);
            Muzzle = gun.transform.TransformPoint(muzzle);

            currentColor = Color.Lerp(currentColor, targetColor, Time.deltaTime * ColorChangeSpeed);
            coreRenderer.color = currentColor;
            Color glow = currentColor;
            glow.a = 0.8f + 0.2f * Mathf.Sin(Time.time * 4f);
            glowRenderer.color = glow;
        }

        public void Fire(Transform beamParent, GunShot shot)
        {
            Vector2 end = new(shot.EndX, shot.EndY);
            Vector2 from = gun.activeSelf ? Muzzle : end;
            recoil = 1f;

            RemoteGuns.SpawningRemoteBeam = true;
            try
            {
                ShotBeam.Spawn(beamParent, from, end, PortalColors.For(Owner, shot.Blue), followMuzzle: false);
            }
            finally
            {
                RemoteGuns.SpawningRemoteBeam = false;
            }

            SoundManager.PlayAt(shot.Blue ? "gun_fire_blue" : "gun_fire_red", from, ShotVolume);
        }

        private static Vector2 OriginOf(GameObject player)
        {
            Collider2D collider = player.GetComponent<Collider2D>();
            return collider != null ? (Vector2)collider.bounds.center : (Vector2)player.transform.position;
        }

        private static bool PointsLeft(float degrees, bool facingRight)
        {
            if (degrees == 90f || degrees == 270f)
                return !facingRight;
            return degrees > 90f && degrees < 270f;
        }

        private void UpdateTurn(float targetAngle, float targetSide)
        {
            float delta = Mathf.DeltaAngle(displayAngle, targetAngle);
            if (Mathf.Abs(delta) > 179f)
                delta = Mathf.Cos(displayAngle * Mathf.Deg2Rad) >= 0f ? -180f : 180f;

            displayAngle = Mathf.SmoothDamp(displayAngle, displayAngle + delta, ref angleVelocity, TurnTime);
            displayAngle = Mathf.Repeat(displayAngle, 360f);
            displaySide = Mathf.SmoothDamp(displaySide, targetSide, ref sideVelocity, TurnTime);
        }
    }
}
