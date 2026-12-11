using System;
using System.Collections.Generic;
using System.Linq;
using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.FollowPlayer;
using LilyYourFarmmatePlus.Features.GuildBag;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Pathfinding;

namespace LilyYourFarmmatePlus.Features.FarmHelper;

public sealed class PierreShoppingService
{
    private enum ShopStage
    {
        None,
        MovingToTown,
        MovingToSeedShopDoor,
        MovingToCounter,
        BuyingAtCounter
    }

    private readonly FollowPlayerService _followService;
    private readonly GuildBagService _guildBag;

    private ShopStage _stage = ShopStage.None;
    private string _selectedSeedId = "";
    private string _selectedSeedName = "";
    private int _buyQuantity;
    private int _waitTicks;
    private int _stuckTicks;
    private Vector2 _lastPos;

    public bool IsShopping => _stage != ShopStage.None;

    public string CurrentStatusLabel => _stage switch
    {
        ShopStage.None => "",
        ShopStage.BuyingAtCounter when !string.IsNullOrWhiteSpace(_selectedSeedName) =>
            ModText.Pick($"Buying {_selectedSeedName}", $"Membeli {_selectedSeedName}"),
        _ => ModText.Pick("Shopping at Pierre's", "Belanja ke Pierre")
    };

    public PierreShoppingService(FollowPlayerService followService, GuildBagService guildBag)
    {
        _followService = followService;
        _guildBag = guildBag;
    }

    public void Reset()
    {
        _stage = ShopStage.None;
        _selectedSeedId = "";
        _selectedSeedName = "";
        _buyQuantity = 0;
        _waitTicks = 0;
        _stuckTicks = 0;
        _lastPos = Vector2.Zero;
    }

    public void OpenShoppingDialogue(NPC lily)
    {
        if (Game1.currentLocation == null || Game1.player == null)
            return;

        if (IsShopping)
        {
            LilyFinder.ShowBubble(lily, "Aku sedang dalam perjalanan ke toko Pierre, Master~");
            return;
        }

        bool isWednesdayClosed = Game1.dayOfMonth % 7 == 3 && !Game1.MasterPlayer.mailReceived.Contains("ccIsComplete");
        if (isWednesdayClosed)
        {
            LilyFinder.Say(lily, "Master, hari ini hari Rabu... Toko Tuan Pierre tutup seharian. Besok pagi aku belikan ya~$1");
            return;
        }

        if (Game1.timeOfDay < 900 || Game1.timeOfDay >= 1700)
        {
            LilyFinder.Say(lily, "Toko Tuan Pierre hanya buka pukul 09.00 sampai 17.00, Master. Nanti saat tokonya buka aku langsung berangkat ya~$1");
            return;
        }

        var cropDict = DataLoader.Crops(Game1.content);
        var availableSeeds = new List<(string id, string name, int price)>();

        foreach (var pair in cropDict)
        {
            if (pair.Value.Seasons != null && pair.Value.Seasons.Contains(Game1.season))
            {
                Item seed = ItemRegistry.Create($"(O){pair.Key}", 1);
                if (seed.Category == StardewValley.Object.SeedsCategory)
                {
                    int unitPrice = Math.Max(20, seed.salePrice() * 2);
                    availableSeeds.Add(($"(O){pair.Key}", seed.DisplayName, unitPrice));
                }
            }
        }

        if (availableSeeds.Count == 0)
        {
            LilyFinder.Say(lily, "Musim ini tidak ada bibit reguler yang dijual di toko Tuan Pierre, Master.$1");
            return;
        }

        var seedChoices = availableSeeds
            .Take(6)
            .Select(s => new Response(s.id, $"{s.name} ({s.price}g / bibit)"))
            .ToList();
        seedChoices.Add(new Response("cancel", "Tidak jadi belanja"));

        Game1.currentLocation.createQuestionDialogue(
            $"Lily: \"Aku akan pergi ke toko Tuan Pierre sekarang! Bibit apa yang ingin Master beli? (Uangmu: {Game1.player.Money}g)\"",
            seedChoices.ToArray(),
            (_, chosenId) =>
            {
                if (string.IsNullOrWhiteSpace(chosenId) || chosenId == "cancel")
                    return;

                var picked = availableSeeds.FirstOrDefault(s => s.id == chosenId);
                if (string.IsNullOrEmpty(picked.id))
                    return;

                DelayedAction.functionAfterDelay(() => AskQuantityAndDispatch(lily, picked.id, picked.name, picked.price), 1);
            }
        );
    }

