using System;
using System.Collections.Generic;
using System.Linq;
using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.GuildBag;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Pathfinding;
using StardewValley.Quests;

namespace LilyYourFarmmatePlus.Features.FarmHelper;

/// <summary>
/// Allows Master to delegate active Journal delivery/lost-item quests (e.g., Robin's Lost Axe,
/// Mayor's Shorts, ItemDeliveryQuests) to Lily. She travels to the target villager, hands over
/// the item, marks the journal quest complete, and reports back to Master.
/// </summary>
public sealed class JournalErrandService
{
    public sealed record JournalTaskOption(
        Quest Quest,
        string Label,
        string TargetNpcName,
        string RequiredItemId,
        int RequiredCount,
        bool IsLostItemQuest
    );

    private readonly IMonitor _monitor;
    private readonly GuildBagService _guildBag;

    private JournalTaskOption? _activeTask;
    private int _stepTicks;
    private DateTime _nextMoveRetryUtc = DateTime.MinValue;
    private int _askedHelpWantedDay = -1;
    private Point? _cachedHelpWantedTile;

    public bool IsRunning => _activeTask != null;
    public string StatusLabel => _activeTask == null
        ? string.Empty
        : ModText.Pick($"Journal Errand ({_activeTask.TargetNpcName})", $"Misi Jurnal ({_activeTask.TargetNpcName})");

    public JournalErrandService(IMonitor monitor, GuildBagService guildBag)
    {
        _monitor = monitor;
        _guildBag = guildBag;
    }

    public void Reset()
    {
        _activeTask = null;
        _stepTicks = 0;
        _nextMoveRetryUtc = DateTime.MinValue;
    }

    public void ResetDailyBoardPrompt()
    {
        _askedHelpWantedDay = -1;
        _cachedHelpWantedTile = null;
    }

    /// <summary>
    /// Saat Lily sedang mengikuti Master melewati papan Help Wanted di depan toko Pierre (Town),
    /// Lily berhenti sejenak dan meminta izin Master untuk mengambil misi harian ke dalam jurnal.
    /// Jika Master setuju (Yes), misi langsung masuk ke jurnal dan bila itemnya sudah siap di tas,
    /// Lily juga menawarkan untuk langsung mengantarkannya.
    /// </summary>
    public void TryPromptHelpWantedBoard(NPC? lily, bool isFollowing, int storyStage, Action? onStopFollowForErrand = null)
    {
        if (!Context.IsWorldReady || !Context.IsPlayerFree || lily == null || Game1.player == null)
            return;

        if (!isFollowing || storyStage < 4 || IsRunning)
            return;

        if (Game1.eventUp || Game1.dialogueUp || Game1.activeClickableMenu != null)
            return;

        if (lily.currentLocation == null
            || !string.Equals(lily.currentLocation.Name, "Town", StringComparison.OrdinalIgnoreCase)
            || Game1.player.currentLocation != lily.currentLocation)
            return;

        int today = Game1.Date.TotalDays;
        if (_askedHelpWantedDay == today)
            return;

        Quest? dailyQuest = Game1.questOfTheDay;
        if (dailyQuest == null
            || Game1.player.acceptedDailyQuest.Value
            || dailyQuest.accepted.Value
            || Game1.player.questLog.Contains(dailyQuest))
            return;

        Point boardTile = GetHelpWantedBoardTile(lily.currentLocation);
        float distLily = Vector2.Distance(new Vector2(lily.TilePoint.X, lily.TilePoint.Y), new Vector2(boardTile.X, boardTile.Y));
        float distPlayer = Vector2.Distance(new Vector2(Game1.player.TilePoint.X, Game1.player.TilePoint.Y), new Vector2(boardTile.X, boardTile.Y));

        if (distLily > 5.0f && distPlayer > 5.0f)
            return;

        // Tandai sudah ditanyakan hari ini agar tidak muncul berulang kali
        _askedHelpWantedDay = today;

        lily.controller = null;
        lily.Halt();
        lily.faceGeneralDirection(new Vector2(boardTile.X * Game1.tileSize, boardTile.Y * Game1.tileSize));
        lily.doEmote(Character.exclamationEmote);
        Game1.playSound("dwop");

        string questTitle = string.IsNullOrWhiteSpace(dailyQuest.GetName())
            ? ModText.Pick("Daily Help Wanted", "Misi Help Wanted Harian")
            : dailyQuest.GetName();
        string questDesc = dailyQuest.GetDescription() ?? "";
        if (questDesc.Length > 140)
            questDesc = questDesc[..137] + "...";

        int rewardGold = dailyQuest.moneyReward.Value;
        string rewardInfo = rewardGold > 0 ? $" ({rewardGold}g)" : "";

        string prompt = ModText.Pick(
            $"{lily.displayName}: \"Master, look at the Help Wanted board! There's a request: '{questTitle}'{rewardInfo}. {questDesc} May I accept this quest and add it to your journal?\"",
            $"{lily.displayName}: \"Master, lihat papan Help Wanted ini! Ada misi: '{questTitle}'{rewardInfo}. {questDesc} Boleh aku ambilkan dan masukkan ke jurnalmu?\""
        );

        Response[] choices =
        {
            new("accept", ModText.Pick("Yes, add it to the journal~", "Ya, ambilkan ke jurnal~")),
            new("decline", ModText.Pick("Not right now, let's skip it", "Tidak dulu, lewati saja"))
        };

        lily.currentLocation.createQuestionDialogue(prompt, choices, (_, answer) =>
        {
            if (answer == "accept")
            {
                AcceptDailyQuestIntoJournal(lily, dailyQuest, onStopFollowForErrand);
            }
            else
            {
                lily.faceGeneralDirection(Game1.player.Position);
                LilyFinder.ShowBubble(lily, ModText.Pick("Okay Master, let's keep going~", "Baik Master, ayo lanjut jalan~"));
            }
        });
    }

