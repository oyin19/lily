using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.Recovery;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Pathfinding;
using StardewValley.Tools;

namespace LilyYourFarmmatePlus.Features.Story;

public sealed class CarryHomeService
{
    private readonly IModHelper _helper;
    private readonly ITranslationHelper _i18n;
    private readonly RecoveryRoutineService _recoveryService;
    private readonly FarmHouseTruthCutscene _truthCutscene;
    private DateTime _nextWhisperUtc = DateTime.MinValue;
    private int _whisperIndex;
    private readonly Queue<Vector2> _playerTrail = new();
    private Vector2 _lastRecordedPlayerPos;
    private Vector2 _prevPlayerPos;
    private NPC? _carriedNpc;
    private int _repathCooldownTicks;
    private int _stuckTicks;
    private Vector2 _lastNpcPos;

    public bool IsCarryingHome { get; private set; }
    public bool IsLayingToSleep { get; private set; }

    public CarryHomeService(IModHelper helper, RecoveryRoutineService recoveryService, FarmHouseTruthCutscene truthCutscene)
    {
        _helper = helper;
        _i18n = helper.Translation;
        _recoveryService = recoveryService;
        _truthCutscene = truthCutscene;
    }

    public void StartCarryHome(NPC npc)
    {
        IsCarryingHome = true;
        IsLayingToSleep = false;
        _carriedNpc = npc;
        _whisperIndex = 0;
        _playerTrail.Clear();
        _repathCooldownTicks = 0;
        _stuckTicks = 0;
        _nextWhisperUtc = DateTime.UtcNow.AddSeconds(3);

        // Set time to 10:00 PM (2200) if it is still daytime/afternoon so the rescue walk always happens at night
        if (Game1.timeOfDay < 2200)
        {
            Game1.timeOfDay = 2150;
            Game1.performTenMinuteClockUpdate();
        }

        if (Game1.player != null)
        {
            Game1.player.running = false;
            _prevPlayerPos = Game1.player.Position;
            for (int i = 0; i < Math.Min(12, Game1.player.Items.Count); i++)
            {
                if (Game1.player.Items[i] is MeleeWeapon)
                {
                    Game1.player.CurrentToolIndex = i;
                    break;
                }
            }
        }

        string mageSprite = _helper.ModContent.GetInternalAssetName("assets/lily_magician_overworld.png").Name;
        npc.Sprite = new AnimatedSprite(mageSprite, 0, 16, 32);

        // Warp from Floor 120 to Mine Floor 0 (lobby) so it is 100% consistent in both Vanilla and SVE!
        // Place Player 1 tile ahead toward the Mine exit door, and Lily BEHIND the Player.
        Point lobbySpot = LocationAnchorResolver.GetMineLobbySpot();
        GameLocation? mineLobby = Game1.getLocationFromName("Mine");

        Point playerStartTile = mineLobby != null
            ? MapTileHelper.FindSafeTileNear(mineLobby, new Point(lobbySpot.X, lobbySpot.Y + 1), 4)
            : new Point(lobbySpot.X, lobbySpot.Y + 1);

        Point lilyBehindTile = mineLobby != null
            ? MapTileHelper.FindSafeTileNear(mineLobby, new Point(playerStartTile.X, Math.Max(1, playerStartTile.Y - 1)), 4)
            : lobbySpot;

        if (lilyBehindTile == playerStartTile && mineLobby != null)
            lilyBehindTile = MapTileHelper.FindSafeTileNear(mineLobby, new Point(Math.Max(1, playerStartTile.X - 1), playerStartTile.Y), 4);

        npc.IsInvisible = false;
        npc.farmerPassesThrough = true;
        npc.forceOneTileWide.Value = true;
        npc.controller = null;
        npc.Halt();
        npc.FacingDirection = 2;
        npc.Sprite.currentFrame = 0;
        npc.Sprite.UpdateSourceRect();

        if (mineLobby != null)
        {
            npc.currentLocation?.characters.Remove(npc);
            npc.currentLocation = mineLobby;
            npc.Position = new Vector2(lilyBehindTile.X * Game1.tileSize, lilyBehindTile.Y * Game1.tileSize);
            if (!mineLobby.characters.Contains(npc))
                mineLobby.addCharacter(npc);
        }
        else
        {
            Game1.warpCharacter(npc, "Mine", new Vector2(lilyBehindTile.X, lilyBehindTile.Y));
        }

        _lastNpcPos = npc.Position;
        _lastRecordedPlayerPos = new Vector2(playerStartTile.X * Game1.tileSize, playerStartTile.Y * Game1.tileSize);
        _prevPlayerPos = _lastRecordedPlayerPos;

        Game1.warpFarmer("Mine", playerStartTile.X, playerStartTile.Y, 2);
        Game1.addHUDMessage(new HUDMessage(_i18n.Get("carry.hint"), HUDMessage.newQuest_type));
    }

    public void Reset()
    {
        IsCarryingHome = false;
        IsLayingToSleep = false;
        _carriedNpc = null;
        _repathCooldownTicks = 0;
        _stuckTicks = 0;
        if (Game1.player != null && Game1.player.temporarySpeedBuff < 0f)
            Game1.player.temporarySpeedBuff = 0f;
    }

