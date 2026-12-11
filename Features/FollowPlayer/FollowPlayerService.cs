using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;

namespace LilyYourFarmmatePlus.Features.FollowPlayer;

public sealed class FollowPlayerService
{
    private readonly ITranslationHelper _i18n;
    private readonly float _followSpeed = 4.2f;
    private readonly float _stopDistancePixels = 96f;
    private string? _originalLocationName;
    private Vector2 _originalTile;
    private int _repathCooldownTicks;

    public bool IsFollowing { get; private set; }

    public FollowPlayerService(ITranslationHelper i18n)
    {
        _i18n = i18n;
    }

    public bool ToggleFollow(NPC lily)
    {
        if (IsFollowing)
        {
            StopFollowing(lily, showMessage: true);
            return false;
        }

        IsFollowing = true;
        _originalLocationName = lily.currentLocation?.NameOrUniqueName;
        _originalTile = lily.Tile;

        lily.controller = null;
        lily.Halt();
        lily.doEmote(Character.heartEmote);

        string msg = _i18n.Get("follow.started");
        LilyFinder.Say(lily, $"{msg}$7");
        return true;
    }

    public void StopFollowing(NPC? lily, bool showMessage)
    {
        if (!IsFollowing)
            return;

        IsFollowing = false;
        if (lily != null)
        {
            lily.Halt();
            if (showMessage)
            {
                string msg = _i18n.Get("follow.stopped");
                LilyFinder.Say(lily, $"{msg}$1");
            }
        }
    }

    public void ResetForNewDay()
    {
        IsFollowing = false;
        _originalLocationName = null;
    }

    public void OnPlayerWarped(GameLocation newLocation)
    {
        if (!IsFollowing)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null || Game1.player == null)
            return;

        if (lily.currentLocation != newLocation)
        {
            Point tile = Game1.player.TilePoint;
            // Works for BOTH normal maps AND dynamic MineShaft / Skull Cavern dungeons!
            lily.currentLocation?.characters.Remove(lily);
            lily.currentLocation = newLocation;
            lily.Position = new Vector2(tile.X, tile.Y) * Game1.tileSize;
            lily.farmerPassesThrough = true;
            if (!newLocation.characters.Contains(lily))
                newLocation.addCharacter(lily);
            lily.Halt();
        }
    }

    public void OnUpdateTicked()
    {
        if (!IsFollowing || !Context.IsWorldReady || Game1.activeClickableMenu != null || Game1.eventUp)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null || Game1.player == null)
        {
            IsFollowing = false;
            return;
        }

        if (Game1.timeOfDay >= 2200)
        {
            StopFollowing(lily, showMessage: false);
            Game1.addHUDMessage(new HUDMessage(_i18n.Get("follow.auto-stop-late"), HUDMessage.newQuest_type));
            if (!string.IsNullOrWhiteSpace(_originalLocationName))
                Game1.warpCharacter(lily, _originalLocationName, _originalTile);
            return;
        }

        if (lily.currentLocation != Game1.player.currentLocation)
            return;

        // Di satu lantai tambang / volcano, MineCompanionService yang menggerakkan Lily
        // supaya dia menjelajah peta, bukan menempel ke pemain.
        if (lily.currentLocation is MineShaft or VolcanoDungeon)
            return;

        Vector2 diff = Game1.player.Position - lily.Position;
        float distance = diff.Length();

        // === GANTI MULAI BARIS 117 ===
        if (distance <= _stopDistancePixels)
        {
            lily.controller = null;
            lily.Halt();
            lily.faceGeneralDirection(Game1.player.Position);
            return;
        }

        if (distance > Game1.tileSize * 12)
        {
            Point safeWarp = MapTileHelper.FindSafeTileNear(lily.currentLocation, Game1.player.TilePoint, 3);
            lily.controller = null;
            lily.Position = new Vector2(safeWarp.X * Game1.tileSize, safeWarp.Y * Game1.tileSize);
            return;
        }

        // Jika sedang berjalan mengikuti rute A* memutar rintangan/tangga, biarkan selesai dulu
        if (lily.controller != null)
        {
            if (_repathCooldownTicks > 0)
                _repathCooldownTicks--;
            return;
        }

        if (MovementHelper.TryStepToward(lily, Game1.player.Position, _followSpeed))
        {
            LilyYourFarmmatePlus.Features.Story.CarryHomeService.AnimateWalkInFacingDirection(lily);
            return;
        }

        // Terhalang jalur zigzag / tebing -> cari rute A* memutar (cek tiap 20 tick agar ringan)
        if (_repathCooldownTicks > 0)
        {
            _repathCooldownTicks--;
            lily.Halt();
            return;
        }

        _repathCooldownTicks = 20;
        if (!MapTileHelper.TryStartStrictPath(lily, lily.currentLocation, Game1.player.TilePoint, 2, maxExpandedNodes: 1500))
            lily.Halt();
    }
}