    private void AcceptDailyQuestIntoJournal(NPC lily, Quest dailyQuest, Action? onStopFollowForErrand)
    {
        if (Game1.player == null)
            return;

        if (!Game1.player.acceptedDailyQuest.Value && !Game1.player.questLog.Contains(dailyQuest))
        {
            dailyQuest.accepted.Value = true;
            dailyQuest.canBeCancelled.Value = true;
            dailyQuest.daysLeft.Value = 2;
            dailyQuest.dailyQuest.Value = true;
            Game1.player.questLog.Add(dailyQuest);
            Game1.player.acceptedDailyQuest.Set(true);
        }

        Game1.playSound("newArtifact");
        lily.faceGeneralDirection(Game1.player.Position);
        lily.doEmote(Character.heartEmote);

        string qName = dailyQuest.GetName();
        CompanionHudRenderer.Notify(ModText.Pick(
            $"{lily.displayName} added '{qName}' to your Journal!",
            $"{lily.displayName} menambahkan '{qName}' ke Jurnalmu!"
        ));

        // Cek apakah item misi sudah tersedia di tas Master / Tas Lily -> tawarkan antar langsung!
        JournalTaskOption? readyTask = GetAvailableJournalTasks().FirstOrDefault(t => t.Quest == dailyQuest);
        if (readyTask != null && Game1.currentLocation != null)
        {
            string deliverPrompt = ModText.Pick(
                $"{lily.displayName}: \"Added '{qName}' to your journal, Master! The item is already in our bag—want me to deliver it right now?\"",
                $"{lily.displayName}: \"Misi '{qName}' sudah masuk ke jurnal, Master! Barangnya kebetulan sudah ada di tas—mau langsung aku antarkan sekarang?\""
            );

            Response[] deliverChoices =
            {
                new("deliver", ModText.Pick("Yes, please deliver it now!", "Ya, tolong langsung antarkan!")),
                new("later", ModText.Pick("No, stay with me for now", "Nanti saja, tetap ikut aku dulu"))
            };

            DelayedAction.functionAfterDelay(() =>
            {
                if (Game1.currentLocation == null)
                    return;

                Game1.currentLocation.createQuestionDialogue(deliverPrompt, deliverChoices, (_, ans) =>
                {
                    if (ans == "deliver")
                    {
                        onStopFollowForErrand?.Invoke();
                        StartTask(lily, readyTask);
                    }
                    else
                    {
                        LilyFinder.ShowBubble(lily, ModText.Pick("Okay, I'll stay with you Master~", "Oke, aku tetap temani Master dulu~"));
                    }
                });
            }, 1);
            return;
        }

        LilyFinder.Say(lily, ModText.Pick(
            $"Done, Master! I've written '{qName}' into your journal for you~$2",
            $"Beres, Master! Misi '{qName}' sudah kucatatkan ke jurnalmu ya~$2"
        ));
    }

