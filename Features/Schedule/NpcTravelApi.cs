using System;
using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Pathfinding;

namespace LilyYourFarmmatePlus.Features.Schedule;

/// <summary>
/// Cross-map NPC travel API built on Stardew Valley's native schedule pathfinder
/// (NPC.pathfindToNextScheduleLocation) with SpaceCore Farm-blacklist protection
/// and safe Vanilla/SVE multi-hop fallback.
/// </summary>
public static class NpcTravelApi
{
    /// <summary>
    /// Ticks after a farm-exit warp. Keeps the farm leash from pulling Lily
    /// back to the porch on the frames right after she leaves a cliff map.
    /// </summary>
    public static int OffFarmTravelLockTicks { get; private set; }

    public static void TickOffFarmTravelLock()
    {
        if (OffFarmTravelLockTicks > 0)
            OffFarmTravelLockTicks--;
    }

    public static void ResetTravelLock()
    {
        OffFarmTravelLockTicks = 0;
    }

    public static bool TravelTo(NPC npc, string targetLocationName, Point targetTile, int facingDirection = 2)
    {
        if (npc == null || npc.currentLocation == null)
            return false;

        GameLocation? destLoc = Game1.getLocationFromName(targetLocationName);
        if (destLoc == null)
            return false;

        Point safeDest = MapTileHelper.FindSafeTileNear(destLoc, targetTile, 4);
        npc.farmerPassesThrough = true;
        npc.willDestroyObjectsUnderfoot = false;

        // Same map: strict A* 4-arah (anti manjat tebing)
        if (string.Equals(npc.currentLocation.Name, destLoc.Name, StringComparison.OrdinalIgnoreCase))
        {
            return MapTileHelper.TryStartStrictPath(npc, destLoc, safeDest, facingDirection);
        }

        // 1. Inside FarmHouse -> walk to front door and exit to Farm
        if (npc.currentLocation is StardewValley.Locations.FarmHouse house && !string.Equals(destLoc.Name, "FarmHouse", StringComparison.OrdinalIgnoreCase))
        {
            Point door = LocationAnchorResolver.GetFarmHouseInsideEntry();
            float dist = Vector2.Distance(new Vector2(npc.TilePoint.X, npc.TilePoint.Y), new Vector2(door.X, door.Y));
            if (dist <= 2.2f)
            {
                GameLocation? farmLoc = Game1.getLocationFromName("Farm");
                if (farmLoc != null)
                {
                    Point yard = MapTileHelper.GetSafeFarmHouseDoorOutside(farmLoc as Farm);
                    Game1.warpCharacter(npc, farmLoc, new Vector2(yard.X, yard.Y));
                    npc.Position = new Vector2(yard.X * Game1.tileSize, yard.Y * Game1.tileSize);
                }
                return true;
            }

            var ctrl = new PathFindController(npc, house, door, 2);
            if (ctrl.pathToEndPoint != null && ctrl.pathToEndPoint.Count > 0)
                npc.controller = ctrl;
            else
                MovementHelper.TryStepToward(npc, new Vector2(door.X * Game1.tileSize, door.Y * Game1.tileSize), 3f);
            return true;
        }

        // 2. On Farm -> walk to FarmHouse door OR east exit toward BusStop
        if (npc.currentLocation is Farm farm && !string.Equals(destLoc.Name, "Farm", StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(destLoc.Name, "FarmHouse", StringComparison.OrdinalIgnoreCase))
            {
                Point door = MapTileHelper.GetSafeFarmHouseDoorOutside(farm);
                float dist = Vector2.Distance(new Vector2(npc.TilePoint.X, npc.TilePoint.Y), new Vector2(door.X, door.Y));
                if (dist <= 2.5f || MapTileHelper.IsNearFarmHouseDoor(farm, npc.TilePoint, 3))
                {
                    Point inside = LocationAnchorResolver.GetFarmHouseInsideEntry();
                    Game1.warpCharacter(npc, destLoc, new Vector2(inside.X, inside.Y));
                    npc.Position = new Vector2(inside.X * Game1.tileSize, inside.Y * Game1.tileSize);
                    return true;
                }

                // Funnel through the mailbox/path junction first if coming from far away (> 6 tiles)
                Point funnel = MapTileHelper.GetFarmHouseFunnelSpot(farm);
                float distToFunnel = Vector2.Distance(new Vector2(npc.TilePoint.X, npc.TilePoint.Y), new Vector2(funnel.X, funnel.Y));
                Point targetStep = (dist > 6.0f && distToFunnel > 2.5f && npc.TilePoint.X > door.X + 2)
                    ? funnel
                    : door;

                TryWalkWithWaypoints(npc, farm, targetStep, 0);
                return true;
            }

            Point eastExit = Features.FarmHelper.ShopRouteResolver.GetFarmExitTowardTown(farm);
            float exitDist = Vector2.Distance(new Vector2(npc.TilePoint.X, npc.TilePoint.Y), new Vector2(eastExit.X, eastExit.Y));
            if (exitDist <= 3.0f)
            {
                WarpToBusStopFromFarm(npc);
                return true;
            }

            // Hilltop / peta bertebing sering hanya menemukan waypoint 1 ubin di beranda.
            // Jalur yang tidak mendekati pintu timur dianggap gagal, lalu warp sekali
            // supaya Lily tidak maju-mundur di depan FarmHouse.
            if (TryWalkTowardFarmExit(npc, farm, eastExit))
                return true;

            WarpToBusStopFromFarm(npc);
            return true;
        }

        // 2.5. Step-by-step walk through BusStop -> Town or BusStop -> Farm (immune to SpaceCore Farm blacklist)
        if (string.Equals(npc.currentLocation.Name, "BusStop", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(destLoc.Name, "BusStop", StringComparison.OrdinalIgnoreCase))
        {
            bool goingHome = string.Equals(destLoc.Name, "Farm", StringComparison.OrdinalIgnoreCase)
                || string.Equals(destLoc.Name, "FarmHouse", StringComparison.OrdinalIgnoreCase);
            string nextMapName = goingHome ? "Farm" : "Town";

            Point exitTile = goingHome
                ? LocationAnchorResolver.GetBusStopFromFarmSpot()
                : FindWarpExitTile(npc.currentLocation, "Town", new Point(34, 23));

            float d = Vector2.Distance(new Vector2(npc.TilePoint.X, npc.TilePoint.Y), new Vector2(exitTile.X, exitTile.Y));
            if (d <= 2.5f)
            {
                GameLocation? nextLoc = Game1.getLocationFromName(nextMapName);
                if (nextLoc != null)
                {
                    Point entry = goingHome && nextLoc is Farm nextFarm
                        ? Features.FarmHelper.ShopRouteResolver.GetFarmExitTowardTown(nextFarm)
                        : Features.FarmHelper.ShopRouteResolver.GetTownEntrance(nextLoc);
                    Game1.warpCharacter(npc, nextLoc, new Vector2(entry.X, entry.Y));
                    npc.Position = new Vector2(entry.X * Game1.tileSize, entry.Y * Game1.tileSize);
                }
                return true;
            }

            var busCtrl = new PathFindController(npc, npc.currentLocation, exitTile, goingHome ? 3 : 1);
            if (busCtrl.pathToEndPoint != null && busCtrl.pathToEndPoint.Count > 0)
                npc.controller = busCtrl;
            else
                MovementHelper.TryStepToward(npc, new Vector2(exitTile.X * Game1.tileSize, exitTile.Y * Game1.tileSize), 3f);
            return true;
        }

        // 3. Native schedule pathfinder from Town/Saloon/etc.
        // Route via BusStop when heading back to Farm/FarmHouse to avoid SpaceCore Farm path blacklist
        bool isHeadingToFarm = string.Equals(destLoc.Name, "Farm", StringComparison.OrdinalIgnoreCase)
            || string.Equals(destLoc.Name, "FarmHouse", StringComparison.OrdinalIgnoreCase);

        string scheduleTargetMap = isHeadingToFarm ? "BusStop" : destLoc.Name;
        Point scheduleTargetTile = isHeadingToFarm ? LocationAnchorResolver.GetBusStopFromFarmSpot() : safeDest;
        int scheduleTargetFacing = isHeadingToFarm ? 3 : facingDirection;

        try
        {
            SchedulePathDescription? desc = npc.pathfindToNextScheduleLocation(
                "daily",
                npc.currentLocation.Name,
                npc.TilePoint.X,
                npc.TilePoint.Y,
                scheduleTargetMap,
                scheduleTargetTile.X,
                scheduleTargetTile.Y,
                scheduleTargetFacing,
                null,
                null
            );

            if (desc?.route != null && desc.route.Count > 0)
            {
                npc.DirectionsToNewLocation = desc;
                npc.controller = new PathFindController(desc.route, npc, npc.currentLocation);
                return true;
            }
        }
        catch
        {
            // Fall through to SVE-safe warp transfer below
        }

        // 4. Fallback for SVE/custom maps where native schedule graph cannot route across maps
        if (isHeadingToFarm)
        {
            GameLocation? farmLoc = Game1.getLocationFromName("Farm");
            if (farmLoc != null)
            {
                Point yard = LocationAnchorResolver.GetFarmYardSpot();
                Game1.warpCharacter(npc, farmLoc, new Vector2(yard.X, yard.Y));
                npc.Position = new Vector2(yard.X * Game1.tileSize, yard.Y * Game1.tileSize);
                return true;
            }
        }

        Game1.warpCharacter(npc, destLoc, new Vector2(safeDest.X, safeDest.Y));
        npc.Position = new Vector2(safeDest.X * Game1.tileSize, safeDest.Y * Game1.tileSize);
        npc.FacingDirection = facingDirection;
        return true;
    }

    private static void WarpToBusStopFromFarm(NPC npc)
    {
        GameLocation? busStop = Game1.getLocationFromName("BusStop");
        if (busStop == null)
            return;

        Point busEntry = LocationAnchorResolver.GetBusStopFromFarmSpot();
        npc.controller = null;
        npc.Halt();
        OffFarmTravelLockTicks = 180;
        Game1.warpCharacter(npc, busStop, new Vector2(busEntry.X, busEntry.Y));
        npc.Position = new Vector2(busEntry.X * Game1.tileSize, busEntry.Y * Game1.tileSize);
    }

    /// <summary>
    /// Walks toward the farm's east exit only when the path actually gets closer.
    /// A 1-tile porch shuffle (common when cliffs block the real route) returns false.
    /// </summary>
    private static bool TryWalkTowardFarmExit(NPC npc, Farm farm, Point eastExit)
    {
        Point start = npc.TilePoint;
        if (!TryWalkWithWaypoints(npc, farm, eastExit, 1))
            return false;

        if (PathGetsCloser(npc, start, eastExit, minTiles: 4))
            return true;

        npc.controller = null;
        npc.Halt();
        return false;
    }

    private static bool PathGetsCloser(NPC npc, Point start, Point goal, int minTiles)
    {
        int startDist = Math.Abs(start.X - goal.X) + Math.Abs(start.Y - goal.Y);
        if (startDist <= 3)
            return true;

        int best = startDist;
        if (npc.controller is PathFindController ctrl && ctrl.pathToEndPoint != null)
        {
            foreach (Point step in ctrl.pathToEndPoint)
            {
                int dist = Math.Abs(step.X - goal.X) + Math.Abs(step.Y - goal.Y);
                if (dist < best)
                    best = dist;
            }
        }

        return startDist - best >= minTiles;
    }

    private static bool TryWalkWithWaypoints(NPC npc, GameLocation loc, Point targetTile, int facing)
    {
        if (MapTileHelper.TryStartStrictPath(npc, loc, targetTile, facing, allowEdgeWarps: true))
            return true;

        Point safeTarget = MapTileHelper.FindSafeTileNear(loc, targetTile, 4);
        float distTiles = Vector2.Distance(new Vector2(npc.TilePoint.X, npc.TilePoint.Y), new Vector2(safeTarget.X, safeTarget.Y));
        if (distTiles <= 2.5f)
            return MovementHelper.TryStepToward(npc, new Vector2(safeTarget.X * Game1.tileSize, safeTarget.Y * Game1.tileSize), 3f);

        return false;
    }

    private static Point FindWarpExitTile(GameLocation loc, string targetMapName, Point fallback)
    {
        foreach (Warp? w in loc.warps)
        {
            if (w != null && string.Equals(w.TargetName, targetMapName, StringComparison.OrdinalIgnoreCase))
            {
                int x = Math.Clamp(w.X - 1, 0, Math.Max(0, (loc.Map?.Layers[0].LayerWidth ?? 40) - 1));
                int y = Math.Clamp(w.Y, 0, Math.Max(0, (loc.Map?.Layers[0].LayerHeight ?? 30) - 1));
                return MapTileHelper.FindSafeTileNear(loc, new Point(x, y), 4);
            }
        }
        return MapTileHelper.FindSafeTileNear(loc, fallback, 4);
    }

    public static bool TravelToPierre(NPC npc)
        => TravelTo(npc, "SeedShop", LocationAnchorResolver.GetPierreCounterSpot(), 0);

    public static bool TravelToClint(NPC npc)
        => TravelTo(npc, "Blacksmith", LocationAnchorResolver.GetClintCounterSpot(), 0);

    public static bool TravelToSaloon(NPC npc)
        => TravelTo(npc, "Saloon", LocationAnchorResolver.GetSaloonSpot(), 0);

    public static bool TravelToBeach(NPC npc)
        => TravelTo(npc, "Beach", LocationAnchorResolver.GetBeachPierSpot(), 2);

    public static bool TravelToTown(NPC npc)
        => TravelTo(npc, "Town", LocationAnchorResolver.GetTownCenterSpot(), 2);

    public static bool TravelToForest(NPC npc)
        => TravelTo(npc, "Forest", new Point(68, 16), 2);

    public static bool TravelToMountain(NPC npc)
        => TravelTo(npc, "Mountain", LocationAnchorResolver.GetMountainCenterSpot(), 2);

    public static bool TravelToFarm(NPC npc)
        => TravelTo(npc, "Farm", LocationAnchorResolver.GetFarmYardSpot(), 2);

    public static bool TravelToFarmHouse(NPC npc)
        => TravelTo(npc, "FarmHouse", LocationAnchorResolver.GetFarmHouseInsideEntry(), 2);

    public static bool TravelToMuseum(NPC npc)
    {
        Point museumSpot = new(3, 10);
        GameLocation? museum = Game1.getLocationFromName("ArchaeologyHouse");
        if (museum != null)
        {
            NPC? gunther = museum.getCharacterFromName("Gunther");
            Point anchor = gunther != null ? new Point(gunther.TilePoint.X, gunther.TilePoint.Y + 2) : museumSpot;
            museumSpot = MapTileHelper.FindSafeTileNear(museum, anchor, 4);
        }
        return TravelTo(npc, "ArchaeologyHouse", museumSpot, 0);
    }
}