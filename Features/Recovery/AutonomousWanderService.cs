using System;
using System.Collections.Generic;
using System.Linq;
using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.GuildBag;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Characters;
using StardewValley.Locations;
using StardewValley.Objects;
using StardewValley.Pathfinding;

namespace LilyYourFarmmatePlus.Features.Recovery;

public sealed class AutonomousWanderService
{
    private enum RoutineStep
    {
        WanderInside,
        GoToBench,
        SittingOnBench,
        GoToTv,
        WatchingTv,
        GoToKitchen,
        CookingAtKitchen,
        GoExitHouse,
        GoToMailbox,
        ReadingMailbox,
        GoToPetBowl,
        WateringPetBowl,
        GoToAnimalHouse,
        TendingAnimals,
        WanderOutside,
        GoEnterHouse
    }

    private readonly IModHelper _helper;
    private readonly IMonitor _monitor;
    private readonly Random _rng = new();

    private RoutineStep _step = RoutineStep.WanderInside;
    private Point? _targetTile;
    private Warp? _pendingDoorWarp;
    private TV? _targetTv;
    private Furniture? _targetBench;
    private PetBowl? _targetPetBowl;
    private Building? _targetAnimalBuilding;

    private LilyTvChannel _activeTvChannel = LilyTvChannel.Weather;
    private string? _pendingRecipeKey;
    private string _pendingRecipeName = "";
    private bool _askedIngredientsForCurrentRecipe;

    private bool _morningRoutineCompletedToday;
    private bool _morningDidAnyChore;
    private bool _checkedMailToday;
    private bool _tendedPetsToday;
    private bool _tendedAnimalsToday;

    private int _idleTicks = 30;
    private int _yieldHoldTicks;
    private int _activityTicks;
    private int _doorCooldownTicks = 600;
    private int _insideStrollCount;
    private int _outsideStrollCount;
    private int _stuckTicks;
    private Vector2 _lastPosition;

    public bool DebugOverlayEnabled { get; set; }
    public string CurrentStatus { get; private set; } = "Init";
    public bool IsWatchingTv => _step == RoutineStep.WatchingTv;

    public bool IsBusyWithCriticalTask =>
        _step is RoutineStep.GoToMailbox
            or RoutineStep.ReadingMailbox
            or RoutineStep.GoToPetBowl
            or RoutineStep.WateringPetBowl
            or RoutineStep.GoToAnimalHouse
            or RoutineStep.TendingAnimals
        || (IsMorningRoutinePending() && _step == RoutineStep.GoExitHouse);

    public AutonomousWanderService(IModHelper helper, IMonitor monitor)
    {
        _helper = helper;
        _monitor = monitor;
    }

    public void ToggleDebugOverlay()
    {
        DebugOverlayEnabled = !DebugOverlayEnabled;
        _monitor.Log($"[LilyDebug] Radar & Sensor Bawaan SDV {(DebugOverlayEnabled ? "AKTIF (F10)" : "NONAKTIF")}.", LogLevel.Info);
    }

    public void InterruptByPlayer()
    {
        // Hanya jeda sebentar saat Master menyapa; jangan batalkan rutinitas harian pagi (surat / pet / ternak)!
        _idleTicks = Math.Max(_idleTicks, 60);
        if (_step == RoutineStep.SittingOnBench)
        {
            NPC? lily = LilyFinder.FindLily();
            if (lily != null)
                ResetSeatedSpriteFrame(lily);
            _targetBench = null;
            _step = RoutineStep.WanderInside;
        }

        if (IsBusyWithCriticalTask)
            return;

        _targetTile = null;
        _pendingDoorWarp = null;
        _stuckTicks = 0;
    }

    public void Reset()
    {
        _step = RoutineStep.WanderInside;
        _targetTile = null;
        _pendingDoorWarp = null;
        _targetTv = null;
        _targetBench = null;
        _targetPetBowl = null;
        _targetAnimalBuilding = null;
        _activeTvChannel = LilyTvChannel.Weather;
        _pendingRecipeKey = null;
        _pendingRecipeName = "";
        _askedIngredientsForCurrentRecipe = false;
        _morningRoutineCompletedToday = false;
        _morningDidAnyChore = false;
        _checkedMailToday = false;
        _tendedPetsToday = false;
        _tendedAnimalsToday = false;
        _idleTicks = 30;
        _yieldHoldTicks = 0;
        _activityTicks = 0;
        _doorCooldownTicks = 0;
        _insideStrollCount = 0;
        _outsideStrollCount = 0;
        _stuckTicks = 0;
        _lastPosition = Vector2.Zero;
        CurrentStatus = "Reset";
    }

    public string BuildWeatherReportDialogue(string companionName)
    {
        return TvBroadcastHelper.GetChannelSummaryDialogue(_activeTvChannel, companionName, _pendingRecipeName);
    }

    private bool IsMorningRoutinePending()
    {
        if (_morningRoutineCompletedToday || Game1.timeOfDay >= 1200)
            return false;

        Farm? farm = Game1.getFarm();
        if (farm == null)
            return false;

        if (!_checkedMailToday && Game1.mailbox.Count > 0)
            return true;

        if (!_tendedPetsToday && HasAnyPetChore(farm))
            return true;

        if (!_tendedAnimalsToday && FindAnimalBuildingNeedingCare(farm) != null)
            return true;

        return false;
    }

    public void Update(bool isBusyWithOtherTask)
    {
        if (!Context.IsWorldReady)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily?.currentLocation == null)
        {
            CurrentStatus = "Lily Not Found";
            return;
        }

        lily.farmerPassesThrough = true;
        lily.willDestroyObjectsUnderfoot = false;

        if (Game1.dialogueUp || Game1.activeClickableMenu != null)
            return;

        if (isBusyWithOtherTask)
        {
            if (_step == RoutineStep.SittingOnBench)
                ResetSeatedSpriteFrame(lily);
            if (_step is RoutineStep.WatchingTv or RoutineStep.GoToTv or RoutineStep.SittingOnBench or RoutineStep.GoToKitchen or RoutineStep.CookingAtKitchen)
                _step = RoutineStep.WanderInside;
            _targetTile = null;
            _pendingDoorWarp = null;
            _targetTv = null;
            _targetBench = null;
            _targetPetBowl = null;
            _targetAnimalBuilding = null;
            _idleTicks = Math.Max(_idleTicks, 45);
            // Tahan pemilihan ubin acak setelah jadwal melepas Lily.
            // Tanpa ini, IsActiveOutsideFarm yang berkedip satu tick membuat
            // Lily memilih ubin 1 langkah di beranda lalu target-nya dihapus lagi.
            _yieldHoldTicks = 45;
            CurrentStatus = "Busy (Follow / Farm / Seek Master)";
            return;
        }

        if (_doorCooldownTicks > 0)
            _doorCooldownTicks--;

        GameLocation loc = lily.currentLocation;

        // Bedtime at 10:00 PM (2200+): DailyRoutineGreetingService handles bedtime prompt & sleeping in bed
        if (Game1.timeOfDay >= 2200)
        {
            if (_step == RoutineStep.SittingOnBench)
            {
                ResetSeatedSpriteFrame(lily);
                _targetBench = null;
                _step = RoutineStep.WanderInside;
            }
            if (loc is FarmHouse)
            {
                lily.controller = null;
                lily.Halt();
                lily.farmerPassesThrough = true;
                CurrentStatus = "Sleeping (Bed)";
            }
            else
            {
                CurrentStatus = "Going Home to Sleep";
                if (lily.controller == null)
                    LilyYourFarmmatePlus.Features.Schedule.NpcTravelApi.TravelToFarmHouse(lily);
            }
            return;
        }