    private void AskQuantityAndDispatch(NPC lily, string seedId, string seedName, int unitPrice)
    {
        int[] amounts = { 5, 10, 20, 40 };
        var qtyChoices = new List<Response>();

        foreach (int qty in amounts)
        {
            int totalCost = qty * unitPrice;
            if (Game1.player.Money >= totalCost)
                qtyChoices.Add(new Response(qty.ToString(), $"{qty} bibit (Total: {totalCost}g)"));
        }

        if (qtyChoices.Count == 0)
        {
            LilyFinder.Say(lily, $"Maaf Master, uang kita belum cukup untuk membeli minimal 5 {seedName} ({unitPrice * 5}g)...$1");
            return;
        }

        qtyChoices.Add(new Response("cancel", "Batal"));

        Game1.currentLocation.createQuestionDialogue(
            $"Lily: \"Mau kubelikan berapa banyak {seedName}, Master?\"",
            qtyChoices.ToArray(),
            (_, qtyStr) =>
            {
                if (!int.TryParse(qtyStr, out int qty) || qty <= 0)
                    return;

                int totalCost = qty * unitPrice;
                if (Game1.player.Money < totalCost)
                {
                    LilyFinder.Say(lily, "Uangmu tidak mencukupi lagi, Master.$1");
                    return;
                }

                Game1.player.Money -= totalCost;
                Game1.playSound("purchase");

                _followService.StopFollowing(lily, showMessage: false);
                _selectedSeedId = seedId;
                _selectedSeedName = seedName;
                _buyQuantity = qty;
                _stuckTicks = 0;
                _lastPos = lily.Position;

                lily.controller = null;
                lily.Halt();
                lily.farmerPassesThrough = true;
                lily.doEmote(Character.happyEmote);
                LilyFinder.ShowBubble(lily, "Aku berangkat ke toko Pierre dulu ya, Master~");

                BeginJourneyFromCurrentLocation(lily);
            }
        );
    }

    private void BeginJourneyFromCurrentLocation(NPC lily)
    {
        if (lily.currentLocation is SeedShop shop)
        {
            _stage = ShopStage.MovingToCounter;
            PathToPierreCounter(lily, shop);
            return;
        }

        _stage = ShopStage.MovingToTown;
        CompanionVitalsService.ConsumeErrandStamina();
        Features.Schedule.NpcTravelApi.TravelToPierre(lily);
    }

    public void Update()
    {
        if (!Context.IsWorldReady || !IsShopping)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null)
        {
            Reset();
            return;
        }

        lily.farmerPassesThrough = true;

        if (_stage == ShopStage.BuyingAtCounter)
        {
            lily.controller = null;
            lily.Halt();
            lily.faceDirection(0);
            _waitTicks--;
            if (_waitTicks <= 0)
            {
                CompletePurchaseAndReturnToMaster(lily);
            }
            return;
        }

        if (_stage == ShopStage.MovingToTown)
        {
            if (lily.currentLocation is SeedShop arrivedShop)
            {
                _stage = ShopStage.MovingToCounter;
                _stuckTicks = 0;
                PathToPierreCounter(lily, arrivedShop);
                return;
            }

            if (lily.currentLocation is Town town)
            {
                Point doorTile = ShopRouteResolver.GetSeedShopDoorStandingTile(town);
                float doorDist = Vector2.Distance(new Vector2(lily.TilePoint.X, lily.TilePoint.Y), new Vector2(doorTile.X, doorTile.Y));
                if (doorDist <= 2.2f)
                {
                    WarpInsideSeedShop(lily);
                    return;
                }
            }

            if (lily.controller == null)
                Features.Schedule.NpcTravelApi.TravelToPierre(lily);

            CheckStuckFallback(lily, () =>
            {
                if (lily.currentLocation is Town)
                    WarpInsideSeedShop(lily);
                else
                    WarpToTownEntrance(lily);
            });
            return;
        }

        if (_stage == ShopStage.MovingToSeedShopDoor)
        {
            if (lily.currentLocation is not Town town)
            {
                WarpToTownEntrance(lily);
                return;
            }

            Point doorTile = ShopRouteResolver.GetSeedShopDoorStandingTile(town);
            float dist = Vector2.Distance(new Vector2(lily.TilePoint.X, lily.TilePoint.Y), new Vector2(doorTile.X, doorTile.Y));
            if (dist <= 2.2f)
            {
                WarpInsideSeedShop(lily);
                return;
            }

            if (lily.controller == null)
                PathToSeedShopDoor(lily, town);

            CheckStuckFallback(lily, () => WarpInsideSeedShop(lily));
            return;
        }

