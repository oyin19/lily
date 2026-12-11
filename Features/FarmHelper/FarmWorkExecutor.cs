using System;
using System.Collections.Generic;
using LilyYourFarmmatePlus.Features.GuildBag;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Quests;
using StardewValley.TerrainFeatures;

namespace LilyYourFarmmatePlus.Features.FarmHelper;

public sealed class FarmWorkExecutor
{
    private readonly Random _random = new();

    public int TotalHarvested { get; private set; }
    public int TotalPlanted { get; private set; }
    public int TotalWatered { get; private set; }
    public int TotalAnimalsFed { get; private set; }
    public int TotalDebris { get; private set; }
    public int WoodEarned { get; private set; }
    public int StoneEarned { get; private set; }
    public int FiberEarned { get; private set; }

    public List<Item> SessionHarvestItems { get; } = new();
    public List<Item> SessionAnimalItems { get; } = new();
    public List<Item> SessionDebrisItems { get; } = new();

    public void ResetStats()
    {
        TotalHarvested = 0;
        TotalPlanted = 0;
        TotalWatered = 0;
        TotalAnimalsFed = 0;
        TotalDebris = 0;
        WoodEarned = 0;
        StoneEarned = 0;
        FiberEarned = 0;
        SessionHarvestItems.Clear();
        SessionAnimalItems.Clear();
        SessionDebrisItems.Clear();
    }

    private static void AddMergedSessionItem(List<Item> list, Item newItem)
    {
        if (newItem == null || newItem.Stack <= 0)
            return;

        foreach (Item existing in list)
        {
            if (existing.canStackWith(newItem))
            {
                int leftover = existing.addToStack(newItem);
                if (leftover <= 0)
                    return;
                newItem.Stack = leftover;
            }
        }

        list.Add(newItem);
    }

    public void SweepHarvestRadius(Farm farm, Vector2 center, int radius)
    {
        int actions = 0;
        for (int dx = -radius; dx <= radius; dx++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                Vector2 tile = new(center.X + dx, center.Y + dy);
                if (!farm.terrainFeatures.TryGetValue(tile, out TerrainFeature tf) || tf is not HoeDirt dirt)
                    continue;

                if (dirt.crop != null && dirt.readyForHarvest())
                {
                    string harvestId = dirt.crop.indexOfHarvest.Value;
                    if (!string.IsNullOrWhiteSpace(harvestId))
                    {
                        int stack = dirt.crop.programColored.Value ? 1 : _random.Next(1, 3);
                        Item harvested = ItemRegistry.Create($"(O){harvestId}", stack);
                        AddMergedSessionItem(SessionHarvestItems, harvested);
                        TotalHarvested += stack;
                        actions++;
                    }

                    if (dirt.crop.RegrowsAfterHarvest())
                    {
                        int regrowDays = dirt.crop.GetData()?.RegrowDays ?? 4;
                        dirt.crop.fullyGrown.Value = true;
                        dirt.crop.dayOfCurrentPhase.Value = regrowDays;
                        dirt.crop.updateDrawMath(tile);
                    }
                    else
                    {
                        dirt.destroyCrop(showAnimation: true);
                    }
                }
            }
        }

