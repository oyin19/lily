using System;
using System.Collections.Generic;
using System.Linq;
using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Objects;
using StardewValley.Pathfinding;
using StardewValley.TerrainFeatures;
using StardewValley.Tools;

namespace LilyYourFarmmatePlus.Features.FarmHelper;

public static class FarmTileScanner
{
    public static string GetSeasonLabel(Season season) => season switch
    {
        Season.Spring => "Spring",
        Season.Summer => "Summer",
        Season.Fall => "Fall",
        Season.Winter => "Winter",
        _ => season.ToString()
    };

    public static int GetToolRadius<TTool>() where TTool : Tool
    {
        TTool? tool = Game1.player?.Items.OfType<TTool>().FirstOrDefault();
        int level = tool?.UpgradeLevel ?? 0;
        return Math.Clamp(level + 1, 1, 5);
    }

    /// <summary>
    /// Protects trees, fruit trees, bushes (including with Destroyable Bushes mod),
    /// flooring/paths, giant crops, resource clumps, fences, chests, and player machines.
    /// </summary>
    public static bool IsProtectedTile(GameLocation loc, Vector2 tile)
    {
        if (loc == null)
            return true;

        if (loc.terrainFeatures.TryGetValue(tile, out TerrainFeature tf))
        {
            if (tf is Tree or FruitTree or Bush or Flooring or GiantCrop)
                return true;
        }

        Rectangle tileRect = new((int)tile.X * Game1.tileSize, (int)tile.Y * Game1.tileSize, Game1.tileSize, Game1.tileSize);

        foreach (LargeTerrainFeature ltf in loc.largeTerrainFeatures)
        {
            if (ltf != null && ltf.getBoundingBox().Intersects(tileRect))
                return true;
        }

        foreach (ResourceClump clump in loc.resourceClumps)
        {
            if (clump != null && clump.occupiesTile((int)tile.X, (int)tile.Y))
                return true;
        }

        if (loc.Objects.TryGetValue(tile, out StardewValley.Object obj) && obj != null)
        {
            if (!IsLitterDebrisObject(obj))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Strictly allows removing only natural farm weeds, small twigs, and small breakable stones.
    /// Never touches trees, bushes, fences, chests, sprinklers, scarecrows, tappers, or big craftables.
    /// </summary>
    public static bool IsSafeClearableDebris(GameLocation loc, Vector2 tile, StardewValley.Object? obj)
    {
        if (loc == null || obj == null)
            return false;

        if (!IsLitterDebrisObject(obj))
            return false;

        if (loc.terrainFeatures.TryGetValue(tile, out TerrainFeature tf) && tf is Tree or FruitTree or Bush or Flooring or GiantCrop)
            return false;

        Rectangle tileRect = new((int)tile.X * Game1.tileSize, (int)tile.Y * Game1.tileSize, Game1.tileSize, Game1.tileSize);
        foreach (LargeTerrainFeature ltf in loc.largeTerrainFeatures)
        {
            if (ltf != null && ltf.getBoundingBox().Intersects(tileRect))
                return false;
        }

        foreach (ResourceClump clump in loc.resourceClumps)
        {
            if (clump != null && clump.occupiesTile((int)tile.X, (int)tile.Y))
                return false;
        }

        return true;
    }

    private static bool IsLitterDebrisObject(StardewValley.Object obj)
    {
        if (obj.bigCraftable.Value || obj is Fence || obj is Chest)
            return false;

        if (obj.IsScarecrow() || obj.IsSprinkler() || obj.IsTapper())
            return false;

        if (obj.Category != StardewValley.Object.litterCategory)
            return false;

        return obj.IsWeeds() || obj.IsTwig() || obj.IsBreakableStone();
    }

    public static int CountEmptyHoedDirt(Farm farm)
    {
        int count = 0;
        foreach (var pair in farm.terrainFeatures.Pairs)
        {
            if (pair.Value is HoeDirt dirt && dirt.crop == null && !farm.Objects.ContainsKey(pair.Key) && !IsProtectedTile(farm, pair.Key))
                count++;
        }
        return count;
    }

    public static Vector2? FindEmptySoilInArea(Farm farm, Vector2 center, int radius)
    {
        for (int dx = -radius; dx <= radius; dx++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                Vector2 t = new(center.X + dx, center.Y + dy);
                if (farm.terrainFeatures.TryGetValue(t, out TerrainFeature tf)
                    && tf is HoeDirt dirt && dirt.crop == null && !farm.Objects.ContainsKey(t)
                    && !IsProtectedTile(farm, t))
                {
                    return center;
                }
            }
        }
        return null;
    }

    private static bool IsBetterOrderedTarget(Vector2 candidate, Vector2? currentBest, Vector2 from, ref float bestDist)
    {
        float d = Vector2.DistanceSquared(from, candidate);
        if (!currentBest.HasValue)
        {
            bestDist = d;
            return true;
        }

        // If distances are within ~1.5 tiles, sweep cleanly row-by-row (top-to-bottom, left-to-right)
        if (Math.Abs(d - bestDist) <= 2.25f)
        {
            if (candidate.Y < currentBest.Value.Y || (candidate.Y == currentBest.Value.Y && candidate.X < currentBest.Value.X))
            {
                bestDist = d;
                return true;
            }
            return false;
        }

        if (d < bestDist)
        {
            bestDist = d;
            return true;
        }

        return false;
    }

    public static Vector2? FindNearestHarvestable(Farm farm, Vector2 from, HashSet<Vector2>? excludedTiles = null)
    {
        Vector2? best = null;
        float bestDist = float.MaxValue;
        foreach (var pair in farm.terrainFeatures.Pairs)
        {
            if (excludedTiles != null && excludedTiles.Contains(pair.Key))
                continue;

            if (pair.Value is HoeDirt dirt && dirt.crop != null && dirt.readyForHarvest())
            {
                if (IsBetterOrderedTarget(pair.Key, best, from, ref bestDist))
                    best = pair.Key;
            }
        }
        return best;
    }

    public static Vector2? FindNearestEmptyHoedDirt(Farm farm, Vector2 from, HashSet<Vector2>? excludedTiles = null)
    {
        Vector2? best = null;
        float bestDist = float.MaxValue;
        foreach (var pair in farm.terrainFeatures.Pairs)
        {
            if (excludedTiles != null && excludedTiles.Contains(pair.Key))
                continue;

            if (pair.Value is HoeDirt dirt && dirt.crop == null && !farm.Objects.ContainsKey(pair.Key) && !IsProtectedTile(farm, pair.Key))
            {
                if (IsBetterOrderedTarget(pair.Key, best, from, ref bestDist))
                    best = pair.Key;
            }
        }
        return best;
    }

    public static Vector2? FindNearestUnwateredCrop(Farm farm, Vector2 from, HashSet<Vector2>? excludedTiles = null)
    {
        Vector2? best = null;
        float bestDist = float.MaxValue;
        foreach (var pair in farm.terrainFeatures.Pairs)
        {
            if (excludedTiles != null && excludedTiles.Contains(pair.Key))
                continue;

            if (pair.Value is HoeDirt dirt && dirt.crop != null && dirt.state.Value != HoeDirt.watered)
            {
                if (IsBetterOrderedTarget(pair.Key, best, from, ref bestDist))
                    best = pair.Key;
            }
        }
        return best;
    }

    public static Vector2? FindNearestDebris(Farm farm, Vector2 from, HashSet<Vector2>? excludedTiles = null)
    {
        Vector2? best = null;
        float bestDist = float.MaxValue;
        foreach (var pair in farm.Objects.Pairs)
        {
            if (excludedTiles != null && excludedTiles.Contains(pair.Key))
                continue;

            if (IsSafeClearableDebris(farm, pair.Key, pair.Value))
            {
                if (IsBetterOrderedTarget(pair.Key, best, from, ref bestDist))
                    best = pair.Key;
            }
        }
        return best;
    }

    public static Vector2? FindReachableWaterEdge(Farm farm, NPC lily)
    {
        lily.willDestroyObjectsUnderfoot = false;
        Point origin = lily.TilePoint;
        var candidates = new List<(Point tile, float distSq)>();

        int w = farm.map.Layers[0].LayerWidth;
        int h = farm.map.Layers[0].LayerHeight;
        for (int x = 2; x < w - 2; x += 2)
        {
            for (int y = 2; y < h - 2; y += 2)
            {
                if (!farm.isWaterTile(x, y))
                    continue;

                Point[] neighbors = { new(x, y - 1), new(x, y + 1), new(x - 1, y), new(x + 1, y) };
                foreach (Point stand in neighbors)
                {
                    if (!MapTileHelper.IsTileWalkable(farm, stand))
                        continue;

                    float d = Vector2.DistanceSquared(new Vector2(origin.X, origin.Y), new Vector2(stand.X, stand.Y));
                    candidates.Add((stand, d));
                }
            }
        }

        foreach (var item in candidates.OrderBy(c => c.distSq))
        {
            var path = PathFindController.findPathForNPCSchedules(origin, item.tile, farm, 10000, lily);
            if (path != null && path.Count > 0)
                return new Vector2(item.tile.X, item.tile.Y);
        }

        return null;
    }
}