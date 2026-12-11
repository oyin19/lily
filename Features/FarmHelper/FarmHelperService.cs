using System;
using System.Collections.Generic;
using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.FollowPlayer;
using LilyYourFarmmatePlus.Features.GuildBag;
using LilyYourFarmmatePlus.Features.Story;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Pathfinding;
using StardewValley.Quests;
using StardewValley.Tools;

namespace LilyYourFarmmatePlus.Features.FarmHelper;

public sealed class FarmHelperService
{
    private readonly IModHelper _helper;
    private readonly ModConfig _config;
    private readonly FollowPlayerService _followService;
    private readonly GuildBagService _guildBag;
    private readonly PierreShoppingService _pierreShop;
    private readonly FishingTripService _fishingTrip;
    private readonly CjbSeedCatalogService _cjbCatalog;
    private readonly FarmWorkExecutor _executor = new();

    private int _lastAllDay = -1;
    private int _lastHarvestDay = -1;
    private int _lastWaterDay = -1;
    private int _lastFeedDay = -1;
    private int _lastDebrisDay = -1;
    private int _lastFishDay = -1;

    private FarmJobType _activeJob = FarmJobType.None;
    private int _workEndTimeOfDay;
    private Vector2? _currentTargetTile;
    private Vector2? _designatedPlantCenter;
    private int _workCooldownTicks;
    private int _fishWaitTicks;
    private int _stuckTicks;
    private Vector2 _lastPosition;

    private bool _waitingForPlantPrep;
    private int _prepTimeoutTicks;

    public bool IsWorking => _activeJob != FarmJobType.None || _waitingForPlantPrep || _pierreShop.IsShopping || _fishingTrip.IsFishing;

    public string GetWorkStatusLabel()
    {
        if (_pierreShop.IsShopping && !string.IsNullOrEmpty(_pierreShop.CurrentStatusLabel))
            return _pierreShop.CurrentStatusLabel;
        if (_fishingTrip.IsFishing && !string.IsNullOrEmpty(_fishingTrip.CurrentStatusLabel))
            return _fishingTrip.CurrentStatusLabel;
        if (_waitingForPlantPrep || _activeJob == FarmJobType.PlantSeeds)
            return ModText.Pick("Planting Seeds", "Menanam Benih");

        return _activeJob switch
        {
            FarmJobType.HarvestOnly => ModText.Pick("Harvesting", "Panen"),
            FarmJobType.Watering => ModText.Pick("Watering", "Menyiram"),
            FarmJobType.FeedAnimals => ModText.Pick("Feeding Animals", "Memberi Makan Ternak"),
            FarmJobType.Debris => ModText.Pick("Clearing Debris", "Membersihkan Lahan"),
            FarmJobType.AllChores => ModText.Pick("Farm Work", "Mengurus Farm"),
            _ => ModText.Pick("Working", "Bekerja")
        };
    }

    public FarmHelperService(IModHelper helper, IMonitor monitor, ModConfig config, FollowPlayerService followService, GuildBagService guildBag)
    {
        _helper = helper;
        _config = config;
        _followService = followService;
        _guildBag = guildBag;
        _pierreShop = new PierreShoppingService(followService, guildBag);
        _fishingTrip = new FishingTripService(followService, guildBag);
        _cjbCatalog = new CjbSeedCatalogService(helper, monitor);
    }

    public void DebugOpenCjb() => _cjbCatalog.DebugOpenCjb();

    public void ResetForNewDay()
    {
        _activeJob = FarmJobType.None;
        _currentTargetTile = null;
        _designatedPlantCenter = null;
        _workCooldownTicks = 0;
        _fishWaitTicks = 0;
        _stuckTicks = 0;
        _waitingForPlantPrep = false;
        _prepTimeoutTicks = 0;
        _pierreShop.Reset();
        _fishingTrip.Reset();
    }

    public void ResetAllDailyLimits()
    {
        _lastAllDay = -1;
        _lastHarvestDay = -1;
        _lastWaterDay = -1;
        _lastFeedDay = -1;
        _lastDebrisDay = -1;
        _lastFishDay = -1;
        ResetForNewDay();
    }