    public void OnPlayerWarped(GameLocation newLocation, RomanceSaveData saveData, Action saveCallback)
    {
        if (!IsCarryingHome)
            return;

        NPC? npc = LilyFinder.FindLily() ?? _carriedNpc;
        if (npc == null)
        {
            Reset();
            return;
        }

        if (newLocation is FarmHouse fh)
        {
            IsCarryingHome = false;
            IsLayingToSleep = true;
            if (Game1.player != null && Game1.player.temporarySpeedBuff < 0f)
                Game1.player.temporarySpeedBuff = 0f;

            StoryTimeline.BeginCutscene("LayLilyToBedAndSleep");

            // Ensure Lily is in FarmHouse and resting on the bed (never switched back to maid outfit)
            npc.currentLocation?.characters.Remove(npc);
            npc.currentLocation = fh;
            if (!fh.characters.Contains(npc))
                fh.addCharacter(npc);

            string restSprite = _helper.ModContent.GetInternalAssetName("assets/lily_resting_overworld.png").Name;
            npc.Sprite = new AnimatedSprite(restSprite, 16, 16, 32);
            _recoveryService.PlaceOnBedInFarmHouse(npc);
            Game1.playSound("doorClose");

            if (Game1.player != null)
            {
                Point bedSpot = fh.GetPlayerBedSpot();
                Point bedsideTile = MinesProgressionService.FindClearIndoorTile(fh, new Point(Math.Max(2, bedSpot.X - 1), bedSpot.Y + 1));
                Game1.player.Halt();
                Game1.player.Position = new Vector2(bedsideTile.X * Game1.tileSize, bedsideTile.Y * Game1.tileSize);
                Game1.player.faceGeneralDirection(npc.Position);
                Game1.player.doEmote(Character.heartEmote);
            }

            saveData.CountdownDaysLeft = -1;
            if (saveData.RescueDay < 0)
                saveData.RescueDay = Game1.Date.TotalDays;
            saveCallback();

            MinesProgressionService.AddOrReplaceJournalQuest("AsrorEllen.CareQ1", _i18n.Get("journal.q1.title"), _i18n.Get("journal.q1.desc"));
            Game1.addHUDMessage(new HUDMessage(_i18n.Get("quest.1.started"), HUDMessage.newQuest_type));

            // Wait until warp fade-in finishes, show lay-to-bed dialogue, then directly trigger NewDay save!
            CutsceneSequencer.Enqueue(() =>
            {
                Game1.drawObjectDialogue(_i18n.Get("rescue.sleep.night"));
                CutsceneSequencer.Enqueue(() =>
                {
                    IsLayingToSleep = false;
                    _carriedNpc = null;
                    StoryTimeline.EndCutscene(saveData, StoryStep.MorningOrigin, saveCallback);
                    Game1.changeMusicTrack("none");
                    Game1.playSound("yoba");
                    Game1.fadeToBlack = false;
                    Game1.fadeToBlackAlpha = 0f;
                    Game1.NewDay(0f);
                }, delayTicks: 10);
            }, delayTicks: 25);
            return;
        }

        if (Game1.player != null)
        {
            _playerTrail.Clear();
            _repathCooldownTicks = 0;
            _stuckTicks = 0;
            _lastRecordedPlayerPos = Game1.player.Position;
            _prevPlayerPos = Game1.player.Position;

            Point behindOffset = Game1.player.FacingDirection switch
            {
                0 => new Point(0, 1),
                1 => new Point(-1, 0),
                2 => new Point(0, -1),
                3 => new Point(1, 0),
                _ => new Point(0, -1)
            };
            Point safeFollow = MapTileHelper.FindSafeTileNear(newLocation, Game1.player.TilePoint + behindOffset, 4);
            npc.currentLocation?.characters.Remove(npc);
            npc.currentLocation = newLocation;
            npc.Position = new Vector2(safeFollow.X * Game1.tileSize, safeFollow.Y * Game1.tileSize);
            _lastNpcPos = npc.Position;
            if (!newLocation.characters.Contains(npc))
                newLocation.addCharacter(npc);
            npc.IsInvisible = false;
            npc.farmerPassesThrough = true;
            npc.forceOneTileWide.Value = true;
            npc.controller = null;
            npc.Halt();
        }
    }

