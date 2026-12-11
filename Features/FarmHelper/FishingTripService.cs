using System;
using System.Collections.Generic;
using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.FollowPlayer;
using LilyYourFarmmatePlus.Features.GuildBag;
using LilyYourFarmmatePlus.Features.Schedule;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Pathfinding;

namespace LilyYourFarmmatePlus.Features.FarmHelper;

/// <summary>
/// Natural multi-location fishing trip for Lily (Farm, Town River, Mountain Lake, Ocean Beach).
/// Walks across maps via NpcTravelApi, dynamically finds a walkable shoreline tile adjacent to water
/// without clipping through walls (Vanilla & SVE safe), and performs realistic cast -> wait -> bite -> reel cycles.
/// </summary>
public sealed class FishingTripService
{
    private enum FishStage
    {
        None,
        TravelingToMap,
        WalkingToWaterEdge,
        WaitingForBite,
        ReelingFish
    }

    private readonly FollowPlayerService _followService;
    private readonly GuildBagService _guildBag;
    private readonly Random _rng = new();

    private FishStage _stage = FishStage.None;
    private string _targetMapName = "Farm";
    private Point? _waterEdgeTile;
    private int _waterFacing = 2;
    private int _castsRemaining;
    private int _stageTicks;
    private int _travelRetryTicks;
    private int _stuckTicks;
    private Vector2 _lastPos;
    private readonly List<string> _caughtNames = new();
    private readonly List<Item> _caughtFish = new();

    public bool IsFishing => _stage != FishStage.None;

    public string CurrentStatusLabel => _stage switch
    {
        FishStage.None => "",
        FishStage.TravelingToMap => ModText.Pick($"Heading to Fish ({_targetMapName})", $"Menuju Mancing ({_targetMapName})"),
        _ => ModText.Pick($"Fishing ({_targetMapName})", $"Memancing ({_targetMapName})")
    };

    public FishingTripService(FollowPlayerService followService, GuildBagService guildBag)
    {
        _followService = followService;
        _guildBag = guildBag;
    }

    public void Reset()
    {
        if (_caughtFish.Count > 0)
        {
            foreach (Item undelivered in _caughtFish)
                GuildBagService.AddItemToLilyBox(undelivered);
            _caughtFish.Clear();
        }

        _stage = FishStage.None;
        _waterEdgeTile = null;
        _castsRemaining = 0;
        _stageTicks = 0;
        _travelRetryTicks = 0;
        _stuckTicks = 0;
        _lastPos = Vector2.Zero;
        _caughtNames.Clear();
    }

    public void OpenLocationMenu(NPC lily)
    {
        if (Game1.currentLocation == null)
            return;

        if (CompanionVitalsService.IsExhausted)
        {
            LilyFinder.Say(lily, ModText.Pick(
                "Sorry Master, I'm out of stamina... could I have some food or rest first?$6",
                "Maaf Master, staminaku sedang habis... boleh beri aku makanan atau istirahat dulu?$6"
            ));
            return;
        }

        if (IsFishing)
        {
            LilyFinder.ShowBubble(lily, ModText.Pick("I'm already on a fishing trip, Master~", "Aku sedang dalam perjalanan memancing, Master~"));
            return;
        }

        Response[] choices =
        {
            new("Farm", ModText.Pick("Farm Pond (Farm)", "Kolam Kebun (Farm)")),
            new("Town", ModText.Pick("Town River (Town)", "Sungai Desa (Town)")),
            new("Mountain", ModText.Pick("Mountain Lake (Mountain)", "Danau Gunung (Mountain)")),
            new("Beach", ModText.Pick("Ocean Beach (Beach)", "Laut / Pantai (Beach)")),
            new("cancel", ModText.Pick("Cancel", "Batal"))
        };

        Game1.currentLocation.createQuestionDialogue(
            ModText.Pick(
                $"{lily.displayName}: \"Where would you like me to go fishing today, Master?\"",
                $"{lily.displayName}: \"Master ingin aku memancing di mana hari ini?\""
            ),
            choices,
            (_, ans) =>
            {
                if (string.IsNullOrWhiteSpace(ans) || ans == "cancel")
                    return;

                StartTrip(lily, ans);
            }
        );
    }