    public string GetDebugSummary()
    {
        Farm? farm = Game1.getFarm();
        bool hasSeed = GuildBagService.HasSeedForSeason(Game1.season);
        int emptySoil = farm != null ? FarmTileScanner.CountEmptyHoedDirt(farm) : 0;
        string targetStr = _currentTargetTile.HasValue ? $"{(int)_currentTargetTile.Value.X},{(int)_currentTargetTile.Value.Y}" : "None";

        if (_pierreShop.IsShopping)
            return "SHOPPING: Sedang ke toko Pierre...";
        if (_waitingForPlantPrep)
            return $"WAIT PREP ({_prepTimeoutTicks / 60f:0.0}s) | Seed:{(hasSeed ? "OK" : "0")} Soil:{emptySoil}";
        if (_activeJob != FarmJobType.None)
            return $"JOB: {_activeJob} -> {targetStr} | H:{_executor.TotalHarvested} P:{_executor.TotalPlanted} W:{_executor.TotalWatered} F:{_executor.TotalAnimalsFed} D:{_executor.TotalDebris}";

        return $"IDLE | Season:{Game1.season} Seed:{(hasSeed ? "OK" : "0")} EmptySoil:{emptySoil}";
    }

    public void DrawDebugOverlay(SpriteBatch b)
    {
        if (!Context.IsWorldReady || Game1.currentLocation == null)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null || lily.currentLocation != Game1.currentLocation)
            return;

        if (_currentTargetTile.HasValue && Game1.currentLocation is Farm)
        {
            Vector2 t = _currentTargetTile.Value;
            Rectangle targetRect = new((int)t.X * Game1.tileSize - Game1.viewport.X, (int)t.Y * Game1.tileSize - Game1.viewport.Y, Game1.tileSize, Game1.tileSize);
            b.Draw(Game1.staminaRect, targetRect, Color.Orange * 0.55f);
        }

        string status = $"[FarmHelper] {GetDebugSummary()}";
        Vector2 screenPos = Game1.GlobalToLocal(Game1.viewport, lily.Position);
        Vector2 textSize = Game1.smallFont.MeasureString(status);
        Vector2 textPos = new(screenPos.X + 32f - textSize.X / 2f, screenPos.Y - 108f);

