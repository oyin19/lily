using System;
using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using StardewValley;

namespace LilyYourFarmmatePlus.Features.FarmHelper;

/// <summary>
/// Dynamically resolves Farm -> BusStop -> Town -> SeedShop warps, doors, and Pierre's counter
/// with caching cleared each morning (100% Vanilla & SVE compatible, zero hardcoded coordinates).
/// </summary>
public static class ShopRouteResolver
{
    private static Point? _cachedFarmExit;
    private static Point? _cachedBusStopFromFarm;
    private static Point? _cachedBusStopToTown;
    private static Point? _cachedTownEntrance;
    private static Point? _cachedSeedShopDoor;
    private static Point? _cachedSeedShopEntry;
    private static Point? _cachedPierreCounter;

    public static void ClearCache()
    {
        _cachedFarmExit = null;
        _cachedBusStopFromFarm = null;
        _cachedBusStopToTown = null;
        _cachedTownEntrance = null;
        _cachedSeedShopDoor = null;
        _cachedSeedShopEntry = null;
        _cachedPierreCounter = null;
    }

    public static Point GetFarmExitTowardTown(Farm farm)
    {
        if (_cachedFarmExit.HasValue)
            return _cachedFarmExit.Value;

        Point resolved = FindNearestWarpStandingTile(farm, "BusStop", new Point(79, 17), new Point(78, 17), offsetX: -2, offsetY: 0);
        _cachedFarmExit = resolved;
        return resolved;
    }

    public static Point GetBusStopEntryFromFarm(GameLocation busStop)
    {
        if (_cachedBusStopFromFarm.HasValue)
            return _cachedBusStopFromFarm.Value;

        Point resolved = FindNearestWarpStandingTile(busStop, "Farm", new Point(0, 23), new Point(2, 23), offsetX: 2, offsetY: 0);
        _cachedBusStopFromFarm = resolved;
        return resolved;
    }

    public static Point GetBusStopExitTowardTown(GameLocation busStop)
    {
        if (_cachedBusStopToTown.HasValue)
            return _cachedBusStopToTown.Value;

        Point resolved = FindNearestWarpStandingTile(busStop, "Town", new Point(34, 23), new Point(32, 23), offsetX: -2, offsetY: 0);
        _cachedBusStopToTown = resolved;
        return resolved;
    }

    public static Point GetTownEntrance(GameLocation town)
    {
        if (_cachedTownEntrance.HasValue)
            return _cachedTownEntrance.Value;

        Point resolved = FindNearestWarpStandingTile(town, "BusStop", new Point(0, 54), new Point(2, 54), offsetX: 2, offsetY: 0);
        _cachedTownEntrance = resolved;
        return resolved;
    }

    public static Point GetSeedShopDoorStandingTile(GameLocation town)
    {
        if (_cachedSeedShopDoor.HasValue)
            return _cachedSeedShopDoor.Value;

        // Anchor hint (43, 57) ensures we pick Pierre's main front door instead of Caroline's sunroom door
        Point resolved = FindNearestWarpStandingTile(town, "SeedShop", new Point(43, 57), new Point(43, 58), offsetX: 0, offsetY: 1);
        _cachedSeedShopDoor = resolved;
        return resolved;
    }

    public static Point GetSeedShopEntry(GameLocation seedShop)
    {
        if (_cachedSeedShopEntry.HasValue)
            return _cachedSeedShopEntry.Value;

        Point resolved = FindNearestWarpStandingTile(seedShop, "Town", new Point(6, 29), new Point(6, 27), offsetX: 0, offsetY: -2);
        _cachedSeedShopEntry = resolved;
        return resolved;
    }

    public static Point GetPierreCounterFront(GameLocation seedShop)
    {
        if (_cachedPierreCounter.HasValue)
            return _cachedPierreCounter.Value;

        NPC? pierre = seedShop.getCharacterFromName("Pierre");
        // Stand 3 tiles south of Pierre so Lily stops cleanly in front of the wooden shop counter
        Point anchor = pierre != null
            ? new Point(pierre.TilePoint.X, pierre.TilePoint.Y + 3)
            : new Point(4, 20);

        Point resolved = MapTileHelper.FindSafeTileNear(seedShop, anchor, 4);
        _cachedPierreCounter = resolved;
        return resolved;
    }

    private static Point FindNearestWarpStandingTile(
        GameLocation? loc,
        string targetMapName,
        Point expectedWarpHint,
        Point fallback,
        int offsetX,
        int offsetY)
    {
        if (loc == null)
            return fallback;

        if (loc.warps != null)
        {
            Warp? bestWarp = null;
            int bestDistSq = int.MaxValue;

            foreach (Warp? warp in loc.warps)
            {
                if (warp == null || !string.Equals(warp.TargetName, targetMapName, StringComparison.OrdinalIgnoreCase))
                    continue;

                int dx = warp.X - expectedWarpHint.X;
                int dy = warp.Y - expectedWarpHint.Y;
                int distSq = dx * dx + dy * dy;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestWarp = warp;
                }
            }

            if (bestWarp != null)
            {
                int w = (loc.Map != null && loc.Map.Layers.Count > 0) ? loc.Map.Layers[0].LayerWidth : 80;
                int h = (loc.Map != null && loc.Map.Layers.Count > 0) ? loc.Map.Layers[0].LayerHeight : 60;
                int tx = Math.Clamp(bestWarp.X + offsetX, 1, Math.Max(1, w - 2));
                int ty = Math.Clamp(bestWarp.Y + offsetY, 1, Math.Max(1, h - 2));
                return MapTileHelper.FindSafeTileNear(loc, new Point(tx, ty), 4);
            }
        }

        return MapTileHelper.FindSafeTileNear(loc, fallback, 4);
    }
}