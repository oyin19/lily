using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.Recovery;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Buffs;
using StardewValley.Locations;
using StardewValley.Monsters;
using StardewValley.Objects;
using StardewValley.Pathfinding;
using StardewValley.Quests;

namespace LilyYourFarmmatePlus.Features.Story;

public sealed class MinesProgressionService
{
    public const string AnonymousMailId = "AsrorEllen.AnonymousMinesLetter";
    public const string MainStoryQuestId = "AsrorEllen.MainStory";
    private const int MinTriggerTotalDays = 5; // Spring 6 (avoids Spring 5 Marnie pet cutscene)
    private const int BribeAmount = 5000;
    private const int DwarfRansomPrice = 100000;

    private readonly ITranslationHelper _i18n;
    private readonly CompanionSpawner _spawner;
    private readonly RecoveryRoutineService _recoveryService;
    private Action? _pendingMineScene;
    private int _pendingSceneDelayTicks;
    private int _delayedFloor1Part2Ticks;

    private sealed record SealFloorDef(int Floor, string GuardianName, string SpriteAsset, string ReqText, (string ItemId, int Count, string Label)[] Reqs);
    private static readonly Dictionary<int, SealFloorDef> SealFloors = new()
    {
        [10]  = new(10,  "Krobus", "Characters\\Krobus", "5 Slime & 3 Copper Ore",          new[] { ("(O)766", 5, "Slime"), ("(O)378", 3, "Copper Ore") }),
        [20]  = new(20,  "Krobus", "Characters\\Krobus", "3 Cave Carrot & 2 Quartz",        new[] { ("(O)78", 3, "Cave Carrot"), ("(O)80", 2, "Quartz") }),
        [30]  = new(30,  "Krobus", "Characters\\Krobus", "3 Bat Wing & 2 Earth Crystal",    new[] { ("(O)767", 3, "Bat Wing"), ("(O)86", 2, "Earth Crystal") }),
        [50]  = new(50,  "Krobus", "Characters\\Krobus", "5 Iron Ore & 2 Frozen Tear",      new[] { ("(O)380", 5, "Iron Ore"), ("(O)84", 2, "Frozen Tear") }),
        [70]  = new(70,  "Krobus", "Characters\\Krobus", "3 Void Essence & 3 Iron Ore",     new[] { ("(O)769", 3, "Void Essence"), ("(O)380", 3, "Iron Ore") }),
        [90]  = new(90,  "Krobus", "Characters\\Krobus", "5 Gold Ore & 2 Fire Quartz",      new[] { ("(O)384", 5, "Gold Ore"), ("(O)82", 2, "Fire Quartz") }),
        [100] = new(100, "Krobus", "Characters\\Krobus", "3 Solar Essence & 5 Gold Ore",    new[] { ("(O)768", 3, "Solar Essence"), ("(O)384", 5, "Gold Ore") }),
        [110] = new(110, "Krobus", "Characters\\Krobus", "3 Solar Essence & 3 Void Essence",new[] { ("(O)768", 3, "Solar Essence"), ("(O)769", 3, "Void Essence") })
    };
    private NPC? _activeSealGuardian;
    private int _activeSealGuardianFloor;
    private NPC? _busStopCallerKrobus;

    private bool _floor4WaitingClear;
    private int _floor4InitialMonsters;
    private Action? _floor4ClearCallback;
    private NPC? _activeFloor4Krobus;
    private Action? _activeFloor4TalkAction;

    private bool _floor81ArenaActive;
    private bool _antiMagicDrainActive;
    private int _drainTickCounter;
    private Ring? _suppressedLeftRing;
    private Ring? _suppressedRightRing;
    private readonly List<Monster> _floor81ArenaMonsters = new();

    public MinesProgressionService(ITranslationHelper i18n, CompanionSpawner spawner, RecoveryRoutineService recoveryService)
    {
        _i18n = i18n;
        _spawner = spawner;
        _recoveryService = recoveryService;
    }

