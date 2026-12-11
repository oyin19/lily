using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Pathfinding;

namespace LilyYourFarmmatePlus.Features.Story;

public sealed class FarmHouseTruthCutscene
{
    private readonly ITranslationHelper _i18n;
    private bool _sunnyOutsidePending;
    private bool _sunnyReturningInside;

    public FarmHouseTruthCutscene(ITranslationHelper i18n)
    {
        _i18n = i18n;
    }

    public void TriggerSunnyTest(RomanceSaveData saveData, Action saveCallback)
    {
        saveData.TruthCutsceneSeen = false;
        saveData.RescueDay = Game1.Date.TotalDays - 1;
        _sunnyOutsidePending = false;
        _sunnyReturningInside = false;
        saveCallback();
        StartSunnyMissingBranch();
    }

    public void TryTriggerNextDay(RomanceSaveData saveData, Action saveCallback)
    {
        if (saveData.TruthCutsceneSeen || saveData.RescueDay < 0 || saveData.StoryStage < 2)
            return;

        if (Game1.Date.TotalDays < saveData.RescueDay + 1)
            return;

        if (Game1.eventUp || Game1.dialogueUp || CutsceneSequencer.IsBusy || StoryTimeline.IsCutsceneRunning || Game1.fadeToBlack || Game1.fadeToBlackAlpha > 0.05f)
            return;

        // Branch 1: Returning inside FarmHouse after finding Lily outside on a sunny morning!
        if (_sunnyReturningInside && Game1.currentLocation is FarmHouse)
        {
            _sunnyReturningInside = false;
            saveData.TruthCutsceneSeen = true;
            saveData.LastCasualChatDay = Game1.Date.TotalDays;
            saveCallback();
            PlayInFarmHouse(saveData, saveCallback);
            return;
        }

        // Branch 2: Stepping outside to Farm on a sunny morning -> find Lily gazing at the clear sky!
        if (_sunnyOutsidePending && Game1.currentLocation is Farm farm)
        {
            _sunnyOutsidePending = false;
            saveData.LastCasualChatDay = Game1.Date.TotalDays;
            saveCallback();

            NPC? lily = LilyFinder.FindLily();
            if (lily != null && lily.currentLocation == farm)
            {
                lily.faceGeneralDirection(Game1.player.Position);
                lily.doEmote(Character.happyEmote);
                LilyFinder.Say(lily, $"{_i18n.Get("morning.sunny.outside")}$2");
                CutsceneSequencer.TrackSpeaker(lily);
                CutsceneSequencer.Enqueue(() =>
                {
                    _sunnyReturningInside = true;
                    if (Game1.getLocationFromName("FarmHouse") is FarmHouse fh)
                    {
                        Point stage = FindClearBedroomStage(fh);
                        Point lilyTile = MinesProgressionService.FindClearIndoorTile(fh, new Point(stage.X - 1, stage.Y));
                        Point playerTile = MinesProgressionService.FindClearIndoorTile(fh, new Point(stage.X + 1, stage.Y));
                        lily.currentLocation?.characters.Remove(lily);
                        lily.currentLocation = fh;
                        lily.Position = new Vector2(lilyTile.X * Game1.tileSize, lilyTile.Y * Game1.tileSize);
                        if (!fh.characters.Contains(lily))
                            fh.addCharacter(lily);
                        Game1.warpFarmer("FarmHouse", playerTile.X, playerTile.Y, 3);
                    }
                }, delayTicks: 20);
            }
            return;
        }

        if (Game1.currentLocation is not FarmHouse)
            return;

        bool isRainy = Game1.isRaining || Game1.isLightning;
        if (isRainy)
        {
            saveData.TruthCutsceneSeen = true;
            saveData.LastCasualChatDay = Game1.Date.TotalDays;
            saveCallback();
            PlayInFarmHouse(saveData, saveCallback);
        }
        else if (!_sunnyOutsidePending)
        {
            saveData.LastCasualChatDay = Game1.Date.TotalDays;
            saveCallback();
            StartSunnyMissingBranch();
        }
    }

    private void StartSunnyMissingBranch()
    {
        _sunnyOutsidePending = true;
        NPC? lily = LilyFinder.FindLily();
        if (lily != null && Game1.getFarm() is Farm farmLoc)
        {
            Point door = farmLoc.GetMainFarmHouseEntry();
            lily.currentLocation?.characters.Remove(lily);
            lily.currentLocation = farmLoc;
            lily.Position = new Vector2(door.X * Game1.tileSize, (door.Y + 2) * Game1.tileSize);
            if (!farmLoc.characters.Contains(lily))
                farmLoc.addCharacter(lily);
            lily.FacingDirection = 2;
            lily.IsInvisible = false;
            lily.farmerPassesThrough = true;
        }
        Game1.drawObjectDialogue(_i18n.Get("morning.sunny.missing"));
    }

