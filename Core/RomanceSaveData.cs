namespace LilyYourFarmmatePlus.Core;

public sealed class RomanceSaveData
{
    public string CustomName { get; set; } = "";
    public bool IsDating { get; set; }
    public int DatingStartDay { get; set; }
    public int LastCasualChatDay { get; set; } = -1;
    public int LastRomanticActionDay { get; set; } = -1;
    public int StoryStage { get; set; } = 0;
    public int TimelineStep { get; set; } = 0;

    // Mines mystery & branching RPG flags
    public bool AnonymousMailSent { get; set; }
    public bool ScrollDeliveredByBird { get; set; }
    public bool BusStopKrobusSeen { get; set; }
    public bool LakeWizardSeen { get; set; }
    public bool Floor4KrobusDone { get; set; }
    public bool MineEntranceSeen { get; set; }
    public bool Floor1Heard { get; set; }
    public List<int> ClearedSealFloors { get; set; } = new();
    public int ActiveSealFloor { get; set; } = 0;
    public bool Floor40Done { get; set; }
    public bool TookBribe { get; set; }
    public bool Floor60KrobusDone { get; set; }
    public bool Floor80Seen { get; set; }
    public bool Floor80MarlonDone { get; set; }
    public bool Floor81FairyPending { get; set; }
    public int CountdownDaysLeft { get; set; } = -1; // -1 = inactive, 3..1 = active, 0 = expired
    public bool WasBoughtFromDwarf { get; set; }
    public string UnlockedTitle { get; set; } = "";
    public int RescueDay { get; set; } = -1;
    public bool TruthCutsceneSeen { get; set; }

    // Modular wardrobe persistence
    public int HairStyle { get; set; } = 18;
    public int HairColorIndex { get; set; } = 0;
    public int EyeColorIndex { get; set; } = 0;
    public int OutfitIndex { get; set; } = 0;

    // Lily's personal friendships with valley villagers (e.g. Abigail, Leah, Gunther)
    public Dictionary<string, int> NpcFriendships { get; set; } = new();

    // Custom ring equipped on Lily (QualifiedItemId or ItemId, e.g. "(O)527")
    public string EquippedRingId { get; set; } = "";

    // Main weapon equipped on Lily (QualifiedItemId, e.g. "(W)4" Galaxy Sword)
    public string EquippedWeaponId { get; set; } = "";
}
