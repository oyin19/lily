using System;
using StardewValley;

namespace LilyYourFarmmatePlus.Core;

/// <summary>
/// Tracks Lily's personal Stamina and Health pools.
/// Drains when she performs farm/fishing work, recovers via food gifts, resting indoors, or sleeping.
/// </summary>
public static class CompanionVitalsService
{
    public static float MaxStamina { get; set; } = 500f;
    public static float CurrentStamina { get; set; } = 500f;
    public static float MaxHealth { get; set; } = 100f;
    public static float CurrentHealth { get; set; } = 100f;

    // Compatibility aliases so StoryQuestService, ModEntry, and CompanionSpawner compile cleanly
    public static float MaxHp
    {
        get => MaxHealth;
        set => MaxHealth = value;
    }

    public static float CurrentHp
    {
        get => CurrentHealth;
        set => CurrentHealth = value;
    }

    public static bool IsLowStamina => MaxStamina > 0f && CurrentStamina <= MaxStamina * 0.10f;
    public static bool IsHungry => MaxStamina > 0f && CurrentStamina <= MaxStamina * 0.30f;
    public static bool IsExhausted => CurrentStamina <= 1f;
    public static bool IsDowned => CurrentHealth <= 0f;

    public static void SetVitals(float health, float stamina)
    {
        CurrentHealth = Math.Clamp(health, 0f, MaxHealth);
        CurrentStamina = Math.Clamp(stamina, 0f, MaxStamina);
    }

    public static void ResetForNewDay()
    {
        CurrentStamina = MaxStamina;
        CurrentHealth = MaxHealth;
    }

    public static void ConsumeStamina(float amount)
    {
        if (amount <= 0f)
            return;

        CurrentStamina = Math.Max(0f, CurrentStamina - amount);
    }

    public static void ConsumeErrandStamina() => ConsumeStamina(5f);

    public static void ConsumeCombatStamina(int enemies = 1) => ConsumeStamina(Math.Max(1, enemies) * 8f);

    public static void DamageHealth(float amount)
    {
        if (amount <= 0f)
            return;

        CurrentHealth = Math.Max(0f, CurrentHealth - amount);
    }

    public static void RespawnAtHalf()
    {
        CurrentHealth = MaxHealth * 0.5f;
        CurrentStamina = Math.Max(CurrentStamina, MaxStamina * 0.5f);
    }

    public static void RestoreAmount(float staminaGain, float healthGain)
    {
        CurrentStamina = Math.Min(MaxStamina, CurrentStamina + Math.Max(0f, staminaGain));
        CurrentHealth = Math.Min(MaxHealth, CurrentHealth + Math.Max(0f, healthGain));
    }

    public static bool RestoreFromFood(StardewValley.Object item)
    {
        if (item == null || item.Edibility <= 0)
            return false;

        float staminaGain = Math.Max(15f, item.Edibility * 1.5f);
        float healthGain = Math.Max(10f, item.Edibility * 0.8f);

        CurrentStamina = Math.Min(MaxStamina, CurrentStamina + staminaGain);
        CurrentHealth = Math.Min(MaxHealth, CurrentHealth + healthGain);
        return true;
    }

    public static void RegenTick(NPC? lily, bool isWorking)
    {
        if (lily == null || isWorking)
            return;

        if (lily.currentLocation is StardewValley.Locations.FarmHouse)
        {
            if (CurrentStamina < MaxStamina)
                CurrentStamina = Math.Min(MaxStamina, CurrentStamina + 0.03f);
            if (CurrentHealth < MaxHealth)
                CurrentHealth = Math.Min(MaxHealth, CurrentHealth + 0.02f);
        }
    }
}