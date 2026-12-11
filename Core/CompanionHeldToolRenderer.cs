using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.ItemTypeDefinitions;

namespace LilyYourFarmmatePlus.Core;

/// <summary>
/// Renders native Stardew Valley tool/weapon icons (fishing rod, sword, watering can, hoe, axe, scythe)
/// in Lily's hand during active actions, automatically inheriting any installed retexture packs.
/// </summary>
public static class CompanionHeldToolRenderer
{
    private static string? _activeQualifiedItemId;
    private static int _remainingTicks;
    private static int _totalTicks;
    private static bool _swingAnimation;

    public static void ShowTool(string qualifiedItemId, int durationTicks = 28, bool swing = true)
    {
        _activeQualifiedItemId = qualifiedItemId;
        _remainingTicks = Math.Max(1, durationTicks);
        _totalTicks = _remainingTicks;
        _swingAnimation = swing;
    }

    public static void Clear()
    {
        _activeQualifiedItemId = null;
        _remainingTicks = 0;
        _totalTicks = 0;
    }

    public static void Update()
    {
        if (_remainingTicks > 0)
        {
            _remainingTicks--;
            if (_remainingTicks <= 0)
                _activeQualifiedItemId = null;
        }
    }

    public static void Draw(SpriteBatch b)
    {
        if (string.IsNullOrEmpty(_activeQualifiedItemId) || _remainingTicks <= 0)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null || lily.IsInvisible || lily.currentLocation != Game1.currentLocation)
            return;

        ParsedItemData data = ItemRegistry.GetDataOrErrorItem(_activeQualifiedItemId);
        Texture2D tex = data.GetTexture();
        Rectangle src = data.GetSourceRect();

        float progress = 1f - (_remainingTicks / (float)Math.Max(1, _totalTicks));
        float rotation = 0f;
        SpriteEffects effects = SpriteEffects.None;

        Vector2 offset = lily.FacingDirection switch
        {
            0 => new Vector2(18f, -38f),  // Up
            1 => new Vector2(46f, -18f),  // Right
            3 => new Vector2(-10f, -18f), // Left
            _ => new Vector2(36f, -6f)    // Down
        };

        if (lily.FacingDirection == 3)
            effects = SpriteEffects.FlipHorizontally;

        if (_swingAnimation)
        {
            float swingAngle = (float)Math.Sin(progress * Math.PI) * 1.15f - 0.45f;
            rotation = lily.FacingDirection == 3 ? -swingAngle : swingAngle;
        }
        else
        {
            // Gentle bobbing while holding fishing rod
            offset.Y += (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalSeconds * 4.0) * 2f;
        }

        Vector2 worldPos = lily.Position + offset;
        Vector2 screenPos = Game1.GlobalToLocal(Game1.viewport, worldPos);
        float layerDepth = Math.Clamp((lily.StandingPixel.Y + 4f) / 10000f, 0.01f, 0.99f);

        b.Draw(
            tex,
            screenPos,
            src,
            Color.White,
            rotation,
            new Vector2(src.Width / 2f, src.Height / 2f),
            3.2f,
            effects,
            layerDepth
        );
    }
}
