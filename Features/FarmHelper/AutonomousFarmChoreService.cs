using System;
using System.Collections.Generic;
using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.GuildBag;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Pathfinding;
using StardewValley.TerrainFeatures;

namespace LilyYourFarmmatePlus.Features.FarmHelper;

/// <summary>
/// Autonomous background farmmate helper (active from StoryStage >= 4 when Lily is free):
/// 1) Auto-Harvest ready crops on Farm -> stored in Lily's Guild Bag.
/// 2) Auto-Plant seasonal seeds (disabled by default so Lily only plants in areas chosen by Master).
/// 3) Auto-Forage spawned wild items on Farm, Forest, Mountain, BusStop, or Town -> stored in Lily's Guild Bag.
/// </summary>
public sealed class AutonomousFarmChoreService
{
    private enum AutoTaskType
    {
        None,
        Harvest,
        Plant,
        Forage,
        ShipToBin
    }

    // Nonaktifkan tanam otomatis latar belakang agar tidak menanam asal di petak kosong acak
    private const bool EnableAutonomousPlanting = false;

    private readonly Random _rng = new();
    private readonly List<Item> _pendingToShip = new();
    private readonly HashSet<Vector2> _unreachableTiles = new();
    private AutoTaskType _taskType = AutoTaskType.None;
    private Vector2? _targetTile;
    private int _scanCooldownTicks = 60;
    private int _actionCooldownTicks;
    private int _stuckTicks;
    private Vector2 _lastPos;
    private int _sessionHarvested;
    private int _sessionPlanted;
    private int _sessionForaged;

    public bool IsBusy => _taskType != AutoTaskType.None && _targetTile.HasValue;

    public string CurrentStatusLabel => _taskType switch
    {
        AutoTaskType.Harvest => ModText.Pick("Auto-Harvesting", "Panen Otomatis"),
        AutoTaskType.Plant => ModText.Pick("Auto-Planting", "Menanam Otomatis"),
        AutoTaskType.Forage => ModText.Pick("Foraging", "Mencari Hasil Alam"),
        AutoTaskType.ShipToBin => ModText.Pick("Shipping to Bin", "Menjual ke Bin"),
        _ => ""
    };

    public void Reset()
    {
        _taskType = AutoTaskType.None;
        _targetTile = null;
        _scanCooldownTicks = 60;
        _actionCooldownTicks = 0;
        _stuckTicks = 0;
        _lastPos = Vector2.Zero;
        _pendingToShip.Clear();
        _unreachableTiles.Clear();
        _sessionHarvested = 0;
        _sessionPlanted = 0;
        _sessionForaged = 0;
    }

