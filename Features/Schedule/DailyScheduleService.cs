using System;
using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;

namespace LilyYourFarmmatePlus.Features.Schedule;

/// <summary>
/// Manages Lily's daily villager-style schedule across Town, SeedShop, Beach, Saloon,
/// Forest, Mountain, Farm, and FarmHouse using NpcTravelApi + LocationAnchorResolver.
/// </summary>
public sealed class DailyScheduleService
{
    private readonly IMonitor _monitor;
    private readonly Random _rng = new();
    private int _lastDispatchedSlot = -1;
    private string _currentTargetLocation = "";
    private int _checkCooldownTicks;
    private int _outsideWanderCooldownTicks = 120;
    private int _wanderStuckTicks;
    private Vector2 _lastWanderPos;

    public bool IsActiveOutsideFarm { get; private set; }

    /// <summary>
    /// True while today's slot still points at Town / BusStop / shop / etc.
    /// The farm leash must not drag her home just because the active flag blinked.
    /// </summary>
    public bool HasOutsideDestination => IsOutsideLocationName(_currentTargetLocation);

    public DailyScheduleService(IMonitor monitor)
    {
        _monitor = monitor;
    }

    public void Reset()
    {
        _lastDispatchedSlot = -1;
        _currentTargetLocation = "";
        _checkCooldownTicks = 60;
        _outsideWanderCooldownTicks = 120;
        _wanderStuckTicks = 0;
        _lastWanderPos = Vector2.Zero;
        IsActiveOutsideFarm = false;
        NpcTravelApi.ResetTravelLock();
    }

    public void Update(RomanceSaveData saveData, bool isBusyWithPlayerOrWork)
    {
        NpcTravelApi.TickOffFarmTravelLock();
        bool travelLocked = NpcTravelApi.OffFarmTravelLockTicks > 0;

        if (!Context.IsWorldReady || saveData.StoryStage < 3)
        {
            IsActiveOutsideFarm = false;
            return;
        }

        // Jeda dialog/menu/follow tidak boleh mematikan status "sedang keluar kebun"
        // selama tujuan jadwal masih di luar, atau warp BusStop baru saja terjadi.
        // Kalau flag ini berkedip false, wander memilih ubin 1 langkah dan penjaga
        // Farm menarik Lily kembali ke beranda.
        if (Game1.eventUp || Game1.dialogueUp || Game1.activeClickableMenu != null || isBusyWithPlayerOrWork)
        {
            IsActiveOutsideFarm = travelLocked || HasOutsideDestination;
            return;
        }

        NPC? lily = LilyFinder.FindLily();
        if (lily == null || lily.IsInvisible || lily.currentLocation is StardewValley.Locations.MineShaft or StardewValley.Locations.VolcanoDungeon)
        {
            IsActiveOutsideFarm = false;
            return;
        }

        string loc = lily.currentLocation?.Name ?? "";
        bool currentlyOutside = IsOutsideLocationName(loc);
        bool headingOutside = HasOutsideDestination;

        IsActiveOutsideFarm = currentlyOutside || headingOutside || travelLocked;

        if (currentlyOutside && string.Equals(loc, _currentTargetLocation, StringComparison.OrdinalIgnoreCase))
            TickOutsideWander(lily);

        if (_checkCooldownTicks > 0)
        {
            _checkCooldownTicks--;
            return;
        }
        bool arrived = string.IsNullOrEmpty(_currentTargetLocation)
            || string.Equals(loc, _currentTargetLocation, StringComparison.OrdinalIgnoreCase);
        _checkCooldownTicks = arrived ? 60 : 45;

        int time = Game1.timeOfDay;
        int slot = ResolveSlotForTime(time);
        if (slot < 0)
            return;

        if (slot != _lastDispatchedSlot)
        {
            _lastDispatchedSlot = slot;
            DispatchSlot(lily, slot);
            return;
        }

        if (!string.IsNullOrEmpty(_currentTargetLocation)
            && !string.Equals(lily.currentLocation?.Name, _currentTargetLocation, StringComparison.OrdinalIgnoreCase)
            && lily.controller == null)
        {
            DispatchSlot(lily, _lastDispatchedSlot);
        }
    }

