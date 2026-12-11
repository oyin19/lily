using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.Recovery;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Quests;

namespace LilyYourFarmmatePlus.Features.Story;

public sealed class StoryQuestService
{
    private readonly IModHelper _helper;
    private readonly ITranslationHelper _i18n;
    private readonly CompanionSpawner _spawner;
    private readonly CarryHomeService _carryHomeService;
    private Texture2D? _floor120CrossTex;
    private int _floor120SoundTick;

    public StoryQuestService(IModHelper helper, CompanionSpawner spawner, CarryHomeService carryHomeService)
    {
        _helper = helper;
        _i18n = helper.Translation;
        _spawner = spawner;
        _carryHomeService = carryHomeService;
    }

    public void OnPlayerWarped(GameLocation newLocation, RomanceSaveData saveData, Action saveCallback)
    {
        if (newLocation is not MineShaft mine)
            return;

        if (saveData.CountdownDaysLeft == 0)
            return;

        if (saveData.StoryStage <= 1 && mine.mineLevel >= 120)
        {
            NPC? npc = _spawner.EnsureSpawned(saveData, forceSpawn: true);
            if (npc != null)
            {
                string mageSprite = _helper.ModContent.GetInternalAssetName("assets/lily_magician_overworld.png").Name;
                npc.Sprite = new AnimatedSprite(mageSprite, 0, 16, 32);

                npc.currentLocation?.characters.Remove(npc);
                npc.currentLocation = mine;
                Point safeSpot = MapTileHelper.FindSafeTileNear(mine, new Point(10, 6), 2);
                Vector2 spot = new(safeSpot.X, safeSpot.Y);
                npc.Position = spot * Game1.tileSize;
                if (!mine.characters.Contains(npc))
                    mine.addCharacter(npc);

                npc.controller = null;
                npc.Halt();
                npc.FacingDirection = 2;
                npc.IsInvisible = true;
                LilyFinder.ShowBubble(npc, _i18n.Get("carry.whisper.1"));
            }
        }
    }

    public void OnRenderedWorld(SpriteBatch b, RomanceSaveData saveData)
    {
        if (saveData.StoryStage > 1 || Game1.currentLocation is not MineShaft mine || mine.mineLevel < 120)
            return;

        NPC? npc = LilyFinder.FindLily();
        if (npc == null || npc.currentLocation != mine)
            return;

        _floor120CrossTex ??= _helper.ModContent.Load<Texture2D>("assets/lily_floor120_cross.png");

        int frame = (int)(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 320.0) % 5;
        Rectangle srcRect = new((frame % 3) * 64, (frame / 3) * 96, 64, 96);

        Vector2 screenPos = Game1.GlobalToLocal(Game1.viewport, npc.Position + new Vector2(-32, -128));
        float depth = Math.Max(0f, (npc.StandingPixel.Y + 4) / 10000f);
        b.Draw(_floor120CrossTex, screenPos, srcRect, Color.White, 0f, Vector2.Zero, 2f, SpriteEffects.None, depth);
    }

    public void OnOneSecondTick(RomanceSaveData saveData)
    {
        if (saveData.StoryStage > 1 || Game1.currentLocation is not MineShaft mine || mine.mineLevel < 120)
            return;

        _floor120SoundTick++;
        if (_floor120SoundTick % 4 == 1)
        {
            Game1.playSound("cavedrip");
        }
        else if (_floor120SoundTick % 5 == 0)
        {
            Game1.playSound("thunder_small");
            Game1.flashAlpha = 0.55f;
            NPC? lily = LilyFinder.FindLily();
            if (lily != null && lily.currentLocation == mine)
                MinesProgressionService.PlayWizardTeleportEffect(mine, lily.Position);
        }
    }

