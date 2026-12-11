using System;
using System.Collections.Generic;
using System.Linq;
using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Objects;
using StardewValley.Pathfinding;

namespace LilyYourFarmmatePlus.Features.Recovery;

public sealed class RecoveryRoutineService
{
    private readonly ITranslationHelper _i18n;
    private readonly Random _random = new();
    private DateTime _nextActivityUtc = DateTime.MinValue;
    private DateTime _nextBedBubbleUtc = DateTime.MinValue;
    private string _lastBedBubble = "";

    public RecoveryRoutineService(ITranslationHelper i18n)
    {
        _i18n = i18n;
    }

    public void Reset()
    {
        _nextActivityUtc = DateTime.MinValue;
        _nextBedBubbleUtc = DateTime.MinValue;
        _lastBedBubble = "";
    }

    public void PlaceOnBedInFarmHouse(NPC npc)
    {
        if (Game1.getLocationFromName("FarmHouse") is not FarmHouse house)
            return;

        Point bedSpot = house.GetPlayerBedSpot();
        if (bedSpot == Point.Zero)
            bedSpot = LocationAnchorResolver.GetFarmHouseInsideEntry();

        Point safeSpot = MapTileHelper.FindSafeTileNear(house, bedSpot, 3);
        if (npc.currentLocation != house)
        {
            npc.currentLocation?.characters.Remove(npc);
            npc.currentLocation = house;
            if (!house.characters.Contains(npc))
                house.addCharacter(npc);
        }

        npc.controller = null;
        npc.Halt();
        npc.farmerPassesThrough = true;
        npc.setTileLocation(new Vector2(safeSpot.X, safeSpot.Y));
        npc.Position = new Vector2(safeSpot.X * Game1.tileSize, safeSpot.Y * Game1.tileSize);
        npc.FacingDirection = 2;
    }

    public void OnUpdateTicked(RomanceSaveData saveData, bool isFollowing)
    {
        if (!Context.IsWorldReady || isFollowing || saveData.StoryStage < 2 || saveData.StoryStage > 3)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null || lily.currentLocation is not FarmHouse)
            return;

        if (DateTime.UtcNow >= _nextBedBubbleUtc)
        {
            _nextBedBubbleUtc = DateTime.UtcNow.AddSeconds(_random.Next(18, 32));
            string line = _i18n.Get("recovery.bed");
            if (!string.IsNullOrWhiteSpace(line) && line != _lastBedBubble)
            {
                _lastBedBubble = line;
                LilyFinder.ShowBubble(lily, line);
            }
        }
    }
}