        if (actions > 0)
        {
            Core.CompanionVitalsService.ConsumeStamina(actions * 1f);
            Core.CompanionHeldToolRenderer.ShowTool("(W)47", 24, swing: true);
            Game1.playSound("harvest");
        }
    }

    public void SweepPlantRadius(Farm farm, Vector2 center, int radius)
    {
        int planted = 0;
        for (int dx = -radius; dx <= radius; dx++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                Vector2 tile = new(center.X + dx, center.Y + dy);
                if (FarmTileScanner.IsProtectedTile(farm, tile))
                    continue;

                if (!farm.terrainFeatures.TryGetValue(tile, out TerrainFeature tf) || tf is not HoeDirt dirt)
                    continue;

                if (dirt.crop == null && !farm.Objects.ContainsKey(tile))
                {
                    string? seedId = GuildBagService.TryConsumeSeedForSeason(Game1.season);
                    if (string.IsNullOrWhiteSpace(seedId))
                        break;

                    if (dirt.plant(seedId, Game1.player, isFertilizer: false))
                    {
                        TotalPlanted++;
                        planted++;
                    }
                }
            }
        }

        if (planted > 0)
        {
            Core.CompanionVitalsService.ConsumeStamina(planted * 2f);
            Core.CompanionHeldToolRenderer.ShowTool("(T)Hoe", 24, swing: true);
            Game1.playSound("dirtyHit");
        }
    }

    public void SweepWaterRadius(Farm farm, Vector2 center, int radius)
    {
        int swept = 0;
        for (int dx = -radius; dx <= radius; dx++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                Vector2 tile = new(center.X + dx, center.Y + dy);
                if (farm.terrainFeatures.TryGetValue(tile, out TerrainFeature tf)
                    && tf is HoeDirt dirt && dirt.crop != null && dirt.state.Value != HoeDirt.watered)
                {
                    dirt.state.Value = HoeDirt.watered;
                    swept++;
                    farm.temporarySprites.Add(new TemporaryAnimatedSprite(13, tile * Game1.tileSize, Color.White, 10, false, 70f));
                }
            }
        }

        if (swept > 0)
        {
            TotalWatered += swept;
            Core.CompanionVitalsService.ConsumeStamina(swept * 1f);
            Core.CompanionHeldToolRenderer.ShowTool("(T)WateringCan", 28, swing: false);
            Game1.playSound("wateringCan");
        }
    }

    public void SweepDebrisRadius(Farm farm, Vector2 center, int radius)
    {
        int swept = 0;
        for (int dx = -radius; dx <= radius; dx++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                Vector2 tile = new(center.X + dx, center.Y + dy);
                if (!farm.Objects.TryGetValue(tile, out StardewValley.Object obj))
                    continue;

                if (!FarmTileScanner.IsSafeClearableDebris(farm, tile, obj))
                    continue;

                if (obj.IsWeeds()) { FiberEarned++; swept++; farm.Objects.Remove(tile); }
                else if (obj.IsTwig()) { WoodEarned++; swept++; farm.Objects.Remove(tile); }
                else if (obj.IsBreakableStone()) { StoneEarned++; swept++; farm.Objects.Remove(tile); }
            }
        }

        if (swept > 0)
        {
            TotalDebris += swept;
            Core.CompanionVitalsService.ConsumeStamina(swept * 1f);
            Core.CompanionHeldToolRenderer.ShowTool("(T)Axe", 24, swing: true);
            Game1.playSound("cut");
        }
    }

    public static bool HasUnfedAnimalsOrTroughs(Farm farm)
    {
        foreach (Building b in farm.buildings)
        {
            if (b.GetIndoors() is AnimalHouse house)
            {
                foreach (FarmAnimal animal in house.animals.Values)
                {
                    if (!animal.wasPet.Value || !string.IsNullOrWhiteSpace(animal.currentProduce.Value))
                        return true;
                }

                foreach (StardewValley.Object obj in house.Objects.Values)
                {
                    if (obj != null && obj.IsSpawnedObject)
                        return true;
                }
            }
        }
        return false;
    }

    public void ProcessAllAnimalHouses(Farm farm)
    {
        int fedOrPetCount = 0;

        foreach (Building b in farm.buildings)
        {
            if (b.GetIndoors() is not AnimalHouse house)
                continue;

            int w = house.map.Layers[0].LayerWidth;
            int h = house.map.Layers[0].LayerHeight;
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    if (house.doesTileHaveProperty(x, y, "Trough", "Back") == null)
                        continue;

                    Vector2 troughTile = new(x, y);
                    if (house.Objects.ContainsKey(troughTile))
                        continue;

                    bool hasHay = false;
                    if (farm.piecesOfHay.Value > 0)
                    {
                        farm.piecesOfHay.Value--;
                        hasHay = true;
                    }
                    else if (GuildBagService.TryConsumeItem("(O)178", 1))
                    {
                        hasHay = true;
                    }

                    if (hasHay)
                    {
                        house.Objects.Add(troughTile, ItemRegistry.Create<StardewValley.Object>("(O)178"));
                        fedOrPetCount++;
                    }
                }
            }

            // Collect eggs, duck feathers, wool, rabbit's foot on the Coop/Barn floor
            var floorDrops = new List<Vector2>();
            foreach (var pair in house.Objects.Pairs)
            {
                if (pair.Value != null && pair.Value.IsSpawnedObject)
                    floorDrops.Add(pair.Key);
            }
            foreach (Vector2 dropTile in floorDrops)
            {
                if (house.Objects.TryGetValue(dropTile, out StardewValley.Object? dropObj) && dropObj != null)
                {
                    AddMergedSessionItem(SessionAnimalItems, dropObj.getOne());
                    house.Objects.Remove(dropTile);
                }
            }

            // Pet animals & collect ready milk / wool produce
            foreach (FarmAnimal animal in house.animals.Values)
            {
                if (!animal.wasPet.Value)
                {
                    animal.pet(Game1.player);
                    fedOrPetCount++;
                }

                CollectReadyAnimalProduce(animal);
            }
        }

        foreach (FarmAnimal outdoorAnimal in farm.animals.Values)
        {
            if (!outdoorAnimal.wasPet.Value)
            {
                outdoorAnimal.pet(Game1.player);
                fedOrPetCount++;
            }

            CollectReadyAnimalProduce(outdoorAnimal);
        }

        // Collect spawned Truffles on the Farm
        var farmTruffles = new List<Vector2>();
        foreach (var pair in farm.Objects.Pairs)
        {
            if (pair.Value != null && pair.Value.IsSpawnedObject && (pair.Value.ItemId == "430" || pair.Value.QualifiedItemId == "(O)430"))
                farmTruffles.Add(pair.Key);
        }
        foreach (Vector2 truffleTile in farmTruffles)
        {
            if (farm.Objects.TryGetValue(truffleTile, out StardewValley.Object? truffleObj) && truffleObj != null)
            {
                AddMergedSessionItem(SessionAnimalItems, truffleObj.getOne());
                farm.Objects.Remove(truffleTile);
            }
        }

        // Fill ALL PetBowls on the Farm (supports 10+ pets!)
        foreach (Building b in farm.buildings)
        {
            if (b is PetBowl bowl && !bowl.watered.Value)
            {
                bowl.watered.Value = true;
                fedOrPetCount++;
            }
        }

        // Pet ALL Pets (cats, dogs, turtles) in both Farm and FarmHouse
        fedOrPetCount += PetAllPetsInLocation(farm);
        GameLocation? farmHouse = Game1.getLocationFromName("FarmHouse");
        if (farmHouse != null)
            fedOrPetCount += PetAllPetsInLocation(farmHouse);

        TotalAnimalsFed += fedOrPetCount;
        if (fedOrPetCount > 0 || SessionAnimalItems.Count > 0)
            Game1.playSound("dwop");
    }

    private void CollectReadyAnimalProduce(FarmAnimal animal)
    {
        string produceId = animal.currentProduce.Value;
        if (string.IsNullOrWhiteSpace(produceId))
            return;

        string qualified = produceId.StartsWith("(", StringComparison.Ordinal) ? produceId : $"(O){produceId}";
        animal.currentProduce.Value = null;
        animal.Sprite?.UpdateSourceRect();
    }

    public static int PetAllPetsInLocation(GameLocation loc)
    {
        if (loc == null || Game1.player == null)
            return 0;

        int count = 0;
        long playerId = Game1.player.UniqueMultiplayerID;
        int today = Game1.Date.TotalDays;

        foreach (NPC ch in loc.characters)
        {
            if (ch is StardewValley.Characters.Pet pet)
            {
                bool alreadyPet = pet.lastPetDay.TryGetValue(playerId, out int lastDay) && lastDay == today;
                if (!alreadyPet)
                {
                    pet.lastPetDay[playerId] = today;
                    pet.grantedFriendshipForPet.Value = true;
                    pet.friendshipTowardFarmer.Value = Math.Min(1000, pet.friendshipTowardFarmer.Value + 12);
                    pet.doEmote(Character.heartEmote);
                    count++;
                }
            }
        }

        return count;
    }

    public void DepositDebrisRewardsAndSyncQuests()
    {
        if (WoodEarned > 0) AddMergedSessionItem(SessionDebrisItems, ItemRegistry.Create("(O)388", WoodEarned));
        if (StoneEarned > 0) AddMergedSessionItem(SessionDebrisItems, ItemRegistry.Create("(O)390", StoneEarned));
        if (FiberEarned > 0) AddMergedSessionItem(SessionDebrisItems, ItemRegistry.Create("(O)771", FiberEarned));

        if (Game1.player?.questLog == null)
            return;

        foreach (Quest q in Game1.player.questLog)
        {
            if (q is ResourceCollectionQuest rcq && !rcq.completed.Value)
            {
                string targetId = rcq.ItemId.Value;
                int bonus = targetId switch
                {
                    "(O)388" or "388" => 5,
                    "(O)390" or "390" => 5,
                    _ => 0
                };
                if (bonus > 0)
                {
                    rcq.numberCollected.Value = Math.Min(rcq.number.Value, rcq.numberCollected.Value + bonus);
                    if (rcq.numberCollected.Value >= rcq.number.Value)
                        rcq.questComplete();
                }
            }
        }
    }

    public List<Item> CatchSeasonalFishItems()
    {
        string[] seasonalFish = Game1.currentSeason.ToLowerInvariant() switch
        {
            "spring" => new[] { "(O)129", "(O)136", "(O)142", "(O)145", "(O)148", "(O)700" },
            "summer" => new[] { "(O)130", "(O)138", "(O)144", "(O)146", "(O)150", "(O)701" },
            "fall"   => new[] { "(O)131", "(O)139", "(O)140", "(O)143", "(O)699", "(O)705" },
            _        => new[] { "(O)131", "(O)141", "(O)147", "(O)151", "(O)698", "(O)706" }
        };

        int catchCount = _random.Next(2, 5);
        List<Item> caughtItems = new();

        for (int i = 0; i < catchCount; i++)
        {
            string id = seasonalFish[_random.Next(seasonalFish.Length)];
            int quality = _random.Next(100) < 35 ? 2 : (_random.Next(100) < 60 ? 1 : 0);
            AddMergedSessionItem(caughtItems, ItemRegistry.Create(id, 1, quality));
        }

        Core.CompanionVitalsService.ConsumeStamina(catchCount * 2f);
        return caughtItems;
    }
}