    public void OnUpdateTicked(RomanceSaveData data, Action saveCallback)
    {
        if (!Context.IsWorldReady)
            return;

        if (Game1.currentLocation?.Name == "BusStop" && !data.BusStopKrobusSeen && _busStopCallerKrobus != null
            && !Game1.eventUp && Game1.CurrentEvent == null && !Game1.dialogueUp && !CutsceneSequencer.IsBusy
            && Game1.activeClickableMenu == null && !Game1.fadeToBlack && Game1.fadeToBlackAlpha <= 0.05f)
        {
            if (Game1.player.TilePoint.X >= 17 || Vector2.Distance(Game1.player.Tile, _busStopCallerKrobus.Tile) <= 5f)
            {
                data.BusStopKrobusSeen = true;
                saveCallback();
                NPC krobus = _busStopCallerKrobus;
                _busStopCallerKrobus = null;
                WalkNpcThenTalk(Game1.currentLocation, krobus, Game1.player.TilePoint + new Point(1, 0), () =>
                {
                    krobus.doEmote(Character.exclamationEmote);
                    RunBusStopKrobusDialogue(Game1.currentLocation, krobus);
                });
            }
        }

        if (Game1.currentLocation?.Name == "Mountain" && data.BusStopKrobusSeen && !data.LakeWizardSeen && data.StoryStage <= 1
            && !Game1.eventUp && Game1.CurrentEvent == null && !Game1.dialogueUp && !CutsceneSequencer.IsBusy
            && Game1.activeClickableMenu == null && !Game1.fadeToBlack && Game1.fadeToBlackAlpha <= 0.05f
            && Game1.player.TilePoint.X >= 42)
        {
            data.LakeWizardSeen = true;
            saveCallback();
            TriggerLakeWizardOrWitchScene(Game1.currentLocation);
        }

        if (_pendingMineScene != null && !Game1.eventUp && Game1.CurrentEvent == null && !Game1.dialogueUp && !CutsceneSequencer.IsBusy && !StoryTimeline.IsCutsceneRunning
            && !Game1.fadeToBlack && Game1.fadeToBlackAlpha <= 0.05f && Game1.activeClickableMenu == null)
        {
            _pendingSceneDelayTicks++;
            if (_pendingSceneDelayTicks >= 15)
            {
                Action run = _pendingMineScene;
                _pendingMineScene = null;
                _pendingSceneDelayTicks = 0;
                run();
            }
        }

        if (_delayedFloor1Part2Ticks > 0 && !Game1.eventUp && !Game1.dialogueUp && Game1.activeClickableMenu == null && Game1.currentLocation is MineShaft)
        {
            _delayedFloor1Part2Ticks--;
            if (_delayedFloor1Part2Ticks == 0)
            {
                Game1.playSound("cavedrip");
                Game1.drawObjectDialogue(_i18n.Get("mines.floor1.narrator.part2"));
            }
        }

        if (_floor4WaitingClear && Game1.activeClickableMenu == null)
        {
            if (Game1.currentLocation is not MineShaft f4 || f4.mineLevel != 4)
            {
                _floor4WaitingClear = false;
                _floor4ClearCallback = null;
            }
            else if (!f4.characters.OfType<Monster>().Any())
            {
                _floor4WaitingClear = false;
                Action? cb = _floor4ClearCallback;
                _floor4ClearCallback = null;
                cb?.Invoke();
            }
        }

        if (_activeFloor4Krobus != null && _activeFloor4TalkAction != null
            && Game1.activeClickableMenu == null && !Game1.dialogueUp && !CutsceneSequencer.IsBusy)
        {
            if (Game1.currentLocation != _activeFloor4Krobus.currentLocation)
            {
                _activeFloor4Krobus = null;
                _activeFloor4TalkAction = null;
            }
            else if (Vector2.Distance(Game1.player.Tile, _activeFloor4Krobus.Tile) <= 3.2f)
            {
                Action talk = _activeFloor4TalkAction;
                _activeFloor4TalkAction = null;
                _activeFloor4Krobus = null;
                talk();
            }
        }

        if (_floor81ArenaActive && Game1.activeClickableMenu == null)
        {
            if (Game1.currentLocation is not MineShaft ms || ms.mineLevel != 81)
            {
                EndFloor81Arena(ejectToStorm: false);
                return;
            }

            if (Game1.player.health <= 15)
            {
                Game1.player.health = 1;
                data.Floor81FairyPending = true;
                data.CountdownDaysLeft = 3;
                saveCallback();
                EndFloor81Arena(ejectToStorm: true);
                return;
            }

            if (_antiMagicDrainActive)
            {
                _drainTickCounter++;
                if (_drainTickCounter >= 120)
                {
                    _drainTickCounter = 0;
                    if (Game1.player.health > 16)
                    {
                        Game1.player.health = Math.Max(16, Game1.player.health - 3);
                        Game1.playSound("debuffHit");
                    }
                    ApplyAntiMagicDebuff(isNoRingPenalty: true);
                }
            }

            _floor81ArenaMonsters.RemoveAll(m => m.Health <= 0 || !ms.characters.Contains(m));
            if (_floor81ArenaMonsters.Count == 0)
            {
                EndFloor81Arena(ejectToStorm: true);
            }
        }
    }

    public void OnAssetRequested(AssetRequestedEventArgs e)
    {
        if (e.NameWithoutLocale.IsEquivalentTo("Data/Mail"))
        {
            e.Edit(asset =>
            {
                var data = asset.AsDictionary<string, string>().Data;
                data[AnonymousMailId] = _i18n.Get("mail.anonymous");
            });
        }
    }

    public void OnDayStarted(RomanceSaveData data, Action saveCallback)
    {
        RestoreSuppressedRings();
        _floor81ArenaActive = false;
        _antiMagicDrainActive = false;

        if (data.Floor81FairyPending && Game1.player != null)
        {
            Game1.player.health = Game1.player.maxHealth;
            Game1.player.Stamina = Game1.player.MaxStamina;
        }

        // Send anonymous mystery letter starting Day 6 (TotalDays >= 5)
        if (!data.AnonymousMailSent && Game1.Date.TotalDays >= MinTriggerTotalDays && Game1.player != null)
        {
            data.AnonymousMailSent = true;
            if (!Game1.player.mailReceived.Contains(AnonymousMailId) && !Game1.player.mailbox.Contains(AnonymousMailId))
                Game1.player.mailbox.Add(AnonymousMailId);
            saveCallback();
        }

        if (data.StoryStage < 2 && data.CountdownDaysLeft > 0)
        {
            data.CountdownDaysLeft--;
            saveCallback();

            if (data.CountdownDaysLeft > 0)
            {
                string msg = _i18n.Get("countdown.morning", new { days = data.CountdownDaysLeft });
                Game1.addHUDMessage(new HUDMessage(msg, HUDMessage.error_type));
                AddOrReplaceJournalQuest(MainStoryQuestId, _i18n.Get("journal.countdown.title"), _i18n.Get("journal.countdown.desc"));
            }
            else
            {
                Game1.playSound("coldSpell");
                Game1.drawObjectDialogue(_i18n.Get("countdown.expired"));
                AddOrReplaceJournalQuest(MainStoryQuestId, _i18n.Get("journal.dwarf.title"), _i18n.Get("journal.dwarf.desc"));
            }
        }
    }