    public void UpdateLiveQuestProgress(RomanceSaveData saveData)
    {
        if (saveData.StoryStage < 2 || saveData.StoryStage > 6)
            return;

        Farmer p = Game1.player;
        int questNum = saveData.StoryStage - 1;
        string questId = MinesProgressionService.MainStoryQuestId;
        string shortTitle = _i18n.Get($"journal.q{questNum}.title");
        string descText = _i18n.Get($"journal.q{questNum}.desc");

        string progressText = saveData.StoryStage switch
        {
            2 => $"Fiber: {Math.Min(5, p.Items.CountId("(O)771"))}/5 | Cave Carrot: {Math.Min(3, p.Items.CountId("(O)78"))}/3 | Maple Syrup: {Math.Min(1, p.Items.CountId("(O)724"))}/1",
            3 => $"Life Elixir: {Math.Min(1, p.Items.CountId("(O)773"))}/1 | Coffee: {Math.Min(1, p.Items.CountId("(O)395"))}/1",
            4 => $"Cloth: {Math.Min(2, p.Items.CountId("(O)428"))}/2 | Void Essence: {Math.Min(1, p.Items.CountId("(O)769"))}/1 | Quartz: {Math.Min(1, p.Items.CountId("(O)80"))}/1",
            5 => $"Solar Essence: {Math.Min(5, p.Items.CountId("(O)768"))}/5 | Void Essence: {Math.Min(5, p.Items.CountId("(O)769"))}/5 | Frozen Tear: {Math.Min(1, p.Items.CountId("(O)84"))}/1",
            6 => $"Chocolate/Pink Cake: {Math.Min(1, p.Items.CountId("(O)220") + p.Items.CountId("(O)221"))}/1 | Diamond: {Math.Min(1, p.Items.CountId("(O)72"))}/1",
            _ => ""
        };

        Quest? active = p.questLog.FirstOrDefault(q => q.id.Value == questId);
        if (active == null)
        {
            MinesProgressionService.AddOrReplaceJournalQuest(questId, shortTitle, descText);
            active = p.questLog.FirstOrDefault(q => q.id.Value == questId);
        }

        if (active != null)
        {
            if (active.questTitle != shortTitle)
                active.questTitle = shortTitle;
            if (active.questDescription != descText)
                active.questDescription = descText;
            if (active.currentObjective != progressText)
                active.currentObjective = progressText;
        }
    }

    public bool TryInteractInMines120(NPC npc, RomanceSaveData saveData, Action saveCallback)
    {
        if (saveData.StoryStage > 1 || npc.currentLocation is not MineShaft mine || mine.mineLevel < 120)
            return false;

        npc.IsInvisible = false;
        saveData.StoryStage = 2;
        saveCallback();
        PlayMinesRescueCutscene(saveData);
        return true;
    }

    public void PlayWhisperIntro()
    {
        Game1.playSound("coldSpell");
        string whisper = _i18n.Get("story.whisper.lines");
        Game1.drawObjectDialogue(whisper);
    }

    public void PlayMinesRescueCutscene(RomanceSaveData saveData)
    {
        Game1.playSound("thunder");
        string fullNarration =
            $"{_i18n.Get("story.rescue.1")}#" +
            $"{_i18n.Get("story.rescue.2")}#" +
            $"{_i18n.Get("story.rescue.3")}";

        Game1.drawObjectDialogue(fullNarration);
        Game1.afterDialogues = () =>
        {
            NPC? npc = _spawner.EnsureSpawned(saveData, forceSpawn: true);
            if (npc != null)
                _carryHomeService.StartCarryHome(npc);
        };
    }

    public string GetActiveQuestSummary(RomanceSaveData saveData)
    {
        return saveData.StoryStage switch
        {
            0 => _i18n.Get("quest.stage.0"),
            1 => _i18n.Get("quest.stage.1"),
            2 => _i18n.Get("quest.1.desc"),
            3 => _i18n.Get("quest.2.desc"),
            4 => _i18n.Get("quest.3.desc"),
            5 => _i18n.Get("quest.4.desc"),
            6 => _i18n.Get("quest.5.desc"),
            _ => _i18n.Get("quest.all-done")
        };
    }

