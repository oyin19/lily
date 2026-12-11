using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Objects;

namespace LilyYourFarmmatePlus.Core;

public enum LilyTvChannel
{
    Weather,
    FortuneTeller,
    LivinOffTheLand,
    QueenOfSauce,
    EveningShow
}

public static class TvBroadcastHelper
{
    public static LilyTvChannel PickChannel(Random random)
    {
        if (Game1.timeOfDay >= 1900)
            return random.Next(3) == 0 ? LilyTvChannel.Weather : LilyTvChannel.EveningShow;

        int dayOfWeek = Game1.dayOfMonth % 7;
        // Sunday (0) & Wednesday (3): peluang besar acara masak Queen of Sauce
        if (dayOfWeek is 0 or 3 && random.Next(100) < 60)
            return LilyTvChannel.QueenOfSauce;

        // Hari biasa: tetap ada peluang 35% mencari tayangan ulang resep masakan di TV
        if (random.Next(100) < 35)
            return LilyTvChannel.QueenOfSauce;

        if (dayOfWeek is 1 or 4 && random.Next(2) == 0)
            return LilyTvChannel.LivinOffTheLand;

        return random.Next(2) == 0 ? LilyTvChannel.Weather : LilyTvChannel.FortuneTeller;
    }

    public static Rectangle GetChannelSourceRect(LilyTvChannel channel)
    {
        return channel switch
        {
            LilyTvChannel.Weather => new Rectangle(413, 305, 42, 28),
            LilyTvChannel.FortuneTeller => new Rectangle(540, 305, 42, 28),
            LilyTvChannel.LivinOffTheLand => new Rectangle(517, 361, 42, 28),
            LilyTvChannel.QueenOfSauce => new Rectangle(602, 361, 42, 28),
            _ => new Rectangle(413, 333, 42, 28) // Evening / nature show
        };
    }

    public static string GetChannelSummaryDialogue(LilyTvChannel channel, string title, string? learnedRecipeName = null)
    {
        if (channel == LilyTvChannel.QueenOfSauce && !string.IsNullOrWhiteSpace(learnedRecipeName))
        {
            return ModText.Pick(
                $"Ooh, 'The Queen of Sauce' is on! I just noted down the recipe for {learnedRecipeName}—I want to try cooking it in the kitchen right after this, Master~$6",
                $"Wah, 'The Queen of Sauce' lagi tayang! Aku baru mencatat resep {learnedRecipeName}—habis ini aku mau langsung coba masak di dapur ya, Master~$6"
            );
        }

        return channel switch
        {
            LilyTvChannel.Weather => ModText.Pick(
                $"Shh, I'm watching the weather forecast! Tomorrow looks like {GetTomorrowWeatherEn()}, Master~$1",
                $"Sstt, aku lagi nonton ramalan cuaca nih! Besok sepertinya bakal {GetTomorrowWeatherId()}, Master~$1"
            ),
            LilyTvChannel.FortuneTeller => ModText.Pick(
                $"Welwick the Oracle is on TV! She says {GetDailyLuckEn()}, Master~$6",
                $"Peramal Welwick lagi tayang nih! Katanya {GetDailyLuckId()}, Master~$6"
            ),
            LilyTvChannel.LivinOffTheLand => ModText.Pick(
                "I'm watching 'Livin' Off The Land'! It has great tips for seasonal crops and foraging on our farm~$7",
                "Aku lagi nonton 'Livin' Off The Land'! Banyak tips bagus soal tanaman musiman dan hasil alam buat kebun kita~$7"
            ),
            LilyTvChannel.QueenOfSauce => ModText.Pick(
                "Ooh, 'The Queen of Sauce' is on! I'm memorizing the recipe so I can help cook for you later, Master~$6",
                "Wah, acara 'The Queen of Sauce' lagi mulai! Aku catat resepnya biar nanti bisa bantu masakin buat Master~$6"
            ),
            _ => ModText.Pick(
                "Just relaxing and watching an evening variety show on TV after a long day, Master~$1",
                "Lagi santai nonton acara hiburan malam di TV setelah seharian beraktivitas, Master~$1"
            )
        };
    }

