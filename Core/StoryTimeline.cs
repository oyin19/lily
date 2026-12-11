using StardewValley;

namespace LilyYourFarmmatePlus.Core;

public enum StoryStep
{
    CrowScroll = 0,
    BusStopKrobus = 1,
    LakeWitch = 2,
    MineEntranceMarlon = 3,
    Floor1Narration = 4,
    Floor4Krobus = 5,
    Floor40Goblin = 6,
    Floor60Krobus = 7,
    Floor80Marlon = 8,
    Floor81Arena = 9,
    KrobusBedside = 10,
    Floor120Rescue = 11,
    MorningOrigin = 12,
    MarlonOrderVisit = 13,
    CareQuests = 14,
    Completed = 15
}

/// <summary>
/// Single Source of Truth for story progression & global cutscene locking.
/// Guarantees that only ONE cutscene can run at any time and scenes never overlap or fire out of order.
/// </summary>
public static class StoryTimeline
{
    public static bool IsCutsceneRunning { get; private set; }
    public static string ActiveCutsceneName { get; private set; } = "";

    public static void ResetRuntimeLock()
    {
        IsCutsceneRunning = false;
        ActiveCutsceneName = "";
    }

    public static StoryStep GetCurrent(RomanceSaveData data)
    {
        return (StoryStep)Math.Clamp(data.TimelineStep, (int)StoryStep.CrowScroll, (int)StoryStep.Completed);
    }

    public static bool CanPlay(RomanceSaveData data, StoryStep expectedStep)
    {
        if (IsCutsceneRunning || CutsceneSequencer.IsBusy)
            return false;

        if (Game1.eventUp || Game1.CurrentEvent != null || Game1.dialogueUp || Game1.activeClickableMenu != null)
            return false;

        return GetCurrent(data) == expectedStep;
    }

    public static void BeginCutscene(string sceneName)
    {
        IsCutsceneRunning = true;
        ActiveCutsceneName = sceneName;
    }

    public static void EndCutscene(RomanceSaveData data, StoryStep nextStep, Action saveCallback)
    {
        if ((int)nextStep > data.TimelineStep)
            data.TimelineStep = (int)nextStep;

        IsCutsceneRunning = false;
        ActiveCutsceneName = "";
        saveCallback();
    }

    public static void JumpToStep(RomanceSaveData data, StoryStep targetStep, Action saveCallback)
    {
        ResetRuntimeLock();
        CutsceneSequencer.Clear();
        data.TimelineStep = (int)targetStep;
        saveCallback();
    }

    /// <summary>
    /// Syncs legacy boolean flags to TimelineStep for existing saves so nothing breaks on upgrade.
    /// </summary>
    public static void MigrateLegacySaveIfNeeded(RomanceSaveData data)
    {
        if (data.TimelineStep > 0)
            return;

        if (data.StoryStage >= 7) data.TimelineStep = (int)StoryStep.Completed;
        else if (data.TruthCutsceneSeen) data.TimelineStep = (int)StoryStep.CareQuests;
        else if (data.StoryStage >= 2) data.TimelineStep = (int)StoryStep.MorningOrigin;
        else if (data.Floor80MarlonDone && !data.Floor81FairyPending) data.TimelineStep = (int)StoryStep.Floor120Rescue;
        else if (data.Floor81FairyPending) data.TimelineStep = (int)StoryStep.KrobusBedside;
        else if (data.Floor80Seen) data.TimelineStep = (int)StoryStep.Floor81Arena;
        else if (data.Floor60KrobusDone) data.TimelineStep = (int)StoryStep.Floor80Marlon;
        else if (data.Floor40Done) data.TimelineStep = (int)StoryStep.Floor60Krobus;
        else if (data.Floor4KrobusDone) data.TimelineStep = (int)StoryStep.Floor40Goblin;
        else if (data.Floor1Heard) data.TimelineStep = (int)StoryStep.Floor4Krobus;
        else if (data.MineEntranceSeen) data.TimelineStep = (int)StoryStep.Floor1Narration;
        else if (data.LakeWizardSeen) data.TimelineStep = (int)StoryStep.MineEntranceMarlon;
        else if (data.BusStopKrobusSeen) data.TimelineStep = (int)StoryStep.LakeWitch;
        else if (data.ScrollDeliveredByBird) data.TimelineStep = (int)StoryStep.BusStopKrobus;
    }
}