        // JADWAL RUTINITAS HARIAN PAGI (06:00 - 12:00):
        // Begitu bangun pagi & menyapa Master, Lily langsung keluar rumah secara berurutan:
        // 1. Cek & bacakan surat di kotak surat -> 2. Isi mangkuk air & elus pet -> 3. Isi jerami, elus ternak & ambil telur/susu
        if (!_morningRoutineCompletedToday && Game1.timeOfDay < 1200)
        {
            Farm? homeFarm = Game1.getFarm();
            if (homeFarm != null)
            {
                bool needMail = !_checkedMailToday && Game1.mailbox.Count > 0;
                bool needPets = !_tendedPetsToday && HasAnyPetChore(homeFarm);
                if (!_tendedPetsToday && !needPets)
                    _tendedPetsToday = true;

                bool needAnimals = !_tendedAnimalsToday && FindAnimalBuildingNeedingCare(homeFarm) != null;
                if (!_tendedAnimalsToday && !needAnimals)
                    _tendedAnimalsToday = true;

                if (needMail || needPets || needAnimals)
                {
                    if (loc is FarmHouse && _step != RoutineStep.GoExitHouse)
                    {
                        _targetTile = null;
                        _pendingDoorWarp = null;
                        _targetBench = null;
                        _targetTv = null;
                        _idleTicks = 0;
                        _doorCooldownTicks = 0;
                        _step = RoutineStep.GoExitHouse;
                        _monitor.Log("[LilyDebug] Jadwal pagi dimulai: Lily langsung keluar rumah untuk rutinitas harian.", LogLevel.Info);
                    }
                    else if (loc is Farm && _step is RoutineStep.WanderOutside or RoutineStep.GoEnterHouse or RoutineStep.WanderInside)
                    {
                        _targetTile = null;
                        _pendingDoorWarp = null;
                        _idleTicks = 0;
                        _step = DetermineNextFarmStep(homeFarm);
                    }
                }
                else
                {
                    _morningRoutineCompletedToday = true;
                    if (_morningDidAnyChore)
                    {
                        CompanionHudRenderer.Notify(ModText.Pick(
                            $"{lily.displayName} finished her morning routine (mail, pets & barn chores)!",
                            $"{lily.displayName} selesai menjalankan rutinitas pagi (surat, hewan peliharaan & ternak)!"
                        ));
                    }
                }
            }
        }

        // Deteksi instan surat baru di kotak surat di luar jam pagi (siang/sore)
        if (Game1.mailbox.Count > 0 && !_checkedMailToday
            && _step is not (RoutineStep.GoToMailbox or RoutineStep.ReadingMailbox or RoutineStep.GoExitHouse))
        {
            _targetTile = null;
            _pendingDoorWarp = null;
            _targetBench = null;
            _targetTv = null;
            _targetPetBowl = null;
            _targetAnimalBuilding = null;
            _idleTicks = 0;

            if (loc is FarmHouse)
            {
                _doorCooldownTicks = 0;
                _step = RoutineStep.GoExitHouse;
            }
            else if (loc is Farm)
            {
                _step = RoutineStep.GoToMailbox;
            }
        }

        if (loc is Farm farmLoc && _step is RoutineStep.WanderInside or RoutineStep.GoToBench or RoutineStep.SittingOnBench or RoutineStep.GoToTv or RoutineStep.WatchingTv or RoutineStep.GoToKitchen or RoutineStep.CookingAtKitchen or RoutineStep.GoExitHouse)
        {
            _targetTile = null;
            _outsideStrollCount = 0;
            _step = DetermineNextFarmStep(farmLoc);
        }
        else if (loc is FarmHouse && _step is RoutineStep.GoToMailbox or RoutineStep.ReadingMailbox or RoutineStep.GoToPetBowl or RoutineStep.WateringPetBowl or RoutineStep.GoToAnimalHouse or RoutineStep.TendingAnimals or RoutineStep.WanderOutside or RoutineStep.GoEnterHouse)
        {
            _step = RoutineStep.WanderInside;
            _targetTile = null;
            _targetPetBowl = null;
            _targetAnimalBuilding = null;
            _insideStrollCount = 0;
        }

        // Jika ada resep tertunda dan Master sudah menaruh bahannya di kulkas:
        if (!string.IsNullOrWhiteSpace(_pendingRecipeKey)
            && _askedIngredientsForCurrentRecipe
            && Game1.getLocationFromName("FarmHouse") is FarmHouse kitchenHouse
            && kitchenHouse.upgradeLevel >= 1
            && TvBroadcastHelper.HasAllIngredientsInFridge(kitchenHouse, _pendingRecipeKey))
        {
            if (loc is FarmHouse && _step == RoutineStep.WanderInside)
            {
                _targetTile = null;
                _idleTicks = 0;
                _step = RoutineStep.GoToKitchen;
            }
            else if (loc is Farm && _step == RoutineStep.WanderOutside && !IsMorningRoutinePending())
            {
                _targetTile = null;
                _doorCooldownTicks = 0;
                _idleTicks = 0;
                _step = RoutineStep.GoEnterHouse;
            }
        }

        if (_step is RoutineStep.SittingOnBench or RoutineStep.WatchingTv or RoutineStep.CookingAtKitchen or RoutineStep.ReadingMailbox or RoutineStep.WateringPetBowl or RoutineStep.TendingAnimals)
        {
            lily.controller = null;
            lily.Halt();

            if (_step == RoutineStep.WatchingTv)
            {
                lily.faceDirection(0);
                CurrentStatus = $"Watching TV ({_activeTvChannel} {_activityTicks / 60f:0.0}s)";
            }
            else if (_step == RoutineStep.CookingAtKitchen)
            {
                lily.faceDirection(0);
                CurrentStatus = $"Cooking {_pendingRecipeName} ({_activityTicks / 60f:0.0}s)";
            }
            else if (_step == RoutineStep.ReadingMailbox)
            {
                Point mb = Game1.player.getMailboxPosition();
                lily.faceGeneralDirection(new Vector2((mb.X + 0.5f) * Game1.tileSize, (mb.Y + 0.5f) * Game1.tileSize));
                CurrentStatus = $"Reading Mailbox ({_activityTicks / 60f:0.0}s)";
            }
            else if (_step == RoutineStep.WateringPetBowl)
            {
                if (_targetPetBowl != null)
                {
                    Vector2 bowlWorldPos = new(
                        (_targetPetBowl.tileX.Value + 0.5f) * Game1.tileSize,
                        (_targetPetBowl.tileY.Value + 0.5f) * Game1.tileSize
                    );
                    lily.faceGeneralDirection(bowlWorldPos);
                }
                CurrentStatus = $"Watering Pet Bowl ({_activityTicks / 60f:0.0}s)";
            }
            else if (_step == RoutineStep.TendingAnimals)
            {
                lily.faceDirection(0);
                CurrentStatus = $"Tending Coop/Barn ({_activityTicks / 60f:0.0}s)";
            }
            else
            {
                ApplySeatedSpriteFrame(lily);
                CurrentStatus = $"Sitting on Bench ({_activityTicks / 60f:0.0}s)";
            }

            if (_activityTicks > 0)
            {
                _activityTicks--;
                return;
            }

            if (_step == RoutineStep.SittingOnBench)
            {
                ResetSeatedSpriteFrame(lily);
                _targetBench = null;
                _step = RoutineStep.GoToTv;
                _idleTicks = 30;
            }
            else if (_step == RoutineStep.WatchingTv)
            {
                _targetTv = null;
                if (!string.IsNullOrWhiteSpace(_pendingRecipeKey) && loc is FarmHouse houseWithKitchen && houseWithKitchen.upgradeLevel >= 1)
                {
                    _step = RoutineStep.GoToKitchen;
                    _idleTicks = 25;
                }
                else
                {
                    _step = RoutineStep.GoExitHouse;
                    _idleTicks = 45;
                }
            }
            else if (_step == RoutineStep.CookingAtKitchen)
            {
                CompleteKitchenCooking(lily, loc);
                _step = RoutineStep.GoExitHouse;
                _idleTicks = 45;
            }
            else if (_step == RoutineStep.ReadingMailbox)
            {
                _morningDidAnyChore = true;
                DeliverMailboxLetterToMaster(lily);
                _step = loc is Farm f ? DetermineNextFarmStep(f) : RoutineStep.WanderOutside;
                _idleTicks = 30;
            }
            else if (_step == RoutineStep.WateringPetBowl)
            {
                CompleteWateringPetBowl(lily, loc);
                _tendedPetsToday = true;
                _targetPetBowl = null;
                _step = loc is Farm f ? DetermineNextFarmStep(f) : RoutineStep.WanderOutside;
                _idleTicks = 30;
            }
            else if (_step == RoutineStep.TendingAnimals)
            {
                CompleteTendingAnimals(lily, loc);
                _tendedAnimalsToday = true;
                _targetAnimalBuilding = null;
                _step = loc is Farm f ? DetermineNextFarmStep(f) : RoutineStep.WanderOutside;
                _idleTicks = 30;
            }
            return;
        }

