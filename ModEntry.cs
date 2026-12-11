using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.Appearance;
using LilyYourFarmmatePlus.Features.CasualChat;
using LilyYourFarmmatePlus.Features.Diagnostics;
using LilyYourFarmmatePlus.Features.FarmHelper;
using LilyYourFarmmatePlus.Features.FollowPlayer;
using LilyYourFarmmatePlus.Features.GuildBag;
using LilyYourFarmmatePlus.Features.Recovery;
using LilyYourFarmmatePlus.Features.Story;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData.Characters;
using StardewValley.Locations;

namespace LilyYourFarmmatePlus;

public sealed class ModEntry : Mod
{
    private const string SaveDataKey = "AsrorEllen.LilyYourFarmmatePlus.RomanceData";

    private ModConfig _config = new();
    private RomanceSaveData _saveData = new();
    private CompanionSpawner _spawner = null!;
    private ModularAppearanceService _appearanceService = null!;
    private CasualChatService _chatService = null!;
    private VillagerGreetingService _villagerGreetingService = null!;
    private FollowPlayerService _followService = null!;
    private FarmHelperService _farmHelperService = null!;
    private readonly AutonomousFarmChoreService _autoChoreService = new();
    private GuildBagService _guildBagService = null!;
    private JournalErrandService _journalErrandService = null!;
    private RecoveryRoutineService _recoveryService = null!;
    private DailyRoutineGreetingService _dailyGreetingService = null!;
    private AutonomousWanderService _wanderService = null!;
    private CompanionHungerService _hungerService = null!;
    private Features.MineCompanion.MineCompanionService _mineCompanionService = null!;
    private Features.Schedule.DailyScheduleService _scheduleService = null!;
    private FarmHouseTruthCutscene _truthCutscene = null!;
    private CarryHomeService _carryHomeService = null!;
    private MinesProgressionService _minesService = null!;
    private RiddleNoteService _riddleNoteService = null!;
    private StoryQuestService _storyService = null!;
    private FestivalCompanionService _festivalService = null!;
    private SceneTesterMenu _sceneTester = null!;
    private MapCoordinateHud _mapCoordHud = null!;
    private LilyTestCommand _testCommand = null!;
    private FarmHelperDebugger _farmDebugger = null!;
    private CutsceneTelemetryDebugger _csDebugger = null!;
    private InventoryGuardService _inventoryGuard = null!;

    private bool _frozeControlsForCutscene;
    private string _activeLocationOutfitAsset = "";
    private string _activePortraitAsset = "assets/lily_portrait_10expr.png";
    private int _bedDialogueTurn;
    private string _lastSafeLocName = "";
    private Vector2 _lastSafeWorldPos = Vector2.Zero;

