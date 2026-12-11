using System;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;

namespace LilyYourFarmmatePlus.Core;

public static class CompanionMagicAnimator
{
    private static int _castFramesRemaining;
    private static int _castFacingDirection;

    public static bool IsCasting => _castFramesRemaining > 0;

    /// <summary>
    /// Memainkan pose magic cast (frame 16..19 khusus saat memakai lily_magician_overworld.png) + partikel sihir di target.
    /// Sinkronisasi baju & potret ditangani terpusat oleh ModEntry.SyncLocationOutfit agar tidak saling menimpa.
    /// </summary>
    public static void TriggerMagicCast(IModHelper helper, NPC lily, GameLocation loc, Vector2 targetTile, int durationTicks = 28)
    {
        if (lily == null || loc == null)
            return;

        Vector2 worldTarget = new((targetTile.X + 0.5f) * Game1.tileSize, (targetTile.Y + 0.5f) * Game1.tileSize);
        lily.faceGeneralDirection(worldTarget);
        _castFacingDirection = lily.FacingDirection;
        _castFramesRemaining = durationTicks;
        ApplyCastFrame(lily, _castFacingDirection);

        if (Game1.currentLocation == loc)
        {
            Game1.playSound("wand");
            Game1.Multiplayer.broadcastSprites(loc, new TemporaryAnimatedSprite(
                "TileSheets\\animations",
                new Rectangle(0, 320, 64, 64),
                55f,
                8,
                1,
                targetTile * Game1.tileSize,
                flicker: false,
                flipped: false
            ) { color = Color.LightSkyBlue });
        }
    }

    public static void Update(IModHelper helper, int storyStage = 4)
    {
        if (!Context.IsWorldReady || _castFramesRemaining <= 0)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily?.currentLocation == null)
            return;

        _castFramesRemaining--;
        if (_castFramesRemaining > 0)
        {
            lily.Halt();
            lily.FacingDirection = _castFacingDirection;
            ApplyCastFrame(lily, _castFacingDirection);
        }
        else if (lily.Sprite != null)
        {
            lily.Sprite.CurrentFrame = lily.FacingDirection * 4;
        }
    }

    private static void ApplyCastFrame(NPC lily, int facingDirection)
    {
        if (lily.Sprite == null)
            return;

        bool isMagicianSheet = lily.Sprite.textureName.Value?.Contains("lily_magician_overworld", StringComparison.OrdinalIgnoreCase) == true;
        if (!isMagicianSheet)
        {
            lily.Sprite.CurrentFrame = facingDirection * 4;
            return;
        }

        lily.Sprite.CurrentFrame = facingDirection switch
        {
            2 => 16,
            1 => 17,
            0 => 18,
            3 => 19,
            _ => 16
        };
    }
}