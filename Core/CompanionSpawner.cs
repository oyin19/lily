using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Characters;
using StardewValley.Locations;
using StardewValley.Menus;

namespace LilyYourFarmmatePlus.Core;

public sealed class CompanionSpawner
{
    private readonly IModHelper _helper;

    public CompanionSpawner(IModHelper helper)
    {
        _helper = helper;
    }

    public static string GetEffectiveDisplayName(RomanceSaveData saveData)
    {
        return string.IsNullOrWhiteSpace(saveData.CustomName) ? "???" : saveData.CustomName;
    }

    public NPC? EnsureSpawned(RomanceSaveData saveData, bool forceSpawn = false)
    {
        if (!Context.IsWorldReady || Game1.player == null)
            return null;

        GameLocation? targetLocation = Game1.player.currentLocation;
        if (targetLocation == null)
            return null;

        if (targetLocation is not FarmHouse && targetLocation is not Farm && targetLocation is not MineShaft)
            targetLocation = Game1.getFarm();

        Vector2 anchorTile = targetLocation is FarmHouse
            ? LocationAnchorResolver.GetFarmHouseInsideEntry().ToVector2()
            : Game1.player.currentLocation == targetLocation
                ? Game1.player.Tile + new Vector2(-1f, 0f)
                : LocationAnchorResolver.GetFarmYardSpot().ToVector2();

        Point safePoint = MapTileHelper.FindSafeTileNear(targetLocation, anchorTile.ToPoint(), 6);
        Vector2 safeTile = new Vector2(safePoint.X, safePoint.Y);
        string displayName = GetEffectiveDisplayName(saveData);
        string spriteAsset = $"Characters/{LilyFinder.CompanionNpcId}";

        NPC? existing = LilyFinder.FindLily();
        if (existing == null)
        {
            var animatedSprite = new AnimatedSprite(spriteAsset, 0, 16, 32);
            existing = new NPC(
                animatedSprite,
                safeTile * Game1.tileSize,
                2,
                LilyFinder.CompanionNpcId
            )
            {
                displayName = displayName,
                Breather = true
            };

            targetLocation.addCharacter(existing);
        }
        else if (forceSpawn || existing.currentLocation != targetLocation)
        {
            WarpToSafeSpot(existing, targetLocation, safeTile);
        }
        existing.displayName = displayName;
        existing.willDestroyObjectsUnderfoot = false;
        existing.Halt();
        ApplyAppearance(existing, saveData);

        return existing;
    }

    public void WarpToSafeSpot(NPC npc, GameLocation targetLocation, Vector2 desiredTile)
    {
        Point safePoint = MapTileHelper.FindSafeTileNear(targetLocation, desiredTile.ToPoint(), 6);
        Vector2 safeTile = new Vector2(safePoint.X, safePoint.Y);
        Game1.warpCharacter(npc, targetLocation, safeTile);
        npc.Position = safeTile * Game1.tileSize;
        npc.Halt();
    }

    public void ApplyAppearance(NPC? npc, RomanceSaveData saveData, bool forceRestingInHouse = false)
    {
        string displayName = GetEffectiveDisplayName(saveData);
        var (spritePath, portraitPath) = ResolveOutfitAssets(npc?.currentLocation, saveData, forceRestingInHouse);

        if (npc != null)
        {
            npc.displayName = displayName;
            npc.Sprite = new AnimatedSprite(_helper.ModContent.GetInternalAssetName(spritePath).Name, 0, 16, 32);
            npc.Portrait = LoadPortraitSafe(portraitPath);
        }

        _helper.GameContent.InvalidateCache("Data/Characters");
        _helper.GameContent.InvalidateCache($"Characters/{LilyFinder.CompanionNpcId}");
        _helper.GameContent.InvalidateCache($"Portraits/{LilyFinder.CompanionNpcId}");
    }

    /// <summary>
    /// Aturan baju & potret serasi:
    /// - StoryStage <= 3: Resting di semua lokasi.
    /// - Tambang (MineShaft / VolcanoDungeon): Magician.
    /// - Di dalam FarmHouse saat bangun pagi atau waktu tidur malam: Resting.
    /// - Sisanya (di FarmHouse siang/sore & di luar rumah): Maid.
    /// </summary>
    public (string SpriteAsset, string PortraitAsset) ResolveOutfitAssets(
        GameLocation? location,
        RomanceSaveData saveData,
        bool forceRestingInHouse = false)
    {
        if (saveData.StoryStage <= 3)
            return ("assets/lily_resting_overworld.png", "assets/lily_resting_portrait.png");

        bool isDungeon = location is MineShaft or VolcanoDungeon
            || string.Equals(location?.Name, "Mine", StringComparison.OrdinalIgnoreCase);

        if (isDungeon)
            return ("assets/lily_magician_overworld.png", "assets/lily_magician_portrait.png");

        if (location is FarmHouse && forceRestingInHouse)
            return ("assets/lily_resting_overworld.png", "assets/lily_resting_portrait.png");

        return ("assets/lily_maid_overworld.png", "assets/lily_portrait_10expr.png");
    }

    public Texture2D LoadPortraitSafe(string preferredAsset)
    {
        try
        {
            return _helper.ModContent.Load<Texture2D>(preferredAsset);
        }
        catch
        {
            return _helper.ModContent.Load<Texture2D>("assets/lily_portrait_10expr.png");
        }
    }

    public void OpenNamingMenu(NPC npc, RomanceSaveData saveData, Action onSaved)
    {
        string initialName = string.IsNullOrWhiteSpace(saveData.CustomName) ? "Lily" : saveData.CustomName;

        Game1.activeClickableMenu = new NamingMenu(
            value =>
            {
                string chosen = string.IsNullOrWhiteSpace(value) ? "Lily" : value.Trim();
                saveData.CustomName = chosen;
                npc.displayName = chosen;
                _helper.GameContent.InvalidateCache("Data/Characters");

                // Initialize progressive vitals at 10 HP & 10 Stamina upon naming!
                CompanionVitalsService.CurrentHp = 10f;
                CompanionVitalsService.CurrentStamina = 10f;

                onSaved();
                Game1.exitActiveMenu();

                string boundLine = _helper.Translation.Get("naming.accepted", new { name = chosen });
                LilyFinder.Say(npc, $"{boundLine}$6");
            },
            "Silahkan namaiku Master ?",
            initialName
        );
    }
}