    private Point GetHelpWantedBoardTile(GameLocation town)
    {
        if (_cachedHelpWantedTile.HasValue)
            return _cachedHelpWantedTile.Value;

        var buildings = town.Map?.GetLayer("Buildings");
        if (buildings != null)
        {
            for (int x = 0; x < buildings.LayerWidth; x++)
            {
                for (int y = 0; y < buildings.LayerHeight; y++)
                {
                    string? action = town.doesTileHaveProperty(x, y, "Action", "Buildings");
                    if (!string.IsNullOrEmpty(action)
                        && (action.Contains("DailyQuest", StringComparison.OrdinalIgnoreCase)
                            || action.Contains("Billboard", StringComparison.OrdinalIgnoreCase)))
                    {
                        _cachedHelpWantedTile = new Point(x, y + 1);
                        return _cachedHelpWantedTile.Value;
                    }
                }
            }
        }

        // Fallback Vanilla/SVE tepat di depan papan Help Wanted sebelah pintu toko Pierre
        _cachedHelpWantedTile = new Point(42, 57);
        return _cachedHelpWantedTile.Value;
    }

    public List<JournalTaskOption> GetAvailableJournalTasks()
    {
        var results = new List<JournalTaskOption>();
        if (Game1.player?.questLog == null)
            return results;

        foreach (Quest q in Game1.player.questLog)
        {
            if (q == null || q.completed.Value)
                continue;

            if (q is LostItemQuest liq)
            {
                string npcName = liq.npcName.Value ?? "";
                string itemId = liq.ItemId.Value ?? "";
                if (!string.IsNullOrWhiteSpace(npcName) && !string.IsNullOrWhiteSpace(itemId) && HasItemInPlayerOrGuildBag(itemId, 1))
                {
                    NPC? target = Game1.getCharacterFromName(npcName);
                    string displayTarget = target?.displayName ?? npcName;
                    results.Add(new JournalTaskOption(
                        q,
                        ModText.Pick($"[Lost Item] {q.GetName()} -> {displayTarget}", $"[Barang Hilang] {q.GetName()} -> {displayTarget}"),
                        npcName,
                        itemId,
                        1,
                        IsLostItemQuest: true
                    ));
                }
            }
            else if (q is ItemDeliveryQuest idq)
            {
                string npcName = idq.target.Value ?? "";
                string itemId = idq.ItemId.Value ?? "";
                int count = Math.Max(1, idq.number.Value);
                if (!string.IsNullOrWhiteSpace(npcName) && !string.IsNullOrWhiteSpace(itemId) && HasItemInPlayerOrGuildBag(itemId, count))
                {
                    NPC? target = Game1.getCharacterFromName(npcName);
                    string displayTarget = target?.displayName ?? npcName;
                    var data = ItemRegistry.GetDataOrErrorItem(itemId);
                    results.Add(new JournalTaskOption(
                        q,
                        ModText.Pick($"[Delivery] {data.DisplayName} x{count} -> {displayTarget}", $"[Antar] {data.DisplayName} x{count} -> {displayTarget}"),
                        npcName,
                        itemId,
                        count,
                        IsLostItemQuest: false
                    ));
                }
            }
            else if (q is ResourceCollectionQuest rcq)
            {
                string npcName = rcq.target.Value ?? "";
                string itemId = rcq.ItemId.Value ?? "";
                int needed = Math.Max(1, rcq.number.Value - rcq.numberCollected.Value);
                if (!string.IsNullOrWhiteSpace(npcName) && !string.IsNullOrWhiteSpace(itemId) && HasItemInPlayerOrGuildBag(itemId, needed))
                {
                    NPC? target = Game1.getCharacterFromName(npcName);
                    string displayTarget = target?.displayName ?? npcName;
                    var data = ItemRegistry.GetDataOrErrorItem(itemId);
                    results.Add(new JournalTaskOption(
                        q,
                        ModText.Pick($"[Gather] {data.DisplayName} x{needed} -> {displayTarget}", $"[Kumpulkan] {data.DisplayName} x{needed} -> {displayTarget}"),
                        npcName,
                        itemId,
                        needed,
                        IsLostItemQuest: false
                    ));
                }
            }
            else if (q is SlayMonsterQuest smq)
            {
                string npcName = smq.target.Value ?? "";
                bool readyToTurnIn = smq.numberKilled.Value >= smq.numberToKill.Value;
                if (!string.IsNullOrWhiteSpace(npcName) && readyToTurnIn)
                {
                    NPC? target = Game1.getCharacterFromName(npcName);
                    string displayTarget = target?.displayName ?? npcName;
                    results.Add(new JournalTaskOption(
                        q,
                        ModText.Pick($"[Slay Report] {q.GetName()} -> {displayTarget}", $"[Lapor Monster] {q.GetName()} -> {displayTarget}"),
                        npcName,
                        "",
                        0,
                        IsLostItemQuest: false
                    ));
                }
            }
        }

        return results;
    }