        if (_targetTile == null)
        {
            if (_yieldHoldTicks > 0)
            {
                _yieldHoldTicks--;
                CurrentStatus = "Busy (Follow / Farm / Seek Master)";
                return;
            }

            if (_idleTicks > 0)
            {
                _idleTicks--;
                CurrentStatus = $"{_step} (Wait {_idleTicks / 60f:0.0}s)";
                return;
            }

            PickNextStepDestination(lily, loc);
            return;
        }

        Point currentTile = lily.TilePoint;
        Point goal = _targetTile.Value;
        float dist = Vector2.Distance(new Vector2(currentTile.X, currentTile.Y), new Vector2(goal.X, goal.Y));
        float arrivalRadius = _pendingDoorWarp != null ? 1.8f : 1.0f;

        if (dist <= arrivalRadius)
        {
            lily.controller = null;
            lily.Halt();
            OnArrivedAtGoal(lily, loc);
            return;
        }

        CurrentStatus = $"{_step} -> {goal.X},{goal.Y}";

        if (lily.controller == null)
        {
            if (_pendingDoorWarp != null && dist <= 2.5f)
            {
                ExecuteDoorTransition(lily, _pendingDoorWarp);
                return;
            }

            if (_step is RoutineStep.GoToBench or RoutineStep.GoToTv or RoutineStep.GoToKitchen or RoutineStep.GoToMailbox or RoutineStep.GoToPetBowl or RoutineStep.GoToAnimalHouse && dist <= 1.8f)
            {
                OnArrivedAtGoal(lily, loc);
                return;
            }

            _targetTile = null;
            _pendingDoorWarp = null;
            _idleTicks = 20;
            return;
        }