    private void StartTrip(NPC lily, string mapName)
    {
        _followService.StopFollowing(lily, showMessage: false);
        _targetMapName = mapName;
        _waterEdgeTile = null;
        _castsRemaining = _rng.Next(2, 5); // 2 to 4 natural casts
        _caughtNames.Clear();
        _caughtFish.Clear();
        _stuckTicks = 0;
        _travelRetryTicks = 0;
        _lastPos = lily.Position;

        lily.controller = null;
        lily.Halt();
        lily.farmerPassesThrough = true;
        lily.doEmote(Character.happyEmote);

        LilyFinder.ShowBubble(lily, ModText.Pick(
            $"Heading to {mapName} to fish~",
            $"Aku berangkat memancing ke {mapName} dulu ya~"
        ));

        if (string.Equals(lily.currentLocation?.Name, _targetMapName, StringComparison.OrdinalIgnoreCase))
        {
            _stage = FishStage.WalkingToWaterEdge;
        }
        else
        {
            _stage = FishStage.TravelingToMap;
            DispatchTravelToTargetMap(lily);
        }
    }

    public void Update()
    {
        if (!Context.IsWorldReady || !IsFishing)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null || lily.currentLocation == null)
        {
            Reset();
            return;
        }

        lily.farmerPassesThrough = true;

        if (_stage == FishStage.TravelingToMap)
        {
            if (string.Equals(lily.currentLocation.Name, _targetMapName, StringComparison.OrdinalIgnoreCase))
            {
                _stage = FishStage.WalkingToWaterEdge;
                _waterEdgeTile = null;
                _stuckTicks = 0;
                return;
            }

            if (lily.controller == null)
            {
                if (_travelRetryTicks > 0)
                {
                    _travelRetryTicks--;
                }
                else
                {
                    _travelRetryTicks = 10;
                    DispatchTravelToTargetMap(lily);
                }
            }
            return;
        }

        if (_stage == FishStage.WalkingToWaterEdge)
        {
            GameLocation loc = lily.currentLocation;
            if (!_waterEdgeTile.HasValue)
            {
                var found = FindWalkableWaterEdgeTile(loc, lily.TilePoint);
                if (!found.HasValue)
                {
                    FinishTrip(lily);
                    return;
                }

                _waterEdgeTile = found.Value.StandTile;
                _waterFacing = found.Value.WaterFacing;

                MapTileHelper.TryStartStrictPath(lily, loc, _waterEdgeTile.Value, _waterFacing);
            }

            float dist = Vector2.Distance(
                new Vector2(lily.TilePoint.X, lily.TilePoint.Y),
                new Vector2(_waterEdgeTile.Value.X, _waterEdgeTile.Value.Y)
            );

            if (dist <= 0.85f)
            {
                lily.controller = null;
                lily.Halt();
                lily.faceDirection(_waterFacing);
                BeginNextCast(lily);
                return;
            }

            if (lily.controller == null)
            {
                if (!MapTileHelper.TryStartStrictPath(lily, loc, _waterEdgeTile.Value, _waterFacing))
                    MovementHelper.TryStepToward(lily, new Vector2(_waterEdgeTile.Value.X * Game1.tileSize, _waterEdgeTile.Value.Y * Game1.tileSize), 3f);
            }

            if (Vector2.Distance(lily.Position, _lastPos) < 0.5f)
            {
                _stuckTicks++;
                if (_stuckTicks > 180)
                {
                    // Pick a fresh shoreline tile instead of clipping through walls
                    _waterEdgeTile = null;
                    _stuckTicks = 0;
                    lily.controller = null;
                }
            }
            else
            {
                _stuckTicks = 0;
                _lastPos = lily.Position;
            }
            return;
        }