    public bool TryOpenJournalDelegationMenu(NPC lily, Action onBackToMain)
    {
        var tasks = GetAvailableJournalTasks();
        if (tasks.Count == 0)
        {
            LilyFinder.Say(lily, ModText.Pick(
                "You don't have any active delivery or lost-item journal quests with the required item in your bag right now, Master~$1",
                "Belum ada misi jurnal pengantaran atau barang hilang yang itemnya sudah siap di tas Master saat ini~$1"
            ));
            return false;
        }

        var responses = new List<Response>();
        for (int i = 0; i < tasks.Count; i++)
            responses.Add(new Response($"task_{i}", tasks[i].Label));
        responses.Add(new Response("cancel", ModText.Pick("Never mind", "Tidak jadi")));

        string prompt = ModText.Pick(
            "Which journal quest should I deliver for you, Master?",
            "Misi jurnal yang mana yang ingin aku bantu antarkan, Master?"
        );

        Game1.currentLocation.createQuestionDialogue(prompt, responses.ToArray(), (_, answer) =>
        {
            if (answer != null && answer.StartsWith("task_", StringComparison.Ordinal)
                && int.TryParse(answer.AsSpan(5), out int idx)
                && idx >= 0 && idx < tasks.Count)
            {
                StartTask(lily, tasks[idx]);
            }
            else
            {
                onBackToMain();
            }
        });

        return true;
    }