    public void OnPlayerWarped(GameLocation newLocation, RomanceSaveData data, Action saveCallback)
    {
        _activeSealGuardian = null;
        _activeSealGuardianFloor = 0;
        _busStopCallerKrobus = null;
        _activeFloor4Krobus = null;
        _activeFloor4TalkAction = null;

        if (newLocation is FarmHouse fh && data.Floor81FairyPending)
        {
            data.Floor81FairyPending = false;
            saveCallback();
            _pendingMineScene = () => TriggerMorningKrobusBedsideCutscene(fh);
            return;
        }

        if (newLocation.Name == "BusStop" && !data.BusStopKrobusSeen && data.StoryStage <= 1 && Game1.Date.TotalDays >= MinTriggerTotalDays)
        {
            Point roadSpot = FindOpenFloorTile(newLocation, new Point(22, 23));
            NPC caller = SpawnTempNpc(newLocation, "Krobus", "Characters\\Krobus", new Vector2(roadSpot.X, roadSpot.Y));
            caller.FacingDirection = 3;
            caller.doEmote(Character.exclamationEmote);
            LilyFinder.ShowBubble(caller, "Psst! Over here!");
            _busStopCallerKrobus = caller;
            return;
        }

        if (newLocation.Name == "Mine" && !data.MineEntranceSeen && data.StoryStage <= 1)
        {
            if (!Game1.player.eventsSeen.Contains("900553"))
            {
                Game1.player.eventsSeen.Add("900553");
                if (!Game1.player.Items.Any(i => i is StardewValley.Tools.MeleeWeapon))
                    Game1.player.addItemByMenuIfNecessary(ItemRegistry.Create("(W)0"));
            }
            if (Game1.eventUp && Game1.CurrentEvent != null)
                Game1.CurrentEvent.exitEvent();

            data.MineEntranceSeen = true;
            saveCallback();
            _pendingMineScene = () =>
            {
                Point lobbySpot = Core.LocationAnchorResolver.GetMineLobbySpot();
                Point marlonSpot = FindOpenFloorTile(newLocation, new Point(lobbySpot.X, Math.Max(1, lobbySpot.Y - 2)));
                bool isVeteran = Game1.player.deepestMineLevel >= 120;
                string key = isVeteran ? "mines.entrance.veteran" : "mines.entrance.rookie";

                Core.NativeEventRunner.RunDialogueEvent(
                    newLocation,
                    "echos",
                    lobbySpot,
                    0,
                    new[] { ("Marlon", marlonSpot, 2) },
                    new[] { ("Marlon", _i18n.Get(key).ToString()) }
                );
            };
            return;
        }

        if (newLocation is not MineShaft mine)
            return;

        int level = mine.mineLevel;

        if (!data.Floor1Heard && level >= 1 && level < 10 && data.StoryStage == 0)
        {
            data.Floor1Heard = true;
            data.StoryStage = 1;
            saveCallback();
            _pendingMineScene = () =>
            {
                Game1.playSound("cavedrip");
                bool isVeteran = Game1.player.deepestMineLevel >= 120;
                Game1.drawObjectDialogue(_i18n.Get(isVeteran ? "mines.floor1.narrator.veteran" : "mines.floor1.narrator.rookie"));
                Game1.afterDialogues = () =>
                {
                    _delayedFloor1Part2Ticks = 240;
                    AddOrReplaceJournalQuest(MainStoryQuestId, _i18n.Get("journal.mines.title"), _i18n.Get("journal.mines.desc"));
                };
            };
            return;
        }

        if (!data.Floor4KrobusDone && level == 4 && data.StoryStage <= 1)
        {
            _floor4InitialMonsters = Math.Max(1, mine.characters.OfType<Monster>().Count());
            _floor4WaitingClear = true;
            _floor4ClearCallback = () =>
            {
                Point ladderSpot = FindOpenFloorTile(mine, new Point((int)mine.tileBeneathLadder.X + 1, (int)mine.tileBeneathLadder.Y));
                NPC krobus = SpawnTempNpc(mine, "Krobus", "Characters\\Krobus", new Vector2(ladderSpot.X, ladderSpot.Y));
                PlayWizardTeleportEffect(mine, krobus.Position);
                Game1.playSound("stairsdown");
                Game1.showGlobalMessage(_i18n.Get("floor4.ladder.notif"));

                _activeFloor4Krobus = krobus;
                _activeFloor4TalkAction = () =>
                {
                    data.Floor4KrobusDone = true;
                    saveCallback();
                    if (Game1.player != null)
                        krobus.faceGeneralDirection(Game1.player.Position);
                    krobus.doEmote(Character.exclamationEmote);
                    LilyFinder.Say(krobus, _i18n.Get("mines.floor4.krobus", new { count = _floor4InitialMonsters }));
                    CutsceneSequencer.TrackSpeaker(krobus);
                    CutsceneSequencer.Enqueue(() =>
                    {
                        Game1.playSound("questcomplete");

                        if (SealFloors.TryGetValue(10, out SealFloorDef? f10))
                        {
                            string t10 = _i18n.Get("seal.quest.title", new { floor = 10 });
                            string d10 = _i18n.Get("seal.quest.desc", new { floor = 10, req = f10.ReqText });
                            AddOrReplaceJournalQuest(MainStoryQuestId, t10, d10);
                        }

                        PlayWizardTeleportEffect(mine, krobus.Position);
                        mine.characters.Remove(krobus);
                    });
                };
            };
            return;
        }

        if (data.StoryStage <= 1 && SealFloors.TryGetValue(level, out SealFloorDef? sealDef) && !data.ClearedSealFloors.Contains(level))
        {
            data.ActiveSealFloor = level;
            saveCallback();
            _pendingMineScene = () =>
            {
                NPC? existing = mine.characters.FirstOrDefault(c => c.Name == "Krobus");
                if (existing != null)
                {
                    existing.farmerPassesThrough = false;
                    _activeSealGuardian = existing;
                    _activeSealGuardianFloor = level;
                    return;
                }

                Point playerTile = Game1.player?.TilePoint ?? new Point((int)mine.tileBeneathLadder.X, (int)mine.tileBeneathLadder.Y);
                Point ladderSpot = FindOpenFloorTile(mine, new Point(playerTile.X + 2, playerTile.Y), 5);
                NPC guardian = SpawnTempNpc(mine, sealDef.GuardianName, sealDef.SpriteAsset, new Vector2(ladderSpot.X, ladderSpot.Y));
                _activeSealGuardian = guardian;
                _activeSealGuardianFloor = level;
                PlaceSimpleKrobusFurniture(mine, guardian.Tile);
                string title = _i18n.Get("seal.quest.title", new { floor = level });
                string desc = _i18n.Get("seal.quest.desc", new { floor = level, req = sealDef.ReqText });
                AddOrReplaceJournalQuest(MainStoryQuestId, title, desc);
                UpdateLiveSealQuestProgress(data);

                if (Game1.player != null)
                    guardian.faceGeneralDirection(Game1.player.Position);
                guardian.doEmote(Character.questionMarkEmote);
                LilyFinder.Say(guardian, _i18n.Get("seal.guardian.ask", new { name = sealDef.GuardianName, floor = level, req = sealDef.ReqText }));
                CutsceneSequencer.TrackSpeaker(guardian);
            };
            return;
        }

        if (!data.Floor40Done && level >= 40 && level < 60 && data.StoryStage <= 1)
        {
            EnsureStormOnce();
            data.Floor40Done = true;
            saveCallback();
            _pendingMineScene = () => TriggerFloor40BribeScene(mine, data, saveCallback);
            return;
        }

        if (!data.Floor60KrobusDone && level >= 60 && level < 80 && data.StoryStage <= 1)
        {
            data.Floor60KrobusDone = true;
            saveCallback();
            _pendingMineScene = () =>
            {
                Game1.changeMusicTrack("echos");
                Point spot = FindOpenFloorTile(mine, new Point((int)mine.tileBeneathLadder.X + 2, (int)mine.tileBeneathLadder.Y));
                NPC krobus = SpawnTempNpc(mine, "Krobus", "Characters\\Krobus", new Vector2(spot.X, spot.Y));
                Game1.playSound("shadowpeep");
                LilyFinder.Say(krobus, _i18n.Get("mines.floor60.krobus"));
                CutsceneSequencer.TrackSpeaker(krobus);
                CutsceneSequencer.Enqueue(() =>
                {
                    WalkNpcThenTeleportOut(mine, krobus, spot + new Point(2, 0), () => Game1.changeMusicTrack("none"));
                });
            };
            return;
        }

        if (!data.Floor80Seen && level == 80 && data.StoryStage <= 1)
        {
            data.Floor80Seen = true;
            saveCallback();
            _pendingMineScene = () => TriggerFloor80SilentMarlon(mine);
            return;
        }

        if (!data.Floor80MarlonDone && level >= 81 && level < 120 && data.StoryStage <= 1)
        {
            EnsureStormOnce();
            data.Floor80MarlonDone = true;
            data.Floor81FairyPending = true;
            data.CountdownDaysLeft = 3;
            saveCallback();
            _pendingMineScene = () => TriggerFloor81MarlonArena(mine, data);
        }
    }

