namespace LilyYourFarmmatePlus;

public sealed class ModConfig
{
    public float TriggerDistanceTiles { get; set; } = 3.5f;
    public int ChatCooldownSeconds { get; set; } = 45;
    public int DailyChatFriendshipPoints { get; set; } = 15;
    public int FarmWorkDurationInGameMinutes { get; set; } = 60;
    public bool QuestMode { get; set; } = true;
}