    public void PlayInFarmHouse(RomanceSaveData saveData, Action saveCallback)
    {
        if (Game1.currentLocation is not FarmHouse fh || StoryTimeline.IsCutsceneRunning)
            return;

        StoryTimeline.BeginCutscene("FarmHouseOriginAndOrder");

        Point stage = FindClearBedroomStage(fh);
        Point lilyTile = MinesProgressionService.FindClearIndoorTile(fh, new Point(stage.X - 1, stage.Y));
        Point playerTile = MinesProgressionService.FindClearIndoorTile(fh, new Point(stage.X + 1, stage.Y));

        NPC? lily = LilyFinder.FindLily();
        if (lily != null)
        {
            lily.IsInvisible = false;
            lily.farmerPassesThrough = true;
            lily.currentLocation?.characters.Remove(lily);
            lily.currentLocation = fh;
            lily.Position = new Vector2(lilyTile.X, lilyTile.Y) * Game1.tileSize;
            if (!fh.characters.Contains(lily))
                fh.addCharacter(lily);
            lily.controller = null;
            lily.Halt();
        }

        Game1.player.Position = new Vector2(playerTile.X, playerTile.Y) * Game1.tileSize;
        Game1.player.FacingDirection = 3;

        Game1.changeMusicTrack("sadpiano");

        string elfIntro =
            $"{_i18n.Get("intro.elf.1")}#" +
            $"{_i18n.Get("intro.elf.2")}#" +
            $"{_i18n.Get("intro.elf.3")}#" +
            $"{_i18n.Get("intro.elf.4")}";

        if (lily != null)
        {
            lily.faceGeneralDirection(Game1.player.Position);
            lily.doEmote(Character.sadEmote);
            LilyFinder.Say(lily, $"{elfIntro}$1");
            CutsceneSequencer.TrackSpeaker(lily);
        }
        else
        {
            Game1.drawObjectDialogue(elfIntro);
        }

        // Wait until Lily finishes her entire story completely before Marlon, Wizard & Krobus walk in!
        CutsceneSequencer.Enqueue(() => WalkVisitorsInThenSpeak(fh, stage, lily, saveData, saveCallback), delayTicks: 40);
    }

    private void WalkVisitorsInThenSpeak(FarmHouse fh, Point stage, NPC? lily, RomanceSaveData saveData, Action saveCallback)
    {
        Game1.playSound("doorClose");

        Point entry = fh.getEntryLocation();
        Point doorTile = MinesProgressionService.FindClearIndoorTile(fh, new Point(entry.X, Math.Max(2, entry.Y - 1)));

        Point marlonSpot = MinesProgressionService.FindClearIndoorTile(fh, new Point(stage.X, stage.Y + 2));
        Point wizardSpot = MinesProgressionService.FindClearIndoorTile(fh, new Point(stage.X - 1, stage.Y + 2));
        Point krobusSpot = MinesProgressionService.FindClearIndoorTile(fh, new Point(stage.X + 1, stage.Y + 2));

        NPC marlon = CreateVisitor("Marlon", "Characters\\Marlon", new Vector2(doorTile.X, doorTile.Y));
        NPC wizard = CreateVisitor("Wizard", "Characters\\Wizard", new Vector2(doorTile.X, doorTile.Y));
        NPC krobus = CreateVisitor("Krobus", "Characters\\Krobus", new Vector2(doorTile.X, doorTile.Y));

        fh.addCharacter(marlon);
        fh.addCharacter(wizard);
        fh.addCharacter(krobus);

        if (lily != null)
            lily.faceGeneralDirection(marlon.Position);
        Game1.player.faceGeneralDirection(marlon.Position);

        int arrivedCount = 0;
        void OnOneVisitorArrived()
        {
            arrivedCount++;
            if (arrivedCount < 3)
                return;

            fh.characters.Remove(marlon);
            fh.characters.Remove(wizard);
            fh.characters.Remove(krobus);
            PlayMarlonOrderArrival(fh, stage, lily, marlonSpot, wizardSpot, krobusSpot, saveData, saveCallback);
        }

        WalkVisitorToSpot(fh, marlon, marlonSpot, OnOneVisitorArrived);
        WalkVisitorToSpot(fh, wizard, wizardSpot, OnOneVisitorArrived);
        WalkVisitorToSpot(fh, krobus, krobusSpot, OnOneVisitorArrived);
    }

