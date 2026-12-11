using System;
using LilyYourFarmmatePlus.Features.Schedule;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Locations;

namespace LilyYourFarmmatePlus.Core;

public static class MasterFinderService
{
    private static bool _isSeekingMaster;
    private static bool _cancelOnDisturb;
    private static string _arrivalDialogue = "";
    private static Action? _onArrivedCallback;
    private static int _seekTimeoutTicks;
    private static int _stuckTicks;
    private static int _crossMapTravelTicks;
    private static Point _lastTrackedPlayerTile = new(-999, -999);
    private static string _lastTrackedPlayerMap = "";
    private static Vector2 _lastPos;
    private static int _lastEmergencySummonDay = -1;

    public static bool IsSeekingMaster => _isSeekingMaster;

    public static void Reset()
    {
        _isSeekingMaster = false;
        _cancelOnDisturb = false;
        _arrivalDialogue = "";
        _onArrivedCallback = null;
        _seekTimeoutTicks = 0;
        _stuckTicks = 0;
        _crossMapTravelTicks = 0;
        _lastTrackedPlayerTile = new Point(-999, -999);
        _lastTrackedPlayerMap = "";
        _lastPos = Vector2.Zero;
        _lastEmergencySummonDay = -1;
    }

    public static void TryEmergencyDungeonSummon(int storyStage, Action<NPC>? onSummoned = null)
    {
        if (storyStage < 4 || Game1.player == null || Game1.eventUp)
            return;

        if (_lastEmergencySummonDay == Game1.Date.TotalDays)
            return;

        GameLocation? loc = Game1.player.currentLocation;
        if (loc is not MineShaft && loc is not VolcanoDungeon)
            return;

        if (Game1.player.health <= 0 || Game1.player.health > 10)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null || lily.IsInvisible || lily.currentLocation == loc)
            return;

        _lastEmergencySummonDay = Game1.Date.TotalDays;
        Point standTile = FindSafeTileNearPlayer(loc, Game1.player.TilePoint);
        lily.controller = null;
        lily.Halt();
        lily.farmerPassesThrough = true;
        lily.willDestroyObjectsUnderfoot = false;
        Game1.warpCharacter(lily, loc, new Vector2(standTile.X, standTile.Y));
        lily.Position = new Vector2(standTile.X * Game1.tileSize, standTile.Y * Game1.tileSize);
        lily.faceGeneralDirection(Game1.player.Position);

        Game1.player.health = Math.Min(Game1.player.maxHealth, Game1.player.health + 25);
        Game1.playSound("wand");
        Game1.playSound("healSound");
        lily.doEmote(Character.heartEmote);

        LilyFinder.ShowBubble(lily, ModText.Pick(
            "Master!! I sensed you were in danger—I'm here to protect you!",
            "Master!! Aku merasakan bahaya menimpamu—aku datang membantu!"
        ));
        CompanionHudRenderer.Notify(ModText.Pick(
            $"{lily.displayName} sensed Master's critical HP and warped to help (+25 HP)!",
            $"{lily.displayName} merasakan HP Master kritis dan langsung datang membantu (+25 HP)!"
        ));