    public void UpdateLiveSealQuestProgress(RomanceSaveData data)
    {
        if (Game1.player == null || data.ActiveSealFloor <= 0 || !SealFloors.TryGetValue(data.ActiveSealFloor, out SealFloorDef? def))
            return;

        if (data.ClearedSealFloors.Contains(data.ActiveSealFloor))
            return;

        Quest? active = Game1.player.questLog.FirstOrDefault(q => q.id.Value == MainStoryQuestId);
        if (active == null)
            return;

        List<string> parts = new();
        foreach (var req in def.Reqs)
        {
            int have = Math.Min(req.Count, Game1.player.Items.CountId(req.ItemId));
            parts.Add($"{req.Label}: {have}/{req.Count}");
        }
        string progress = string.Join(" | ", parts);
        if (active.currentObjective != progress)
            active.currentObjective = progress;
    }

    public bool TryInteractWithSealGuardian(RomanceSaveData data, Action saveCallback)
    {
        NPC? guardian = _activeSealGuardian;
        if (guardian == null || _activeSealGuardianFloor <= 0 || Game1.player == null)
            return false;

        if (guardian.currentLocation != Game1.player.currentLocation)
            return false;

        if (Vector2.Distance(guardian.Tile, Game1.player.Tile) > 2.2f)
            return false;

        if (!SealFloors.TryGetValue(_activeSealGuardianFloor, out SealFloorDef? def))
            return false;

        bool hasAll = def.Reqs.All(r => Game1.player.Items.CountId(r.ItemId) >= r.Count);
        if (!hasAll)
        {
            LilyFinder.Say(guardian, _i18n.Get("seal.guardian.ask", new { name = def.GuardianName, floor = def.Floor, req = def.ReqText }));
            CutsceneSequencer.TrackSpeaker(guardian);
            return true;
        }

        foreach (var r in def.Reqs)
            Game1.player.Items.ReduceId(r.ItemId, r.Count);

        data.ClearedSealFloors.Add(def.Floor);
        data.ActiveSealFloor = 0;
        saveCallback();

        // Advance the single flowing journal entry to the next descend milestone!
        string nextTitle = data.CountdownDaysLeft > 0 ? _i18n.Get("journal.countdown.title") : _i18n.Get("journal.descend.title");
        string nextDesc = data.CountdownDaysLeft > 0 ? _i18n.Get("journal.countdown.desc") : _i18n.Get("journal.descend.desc");
        AddOrReplaceJournalQuest(MainStoryQuestId, nextTitle, nextDesc);

        Game1.playSound("secret1");
        _activeSealGuardian = null;
        _activeSealGuardianFloor = 0;

        LilyFinder.Say(guardian, _i18n.Get("seal.guardian.done", new { name = def.GuardianName, floor = def.Floor }));
        CutsceneSequencer.TrackSpeaker(guardian);
        CutsceneSequencer.Enqueue(() =>
        {
            if (guardian.currentLocation != null)
                WalkNpcThenTeleportOut(guardian.currentLocation, guardian, guardian.TilePoint + new Point(2, 0));
        });
        return true;
    }

