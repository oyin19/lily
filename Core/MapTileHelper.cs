using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Objects;
using StardewValley.Pathfinding;
using StardewValley.TerrainFeatures;
using xTile.Dimensions;

namespace LilyYourFarmmatePlus.Core;

public static class MapTileHelper
{
    public static Action<string>? OnPathDebugLog { get; set; }
    private static Point _lastDebugStart = new(-999, -999);
    private static Point _lastDebugGoal = new(-999, -999);
    private static int _samePathSpamCount;

    public static bool IsInsideMapBoundary(GameLocation loc, Point tile, bool blockEdgeWarps = true)
    {
        if (loc?.Map == null || loc.Map.Layers.Count == 0)
            return false;

        int w = loc.Map.Layers[0].LayerWidth;
        int h = loc.Map.Layers[0].LayerHeight;
        int margin = !blockEdgeWarps ? 0 : (loc.IsOutdoors ? 2 : 1);
        if (tile.X < margin || tile.Y < margin || tile.X >= w - margin || tile.Y >= h - margin)
            return false;

        if (blockEdgeWarps && loc.IsOutdoors && loc.warps != null)
        {
            foreach (Warp? warp in loc.warps)
            {
                if (warp != null && warp.X == tile.X && warp.Y == tile.Y)
                    return false;
            }
        }

        return true;
    }

    public static bool IsTileWalkable(GameLocation loc, Point tile, bool allowEdgeWarps = false)
    {
        if (!IsInsideMapBoundary(loc, tile, blockEdgeWarps: !allowEdgeWarps))
            return false;

        // Selalu izinkan melangkah di tangga/keset pintu FarmHouse agar tidak nyangkut saat keluar/masuk pintu
        if (loc is Farm homeFarm)
        {
            Point door = homeFarm.GetMainFarmHouseEntry();
            if (Math.Abs(tile.X - door.X) <= 1 && tile.Y >= door.Y && tile.Y <= door.Y + 2)
                return true;
        }

        if (loc.isWaterTile(tile.X, tile.Y))
            return false;

        // 1. Wajib ada tile lantai di Back dan tidak ditandai Passable=F / NoPath / NPCBarrier
        var backLayer = loc.Map.GetLayer("Back");
        if (backLayer?.Tiles[tile.X, tile.Y] == null)
            return false;

        if (string.Equals(loc.doesTileHaveProperty(tile.X, tile.Y, "Passable", "Back"), "F", StringComparison.OrdinalIgnoreCase))
            return false;

        if (loc.doesTileHaveProperty(tile.X, tile.Y, "NoPath", "Back") != null
            || loc.doesTileHaveProperty(tile.X, tile.Y, "NPCBarrier", "Back") != null)
            return false;

        // Cek layer tambahan peta kustom (SVE / Velvet Veil Farm sering menaruh tebing di Back2)
        if (loc.Map.GetLayer("Back2") != null &&
            string.Equals(loc.doesTileHaveProperty(tile.X, tile.Y, "Passable", "Back2"), "F", StringComparison.OrdinalIgnoreCase))
            return false;

        // 2. Layer Buildings & Buildings2: semua dinding tebing/pagar peta tanpa Passable=T WAJIB diblokir
        if (IsSolidBuildingLayerTile(loc, "Buildings", tile.X, tile.Y)
            || IsSolidBuildingLayerTile(loc, "Buildings2", tile.X, tile.Y))
            return false;

        // 3. Cek objek, pohon, semak, tunggul besar, dan furnitur
        Vector2 tileVec = new(tile.X, tile.Y);
        if (loc.Objects.TryGetValue(tileVec, out StardewValley.Object obj) && obj != null)
        {
            bool isOpenableGate = obj is Fence fence && fence.isGate.Value;
            if (!obj.isPassable() && !isOpenableGate)
                return false;
        }

        if (loc.terrainFeatures.TryGetValue(tileVec, out TerrainFeature tf))
        {
            if (tf is Tree tree && tree.growthStage.Value >= 1)
                return false;
            if (tf is FruitTree or Bush or GiantCrop)
                return false;
        }

        Microsoft.Xna.Framework.Rectangle tileBox = new(
            tile.X * Game1.tileSize + 6,
            tile.Y * Game1.tileSize + 6,
            Game1.tileSize - 12,
            Game1.tileSize - 12
        );

        foreach (LargeTerrainFeature ltf in loc.largeTerrainFeatures)
        {
            if (ltf != null && ltf.getBoundingBox().Intersects(tileBox))
                return false;
        }

        foreach (ResourceClump clump in loc.resourceClumps)
        {
            if (clump != null && clump.occupiesTile(tile.X, tile.Y))
                return false;
        }

        Furniture? furn = loc.GetFurnitureAt(tileVec);
        if (furn != null && furn.furniture_type.Value != 12)
            return false;

        // 4. Cek passability koordinat TILE + kolisi identik dengan Pemain (isFarmer: true)
        if (!loc.isTilePassable(new Location(tile.X, tile.Y), Game1.viewport))
            return false;

        Character? probe = Game1.player;
        if (probe != null && loc.isCollidingPosition(tileBox, Game1.viewport, isFarmer: true, damagesFarmer: 0, glider: false, probe))
            return false;

        return true;
    }

