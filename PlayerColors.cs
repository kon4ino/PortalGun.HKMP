using UnityEngine;

namespace PortalGun.HKMP
{
    internal static class PlayerColors
    {
        private const float GoldenRatio = 0.618034f;

        private static readonly (Color blue, Color orange)[] Palette =
        {
            (new Color(0.27f, 0.6f, 1f), new Color(1f, 0.55f, 0.1f)),
            (new Color(0.3f, 0.95f, 0.45f), new Color(0.95f, 0.3f, 0.8f)),
            (new Color(1f, 0.9f, 0.25f), new Color(0.55f, 0.35f, 1f)),
            (new Color(1f, 0.3f, 0.3f), new Color(0.2f, 0.85f, 0.8f)),
            (new Color(0.95f, 0.95f, 0.95f), new Color(0.45f, 0.45f, 0.5f)),
        };

        public static Color For(int slot, bool blue)
        {
            if (slot >= 0 && slot < Palette.Length)
                return blue ? Palette[slot].blue : Palette[slot].orange;

            float hue = Mathf.Repeat(slot * GoldenRatio, 1f);
            if (!blue)
                hue = Mathf.Repeat(hue + 0.5f, 1f);
            return Color.HSVToRGB(hue, 0.75f, 1f);
        }
    }
}