        if (_stage == ShopStage.MovingToCounter)
        {
            if (lily.currentLocation is not SeedShop shop)
            {
                WarpInsideSeedShop(lily);
                return;
            }

            Point counterTile = ShopRouteResolver.GetPierreCounterFront(shop);
            float dist = Vector2.Distance(new Vector2(lily.TilePoint.X, lily.TilePoint.Y), new Vector2(counterTile.X, counterTile.Y));
            if (dist <= 1.8f)
            {
                lily.controller = null;
                lily.Halt();
                lily.faceDirection(0);
                _stage = ShopStage.BuyingAtCounter;
                _waitTicks = 90;
                if (Game1.currentLocation == shop)
                {
                    Game1.playSound("purchase");
                    lily.showTextAboveHead($"Permisi Tuan Pierre, beli {_buyQuantity} {_selectedSeedName}~");
                }
                return;
            }

            if (lily.controller == null)
                PathToPierreCounter(lily, shop);

            CheckStuckFallback(lily, () =>
            {
                lily.Position = new Vector2(counterTile.X * Game1.tileSize, counterTile.Y * Game1.tileSize);
                _stage = ShopStage.BuyingAtCounter;
                _waitTicks = 60;
            });
        }
    }

    private void CheckStuckFallback(NPC lily, Action onTimeout)
    {
        if (Vector2.Distance(lily.Position, _lastPos) < 0.5f)
        {
            _stuckTicks++;
            if (_stuckTicks > 120)
            {
                _stuckTicks = 0;
                lily.controller = null;
                onTimeout();
            }
        }
        else
        {
            _stuckTicks = 0;
            _lastPos = lily.Position;
        }
    }

    private void WarpToTownEntrance(NPC lily)
    {
        GameLocation town = Game1.getLocationFromName("Town");
        if (town == null)
            return;

        Point entrance = ShopRouteResolver.GetTownEntrance(town);
        Game1.warpCharacter(lily, town, new Vector2(entrance.X, entrance.Y));
        lily.Position = new Vector2(entrance.X * Game1.tileSize, entrance.Y * Game1.tileSize);
        _stage = ShopStage.MovingToSeedShopDoor;
        _stuckTicks = 0;
        if (town is Town t)
            PathToSeedShopDoor(lily, t);
    }

    private void PathToSeedShopDoor(NPC lily, Town town)
    {
        Point doorTile = ShopRouteResolver.GetSeedShopDoorStandingTile(town);
        var ctrl = new PathFindController(lily, town, doorTile, 0);
        if (ctrl.pathToEndPoint != null && ctrl.pathToEndPoint.Count > 0)
            lily.controller = ctrl;
    }

    private void WarpInsideSeedShop(NPC lily)
    {
        GameLocation shop = Game1.getLocationFromName("SeedShop");
        if (shop == null)
            return;

        if (Game1.currentLocation is Town || Game1.currentLocation is SeedShop)
            Game1.playSound("doorClose");

        Point entry = ShopRouteResolver.GetSeedShopEntry(shop);
        Game1.warpCharacter(lily, shop, new Vector2(entry.X, entry.Y));
        lily.Position = new Vector2(entry.X * Game1.tileSize, entry.Y * Game1.tileSize);
        _stage = ShopStage.MovingToCounter;
        _stuckTicks = 0;
        if (shop is SeedShop ss)
            PathToPierreCounter(lily, ss);
    }

    private void PathToPierreCounter(NPC lily, SeedShop shop)
    {
        Point counterFront = ShopRouteResolver.GetPierreCounterFront(shop);
        var ctrl = new PathFindController(lily, shop, counterFront, 0);
        if (ctrl.pathToEndPoint != null && ctrl.pathToEndPoint.Count > 0)
            lily.controller = ctrl;
    }

    private void CompletePurchaseAndReturnToMaster(NPC lily)
    {
        string seedName = _selectedSeedName;
        int qty = _buyQuantity;
        Item boughtSeeds = ItemRegistry.Create(_selectedSeedId, qty);
        var purchasedList = new System.Collections.Generic.List<Item> { boughtSeeds };

        Reset();
        Game1.playSound("coin");

        if (Game1.player?.currentLocation is Farm farm)
        {
            Point farmEntry = ShopRouteResolver.GetFarmExitTowardTown(farm);
            Game1.warpCharacter(lily, farm, new Vector2(farmEntry.X, farmEntry.Y));
            lily.Position = new Vector2(farmEntry.X * Game1.tileSize, farmEntry.Y * Game1.tileSize);
        }

        string arrivalText = $"Master, aku sudah pulang dari toko Tuan Pierre! Aku membelikan {qty} {seedName} untukmu, ini bibitnya~$2";
        MasterFinderService.SeekMasterAndDeliver(lily, arrivalText, () =>
        {
            _guildBag.DeliverItemsToMaster(purchasedList);
        });
    }
}