    public bool TryTurnInActiveQuest(NPC lily, RomanceSaveData saveData, Action saveCallback)
    {
        Farmer player = Game1.player;

        switch (saveData.StoryStage)
        {
            case 2:
                if (!HasItems(player, ("(O)771", 5), ("(O)78", 3), ("(O)724", 1)))
                    return false;
                ConsumeItems(player, ("(O)771", 5), ("(O)78", 3), ("(O)724", 1));
                saveData.StoryStage = 3;
                CompanionVitalsService.CurrentHp = 10f;
                CompanionVitalsService.CurrentStamina = 10f;
                MinesProgressionService.AddOrReplaceJournalQuest(MinesProgressionService.MainStoryQuestId, _i18n.Get("journal.q2.title"), _i18n.Get("journal.q2.desc"));

                LilyFinder.AddFriendshipPoints(lily, 150);
                saveCallback();
                Game1.playSound("reward");
                lily.faceGeneralDirection(Game1.player.Position);
                lily.doEmote(Character.heartEmote);
                if (lily.currentLocation != null)
                    MinesProgressionService.PlayWizardTeleportEffect(lily.currentLocation, lily.Position);

                string askNameDialogue = $"{_i18n.Get("quest.1.complete")}#Silahkan namaiku Master ?$2";
                LilyFinder.Say(lily, askNameDialogue);
                Game1.addHUDMessage(new HUDMessage(_i18n.Get("quest.2.started"), HUDMessage.newQuest_type));

                Game1.afterDialogues = () =>
                {
                    if (string.IsNullOrWhiteSpace(saveData.CustomName))
                        _spawner.OpenNamingMenu(lily, saveData, saveCallback);
                };
                return true;

            case 3:
                if (!HasItems(player, ("(O)773", 1), ("(O)395", 1)))
                    return false;
                ConsumeItems(player, ("(O)773", 1), ("(O)395", 1));
                saveData.StoryStage = 4;
                CompanionVitalsService.CurrentHp = Math.Max(CompanionVitalsService.CurrentHp, 50f);
                CompanionVitalsService.CurrentStamina = Math.Max(CompanionVitalsService.CurrentStamina, 50f);
                _spawner.ApplyAppearance(lily, saveData);
                MinesProgressionService.AddOrReplaceJournalQuest(MinesProgressionService.MainStoryQuestId, _i18n.Get("journal.q3.title"), _i18n.Get("journal.q3.desc"));
                CompleteQuestFeedback(lily, "quest.2.complete", "$6", "quest.3.started", 200, saveCallback);
                return true;

            case 4:
                if (!HasItems(player, ("(O)428", 2), ("(O)769", 1), ("(O)80", 1)))
                    return false;
                ConsumeItems(player, ("(O)428", 2), ("(O)769", 1), ("(O)80", 1));
                saveData.StoryStage = 5;
                CompanionVitalsService.CurrentHp = Math.Max(CompanionVitalsService.CurrentHp, 75f);
                CompanionVitalsService.CurrentStamina = Math.Max(CompanionVitalsService.CurrentStamina, 75f);
                _spawner.ApplyAppearance(lily, saveData);
                MinesProgressionService.AddOrReplaceJournalQuest(MinesProgressionService.MainStoryQuestId, _i18n.Get("journal.q4.title"), _i18n.Get("journal.q4.desc"));
                CompleteQuestFeedback(lily, "quest.3.complete", "$7", "quest.4.started", 250, saveCallback);
                return true;

            case 5:
                if (!HasItems(player, ("(O)768", 5), ("(O)769", 5), ("(O)84", 1)))
                    return false;
                ConsumeItems(player, ("(O)768", 5), ("(O)769", 5), ("(O)84", 1));
                saveData.StoryStage = 6;
                CompanionVitalsService.CurrentHp = Math.Max(CompanionVitalsService.CurrentHp, 90f);
                CompanionVitalsService.CurrentStamina = Math.Max(CompanionVitalsService.CurrentStamina, 90f);
                MinesProgressionService.AddOrReplaceJournalQuest(MinesProgressionService.MainStoryQuestId, _i18n.Get("journal.q5.title"), _i18n.Get("journal.q5.desc"));
                CompleteQuestFeedback(lily, "quest.4.complete", "$6", "quest.5.started", 300, saveCallback);
                return true;

            case 6:
                string? cakeId = player.Items.CountId("(O)220") >= 1 ? "(O)220"
                    : player.Items.CountId("(O)221") >= 1 ? "(O)221" : null;
                if (cakeId == null || !HasItems(player, ("(O)72", 1)))
                    return false;
                ConsumeItems(player, (cakeId, 1), ("(O)72", 1));
                MarkMainStoryDone();
                saveData.StoryStage = 7;
                CompanionVitalsService.CurrentHp = CompanionVitalsService.MaxHp;
                CompanionVitalsService.CurrentStamina = CompanionVitalsService.MaxStamina;
                if (saveData.TimelineStep < (int)StoryStep.Completed)
                    saveData.TimelineStep = (int)StoryStep.Completed;
                saveData.IsDating = true;
                if (string.IsNullOrWhiteSpace(saveData.UnlockedTitle))
                {
                    saveData.UnlockedTitle = "The Owner Who Left Behind \"Master\"";
                    Game1.playSound("achievement");
                    Game1.addHUDMessage(new HUDMessage($"Title Unlocked: {saveData.UnlockedTitle}", HUDMessage.achievement_type));
                }
                CompleteQuestFeedback(lily, "quest.5.complete", "$9", "quest.all-done", 500, saveCallback);
                return true;

            default:
                return false;
        }
    }