    private static bool IsOutsideLocationName(string? locationName)
    {
        return !string.IsNullOrEmpty(locationName)
            && !string.Equals(locationName, "Farm", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(locationName, "FarmHouse", StringComparison.OrdinalIgnoreCase);
    }

    private static int ResolveSlotForTime(int timeOfDay)
    {
        if (timeOfDay >= 2000) return 6; // FarmHouse (night rest)
        if (timeOfDay >= 1800) return 5; // Farm (return home)
        if (timeOfDay >= 1530) return 4; // Saloon / Town evening stroll
        if (timeOfDay >= 1300) return 3; // Beach / Forest / Mountain
        if (timeOfDay >= 1130) return 2; // SeedShop / Blacksmith / Museum
        if (timeOfDay >= 1000) return 1; // 10:00+ Morning/Midday walk to Town / Forest to hang out with villagers
        return -1;
    }

    private void DispatchSlot(NPC lily, int slot)
    {
        bool isRaining = Game1.isRaining;
        int dayMod = Game1.dayOfMonth % 4;

        string targetLabel;
        switch (slot)
        {
            case 1: // 08:00 - Morning walk outside the farm
                if (isRaining)
                {
                    _currentTargetLocation = "SeedShop";
                    NpcTravelApi.TravelToPierre(lily);
                    targetLabel = "SeedShop (hujan pagi)";
                }
                else if (dayMod is 1 or 3)
                {
                    _currentTargetLocation = "Forest";
                    NpcTravelApi.TravelToForest(lily);
                    targetLabel = "Forest (jalan pagi)";
                }
                else
                {
                    _currentTargetLocation = "Town";
                    NpcTravelApi.TravelToTown(lily);
                    targetLabel = "Town (jalan pagi)";
                }
                break;

            case 2: // 10:30 - Visiting shops & Museum (Gunther / Abigail / Clint)
                if (dayMod == 1)
                {
                    _currentTargetLocation = "ArchaeologyHouse";
                    NpcTravelApi.TravelToMuseum(lily);
                    targetLabel = "ArchaeologyHouse (Gunther)";
                }
                else if (dayMod == 2 && !isRaining)
                {
                    _currentTargetLocation = "Blacksmith";
                    NpcTravelApi.TravelToClint(lily);
                    targetLabel = "Blacksmith";
                }
                else
                {
                    _currentTargetLocation = "SeedShop";
                    NpcTravelApi.TravelToPierre(lily);
                    targetLabel = "SeedShop";
                }
                break;

            case 3: // 13:00 - Sightseeing across the valley
                if (isRaining)
                {
                    _currentTargetLocation = "Saloon";
                    NpcTravelApi.TravelToSaloon(lily);
                    targetLabel = "Saloon (berteduh)";
                }
                else if (dayMod == 0)
                {
                    _currentTargetLocation = "Beach";
                    NpcTravelApi.TravelToBeach(lily);
                    targetLabel = "Beach";
                }
                else if (dayMod == 1)
                {
                    _currentTargetLocation = "Mountain";
                    NpcTravelApi.TravelToMountain(lily);
                    targetLabel = "Mountain";
                }
                else
                {
                    _currentTargetLocation = "Town";
                    NpcTravelApi.TravelToTown(lily);
                    targetLabel = "Town";
                }
                break;

            case 4: // 15:30 - Late afternoon hangout
                if (dayMod == 3 && !isRaining)
                {
                    _currentTargetLocation = "Town";
                    NpcTravelApi.TravelToTown(lily);
                    targetLabel = "Town (sore)";
                }
                else
                {
                    _currentTargetLocation = "Saloon";
                    NpcTravelApi.TravelToSaloon(lily);
                    targetLabel = "Saloon";
                }
                break;

            case 5: // 18:00 - Return to Farm yard
                _currentTargetLocation = "Farm";
                NpcTravelApi.TravelToFarm(lily);
                targetLabel = "Farm";
                break;

            default: // 20:00+ - Return inside FarmHouse
                _currentTargetLocation = "FarmHouse";
                NpcTravelApi.TravelToFarmHouse(lily);
                targetLabel = "FarmHouse";
                break;
        }

        _monitor.Log($"[DailySchedule] {Game1.timeOfDay} -> Lily menuju {targetLabel}.", LogLevel.Trace);
    }

    private void TickOutsideWander(NPC lily)
    {
        if (lily.currentLocation == null)
            return;

        if (lily.controller != null)
        {
            if (Vector2.Distance(lily.Position, _lastWanderPos) < 0.5f)
            {
                _wanderStuckTicks++;
                if (_wanderStuckTicks > 120)
                {
                    lily.controller = null;
                    lily.Halt();
                    _wanderStuckTicks = 0;
                    _outsideWanderCooldownTicks = 30;
                }
            }
            else
            {
                _wanderStuckTicks = 0;
                _lastWanderPos = lily.Position;
            }
            return;
        }

        if (_outsideWanderCooldownTicks > 0)
        {
            _outsideWanderCooldownTicks--;
            return;
        }

        _outsideWanderCooldownTicks = _rng.Next(150, 300);

        GameLocation loc = lily.currentLocation;
        Point origin = lily.TilePoint;
        Point preferred = new(origin.X + _rng.Next(-5, 6), origin.Y + _rng.Next(-5, 6));
        Point safeDest = MapTileHelper.FindSafeTileNear(loc, preferred, 4);

        if (safeDest == origin)
        {
            lily.faceDirection(_rng.Next(0, 4));
            return;
        }

        var ctrl = new StardewValley.Pathfinding.PathFindController(lily, loc, safeDest, _rng.Next(0, 4));
        if (ctrl.pathToEndPoint != null && ctrl.pathToEndPoint.Count > 0)
        {
            lily.farmerPassesThrough = true;
            lily.controller = ctrl;
        }
        else
        {
            lily.faceDirection(_rng.Next(0, 4));
        }
    }
}