    public void OnUpdateTicked()
    {
        if (IsLayingToSleep && Context.IsWorldReady)
        {
            NPC? restingLily = LilyFinder.FindLily() ?? _carriedNpc;
            if (restingLily != null && Game1.currentLocation is FarmHouse)
            {
                restingLily.controller = null;
                restingLily.Halt();
                _recoveryService.PlaceOnBedInFarmHouse(restingLily);
            }
            return;
        }

        if (!IsCarryingHome || !Context.IsWorldReady || Game1.player == null || Game1.activeClickableMenu != null)
            return;

        Game1.player.running = false;
        Game1.player.temporarySpeedBuff = -Math.Max(0f, Game1.player.buffs.Speed);
        float movedDist = Vector2.Distance(Game1.player.Position, _prevPlayerPos);
        if (movedDist > 2.5f && movedDist < 64f)
            Game1.player.Position = _prevPlayerPos + Vector2.Normalize(Game1.player.Position - _prevPlayerPos) * 2.3f;
        _prevPlayerPos = Game1.player.Position;

        NPC? npc = LilyFinder.FindLily() ?? _carriedNpc;
        if (npc == null)
        {
            Reset();
            return;
        }

        npc.IsInvisible = false;
        npc.farmerPassesThrough = true;
        npc.forceOneTileWide.Value = true;

        GameLocation loc = Game1.player.currentLocation;
        if (npc.currentLocation != loc || !loc.characters.Contains(npc))
        {
            npc.currentLocation?.characters.Remove(npc);
            npc.currentLocation = loc;
            if (!loc.characters.Contains(npc))
                loc.addCharacter(npc);
            Point safeFollow = MapTileHelper.FindSafeTileNear(loc, Game1.player.TilePoint + new Point(0, -1), 4);
            npc.Position = new Vector2(safeFollow.X * Game1.tileSize, safeFollow.Y * Game1.tileSize);
            _lastNpcPos = npc.Position;
            _playerTrail.Clear();
            _lastRecordedPlayerPos = Game1.player.Position;
            return;
        }

        if (Vector2.Distance(Game1.player.Position, _lastRecordedPlayerPos) >= 16f)
        {
            _lastRecordedPlayerPos = Game1.player.Position;
            _playerTrail.Enqueue(_lastRecordedPlayerPos);
            while (_playerTrail.Count > 120)
                _playerTrail.Dequeue();
        }

        if (_repathCooldownTicks > 0)
            _repathCooldownTicks--;

        float distToPlayer = Vector2.Distance(Game1.player.Position, npc.Position);

        if (distToPlayer > 72f)
        {
            if (npc.controller == null && _repathCooldownTicks == 0)
            {
                Point behindTile = MapTileHelper.FindSafeTileNear(loc, Game1.player.TilePoint, 3);
                var pathCtrl = new PathFindController(npc, loc, behindTile, 2);
                if (pathCtrl.pathToEndPoint != null && pathCtrl.pathToEndPoint.Count > 0)
                {
                    npc.controller = pathCtrl;
                    _repathCooldownTicks = 25;
                }
            }

            if (npc.controller == null)
            {
                Vector2 target = _playerTrail.Count > 0 ? _playerTrail.Peek() : Game1.player.Position;
                float distToTarget = Vector2.Distance(target, npc.Position);

                if (distToTarget <= 14f && _playerTrail.Count > 0)
                {
                    _playerTrail.Dequeue();
                    target = _playerTrail.Count > 0 ? _playerTrail.Peek() : Game1.player.Position;
                }

                if (MovementHelper.TryStepToward(npc, target, 2.5f))
                {
                    AnimateWalkInFacingDirection(npc);
                }
            }

            if (Vector2.Distance(npc.Position, _lastNpcPos) < 0.4f)
            {
                _stuckTicks++;
                if (_stuckTicks > 45)
                {
                    npc.controller = null;
                    Point safeCatchUp = MapTileHelper.FindSafeTileNear(loc, Game1.player.TilePoint, 4);
                    npc.Position = new Vector2(safeCatchUp.X * Game1.tileSize, safeCatchUp.Y * Game1.tileSize);
                    _playerTrail.Clear();
                    _stuckTicks = 0;
                }
            }
            else
            {
                _stuckTicks = 0;
                _lastNpcPos = npc.Position;
            }
        }
        else
        {
            npc.controller = null;
            npc.Halt();
            _stuckTicks = 0;
            npc.faceGeneralDirection(Game1.player.Position);
            int idleFrame = npc.FacingDirection switch { 0 => 8, 1 => 4, 2 => 0, 3 => 12, _ => 0 };
            npc.Sprite.currentFrame = idleFrame;
            npc.Sprite.UpdateSourceRect();
        }

        if (DateTime.UtcNow >= _nextWhisperUtc)
        {
            _nextWhisperUtc = DateTime.UtcNow.AddSeconds(7);
            string[] keys = { "carry.whisper.1", "carry.whisper.2", "carry.whisper.3" };
            string key = keys[_whisperIndex % keys.Length];
            _whisperIndex++;
            LilyFinder.ShowBubble(npc, _i18n.Get(key));
        }
    }

    public static void AnimateWalkInFacingDirection(NPC npc)
    {
        switch (npc.FacingDirection)
        {
            case 0: npc.Sprite.AnimateUp(Game1.currentGameTime, 0, ""); break;
            case 1: npc.Sprite.AnimateRight(Game1.currentGameTime, 0, ""); break;
            case 2: npc.Sprite.AnimateDown(Game1.currentGameTime, 0, ""); break;
            case 3: npc.Sprite.AnimateLeft(Game1.currentGameTime, 0, ""); break;
        }
    }
}