using System;
using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.Schedule;
using StardewValley;
using StardewValley.Inventories;
using StardewValley.Locations;

namespace LilyYourFarmmatePlus.Features.Recovery;

/// <summary>
/// Handles Lily's hunger behavior when stamina drops to <= 30% (active from StoryStage >= 4):
/// 1) Eats food from Lily's Guild Bag if available.
/// 2) If FarmHouse has a kitchen (upgradeLevel >= 1), heads home and cooks for herself.
/// 3) Otherwise, seeks out Master to politely ask for food.
/// </summary>
public sealed class CompanionHungerService
{
    private int _lastTriggerTime = -999;
    private int _dungeonEatCooldownSeconds;
    private bool _headingHomeToCook;

    public void Reset()
    {
        _lastTriggerTime = -999;
        _dungeonEatCooldownSeconds = 0;
        _headingHomeToCook = false;
    }

    public void UpdateOneSecond(NPC? lily, bool isBusy, int storyStage = 4)
    {
        if (storyStage <= 3 || lily == null || Game1.player == null || MasterFinderService.IsSeekingMaster)
            return;

        bool inDungeon = lily.currentLocation is MineShaft or VolcanoDungeon || Game1.player.currentLocation is MineShaft or VolcanoDungeon;
        if (inDungeon)
        {
            if (_dungeonEatCooldownSeconds > 0)
            {
                _dungeonEatCooldownSeconds--;
                return;
            }

            // In dungeon mode, Lily automatically eats food from her Guild Bag when stamina <= 30% or HP <= 40%
            bool needsFood = CompanionVitalsService.IsHungry
                || CompanionVitalsService.CurrentHealth <= CompanionVitalsService.MaxHealth * 0.40f;
            if (needsFood && TryEatFromGuildBag(lily))
                _dungeonEatCooldownSeconds = 5;
            return;
        }

        if (isBusy)
            return;

        // Finish cooking once Lily arrives inside FarmHouse
        if (_headingHomeToCook)
        {
            if (lily.currentLocation is FarmHouse)
            {
                _headingHomeToCook = false;
                CompanionVitalsService.RestoreAmount(250f, 40f);
                if (Game1.currentLocation == lily.currentLocation)
                    Game1.playSound("eat");
                LilyFinder.ShowBubble(lily, ModText.Pick("Home-cooked food is the best~", "Masak hangat di rumah memang paling enak~"));
                CompanionHudRenderer.Notify(ModText.Pick(
                    $"{lily.displayName} cooked & ate at home! Stamina restored.",
                    $"{lily.displayName} memasak & makan di rumah! Stamina pulih."
                ));
            }
            else if (lily.controller == null)
            {
                NpcTravelApi.TravelToFarmHouse(lily);
            }
            return;
        }

        if (!CompanionVitalsService.IsHungry)
            return;

        // Cooldown: at most once every 2 in-game hours (200 time units)
        if (Game1.timeOfDay - _lastTriggerTime < 200)
            return;

        _lastTriggerTime = Game1.timeOfDay;

        // Priority 1: Eat edible food directly from Lily's Guild Bag
        if (TryEatFromGuildBag(lily))
            return;

        // Priority 2: If FarmHouse has a kitchen, walk home and cook
        FarmHouse? house = Utility.getHomeOfFarmer(Game1.player);
        if (house != null && house.upgradeLevel >= 1)
        {
            _headingHomeToCook = true;
            LilyFinder.ShowBubble(lily, ModText.Pick("I'm hungry... heading home to cook~", "Perutku lapar... aku pulang masak dulu ya~"));
            CompanionHudRenderer.Notify(ModText.Pick(
                $"{lily.displayName} is hungry and heading home to cook.",
                $"{lily.displayName} lapar dan pulang ke rumah untuk memasak."
            ));
            NpcTravelApi.TravelToFarmHouse(lily);
            return;
        }

        // Priority 3: Seek Master and ask for food
        CompanionHudRenderer.Notify(ModText.Pick(
            $"{lily.displayName} is hungry and looking for you to ask for food!",
            $"{lily.displayName} lapar dan sedang mencarimu untuk minta makan!"
        ));
        MasterFinderService.SeekMasterAndDeliver(
            lily,
            ModText.Pick(
                "Master... I'm so hungry and my stamina is really low. Could I have some food?$6",
                "Master... perutku lapar sekali, staminaku tinggal sedikit. Boleh minta makanan?$6"
            )
        );
    }

    private static bool TryEatFromGuildBag(NPC lily)
    {
        for (int page = 1; page <= 3; page++)
        {
            IInventory box = Game1.player.team.GetOrCreateGlobalInventory($"AsrorEllen.GuildBag.Page{page}");
            for (int i = 0; i < box.Count; i++)
            {
                if (box[i] is StardewValley.Object obj && obj.Edibility > 0)
                {
                    string foodName = obj.DisplayName;
                    CompanionVitalsService.RestoreFromFood(obj);
                    obj.Stack -= 1;
                    if (obj.Stack <= 0)
                        box[i] = null;

                    if (Game1.currentLocation == lily.currentLocation)
                        Game1.playSound("eat");
                    LilyFinder.ShowBubble(lily, ModText.Pick($"Yum~ eating {foodName} to recharge!", $"Nyam~ makan {foodName} dulu biar kuat lagi!"));
                    CompanionHudRenderer.Notify(ModText.Pick(
                        $"{lily.displayName} ate {foodName} from Lily's Bag! Stamina restored.",
                        $"{lily.displayName} makan {foodName} dari Tas Lily! Stamina pulih."
                    ));
                    return true;
                }
            }
        }
        return false;
    }
}