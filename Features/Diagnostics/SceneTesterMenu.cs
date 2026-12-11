using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.Story;
using StardewModdingAPI;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Locations;

namespace LilyYourFarmmatePlus.Features.Diagnostics;

/// <summary>
/// Press F8 in-game to instantly jump to and replay any story scene (Scene 1..14)
/// without reloading the game or replaying earlier days!
/// </summary>
public sealed class SceneTesterMenu
{
    private readonly CompanionSpawner _spawner;
    private readonly FarmHouseTruthCutscene _truthCutscene;

    public SceneTesterMenu(CompanionSpawner spawner, FarmHouseTruthCutscene truthCutscene)
    {
        _spawner = spawner;
        _truthCutscene = truthCutscene;
    }

    public bool OnButtonPressed(SButton button, RomanceSaveData data, Action saveCallback)
    {
        if (button != SButton.F8 || !Context.IsWorldReady || !Context.IsPlayerFree || Game1.eventUp)
            return false;

        OpenPage1(data, saveCallback);
        return true;
    }

    private void OpenPage1(RomanceSaveData data, Action saveCallback)
    {
        Response[] choices =
        {
            new("s1", "Scene 1: Crow & Scroll (Farm)"),
            new("s2", "Scene 2: BusStop Krobus (22, 23)"),
            new("s3", "Scene 3: Lake Witch/Wizard (Mountain X=43)"),
            new("s4", "Scene 4: Mine Entrance Marlon (Mine)"),
            new("s6", "Scene 6: Floor 4 Krobus"),
            new("next", "Next Page (Scenes 8 - 14) >>"),
            new("cancel", "Close")
        };

        Game1.currentLocation.createQuestionDialogue("Fast Scene Tester (Page 1/2):", choices, (_, ans) =>
        {
            StoryTimeline.ResetRuntimeLock();
            CutsceneSequencer.Clear();
            switch (ans)
            {
                case "s1":
                    data.ScrollDeliveredByBird = false;
                    StoryTimeline.JumpToStep(data, StoryStep.CrowScroll, saveCallback);
                    Point farmSpot = LocationAnchorResolver.GetFarmYardSpot();
                    Game1.warpFarmer("Farm", farmSpot.X, farmSpot.Y, 2);
                    break;
                case "s2":
                    data.BusStopKrobusSeen = false;
                    data.StoryStage = Math.Min(data.StoryStage, 1);
                    StoryTimeline.JumpToStep(data, StoryStep.BusStopKrobus, saveCallback);
                    Point busSpot = LocationAnchorResolver.GetBusStopFromFarmSpot();
                    Game1.warpFarmer("BusStop", busSpot.X, busSpot.Y, 1);
                    break;
                case "s3":
                    data.BusStopKrobusSeen = true;
                    data.LakeWizardSeen = false;
                    data.StoryStage = Math.Min(data.StoryStage, 1);
                    StoryTimeline.JumpToStep(data, StoryStep.LakeWitch, saveCallback);
                    Point mtnSpot = LocationAnchorResolver.GetMountainCenterSpot();
                    Game1.warpFarmer("Mountain", mtnSpot.X, mtnSpot.Y, 1);
                    break;
                case "s4":
                    data.MineEntranceSeen = false;
                    data.StoryStage = Math.Min(data.StoryStage, 1);
                    StoryTimeline.JumpToStep(data, StoryStep.MineEntranceMarlon, saveCallback);
                    Point mineSpot = LocationAnchorResolver.GetMineLobbySpot();
                    Game1.warpFarmer("Mine", mineSpot.X, mineSpot.Y, 0);
                    break;
                case "s6":
                    data.Floor4KrobusDone = false;
                    data.StoryStage = Math.Min(data.StoryStage, 1);
                    StoryTimeline.JumpToStep(data, StoryStep.Floor4Krobus, saveCallback);
                    Game1.enterMine(4);
                    break;
                case "next":
                    OpenPage2(data, saveCallback);
                    break;
            }
        });
    }

    private void OpenPage2(RomanceSaveData data, Action saveCallback)
    {
        Response[] choices =
        {
            new("s8", "Scene 8: Floor 40 Goblin"),
            new("s10", "Scene 10: Floor 80 Marlon"),
            new("s11", "Scene 11: Floor 81 Anti-Magic Arena"),
            new("s12", "Scene 12: Krobus Bedside (FarmHouse)"),
            new("s13", "Scene 13: Floor 120 Rescue"),
            new("s14_in", "Scene 14: Bedroom Origin + Marlon Order"),
            new("s14_sun", "Scene 14: Sunny Missing Bed -> Outside"),
            new("cancel", "Close")
        };

        Game1.currentLocation.createQuestionDialogue("Fast Scene Tester (Page 2/2):", choices, (_, ans) =>
        {
            StoryTimeline.ResetRuntimeLock();
            CutsceneSequencer.Clear();
            switch (ans)
            {
                case "s8":
                    data.Floor40Done = false;
                    data.StoryStage = Math.Min(data.StoryStage, 1);
                    saveCallback();
                    Game1.enterMine(40);
                    break;
                case "s10":
                    data.Floor80Seen = false;
                    data.StoryStage = Math.Min(data.StoryStage, 1);
                    saveCallback();
                    Game1.enterMine(80);
                    break;
                case "s11":
                    data.Floor80MarlonDone = false;
                    data.StoryStage = Math.Min(data.StoryStage, 1);
                    saveCallback();
                    Game1.enterMine(81);
                    break;
                case "s12":
                    data.Floor81FairyPending = true;
                    saveCallback();
                    Point houseSpot = LocationAnchorResolver.GetFarmHouseInsideEntry();
                    Game1.warpFarmer("FarmHouse", houseSpot.X, houseSpot.Y, 2);
                    break;
                case "s13":
                    data.StoryStage = 1;
                    data.CountdownDaysLeft = 3;
                    saveCallback();
                    Game1.enterMine(120);
                    break;
                case "s14_in":
                    data.StoryStage = Math.Max(data.StoryStage, 2);
                    data.TruthCutsceneSeen = true;
                    saveCallback();
                    _spawner.EnsureSpawned(data, forceSpawn: true);
                    if (Game1.currentLocation is FarmHouse)
                        _truthCutscene.PlayInFarmHouse(data, saveCallback);
                    else
                    {
                        houseSpot = LocationAnchorResolver.GetFarmHouseInsideEntry();
                    Game1.warpFarmer("FarmHouse", houseSpot.X, houseSpot.Y, 2);
                        CutsceneSequencer.Enqueue(() => _truthCutscene.PlayInFarmHouse(data, saveCallback), delayTicks: 30);
                    }
                    break;
                case "s14_sun":
                    data.StoryStage = Math.Max(data.StoryStage, 2);
                    _spawner.EnsureSpawned(data, forceSpawn: true);
                    if (Game1.currentLocation is FarmHouse)
                        _truthCutscene.TriggerSunnyTest(data, saveCallback);
                    else
                    {
                        houseSpot = LocationAnchorResolver.GetFarmHouseInsideEntry();
                    Game1.warpFarmer("FarmHouse", houseSpot.X, houseSpot.Y, 2);
                        CutsceneSequencer.Enqueue(() => _truthCutscene.TriggerSunnyTest(data, saveCallback), delayTicks: 30);
                    }
                    break;
            }
        });
    }
}