    public bool TryDwarfRansomInteraction(RomanceSaveData data, Action saveCallback)
    {
        if (data.StoryStage >= 2 || data.CountdownDaysLeft != 0 || Game1.currentLocation == null)
            return false;

        Response[] choices =
        {
            new("buy", _i18n.Get("dwarf.choice.buy", new { price = DwarfRansomPrice })),
            new("leave", _i18n.Get("dwarf.choice.leave"))
        };

        Game1.currentLocation.createQuestionDialogue(
            _i18n.Get("dwarf.ransom.prompt", new { price = DwarfRansomPrice }),
            choices,
            (_, answer) =>
            {
                if (answer != "buy" || Game1.player == null)
                    return;

                if (Game1.player.Money < DwarfRansomPrice)
                {
                    Game1.addHUDMessage(new HUDMessage(_i18n.Get("dwarf.not-enough-gold"), HUDMessage.error_type));
                    return;
                }

                Game1.player.Money -= DwarfRansomPrice;
                data.StoryStage = 2;
                data.WasBoughtFromDwarf = true;
                data.CountdownDaysLeft = -1;
                saveCallback();

                NPC? npc = _spawner.EnsureSpawned(data, forceSpawn: true);
                if (npc != null)
                    _recoveryService.PlaceOnBedInFarmHouse(npc);

                Game1.playSound("purchase");
                Game1.drawObjectDialogue(_i18n.Get("dwarf.bought.narration"));
                AddOrReplaceJournalQuest(MainStoryQuestId, _i18n.Get("journal.q1.title"), _i18n.Get("journal.q1.desc"));
            }
        );

        return true;
    }

    public static void AddJournalQuest(string title, string description)
    {
        AddOrReplaceJournalQuest(MainStoryQuestId, title, description);
    }

    public static void AddOrReplaceJournalQuest(string id, string title, string description)
    {
        if (Game1.player == null)
            return;

        // Clean up any legacy split quest IDs so only 1 unified journal entry remains
        for (int i = Game1.player.questLog.Count - 1; i >= 0; i--)
        {
            string? oldId = Game1.player.questLog[i]?.id.Value;
            if (oldId != null && oldId.StartsWith("AsrorEllen.", StringComparison.Ordinal) && oldId != id)
                Game1.player.questLog.RemoveAt(i);
        }

        Quest? existing = Game1.player.questLog.FirstOrDefault(q => q.id.Value == id);
        if (existing != null)
        {
            existing.questTitle = title;
            existing.questDescription = description;
            existing.currentObjective = description;
            existing.showNew.Value = true;
            return;
        }

        Quest q = new()
        {
            id = { Value = id },
            questTitle = title,
            questDescription = description,
            currentObjective = description,
            showNew = { Value = true },
            canBeCancelled = { Value = false }
        };
        Game1.player.questLog.Add(q);
        Game1.playSound("questcomplete");
    }

    private void TriggerFloor40BribeScene(MineShaft mine, RomanceSaveData data, Action saveCallback)
    {
        if (Game1.player == null)
            return;

        Game1.changeMusicTrack("echos");
        NPC henchman = SpawnTempNpc(mine, "Henchman", "Characters\\Henchman", Game1.player.Tile + new Vector2(2, 0));
        Game1.playSound("coldSpell");

        Game1.player.health = 1;
        Game1.flashAlpha = 0.6f;

        LilyFinder.Say(henchman, _i18n.Get("mines.floor40.intro"));
        CutsceneSequencer.TrackSpeaker(henchman);
        CutsceneSequencer.Enqueue(() =>
        {
            if (Game1.currentLocation == null)
                return;

            Response[] choices =
            {
                new("refuse", _i18n.Get("mines.floor40.choice.refuse")),
                new("bribe", _i18n.Get("mines.floor40.choice.bribe", new { gold = BribeAmount }))
            };

            Game1.currentLocation.createQuestionDialogue(
                _i18n.Get("mines.floor40.question"),
                choices,
                (_, answer) =>
                {
                    if (answer == "bribe" && Game1.player != null)
                    {
                        data.TookBribe = true;
                        Game1.player.Money += BribeAmount;
                        saveCallback();
                        Game1.playSound("money");
                        LilyFinder.Say(henchman, _i18n.Get("mines.floor40.bribe-taken"));
                        CutsceneSequencer.TrackSpeaker(henchman);
                    }
                    else
                    {
                        LilyFinder.Say(henchman, _i18n.Get("mines.floor40.refused"));
                        CutsceneSequencer.TrackSpeaker(henchman);
                    }

                    CutsceneSequencer.Enqueue(() =>
                    {
                        mine.characters.Remove(henchman);
                        Game1.drawObjectDialogue(_i18n.Get("mines.floor40.blackout"));
                        CutsceneSequencer.Enqueue(() => EjectToStormyMountain1AM(), delayTicks: 25);
                    }, delayTicks: 25);
                }
            );
        }, delayTicks: 25);
    }