    public override void Entry(IModHelper helper)
    {
        _config = helper.ReadConfig<ModConfig>();
        CompanionHudRenderer.Initialize(helper.Translation);
        MapTileHelper.OnPathDebugLog = msg => Monitor.Log(msg, LogLevel.Debug);

        _spawner = new CompanionSpawner(helper);
        _appearanceService = new ModularAppearanceService();
        _chatService = new CasualChatService(helper.Translation, _config);
        _villagerGreetingService = new VillagerGreetingService();
        _followService = new FollowPlayerService(helper.Translation);
        _guildBagService = new GuildBagService();
        _journalErrandService = new JournalErrandService(Monitor, _guildBagService);
        _farmHelperService = new FarmHelperService(helper, Monitor, _config, _followService, _guildBagService);
        _recoveryService = new RecoveryRoutineService(helper.Translation);
        _dailyGreetingService = new DailyRoutineGreetingService();
        _wanderService = new AutonomousWanderService(helper, Monitor);
        _hungerService = new CompanionHungerService();
        _mineCompanionService = new Features.MineCompanion.MineCompanionService(helper);
        _scheduleService = new Features.Schedule.DailyScheduleService(Monitor);
        _truthCutscene = new FarmHouseTruthCutscene(helper.Translation);
        _carryHomeService = new CarryHomeService(helper, _recoveryService, _truthCutscene);
        _minesService = new MinesProgressionService(helper.Translation, _spawner, _recoveryService);
        _riddleNoteService = new RiddleNoteService(helper);
        _storyService = new StoryQuestService(helper, _spawner, _carryHomeService);
        _festivalService = new FestivalCompanionService();
        _sceneTester = new SceneTesterMenu(_spawner, _truthCutscene);
        _mapCoordHud = new MapCoordinateHud();
        _testCommand = new LilyTestCommand(
            Monitor,
            helper.Translation,
            _spawner,
            _appearanceService,
            _followService,
            _minesService,
            _riddleNoteService,
            _storyService,
            () => _saveData,
            SaveRomanceData
        );
        _testCommand.Register(helper.ConsoleCommands);

        _farmDebugger = new FarmHelperDebugger(Monitor, _farmHelperService);
        _farmDebugger.Register(helper.ConsoleCommands);

        _csDebugger = new CutsceneTelemetryDebugger(Monitor);
        _csDebugger.RegisterCommand(helper.ConsoleCommands);

        _inventoryGuard = new InventoryGuardService(helper, Monitor);
        _inventoryGuard.RegisterCommand(helper.ConsoleCommands);

        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.Content.AssetRequested += OnAssetRequested;
        helper.Events.GameLoop.SaveLoaded += OnSaveLoaded;
        helper.Events.GameLoop.DayStarted += OnDayStarted;
        helper.Events.GameLoop.OneSecondUpdateTicked += OnOneSecondUpdateTicked;
        helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
        helper.Events.Player.Warped += OnPlayerWarped;
        helper.Events.Input.ButtonPressed += OnButtonPressed;
        helper.Events.Display.RenderedWorld += OnRenderedWorld;
        helper.Events.Display.RenderedHud += OnRenderedHud;
    }

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        GmcmRegistrar.TryRegister(Helper, this, () => _config, cfg => _config = cfg, ApplyQuestModeLive);
    }

    private void ApplyQuestModeLive()
    {
        if (!Context.IsWorldReady)
            return;

        if (!_config.QuestMode || _saveData.StoryStage >= 2)
        {
            NPC? lily = _spawner.EnsureSpawned(_saveData, forceSpawn: true);
            SyncLocationOutfit(lily);
            ConfigureLilyHitbox();
            CompanionHudRenderer.Notify(Helper.Translation.Get("hud.questmode.off"));
        }
        else
        {
            NPC? stray = LilyFinder.FindLily();
            stray?.currentLocation?.characters.Remove(stray);
            CompanionHudRenderer.Notify(Helper.Translation.Get("hud.questmode.on"));
        }
    }

    private void OnAssetRequested(object? sender, AssetRequestedEventArgs e)
    {
        _minesService.OnAssetRequested(e);
        _riddleNoteService.OnAssetRequested(e);
        if (_festivalService.OnAssetRequested(e, _saveData, _config))
            _activePortraitAsset = "assets/lily_portrait_10expr.png";

        if (e.NameWithoutLocale.IsEquivalentTo("Data/Characters"))
        {
            e.Edit(asset =>
            {
                var dict = asset.AsDictionary<string, CharacterData>().Data;
                if (!dict.ContainsKey(LilyFinder.CompanionNpcId))
                {
                    dict[LilyFinder.CompanionNpcId] = new CharacterData
                    {
                        DisplayName = CompanionSpawner.GetEffectiveDisplayName(_saveData),
                        Gender = Gender.Female,
                        Age = NpcAge.Adult,
                        Manner = NpcManner.Polite,
                        SocialAnxiety = NpcSocialAnxiety.Shy,
                        Optimism = NpcOptimism.Positive,
                        CanBeRomanced = true,
                        CanReceiveGifts = true,
                        SocialTab = SocialTabBehavior.HiddenUntilMet,
                        BirthSeason = Season.Spring,
                        BirthDay = 15,
                        HomeRegion = "Other"
                    };
                }
            });
        }
        else if (e.NameWithoutLocale.IsEquivalentTo($"Characters/{LilyFinder.CompanionNpcId}"))
        {
            e.LoadFromModFile<Texture2D>("assets/lily_maid_overworld.png", AssetLoadPriority.Medium);
        }
        else if (e.NameWithoutLocale.IsEquivalentTo("Data/mail"))
        {
            e.Edit(asset =>
            {
                var mail = asset.AsDictionary<string, string>().Data;
                mail["guildQuest"] = ModText.Pick(
                    "Hey @,^^I noticed you've started heading down into the mines. Be careful of what lies hidden on the deepest floor... If you truly manage to find that treasure and bring it out safely from the bottom of the mines, I will explain the whole truth to you.^^   - Marlon, Adventurer's Guild%item quest 15 %%[#]Letter from Marlon",
                    "Hai @,^^Aku melihatmu mulai turun ke dalam tambang. Hati-hati dengan apa yang tersembunyi di lantai terdalam... Jika kau benar-benar berhasil menemukan dan membawa harta itu keluar dengan selamat dari dasar tambang, aku akan menjelaskan seluruh kebenarannya padamu.^^   - Marlon, Adventurer's Guild%item quest 15 %%[#]Surat dari Marlon"
                );
            });
        }
        else if (e.NameWithoutLocale.IsEquivalentTo($"Portraits/{LilyFinder.CompanionNpcId}"))
        {
            e.LoadFromModFile<Texture2D>(_activePortraitAsset, AssetLoadPriority.Medium);
        }
    }

    private void OnRenderedWorld(object? sender, RenderedWorldEventArgs e)
    {
        CompanionHeldToolRenderer.Draw(e.SpriteBatch);
        _riddleNoteService.OnRenderedWorld(e.SpriteBatch);
        _storyService.OnRenderedWorld(e.SpriteBatch, _saveData);
        _wanderService.DrawDebugOverlay(e.SpriteBatch);
        if (_wanderService.DebugOverlayEnabled)
            _farmHelperService.DrawDebugOverlay(e.SpriteBatch);
    }

    private void OnRenderedHud(object? sender, RenderedHudEventArgs e)
    {
        _mapCoordHud.OnRenderedHud(e.SpriteBatch);

        // Hide companion HUD until Master gives her medicine & names her (or QuestMode is disabled)
        if (_config.QuestMode && string.IsNullOrWhiteSpace(_saveData.CustomName))
            return;

        CompanionHudRenderer.Draw(e.SpriteBatch, _saveData);
    }

    private void SyncLocationOutfit(NPC? lily)
    {
        if (lily?.currentLocation == null)
            return;

        string expectedName = CompanionSpawner.GetEffectiveDisplayName(_saveData);
        if (lily.displayName != expectedName)
            lily.displayName = expectedName;

        bool forceRestingInHouse = _dailyGreetingService?.ShouldWearRestingOutfit(lily) ?? false;
        var (targetSprite, targetPortrait) = _spawner.ResolveOutfitAssets(lily.currentLocation, _saveData, forceRestingInHouse);

        if (_activeLocationOutfitAsset != targetSprite || lily.Sprite == null)
        {
            bool hadPrevious = !string.IsNullOrEmpty(_activeLocationOutfitAsset);
            _activeLocationOutfitAsset = targetSprite;
            string internalName = Helper.ModContent.GetInternalAssetName(targetSprite).Name;
            int prevFacing = lily.FacingDirection;
            int prevFrame = lily.Sprite?.currentFrame ?? 0;
            int maxFrames = (targetSprite.Contains("magician", StringComparison.OrdinalIgnoreCase)
                || targetSprite.Contains("resting", StringComparison.OrdinalIgnoreCase))
                ? 24
                : 20;
            int safeFrame = (_dailyGreetingService?.IsSleepingInBed == true && targetSprite.Contains("resting", StringComparison.OrdinalIgnoreCase))
                ? 16
                : (prevFrame >= 0 && prevFrame < maxFrames) ? prevFrame : prevFacing * 4;

            lily.Sprite = new AnimatedSprite(internalName, safeFrame, 16, 32);
            lily.FacingDirection = prevFacing;

            if (hadPrevious && Context.IsWorldReady && Game1.currentLocation == lily.currentLocation)
            {
                Game1.playSound("dwop");
                Game1.Multiplayer.broadcastSprites(lily.currentLocation, new TemporaryAnimatedSprite(
                    "TileSheets\\animations",
                    new Rectangle(0, 320, 64, 64),
                    50f,
                    8,
                    1,
                    lily.Position,
                    flicker: false,
                    flipped: false
                ));
            }
        }

        if (_activePortraitAsset != targetPortrait || lily.Portrait == null)
        {
            _activePortraitAsset = targetPortrait;
            Helper.GameContent.InvalidateCache($"Portraits/{LilyFinder.CompanionNpcId}");
            lily.Portrait = _spawner.LoadPortraitSafe(targetPortrait);
        }
    }

    private bool IsCutsceneLocked()
    {
        return CutsceneSequencer.IsBusy
            || _carryHomeService.IsCarryingHome
            || _carryHomeService.IsLayingToSleep
            || Game1.eventUp
            || Game1.CurrentEvent != null
            || Game1.dialogueUp
            || Game1.activeClickableMenu != null
            || Game1.fadeToBlack;
    }

    private void ConfigureLilyHitbox()
    {
        NPC? lily = LilyFinder.FindLily();
        if (lily != null)
        {
            lily.forceOneTileWide.Value = true;
            lily.willDestroyObjectsUnderfoot = false;
        }
    }

    private void ApplyProgressiveVitalsBaseline()
    {
        if (_saveData.StoryStage <= 3)
        {
            CompanionVitalsService.CurrentHp = 10f;
            CompanionVitalsService.CurrentStamina = 10f;
        }
        else
        {
            CompanionVitalsService.ResetForNewDay();
        }
    }

    private void OnSaveLoaded(object? sender, SaveLoadedEventArgs e)
    {
        _saveData = Helper.Data.ReadSaveData<RomanceSaveData>(SaveDataKey) ?? new RomanceSaveData();
        StoryQuestService.RepairCompletedProgress(_saveData);
        StoryTimeline.ResetRuntimeLock();
        CutsceneSequencer.Clear();
        CutsceneMovementWatchdog.Clear();
        MasterFinderService.Reset();
        _activeLocationOutfitAsset = "";
        _activePortraitAsset = "assets/lily_portrait_10expr.png";
        _bedDialogueTurn = 0;
        _lastSafeLocName = "";
        _lastSafeWorldPos = Vector2.Zero;

        if (_frozeControlsForCutscene)
        {
            Game1.freezeControls = false;
            _frozeControlsForCutscene = false;
        }
        _chatService.ResetCooldown();
        _villagerGreetingService.Reset();
        _followService.ResetForNewDay();
        _farmHelperService.ResetForNewDay();
        _autoChoreService.Reset();
        _journalErrandService.Reset();
        _journalErrandService.ResetDailyBoardPrompt();
        _recoveryService.Reset();
        _wanderService.Reset();
        _hungerService.Reset();
        _mineCompanionService.Reset();
        _scheduleService.Reset();
        ApplyProgressiveVitalsBaseline();
        CompanionHudRenderer.Clear();
        CompanionEquipmentStats.ClearGlowLight();
        _appearanceService.LoadFromSaveData(_saveData);

        if (!_config.QuestMode || _saveData.StoryStage >= 2)
        {
            NPC? spawned = _spawner.EnsureSpawned(_saveData, forceSpawn: true);
            if (spawned != null && spawned.currentLocation is not FarmHouse && Game1.getLocationFromName("FarmHouse") is FarmHouse home)
            {
                Point morningSpot = LocationAnchorResolver.GetFarmHouseInsideEntry();
                Game1.warpCharacter(spawned, home, new Vector2(morningSpot.X, morningSpot.Y));
                spawned.Position = new Vector2(morningSpot.X * Game1.tileSize, morningSpot.Y * Game1.tileSize);
            }
            _dailyGreetingService.ResetForNewDay(_saveData.StoryStage);
            SyncLocationOutfit(spawned);
            ConfigureLilyHitbox();
        }
        else
        {
            NPC? stray = LilyFinder.FindLily();
            stray?.currentLocation?.characters.Remove(stray);
            _dailyGreetingService.ResetForNewDay(_saveData.StoryStage);
        }
        _inventoryGuard.CaptureSnapshot("SaveLoaded");
        Helper.GameContent.InvalidateCache("Data/Characters");
        Helper.GameContent.InvalidateCache($"Characters/{LilyFinder.CompanionNpcId}");
        Helper.GameContent.InvalidateCache($"Portraits/{LilyFinder.CompanionNpcId}");
        FestivalCompanionService.InvalidateAll(Helper);
    }

    private void OnDayStarted(object? sender, DayStartedEventArgs e)
    {
        StoryTimeline.ResetRuntimeLock();
        CutsceneSequencer.Clear();
        _minesService.OnDayStarted(_saveData, SaveRomanceData);
        CutsceneMovementWatchdog.Clear();
        MasterFinderService.Reset();
        _activeLocationOutfitAsset = "";
        _activePortraitAsset = "assets/lily_portrait_10expr.png";
        _bedDialogueTurn = 0;
        _lastSafeLocName = "";
        _lastSafeWorldPos = Vector2.Zero;

        if (_frozeControlsForCutscene)
        {
            Game1.freezeControls = false;
            _frozeControlsForCutscene = false;
        }
        Features.FarmHelper.ShopRouteResolver.ClearCache();
        _chatService.ResetCooldown();
        _villagerGreetingService.Reset();
        _followService.ResetForNewDay();
        _farmHelperService.ResetForNewDay();
        _autoChoreService.Reset();
        _journalErrandService.Reset();
        _journalErrandService.ResetDailyBoardPrompt();
        _recoveryService.Reset();
        _wanderService.Reset();
        _hungerService.Reset();
        _mineCompanionService.Reset();
        _scheduleService.Reset();
        ApplyProgressiveVitalsBaseline();
        CompanionHudRenderer.Clear();
        CompanionEquipmentStats.ClearGlowLight();
        if (!_config.QuestMode || _saveData.StoryStage >= 2)
        {
            NPC? spawned = _spawner.EnsureSpawned(_saveData, forceSpawn: true);
            if (spawned != null && spawned.currentLocation is not FarmHouse && Game1.getLocationFromName("FarmHouse") is FarmHouse home)
            {
                Point morningSpot = LocationAnchorResolver.GetFarmHouseInsideEntry();
                Game1.warpCharacter(spawned, home, new Vector2(morningSpot.X, morningSpot.Y));
                spawned.Position = new Vector2(morningSpot.X * Game1.tileSize, morningSpot.Y * Game1.tileSize);
            }
            _dailyGreetingService.ResetForNewDay(_saveData.StoryStage);
            SyncLocationOutfit(spawned);
            ConfigureLilyHitbox();
        }
        else
        {
            NPC? stray = LilyFinder.FindLily();
            stray?.currentLocation?.characters.Remove(stray);
            _dailyGreetingService.ResetForNewDay(_saveData.StoryStage);
        }
        _inventoryGuard.CaptureSnapshot("DayStarted");
        FestivalCompanionService.InvalidateAll(Helper);
    }

    private void OnOneSecondUpdateTicked(object? sender, OneSecondUpdateTickedEventArgs e)
    {
        _csDebugger.LogOneSecondSnapshot(_saveData);

        if (Context.IsWorldReady)
            _storyService.OnOneSecondTick(_saveData);

        if (!Context.IsWorldReady || !Context.IsPlayerFree || IsCutsceneLocked())
            return;

        _storyService.UpdateLiveQuestProgress(_saveData);
        _minesService.UpdateLiveSealQuestProgress(_saveData);

        NPC? lily = LilyFinder.FindLily();
        SyncLocationOutfit(lily);
        _hungerService.UpdateOneSecond(lily, _followService.IsFollowing || _farmHelperService.IsWorking || _journalErrandService.IsRunning, _saveData.StoryStage);
        MasterFinderService.TryEmergencyDungeonSummon(_saveData.StoryStage, summoned =>
        {
            if (!_followService.IsFollowing)
                _followService.ToggleFollow(summoned);
        });
        _villagerGreetingService.TryVillagerCommentToMaster(Game1.player.currentLocation, _saveData);
        if (lily == null || lily.currentLocation != Game1.player.currentLocation)
            return;

        if (_saveData.StoryStage >= 4)
            _chatService.TryAmbientChat(lily, _saveData, SaveRomanceData);
        _villagerGreetingService.TryGreetNearbyVillagers(lily, _saveData);
    }

    private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        CutsceneSequencer.OnUpdateTicked();

        if (!Context.IsWorldReady)
            return;

        CutsceneMovementWatchdog.Tick();
        CompanionHudRenderer.Update();
        CompanionHeldToolRenderer.Update();

        // Keep vitals locked at 10 HP / 10 Stamina while still bedridden in Stage 2..3
        if (_saveData.StoryStage <= 3)
        {
            CompanionVitalsService.CurrentHp = 10f;
            CompanionVitalsService.CurrentStamina = 10f;
        }
        else
        {
            CompanionVitalsService.RegenTick(LilyFinder.FindLily(), _farmHelperService.IsWorking || _journalErrandService.IsRunning);
        }

        if ((CutsceneSequencer.IsBusy || StoryTimeline.IsCutsceneRunning) && !Game1.eventUp)
        {
            if (!_frozeControlsForCutscene)
            {
                Game1.player.Halt();
                Game1.freezeControls = true;
                _frozeControlsForCutscene = true;
            }
        }
        else if (_frozeControlsForCutscene)
        {
            Game1.freezeControls = false;
            _frozeControlsForCutscene = false;
        }

        CompanionMagicAnimator.Update(Helper, _saveData.StoryStage);
        _carryHomeService.OnUpdateTicked();
        _riddleNoteService.OnUpdateTicked(_saveData, SaveRomanceData);
        _minesService.OnUpdateTicked(_saveData, SaveRomanceData);
        _truthCutscene.TryTriggerNextDay(_saveData, SaveRomanceData);
        _journalErrandService.UpdateTicked();
        _farmHelperService.OnUpdateTicked();
        MasterFinderService.Update();

        NPC? currentLily = LilyFinder.FindLily();
        SyncLocationOutfit(currentLily);

        if (Game1.timeOfDay >= 2200 && _followService.IsFollowing && Game1.currentLocation is FarmHouse && currentLily != null)
            _followService.StopFollowing(currentLily, showMessage: false);

        bool routineBusy = _followService.IsFollowing || _farmHelperService.IsWorking || _journalErrandService.IsRunning;
        _dailyGreetingService.UpdateTicked(_saveData, routineBusy, IsCutsceneLocked());

        if (IsCutsceneLocked())
            return;

        // During Stage 2 (before naming) and Stage 3 (after first medicine & naming, HP 10 / Stamina 10),
        // keep Lily resting in bed with farmerPassesThrough = true so she doesn't walk around yet and Master can still sleep!
        if (_saveData.StoryStage is 2 or 3 && _saveData.TruthCutsceneSeen)
        {
            if (currentLily != null && Game1.getLocationFromName("FarmHouse") is FarmHouse home)
            {
                if (currentLily.currentLocation != home)
                {
                    currentLily.currentLocation?.characters.Remove(currentLily);
                    currentLily.currentLocation = home;
                    if (!home.characters.Contains(currentLily))
                        home.addCharacter(currentLily);
                }
                currentLily.controller = null;
                currentLily.Halt();
                currentLily.farmerPassesThrough = true;
                currentLily.forceOneTileWide.Value = true;
                _recoveryService.PlaceOnBedInFarmHouse(currentLily);
                CompanionHudRenderer.CurrentWorkStatus = Helper.Translation.Get("hud.status.resting-bed");
            }
            return;
        }

        _followService.OnUpdateTicked();
        _journalErrandService.TryPromptHelpWantedBoard(
            currentLily,
            _followService.IsFollowing,
            _saveData.StoryStage,
            () => _followService.StopFollowing(currentLily, showMessage: false)
        );
        _recoveryService.OnUpdateTicked(_saveData, _followService.IsFollowing);
        CompanionEquipmentStats.SyncVitalsAndGlow(currentLily, _saveData.EquippedWeaponId, _saveData.EquippedRingId);
        _mineCompanionService.Update(currentLily, _followService.IsFollowing, _saveData.EquippedRingId, _saveData.EquippedWeaponId);
        bool dialogueOrMenuOpen = Game1.dialogueUp || Game1.activeClickableMenu != null;
        bool busy = _followService.IsFollowing
            || _farmHelperService.IsWorking
            || _journalErrandService.IsRunning
            || MasterFinderService.IsSeekingMaster
            || dialogueOrMenuOpen
            || _saveData.StoryStage < 4;
        bool wanderCritical = _wanderService.IsBusyWithCriticalTask;

        // Jadwal keluar kebun diutamakan sebelum auto-chore, supaya IsBusy chore
        // tidak mematikan IsActiveOutsideFarm lalu menghidupkannya lagi tiap tick.
        _scheduleService.Update(_saveData, busy || wanderCritical);
        _autoChoreService.Update(currentLily, _saveData, busy || wanderCritical || _scheduleService.IsActiveOutsideFarm);
        _wanderService.Update(busy || _autoChoreService.IsBusy || _scheduleService.IsActiveOutsideFarm);

        // Penjaga area Farm & FarmHouse (aktif hanya saat tidak sedang jadwal jalan-jalan keluar kebun / mencari Master)
        if (currentLily != null && !Game1.eventUp && !_followService.IsFollowing && !_farmHelperService.IsWorking && !_journalErrandService.IsRunning && !MasterFinderService.IsSeekingMaster && !_scheduleService.IsActiveOutsideFarm && !_scheduleService.HasOutsideDestination && Features.Schedule.NpcTravelApi.OffFarmTravelLockTicks <= 0)
        {
            if (currentLily.currentLocation is Farm currentFarm)
            {
                Point pt = currentLily.TilePoint;
                bool isFarmExitWarp = false;
                if (currentFarm.warps != null)
                {
                    foreach (Warp w in currentFarm.warps)
                    {
                        if (w != null && w.X == pt.X && w.Y == pt.Y
                            && !string.Equals(w.TargetName, "FarmHouse", System.StringComparison.OrdinalIgnoreCase))
                        {
                            isFarmExitWarp = true;
                            break;
                        }
                    }
                }

                bool nearHousePorch = MapTileHelper.IsNearFarmHouseDoor(currentFarm, pt, 4);
                if (!isFarmExitWarp && (nearHousePorch || MapTileHelper.IsTileWalkable(currentFarm, pt)))
                {
                    _lastSafeLocName = currentFarm.Name;
                    _lastSafeWorldPos = currentLily.Position;
                }
                else if (_lastSafeLocName == currentFarm.Name && _lastSafeWorldPos != Vector2.Zero)
                {
                    currentLily.controller = null;
                    currentLily.Halt();
                    currentLily.Position = _lastSafeWorldPos;
                }
            }
            else if (currentLily.currentLocation is FarmHouse currentHouse)
            {
                Point pt = currentLily.TilePoint;
                if (!currentHouse.isTileOnMap(pt))
                {
                    Point entry = LocationAnchorResolver.GetFarmHouseInsideEntry();
                    currentLily.controller = null;
                    currentLily.Halt();
                    currentLily.Position = new Vector2(entry.X * Game1.tileSize, entry.Y * Game1.tileSize);
                }
            }
            else if (Game1.getFarm() is Farm homeFarm)
            {
                Point yard = LocationAnchorResolver.GetFarmYardSpot();
                currentLily.controller = null;
                currentLily.Halt();
                Game1.warpCharacter(currentLily, homeFarm, new Vector2(yard.X, yard.Y));
                currentLily.Position = new Vector2(yard.X * Game1.tileSize, yard.Y * Game1.tileSize);
            }
        }

        string lilyLocName = currentLily?.currentLocation?.Name ?? "Farm";
        string sleepTag = ModText.Pick("Sleeping", "Tidur");
        string workTag = ModText.Pick("Work", "Kerja");
        string dungeonStatus = _mineCompanionService.GetStatusLabel(currentLily);
        CompanionHudRenderer.CurrentWorkStatus = _dailyGreetingService.IsSleepingInBed
            ? $"{sleepTag} - {lilyLocName}"
            : _journalErrandService.IsRunning
                ? $"{_journalErrandService.StatusLabel} - {lilyLocName}"
                : !string.IsNullOrEmpty(dungeonStatus)
                    ? dungeonStatus
                    : _farmHelperService.IsWorking
                        ? $"{_farmHelperService.GetWorkStatusLabel()} - {lilyLocName} ({workTag})"
                        : MasterFinderService.IsSeekingMaster
                            ? ModText.Pick($"Coming to Master - {lilyLocName}", $"Menghampiri Master - {lilyLocName}")
                            : _followService.IsFollowing
                                ? $"{Helper.Translation.Get("hud.status.following")} - {lilyLocName}"
                                : _autoChoreService.IsBusy
                                    ? $"{_autoChoreService.CurrentStatusLabel} - {lilyLocName}"
                                    : _scheduleService.IsActiveOutsideFarm
                                    ? ModText.Pick($"{lilyLocName} (Strolling)", $"{lilyLocName} (Jalan-jalan)")
                                    : $"{Helper.Translation.Get("hud.status.idle")} - {lilyLocName}";
    }

    private void OnPlayerWarped(object? sender, WarpedEventArgs e)
    {
        if (e.IsLocalPlayer && e.NewLocation != null)
        {
            _inventoryGuard.VerifyOrRecoverIfWiped();
            _carryHomeService.OnPlayerWarped(e.NewLocation, _saveData, SaveRomanceData);
            _followService.OnPlayerWarped(e.NewLocation);
            _riddleNoteService.OnPlayerWarped(e.NewLocation, _saveData, SaveRomanceData);
            _minesService.OnPlayerWarped(e.NewLocation, _saveData, SaveRomanceData);
            _storyService.OnPlayerWarped(e.NewLocation, _saveData, SaveRomanceData);
            SyncLocationOutfit(LilyFinder.FindLily());
        }
    }

    private void OnButtonPressed(object? sender, ButtonPressedEventArgs e)
    {
        if (_mapCoordHud.OnButtonPressed(e.Button))
        {
            Helper.Input.Suppress(e.Button);
            return;
        }

        if (_sceneTester.OnButtonPressed(e.Button, _saveData, SaveRomanceData))
        {
            Helper.Input.Suppress(e.Button);
            return;
        }

        if (e.Button == SButton.F10 && Context.IsWorldReady)
        {
            _wanderService.ToggleDebugOverlay();
            Helper.Input.Suppress(e.Button);
            return;
        }

        if (e.Button == SButton.MouseLeft && Context.IsWorldReady && Context.IsPlayerFree && Game1.displayHUD
            && CompanionHudRenderer.BagButtonBounds.Contains(Game1.getMouseX(), Game1.getMouseY()))
        {
            _guildBagService.OpenCurrentPage();
            Helper.Input.Suppress(e.Button);
            return;
        }

        if (_guildBagService.OnButtonPressed(e.Button))
        {
            Helper.Input.Suppress(e.Button);
            return;
        }

        if (!Context.IsWorldReady || !Context.IsPlayerFree || IsCutsceneLocked())
            return;

        if (!e.Button.IsActionButton())
            return;

        if (_riddleNoteService.TryOpenHeldScroll())
        {
            Helper.Input.Suppress(e.Button);
            return;
        }

        if (_minesService.TryInteractWithSealGuardian(_saveData, SaveRomanceData))
        {
            Helper.Input.Suppress(e.Button);
            return;
        }

        NPC? npc = LilyFinder.FindLily();
        if (npc == null || npc.currentLocation != Game1.player.currentLocation)
            return;

        // Special generous interaction check for Floor 120 sealed monolith (click anywhere nearby)
        if (npc.currentLocation is MineShaft ms && ms.mineLevel >= 120 && _saveData.StoryStage <= 1 && LilyFinder.DistanceTilesToPlayer(npc) <= 3.0f)
        {
            Helper.Input.Suppress(e.Button);
            if (_storyService.TryInteractInMines120(npc, _saveData, SaveRomanceData))
                return;
        }

        // Generous interaction check when Lily is resting on the bed (StoryStage == 2..6)
        bool isBedsideCare = _saveData.StoryStage >= 2 && _saveData.StoryStage <= 6 && npc.currentLocation is FarmHouse;
        float maxPlayerDist = isBedsideCare ? 3.2f : 2.2f;
        float maxCursorDist = isBedsideCare ? 2.5f : 1.5f;

        if (LilyFinder.DistanceTilesToPlayer(npc) > maxPlayerDist)
            return;

        if (Vector2.Distance(e.Cursor.GrabTile, npc.Tile) > maxCursorDist)
            return;

        Helper.Input.Suppress(e.Button);
        SyncLocationOutfit(npc);

        // Always prioritize active story care quest turn-in BEFORE regular gift handling!
        if (_saveData.StoryStage >= 2 && _saveData.StoryStage <= 6 && _storyService.TryTurnInActiveQuest(npc, _saveData, SaveRomanceData))
            return;

        if (Game1.player.CurrentItem is StardewValley.Objects.Ring heldRing && _saveData.StoryStage >= 4)
        {
            EquipRingFromMasterHand(npc, heldRing);
            return;
        }

        if (Game1.player.CurrentItem is StardewValley.Tools.MeleeWeapon heldWeapon && !heldWeapon.isScythe() && _saveData.StoryStage >= 4)
        {
            EquipWeaponFromMasterHand(npc, heldWeapon);
            return;
        }

        StardewValley.Object? held = Game1.player.ActiveObject;
        if (held != null && held.canBeGivenAsGift())
        {
            HandleGift(npc, held);
            return;
        }

        if (_dailyGreetingService.TryHandleSleepingInteraction(npc))
            return;

        OpenInteractionOptions(npc);
    }

    private void OpenInteractionOptions(NPC npc)
    {
        SyncLocationOutfit(npc);
        npc.Halt();
        npc.faceGeneralDirection(Game1.player.Position);

        string title = CompanionSpawner.GetEffectiveDisplayName(_saveData);

        // During Stage 2 (before naming) and Stage 3 (bedridden at 10 HP / 10 Stamina), rotate natural bedside care dialogues
        if (_saveData.StoryStage is 2 or 3)
        {
            SayStageDialogue(npc);
            if (_saveData.StoryStage == 3 && string.IsNullOrWhiteSpace(_saveData.CustomName))
            {
                Game1.afterDialogues = () => _spawner.OpenNamingMenu(npc, _saveData, SaveRomanceData);
            }
            return;
        }

        if (_wanderService.IsWatchingTv && npc.currentLocation is FarmHouse)
        {
            string weatherReport = _wanderService.BuildWeatherReportDialogue(title);
            LilyFinder.Say(npc, weatherReport);
            return;
        }

        _wanderService.InterruptByPlayer();

        string casualGreeting = RichDialoguePool.BuildContextualGreeting(_saveData);
        LilyFinder.Say(npc, casualGreeting);

        Game1.afterDialogues = () =>
        {
            if (npc.currentLocation != Game1.player.currentLocation)
                return;

            if (_saveData.StoryStage >= 2 && _saveData.StoryStage <= 6 && _storyService.TryTurnInActiveQuest(npc, _saveData, SaveRomanceData))
                return;

            string offerPrompt = RichDialoguePool.BuildWorkOfferPrompt(title, _followService.IsFollowing);

            Response[] offerChoices =
            {
                new("yes", ModText.Pick("Yes, please help me~", "Ya, bantu aku dong~")),
                new("no", ModText.Pick("Not right now, thanks", "Tidak dulu, terima kasih"))
            };

            Game1.currentLocation.createQuestionDialogue(offerPrompt, offerChoices, (_, answer) =>
            {
                if (answer == "yes")
                {
                    DelayedAction.functionAfterDelay(() =>
                    {
                        if (npc.currentLocation != Game1.player.currentLocation)
                            return;

                        if (_farmHelperService.TryOpenHelpMenu(
                            npc,
                            _saveData,
                            offerPrompt,
                            () => SayStageDialogue(npc),
                            () => _journalErrandService.TryOpenJournalDelegationMenu(npc, () => { }),
                            () => OpenRingCustomizationMenu(npc)))
                            return;

                        string followLabel = _followService.IsFollowing
                            ? Helper.Translation.Get("interact.choice.stop-follow")
                            : Helper.Translation.Get("interact.choice.follow");
                        var responses = new List<Response>
                        {
                            new("follow", followLabel),
                            new("ring", ModText.Pick("Lily's Weapon & Ring", "Senjata & Cincin Lily")),
                            new("journal", ModText.Pick("Help with a Journal Quest", "Bantu Misi Jurnal")),
                            new("chat", Helper.Translation.Get("interact.choice.chat")),
                            new("wander", ModText.Pick("Take a break & walk around", "Istirahat & jalan-jalan bebas dulu")),
                            new("leave", Helper.Translation.Get("interact.choice.nothing"))
                        };

                        Game1.currentLocation.createQuestionDialogue(offerPrompt, responses.ToArray(), (_, subAnswer) =>
                        {
                            if (subAnswer == "follow")
                            {
                                bool nowFollowing = _followService.ToggleFollow(npc);
                                if (!nowFollowing)
                                {
                                    _wanderService.Reset();
                                    _hungerService.Reset();
                                    _mineCompanionService.Reset();
                                    _scheduleService.Reset();
                                    CompanionHudRenderer.Clear();
                                }
                            }
                            else if (subAnswer == "journal")
                            {
                                _journalErrandService.TryOpenJournalDelegationMenu(npc, () => OpenInteractionOptions(npc));
                            }
                            else if (subAnswer == "ring")
                            {
                                DelayedAction.functionAfterDelay(() => OpenRingCustomizationMenu(npc), 1);
                            }
                            else if (subAnswer == "chat")
                            {
                                SayStageDialogue(npc);
                            }
                            else if (subAnswer == "wander")
                            {
                                _wanderService.Reset();
                                _hungerService.Reset();
                                _mineCompanionService.Reset();
                                _scheduleService.Reset();
                                CompanionHudRenderer.Clear();
                                LilyFinder.Say(npc, ModText.Pick(
                                    "Okay Master, I'll stroll around and relax for a bit~$1",
                                    "Baik Master, aku akan berkeliling santai dulu ya~$1"
                                ));
                            }
                        });
                    }, 1);
                }
                else
                {
                    DelayedAction.functionAfterDelay(() =>
                    {
                        if (npc.currentLocation == Game1.player.currentLocation)
                            LilyFinder.Say(npc, RichDialoguePool.BuildClosingDialogue(title));
                    }, 1);
                }
            });
        };
    }

    private void SayStageDialogue(NPC npc)
    {
        if (_saveData.StoryStage is 2 or 3)
        {
            string mainReqKey = (_saveData.WasBoughtFromDwarf && _saveData.StoryStage == 2)
                ? "talk.stage.2.dwarf"
                : (_saveData.StoryStage == 2 ? "talk.stage.2" : "talk.stage.3");

            int turn = _bedDialogueTurn % 3;
            _bedDialogueTurn++;

            string chosenKey;
            string expr;

            if (turn == 0)
            {
                // Model 1: Item request (shown only once per cycle, never repeated back-to-back)
                chosenKey = mainReqKey;
                expr = _saveData.StoryStage == 2 ? "$1" : "$0";
            }
            else if (turn == 1 && (Game1.isRaining || Game1.isLightning || Game1.isSnowing || Game1.season == Season.Winter))
            {
                // Model 2: Cold / rainy weather & fireplace warmth
                chosenKey = Game1.random.Next(2) == 0 ? "bed.talk.rain.1" : "bed.talk.rain.2";
                expr = "$1";
            }
            else
            {
                // Model 3: Warm care & rest without repeating quest item names
                chosenKey = (_bedDialogueTurn % 3) switch
                {
                    0 => "bed.talk.care.1",
                    1 => "bed.talk.care.2",
                    _ => "bed.talk.care.3"
                };
                expr = chosenKey == "bed.talk.care.2" ? "$2" : "$1";
            }

            LilyFinder.Say(npc, $"{Helper.Translation.Get(chosenKey)}{expr}");
            return;
        }

        string talkKey = _saveData.StoryStage switch
        {
            4 => "talk.stage.4",
            5 => "talk.stage.5",
            6 => "talk.stage.6",
            _ => "talk.stage.done"
        };
        string stageExpr = _saveData.StoryStage switch
        {
            4 => "$2",
            5 => "$6",
            6 => "$7",
            _ => "$9"
        };
        LilyFinder.Say(npc, $"{Helper.Translation.Get(talkKey)}{stageExpr}");
    }

    private void HandleGift(NPC npc, StardewValley.Object item)
    {
        bool isBirthday = Game1.season == Season.Spring && Game1.dayOfMonth == 15;
        int birthdayMultiplier = isBirthday ? 8 : 1;

        bool isConsumable = item.Edibility > 0 || item.Category == StardewValley.Object.CookingCategory;
        bool neededStamina = CompanionVitalsService.IsLowStamina
            || CompanionVitalsService.CurrentStamina < CompanionVitalsService.MaxStamina * 0.6f;

        if (!isBirthday && isConsumable && !neededStamina)
        {
            npc.faceGeneralDirection(Game1.player.Position);
            LilyFinder.Say(npc, $"{Helper.Translation.Get("gift.stamina-need")}$1");
            return;
        }

        Game1.player.reduceActiveItemByOne();
        npc.faceGeneralDirection(Game1.player.Position);

        float prevStamina = CompanionVitalsService.CurrentStamina;
        bool restoredStamina = CompanionVitalsService.RestoreFromFood(item);

        // 1. Priority Need: Lily is tired / low stamina and Master gives food or energizing drink
        if (!isBirthday && neededStamina && restoredStamina && _saveData.StoryStage >= 4)
        {
            int gain = (int)(CompanionVitalsService.CurrentStamina - prevStamina);
            SyncLocationOutfit(npc);
            LilyFinder.AddFriendshipPoints(npc, 80);
            npc.doEmote(Character.heartEmote);
            Game1.playSound("reward");
            CompanionHudRenderer.Notify(Helper.Translation.Get("hud.stamina-restored", new
            {
                name = npc.displayName,
                gain,
                cur = (int)CompanionVitalsService.CurrentStamina,
                max = (int)CompanionVitalsService.MaxStamina
            }));
            LilyFinder.Say(npc, ModText.Pick(
                $"Just what I needed, Master! I really needed {item.DisplayName} to get my energy back~ Thank you so much!$6",
                $"Pas banget, Master! Aku memang lagi butuh {item.DisplayName} biar tenagaku balik lagi~ Makasih banyak ya!$6"
            ));
            return;
        }

        // 2. Priority Need: Magic / Forest Elf relics & sweet treats Lily loves
        bool isLilySpecialty =
            item.QualifiedItemId is "(O)72"   // Diamond
                or "(O)84"                   // Frozen Tear
                or "(O)768"                  // Solar Essence
                or "(O)769"                  // Void Essence
                or "(O)395"                  // Coffee
                or "(O)253"                  // Triple Shot Espresso
                or "(O)614"                  // Green Tea
                or "(O)220"                  // Chocolate Cake
                or "(O)221"                  // Pink Cake
                or "(O)595"                  // Fairy Rose
                or "(O)417"                  // Sweet Gem Berry
            || item.Category == StardewValley.Object.CookingCategory
            || item.Category == StardewValley.Object.flowersCategory;

        // 3. Useful materials she needs for daily work/crafting
        bool isUsefulSupply =
            item.QualifiedItemId is "(O)382"  // Coal
                or "(O)80"                    // Quartz
                or "(O)338"                   // Refined Quartz
                or "(O)428"                   // Cloth
                or "(O)340"                   // Honey
            || item.Edibility > 0;

        if (isBirthday)
        {
            int basePts = isLilySpecialty ? 80 : (isUsefulSupply ? 45 : 20);
            int totalPts = basePts * birthdayMultiplier;
            LilyFinder.AddFriendshipPoints(npc, totalPts);
            npc.doEmote(Character.heartEmote);
            Game1.playSound("reward");
            CompanionHudRenderer.Notify(ModText.Pick(
                $"Birthday Gift! +{totalPts} Friendship with {npc.displayName}!",
                $"Hadiah Ulang Tahun! +{totalPts} Pertemanan dengan {npc.displayName}!"
            ));
            LilyFinder.Say(npc, ModText.Pick(
                $"You remembered my birthday today, Master?! Receiving {item.DisplayName} from you makes this the happiest day of my life! Thank you so much~$6",
                $"Master ingat hari ulang tahunku hari ini?! Dikasih {item.DisplayName} langsung oleh Master bikin hari ini jadi hari paling membahagiakan buatku! Makasih banyak ya~$6"
            ));
            return;
        }

        if (isLilySpecialty)
        {
            LilyFinder.AddFriendshipPoints(npc, 80);
            npc.doEmote(Character.heartEmote);
            Game1.playSound("reward");
            LilyFinder.Say(npc, $"{Helper.Translation.Get("gift.love", new { item = item.DisplayName })}$6");
        }
        else if (isUsefulSupply)
        {
            LilyFinder.AddFriendshipPoints(npc, 45);
            npc.doEmote(Character.happyEmote);
            Game1.playSound("dwop");
            LilyFinder.Say(npc, $"{Helper.Translation.Get("gift.like", new { item = item.DisplayName })}$7");
        }
        else
        {
            LilyFinder.AddFriendshipPoints(npc, 20);
            npc.doEmote(Character.happyEmote);
            Game1.playSound("dwop");
            LilyFinder.Say(npc, $"{Helper.Translation.Get("gift.normal", new { item = item.DisplayName })}$1");
        }
    }

    private void EquipRingFromMasterHand(NPC npc, StardewValley.Objects.Ring heldRing)
    {
        if (Game1.player == null)
            return;

        string prevId = _saveData.EquippedRingId;
        _saveData.EquippedRingId = heldRing.QualifiedItemId;
        Game1.player.reduceActiveItemByOne();

        if (!string.IsNullOrWhiteSpace(prevId))
        {
            Item oldRing = ItemRegistry.Create(prevId);
            Game1.player.addItemByMenuIfNecessary(oldRing);
        }

        SaveRomanceData();
        CompanionEquipmentStats.SyncVitalsAndGlow(npc, _saveData.EquippedWeaponId, _saveData.EquippedRingId);
        Game1.playSound("dwop");
        npc.doEmote(Character.heartEmote);
        LilyFinder.Say(npc, ModText.Pick(
            $"A {heldRing.DisplayName}?! Thank you, Master~ I'll wear it right away and feel its power in the mines!$2",
            $"Cincin {heldRing.DisplayName}?! Terima kasih, Master~ Aku langsung memakainya dan kekuatannya terasa di tambang!$2"
        ));
    }

    private void EquipWeaponFromMasterHand(NPC npc, StardewValley.Tools.MeleeWeapon heldWeapon)
    {
        if (Game1.player == null)
            return;

        string prevId = _saveData.EquippedWeaponId;
        _saveData.EquippedWeaponId = heldWeapon.QualifiedItemId;

        int activeIdx = Game1.player.CurrentToolIndex;
        if (activeIdx >= 0 && activeIdx < Game1.player.Items.Count && Game1.player.Items[activeIdx] == heldWeapon)
            Game1.player.Items[activeIdx] = null;

        if (!string.IsNullOrWhiteSpace(prevId))
        {
            Item oldWeapon = ItemRegistry.Create(prevId);
            Game1.player.addItemByMenuIfNecessary(oldWeapon);
        }

        SaveRomanceData();
        CompanionEquipmentStats.SyncVitalsAndGlow(npc, _saveData.EquippedWeaponId, _saveData.EquippedRingId);
        Game1.playSound("dwop");
        npc.doEmote(Character.heartEmote);
        LilyFinder.Say(npc, ModText.Pick(
            $"You're entrusting me with {heldWeapon.DisplayName}, Master?! I feel so much stronger already!$2",
            $"Master mempercayakan {heldWeapon.DisplayName} padaku?! Aku langsung merasa jauh lebih kuat!$2"
        ));
    }

    private void OpenRingCustomizationMenu(NPC npc)
    {
        if (Game1.player == null)
            return;

        Game1.playSound("bigSelect");
        Game1.activeClickableMenu = new CompanionRingMenu(npc, _saveData, SaveRomanceData);
    }

    private void SaveRomanceData()
    {
        Helper.Data.WriteSaveData(SaveDataKey, _saveData);
    }
}