    private void StartTask(NPC lily, JournalTaskOption task)
    {
        if (task.RequiredCount > 0 && !string.IsNullOrWhiteSpace(task.RequiredItemId)
            && !ConsumeItemFromPlayerOrGuildBag(task.RequiredItemId, task.RequiredCount))
        {
            LilyFinder.Say(lily, ModText.Pick(
                "Hmm, I couldn't find the quest item in your bag anymore, Master~$2",
                "Hmm, item misinya sudah tidak ada di tas Master~$2"
            ));
            return;
        }

        _activeTask = task;
        _stepTicks = 0;
        _nextMoveRetryUtc = DateTime.MinValue;

        NPC? target = Game1.getCharacterFromName(task.TargetNpcName);
        string targetDisplay = target?.displayName ?? task.TargetNpcName;

        LilyFinder.Say(lily, ModText.Pick(
            $"Leave it to me, Master! I'll deliver this to {targetDisplay} right away and complete your journal quest~$6",
            $"Serahkan padaku, Master! Aku akan langsung mengantarkannya ke {targetDisplay} dan menyelesaikan misi jurnalmu~$6"
        ));
    }

    public void UpdateTicked()
    {
        if (_activeTask == null || !Context.IsWorldReady)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null)
        {
            Reset();
            return;
        }

        if (_activeTask.Quest.completed.Value)
        {
            Reset();
            return;
        }

        NPC? target = Game1.getCharacterFromName(_activeTask.TargetNpcName);
        if (target?.currentLocation == null)
        {
            CompleteQuestOnBehalfOfPlayer(lily, null);
            return;
        }

        _stepTicks++;

        // Same map: walk close to target villager
        if (lily.currentLocation == target.currentLocation)
        {
            float dist = Vector2.Distance(lily.Tile, target.Tile);
            if (dist <= 2.3f)
            {
                lily.controller = null;
                lily.Halt();
                lily.faceGeneralDirection(target.Position);
                target.faceGeneralDirection(lily.Position);
                CompleteQuestOnBehalfOfPlayer(lily, target);
                return;
            }

            if (lily.controller == null && DateTime.UtcNow >= _nextMoveRetryUtc)
            {
                _nextMoveRetryUtc = DateTime.UtcNow.AddSeconds(2);
                Point standTile = MapTileHelper.FindSafeTileNear(target.currentLocation, target.TilePoint, 3);
                lily.Speed = 3;
                lily.farmerPassesThrough = true;
                lily.controller = new PathFindController(lily, target.currentLocation, standTile, 2);
            }
            return;
        }