    private void TriggerFloor80SilentMarlon(MineShaft mine)
    {
        Game1.changeMusicTrack("echos");
        Point centerTile = FindOpenFloorTile(mine, new Point((int)mine.tileBeneathLadder.X, (int)mine.tileBeneathLadder.Y + 3));
        NPC marlon = SpawnTempNpc(mine, "Marlon", "Characters\\Marlon", new Vector2(centerTile.X, centerTile.Y));
        marlon.FacingDirection = 0;

        if (Game1.player != null)
            marlon.faceGeneralDirection(Game1.player.Position);
        marlon.doEmote(Character.exclamationEmote);
        marlon.jump();

        LilyFinder.Say(marlon, _i18n.Get("mines.floor80.marlon-silent"));
        CutsceneSequencer.TrackSpeaker(marlon);
        CutsceneSequencer.Enqueue(() =>
        {
            Point exitTile = FindOpenFloorTile(mine, centerTile + new Point(0, 2));
            WalkNpcThenTeleportOut(mine, marlon, exitTile, () => Game1.changeMusicTrack("none"));
        }, delayTicks: 25);
    }

    private void TriggerFloor81MarlonArena(MineShaft mine, RomanceSaveData data)
    {
        if (Game1.player == null)
            return;

        Game1.changeMusicTrack("echos");

        Point center = Game1.player.TilePoint;
        for (int dx = -5; dx <= 5; dx++)
        {
            for (int dy = -5; dy <= 5; dy++)
            {
                Vector2 tile = new(center.X + dx, center.Y + dy);
                if (mine.Objects.ContainsKey(tile))
                    mine.Objects.Remove(tile);
            }
        }

        Game1.playSound("thunder");

        bool hasRing = Game1.player.leftRing.Value != null || Game1.player.rightRing.Value != null;
        string marlonLine = data.TookBribe
            ? _i18n.Get("mines.floor80.marlon.bribed")
            : _i18n.Get("mines.floor80.marlon.honest");
        string antiMagicLine = hasRing
            ? _i18n.Get("mines.floor81.anti-magic.ring")
            : _i18n.Get("mines.floor81.anti-magic.noring");

        Point marlonTile = FindOpenFloorTile(mine, Game1.player.TilePoint + new Point(1, 0));
        Core.NativeEventRunner.RunDialogueEvent(
            mine,
            "echos",
            Game1.player.TilePoint,
            1,
            new[] { ("Marlon", marlonTile, 3) },
            new[]
            {
                ("Marlon", marlonLine),
                ("Marlon", antiMagicLine)
            },
            onFinished: () =>
            {
                CutsceneSequencer.Enqueue(() =>
                {
                    if (Game1.player == null)
                        return;

                    Game1.player.health = Math.Max(1, Game1.player.health / 2);

                    if (hasRing)
                    {
                        SuppressRings();
                        _antiMagicDrainActive = false;
                    }
                    else
                    {
                        _antiMagicDrainActive = true;
                        _drainTickCounter = 0;
                    }

                    ApplyAntiMagicDebuff(isNoRingPenalty: !hasRing);

                    _floor81ArenaMonsters.Clear();
                    int[,] offsets = { { -3, -2 }, { 3, -2 }, { -3, 2 }, { 3, 2 }, { 0, -3 }, { 0, 3 }, { -4, 0 }, { 4, 0 } };
                    for (int i = 0; i < offsets.GetLength(0); i++)
                    {
                        Point openTile = FindOpenMonsterTile(mine, center, offsets[i, 0], offsets[i, 1]);
                        Vector2 pos = new Vector2(openTile.X, openTile.Y) * Game1.tileSize;
                        Monster m = i % 2 == 0 ? new ShadowBrute(pos) : new ShadowShaman(pos);
                        m.DamageToFarmer = Math.Max(1, (int)Math.Round(m.DamageToFarmer * 1.2f));
                        m.resilience.Value = Math.Max(4, m.resilience.Value * 2);
                        mine.characters.Add(m);
                        _floor81ArenaMonsters.Add(m);
                    }

                    _floor81ArenaActive = true;
                    Game1.playSound("monsterdead");
                    Game1.addHUDMessage(new HUDMessage(_i18n.Get("countdown.started"), HUDMessage.error_type));
                    AddOrReplaceJournalQuest(MainStoryQuestId, _i18n.Get("journal.countdown.title"), _i18n.Get("journal.countdown.desc"));
                }, delayTicks: 45);
            }
        );
    }

    private void EndFloor81Arena(bool ejectToStorm)
    {
        _floor81ArenaActive = false;
        _antiMagicDrainActive = false;
        _floor81ArenaMonsters.Clear();
        RestoreSuppressedRings();

        if (ejectToStorm && Game1.player != null)
        {
            Game1.player.health = 1;
            DelayedAction.functionAfterDelay(() =>
            {
                Game1.drawObjectDialogue(_i18n.Get("mines.floor81.aftermath"));
                Game1.afterDialogues = () =>
                {
                    Game1.changeMusicTrack("none");
                    Game1.playSound("wand");
                    Game1.globalFadeToBlack(() => Game1.NewDay(0f));
                };
            }, 300);
        }
    }