        b.Draw(Game1.staminaRect, new Rectangle((int)textPos.X - 4, (int)textPos.Y - 2, (int)textSize.X + 8, (int)textSize.Y + 4), Color.DarkBlue * 0.85f);
        b.DrawString(Game1.smallFont, status, textPos, Color.Cyan);
    }

    public bool TryOpenHelpMenu(NPC lily, RomanceSaveData saveData, Action fallbackChat)
        => TryOpenHelpMenu(lily, saveData, null, fallbackChat);

    public bool TryOpenHelpMenu(NPC lily, RomanceSaveData saveData, string? customPrompt, Action fallbackChat, Action? onOpenJournalErrand = null, Action? onOpenRingMenu = null)
    {
        if (Game1.currentLocation == null)
            return false;

        if (_pierreShop.IsShopping)
        {
            LilyFinder.ShowBubble(lily, ModText.Pick("I'm buying seeds at Pierre's, Master~", "Aku sedang belanja bibit ke toko Pierre, Master~"));
            return true;
        }
        if (_waitingForPlantPrep)
        {
            LilyFinder.ShowBubble(lily, ModText.Pick($"Waiting for seeds & soil ({_prepTimeoutTicks / 60}s)...", $"Menunggu bibit & lahan ({_prepTimeoutTicks / 60}d)..."));
            return true;
        }
        if (_activeJob != FarmJobType.None)
        {
            LilyFinder.ShowBubble(lily, ModText.Pick("I'm working right now, Master~", "Sedang bekerja, Master~"));
            return true;
        }

        int today = Game1.Date.TotalDays;
        List<Response> choices = new()
        {
            new Response("follow", _followService.IsFollowing
                ? Core.ModText.Pick("Stop following", "Berhenti mengikuti")
                : Core.ModText.Pick("Follow me (Explore & Mines)", "Ikuti aku (Jelajah & Gua)")),
            new Response("bag", Core.ModText.Pick("Open Lily's Storage Bag (Key B | 108 Slots)", "Buka Tas Penyimpanan Lily (Tombol B | 108 Slot)")),
            new Response("cat_farm", Core.ModText.Pick("Farm & Animal Chores >", "Tugas Kebun & Ternak >")),
            new Response("cat_errands", Core.ModText.Pick("Errands, Fishing & Journal >", "Belanja, Mancing & Jurnal >"))
        };

        if (onOpenRingMenu != null)
            choices.Add(new Response("ring", Core.ModText.Pick("Lily's Weapon & Ring >", "Senjata & Cincin Lily >")));

        choices.Add(new Response("chat", Core.ModText.Pick("Just chat casually~", "Ngobrol santai saja~")));
        choices.Add(new Response("cancel", Core.ModText.Pick("Close", "Tutup")));

        string title = string.IsNullOrWhiteSpace(saveData.CustomName) ? lily.displayName : saveData.CustomName;
        string dialogueHeader = !string.IsNullOrWhiteSpace(customPrompt)
            ? customPrompt
            : ModText.Pick(
                $"{title}: \"I'm ready to help today, Master! What should I do?\"",
                $"{title}: \"Aku siap membantu hari ini, Master! Apa yang harus kukerjakan?\""
            );

        Game1.currentLocation.createQuestionDialogue(dialogueHeader, choices.ToArray(), (_, ans) =>
        {
            switch (ans)
            {
                case "follow": _followService.ToggleFollow(lily); break;
                case "bag": _guildBag.OpenCurrentPage(); break;
                case "cat_farm": DelayedAction.functionAfterDelay(() => OpenFarmChoresSubmenu(lily, saveData, today, onOpenJournalErrand, onOpenRingMenu, fallbackChat), 1); break;
                case "cat_errands": DelayedAction.functionAfterDelay(() => OpenErrandsSubmenu(lily, saveData, today, onOpenJournalErrand, onOpenRingMenu, fallbackChat), 1); break;
                case "ring": DelayedAction.functionAfterDelay(() => onOpenRingMenu?.Invoke(), 1); break;
                case "chat": fallbackChat(); break;
            }
        });

        return true;
    }

    private void OpenFarmChoresSubmenu(NPC lily, RomanceSaveData saveData, int today, Action? onOpenJournalErrand, Action? onOpenRingMenu, Action fallbackChat)
    {
        if (Game1.currentLocation == null)
            return;

        string seasonLabel = FarmTileScanner.GetSeasonLabel(Game1.season);
        List<Response> choices = new();

        if (_lastAllDay != today)
            choices.Add(new Response("all", Core.ModText.Pick($"Do all farm & animal chores ({_config.FarmWorkDurationInGameMinutes}m)", $"Kerjakan semua tugas kebun & ternak ({_config.FarmWorkDurationInGameMinutes}m)")));
        if (_lastHarvestDay != today)
            choices.Add(new Response("harvest", Core.ModText.Pick($"Harvest crops (Radius: {FarmTileScanner.GetToolRadius<Hoe>()})", $"Panen hasil kebun (Radius: {FarmTileScanner.GetToolRadius<Hoe>()})")));

        choices.Add(new Response("plant", Core.ModText.Pick($"Plant {seasonLabel} seeds (Select Area)", $"Tanam bibit musim {seasonLabel} (Pilih Area)")));

        if (_lastWaterDay != today)
            choices.Add(new Response("water", Core.ModText.Pick($"Water crops (Radius: {FarmTileScanner.GetToolRadius<WateringCan>()})", $"Siram tanaman (Radius: {FarmTileScanner.GetToolRadius<WateringCan>()})")));
        if (_lastFeedDay != today)
            choices.Add(new Response("feed", Core.ModText.Pick("Feed animals & collect eggs/milk", "Urus ternak & ambil telur/susu di Coop/Barn")));
        if (_lastDebrisDay != today)
            choices.Add(new Response("debris", Core.ModText.Pick($"Clear weeds, twigs & stones (Radius: {FarmTileScanner.GetToolRadius<Axe>()})", $"Bersihkan batu, ranting & rumput (Radius: {FarmTileScanner.GetToolRadius<Axe>()})")));

        choices.Add(new Response("back", Core.ModText.Pick("< Back", "< Kembali")));

        string header = Core.ModText.Pick("Choose a farm chore for Lily:", "Pilih tugas kebun untuk Lily:");
        Game1.currentLocation.createQuestionDialogue(header, choices.ToArray(), (_, ans) =>
        {
            switch (ans)
            {
                case "all": StartJob(lily, FarmJobType.AllChores, today); break;
                case "harvest": StartJob(lily, FarmJobType.HarvestOnly, today); break;
                case "plant": RequestPlantSeeds(lily, today); break;
                case "water": StartJob(lily, FarmJobType.Watering, today); break;
                case "feed": StartJob(lily, FarmJobType.FeedAnimals, today); break;
                case "debris": StartJob(lily, FarmJobType.Debris, today); break;
                case "back": DelayedAction.functionAfterDelay(() => TryOpenHelpMenu(lily, saveData, null, fallbackChat, onOpenJournalErrand, onOpenRingMenu), 1); break;
            }
        });
    }

    private void OpenErrandsSubmenu(NPC lily, RomanceSaveData saveData, int today, Action? onOpenJournalErrand, Action? onOpenRingMenu, Action fallbackChat)
    {
        if (Game1.currentLocation == null)
            return;

        string seasonLabel = FarmTileScanner.GetSeasonLabel(Game1.season);
        List<Response> choices = new()
        {
            new Response("shop_pierre", Core.ModText.Pick($"Buy {seasonLabel} seeds at Pierre's", $"Belanja bibit musim {seasonLabel} ke toko Pierre"))
        };

        if (_lastFishDay != today)
            choices.Add(new Response("fish", Core.ModText.Pick("Go fishing & bring catch", "Mancing ikan & lapor hasil")));
        if (onOpenJournalErrand != null)
            choices.Add(new Response("journal_help", Core.ModText.Pick("Help with a Journal Quest", "Bantu Misi Jurnal")));

        choices.Add(new Response("journal", Core.ModText.Pick("Check active Journal / Quests", "Cek progres Jurnal / Quest aktif")));
        choices.Add(new Response("back", Core.ModText.Pick("< Back", "< Kembali")));

        string header = Core.ModText.Pick("Choose an errand or quest for Lily:", "Pilih tugas luar atau misi jurnal:");
        Game1.currentLocation.createQuestionDialogue(header, choices.ToArray(), (_, ans) =>
        {
            switch (ans)
            {
                case "shop_pierre": DelayedAction.functionAfterDelay(() => _pierreShop.OpenShoppingDialogue(lily), 1); break;
                case "fish": DelayedAction.functionAfterDelay(() => _fishingTrip.OpenLocationMenu(lily), 1); break;
                case "journal_help": DelayedAction.functionAfterDelay(() => onOpenJournalErrand?.Invoke(), 1); break;
                case "journal": ReportActiveJournalQuests(lily); break;
                case "back": DelayedAction.functionAfterDelay(() => TryOpenHelpMenu(lily, saveData, null, fallbackChat, onOpenJournalErrand, onOpenRingMenu), 1); break;
            }
        });
    }

    private void RequestPlantSeeds(NPC lily, int today)
    {
        Farm farm = Game1.getFarm();
        bool hasSeeds = GuildBagService.HasSeedForSeason(Game1.season);
        bool hasEmptySoil = FarmTileScanner.CountEmptyHoedDirt(farm) > 0;

        if (hasSeeds && hasEmptySoil)
        {
            OpenPlantAreaSelector(lily, today);
            return;
        }

        string seasonName = FarmTileScanner.GetSeasonLabel(Game1.season);
        string prompt = (!hasSeeds && !hasEmptySoil)
            ? $"Master, bibit musim {seasonName} masih 0 dan belum ada tanah yang dicangkul. Biar aku bukakan katalog bibit dan tunggu kamu macul ya? (30 detik)"
            : !hasSeeds
                ? $"Master, bibit musim {seasonName} masih 0. Mau aku belikan ke toko Pierre atau bukakan katalog bibit?"
                : "Master, area lahan penuh atau belum ada tanah yang dicangkul. Mau macul beberapa petak dulu? (30 detik)";

        var responses = new List<Response>();
        if (!hasSeeds)
        {
            responses.Add(new Response("pierre", "Belikan ke toko Tuan Pierre"));
            responses.Add(new Response("yes", "Bukakan katalog bibit (30 detik)"));
        }
        else
        {
            responses.Add(new Response("yes", "Ya, aku cangkul dulu (30 detik)"));
        }
        responses.Add(new Response("no", "Tidak jadi"));

        Game1.currentLocation.createQuestionDialogue(prompt, responses.ToArray(), (_, answer) =>
        {
            if (answer == "pierre")
            {
                DelayedAction.functionAfterDelay(() => _pierreShop.OpenShoppingDialogue(lily), 1);
            }
            else if (answer == "yes")
            {
                _followService.StopFollowing(lily, showMessage: false);
                _waitingForPlantPrep = true;
                _prepTimeoutTicks = 1800;
                lily.Halt();

                if (!hasSeeds)
                {
                    LilyFinder.ShowBubble(lily, $"Ini katalog bibit {seasonName}, Master~");
                    _cjbCatalog.OpenDelayedWithSeedFilter(seasonName);
                }
                else
                {
                    LilyFinder.ShowBubble(lily, "Aku tunggu kamu macul 30 detik ya~");
                    Game1.addHUDMessage(new HUDMessage("Silakan cangkul tanah di Farm dalam 30 detik agar Lily bisa mulai menanam!", HUDMessage.newQuest_type));
                }
            }
            else
            {
                CancelToRandomWander(lily, "Oke Master~");
            }
        });
    }

    private void OpenPlantAreaSelector(NPC lily, int today)
    {
        if (Game1.currentLocation is not Farm)
        {
            StartJob(lily, FarmJobType.PlantSeeds, today);
            return;
        }

        Game1.activeClickableMenu = new PlantAreaSelectorMenu(
            radius: FarmTileScanner.GetToolRadius<Hoe>(),
            onAreaSelected: chosenCenter =>
            {
                _designatedPlantCenter = chosenCenter;
                StartJob(lily, FarmJobType.PlantSeeds, today);
            },
            onCancelled: () => CancelToRandomWander(lily, "Oke Master~")
        );
    }

    private void CancelToRandomWander(NPC lily, string message)
    {
        ResetForNewDay();
        lily.controller = null;
        lily.Halt();
        LilyFinder.ShowBubble(lily, message);
    }

    private void StartJob(NPC lily, FarmJobType job, int today)
    {
        if (Core.CompanionVitalsService.IsExhausted)
        {
            LilyFinder.Say(lily, "Maaf Master, staminaku sedang habis... boleh beri aku makanan atau biarkan aku istirahat sebentar di rumah dulu?$6");
            return;
        }

        _followService.StopFollowing(lily, showMessage: false);

        Farm farm = Game1.getFarm();
        if (lily.currentLocation != farm)
        {
            Point door = farm.GetMainFarmHouseEntry();
            Game1.warpCharacter(lily, "Farm", new Vector2(door.X, door.Y + 2));
            lily.Position = new Vector2(door.X * Game1.tileSize, (door.Y + 2) * Game1.tileSize);
        }

        lily.controller = null;
        lily.Halt();
        lily.farmerPassesThrough = true;

        _waitingForPlantPrep = false;
        _prepTimeoutTicks = 0;
        _activeJob = job;
        _workEndTimeOfDay = Utility.ModifyTime(Game1.timeOfDay, Math.Max(20, _config.FarmWorkDurationInGameMinutes));
        _currentTargetTile = null;
        _workCooldownTicks = 0;
        _fishWaitTicks = 0;
        _stuckTicks = 0;
        _lastPosition = lily.Position;
        _executor.ResetStats();

        if (job == FarmJobType.AllChores) _lastAllDay = today;
        else if (job == FarmJobType.HarvestOnly) _lastHarvestDay = today;
        else if (job == FarmJobType.Watering) _lastWaterDay = today;
        else if (job == FarmJobType.FeedAnimals) _lastFeedDay = today;
        else if (job == FarmJobType.Debris) _lastDebrisDay = today;
        else if (job == FarmJobType.Fishing) _lastFishDay = today;

        lily.doEmote(Character.happyEmote);
        LilyFinder.ShowBubble(lily, "Serahkan padaku, Master~");
    }

    public void OnUpdateTicked()
    {
        if (!Context.IsWorldReady || Game1.eventUp)
            return;

        _pierreShop.Update();
        if (_pierreShop.IsShopping)
            return;

        _fishingTrip.Update();
        if (_fishingTrip.IsFishing)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null)
        {
            ResetForNewDay();
            return;
        }

        if (_waitingForPlantPrep)
        {
            TickPlantPrep(lily);
            return;
        }

        if (_activeJob == FarmJobType.None || Game1.activeClickableMenu != null)
            return;

        if (lily.currentLocation is not Farm activeFarm)
        {
            ResetForNewDay();
            return;
        }

        lily.farmerPassesThrough = true;

        if (_workCooldownTicks > 0)
        {
            _workCooldownTicks--;
            return;
        }

        if (_activeJob == FarmJobType.Fishing)
        {
            TickFishingJob(lily, activeFarm);
            return;
        }

        if (_activeJob == FarmJobType.FeedAnimals)
        {
            _executor.ProcessAllAnimalHouses(activeFarm);
            FinishActiveJob(lily);
            return;
        }

        if (Game1.timeOfDay >= _workEndTimeOfDay)
        {
            FinishActiveJob(lily);
            return;
        }

        if (_activeJob == FarmJobType.AllChores && _executor.TotalAnimalsFed == 0 && FarmWorkExecutor.HasUnfedAnimalsOrTroughs(activeFarm))
            _executor.ProcessAllAnimalHouses(activeFarm);

        if (!_currentTargetTile.HasValue)
        {
            _currentTargetTile = FindNextTargetForJob(activeFarm, lily.Tile);
            if (!_currentTargetTile.HasValue)
            {
                FinishActiveJob(lily);
                return;
            }

            Point dest = new((int)_currentTargetTile.Value.X, (int)_currentTargetTile.Value.Y);
            MapTileHelper.TryStartStrictPath(lily, activeFarm, dest, 2);
        }

        Vector2 targetPixel = _currentTargetTile.Value * Game1.tileSize;
        float dist = Vector2.Distance(lily.Position, targetPixel);

        if (dist <= Game1.tileSize * 1.6f)
        {
            lily.controller = null;
            lily.Halt();
            ExecuteWorkAtTile(lily, activeFarm, _currentTargetTile.Value);
            _currentTargetTile = null;
            _workCooldownTicks = 28;
            _stuckTicks = 0;
            return;
        }

        if (lily.controller == null)
        {
            Point dest = new((int)_currentTargetTile.Value.X, (int)_currentTargetTile.Value.Y);
            Point safeWalkTile = MapTileHelper.FindSafeTileNear(activeFarm, dest, 2);
            Vector2 safePixel = new(safeWalkTile.X * Game1.tileSize, safeWalkTile.Y * Game1.tileSize);
            MovementHelper.TryStepToward(lily, safePixel, 3.2f);
        }

        if (Vector2.Distance(lily.Position, _lastPosition) < 0.5f)
        {
            _stuckTicks++;
            if (_stuckTicks > 60)
            {
                lily.controller = null;
                ExecuteWorkAtTile(lily, activeFarm, _currentTargetTile.Value);
                _currentTargetTile = null;
                _stuckTicks = 0;
            }
        }
        else
        {
            _stuckTicks = 0;
            _lastPosition = lily.Position;
        }
    }

    private void TickPlantPrep(NPC lily)
    {
        Farm farm = Game1.getFarm();
        bool hasSeeds = GuildBagService.HasSeedForSeason(Game1.season);
        bool hasEmptySoil = FarmTileScanner.CountEmptyHoedDirt(farm) > 0;

        if (hasSeeds && hasEmptySoil)
        {
            if (Game1.activeClickableMenu != null)
                Game1.exitActiveMenu();

            Game1.addHUDMessage(new HUDMessage("Bibit & lahan siap! Pilih area tanam di kebun~", HUDMessage.newQuest_type));
            _waitingForPlantPrep = false;
            _prepTimeoutTicks = 0;
            OpenPlantAreaSelector(lily, Game1.Date.TotalDays);
            return;
        }

        _prepTimeoutTicks--;
        if (_prepTimeoutTicks <= 0)
        {
            if (Game1.activeClickableMenu != null)
                Game1.exitActiveMenu();

            Game1.addHUDMessage(new HUDMessage("Waktu tunggu 30 detik habis (syarat bibit & lahan belum lengkap).", HUDMessage.error_type));
            CancelToRandomWander(lily, "Oke Master~");
        }
    }

    private Vector2? FindNextTargetForJob(Farm farm, Vector2 from) => _activeJob switch
    {
        FarmJobType.HarvestOnly => FarmTileScanner.FindNearestHarvestable(farm, from),
        FarmJobType.PlantSeeds => !GuildBagService.HasSeedForSeason(Game1.season)
            ? null
            : _designatedPlantCenter.HasValue
                ? FarmTileScanner.FindEmptySoilInArea(farm, _designatedPlantCenter.Value, FarmTileScanner.GetToolRadius<Hoe>())
                : FarmTileScanner.FindNearestEmptyHoedDirt(farm, from),
        FarmJobType.Watering => FarmTileScanner.FindNearestUnwateredCrop(farm, from),
        FarmJobType.Debris => FarmTileScanner.FindNearestDebris(farm, from),
        FarmJobType.AllChores => FarmTileScanner.FindNearestHarvestable(farm, from)
            ?? (GuildBagService.HasSeedForSeason(Game1.season) ? FarmTileScanner.FindNearestEmptyHoedDirt(farm, from) : null)
            ?? FarmTileScanner.FindNearestUnwateredCrop(farm, from)
            ?? FarmTileScanner.FindNearestDebris(farm, from),
        _ => null
    };

    private void ExecuteWorkAtTile(NPC lily, Farm farm, Vector2 center)
    {
        CompanionMagicAnimator.TriggerMagicCast(_helper, lily, farm, center, durationTicks: 28);

        if (_activeJob == FarmJobType.HarvestOnly)
            _executor.SweepHarvestRadius(farm, center, FarmTileScanner.GetToolRadius<Hoe>());
        else if (_activeJob == FarmJobType.PlantSeeds)
        {
            _executor.SweepPlantRadius(farm, _designatedPlantCenter ?? center, FarmTileScanner.GetToolRadius<Hoe>());
            _designatedPlantCenter = null;
        }
        else if (_activeJob == FarmJobType.Watering)
            _executor.SweepWaterRadius(farm, center, FarmTileScanner.GetToolRadius<WateringCan>());
        else if (_activeJob == FarmJobType.Debris)
            _executor.SweepDebrisRadius(farm, center, FarmTileScanner.GetToolRadius<Axe>());
        else if (_activeJob == FarmJobType.AllChores)
        {
            _executor.SweepHarvestRadius(farm, center, FarmTileScanner.GetToolRadius<Hoe>());
            _executor.SweepPlantRadius(farm, center, FarmTileScanner.GetToolRadius<Hoe>());
            _executor.SweepWaterRadius(farm, center, FarmTileScanner.GetToolRadius<WateringCan>());
            _executor.SweepDebrisRadius(farm, center, FarmTileScanner.GetToolRadius<Axe>());
        }
    }

    private void TickFishingJob(NPC lily, Farm farm)
    {
        if (!_currentTargetTile.HasValue)
        {
            _currentTargetTile = FarmTileScanner.FindReachableWaterEdge(farm, lily);
            if (!_currentTargetTile.HasValue)
            {
                GiveCaughtFishAndReport(lily);
                _activeJob = FarmJobType.None;
                return;
            }

            Point dest = new((int)_currentTargetTile.Value.X, (int)_currentTargetTile.Value.Y);
            if (!MapTileHelper.TryStartStrictPath(lily, farm, dest, 2))
            {
                _currentTargetTile = null;
                GiveCaughtFishAndReport(lily);
                _activeJob = FarmJobType.None;
                return;
            }
        }

        if (_fishWaitTicks > 0)
        {
            _fishWaitTicks--;
            if (_fishWaitTicks == 0)
            {
                GiveCaughtFishAndReport(lily);
                _activeJob = FarmJobType.None;
                _currentTargetTile = null;
            }
            return;
        }

        Point currentTile = lily.TilePoint;
        Point goalTile = new((int)_currentTargetTile.Value.X, (int)_currentTargetTile.Value.Y);
        if (Vector2.Distance(new Vector2(currentTile.X, currentTile.Y), new Vector2(goalTile.X, goalTile.Y)) <= 1.2f)
        {
            lily.controller = null;
            lily.Halt();
            Point p = lily.TilePoint;
            if (farm.isWaterTile(p.X, p.Y + 1)) lily.faceDirection(2);
            else if (farm.isWaterTile(p.X, p.Y - 1)) lily.faceDirection(0);
            else if (farm.isWaterTile(p.X + 1, p.Y)) lily.faceDirection(1);
            else if (farm.isWaterTile(p.X - 1, p.Y)) lily.faceDirection(3);

            Game1.playSound("cast");
            Core.CompanionHeldToolRenderer.ShowTool("(T)IridiumRod", 150, swing: false);
            LilyFinder.ShowBubble(lily, "Memancing~");
            _fishWaitTicks = 150;
            _stuckTicks = 0;
        }
    }

    private void FinishActiveJob(NPC lily)
    {
        FarmJobType finished = _activeJob;
        _activeJob = FarmJobType.None;
        _currentTargetTile = null;
        _designatedPlantCenter = null;
        lily.controller = null;
        lily.Halt();
        lily.jump();
        lily.doEmote(Character.happyEmote);

        _executor.DepositDebrisRewardsAndSyncQuests();

        // Kumpulkan HANYA item yang dihasilkan oleh tugas spesifik yang baru dikerjakan (tidak menguras seluruh isi Tas Lily)
        List<Item> sessionResults = new();
        if (finished == FarmJobType.HarvestOnly)
        {
            sessionResults.AddRange(_executor.SessionHarvestItems);
        }
        else if (finished == FarmJobType.FeedAnimals)
        {
            sessionResults.AddRange(_executor.SessionAnimalItems);
        }
        else if (finished == FarmJobType.Debris)
        {
            sessionResults.AddRange(_executor.SessionDebrisItems);
        }
        else if (finished == FarmJobType.AllChores)
        {
            sessionResults.AddRange(_executor.SessionHarvestItems);
            sessionResults.AddRange(_executor.SessionAnimalItems);
            sessionResults.AddRange(_executor.SessionDebrisItems);
        }

        if (sessionResults.Count > 0)
        {
            string reportDialogue = finished switch
            {
                FarmJobType.HarvestOnly => ModText.Pick(
                    $"Master, I finished harvesting! Here are the {_executor.TotalHarvested} crop(s) I just picked~$2",
                    $"Master, tugas panennya sudah selesai! Ini {_executor.TotalHarvested} hasil panen yang baru kupetik~$2"
                ),
                FarmJobType.FeedAnimals => ModText.Pick(
                    "Master, I fed & petted all the animals and collected their eggs, milk, and produce for you~$2",
                    "Master, semua ternak sudah kuberi makan & elus, dan ini telur, susu, serta hasil ternaknya~$2"
                ),
                FarmJobType.Debris => ModText.Pick(
                    $"Master, I cleared the yard! Here are the wood ({_executor.WoodEarned}), stone ({_executor.StoneEarned}), and fiber ({_executor.FiberEarned}) I gathered~$2",
                    $"Master, lahan sudah kubersihkan! Ini kayu ({_executor.WoodEarned}), batu ({_executor.StoneEarned}), dan fiber ({_executor.FiberEarned}) yang terkumpul~$2"
                ),
                _ => ModText.Pick(
                    "Master, all farm & animal chores are done! Here are the items I collected from this session~$2",
                    "Master, semua tugas kebun & ternak sudah selesai! Ini hasil panen dan ternak dari tugas barusan~$2"
                )
            };

            string popupTitle = finished switch
            {
                FarmJobType.HarvestOnly => ModText.Pick("Lily's Harvest Results", "Hasil Panen Lily"),
                FarmJobType.FeedAnimals => ModText.Pick("Lily's Animal Produce", "Hasil Ternak Lily"),
                FarmJobType.Debris => ModText.Pick("Lily's Cleared Materials", "Hasil Bersih Lahan Lily"),
                _ => ModText.Pick("Lily's Farm Results", "Hasil Tugas Kebun Lily")
            };

            MasterFinderService.SeekMasterAndDeliver(
                lily,
                reportDialogue,
                () => _guildBag.OpenDeliveryApprovalMenu(popupTitle, sessionResults)
            );
            return;
        }

        string summary = finished switch
        {
            FarmJobType.HarvestOnly => ModText.Pick($"{lily.displayName} checked the farm—no ripe crops were ready to harvest.", $"{lily.displayName} mengecek kebun—belum ada tanaman yang siap dipanen."),
            FarmJobType.PlantSeeds => $"{lily.displayName} selesai menanam {_executor.TotalPlanted} bibit musim {FarmTileScanner.GetSeasonLabel(Game1.season)}!",
            FarmJobType.Watering => $"{lily.displayName} selesai menyiram {_executor.TotalWatered} tanaman!",
            FarmJobType.FeedAnimals => $"{lily.displayName} selesai memberi makan & mengelus {_executor.TotalAnimalsFed} ternak!",
            FarmJobType.Debris => $"{lily.displayName} selesai membersihkan lahan kebun!",
            _ => $"{lily.displayName} selesai membantu pekerjaan kebun!"
        };

        Core.CompanionHudRenderer.Notify(summary);
    }

    private void GiveCaughtFishAndReport(NPC lily)
    {
        List<Item> caughtFish = _executor.CatchSeasonalFishItems();
        List<string> caughtNames = new();
        foreach (Item f in caughtFish)
            caughtNames.Add(f.DisplayName);

        Game1.playSound("pullItemFromWater");
        lily.jump();
        lily.doEmote(Character.heartEmote);

        string fishDialogue = $"Master, aku sudah selesai memancing! Aku dapat {string.Join(", ", caughtNames)}, ini ikannya~$6";
        string popupTitle = ModText.Pick("Lily's Fishing Catch", "Hasil Mancing Lily");
        MasterFinderService.SeekMasterAndDeliver(
            lily,
            fishDialogue,
            () => _guildBag.OpenDeliveryApprovalMenu(popupTitle, caughtFish)
        );
    }

    private static void ReportActiveJournalQuests(NPC lily)
    {
        if (Game1.player?.questLog == null || Game1.player.questLog.Count == 0)
        {
            LilyFinder.Say(lily, "Jurnal tugasmu saat ini sedang kosong, Master.$1");
            return;
        }

        List<string> activeTitles = new();
        foreach (Quest q in Game1.player.questLog)
        {
            if (!q.completed.Value)
                activeTitles.Add(q.questTitle);
        }

        if (activeTitles.Count == 0)
            LilyFinder.Say(lily, "Semua tugas di jurnalmu sudah selesai, Master!$2");
        else
            LilyFinder.Say(lily, $"Tugas jurnal aktif saat ini: {string.Join(", ", activeTitles)}.$7");
    }
}