    public void Update(NPC? lily, RomanceSaveData saveData, bool isBusyWithOtherTask)
    {
        if (!Context.IsWorldReady || lily?.currentLocation == null || Game1.player == null || saveData.StoryStage < 4)
        {
            ClearCurrentTarget();
            return;
        }

        lily.willDestroyObjectsUnderfoot = false;

        if (isBusyWithOtherTask || Game1.timeOfDay >= 2200 || CompanionVitalsService.CurrentStamina <= CompanionVitalsService.MaxStamina * 0.25f)
        {
            ClearCurrentTarget();
            return;
        }

        if (_actionCooldownTicks > 0)
        {
            _actionCooldownTicks--;
            return;
        }

        GameLocation loc = lily.currentLocation;

        if (loc is StardewValley.Locations.FarmHouse && Game1.timeOfDay < 2000)
        {
            Farm? homeFarm = Game1.getFarm();
            if (homeFarm != null && (FarmTileScanner.FindNearestHarvestable(homeFarm, Vector2.Zero).HasValue
                || (GuildBagService.HasSeedForSeason(Game1.season) && FarmTileScanner.FindNearestEmptyHoedDirt(homeFarm, Vector2.Zero).HasValue)))
            {
                if (lily.controller == null)
                    LilyYourFarmmatePlus.Features.Schedule.NpcTravelApi.TravelToFarm(lily);
                return;
            }
        }

        if (!_targetTile.HasValue)
        {
            if (_scanCooldownTicks > 0)
            {
                _scanCooldownTicks--;
                return;
            }

            _scanCooldownTicks = 45;
            if (!TryPickNextTask(loc, lily.Tile))
            {
                FlushSessionReports(lily, AutoTaskType.None);
                return;
            }

            FlushSessionReports(lily, _taskType);

            if (!StartWalkingToTarget(lily, loc, _targetTile!.Value))
            {
                // Tile is blocked by cliffs/fences on custom maps -> skip it instead of clipping through walls
                _unreachableTiles.Add(_targetTile.Value);
                ClearCurrentTarget();
                _scanCooldownTicks = 15;
            }
            return;
        }

        Vector2 targetPixel = _targetTile.Value * Game1.tileSize;
        float dist = Vector2.Distance(lily.Position, targetPixel);

        if (dist <= Game1.tileSize * 1.65f)
        {
            lily.controller = null;
            lily.Halt();
            lily.faceGeneralDirection(targetPixel);
            ExecuteTarget(lily, loc, _targetTile.Value);
            ClearCurrentTarget();
            _actionCooldownTicks = 24;
            _scanCooldownTicks = 15;
            return;
        }

        if (lily.controller == null)
        {
            // Only allow fine step adjustment when already very close; otherwise require PathFindController
            if (dist <= Game1.tileSize * 2.5f)
            {
                Point safeTile = MapTileHelper.FindSafeTileNear(loc, new Point((int)_targetTile.Value.X, (int)_targetTile.Value.Y), 2);
                bool moved = MovementHelper.TryStepToward(lily, new Vector2(safeTile.X * Game1.tileSize, safeTile.Y * Game1.tileSize), 3.0f);
                if (!moved)
                {
                    _unreachableTiles.Add(_targetTile.Value);
                    ClearCurrentTarget();
                    _scanCooldownTicks = 30;
                    return;
                }
            }
            else if (!StartWalkingToTarget(lily, loc, _targetTile.Value))
            {
                _unreachableTiles.Add(_targetTile.Value);
                ClearCurrentTarget();
                _scanCooldownTicks = 30;
                return;
            }
        }

        if (Vector2.Distance(lily.Position, _lastPos) < 0.5f)
        {
            _stuckTicks++;
            if (_stuckTicks > 75)
            {
                lily.controller = null;
                lily.Halt();
                _unreachableTiles.Add(_targetTile.Value);
                ClearCurrentTarget();
                _scanCooldownTicks = 45;
            }
        }
        else
        {
            _stuckTicks = 0;
            _lastPos = lily.Position;
        }
    }

    private void FlushSessionReports(NPC lily, AutoTaskType nextTask)
    {
        if (_sessionHarvested > 0 && nextTask != AutoTaskType.Harvest)
        {
            CompanionHudRenderer.Notify(ModText.Pick(
                $"{lily.displayName} finished harvesting {_sessionHarvested} crop(s) into Lily's Bag!",
                $"{lily.displayName} selesai memanen {_sessionHarvested} hasil kebun ke Tas Lily!"
            ));
            _sessionHarvested = 0;
        }

        if (_sessionPlanted > 0 && nextTask != AutoTaskType.Plant)
        {
            CompanionHudRenderer.Notify(ModText.Pick(
                $"{lily.displayName} finished planting {_sessionPlanted} seed(s)!",
                $"{lily.displayName} selesai menanam {_sessionPlanted} bibit!"
            ));
            _sessionPlanted = 0;
        }

        if (_sessionForaged > 0 && nextTask != AutoTaskType.Forage)
        {
            CompanionHudRenderer.Notify(ModText.Pick(
                $"{lily.displayName} finished foraging {_sessionForaged} item(s) into Lily's Bag!",
                $"{lily.displayName} selesai memungut {_sessionForaged} hasil alam ke Tas Lily!"
            ));
            _sessionForaged = 0;
        }
    }

    private void ClearCurrentTarget()
    {
        _taskType = AutoTaskType.None;
        _targetTile = null;
        _stuckTicks = 0;
    }