    private void TriggerMorningKrobusBedsideCutscene(FarmHouse fh)
    {
        if (Game1.player == null)
            return;

        Point bedSpot = fh.GetPlayerBedSpot();
        Point bedside = FindClearIndoorTile(fh, new Point(Math.Max(2, bedSpot.X - 3), bedSpot.Y + 1));

        Core.NativeEventRunner.RunDialogueEvent(
            fh,
            "echos",
            Game1.player.TilePoint,
            3,
            new[] { ("Krobus", bedside, 1) },
            new[] { ("Krobus", _i18n.Get("fairy.morning.visit").ToString()) }
        );
    }

    public static Point FindClearIndoorTile(FarmHouse fh, Point preferred)
    {
        bool IsClear(Point p)
        {
            if (!fh.isTileOnMap(p.X, p.Y))
                return false;

            if (fh.getTileIndexAt(p.X, p.Y, "Back") == -1 || fh.getTileIndexAt(p.X, p.Y, "Buildings") != -1)
                return false;

            Rectangle tileRect = new(p.X * Game1.tileSize, p.Y * Game1.tileSize, Game1.tileSize, Game1.tileSize);
            return !fh.Objects.ContainsKey(new Vector2(p.X, p.Y))
                && !fh.furniture.Any(f => f.GetBoundingBox().Intersects(tileRect));
        }

        if (IsClear(preferred))
            return preferred;

        for (int r = 1; r <= 12; r++)
        {
            for (int ox = -r; ox <= r; ox++)
            {
                for (int oy = -r; oy <= r; oy++)
                {
                    Point p = new(preferred.X + ox, preferred.Y + oy);
                    if (IsClear(p))
                        return p;
                }
            }
        }

        Point entry = fh.getEntryLocation();
        return new Point(entry.X, Math.Max(3, entry.Y - 1));
    }

    public static void EnsureStormOnce()
    {
    }

    private static void EjectToStormyMountain1AM()
    {
        Game1.timeOfDay = 2500;
        EnsureStormOnce();
        ApplyAntiMagicDebuff(isNoRingPenalty: false);
        Game1.changeMusicTrack("none");
        Game1.playSound("thunder");
        Point mineExit = Core.LocationAnchorResolver.GetMineEntranceOutside();
        Game1.warpFarmer("Mountain", mineExit.X, mineExit.Y, 2);
    }

    private void SuppressRings()
    {
        if (Game1.player == null)
            return;

        if (Game1.player.leftRing.Value != null)
        {
            _suppressedLeftRing = Game1.player.leftRing.Value;
            _suppressedLeftRing.onUnequip(Game1.player);
            Game1.player.leftRing.Value = null;
        }
        if (Game1.player.rightRing.Value != null)
        {
            _suppressedRightRing = Game1.player.rightRing.Value;
            _suppressedRightRing.onUnequip(Game1.player);
            Game1.player.rightRing.Value = null;
        }
        Game1.playSound("debuffSpell");
    }

    private void RestoreSuppressedRings()
    {
        if (Game1.player == null)
            return;

        if (_suppressedLeftRing != null && Game1.player.leftRing.Value == null)
        {
            Game1.player.leftRing.Value = _suppressedLeftRing;
            _suppressedLeftRing.onEquip(Game1.player);
        }
        if (_suppressedRightRing != null && Game1.player.rightRing.Value == null)
        {
            Game1.player.rightRing.Value = _suppressedRightRing;
            _suppressedRightRing.onEquip(Game1.player);
        }
        _suppressedLeftRing = null;
        _suppressedRightRing = null;
    }

    private static void ApplyAntiMagicDebuff(bool isNoRingPenalty)
    {
        if (Game1.player == null)
            return;

        int currentDef = Math.Max(10, (int)Game1.player.buffs.Defense + (Game1.player.boots.Value?.defenseBonus.Value ?? 0));
        float defPenalty = -(float)Math.Ceiling(currentDef * 0.9f);

        Buff debuff = new(
            id: "AsrorEllen.AntiMagicCurse",
            displayName: "Anti-Magic Curse",
            duration: 30000,
            effects: new BuffEffects
            {
                Speed = { Value = -2f },
                Defense = { Value = defPenalty },
                Attack = { Value = isNoRingPenalty ? -4f : -2f }
            }
        );
        Game1.player.applyBuff(debuff);
    }

    private static Point FindOpenMonsterTile(MineShaft mine, Point center, int dx, int dy)
    {
        Point target = new(center.X + dx, center.Y + dy);
        if (mine.isTilePassable(new xTile.Dimensions.Location(target.X, target.Y), Game1.viewport) && !mine.Objects.ContainsKey(new Vector2(target.X, target.Y)))
            return target;

        for (int r = 1; r <= 4; r++)
        {
            for (int ox = -r; ox <= r; ox++)
            {
                for (int oy = -r; oy <= r; oy++)
                {
                    if (ox == 0 && oy == 0) continue;
                    Point p = new(center.X + ox, center.Y + oy);
                    if (mine.isTilePassable(new xTile.Dimensions.Location(p.X, p.Y), Game1.viewport) && !mine.Objects.ContainsKey(new Vector2(p.X, p.Y)))
                        return p;
                }
            }
        }
        return center + new Point(1, 0);
    }

    private static void WalkNpcThenTalk(GameLocation loc, NPC npc, Point targetTile, Action onArrived)
    {
        npc.controller = null;
        npc.Halt();
        npc.farmerPassesThrough = true;
        Point safeTarget = Core.MapTileHelper.FindSafeTileNear(loc, targetTile, 4);
        npc.Position = new Vector2(safeTarget.X * Game1.tileSize, safeTarget.Y * Game1.tileSize);
        if (Game1.player != null)
            npc.faceGeneralDirection(Game1.player.Position);
        npc.jump();
        onArrived();
    }

