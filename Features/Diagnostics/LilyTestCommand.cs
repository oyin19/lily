using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.Appearance;
using LilyYourFarmmatePlus.Features.FollowPlayer;
using LilyYourFarmmatePlus.Features.Story;
using StardewModdingAPI;
using StardewValley;

namespace LilyYourFarmmatePlus.Features.Diagnostics;

public sealed class LilyTestCommand
{
    private readonly IMonitor _monitor;
    private readonly ITranslationHelper _i18n;
    private readonly CompanionSpawner _spawner;
    private readonly ModularAppearanceService _appearanceService;
    private readonly FollowPlayerService _followService;
    private readonly MinesProgressionService _minesService;
    private readonly RiddleNoteService _riddleNoteService;
    private readonly StoryQuestService _storyService;
    private readonly Func<RomanceSaveData> _getSaveData;
    private readonly Action _saveCallback;

    public LilyTestCommand(
        IMonitor monitor,
        ITranslationHelper i18n,
        CompanionSpawner spawner,
        ModularAppearanceService appearanceService,
        FollowPlayerService followService,
        MinesProgressionService minesService,
        RiddleNoteService riddleNoteService,
        StoryQuestService storyService,
        Func<RomanceSaveData> getSaveData,
        Action saveCallback)
    {
        _monitor = monitor;
        _i18n = i18n;
        _spawner = spawner;
        _appearanceService = appearanceService;
        _followService = followService;
        _minesService = minesService;
        _riddleNoteService = riddleNoteService;
        _storyService = storyService;
        _getSaveData = getSaveData;
        _saveCallback = saveCallback;
    }

    public void Register(ICommandHelper commands)
    {
        commands.Add(
            "lily_test",
            "Preview companion portrait expressions (0-9). Usage: lily_test [index]",
            OnLilyTestCommand
        );

        commands.Add(
            "lily_follow",
            "Toggle companion following the player ON or OFF.",
            OnLilyFollowCommand
        );

        commands.Add(
            "lily_story",
            "Preview story scenes. Usage: lily_story [whisper|cg]",
            OnLilyStoryCommand
        );

        commands.Add(
            "lily_quest",
            "Check or turn in the active care quest. Usage: lily_quest [turnin]",
            OnLilyQuestCommand
        );

        commands.Add(
            "lily_name",
            "Open the Naming Menu to name or rename your companion.",
            OnLilyNameCommand
        );

        commands.Add(
            "lily_spawn",
            "Spawn your standalone companion immediately for testing (optional: maid).",
            OnLilySpawnCommand
        );

        commands.Add(
            "lily_mine",
            "Warp directly into The Mines for story testing. Usage: lily_mine [1|120]",
            OnLilyMineCommand
        );

        commands.Add(
            "lily_outfit",
            "Switch companion modular outfit live. Usage: lily_outfit [resting|maid|magician]",
            OnLilyOutfitCommand
        );

        commands.Add(
            "lily_hair",
            "Change companion hairstyle ID live (0-73). Usage: lily_hair <id>",
            OnLilyHairCommand
        );

        commands.Add(
            "lily_wardrobe",
            "Open the Companion Wardrobe customization window.",
            OnLilyWardrobeCommand
        );

        commands.Add(
            "lily_dwarf",
            "Open the Dwarf 100,000g ransom interaction (after 3-day countdown expires).",
            OnLilyDwarfCommand
        );

        commands.Add(
            "lily_reset",
            "Reset all story flags back to Stage 0 for fresh testing.",
            OnLilyResetCommand
        );

        commands.Add(
            "lily_note",
            "Give and open the Dark Crimson Riddle Scroll.",
            OnLilyNoteCommand
        );
    }

    private void OnLilyNoteCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
            return;