        onSummoned?.Invoke(lily);
    }

    public static void CancelIfInterruptible()
    {
        if (_isSeekingMaster && _cancelOnDisturb)
            Reset();
    }

    public static void SeekMasterAndDeliver(NPC lily, string dialogue, Action? onAfterDialogue = null, bool cancelOnDisturb = false, int storyStage = 4)
    {
        if (lily == null || Game1.player == null || storyStage <= 3)
            return;

        _isSeekingMaster = true;
        _cancelOnDisturb = cancelOnDisturb;
        _arrivalDialogue = dialogue;
        _onArrivedCallback = onAfterDialogue;
        _seekTimeoutTicks = 2400; // ~40 detik agar sempat jalan lewat pintu antar-lokasi tanpa teleport instan
        _stuckTicks = 0;
        _crossMapTravelTicks = 0;
        _lastTrackedPlayerTile = Game1.player.TilePoint;
        _lastTrackedPlayerMap = Game1.player.currentLocation?.Name ?? "";
        _lastPos = lily.Position;

        lily.controller = null;
        lily.Halt();
        lily.farmerPassesThrough = true;
        lily.willDestroyObjectsUnderfoot = false;

        GameLocation? playerLoc = Game1.player.currentLocation;
        if (playerLoc == null)
        {
            Reset();
            return;
        }

        // Hanya izinkan teleport darurat langsung jika Master berada di dalam dungeon (MineShaft / VolcanoDungeon)
        if (playerLoc is MineShaft or VolcanoDungeon && lily.currentLocation != playerLoc)
        {
            Point standTile = FindSafeTileNearPlayer(playerLoc, Game1.player.TilePoint);
            Game1.warpCharacter(lily, playerLoc, new Vector2(standTile.X, standTile.Y));
            lily.Position = new Vector2(standTile.X * Game1.tileSize, standTile.Y * Game1.tileSize);
            TriggerArrival(lily);
            return;
        }

        Point destTile = FindSafeTileNearPlayer(playerLoc, Game1.player.TilePoint);
        if (lily.currentLocation != playerLoc)
        {
            // Berjalan kaki menuju pintu keluar lokasi saat ini menuju peta tempat pemain berada
            NpcTravelApi.TravelTo(lily, playerLoc.Name, destTile, 2);
            return;
        }

        MapTileHelper.TryStartStrictPath(lily, playerLoc, destTile, 2);
    }

    public static void Update()
    {
        if (!_isSeekingMaster)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null || Game1.player?.currentLocation == null)
        {
            Reset();
            return;
        }

        if (Game1.eventUp || Game1.dialogueUp || Game1.activeClickableMenu != null)
            return;

        GameLocation playerLoc = Game1.player.currentLocation;
        Point currentPlayerTile = Game1.player.TilePoint;

        // 1. Jika Lily masih di lokasi berbeda dari pemain (misal FarmHouse -> Farm atau Farm -> Town):
        // arahkan berjalan kaki melewati pintu penghubung menggunakan NpcTravelApi
        if (lily.currentLocation != playerLoc)
        {
            if (playerLoc is MineShaft or VolcanoDungeon)
            {
                Point standTile = FindSafeTileNearPlayer(playerLoc, currentPlayerTile);
                Game1.warpCharacter(lily, playerLoc, new Vector2(standTile.X, standTile.Y));
                lily.Position = new Vector2(standTile.X * Game1.tileSize, standTile.Y * Game1.tileSize);
                TriggerArrival(lily);
                return;
            }

            _crossMapTravelTicks++;
            _seekTimeoutTicks--;

            // Hanya teleport jika benar-benar buntu lintas-peta lebih dari ~25 detik (1500 tick)
            if (_crossMapTravelTicks > 1500 || _seekTimeoutTicks <= 0)
            {
                Point standTile = FindSafeTileNearPlayer(playerLoc, currentPlayerTile);
                Game1.warpCharacter(lily, playerLoc, new Vector2(standTile.X, standTile.Y));
                lily.Position = new Vector2(standTile.X * Game1.tileSize, standTile.Y * Game1.tileSize);
                TriggerArrival(lily);
                return;
            }

            // Pantau posisi langkah: jika controller null atau peta tujuan pemain berubah, lanjutkan jalan ke pintu
            bool playerChangedMap = !string.Equals(_lastTrackedPlayerMap, playerLoc.Name, StringComparison.OrdinalIgnoreCase);
            if (lily.controller == null || playerChangedMap)
            {
                _lastTrackedPlayerMap = playerLoc.Name;
                _lastTrackedPlayerTile = currentPlayerTile;
                Point destTile = FindSafeTileNearPlayer(playerLoc, currentPlayerTile);
                NpcTravelApi.TravelTo(lily, playerLoc.Name, destTile, 2);
            }

            if (Vector2.Distance(lily.Position, _lastPos) < 0.5f)
            {
                _stuckTicks++;
                if (_stuckTicks > 90)
                {
                    _stuckTicks = 0;
                    lily.controller = null;
                    lily.Halt();
                    Point destTile = FindSafeTileNearPlayer(playerLoc, currentPlayerTile);
                    NpcTravelApi.TravelTo(lily, playerLoc.Name, destTile, 2);
                }
            }
            else
            {
                _stuckTicks = 0;
                _lastPos = lily.Position;
            }
            return;
        }

        // 2. Lily sudah berada di peta yang sama dengan pemain -> kejar koordinat TilePoint pemain secara real-time
        float distPixels = Vector2.Distance(lily.Position, Game1.player.Position);
        if (distPixels <= Game1.tileSize * 2.8f)
        {
            TriggerArrival(lily);
            return;
        }

        _seekTimeoutTicks--;
        if (_seekTimeoutTicks <= 0)
        {
            Point nearTile = FindSafeTileNearPlayer(playerLoc, currentPlayerTile);
            lily.Position = new Vector2(nearTile.X * Game1.tileSize, nearTile.Y * Game1.tileSize);
            TriggerArrival(lily);
            return;
        }

        // Jika pemain berpindah cukup jauh (>= 3 tile) dari tujuan lama, perbarui jalur ke koordinat pemain terbaru
        bool playerMovedFar = Math.Abs(currentPlayerTile.X - _lastTrackedPlayerTile.X) + Math.Abs(currentPlayerTile.Y - _lastTrackedPlayerTile.Y) >= 3;
        if (lily.controller == null || playerMovedFar)
        {
            _lastTrackedPlayerTile = currentPlayerTile;
            _lastTrackedPlayerMap = playerLoc.Name;
            Point destTile = FindSafeTileNearPlayer(playerLoc, currentPlayerTile);
            if (!MapTileHelper.TryStartStrictPath(lily, playerLoc, destTile, 2))
            {
                if (!MovementHelper.TryStepToward(lily, Game1.player.Position, 4.0f))
                    _stuckTicks += 5;
            }
        }

        if (Vector2.Distance(lily.Position, _lastPos) < 0.5f)
        {
            _stuckTicks++;
            if (_stuckTicks > 90)
            {
                Point nearTile = FindSafeTileNearPlayer(playerLoc, currentPlayerTile);
                lily.Position = new Vector2(nearTile.X * Game1.tileSize, nearTile.Y * Game1.tileSize);
                TriggerArrival(lily);
            }
        }
        else
        {
            _stuckTicks = 0;
            _lastPos = lily.Position;
        }
    }

    private static void TriggerArrival(NPC lily)
    {
        string message = _arrivalDialogue;
        Action? callback = _onArrivedCallback;
        Reset();

        lily.controller = null;
        lily.Halt();
        lily.faceGeneralDirection(Game1.player.Position);
        Game1.player.faceGeneralDirection(lily.Position);
        lily.doEmote(Character.happyEmote);
        LilyFinder.Say(lily, message);

        if (callback != null)
        {
            CutsceneSequencer.TrackSpeaker(lily);
            CutsceneSequencer.Enqueue(() => callback.Invoke(), delayTicks: 8);
        }
    }

    private static Point FindSafeTileNearPlayer(GameLocation loc, Point playerTile)
    {
        Point[] offsets = { new(0, 1), new(-1, 0), new(1, 0), new(0, -1), new(-1, 1), new(1, 1), new(-1, -1), new(1, -1) };
        foreach (Point off in offsets)
        {
            Point candidate = new(playerTile.X + off.X, playerTile.Y + off.Y);
            if (MapTileHelper.IsTileWalkable(loc, candidate))
            {
                return candidate;
            }
        }
        return MapTileHelper.FindSafeTileNear(loc, playerTile, 4);
    }
}