    private void RunBusStopKrobusDialogue(GameLocation busStop, NPC krobus)
    {
        if (Game1.player == null)
            return;

        Point krobusSpot = krobus.TilePoint;
        busStop.characters.Remove(krobus);

        Core.NativeEventRunner.RunDialogueEvent(
            busStop,
            "none",
            Game1.player.TilePoint,
            1,
            new[] { ("Krobus", krobusSpot, 3) },
            new[] { ("Krobus", _i18n.Get("busstop.krobus.intro").ToString()) },
            onFinished: () =>
            {
                DelayedAction.functionAfterDelay(() =>
                {
                    if (Game1.currentLocation != busStop)
                        return;

                    Response[] choices =
                    {
                        new("go", _i18n.Get("busstop.krobus.choice.go")),
                        new("later", _i18n.Get("busstop.krobus.choice.later"))
                    };
                    busStop.createQuestionDialogue(_i18n.Get("busstop.krobus.question"), choices, (_, answer) =>
                    {
                        AddOrReplaceJournalQuest(MainStoryQuestId, _i18n.Get("journal.floor4.title"), _i18n.Get("journal.floor4.desc"));
                        DelayedAction.functionAfterDelay(() =>
                        {
                            if (Game1.player == null)
                                return;

                            string replyKey = answer == "go" ? "busstop.krobus.go-reply" : "busstop.krobus.later-reply";
                            if (answer == "go")
                            {
                                EnsureStormOnce();
                                Game1.playSound("thunder");
                            }
                            Core.NativeEventRunner.RunDialogueEvent(
                                busStop,
                                "none",
                                Game1.player.TilePoint,
                                1,
                                new[] { ("Krobus", krobusSpot, 3) },
                                new[] { ("Krobus", _i18n.Get(replyKey).ToString()) }
                            );
                        }, 1);
                    });
                }, 100);
            }
        );
    }

    private void TriggerLakeWizardOrWitchScene(GameLocation mountain)
    {
        if (Game1.player == null)
            return;

        Point frontOffset = Game1.player.FacingDirection switch
        {
            0 => new Point(0, -2),
            1 => new Point(2, 0),
            3 => new Point(-2, 0),
            _ => new Point(0, 2)
        };
        Point spawnTile = FindOpenFloorTile(mountain, Game1.player.TilePoint + frontOffset);
        string wizardName = Game1.getCharacterFromName("Wizard")?.displayName ?? "Wizard";

        Core.NativeEventRunner.RunDialogueEvent(
            mountain,
            "echos",
            Game1.player.TilePoint,
            Game1.player.FacingDirection,
            new[] { ("Wizard", spawnTile, 2) },
            new[] { ("Wizard", _i18n.Get("lake.wizard.warn", new { name = wizardName }).ToString()) }
        );
    }

    private static Point FindOpenFloorTile(GameLocation loc, Point preferred, int maxRadius = 4)
    {
        return Core.MapTileHelper.FindSafeTileNear(loc, preferred, maxRadius);
    }

    private static void PlaceSimpleKrobusFurniture(GameLocation loc, Vector2 krobusTile)
    {
    }

    public static void PlayWizardTeleportEffect(GameLocation loc, Vector2 worldPos)
    {
        Game1.playSound("wand");
        loc.temporarySprites.Add(new TemporaryAnimatedSprite(
            "TileSheets\\animations",
            new Rectangle(0, 1024, 64, 64),
            65f,
            8,
            1,
            worldPos + new Vector2(-16, -16),
            flicker: false,
            flipped: false,
            1f,
            0f,
            Color.MediumPurple,
            1.2f,
            0f,
            0f,
            0f
        ));
    }

    public static void WalkNpcThenTeleportOut(GameLocation loc, NPC npc, Point exitTile, Action? onFinished = null)
    {
        npc.Speed = 2;
        npc.farmerPassesThrough = true;
        Point safeTarget = Core.MapTileHelper.FindSafeTileNear(loc, exitTile, 4);

        Action body = () =>
        {
            PlayWizardTeleportEffect(loc, npc.Position);
            npc.IsInvisible = true;
            npc.controller = null;
            DelayedAction.functionAfterDelay(() => loc.characters.Remove(npc), 1);
            onFinished?.Invoke();
        };
        Action once = Core.CutsceneMovementWatchdog.Register(npc, loc, safeTarget, body);

        npc.controller = new PathFindController(
            npc,
            loc,
            safeTarget,
            2,
            (_, _) => once()
        );

        if (npc.controller.pathToEndPoint == null || npc.controller.pathToEndPoint.Count == 0)
        {
            npc.controller = null;
            once();
        }
    }

    private static NPC SpawnTempNpc(GameLocation loc, string name, string spriteAsset, Vector2 tile)
    {
        NPC? realNpc = Game1.getCharacterFromName(name);
        string finalSpriteAsset = realNpc?.Sprite?.textureName?.Value ?? spriteAsset;
        AnimatedSprite sprite = new(finalSpriteAsset, 0, 16, 32);

        Microsoft.Xna.Framework.Graphics.Texture2D? portrait = realNpc?.Portrait;
        if (portrait == null)
        {
            try { portrait = Game1.content.Load<Microsoft.Xna.Framework.Graphics.Texture2D>($"Portraits\\{name}"); }
            catch
            {
                try { portrait = Game1.content.Load<Microsoft.Xna.Framework.Graphics.Texture2D>("Portraits\\Krobus"); }
                catch { }
            }
        }

        NPC npc = new(sprite, tile * Game1.tileSize, loc.NameOrUniqueName, 0, name, false, portrait)
        {
            displayName = realNpc?.displayName ?? name,
            Breather = true,
            farmerPassesThrough = false
        };
        loc.addCharacter(npc);
        return npc;
    }
}