        if (Vector2.Distance(lily.Position, _lastPosition) < 0.5f)
        {
            _stuckTicks++;
            if (_stuckTicks > 150)
            {
                if (_pendingDoorWarp != null)
                {
                    // Coba melangkah pelan ke arah pintu dulu sebelum benar-benar bertransisi melewati pintu
                    Point doorGoal = _targetTile ?? new Point(_pendingDoorWarp.X, _pendingDoorWarp.Y);
                    Vector2 doorPx = new(doorGoal.X * Game1.tileSize, doorGoal.Y * Game1.tileSize);
                    if (Vector2.Distance(lily.Position, doorPx) <= Game1.tileSize * 2.5f)
                    {
                        ExecuteDoorTransition(lily, _pendingDoorWarp);
                        return;
                    }

                    if (MovementHelper.TryStepToward(lily, doorPx, 3.0f))
                    {
                        _stuckTicks = 90;
                        return;
                    }

                    ExecuteDoorTransition(lily, _pendingDoorWarp);
                    return;
                }

                _monitor.Log($"[LilyDebug] Sensor rintangan di {loc.Name} ({currentTile.X},{currentTile.Y}) -> Cari rute baru.", LogLevel.Trace);
                lily.controller = null;
                lily.Halt();
                if (!IsTileClearNative(loc, lily, lily.TilePoint))
                {
                    Point unstuckTile = FindNearestClearTile(loc, lily, lily.TilePoint, 4);
                    if (unstuckTile != lily.TilePoint)
                        lily.Position = new Vector2(unstuckTile.X * Game1.tileSize, unstuckTile.Y * Game1.tileSize);
                }
                _targetTile = null;
                _pendingDoorWarp = null;
                _idleTicks = 90;
                _stuckTicks = 0;
                lily.doEmote(8);

                if (_step == RoutineStep.GoToBench)
                    _step = RoutineStep.GoToTv;
                else if (_step == RoutineStep.GoToTv)
                    _step = RoutineStep.GoExitHouse;
                else if (_step == RoutineStep.GoToKitchen)
                    _step = RoutineStep.GoExitHouse;
                else if (_step == RoutineStep.GoToMailbox)
                {
                    if (dist <= 2.5f)
                        DeliverMailboxLetterToMaster(lily);
                    _checkedMailToday = true;
                    _step = loc is Farm f ? DetermineNextFarmStep(f) : RoutineStep.WanderOutside;
                }
                else if (_step == RoutineStep.GoToPetBowl)
                {
                    if (dist <= 2.5f)
                        CompleteWateringPetBowl(lily, loc);
                    _tendedPetsToday = true;
                    _targetPetBowl = null;
                    _step = loc is Farm f ? DetermineNextFarmStep(f) : RoutineStep.WanderOutside;
                }
                else if (_step == RoutineStep.GoToAnimalHouse)
                {
                    _tendedAnimalsToday = true;
                    _targetAnimalBuilding = null;
                    _step = RoutineStep.WanderOutside;
                }
            }
        }
        else
        {
            _stuckTicks = 0;
            _lastPosition = lily.Position;
        }
    }

    private RoutineStep DetermineNextFarmStep(Farm farm)
    {
        if (!_checkedMailToday && Game1.mailbox.Count > 0)
            return RoutineStep.GoToMailbox;

        if (!_tendedPetsToday && HasAnyPetChore(farm))
            return RoutineStep.GoToPetBowl;

        if (!_tendedAnimalsToday && FindAnimalBuildingNeedingCare(farm) != null)
            return RoutineStep.GoToAnimalHouse;

        return RoutineStep.WanderOutside;
    }

    private static bool IsOccupiedByOtherNpc(GameLocation loc, NPC self, Point tile)
    {
        foreach (NPC other in loc.characters)
        {
            if (other != self && other.TilePoint == tile)
                return true;
        }

        return false;
    }

    private static bool IsTileClearNative(GameLocation loc, NPC self, Point tile)
    {
        int minY = loc is FarmHouse ? 3 : 1;
        if (loc.Map == null || tile.X < 1 || tile.Y < minY)
            return false;

        int w = loc.Map.Layers[0].LayerWidth;
        int h = loc.Map.Layers[0].LayerHeight;
        if (tile.X >= w - 1 || tile.Y >= h - 1)
            return false;

        if (loc.isWaterTile(tile.X, tile.Y))
            return false;

        if (IsOccupiedByOtherNpc(loc, self, tile))
            return false;

        Vector2 vec = new(tile.X, tile.Y);

        if (!loc.isTilePassable(new xTile.Dimensions.Location(tile.X, tile.Y), Game1.viewport))
            return false;

        Furniture? furnAtTile = loc.GetFurnitureAt(vec);
        if (furnAtTile != null && furnAtTile.furniture_type.Value != 12)
            return false;

        if (furnAtTile == null && !loc.isTilePlaceable(vec, itemIsPassable: false))
            return false;

        Rectangle npcBox = new(tile.X * Game1.tileSize + 16, tile.Y * Game1.tileSize + 32, 32, 24);
        if (loc.isCollidingPosition(npcBox, Game1.viewport, isFarmer: false, damagesFarmer: 0, glider: false, self))
            return false;

        return true;
    }

    private static Point FindNearestClearTile(GameLocation loc, NPC self, Point preferred, int maxRadius = 4)
    {
        if (IsTileClearNative(loc, self, preferred))
            return preferred;

        for (int r = 1; r <= maxRadius; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    if (Math.Abs(dx) != r && Math.Abs(dy) != r)
                        continue;

                    Point candidate = new(preferred.X + dx, preferred.Y + dy);
                    if (IsTileClearNative(loc, self, candidate))
                        return candidate;
                }
            }
        }

        return preferred;
    }

    private void OnArrivedAtGoal(NPC lily, GameLocation loc)
    {
        _targetTile = null;

        if (_pendingDoorWarp != null)
        {
            ExecuteDoorTransition(lily, _pendingDoorWarp);
            return;
        }

        if (_step == RoutineStep.WanderInside)
        {
            _insideStrollCount++;
            _idleTicks = _rng.Next(60, 120);

            if (_insideStrollCount >= _rng.Next(2, 4))
            {
                _step = FindAvailableBench(loc) != null ? RoutineStep.GoToBench : RoutineStep.GoToTv;
            }
        }
        else if (_step == RoutineStep.GoToBench)
        {
            if (_targetBench != null)
            {
                lily.Position = new Vector2(_targetBench.TileLocation.X * Game1.tileSize, _targetBench.TileLocation.Y * Game1.tileSize);
                int benchFacing = _targetBench.currentRotation.Value switch
                {
                    1 => 1,
                    2 => 0,
                    3 => 3,
                    _ => 2
                };
                lily.faceDirection(benchFacing);
            }
            ApplySeatedSpriteFrame(lily);
            _step = RoutineStep.SittingOnBench;
            _activityTicks = _rng.Next(180, 300);
            _monitor.Log("[LilyDebug] Lily duduk santai di bangku.", LogLevel.Info);
        }
        else if (_step == RoutineStep.GoToTv)
        {
            TurnOnNearestTv(lily, loc);
            lily.faceDirection(0);
            _step = RoutineStep.WatchingTv;
            _activityTicks = _rng.Next(360, 540);
            _monitor.Log($"[LilyDebug] Lily menyalakan TV ({_activeTvChannel}).", LogLevel.Info);
        }
        else if (_step == RoutineStep.GoToKitchen)
        {
            lily.faceDirection(0);
            _step = RoutineStep.CookingAtKitchen;
            _activityTicks = _rng.Next(180, 270);
            if (Game1.currentLocation == loc)
            {
                Game1.playSound("furnace");
                LilyFinder.ShowBubble(lily, ModText.Pick(
                    $"Let's try cooking {_pendingRecipeName}~",
                    $"Ayo coba masak {_pendingRecipeName}~"
                ));
            }
            _monitor.Log($"[LilyDebug] Lily mulai memasak resep '{_pendingRecipeName}' di dapur.", LogLevel.Info);
        }
        else if (_step == RoutineStep.GoToMailbox)
        {
            _checkedMailToday = true;
            Point mb = Game1.player.getMailboxPosition();
            lily.faceGeneralDirection(new Vector2((mb.X + 0.5f) * Game1.tileSize, (mb.Y + 0.5f) * Game1.tileSize));
            if (Game1.currentLocation == loc)
            {
                Game1.playSound("shwip");
                lily.showTextAboveHead("Ada surat untuk Master~");
            }
            _step = RoutineStep.ReadingMailbox;
            _activityTicks = 60;
            _monitor.Log("[LilyDebug] Lily mengambil surat di kotak surat.", LogLevel.Info);
        }
        else if (_step == RoutineStep.GoToPetBowl)
        {
            _step = RoutineStep.WateringPetBowl;
            _activityTicks = 75;
            if (_targetPetBowl != null)
            {
                CompanionMagicAnimator.TriggerMagicCast(
                    _helper,
                    lily,
                    loc,
                    new Vector2(_targetPetBowl.tileX.Value, _targetPetBowl.tileY.Value),
                    durationTicks: 75
                );
            }
            if (Game1.currentLocation == loc)
                lily.showTextAboveHead("Aku isi air & elus pet dulu ya~");
            _monitor.Log("[LilyDebug] Lily merapal sihir air & mengelus hewan peliharaan.", LogLevel.Info);
        }
        else if (_step == RoutineStep.GoToAnimalHouse)
        {
            _step = RoutineStep.TendingAnimals;
            _activityTicks = 90;
            if (_targetAnimalBuilding != null)
            {
                Vector2 doorVec = new(
                    _targetAnimalBuilding.tileX.Value + _targetAnimalBuilding.humanDoor.Value.X,
                    _targetAnimalBuilding.tileY.Value + _targetAnimalBuilding.humanDoor.Value.Y
                );
                CompanionMagicAnimator.TriggerMagicCast(_helper, lily, loc, doorVec, durationTicks: 75);
            }
            if (Game1.currentLocation == loc)
                lily.showTextAboveHead(ModText.Pick("Checking the Coop & Barn~", "Aku cek kandang ternak dulu ya~"));
            _monitor.Log("[LilyDebug] Lily mengurus ternak di Coop/Barn.", LogLevel.Info);
        }
        else if (_step == RoutineStep.WanderOutside)
        {
            if (Game1.mailbox.Count > 0 && !_checkedMailToday)
            {
                _step = RoutineStep.GoToMailbox;
                _idleTicks = 15;
                return;
            }

            _outsideStrollCount++;
            _idleTicks = _rng.Next(90, 180);

            // Randomly tidy up nearby weeds, twigs, and stones while strolling on the Farm
            if (loc is Farm wanderFarm && !CompanionVitalsService.IsHungry && _rng.Next(100) < 40)
                TryTidyNearbyDebris(lily, wanderFarm);

            if (_outsideStrollCount >= _rng.Next(3, 6) && _doorCooldownTicks <= 0)
            {
                _step = RoutineStep.GoEnterHouse;
            }
        }
    }

    private void TryTidyNearbyDebris(NPC lily, Farm farm)
    {
        Vector2 center = lily.Tile;
        int cleared = 0;
        int wood = 0, stone = 0, fiber = 0;

        for (int dy = -2; dy <= 2 && cleared < 3; dy++)
        {
            for (int dx = -2; dx <= 2 && cleared < 3; dx++)
            {
                Vector2 tile = new(center.X + dx, center.Y + dy);
                if (!farm.Objects.TryGetValue(tile, out StardewValley.Object obj))
                    continue;

                if (!Features.FarmHelper.FarmTileScanner.IsSafeClearableDebris(farm, tile, obj))
                    continue;

                if (obj.IsWeeds()) { fiber++; cleared++; farm.Objects.Remove(tile); }
                else if (obj.IsTwig()) { wood++; cleared++; farm.Objects.Remove(tile); }
                else if (obj.IsBreakableStone()) { stone++; cleared++; farm.Objects.Remove(tile); }
            }
        }

        if (cleared <= 0)
            return;

        if (wood > 0) GuildBagService.AddItemToLilyBox(ItemRegistry.Create("(O)388", wood));
        if (stone > 0) GuildBagService.AddItemToLilyBox(ItemRegistry.Create("(O)390", stone));
        if (fiber > 0) GuildBagService.AddItemToLilyBox(ItemRegistry.Create("(O)771", fiber));

        CompanionVitalsService.ConsumeStamina(cleared * 1f);
        if (Game1.currentLocation == farm)
        {
            Game1.playSound("cut");
            LilyFinder.ShowBubble(lily, "Biar kubersihkan sedikit~");
        }
    }

    private void DeliverMailboxLetterToMaster(NPC lily)
    {
        if (Game1.mailbox.Count == 0)
            return;

        var mailData = DataLoader.Mail(Game1.content);
        var sections = new List<string>();
        int totalMails = Game1.mailbox.Count;
        int index = 0;

        var keptMails = new List<string>();
        while (Game1.mailbox.Count > 0)
        {
            index++;
            string mailId = Game1.mailbox[0];
            Game1.mailbox.RemoveAt(0);

            string rawMail = "";
            bool hasVanillaText = mailData.TryGetValue(mailId, out string? text) && !string.IsNullOrWhiteSpace(text);
            if (hasVanillaText)
                rawMail = text!;

            bool hasAttachmentOrCustomModMail = !hasVanillaText
                || rawMail.Contains("%item", StringComparison.OrdinalIgnoreCase);

            if (hasAttachmentOrCustomModMail)
            {
                keptMails.Add(mailId);
                string keptHeader = totalMails > 1 ? $"[Surat {index}/{totalMails}] " : "";
                sections.Add($"{keptHeader}Ada surat spesial/paket ('{mailId}') di kotak surat—buka sendiri di kotak surat ya Master biar hadiahnya masuk ke tas!");
                continue;
            }

            if (!Game1.player.mailReceived.Contains(mailId))
                Game1.player.mailReceived.Add(mailId);

            string cleanText = rawMail.Split(new[] { "[#]" }, StringSplitOptions.None)[0]
                .Replace("^", " ")
                .Replace("@", Game1.player.Name)
                .Trim();

            string header = totalMails > 1 ? $"[Surat {index}/{totalMails}] " : "";
            sections.Add($"{header}{cleanText}");
        }

        foreach (string kept in keptMails)
            Game1.mailbox.Add(kept);

        string intro = totalMails > 1
            ? $"Master, ada {totalMails} surat masuk di kotak surat! Kubacakan semuanya satu per satu ya~$2"
            : "Master, ada surat masuk di kotak surat! Kubacakan isinya sampai selesai ya~$2";
        string outro = totalMails > 1
            ? $"Itu dia semua {totalMails} suratnya! Semuanya sudah kurapikan ke catatan suratmu ya, Master~$1"
            : "Sudah kubacakan semuanya dan kurapikan ke catatan suratmu ya, Master~$1";

        string fullReport = intro + "#$b#" + string.Join("#$b#", sections) + "#$b#" + outro;
        MasterFinderService.SeekMasterAndDeliver(lily, fullReport);
    }

    private void CompleteWateringPetBowl(NPC lily, GameLocation loc)
    {
        int wateredBowls = 0;
        if (loc is Farm farm)
        {
            foreach (Building b in farm.buildings)
            {
                if (b is PetBowl bowl && !bowl.watered.Value)
                {
                    bowl.watered.Value = true;
                    wateredBowls++;
                    if (Game1.currentLocation == loc)
                    {
                        Vector2 splashPos = new(bowl.tileX.Value * Game1.tileSize, bowl.tileY.Value * Game1.tileSize);
                        Game1.Multiplayer.broadcastSprites(loc, new TemporaryAnimatedSprite(
                            13,
                            splashPos,
                            Color.White,
                            10,
                            flipped: false,
                            70f
                        ));
                    }
                }
            }
        }
        else if (_targetPetBowl != null && !_targetPetBowl.watered.Value)
        {
            _targetPetBowl.watered.Value = true;
            wateredBowls = 1;
        }

        int pettedCount = Features.FarmHelper.FarmWorkExecutor.PetAllPetsInLocation(loc);
        GameLocation? farmHouse = Game1.getLocationFromName("FarmHouse");
        if (farmHouse != null && farmHouse != loc)
            pettedCount += Features.FarmHelper.FarmWorkExecutor.PetAllPetsInLocation(farmHouse);

        if (wateredBowls > 0 || pettedCount > 0)
        {
            _morningDidAnyChore = true;
            lily.doEmote(Character.heartEmote);
            if (Game1.currentLocation == loc && wateredBowls > 0)
                Game1.playSound("wateringCan");

            CompanionHudRenderer.Notify(ModText.Pick(
                $"{lily.displayName} filled {wateredBowls} pet bowl(s) & petted {pettedCount} pet(s)!",
                $"{lily.displayName} mengisi {wateredBowls} mangkuk air & mengelus {pettedCount} hewan peliharaan!"
            ));
        }

        _monitor.Log($"[LilyDebug] Semua mangkuk air ({wateredBowls}) diisi dan semua pet ({pettedCount}) dielus!", LogLevel.Info);
    }

    private void CompleteTendingAnimals(NPC lily, GameLocation loc)
    {
        if (loc is not Farm farm)
            return;

        int fedOrPetCount = 0;
        var collectedProduce = new List<Item>();

        foreach (Building b in farm.buildings)
        {
            if (b.GetIndoors() is not AnimalHouse house)
                continue;

            int w = house.map.Layers[0].LayerWidth;
            int h = house.map.Layers[0].LayerHeight;
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    if (house.doesTileHaveProperty(x, y, "Trough", "Back") == null)
                        continue;

                    Vector2 troughTile = new(x, y);
                    if (house.Objects.ContainsKey(troughTile))
                        continue;

                    bool hasHay = false;
                    if (farm.piecesOfHay.Value > 0)
                    {
                        farm.piecesOfHay.Value--;
                        hasHay = true;
                    }
                    else if (GuildBagService.TryConsumeItem("(O)178", 1))
                    {
                        hasHay = true;
                    }

                    if (hasHay)
                    {
                        house.Objects.Add(troughTile, ItemRegistry.Create<StardewValley.Object>("(O)178"));
                        fedOrPetCount++;
                    }
                }
            }

            var floorDrops = new List<Vector2>();
            foreach (var pair in house.Objects.Pairs)
            {
                if (pair.Value != null && pair.Value.IsSpawnedObject)
                    floorDrops.Add(pair.Key);
            }
            foreach (Vector2 dropTile in floorDrops)
            {
                if (house.Objects.TryGetValue(dropTile, out StardewValley.Object? dropObj) && dropObj != null)
                {
                    AddMergedProduce(collectedProduce, dropObj.getOne());
                    house.Objects.Remove(dropTile);
                }
            }

            foreach (FarmAnimal animal in house.animals.Values)
            {
                if (!animal.wasPet.Value)
                {
                    animal.pet(Game1.player);
                    fedOrPetCount++;
                }

                CollectAnimalProduce(animal, collectedProduce);
            }
        }

        foreach (FarmAnimal outdoorAnimal in farm.animals.Values)
        {
            if (!outdoorAnimal.wasPet.Value)
            {
                outdoorAnimal.pet(Game1.player);
                fedOrPetCount++;
            }

            CollectAnimalProduce(outdoorAnimal, collectedProduce);
        }

        var farmTruffles = new List<Vector2>();
        foreach (var pair in farm.Objects.Pairs)
        {
            if (pair.Value != null && pair.Value.IsSpawnedObject && (pair.Value.ItemId == "430" || pair.Value.QualifiedItemId == "(O)430"))
                farmTruffles.Add(pair.Key);
        }
        foreach (Vector2 truffleTile in farmTruffles)
        {
            if (farm.Objects.TryGetValue(truffleTile, out StardewValley.Object? truffleObj) && truffleObj != null)
            {
                AddMergedProduce(collectedProduce, truffleObj.getOne());
                farm.Objects.Remove(truffleTile);
            }
        }

        if (fedOrPetCount > 0 || collectedProduce.Count > 0)
        {
            _morningDidAnyChore = true;
            lily.doEmote(Character.heartEmote);
            if (Game1.currentLocation == loc)
                Game1.playSound("dwop");
        }

        if (collectedProduce.Count > 0)
        {
            string dialogue = ModText.Pick(
                "Master, I finished feeding & petting the animals in the Coop and Barn! Here are the eggs, milk, and produce I collected~$2",
                "Master, aku sudah memberi makan & mengelus ternak di Coop dan Barn! Ini telur, susu, dan hasil ternak yang kukumpulkan~$2"
            );
            string popupTitle = ModText.Pick("Morning Animal Produce", "Hasil Ternak Pagi Ini");
            MasterFinderService.SeekMasterAndDeliver(
                lily,
                dialogue,
                () => GuildBagService.OpenDeliveryApprovalMenuStatic(popupTitle, collectedProduce),
                cancelOnDisturb: true
            );
        }
        else if (fedOrPetCount > 0)
        {
            CompanionHudRenderer.Notify(ModText.Pick(
                $"{lily.displayName} fed & petted {fedOrPetCount} barn/coop animal(s)!",
                $"{lily.displayName} memberi makan & mengelus {fedOrPetCount} ternak di kandang!"
            ));
        }

        _monitor.Log($"[LilyDebug] Rutinitas ternak pagi selesai (fed/pet={fedOrPetCount}, produceStacks={collectedProduce.Count}).", LogLevel.Info);
    }

    private static void CollectAnimalProduce(FarmAnimal animal, List<Item> list)
    {
        string produceId = animal.currentProduce.Value;
        if (string.IsNullOrWhiteSpace(produceId))
            return;

        string qualified = produceId.StartsWith("(", StringComparison.Ordinal) ? produceId : $"(O){produceId}";
        Item produce = ItemRegistry.Create(qualified, 1, animal.produceQuality.Value);
        AddMergedProduce(list, produce);
        animal.currentProduce.Value = null;
        animal.Sprite?.UpdateSourceRect();
    }

    private static void AddMergedProduce(List<Item> list, Item newItem)
    {
        if (newItem == null || newItem.Stack <= 0)
            return;

        foreach (Item existing in list)
        {
            if (existing.canStackWith(newItem))
            {
                int leftover = existing.addToStack(newItem);
                if (leftover <= 0)
                    return;
                newItem.Stack = leftover;
            }
        }

        list.Add(newItem);
    }

    private void PickNextStepDestination(NPC lily, GameLocation loc)
    {
        _pendingDoorWarp = null;

        if (loc is FarmHouse)
        {
            if (!Game1.dialogueUp && !IsTileClearNative(loc, lily, lily.TilePoint))
            {
                Point unstuckTile = FindNearestClearTile(loc, lily, lily.TilePoint, 4);
                if (unstuckTile != lily.TilePoint)
                    lily.Position = new Vector2(unstuckTile.X * Game1.tileSize, unstuckTile.Y * Game1.tileSize);
            }

            if (_step == RoutineStep.GoToBench)
            {
                Furniture? bench = FindAvailableBench(loc);
                if (bench != null)
                {
                    Point benchTile = bench.TileLocation.ToPoint();
                    Point approach = FindNearestClearTile(loc, lily, benchTile, 2);

                    if (TryStartPath(lily, loc, approach))
                    {
                        _targetBench = bench;
                        _targetTile = approach;
                        return;
                    }
                }
                _step = RoutineStep.GoToTv;
            }

            if (_step == RoutineStep.GoToTv)
            {
                TV? tv = FindTvInLocation(loc);
                if (tv != null)
                {
                    Point frontOfTv = FindNearestClearTile(loc, lily, new Point((int)tv.TileLocation.X, (int)tv.TileLocation.Y + 1), 2);
                    if (TryStartPath(lily, loc, frontOfTv))
                    {
                        _targetTv = tv;
                        _targetTile = frontOfTv;
                        return;
                    }
                }
                _step = RoutineStep.GoExitHouse;
            }

            if (_step == RoutineStep.GoToKitchen)
            {
                if (loc is FarmHouse kitchenHouse && kitchenHouse.upgradeLevel >= 1 && !string.IsNullOrWhiteSpace(_pendingRecipeKey))
                {
                    Point kitchenSpot = kitchenHouse.getKitchenStandingSpot();
                    Point standTile = FindNearestClearTile(loc, lily, kitchenSpot, 3);
                    if (TryStartPath(lily, loc, standTile))
                    {
                        _targetTile = standTile;
                        return;
                    }
                }
                _step = RoutineStep.GoExitHouse;
            }

            if (_step == RoutineStep.GoExitHouse)
            {
                if (_doorCooldownTicks > 0 && !IsMorningRoutinePending())
                {
                    _step = RoutineStep.WanderInside;
                }
                else
                {
                    Warp? exitWarp = loc.warps.FirstOrDefault(w => string.Equals(w.TargetName, "Farm", StringComparison.OrdinalIgnoreCase));
                    if (exitWarp != null)
                    {
                        Point doorMat = FindNearestClearTile(loc, lily, new Point(exitWarp.X, exitWarp.Y - 1), 4);
                        if (TryStartPath(lily, loc, doorMat))
                        {
                            _targetTile = doorMat;
                            _pendingDoorWarp = exitWarp;
                            _monitor.Log($"[LilyDebug] Berjalan kaki menuju pintu keluar FarmHouse ({doorMat.X},{doorMat.Y}).", LogLevel.Info);
                            return;
                        }

                        // Jika A* terhalang furnitur di dekat kasur, arahkan jalan kaki bertahap ke keset pintu (tanpa teleport langsung dari kasur)
                        Vector2 doorMatPx = new(doorMat.X * Game1.tileSize, doorMat.Y * Game1.tileSize);
                        if (MovementHelper.TryStepToward(lily, doorMatPx, 3.2f))
                        {
                            _targetTile = doorMat;
                            _pendingDoorWarp = exitWarp;
                            return;
                        }
                    }
                }
            }

            PickRandomClearTile(lily, loc, radius: 5);
            return;
        }

        if (loc is Farm farm)
        {
            if (_step == RoutineStep.GoToMailbox)
            {
                if (Game1.mailbox.Count > 0 && !_checkedMailToday)
                {
                    Point mailboxTile = Game1.player.getMailboxPosition();
                    Point preferredFront = new(mailboxTile.X, mailboxTile.Y + 1);
                    Point standTile = FindNearestClearTile(farm, lily, preferredFront, 4);

                    if (TryStartPath(lily, farm, standTile))
                    {
                        _targetTile = standTile;
                        _monitor.Log($"[LilyDebug] Menuju kotak surat di ({mailboxTile.X},{mailboxTile.Y}) berdiri di ({standTile.X},{standTile.Y}).", LogLevel.Info);
                        return;
                    }

                    Vector2 standPx = new(standTile.X * Game1.tileSize, standTile.Y * Game1.tileSize);
                    if (MovementHelper.TryStepToward(lily, standPx, 3.2f))
                    {
                        _targetTile = standTile;
                        return;
                    }

                    _idleTicks = 30;
                    return;
                }

                _step = DetermineNextFarmStep(farm);
            }

            if (_step == RoutineStep.GoToPetBowl)
            {
                PetBowl? bowl = FindEmptyPetBowl(farm);
                if (bowl != null)
                {
                    Point bowlTile = new(bowl.tileX.Value, bowl.tileY.Value);
                    Point standTile = FindStandTileAroundBowl(farm, lily, bowlTile);
                    if (TryStartPath(lily, farm, standTile))
                    {
                        _targetPetBowl = bowl;
                        _targetTile = standTile;
                        _monitor.Log($"[LilyDebug] Menuju mangkuk air hewan peliharaan di ({bowlTile.X},{bowlTile.Y}) berdiri di ({standTile.X},{standTile.Y}).", LogLevel.Info);
                        return;
                    }
                }
                else if (HasUnpettedPetAnywhere(farm))
                {
                    // Mangkuk sudah terisi, tetapi masih ada kucing/anjing yang belum dielus
                    _targetPetBowl = null;
                    OnArrivedAtGoal(lily, farm);
                    return;
                }

                _tendedPetsToday = true;
                _targetPetBowl = null;
                _step = DetermineNextFarmStep(farm);
            }

            if (_step == RoutineStep.GoToAnimalHouse)
            {
                Building? building = FindAnimalBuildingNeedingCare(farm);
                if (building != null)
                {
                    Point doorFront = new(
                        building.tileX.Value + building.humanDoor.Value.X,
                        building.tileY.Value + building.humanDoor.Value.Y + 1
                    );
                    Point standTile = FindNearestClearTile(farm, lily, doorFront, 4);
                    if (TryStartPath(lily, farm, standTile))
                    {
                        _targetAnimalBuilding = building;
                        _targetTile = standTile;
                        _monitor.Log($"[LilyDebug] Menuju kandang ternak di ({standTile.X},{standTile.Y}).", LogLevel.Info);
                        return;
                    }

                    Vector2 standPx = new(standTile.X * Game1.tileSize, standTile.Y * Game1.tileSize);
                    if (MovementHelper.TryStepToward(lily, standPx, 3.2f))
                    {
                        _targetAnimalBuilding = building;
                        _targetTile = standTile;
                        return;
                    }

                    _idleTicks = 30;
                    return;
                }

                _tendedAnimalsToday = true;
                _targetAnimalBuilding = null;
                _step = RoutineStep.WanderOutside;
            }

            if (_step == RoutineStep.GoEnterHouse && _doorCooldownTicks <= 0)
            {
                Point doorTile = MapTileHelper.GetSafeFarmHouseDoorOutside(farm);
                Point porchFront = new(doorTile.X, doorTile.Y + 1);
                float distToDoor = Vector2.Distance(new Vector2(lily.TilePoint.X, lily.TilePoint.Y), new Vector2(doorTile.X, doorTile.Y));

                // Jika masih jauh dari teras rumah (> 6 tile), arahkan dulu ke titik pertemuan jalur depan rumah
                Point funnel = MapTileHelper.GetFarmHouseFunnelSpot(farm);
                float distToFunnel = Vector2.Distance(new Vector2(lily.TilePoint.X, lily.TilePoint.Y), new Vector2(funnel.X, funnel.Y));
                if (distToDoor > 6.0f && distToFunnel > 2.5f && TryStartPath(lily, loc, funnel))
                {
                    _targetTile = funnel;
                    _monitor.Log($"[LilyDebug] Menuju jalur teras FarmHouse ({funnel.X},{funnel.Y}) sebelum masuk pintu.", LogLevel.Info);
                    return;
                }

                Point outsideDoor = FindNearestClearTile(loc, lily, porchFront, 3);
                if (TryStartPath(lily, loc, outsideDoor))
                {
                    _targetTile = outsideDoor;
                    _pendingDoorWarp = new Warp(doorTile.X, doorTile.Y, "FarmHouse", 3, 11, false);
                    _monitor.Log($"[LilyDebug] Selesai keliling kebun, kembali masuk ke FarmHouse ({outsideDoor.X},{outsideDoor.Y}).", LogLevel.Info);
                    return;
                }
            }

            PickRandomClearTile(lily, farm, radius: 7);
        }
    }

    private static bool HasAnyPetChore(Farm farm)
    {
        return FindEmptyPetBowl(farm) != null || HasUnpettedPetAnywhere(farm);
    }

    private static bool HasUnpettedPetAnywhere(Farm farm)
    {
        if (HasUnpettedPetInLocation(farm))
            return true;

        GameLocation? farmHouse = Game1.getLocationFromName("FarmHouse");
        return farmHouse != null && HasUnpettedPetInLocation(farmHouse);
    }

    private static bool HasUnpettedPetInLocation(GameLocation loc)
    {
        if (loc == null || Game1.player == null)
            return false;

        long playerId = Game1.player.UniqueMultiplayerID;
        int today = Game1.Date.TotalDays;

        foreach (NPC ch in loc.characters)
        {
            if (ch is Pet pet)
            {
                bool alreadyPet = pet.lastPetDay.TryGetValue(playerId, out int lastDay) && lastDay == today;
                if (!alreadyPet)
                    return true;
            }
        }
        return false;
    }

    private static Building? FindAnimalBuildingNeedingCare(Farm farm)
    {
        bool hasHayAvailable = farm.piecesOfHay.Value > 0;

        foreach (Building b in farm.buildings)
        {
            if (b.GetIndoors() is not AnimalHouse house)
                continue;

            foreach (FarmAnimal animal in house.animals.Values)
            {
                if (!animal.wasPet.Value || !string.IsNullOrWhiteSpace(animal.currentProduce.Value))
                    return b;
            }

            foreach (StardewValley.Object obj in house.Objects.Values)
            {
                if (obj != null && obj.IsSpawnedObject)
                    return b;
            }

            if (hasHayAvailable)
            {
                int w = house.map.Layers[0].LayerWidth;
                int h = house.map.Layers[0].LayerHeight;
                for (int x = 0; x < w; x++)
                {
                    for (int y = 0; y < h; y++)
                    {
                        if (house.doesTileHaveProperty(x, y, "Trough", "Back") != null
                            && !house.Objects.ContainsKey(new Vector2(x, y)))
                        {
                            return b;
                        }
                    }
                }
            }
        }

        foreach (FarmAnimal outdoorAnimal in farm.animals.Values)
        {
            if (!outdoorAnimal.wasPet.Value || !string.IsNullOrWhiteSpace(outdoorAnimal.currentProduce.Value))
                return farm.buildings.FirstOrDefault(b => b.GetIndoors() is AnimalHouse);
        }

        return null;
    }

    private static PetBowl? FindEmptyPetBowl(Farm farm)
    {
        foreach (Building building in farm.buildings)
        {
            if (building is PetBowl bowl && !bowl.watered.Value)
                return bowl;
        }
        return null;
    }

    private static Point FindStandTileAroundBowl(Farm farm, NPC lily, Point bowlTile)
    {
        Point[] candidates =
        {
            new(bowlTile.X, bowlTile.Y + 1),
            new(bowlTile.X - 1, bowlTile.Y),
            new(bowlTile.X + 1, bowlTile.Y),
            new(bowlTile.X, bowlTile.Y - 1)
        };

        foreach (Point pt in candidates)
        {
            if (IsTileClearNative(farm, lily, pt))
                return pt;
        }

        return FindNearestClearTile(farm, lily, new Point(bowlTile.X, bowlTile.Y + 1), 3);
    }

    private void PickRandomClearTile(NPC lily, GameLocation loc, int radius)
    {
        var clearTiles = new List<Point>();
        Point origin = lily.TilePoint;

        for (int dx = -radius; dx <= radius; dx++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                Point candidate = new(origin.X + dx, origin.Y + dy);
                if (IsTileClearNative(loc, lily, candidate))
                    clearTiles.Add(candidate);
            }
        }

        while (clearTiles.Count > 0)
        {
            int idx = _rng.Next(clearTiles.Count);
            Point chosen = clearTiles[idx];
            clearTiles.RemoveAt(idx);

            var pathNodes = PathFindController.findPathForNPCSchedules(origin, chosen, loc, 10000, lily);
            if (pathNodes != null && pathNodes.Count > 0 && TryStartPath(lily, loc, chosen))
            {
                _targetTile = chosen;
                return;
            }
        }

        _idleTicks = 45;
        CurrentStatus = $"Idle @ {origin.X},{origin.Y}";
    }

    private static Furniture? FindAvailableBench(GameLocation loc)
    {
        foreach (Furniture furn in loc.furniture)
        {
            int fType = furn.furniture_type.Value;
            if (fType is 0 or 1 or 2)
                return furn;
        }
        return null;
    }

    private static TV? FindTvInLocation(GameLocation loc)
    {
        foreach (Furniture furn in loc.furniture)
        {
            if (furn is TV tv)
                return tv;
        }
        return null;
    }

    private void TurnOnNearestTv(NPC lily, GameLocation loc)
    {
        TV? tv = _targetTv ?? FindTvInLocation(loc);
        if (tv == null)
            return;

        _activeTvChannel = TvBroadcastHelper.PickChannel(_rng);
        Game1.playSound("shwip");
        TvBroadcastHelper.SpawnFittedScreenBroadcast(loc, tv, _activeTvChannel, durationMs: 12000);

        if (_activeTvChannel == LilyTvChannel.QueenOfSauce)
        {
            string? recipeKey = TvBroadcastHelper.PickOrLearnCookingRecipe(_rng, out string displayName, out bool isNew);
            if (!string.IsNullOrWhiteSpace(recipeKey))
            {
                _pendingRecipeKey = recipeKey;
                _pendingRecipeName = displayName;
                _askedIngredientsForCurrentRecipe = false;

                if (isNew)
                {
                    CompanionHudRenderer.Notify(ModText.Pick(
                        $"{lily.displayName} learned a new recipe from TV: {displayName}!",
                        $"{lily.displayName} menemukan resep baru dari TV: {displayName}!"
                    ));
                }

                if (Game1.currentLocation == loc)
                {
                    lily.doEmote(Character.happyEmote);
                    LilyFinder.ShowBubble(lily, ModText.Pick(
                        $"Ooh, a recipe for {displayName}! Let's try cooking it~",
                        $"Wah, resep {displayName}! Nanti aku coba masak ah~"
                    ));
                }
            }
        }
    }

    private void CompleteKitchenCooking(NPC lily, GameLocation loc)
    {
        if (loc is not FarmHouse house || house.upgradeLevel < 1 || string.IsNullOrWhiteSpace(_pendingRecipeKey))
            return;

        string recipeKey = _pendingRecipeKey;
        string recipeName = string.IsNullOrWhiteSpace(_pendingRecipeName) ? recipeKey : _pendingRecipeName;

        if (TvBroadcastHelper.TryCookRecipeFromFridge(house, recipeKey, out Item? cookedDish, out List<string> missing) && cookedDish != null)
        {
            _pendingRecipeKey = null;
            _pendingRecipeName = "";
            _askedIngredientsForCurrentRecipe = false;

            if (Game1.currentLocation == loc)
                Game1.playSound("discoverMineral");

            lily.doEmote(Character.heartEmote);
            string cookDialogue = ModText.Pick(
                $"Master, I just finished cooking {cookedDish.DisplayName} in the kitchen! Would you like to take it or keep it in my bag?$6",
                $"Master, aku baru selesai masak {cookedDish.DisplayName} di dapur! Mau Master terima sekarang atau kusimpan di Tas Lily?$6"
            );
            string popupTitle = ModText.Pick("Lily's Fresh Cooking", "Hasil Masakan Lily");
            var dishList = new List<Item> { cookedDish };
            MasterFinderService.SeekMasterAndDeliver(
                lily,
                cookDialogue,
                () => GuildBagService.OpenDeliveryApprovalMenuStatic(popupTitle, dishList),
                cancelOnDisturb: true
            );
            _monitor.Log($"[LilyDebug] Lily berhasil memasak {cookedDish.DisplayName} dari kulkas.", LogLevel.Info);
            return;
        }

        if (missing.Count > 0 && !_askedIngredientsForCurrentRecipe)
        {
            _askedIngredientsForCurrentRecipe = true;
            string missingText = string.Join(", ", missing);

            CompanionHudRenderer.Notify(ModText.Pick(
                $"{lily.displayName} wants to cook {recipeName}, missing in fridge: {missingText}",
                $"{lily.displayName} ingin masak {recipeName}, kurang bahan di kulkas: {missingText}"
            ));

            string askDialogue = ModText.Pick(
                $"Master, I just got the '{recipeName}' recipe from TV and tried cooking it, but the fridge is missing: {missingText}. Could you put them in the fridge so I can cook it for you?$6",
                $"Master, aku baru dapat resep '{recipeName}' dari TV dan mau coba masak, tapi di kulkas bahannya kurang: {missingText}. Boleh tolong taruh di kulkas ya biar nanti aku masakkan?$6"
            );

            MasterFinderService.SeekMasterAndDeliver(lily, askDialogue, cancelOnDisturb: true);
            _monitor.Log($"[LilyDebug] Bahan kulkas kurang untuk '{recipeName}': {missingText}. Meminta Master.", LogLevel.Info);
        }
    }

    private void ExecuteDoorTransition(NPC lily, Warp doorWarp)
    {
        _targetTile = null;
        _pendingDoorWarp = null;
        _idleTicks = 20;
        _doorCooldownTicks = IsMorningRoutinePending() ? 0 : 2700;
        lily.controller = null;
        lily.Halt();

        if (string.Equals(doorWarp.TargetName, "Farm", StringComparison.OrdinalIgnoreCase) && Game1.getFarm() is Farm farm)
        {
            Point yardSpawn = MapTileHelper.GetSafeFarmHouseDoorOutside(farm);
            Game1.warpCharacter(lily, farm, new Vector2(yardSpawn.X, yardSpawn.Y));
            lily.Position = new Vector2(yardSpawn.X * Game1.tileSize, yardSpawn.Y * Game1.tileSize);
            lily.faceDirection(2);
            _outsideStrollCount = 0;

            _step = DetermineNextFarmStep(farm);

            if (Game1.currentLocation is FarmHouse || Game1.currentLocation is Farm)
                Game1.playSound("doorClose");

            _monitor.Log($"[LilyDebug] Keluar pintu FarmHouse -> Farm ({yardSpawn.X},{yardSpawn.Y}). Next: {_step}.", LogLevel.Info);
        }
        else if (string.Equals(doorWarp.TargetName, "FarmHouse", StringComparison.OrdinalIgnoreCase))
        {
            GameLocation? house = Game1.getLocationFromName("FarmHouse");
            if (house != null)
            {
                Warp? returnWarp = house.warps.FirstOrDefault(w => string.Equals(w.TargetName, "Farm", StringComparison.OrdinalIgnoreCase));
                Point insideAnchor = returnWarp != null
                    ? new Point(returnWarp.X, returnWarp.Y - 3)
                    : Core.LocationAnchorResolver.GetFarmHouseInsideEntry();
                Point safeInside = FindNearestClearTile(house, lily, insideAnchor, 4);

                Game1.warpCharacter(lily, house, new Vector2(safeInside.X, safeInside.Y));
                lily.Position = new Vector2(safeInside.X * Game1.tileSize, safeInside.Y * Game1.tileSize);
                lily.faceDirection(0);
                _step = RoutineStep.WanderInside;
                _insideStrollCount = 0;

                if (Game1.currentLocation is FarmHouse || Game1.currentLocation is Farm)
                    Game1.playSound("doorClose");

                _monitor.Log($"[LilyDebug] Masuk pintu Farm -> FarmHouse ({safeInside.X},{safeInside.Y}).", LogLevel.Info);
            }
        }
    }

    private static void ApplySeatedSpriteFrame(NPC lily)
    {
        if (lily.Sprite == null)
            return;

        bool isRestingSheet = lily.Sprite.textureName.Value?.Contains("lily_resting_overworld", StringComparison.OrdinalIgnoreCase) == true;
        int baseRowOffset = isRestingSheet ? 20 : 16;

        int seatedFrame = lily.FacingDirection switch
        {
            2 => baseRowOffset,
            1 => baseRowOffset + 1,
            0 => baseRowOffset + 2,
            3 => baseRowOffset + 3,
            _ => baseRowOffset
        };
        lily.Sprite.currentFrame = seatedFrame;
        lily.Sprite.UpdateSourceRect();
    }

    private static void ResetSeatedSpriteFrame(NPC lily)
    {
        if (lily.Sprite == null)
            return;

        lily.Sprite.currentFrame = lily.FacingDirection * 4;
        lily.Sprite.UpdateSourceRect();
    }

    private static bool TryStartPath(NPC lily, GameLocation loc, Point destination)
    {
        bool goingToHouseDoor = loc is Farm f && MapTileHelper.IsNearFarmHouseDoor(f, destination, 3);
        return MapTileHelper.TryStartStrictPath(lily, loc, destination, 2, allowEdgeWarps: goingToHouseDoor);
    }

    public void DrawDebugOverlay(SpriteBatch b)
    {
        if (!DebugOverlayEnabled || !Context.IsWorldReady || Game1.currentLocation == null)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null || lily.currentLocation != Game1.currentLocation)
            return;

        Point center = lily.TilePoint;
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                Point scanTile = new(center.X + dx, center.Y + dy);
                if (!IsTileClearNative(Game1.currentLocation, lily, scanTile))
                {
                    Rectangle blockRect = new(
                        scanTile.X * Game1.tileSize - Game1.viewport.X,
                        scanTile.Y * Game1.tileSize - Game1.viewport.Y,
                        Game1.tileSize,
                        Game1.tileSize
                    );
                    b.Draw(Game1.staminaRect, blockRect, Color.Red * 0.22f);
                }
            }
        }

        if (_targetTile.HasValue)
        {
            Point goal = _targetTile.Value;
            Rectangle destRect = new(
                goal.X * Game1.tileSize - Game1.viewport.X,
                goal.Y * Game1.tileSize - Game1.viewport.Y,
                Game1.tileSize,
                Game1.tileSize
            );
            Color tileColor = _pendingDoorWarp != null ? Color.Gold * 0.55f : Color.LimeGreen * 0.55f;
            b.Draw(Game1.staminaRect, destRect, tileColor);
        }

        Vector2 screenPos = Game1.GlobalToLocal(Game1.viewport, lily.Position);
        Rectangle npcRect = new((int)screenPos.X, (int)screenPos.Y, Game1.tileSize, Game1.tileSize);
        b.Draw(Game1.staminaRect, npcRect, Color.Cyan * 0.3f);

        Vector2 textSize = Game1.smallFont.MeasureString(CurrentStatus);
        Vector2 textPos = new(screenPos.X + 32f - textSize.X / 2f, screenPos.Y - 48f);
        b.Draw(Game1.staminaRect, new Rectangle((int)textPos.X - 4, (int)textPos.Y - 2, (int)textSize.X + 8, (int)textSize.Y + 4), Color.Black * 0.8f);
        b.DrawString(Game1.smallFont, CurrentStatus, textPos, Color.Yellow);
    }
}