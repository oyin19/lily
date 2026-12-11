using LilyYourFarmmatePlus.Core;
using StardewModdingAPI;
using StardewValley;

namespace LilyYourFarmmatePlus.Features.CasualChat;

public sealed class CasualChatService
{
    private readonly ITranslationHelper _i18n;
    private readonly ModConfig _config;
    private readonly Random _random = new();
    private DateTime _lastAmbientChatUtc = DateTime.MinValue;

    public CasualChatService(ITranslationHelper i18n, ModConfig config)
    {
        _i18n = i18n;
        _config = config;
    }

    public void ResetCooldown()
    {
        _lastAmbientChatUtc = DateTime.MinValue;
    }

    public void TryAmbientChat(NPC lily, RomanceSaveData saveData, Action saveCallback)
    {
        // Only do cheerful ambient chat after the Name Contract / recovery progresses (Stage >= 4)
        if (saveData.StoryStage < 4)
            return;

        if ((DateTime.UtcNow - _lastAmbientChatUtc).TotalSeconds < _config.ChatCooldownSeconds)
            return;

        if (LilyFinder.DistanceTilesToPlayer(lily) > _config.TriggerDistanceTiles)
            return;

        _lastAmbientChatUtc = DateTime.UtcNow;

        string dialogueKey = PickDialogueKey();
        string text = _i18n.Get(dialogueKey, new { playerName = Game1.player.Name });

        lily.faceTowardFarmerForPeriod(2500, 3, false, Game1.player);
        LilyFinder.ShowBubble(lily, text);
        lily.doEmote(_random.Next(2) == 0 ? Character.heartEmote : Character.happyEmote);

        int today = Game1.Date.TotalDays;
        if (saveData.LastCasualChatDay != today)
        {
            saveData.LastCasualChatDay = today;
            LilyFinder.AddFriendshipPoints(lily, _config.DailyChatFriendshipPoints);
            saveCallback();
        }
    }

    private string PickDialogueKey()
    {
        List<string> pool = new()
        {
            "chat.ellen.1",
            "chat.ellen.2",
            "chat.ellen.3",
            "chat.ellen.4",
            "chat.ellen.5",
            "chat.ellen.6"
        };

        if (Game1.isRaining || Game1.isLightning)
        {
            pool.Add("chat.weather.rain.1");
            pool.Add("chat.weather.rain.2");
        }
        else if (Game1.isSnowing)
        {
            pool.Add("chat.weather.snow.1");
            pool.Add("chat.weather.snow.2");
        }
        else
        {
            string season = Game1.currentSeason.ToLowerInvariant();
            pool.Add($"chat.season.{season}.1");
            pool.Add($"chat.season.{season}.2");
        }

        if (Game1.timeOfDay < 1100)
            pool.Add("chat.time.morning");
        else if (Game1.timeOfDay < 1700)
            pool.Add("chat.time.afternoon");
        else
            pool.Add("chat.time.evening");

        return pool[_random.Next(pool.Count)];
    }
}
