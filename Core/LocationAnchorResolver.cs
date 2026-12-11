using System;
using Microsoft.Xna.Framework;
using StardewValley;

namespace LilyYourFarmmatePlus.Core;

/// <summary>
/// Resolves common map anchor coordinates dynamically from warps and home entry data
/// so both vanilla and Stardew Valley Expanded (SVE) maps work without hardcoded coordinates.
/// </summary>
public static class LocationAnchorResolver
{
    public static Point GetMineEntranceOutside()
    {
        Point fallback = new(54, 8);
        GameLocation? mountain = Game1.getLocationFromName("Mountain");
        if (mountain == null)
            return fallback;

        // 1. Check standard Mountain -> Mine warps
        foreach (Warp? warp in mountain.warps)
        {
            if (warp != null && string.Equals(warp.TargetName, "Mine", StringComparison.OrdinalIgnoreCase))
                return MapTileHelper.FindSafeTileNear(mountain, new Point(warp.X, warp.Y + 1), 4);
        }

        // 2. Scan Mountain Back (TouchAction) & Buildings (Action) for SVE Mine entrance warp
        if (mountain.Map != null)
        {
            var backLayer = mountain.Map.GetLayer("Back");
            var buildingsLayer = mountain.Map.GetLayer("Buildings");
            int width = backLayer?.LayerWidth ?? buildingsLayer?.LayerWidth ?? 0;
            int height = backLayer?.LayerHeight ?? buildingsLayer?.LayerHeight ?? 0;

            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    string? touch = mountain.doesTileHaveProperty(x, y, "TouchAction", "Back");
                    string? action = mountain.doesTileHaveProperty(x, y, "Action", "Buildings");
                    string combined = $"{touch} {action}";

                    if (combined.Contains("Warp", StringComparison.OrdinalIgnoreCase) &&
                        combined.Contains("Mine", StringComparison.OrdinalIgnoreCase))
                    {
                        return MapTileHelper.FindSafeTileNear(mountain, new Point(x, y + 1), 4);
                    }
                }
            }
        }

        // 3. Read destination from Mine exit warps or Mine Back TouchAction ("Warp X Y Mountain")
        GameLocation? mine = Game1.getLocationFromName("Mine");
        if (mine != null)
        {
            foreach (Warp? exitWarp in mine.warps)
            {
                if (exitWarp != null && string.Equals(exitWarp.TargetName, "Mountain", StringComparison.OrdinalIgnoreCase))
                    return MapTileHelper.FindSafeTileNear(mountain, new Point(exitWarp.TargetX, exitWarp.TargetY), 4);
            }

            if (mine.Map != null)
            {
                var backLayer = mine.Map.GetLayer("Back");
                if (backLayer != null)
                {
                    for (int x = 0; x < backLayer.LayerWidth; x++)
                    {
                        for (int y = 0; y < backLayer.LayerHeight; y++)
                        {
                            string? touch = mine.doesTileHaveProperty(x, y, "TouchAction", "Back");
                            if (!string.IsNullOrEmpty(touch) &&
                                touch.Contains("Mountain", StringComparison.OrdinalIgnoreCase))
                            {
                                string[] parts = touch.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                                if (parts.Length >= 4 && int.TryParse(parts[1], out int tx) && int.TryParse(parts[2], out int ty))
                                    return MapTileHelper.FindSafeTileNear(mountain, new Point(tx, ty), 4);
                            }
                        }
                    }
                }
            }
        }

        return fallback;
    }

    public static Point GetMountainCenterSpot()
    {
        Point fallback = new(43, 20);
        GameLocation? mountain = Game1.getLocationFromName("Mountain");
        if (mountain == null)
            return fallback;

        Point entrance = GetMineEntranceOutside();
        return MapTileHelper.FindSafeTileNear(mountain, new Point(entrance.X, entrance.Y + 2));
    }

    public static Point GetBusStopFromFarmSpot()
    {
        Point fallback = new(12, 23);
        GameLocation? busStop = Game1.getLocationFromName("BusStop");
        if (busStop == null)
            return fallback;

        foreach (Warp? warp in busStop.warps)
        {
            if (warp != null && string.Equals(warp.TargetName, "Farm", StringComparison.OrdinalIgnoreCase))
            {
                return MapTileHelper.FindSafeTileNear(busStop, new Point(warp.X + 1, warp.Y));
            }
        }

        return fallback;
    }

    public static Point GetMineLobbySpot()
    {
        Point fallback = new(18, 13);
        GameLocation? mine = Game1.getLocationFromName("Mine");
        if (mine == null)
            return fallback;

        foreach (Warp? warp in mine.warps)
        {
            if (warp != null && string.Equals(warp.TargetName, "Mountain", StringComparison.OrdinalIgnoreCase))
            {
                return MapTileHelper.FindSafeTileNear(mine, new Point(warp.X, Math.Max(0, warp.Y - 2)), 6);
            }
        }

        return fallback;
    }

    public static Point GetFarmHouseInsideEntry()
    {
        Point fallback = new(6, 6);
        try
        {
            var house = Utility.getHomeOfFarmer(Game1.player);
            if (house != null)
            {
                Point entry = house.getEntryLocation();
                return MapTileHelper.FindSafeTileNear(house, entry);
            }
        }
        catch
        {
            // Fallback to vanilla coordinates if home lookup is unavailable.
        }

        return fallback;
    }

    public static Point GetFarmYardSpot()
    {
        return MapTileHelper.GetSafeFarmHouseDoorOutside();
    }

    public static Point GetTownCenterSpot()
    {
        Point fallback = new(43, 60);
        GameLocation? town = Game1.getLocationFromName("Town");
        if (town == null)
            return fallback;

        Point door = Features.FarmHelper.ShopRouteResolver.GetSeedShopDoorStandingTile(town);
        return MapTileHelper.FindSafeTileNear(town, new Point(door.X, door.Y + 2), 6);
    }

    public static Point GetPierreCounterSpot()
    {
        Point fallback = new(4, 19);
        GameLocation? shop = Game1.getLocationFromName("SeedShop");
        if (shop == null)
            return fallback;

        Point counter = Features.FarmHelper.ShopRouteResolver.GetPierreCounterFront(shop);
        return MapTileHelper.FindSafeTileNear(shop, counter, 3);
    }

    public static Point GetClintCounterSpot()
    {
        Point fallback = new(3, 15);
        GameLocation? blacksmith = Game1.getLocationFromName("Blacksmith");
        if (blacksmith == null)
            return fallback;

        if (blacksmith.Map != null)
        {
            var buildingsLayer = blacksmith.Map.GetLayer("Buildings");
            if (buildingsLayer != null)
            {
                for (int x = 0; x < buildingsLayer.LayerWidth; x++)
                {
                    for (int y = 0; y < buildingsLayer.LayerHeight; y++)
                    {
                        string? action = blacksmith.doesTileHaveProperty(x, y, "Action", "Buildings");
                        if (!string.IsNullOrEmpty(action) &&
                            (action.Contains("Blacksmith", StringComparison.OrdinalIgnoreCase) ||
                             action.Contains("OpenShop", StringComparison.OrdinalIgnoreCase)))
                        {
                            return MapTileHelper.FindSafeTileNear(blacksmith, new Point(x, y + 1), 3);
                        }
                    }
                }
            }
        }

        return MapTileHelper.FindSafeTileNear(blacksmith, fallback, 4);
    }

    public static Point GetSaloonSpot()
    {
        Point fallback = new(14, 19);
        GameLocation? saloon = Game1.getLocationFromName("Saloon");
        if (saloon == null)
            return fallback;

        foreach (Warp? warp in saloon.warps)
        {
            if (warp != null && string.Equals(warp.TargetName, "Town", StringComparison.OrdinalIgnoreCase))
            {
                return MapTileHelper.FindSafeTileNear(saloon, new Point(warp.X, Math.Max(0, warp.Y - 4)), 6);
            }
        }

        return MapTileHelper.FindSafeTileNear(saloon, fallback, 6);
    }

    public static Point GetBeachPierSpot()
    {
        Point fallback = new(38, 22);
        GameLocation? beach = Game1.getLocationFromName("Beach");
        if (beach == null)
            return fallback;

        foreach (Warp? warp in beach.warps)
        {
            if (warp != null && string.Equals(warp.TargetName, "Town", StringComparison.OrdinalIgnoreCase))
            {
                return MapTileHelper.FindSafeTileNear(beach, new Point(warp.X, warp.Y + 8), 8);
            }
        }

        return MapTileHelper.FindSafeTileNear(beach, fallback, 8);
    }
}