    public static void SpawnFittedScreenBroadcast(GameLocation location, TV tv, LilyTvChannel channel, int durationMs = 15000)
    {
        if (location == null || tv == null)
            return;

        Rectangle src = GetChannelSourceRect(channel);
        (Vector2 screenPos, float scale) = ResolveFittedScreenGeometry(tv, src);
        float depth = Math.Clamp((tv.boundingBox.Bottom + 4f) / 10000f, 0.01f, 0.99f);

        location.temporarySprites.Add(new TemporaryAnimatedSprite(
            "LooseSprites\\Cursors",
            src,
            250f,
            2,
            Math.Max(1, durationMs / 500),
            screenPos,
            flicker: false,
            flipped: false,
            depth,
            0f,
            Color.White,
            scale,
            0f,
            0f,
            0f
        ));
    }

    public static string? PickOrLearnCookingRecipe(Random random, out string displayName, out bool isNewRecipe)
    {
        displayName = "";
        isNewRecipe = false;

        var allRecipes = CraftingRecipe.cookingRecipes;
        if (allRecipes == null || allRecipes.Count == 0 || Game1.player == null)
            return null;

        // Prioritaskan resep yang belum diketahui pemain (seperti acara Queen of Sauce), lalu fallback ke resep yang sudah ada
        List<string> unknown = allRecipes.Keys
            .Where(k => !Game1.player.cookingRecipes.ContainsKey(k))
            .ToList();

        string chosenKey = unknown.Count > 0
            ? unknown[random.Next(unknown.Count)]
            : allRecipes.Keys.ElementAt(random.Next(allRecipes.Count));

        if (!Game1.player.cookingRecipes.ContainsKey(chosenKey))
        {
            Game1.player.cookingRecipes.Add(chosenKey, 0);
            isNewRecipe = true;
        }

        var recipe = new CraftingRecipe(chosenKey, isCookingRecipe: true);
        displayName = recipe.DisplayName;
        return chosenKey;
    }

    public static bool HasAllIngredientsInFridge(FarmHouse house, string recipeKey)
    {
        if (house == null || house.upgradeLevel < 1 || string.IsNullOrWhiteSpace(recipeKey))
            return false;

        var recipe = new CraftingRecipe(recipeKey, isCookingRecipe: true);
        List<Chest> fridges = GetAllFridges(house);

        foreach (var (ingId, needed) in recipe.recipeList)
        {
            if (CountIngredientInFridges(fridges, ingId) < needed)
                return false;
        }

        return true;
    }

    public static bool TryCookRecipeFromFridge(
        FarmHouse house,
        string recipeKey,
        out Item? cookedDish,
        out List<string> missingIngredients)
    {
        cookedDish = null;
        missingIngredients = new List<string>();

        if (house == null || house.upgradeLevel < 1 || string.IsNullOrWhiteSpace(recipeKey))
            return false;

        var recipe = new CraftingRecipe(recipeKey, isCookingRecipe: true);
        List<Chest> fridges = GetAllFridges(house);

        // 1. Verifikasi ketersediaan seluruh bahan di kulkas utama + mini-fridge
        foreach (var (ingId, needed) in recipe.recipeList)
        {
            int available = CountIngredientInFridges(fridges, ingId);
            if (available < needed)
            {
                string ingName = ResolveIngredientDisplayName(ingId);
                missingIngredients.Add($"{ingName} x{needed - available}");
            }
        }

        if (missingIngredients.Count > 0)
            return false;

        // 2. Semua bahan lengkap -> kurangi dari kulkas dan buat masakannya
        foreach (var (ingId, needed) in recipe.recipeList)
            ConsumeIngredientFromFridges(fridges, ingId, needed);

        cookedDish = recipe.createItem();
        return cookedDish != null;
    }

    private static List<Chest> GetAllFridges(FarmHouse house)
    {
        var list = new List<Chest>();
        if (house.fridge.Value != null)
            list.Add(house.fridge.Value);

        foreach (var obj in house.Objects.Values)
        {
            if (obj is Chest c && c.fridge.Value && c != house.fridge.Value)
                list.Add(c);
        }
        return list;
    }

    private static bool ItemMatchesIngredient(Item? item, string ingId)
    {
        if (item == null || item.Stack <= 0)
            return false;

        if (int.TryParse(ingId, out int categoryId) && categoryId < 0)
            return item.Category == categoryId;

        string normalized = ingId.StartsWith("(", StringComparison.Ordinal) ? ingId : $"(O){ingId}";
        return item.ItemId == ingId || item.QualifiedItemId == normalized;
    }

    private static int CountIngredientInFridges(List<Chest> fridges, string ingId)
    {
        int total = 0;
        foreach (Chest fridge in fridges)
        {
            foreach (Item? item in fridge.Items)
            {
                if (ItemMatchesIngredient(item, ingId))
                    total += item!.Stack;
            }
        }
        return total;
    }