    private static void WalkVisitorToSpot(FarmHouse fh, NPC visitor, Point targetTile, Action onArrived)
    {
        visitor.Speed = 2;
        visitor.farmerPassesThrough = true;
        Action once = CutsceneMovementWatchdog.Register(visitor, fh, targetTile, onArrived, timeoutTicks: 180);

        visitor.controller = new PathFindController(
            visitor,
            fh,
            targetTile,
            0,
            (_, _) => once()
        );

        if (visitor.controller.pathToEndPoint == null || visitor.controller.pathToEndPoint.Count == 0)
        {
            visitor.controller = null;
            visitor.Position = new Vector2(targetTile.X * Game1.tileSize, targetTile.Y * Game1.tileSize);
            once();
        }
    }

    private void PlayMarlonOrderArrival(
        FarmHouse fh,
        Point stage,
        NPC? lily,
        Point marlonSpot,
        Point wizardSpot,
        Point krobusSpot,
        RomanceSaveData saveData,
        Action saveCallback)
    {
        var actors = new List<(string ActorName, Point Tile, int Facing)>
        {
            ("Marlon", marlonSpot, 0),
            ("Wizard", wizardSpot, 0),
            ("Krobus", krobusSpot, 0)
        };

        var lines = new List<(string ActorName, string Text)>
        {
            ("Marlon", _i18n.Get("truth.1").ToString()),
            ("Wizard", _i18n.Get("truth.2").ToString()),
            ("Marlon", _i18n.Get("truth.3").ToString()),
            ("Krobus", _i18n.Get("truth.4").ToString()),
            ("Wizard", _i18n.Get("truth.5").ToString())
        };

        Core.NativeEventRunner.RunDialogueEvent(
            fh,
            "echos",
            Game1.player.TilePoint,
            2,
            actors,
            lines,
            onFinished: () =>
            {
                DelayedAction.functionAfterDelay(() =>
                {
                    if (Game1.currentLocation != fh)
                        return;

                    Response[] choices =
                    {
                        new("protect", _i18n.Get("truth.choice.protect")),
                        new("angry", _i18n.Get("truth.choice.angry")),
                        new("calm", _i18n.Get("truth.choice.calm"))
                    };

                    fh.createQuestionDialogue(_i18n.Get("truth.choice.prompt"), choices, (_, answer) =>
                    {
                        string replyKey = answer switch
                        {
                            "protect" => "truth.reply.protect",
                            "angry" => "truth.reply.angry",
                            _ => "truth.reply.calm"
                        };
                        string replyActor = answer == "angry" ? "Wizard" : (answer == "calm" ? "Krobus" : "Marlon");

                        DelayedAction.functionAfterDelay(() =>
                        {
                            Core.NativeEventRunner.RunDialogueEvent(
                                fh,
                                "echos",
                                Game1.player.TilePoint,
                                2,
                                actors,
                                new[] { (replyActor, _i18n.Get(replyKey).ToString()) },
                                onFinished: () =>
                                {
                                    if (lily != null)
                                    {
                                        Point bed = fh.GetPlayerBedSpot();
                                        Point besideBed = MinesProgressionService.FindClearIndoorTile(fh, new Point(Math.Max(2, bed.X - 2), bed.Y + 1));
                                        lily.IsInvisible = false;
                                        lily.farmerPassesThrough = true;
                                        lily.currentLocation = fh;
                                        lily.Position = new Vector2(besideBed.X, besideBed.Y) * Game1.tileSize;
                                        lily.FacingDirection = 2;
                                        if (!fh.characters.Contains(lily))
                                            fh.addCharacter(lily);
                                    }

                                    saveData.TruthCutsceneSeen = true;
                                    StoryTimeline.EndCutscene(saveData, StoryStep.CareQuests, saveCallback);
                                }
                            );
                        }, 1);
                    });
                }, 100);
            }
        );
    }

    private static Point FindClearBedroomStage(FarmHouse fh)
    {
        Point bed = fh.GetPlayerBedSpot();
        return MinesProgressionService.FindClearIndoorTile(fh, new Point(Math.Max(3, bed.X - 3), bed.Y + 2));
    }

    private static NPC CreateVisitor(string name, string spriteAsset, Vector2 tile)
    {
        NPC? realNpc = Game1.getCharacterFromName(name);
        string finalSprite = realNpc?.Sprite?.textureName?.Value ?? spriteAsset;
        AnimatedSprite sprite = new(finalSprite, 0, 16, 32);
        Microsoft.Xna.Framework.Graphics.Texture2D? portrait = realNpc?.Portrait;
        if (portrait == null)
        {
            try { portrait = Game1.content.Load<Microsoft.Xna.Framework.Graphics.Texture2D>($"Portraits\\{name}"); }
            catch { /* fallback */ }
        }

        return new NPC(sprite, tile * Game1.tileSize, "FarmHouse", 0, name, false, portrait)
        {
            displayName = realNpc?.displayName ?? name,
            Breather = true,
            farmerPassesThrough = true
        };
    }
}