        if (_stage == FishStage.WaitingForBite)
        {
            lily.controller = null;
            lily.Halt();
            lily.faceDirection(_waterFacing);
            _stageTicks--;

            if (_stageTicks <= 0)
            {
                _stage = FishStage.ReelingFish;
                _stageTicks = _rng.Next(80, 120); // ~1.3 - 2.0s reeling
                lily.doEmote(Character.exclamationEmote);
                if (Game1.currentLocation == lily.currentLocation)
                    Game1.playSound("fishBite");
            }
            return;
        }

        if (_stage == FishStage.ReelingFish)
        {
            lily.controller = null;
            lily.Halt();
            lily.faceDirection(_waterFacing);
            _stageTicks--;

            if (_stageTicks <= 0)
            {
                CatchOneFish(lily);
                _castsRemaining--;

                if (_castsRemaining > 0 && !CompanionVitalsService.IsExhausted)
                    BeginNextCast(lily);
                else
                    FinishTrip(lily);
            }
        }
    }

    private void BeginNextCast(NPC lily)
    {
        _stage = FishStage.WaitingForBite;
        _stageTicks = _rng.Next(180, 320); // 3.0 - 5.3s natural waiting time
        lily.faceDirection(_waterFacing);

        if (Game1.currentLocation == lily.currentLocation)
            Game1.playSound("cast");

        CompanionHeldToolRenderer.ShowTool("(T)IridiumRod", _stageTicks + 20, swing: false);
        LilyFinder.ShowBubble(lily, ModText.Pick("Waiting for a bite~", "Menunggu ikan menggigit~"));
    }

    private void CatchOneFish(NPC lily)
    {
        string fishId = PickFishForLocationAndSeason(_targetMapName, Game1.currentSeason);
        int quality = _rng.Next(100) < 35 ? 2 : (_rng.Next(100) < 60 ? 1 : 0);
        Item fish = ItemRegistry.Create(fishId, 1, quality);
        _caughtNames.Add(fish.DisplayName);
        _caughtFish.Add(fish);
        CompanionVitalsService.ConsumeStamina(2f);

        lily.jump();
        lily.doEmote(Character.heartEmote);
        if (Game1.currentLocation == lily.currentLocation)
            Game1.playSound("pullItemFromWater");
    }

    private void FinishTrip(NPC lily)
    {
        List<string> caught = new(_caughtNames);
        List<Item> fishToDeliver = new(_caughtFish);
        _caughtFish.Clear();
        Reset();

        if (fishToDeliver.Count == 0)
        {
            CompanionHudRenderer.Notify(ModText.Pick(
                $"{lily.displayName} finished fishing at {_targetMapName}.",
                $"{lily.displayName} selesai memancing di {_targetMapName}."
            ));
            return;
        }

        string msg = ModText.Pick(
            $"Master, I finished fishing at {_targetMapName}! I caught {string.Join(", ", caught)}—here you go~$2",
            $"Master, aku sudah selesai memancing di {_targetMapName}! Aku dapat {string.Join(", ", caught)}, ini ikannya~$2"
        );
        
        string popupTitle = ModText.Pick($"Fishing Catch ({_targetMapName})", $"Hasil Mancing ({_targetMapName})");
        MasterFinderService.SeekMasterAndDeliver(
            lily,
            msg,
         () => _guildBag.OpenDeliveryApprovalMenu(popupTitle, fishToDeliver)
        );
    }

    private void DispatchTravelToTargetMap(NPC lily)
    {
        switch (_targetMapName)
        {
            case "Town": NpcTravelApi.TravelToTown(lily); break;
            case "Mountain": NpcTravelApi.TravelTo(lily, "Mountain", LocationAnchorResolver.GetMountainCenterSpot(), 2); break;
            case "Beach": NpcTravelApi.TravelToBeach(lily); break;
            default: NpcTravelApi.TravelToFarm(lily); break;
        }
    }

    private static (Point StandTile, int WaterFacing)? FindWalkableWaterEdgeTile(GameLocation loc, Point from)
    {
        if (loc.Map == null)
            return null;

        int w = loc.Map.Layers[0].LayerWidth;
        int h = loc.Map.Layers[0].LayerHeight;
        Point? best = null;
        int bestFacing = 2;
        float bestDist = float.MaxValue;

        for (int x = 1; x < w - 1; x++)
        {
            for (int y = 1; y < h - 1; y++)
            {
                Point p = new(x, y);
                if (!MapTileHelper.IsTileWalkable(loc, p))
                    continue;

                int facing = GetAdjacentWaterFacing(loc, x, y);
                if (facing < 0)
                    continue;

                float d = Vector2.DistanceSquared(new Vector2(from.X, from.Y), new Vector2(x, y));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = p;
                    bestFacing = facing;
                }
            }
        }

        return best.HasValue ? (best.Value, bestFacing) : null;
    }

    private static int GetAdjacentWaterFacing(GameLocation loc, int x, int y)
    {
        if (loc.isWaterTile(x, y + 1)) return 2; // Down
        if (loc.isWaterTile(x + 1, y)) return 1; // Right
        if (loc.isWaterTile(x - 1, y)) return 3; // Left
        if (loc.isWaterTile(x, y - 1)) return 0; // Up
        return -1;
    }

    private string PickFishForLocationAndSeason(string mapName, string season)
    {
        string s = season.ToLowerInvariant();
        string[] pool = mapName switch
        {
            "Beach" => s switch
            {
                "spring" => new[] { "(O)131", "(O)147", "(O)708", "(O)152" }, // Sardine, Herring, Halibut, Seaweed
                "summer" => new[] { "(O)130", "(O)146", "(O)150", "(O)154", "(O)149", "(O)701" }, // Tuna, Red Mullet, Red Snapper, Sea Cucumber, Octopus, Tilapia
                "fall"   => new[] { "(O)131", "(O)150", "(O)154", "(O)155", "(O)701" }, // Sardine, Red Snapper, Sea Cucumber, Super Cucumber, Tilapia
                _        => new[] { "(O)131", "(O)147", "(O)151", "(O)708" } // Sardine, Herring, Squid, Halibut
            },
            "Mountain" => s switch
            {
                "spring" => new[] { "(O)136", "(O)142", "(O)700" }, // Largemouth Bass, Carp, Bullhead
                "summer" => new[] { "(O)136", "(O)142", "(O)698", "(O)700" }, // Largemouth Bass, Carp, Sturgeon, Bullhead
                "fall"   => new[] { "(O)136", "(O)142", "(O)269", "(O)700" }, // Largemouth Bass, Carp, Midnight Carp, Bullhead
                _        => new[] { "(O)136", "(O)698", "(O)707", "(O)700" } // Largemouth Bass, Sturgeon, Lingcod, Bullhead
            },
            "Town" => s switch
            {
                "spring" => new[] { "(O)137", "(O)143", "(O)145", "(O)706" }, // Smallmouth Bass, Catfish, Sunfish, Shad
                "summer" => new[] { "(O)138", "(O)144", "(O)145", "(O)706" }, // Rainbow Trout, Pike, Sunfish, Shad
                "fall"   => new[] { "(O)137", "(O)139", "(O)140", "(O)699", "(O)143" }, // Smallmouth Bass, Salmon, Walleye, Tiger Trout, Catfish
                _        => new[] { "(O)144", "(O)699", "(O)707", "(O)141" } // Pike, Tiger Trout, Lingcod, Perch
            },
            _ => s switch // Farm
            {
                "spring" => new[] { "(O)137", "(O)145", "(O)142" },
                "summer" => new[] { "(O)145", "(O)144", "(O)142" },
                "fall"   => new[] { "(O)137", "(O)140", "(O)142" },
                _        => new[] { "(O)141", "(O)144", "(O)142" }
            }
        };

        return pool[_rng.Next(pool.Length)];
    }
}