    private bool TryPickNextTask(GameLocation loc, Vector2 fromTile)
    {
        if (loc is Farm farm)
        {
            // 1. Auto-Harvest ready crops
            Vector2? harvest = FarmTileScanner.FindNearestHarvestable(farm, fromTile, _unreachableTiles);
            if (harvest.HasValue)
            {
                _taskType = AutoTaskType.Harvest;
                _targetTile = harvest.Value;
                return true;
            }

            // 2. Auto-Plant hanya jika sakelar diaktifkan
            if (EnableAutonomousPlanting && GuildBagService.HasSeedForSeason(Game1.season))
            {
                Vector2? emptyDirt = FarmTileScanner.FindNearestEmptyHoedDirt(farm, fromTile, _unreachableTiles);
                if (emptyDirt.HasValue)
                {
                    _taskType = AutoTaskType.Plant;
                    _targetTile = emptyDirt.Value;
                    return true;
                }
            }
        }

        // 3. Auto-Forage wild items on outdoor maps (Farm, Forest, Mountain, BusStop, Town)
        if (loc.IsOutdoors)
        {
            Vector2? forage = FindNearestForageable(loc, fromTile, maxRadiusTiles: 18f);
            if (forage.HasValue)
            {
                _taskType = AutoTaskType.Forage;
                _targetTile = forage.Value;
                return true;
            }
        }

        if (loc is Farm shipFarm && Game1.timeOfDay >= 1700)
        {
            Vector2 binTile = GetShippingBinTile(shipFarm);
            if (!_unreachableTiles.Contains(binTile))
            {
                if (_pendingToShip.Count == 0)
                    PullSellableItemsFromGuildBag();

                if (_pendingToShip.Count > 0)
                {
                    _taskType = AutoTaskType.ShipToBin;
                    _targetTile = binTile;
                    return true;
                }
            }
        }

        return false;
    }

    private void PullSellableItemsFromGuildBag()
    {
        if (Game1.player == null)
            return;

        for (int page = 1; page <= 3 && _pendingToShip.Count < 6; page++)
        {
            var box = Game1.player.team.GetOrCreateGlobalInventory($"AsrorEllen.GuildBag.Page{page}");
            for (int i = 0; i < box.Count && _pendingToShip.Count < 6; i++)
            {
                if (box[i] is StardewValley.Object obj && obj.Stack > 0 && IsSellableFromGuildBag(obj))
                {
                    _pendingToShip.Add(obj);
                    box[i] = null;
                }
            }
        }
    }

    private static bool IsSellableFromGuildBag(StardewValley.Object obj)
    {
        if (obj.Category is StardewValley.Object.GemCategory
            or StardewValley.Object.mineralsCategory
            or StardewValley.Object.metalResources
            or StardewValley.Object.SeedsCategory
            or StardewValley.Object.buildingResources)
            return false;

        if (obj.Edibility > 0)
            return false;

        if (obj.ItemId is "378" or "380" or "384" or "386" or "909" or "848" or "382" or "390" or "388" or "535" or "536" or "537" or "749")
            return false;

        if (!obj.canBeShipped())
            return false;

        if (obj.Category == StardewValley.Object.monsterLootCategory)
            return true;

        return obj.Quality == 0 && (obj.Category is StardewValley.Object.VegetableCategory
            or StardewValley.Object.FruitsCategory
            or StardewValley.Object.flowersCategory
            or StardewValley.Object.GreensCategory);
    }

    private static Vector2 GetShippingBinTile(Farm farm)
    {
        Vector2 bin = farm.GetStarterShippingBinLocation();
        if (bin == Vector2.Zero)
        {
            Point door = farm.GetMainFarmHouseEntry();
            bin = new Vector2(door.X + 7, door.Y);
        }
        return bin;
    }

    private Vector2? FindNearestForageable(GameLocation loc, Vector2 fromTile, float maxRadiusTiles)
    {
        Vector2? best = null;
        float bestDist = maxRadiusTiles;

        foreach (var pair in loc.Objects.Pairs)
        {
            if (_unreachableTiles.Contains(pair.Key))
                continue;

            StardewValley.Object obj = pair.Value;
            if (obj == null || !obj.IsSpawnedObject || obj.Category == StardewValley.Object.litterCategory)
                continue;

            float d = Vector2.Distance(fromTile, pair.Key);
            if (d < bestDist)
            {
                bestDist = d;
                best = pair.Key;
            }
        }

        return best;
    }

    private static bool StartWalkingToTarget(NPC lily, GameLocation loc, Vector2 targetTile)
    {
        if (Vector2.Distance(lily.Position, targetTile * Game1.tileSize) <= Game1.tileSize * 1.65f)
            return true;

        return MapTileHelper.TryStartStrictPath(lily, loc, new Point((int)targetTile.X, (int)targetTile.Y), 2);
    }