    private static bool IsSolidBuildingLayerTile(GameLocation loc, string layerName, int x, int y)
    {
        var layer = loc.Map?.GetLayer(layerName);
        if (layer == null || x < 0 || y < 0 || x >= layer.LayerWidth || y >= layer.LayerHeight)
            return false;

        if (layer.Tiles[x, y] == null)
            return false;

        return !string.Equals(loc.doesTileHaveProperty(x, y, "Passable", layerName), "T", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Pencari rute A* 4-arah murni (Atas/Bawah/Kiri/Kanan).
    /// Tidak pernah memotong sudut diagonal atau memanjat tebing Hilltop/custom map.
    /// Jika jalur zigzag terhalang, akan memutar mencari jalan lain atau mengembalikan null jika buntu.
    /// </summary>
    public static Stack<Point>? FindStrictWalkablePath(GameLocation loc, Point start, Point goal, int maxExpandedNodes = 2500, bool allowEdgeWarps = false)
    {
        if (loc?.Map == null)
            return null;

        if (start == goal)
            return new Stack<Point>();

        if (!allowEdgeWarps && !IsTileWalkable(loc, goal))
            return null;

        var open = new PriorityQueue<Point, int>();
        var cameFrom = new Dictionary<Point, Point>(256);
        var gScore = new Dictionary<Point, int>(256) { [start] = 0 };
        var closed = new HashSet<Point>();

        open.Enqueue(start, Heuristic(start, goal));

        Point[] dirs = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };
        int expanded = 0;

        while (open.Count > 0 && expanded < maxExpandedNodes)
        {
            Point current = open.Dequeue();
            if (!closed.Add(current))
                continue;

            if (current == goal)
            {
                var path = new Stack<Point>();
                Point step = goal;
                while (step != start)
                {
                    path.Push(step);
                    step = cameFrom[step];
                }
                return path;
            }

            expanded++;
            int nextG = gScore[current] + 1;

            foreach (Point d in dirs)
            {
                Point next = new(current.X + d.X, current.Y + d.Y);
                if (closed.Contains(next))
                    continue;

                if (next != goal && !IsTileWalkable(loc, next, allowEdgeWarps))
                    continue;

                if (!gScore.TryGetValue(next, out int oldG) || nextG < oldG)
                {
                    gScore[next] = nextG;
                    cameFrom[next] = current;
                    open.Enqueue(next, nextG + Heuristic(next, goal));
                }
            }
        }

        return null;
    }

    public static bool TryStartStrictPath(NPC npc, GameLocation loc, Point targetTile, int facing = 2, int maxExpandedNodes = 2500, bool allowEdgeWarps = false)
    {
        if (npc == null || loc == null)
            return false;

        npc.willDestroyObjectsUnderfoot = false;
        if (!(loc is Farm farmLoc && IsNearFarmHouseDoor(farmLoc, npc.TilePoint, 4)))
            SnapNpcOutOfInvalidTile(npc);

        Point start = npc.TilePoint;
        Point safeGoal;
        if (allowEdgeWarps && IsInsideMapBoundary(loc, targetTile, blockEdgeWarps: false))
            safeGoal = targetTile;
        else if (!TryFindSafeTileNear(loc, targetTile, 3, out safeGoal))
        {
            LogPathDebug(loc.Name, start, targetTile, false, "GAGAL: Target & radius 3 tile di sekitarnya tidak walkable/terblokir");
            return false;
        }

        if (start == safeGoal)
        {
            npc.FacingDirection = facing;
            LogPathDebug(loc.Name, start, safeGoal, true, "SUKSES: Sudah berada di titik tujuan");
            return true;
        }

        // Naikkan anggaran node A* otomatis untuk peta luar ruangan yang luas (Farm / Town / Forest)
        int effectiveMaxNodes = loc.IsOutdoors ? Math.Max(maxExpandedNodes, 6500) : maxExpandedNodes;

        Stack<Point>? route = FindStrictWalkablePath(loc, start, safeGoal, effectiveMaxNodes, allowEdgeWarps);
        if ((route == null || route.Count == 0) && Heuristic(start, safeGoal) > 10)
        {
            // Coba titik antara (waypoint) di 50% dan 30% jarak jika jalur langsung masih terhalang sudut tebing/bangunan
            foreach (float ratio in new[] { 0.5f, 0.3f })
            {
                Point mid = new(
                    (int)Math.Round(start.X + (safeGoal.X - start.X) * ratio),
                    (int)Math.Round(start.Y + (safeGoal.Y - start.Y) * ratio)
                );
                if (TryFindSafeTileNear(loc, mid, 8, out Point safeMid) && safeMid != start)
                {
                    route = FindStrictWalkablePath(loc, start, safeMid, effectiveMaxNodes, allowEdgeWarps);
                    if (route != null && route.Count > 0)
                        break;
                }
            }
        }

        if (route == null || route.Count == 0)
        {
            string reason = !allowEdgeWarps && !IsTileWalkable(loc, safeGoal)
                ? "GAGAL: Goal terblokir (tebing/bangunan/portal)"
                : $"GAGAL: Rute buntu / terhalang rintangan (batas {maxExpandedNodes} node)";
            LogPathDebug(loc.Name, start, safeGoal, false, reason);
            return false;
        }

        LogPathDebug(loc.Name, start, safeGoal, true, $"SUKSES: {route.Count} langkah");
        npc.controller = new PathFindController(route, npc, loc);
        return true;
    }

    private static void LogPathDebug(string mapName, Point start, Point goal, bool success, string resultText)
    {
        if (OnPathDebugLog == null)
            return;

        if (start == _lastDebugStart && goal == _lastDebugGoal)
        {
            _samePathSpamCount++;
            if (_samePathSpamCount == 3)
                OnPathDebugLog($"[PathDebug] MONDAR-MANDIR terdeteksi di {mapName}: ({start.X},{start.Y}) -> ({goal.X},{goal.Y}) | {resultText}");
            return;
        }

        _lastDebugStart = start;
        _lastDebugGoal = goal;
        _samePathSpamCount = 1;
        OnPathDebugLog($"[PathDebug] {mapName}: ({start.X},{start.Y}) -> ({goal.X},{goal.Y}) | {resultText}");
    }

    private static int Heuristic(Point a, Point b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    public static bool IsNearFarmHouseDoor(Farm? farm, Point tile, int radiusTiles = 3)
    {
        farm ??= Game1.getFarm();
        if (farm == null)
            return false;

        Point door = farm.GetMainFarmHouseEntry();
        return Math.Abs(tile.X - door.X) <= radiusTiles && Math.Abs(tile.Y - (door.Y + 1)) <= radiusTiles;
    }

    public static Point GetFarmHouseFunnelSpot(Farm? farm = null)
    {
        farm ??= Game1.getFarm();
        if (farm == null)
            return new Point(68, 17);

        Point door = farm.GetMainFarmHouseEntry();
        return FindSafeTileNear(farm, new Point(door.X + 4, door.Y + 2), 4);
    }

    public static Point GetSafeFarmHouseDoorOutside(Farm? farm = null)
    {
        farm ??= Game1.getFarm();
        if (farm == null)
            return new Point(64, 16);

        Point door = farm.GetMainFarmHouseEntry();
        return door;
    }

    public static bool TryFindSafeTileNear(GameLocation loc, Point origin, int maxRadius, out Point result)
    {
        result = origin;
        if (loc == null)
            return false;

        if (IsTileWalkable(loc, origin))
            return true;

        for (int r = 1; r <= maxRadius; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    if (Math.Abs(dx) != r && Math.Abs(dy) != r)
                        continue;

                    Point candidate = new(origin.X + dx, origin.Y + dy);
                    if (IsTileWalkable(loc, candidate))
                    {
                        result = candidate;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    public static Point FindSafeTileNear(GameLocation loc, Point origin, int maxRadius = 6)
    {
        return TryFindSafeTileNear(loc, origin, maxRadius, out Point safe) ? safe : origin;
    }

    public static void SnapNpcOutOfInvalidTile(NPC npc)
    {
        if (npc?.currentLocation == null)
            return;

        Point cur = npc.TilePoint;
        if (IsTileWalkable(npc.currentLocation, cur))
            return;

        if (TryFindSafeTileNear(npc.currentLocation, cur, maxRadius: 10, out Point safe) && safe != cur)
        {
            npc.controller = null;
            npc.Halt();
            npc.Position = new Vector2(safe.X * Game1.tileSize, safe.Y * Game1.tileSize);
        }
    }
}