    private void CompleteQuestFeedback(
        NPC lily,
        string dialogueKey,
        string exprCode,
        string nextHudKey,
        int friendshipReward,
        Action saveCallback)
    {
        LilyFinder.AddFriendshipPoints(lily, friendshipReward);
        saveCallback();
        Game1.playSound("reward");
        lily.faceGeneralDirection(Game1.player.Position);
        lily.jump();
        lily.doEmote(Character.heartEmote);
        if (lily.currentLocation != null)
            MinesProgressionService.PlayWizardTeleportEffect(lily.currentLocation, lily.Position);
        LilyFinder.Say(lily, $"{_i18n.Get(dialogueKey)}{exprCode}");
        Game1.addHUDMessage(new HUDMessage(_i18n.Get(nextHudKey), HUDMessage.newQuest_type));
    }

    private static void MarkMainStoryDone()
    {
        if (Game1.player == null)
            return;

        for (int i = Game1.player.questLog.Count - 1; i >= 0; i--)
        {
            Quest? q = Game1.player.questLog[i];
            string? id = q?.id.Value;
            if (q != null && id != null && id.StartsWith("AsrorEllen.", StringComparison.Ordinal))
            {
                if (id == MinesProgressionService.MainStoryQuestId)
                {
                    q.completed.Value = true;
                    q.questComplete();
                }
                else
                {
                    Game1.player.questLog.RemoveAt(i);
                }
            }
        }
    }

    public static void RepairCompletedProgress(RomanceSaveData data)
    {
        if (Game1.player == null)
            return;

        for (int i = Game1.player.questLog.Count - 1; i >= 0; i--)
        {
            string? id = Game1.player.questLog[i]?.id.Value;
            if (id != null && id.StartsWith("AsrorEllen.", StringComparison.Ordinal))
            {
                if (data.StoryStage >= 7 || id != MinesProgressionService.MainStoryQuestId)
                    Game1.player.questLog.RemoveAt(i);
            }
        }

        if (data.StoryStage >= 7 && data.TimelineStep < (int)StoryStep.Completed)
            data.TimelineStep = (int)StoryStep.Completed;
    }

    private static bool HasItems(Farmer player, params (string id, int count)[] reqs)
    {
        foreach ((string id, int count) in reqs)
        {
            if (player.Items.CountId(id) < count)
                return false;
        }
        return true;
    }

    private static void ConsumeItems(Farmer player, params (string id, int count)[] reqs)
    {
        foreach ((string id, int count) in reqs)
            player.Items.ReduceId(id, count);
    }
}