    private void ExecuteTarget(NPC lily, GameLocation loc, Vector2 tile)
    {
        if (_taskType == AutoTaskType.Harvest && loc is Farm harvestFarm)
        {
            if (harvestFarm.terrainFeatures.TryGetValue(tile, out TerrainFeature tf) && tf is HoeDirt dirt && dirt.crop != null && dirt.readyForHarvest())
            {
                string harvestId = dirt.crop.indexOfHarvest.Value;
                if (!string.IsNullOrWhiteSpace(harvestId))
                {
                    int stack = dirt.crop.programColored.Value ? 1 : _rng.Next(1, 3);
                    Item harvested = ItemRegistry.Create($"(O){harvestId}", stack);
                    GuildBagService.AddItemToLilyBox(harvested);
                    _sessionHarvested += stack;
                }

                if (dirt.crop.RegrowsAfterHarvest())
                {
                   int regrowDays = dirt.crop.GetData()?.RegrowDays ?? 4;
                 dirt.crop.fullyGrown.Value = true;
                 dirt.crop.dayOfCurrentPhase.Value = regrowDays;
                 dirt.crop.updateDrawMath(tile);
                }
                else
                {
                    dirt.destroyCrop(showAnimation: true);
                }

                CompanionVitalsService.ConsumeStamina(1f);
                CompanionHeldToolRenderer.ShowTool("(W)47", 24, swing: true);
                if (Game1.currentLocation == loc)
                    Game1.playSound("harvest");
            }
        }
        else if (_taskType == AutoTaskType.Plant && loc is Farm plantFarm)
        {
            if (!FarmTileScanner.IsProtectedTile(plantFarm, tile)
                && plantFarm.terrainFeatures.TryGetValue(tile, out TerrainFeature tf)
                && tf is HoeDirt dirt && dirt.crop == null)
            {
                string? seedId = GuildBagService.TryConsumeSeedForSeason(Game1.season);
                if (!string.IsNullOrWhiteSpace(seedId))
                {
                    dirt.plant(seedId, Game1.player, isFertilizer: false);
                    _sessionPlanted++;
                    CompanionVitalsService.ConsumeStamina(1f);
                    CompanionHeldToolRenderer.ShowTool("(T)Hoe", 22, swing: true);
                    if (Game1.currentLocation == loc)
                        Game1.playSound("dirtyHit");
                }
            }
        }
        else if (_taskType == AutoTaskType.Forage)
        {
            if (loc.Objects.TryGetValue(tile, out StardewValley.Object? obj) && obj != null && obj.IsSpawnedObject)
            {
                Item picked = obj.getOne();
                loc.Objects.Remove(tile);
                GuildBagService.AddItemToLilyBox(picked);
                _sessionForaged++;
                CompanionVitalsService.ConsumeStamina(1f);
                lily.doEmote(Character.happyEmote);
                if (Game1.currentLocation == loc)
                    Game1.playSound("pickUpItem");
            }
        }
        else if (_taskType == AutoTaskType.ShipToBin && loc is Farm shipFarm && _pendingToShip.Count > 0)
        {
            var bin = shipFarm.getShippingBin(Game1.player);
            foreach (Item item in _pendingToShip)
            {
                bin.Add(item);
                if (item is StardewValley.Object shipObj && Game1.currentLocation == shipFarm)
                    shipFarm.showShipment(shipObj, false);
            }

            shipFarm.lastItemShipped = _pendingToShip[^1];
            int shippedCount = _pendingToShip.Count;
            _pendingToShip.Clear();

            if (Game1.currentLocation == shipFarm)
                Game1.playSound("Ship");
            lily.doEmote(Character.happyEmote);
            LilyFinder.ShowBubble(lily, ModText.Pick(
                "Shipped no-star items & mine loot to the Bin~",
                "Barang tanpa bintang & loot tambang sudah kujual ke Bin~"
            ));
            CompanionHudRenderer.Notify(ModText.Pick(
                $"{lily.displayName} sold {shippedCount} item(s) at the Shipping Bin!",
                $"{lily.displayName} selesai menjual {shippedCount} item ke Shipping Bin!"
            ));
        }
    }
}