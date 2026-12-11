using System;
using System.Collections.Generic;
using System.Linq;
using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.GuildBag;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Objects;
using StardewValley.Tools;

namespace LilyYourFarmmatePlus.Features.MineCompanion;

/// <summary>
/// Scans the current Mine / Skull Cavern / Volcano floor for valuable ore veins,
/// gem nodes, breakable crates/barrels, floor crystals/forage, and blocking rocks.
/// Breaks rocks properly so stone/coal/geode drops and shatter particles spawn naturally,
/// and automatically collects dropped ore/gem/monster loot debris into Lily's Guild Bag.
/// </summary>
public static class MineOreScanner
{
    public sealed record OreTarget(Vector2 Tile, StardewValley.Object Obj, string DisplayLabel, bool IsFloorForage, int Priority);

    private static readonly Dictionary<string, (string Label, int Priority)> ValuableNodeIds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["46"]  = ("Mystic Stone", 100),
        ["765"] = ("Iridium Node", 95),
        ["95"]  = ("Radioactive Node", 95),
        ["2"]   = ("Diamond Node", 90),
        ["44"]  = ("Gem Node", 85),
        ["4"]   = ("Ruby Node", 80),
        ["12"]  = ("Emerald Node", 80),
        ["6"]   = ("Jade Node", 78),
        ["14"]  = ("Aquamarine Node", 75),
        ["8"]   = ("Amethyst Node", 72),
        ["10"]  = ("Topaz Node", 70),
        ["764"] = ("Gold Node", 65),
        ["290"] = ("Iron Node", 55),
        ["850"] = ("Iron Node", 55),
        ["849"] = ("Copper Node", 45),
        ["751"] = ("Copper Node", 45),
        ["843"] = ("Cinder Shard Node", 68),
        ["844"] = ("Cinder Shard Node", 68),
        ["75"]  = ("Geode Node", 50),
        ["76"]  = ("Frozen Geode Node", 52),
        ["77"]  = ("Magma Geode Node", 58),
        ["819"] = ("Omni Geode Node", 62),
        ["845"] = ("Volcano Stone", 40),
        ["846"] = ("Volcano Stone", 40),
        ["847"] = ("Volcano Stone", 40)
    };

    private static readonly HashSet<string> FloorForageIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "80",  // Quartz
        "82",  // Fire Quartz
        "84",  // Frozen Tear
        "86",  // Earth Crystal
        "78",  // Cave Carrot
        "420", // Red Mushroom
        "422", // Purple Mushroom
        "851"  // Magma Cap
    };

    private static readonly HashSet<string> CollectibleDropIds = new(StringComparer.OrdinalIgnoreCase)
    {
        // Ores & bars
        "378", "380", "384", "386", "909", "848", // Copper, Iron, Gold, Iridium, Radioactive Ore, Cinder Shard
        // Gems & crystals
        "72", "64", "60", "70", "62", "66", "68", "74", // Diamond, Ruby, Emerald, Jade, Aquamarine, Amethyst, Topaz, Prismatic Shard
        "80", "82", "84", "86", // Quartz, Fire Quartz, Frozen Tear, Earth Crystal
        // Geodes, cave forage & basic mining drops
        "535", "536", "537", "749", "275", "791", // Geode, Frozen Geode, Magma Geode, Omni Geode, Artifact Trove, Golden Coconut
        "382", "390", "92", "78", "420", "422", "851", // Coal, Stone, Sap, Cave Carrot, Mushrooms, Magma Cap
        // Monster loot
        "766", "767", "768", "769", "684", "881" // Slime, Bat Wing, Solar Essence, Void Essence, Bug Meat, Bone Fragment
    };

    private static readonly Point[] CardinalOffsets =
    {
        new(0, 1),  // Down
        new(1, 0),  // Right
        new(-1, 0), // Left
        new(0, -1)  // Up
    };

    /// <summary>
    /// Mencari tile kosong yang tepat bersebelahan (4-arah) dengan target ore/peti
    /// agar Lily bisa berhenti tepat di sebelah target dan mengayunkan beliungnya.
    /// </summary>
    public static bool TryFindAdjacentStandTile(GameLocation loc, Point targetTile, Point fromTile, out Point standTile)
    {
        standTile = targetTile;
        int bestDist = int.MaxValue;
        bool found = false;

        foreach (Point offset in CardinalOffsets)
        {
            Point candidate = new(targetTile.X + offset.X, targetTile.Y + offset.Y);
            if (!MapTileHelper.IsTileWalkable(loc, candidate))
                continue;

            int d = Math.Abs(candidate.X - fromTile.X) + Math.Abs(candidate.Y - fromTile.Y);
            if (d < bestDist)
            {
                bestDist = d;
                standTile = candidate;
                found = true;
            }
        }

        return found;
    }

    public static OreTarget? FindBlockingRockIfSurrounded(GameLocation loc, NPC lily, Vector2 desiredGoalPos, bool isMovementBlocked)
    {
        if (loc is not MineShaft && loc is not VolcanoDungeon)
            return null;

        Point center = lily.TilePoint;
        int blockedSides = 0;
        List<(Vector2 Tile, StardewValley.Object Obj, float GoalDist)> adjacentRocks = new();

        foreach (Point offset in CardinalOffsets)
        {
            Point check = new(center.X + offset.X, center.Y + offset.Y);
            Vector2 checkVec = new(check.X, check.Y);

            if (loc.Objects.TryGetValue(checkVec, out StardewValley.Object? obj) && obj != null
                && (IsBreakableMineRock(obj) || obj is BreakableContainer))
            {
                blockedSides++;
                float distToGoal = Vector2.Distance(checkVec * Game1.tileSize, desiredGoalPos);
                adjacentRocks.Add((checkVec, obj, distToGoal));
            }
            else if (!loc.isTilePassable(new xTile.Dimensions.Location(check.X, check.Y), Game1.viewport))
            {
                blockedSides++;
            }
        }

        if (adjacentRocks.Count == 0)
            return null;

        if (blockedSides >= 3 || isMovementBlocked)
        {
            var chosen = adjacentRocks.OrderBy(r => r.GoalDist).First();
            return new OreTarget(chosen.Tile, chosen.Obj, chosen.Obj.DisplayName ?? "Rock", IsFloorForage: false, Priority: 120);
        }

        return null;
    }

    public static bool IsBreakableMineRock(StardewValley.Object obj)
    {
        if (obj == null)
            return false;

        string rawId = obj.ItemId ?? "";
        if (ValuableNodeIds.ContainsKey(rawId))
            return true;

        return obj.Name.Contains("Stone", StringComparison.OrdinalIgnoreCase)
            || obj.Name.Contains("Boulder", StringComparison.OrdinalIgnoreCase)
            || obj.Name.Contains("Node", StringComparison.OrdinalIgnoreCase)
            || obj.QualifiedItemId is "(O)343" or "(O)450" or "(O)668" or "(O)670" or "(O)32" or "(O)34" or "(O)36" or "(O)38" or "(O)40" or "(O)42";
    }

    public static OreTarget? ScanBestTarget(
        GameLocation loc,
        Vector2 anchorPos,
        Vector2 lilyPos,
        float maxRadiusTiles = 80.0f,
        HashSet<Vector2>? ignoredTiles = null)
    {
        if (loc is not MineShaft && loc is not VolcanoDungeon)
            return null;

        float maxDistPx = maxRadiusTiles * Game1.tileSize;
        OreTarget? best = null;
        float bestScore = float.MinValue;

        foreach (var pair in loc.Objects.Pairs)
        {
            Vector2 tile = pair.Key;
            if (ignoredTiles != null && ignoredTiles.Contains(tile))
                continue;

            StardewValley.Object obj = pair.Value;
            if (obj == null)
                continue;

            Vector2 worldPos = tile * Game1.tileSize;
            float distToAnchor = Vector2.Distance(worldPos, anchorPos);
            if (distToAnchor > maxDistPx)
                continue;

            string rawId = obj.ItemId ?? "";
            bool isNode = ValuableNodeIds.TryGetValue(rawId, out var nodeInfo);
            bool isCrate = !isNode && obj is BreakableContainer;
            bool isForage = !isNode && !isCrate && obj.IsSpawnedObject && FloorForageIds.Contains(rawId);

            if (!isNode && !isCrate && !isForage)
                continue;

            string label = isNode
                ? nodeInfo.Label
                : isCrate
                    ? "Mine Crate"
                    : (obj.DisplayName ?? "Crystal");
            int basePriority = isNode
                ? nodeInfo.Priority
                : isCrate
                    ? 58
                    : 62;

            float distToLilyTiles = Vector2.Distance(worldPos, lilyPos) / Game1.tileSize;
            float score = basePriority - (distToLilyTiles * 3.8f);

            if (score > bestScore)
            {
                bestScore = score;
                best = new OreTarget(tile, obj, label, isForage, basePriority);
            }
        }

        return best;
    }

    /// <summary>
    /// Batu atau peti terdekat di arah tujuan, dipakai saat jalur jalan buntu supaya Lily membuka lorong sendiri.
    /// </summary>
    public static OreTarget? FindRockToward(GameLocation loc, Point from, Point goal)
    {
        if (loc is not MineShaft && loc is not VolcanoDungeon)
            return null;

        int dx = Math.Sign(goal.X - from.X);
        int dy = Math.Sign(goal.Y - from.Y);
        Point[] checks =
        {
            new(from.X + dx, from.Y),
            new(from.X, from.Y + dy),
            new(from.X + dx, from.Y + dy),
            new(from.X + 1, from.Y),
            new(from.X - 1, from.Y),
            new(from.X, from.Y + 1),
            new(from.X, from.Y - 1)
        };

        int fromDist = Math.Abs(goal.X - from.X) + Math.Abs(goal.Y - from.Y);
        OreTarget? best = null;
        int bestDist = fromDist + 1;

        foreach (Point check in checks)
        {
            if (check.X == from.X && check.Y == from.Y)
                continue;

            Vector2 tile = new(check.X, check.Y);
            if (!loc.Objects.TryGetValue(tile, out StardewValley.Object? obj) || obj == null
                || (!IsBreakableMineRock(obj) && obj is not BreakableContainer))
                continue;

            int dist = Math.Abs(goal.X - check.X) + Math.Abs(goal.Y - check.Y);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = new OreTarget(tile, obj, obj.DisplayName ?? "Rock", IsFloorForage: false, Priority: 30);
            }
        }

        return best;
    }

    public static bool MineOrCollectTarget(GameLocation loc, OreTarget target, Farmer player)
    {
        if (!loc.Objects.TryGetValue(target.Tile, out StardewValley.Object? current) || current != target.Obj)
            return false;

        Vector2 worldCenter = new((target.Tile.X + 0.5f) * Game1.tileSize, (target.Tile.Y + 0.5f) * Game1.tileSize);

        // Case 1: Floor crystal / cave forage -> simpan ke Tas Lily (atau inventory jika perlu)
        if (target.IsFloorForage)
        {
            Item? forageItem = ItemRegistry.Create(current.QualifiedItemId);
            loc.Objects.Remove(target.Tile);
            if (forageItem != null)
                GuildBagService.AddItemToLilyBox(forageItem);

            Game1.playSound("pickUpItem");
            return true;
        }

        int pickaxeLevel = player.Items.OfType<Pickaxe>().Select(p => p.UpgradeLevel).DefaultIfEmpty(2).Max();
        Pickaxe virtualPickaxe = new() { UpgradeLevel = Math.Max(2, pickaxeLevel) };

        // Case 2: Peti/tong kayu tambang (BreakableContainer)
        if (current is BreakableContainer container)
        {
            if (container.performToolAction(virtualPickaxe))
                loc.Objects.Remove(target.Tile);
            return true;
        }

        // Case 3: Break rock / ore / gem node properly with real shatter & drops
        int tileX = (int)target.Tile.X;
        int tileY = (int)target.Tile.Y;
        int pixelX = (int)worldCenter.X;
        int pixelY = (int)worldCenter.Y;

        if (current.MinutesUntilReady > 1)
        {
            current.MinutesUntilReady = Math.Max(1, current.MinutesUntilReady - (2 + virtualPickaxe.UpgradeLevel));
            Game1.playSound("hammer");
            SpawnRockChipParticles(loc, target.Tile, count: 3);
            return false;
        }

        string brokenItemId = current.ItemId;

        virtualPickaxe.DoFunction(loc, pixelX, pixelY, 1, player);

        if (loc.Objects.ContainsKey(target.Tile))
        {
            loc.Objects.Remove(target.Tile);
            loc.OnStoneDestroyed(brokenItemId, tileX, tileY, player);

            Game1.createItemDebris(ItemRegistry.Create("(O)390"), worldCenter, Game1.random.Next(4), loc);
            if (Game1.random.NextDouble() < 0.20)
                Game1.createItemDebris(ItemRegistry.Create("(O)382"), worldCenter, Game1.random.Next(4), loc);
        }

        Game1.playSound("stoneCrack");
        SpawnRockChipParticles(loc, target.Tile, count: 6);
        return true;
    }

    /// <summary>
    /// Automatically collects dropped ore, gems, geodes, coal, stone, and monster loot debris near Lily
    /// straight into Lily's Guild Bag.
    /// </summary>
    public static int CollectNearbyMineDrops(GameLocation loc, Vector2 lilyPos, Farmer player, float radiusTiles = 3.5f)
    {
        if (loc == null || player == null || loc.debris == null || loc.debris.Count == 0)
            return 0;

        float maxDistPx = radiusTiles * Game1.tileSize;
        int collectedCount = 0;

        for (int i = loc.debris.Count - 1; i >= 0; i--)
        {
            Debris d = loc.debris[i];
            if (d == null || d.Chunks.Count == 0)
                continue;

            Item? dropItem = d.item ?? (d.itemId.Value != null ? ItemRegistry.Create(d.itemId.Value) : null);
            if (dropItem == null)
                continue;

            string rawId = dropItem.ItemId ?? "";
            if (!CollectibleDropIds.Contains(rawId)
                && dropItem.Category != StardewValley.Object.GemCategory
                && dropItem.Category != StardewValley.Object.mineralsCategory
                && dropItem.Category != StardewValley.Object.monsterLootCategory)
                continue;

            for (int c = d.Chunks.Count - 1; c >= 0; c--)
            {
                Chunk chunk = d.Chunks[c];
                if (Vector2.Distance(chunk.position.Value, lilyPos) > maxDistPx)
                    continue;

                Item oneCopy = dropItem.getOne();
                GuildBagService.AddItemToLilyBox(oneCopy);
                d.Chunks.RemoveAt(c);
                collectedCount++;
            }

            if (d.Chunks.Count == 0)
                loc.debris.RemoveAt(i);
        }

        if (collectedCount > 0)
            Game1.playSound("coin");

        return collectedCount;
    }

    private static void SpawnRockChipParticles(GameLocation loc, Vector2 tile, int count)
    {
        Vector2 basePos = tile * Game1.tileSize;
        for (int i = 0; i < count; i++)
        {
            Vector2 offset = new(Game1.random.Next(-12, 28), Game1.random.Next(-12, 28));
            loc.temporarySprites.Add(new TemporaryAnimatedSprite(
                "TileSheets\\animations",
                new Rectangle(0, 128, 64, 64),
                55f,
                4,
                1,
                basePos + offset,
                flicker: false,
                flipped: Game1.random.Next(2) == 0,
                1f,
                0f,
                Color.LightGray,
                0.75f,
                0f,
                0f,
                0f
            ));
        }
    }
}