        // Different map: walk toward exit/door briefly, then travel to target villager's location
        if (_stepTicks >= 150) // ~2.5 seconds realistic travel transition
        {
            _stepTicks = 0;
            GameLocation dest = target.currentLocation;
            Point standTile = MapTileHelper.FindSafeTileNear(dest, target.TilePoint, 4);

            lily.controller = null;
            Game1.warpCharacter(lily, dest, new Vector2(standTile.X, standTile.Y));
            lily.Position = new Vector2(standTile.X * Game1.tileSize, standTile.Y * Game1.tileSize);
            lily.faceGeneralDirection(target.Position);
        }
    }

    private void CompleteQuestOnBehalfOfPlayer(NPC lily, NPC? target)
    {
        if (_activeTask == null)
            return;

        Quest quest = _activeTask.Quest;
        string targetDisplay = target?.displayName ?? _activeTask.TargetNpcName;

        try
        {
            if (quest is LostItemQuest liq)
            {
                liq.objective.Value = null;
                liq.questComplete();
            }
            else if (quest is ItemDeliveryQuest idq)
            {
                idq.questComplete();
            }
            else if (quest is ResourceCollectionQuest rcq)
            {
                rcq.numberCollected.Value = rcq.number.Value;
                rcq.questComplete();
            }
            else if (quest is SlayMonsterQuest smq)
            {
                smq.questComplete();
            }
            else
            {
                quest.questComplete();
            }

            if (target != null)
            {
                target.doEmote(Character.happyEmote);
                LilyFinder.ShowBubble(target, ModText.Pick(
                    $"Oh, thank you for bringing this for {Game1.player.Name}!",
                    $"Wah, terima kasih sudah mengantarkan ini untuk {Game1.player.Name}!"
                ));
            }

            lily.doEmote(Character.heartEmote);
            Game1.playSound("questcomplete");

            CompanionHudRenderer.Notify(ModText.Pick(
                $"{lily.displayName} completed '{quest.GetName()}' with {targetDisplay}! Claim your reward in the Journal.",
                $"{lily.displayName} telah menyelesaikan '{quest.GetName()}' ke {targetDisplay}! Klaim hadiahnya di Jurnal."
            ));

            _monitor.Log($"[JournalErrand] Completed quest '{quest.GetName()}' via {lily.displayName} -> {targetDisplay}.", LogLevel.Info);
        }
        finally
        {
            Reset();

            // Return to Master's current location nearby so she can report back
            if (Game1.player?.currentLocation != null && lily.currentLocation != Game1.player.currentLocation)
            {
                Point returnSpot = MapTileHelper.FindSafeTileNear(Game1.player.currentLocation, Game1.player.TilePoint, 3);
                Game1.warpCharacter(lily, Game1.player.currentLocation, new Vector2(returnSpot.X, returnSpot.Y));
                lily.Position = new Vector2(returnSpot.X * Game1.tileSize, returnSpot.Y * Game1.tileSize);
                LilyFinder.ShowBubble(lily, ModText.Pick(
                    $"All done, Master! I delivered it to {targetDisplay}~",
                    $"Sudah beres, Master! Sudah kuantar ke {targetDisplay}~"
                ));
            }
        }
    }

    private bool HasItemInPlayerOrGuildBag(string qualifiedOrRawId, int count)
    {
        string normalized = NormalizeItemId(qualifiedOrRawId);
        int found = 0;

        foreach (Item? item in Game1.player.Items)
        {
            if (item != null && (item.QualifiedItemId == normalized || item.ItemId == qualifiedOrRawId))
                found += item.Stack;
        }

        if (found >= count)
            return true;

        for (int page = 1; page <= 3; page++)
        {
            var box = Game1.player.team.GetOrCreateGlobalInventory($"AsrorEllen.GuildBag.Page{page}");
            foreach (Item? item in box)
            {
                if (item != null && (item.QualifiedItemId == normalized || item.ItemId == qualifiedOrRawId))
                    found += item.Stack;
            }
        }

        return found >= count;
    }

    private bool ConsumeItemFromPlayerOrGuildBag(string qualifiedOrRawId, int count)
    {
        if (!HasItemInPlayerOrGuildBag(qualifiedOrRawId, count))
            return false;

        string normalized = NormalizeItemId(qualifiedOrRawId);
        int remaining = count;

        for (int i = 0; i < Game1.player.Items.Count && remaining > 0; i++)
        {
            Item? item = Game1.player.Items[i];
            if (item != null && (item.QualifiedItemId == normalized || item.ItemId == qualifiedOrRawId))
            {
                int take = Math.Min(remaining, item.Stack);
                item.Stack -= take;
                remaining -= take;
                if (item.Stack <= 0)
                    Game1.player.Items[i] = null;
            }
        }

        for (int page = 1; page <= 3 && remaining > 0; page++)
        {
            var box = Game1.player.team.GetOrCreateGlobalInventory($"AsrorEllen.GuildBag.Page{page}");
            for (int i = box.Count - 1; i >= 0 && remaining > 0; i--)
            {
                Item? item = box[i];
                if (item != null && (item.QualifiedItemId == normalized || item.ItemId == qualifiedOrRawId))
                {
                    int take = Math.Min(remaining, item.Stack);
                    item.Stack -= take;
                    remaining -= take;
                    if (item.Stack <= 0)
                        box[i] = null;
                }
            }
        }

        return remaining <= 0;
    }

    private static string NormalizeItemId(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return id;
        return id.StartsWith("(", StringComparison.Ordinal) ? id : $"(O){id}";
    }
}