        _riddleNoteService.GiveScrollToPlayer();
        _riddleNoteService.OpenCrimsonNote();
    }

    private void OnLilyDwarfCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
            return;

        RomanceSaveData data = _getSaveData();
        data.CountdownDaysLeft = 0;
        _minesService.TryDwarfRansomInteraction(data, _saveCallback);
    }

    private void OnLilyResetCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
            return;

        RomanceSaveData data = _getSaveData();
        data.StoryStage = 0;
        data.TimelineStep = 0;
        data.ScrollDeliveredByBird = false;
        data.AnonymousMailSent = false;
        data.BusStopKrobusSeen = false;
        data.LakeWizardSeen = false;
        data.MineEntranceSeen = false;
        data.Floor1Heard = false;
        data.Floor4KrobusDone = false;
        data.Floor40Done = false;
        data.TookBribe = false;
        data.Floor60KrobusDone = false;
        data.Floor80Seen = false;
        data.Floor80MarlonDone = false;
        data.Floor81FairyPending = false;
        data.TruthCutsceneSeen = false;
        data.RescueDay = -1;
        data.CountdownDaysLeft = -1;
        data.WasBoughtFromDwarf = false;
        data.ClearedSealFloors.Clear();

        StoryTimeline.ResetRuntimeLock();
        CutsceneSequencer.Clear();
        _saveCallback();
        _monitor.Log("Reset ALL story progression flags & timeline back to Stage 0 (CrowScroll).", LogLevel.Info);
    }

    private void OnLilyWardrobeCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
        {
            _monitor.Log("Load a save first before opening the wardrobe.", LogLevel.Warn);
            return;
        }

        Game1.activeClickableMenu = new WardrobeMenu(_appearanceService, _getSaveData(), _saveCallback);
        _monitor.Log("Opened Companion Wardrobe window.", LogLevel.Info);
    }

    private void OnLilyOutfitCommand(string command, string[] args)
    {
        string name = args.Length > 0 ? args[0].ToLowerInvariant() : "maid";
        CompanionOutfit outfit = name switch
        {
            "resting" => CompanionOutfit.Resting,
            "magician" => CompanionOutfit.Magician,
            _ => CompanionOutfit.Maid
        };

        _appearanceService.ApplyOutfit(outfit);
        _monitor.Log($"Switched companion modular outfit to: {outfit}.", LogLevel.Info);
    }

    private void OnLilyHairCommand(string command, string[] args)
    {
        if (args.Length == 0 || !int.TryParse(args[0], out int hairId) || hairId < 0)
        {
            _monitor.Log("Usage: lily_hair <id> (e.g. lily_hair 18)", LogLevel.Warn);
            return;
        }

        _appearanceService.SetHairStyle(hairId);
        _monitor.Log($"Changed companion hairstyle to ID {hairId}.", LogLevel.Info);
    }

    private void OnLilyMineCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
        {
            _monitor.Log("Load a save first before running lily_mine.", LogLevel.Warn);
            return;
        }

        int floor = 1;
        if (args.Length > 0 && int.TryParse(args[0], out int parsed) && parsed >= 1 && parsed <= 120)
            floor = parsed;

        RomanceSaveData data = _getSaveData();
        data.StoryStage = floor >= 120 ? 1 : 0;
        _saveCallback();

        Game1.enterMine(floor);
        _monitor.Log($"Warped player to Mines Floor {floor} (StoryStage reset to {data.StoryStage}).", LogLevel.Info);
    }

    private void OnLilyNameCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
        {
            _monitor.Log("Load a save first before running lily_name.", LogLevel.Warn);
            return;
        }

        RomanceSaveData data = _getSaveData();
        NPC? npc = _spawner.EnsureSpawned(data, forceSpawn: true);
        if (npc != null)
            _spawner.OpenNamingMenu(npc, data, _saveCallback);
    }

    private void OnLilySpawnCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
        {
            _monitor.Log("Load a save first before running lily_spawn.", LogLevel.Warn);
            return;
        }

        RomanceSaveData data = _getSaveData();
        if (args.Length > 0 && args[0].Equals("maid", StringComparison.OrdinalIgnoreCase) && data.StoryStage < 4)
        {
            data.StoryStage = 4;
            _saveCallback();
        }
        else if (data.StoryStage < 2)
        {
            data.StoryStage = 2;
            _saveCallback();
        }

        NPC? npc = _spawner.EnsureSpawned(data, forceSpawn: true);
        if (npc != null && Game1.player != null)
        {
            Game1.warpCharacter(npc, Game1.player.currentLocation.NameOrUniqueName, Game1.player.Tile);
            _monitor.Log($"Spawned '{npc.displayName}' right next to player (StoryStage={data.StoryStage}).", LogLevel.Info);
        }
    }

    private void OnLilyStoryCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
        {
            _monitor.Log("Load a save first before running lily_story.", LogLevel.Warn);
            return;
        }

        string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "cg";
        if (mode == "whisper")
        {
            _storyService.PlayWhisperIntro();
            _monitor.Log("Playing Mines whisper intro.", LogLevel.Info);
        }
        else
        {
            RomanceSaveData data = _getSaveData();
            if (data.StoryStage < 2)
            {
                data.StoryStage = 2;
                _saveCallback();
            }
            _storyService.PlayMinesRescueCutscene(data);
            _monitor.Log("Playing Floor 120 rescue CG cutscene.", LogLevel.Info);
        }
    }

    private void OnLilyQuestCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
        {
            _monitor.Log("Load a save first before running lily_quest.", LogLevel.Warn);
            return;
        }

        RomanceSaveData data = _getSaveData();
        if (args.Length > 0 && args[0].Equals("turnin", StringComparison.OrdinalIgnoreCase))
        {
            NPC? lily = LilyFinder.FindLily();
            if (lily == null)
            {
                _monitor.Log("Lily NPC was not found.", LogLevel.Warn);
                return;
            }

            bool ok = _storyService.TryTurnInActiveQuest(lily, data, _saveCallback);
            _monitor.Log(ok ? "Quest completed!" : "Missing required items for current quest.", LogLevel.Info);
            return;
        }

        string summary = _storyService.GetActiveQuestSummary(data);
        Game1.addHUDMessage(new HUDMessage(summary, HUDMessage.newQuest_type));
        _monitor.Log($"[StoryStage={data.StoryStage}] {summary}", LogLevel.Info);
    }

    private void OnLilyFollowCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
        {
            _monitor.Log("Load a save first before running lily_follow.", LogLevel.Warn);
            return;
        }

        NPC? lily = LilyFinder.FindLily();
        if (lily == null)
        {
            _monitor.Log("Lily NPC was not found in the world.", LogLevel.Warn);
            return;
        }

        bool nowFollowing = _followService.ToggleFollow(lily);
        _monitor.Log($"Lily follow mode: {(nowFollowing ? "ON" : "OFF")}.", LogLevel.Info);
    }

    private void OnLilyTestCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
        {
            _monitor.Log("Load a save first before running lily_test.", LogLevel.Warn);
            return;
        }

        NPC? lily = LilyFinder.FindLily();
        if (lily == null)
        {
            _monitor.Log("Lily NPC was not found in the world.", LogLevel.Warn);
            return;
        }

        if (args.Length == 0)
        {
            string showcase =
                $"{_i18n.Get("test.expr.6")}$6#$" +
                $"b#{_i18n.Get("test.expr.7")}$7#$" +
                $"b#{_i18n.Get("test.expr.8")}$8#$" +
                $"b#{_i18n.Get("test.expr.9")}$9";

            LilyFinder.Say(lily, showcase);
            _monitor.Log("Showing Lily portrait showcase ($6-$9).", LogLevel.Info);
            return;
        }

        if (!int.TryParse(args[0], out int index) || index < 0 || index > 9)
        {
            _monitor.Log("Usage: lily_test [0-9]", LogLevel.Warn);
            return;
        }

        string key = $"test.expr.{index}";
        Translation translated = _i18n.Get(key);
        string line = translated.HasValue()
            ? translated.ToString()
            : $"Master, ini tes ekspresi portrait nomor {index}!";

        LilyFinder.Say(lily, $"{line}${index}");
        _monitor.Log($"Showing Lily portrait expression ${index}.", LogLevel.Info);
    }
}