    private static void ConsumeIngredientFromFridges(List<Chest> fridges, string ingId, int needed)
    {
        int remaining = needed;
        foreach (Chest fridge in fridges)
        {
            for (int i = 0; i < fridge.Items.Count && remaining > 0; i++)
            {
                Item? item = fridge.Items[i];
                if (!ItemMatchesIngredient(item, ingId))
                    continue;

                int take = Math.Min(remaining, item!.Stack);
                item.Stack -= take;
                remaining -= take;
                if (item.Stack <= 0)
                    fridge.Items[i] = null;
            }
        }
    }

    private static string ResolveIngredientDisplayName(string ingId)
    {
        if (int.TryParse(ingId, out int cat) && cat < 0)
        {
            return cat switch
            {
                -4 => ModText.Pick("Any Fish", "Ikan (apa saja)"),
                -5 => ModText.Pick("Any Egg", "Telur"),
                -6 => ModText.Pick("Any Milk", "Susu"),
                _ => ModText.Pick("Ingredient", "Bahan Masak")
            };
        }

        string qualified = ingId.StartsWith("(", StringComparison.Ordinal) ? ingId : $"(O){ingId}";
        return ItemRegistry.GetDataOrErrorItem(qualified).DisplayName;
    }

    private static (Vector2 Position, float Scale) ResolveFittedScreenGeometry(TV tv, Rectangle src)
    {
        // All Stardew TV sprites are 2 tiles wide (128px) or 3 tiles wide (192px) in world pixels.
        // Anchoring to tv.boundingBox aligns the 42x28 broadcast perfectly inside the glass bezel!
        Rectangle box = tv.boundingBox.Value;
        string itemId = tv.QualifiedItemId ?? "";

        // Plasma TV (wide 3-tile frame)
        if (itemId.Contains("1468") || box.Width >= Game1.tileSize * 3)
        {
            float scale = 2.6f;
            float drawW = src.Width * scale;
            float x = box.Center.X - (drawW / 2f);
            float y = box.Bottom - (Game1.tileSize * 1.62f);
            return (new Vector2(x, y), scale);
        }

        // Floor TV / Tropical TV / Retro TV (2-tile tall console)
        if (itemId.Contains("1680") || itemId.Contains("2326") || itemId.Contains("Retro"))
        {
            float scale = 2.05f;
            float drawW = src.Width * scale;
            float x = box.Center.X - (drawW / 2f);
            float y = box.Bottom - (Game1.tileSize * 1.48f);
            return (new Vector2(x, y), scale);
        }

        // Budget TV (default 2-tile tabletop TV shown in screenshot)
        float budgetScale = 1.65f;
        float budgetDrawW = src.Width * budgetScale;
        float budgetX = box.Center.X - (budgetDrawW / 2f);
        float budgetY = box.Bottom - (Game1.tileSize * 1.18f);
        return (new Vector2(budgetX, budgetY), budgetScale);
    }

    private static string GetTomorrowWeatherEn()
    {
        return Game1.weatherForTomorrow switch
        {
            Game1.weather_rain => "rainy",
            Game1.weather_lightning => "stormy with lightning",
            Game1.weather_snow => "snowy",
            Game1.weather_debris => "windy",
            _ => "clear and sunny"
        };
    }

    private static string GetTomorrowWeatherId()
    {
        return Game1.weatherForTomorrow switch
        {
            Game1.weather_rain => "hujan",
            Game1.weather_lightning => "badai petir",
            Game1.weather_snow => "turun salju",
            Game1.weather_debris => "berangin",
            _ => "cerah berawan"
        };
    }

    private static string GetDailyLuckEn()
    {
        double luck = Game1.player.DailyLuck;
        if (luck >= 0.07) return "the spirits are very happy today—great luck for mining";
        if (luck >= 0.02) return "the spirits are in good humor today";
        if (luck <= -0.07) return "the spirits are very displeased today, so be extra careful";
        if (luck <= -0.02) return "the spirits feel somewhat annoyed today";
        return "the spirits feel neutral today";
    }

    private static string GetDailyLuckId()
    {
        double luck = Game1.player.DailyLuck;
        if (luck >= 0.07) return "para roh sangat senang hari ini—keberuntungan besar buat ke tambang";
        if (luck >= 0.02) return "para roh sedang bersuasana hati baik hari ini";
        if (luck <= -0.07) return "para roh sangat kesal hari ini, jadi hati-hati ya";
        if (luck <= -0.02) return "para roh agak terganggu hari ini";
        return "para roh bersikap netral hari ini";
    }
}