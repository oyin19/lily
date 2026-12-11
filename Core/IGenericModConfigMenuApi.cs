using System;
using System.Reflection;
using StardewModdingAPI;

namespace LilyYourFarmmatePlus.Core;

/// <summary>
/// Registers mod options with Generic Mod Config Menu (spacechase0.GenericModConfigMenu)
/// via reflection so no extra SMAPI.Toolkit.Interfaces assembly reference is needed.
/// </summary>
public static class GmcmRegistrar
{
    public static void TryRegister(IModHelper helper, object modInstance, Func<ModConfig> getConfig, Action<ModConfig> setConfig, Action? onSaved = null)
    {
        try
        {
            object? manifest = modInstance.GetType().GetProperty("ModManifest")?.GetValue(modInstance);
            object? api = helper.ModRegistry.GetApi("spacechase0.GenericModConfigMenu");
            if (manifest == null || api == null)
                return;

            Type apiType = api.GetType();
            MethodInfo? register = apiType.GetMethod("Register");
            MethodInfo? addSection = apiType.GetMethod("AddSectionTitle");
            MethodInfo? addBool = apiType.GetMethod("AddBoolOption");
            MethodInfo? addInt = FindIntNumberOption(apiType);

            if (register == null)
                return;

            register.Invoke(api, new object[]
            {
                manifest,
                (Action)(() => setConfig(new ModConfig())),
                (Action)(() =>
                {
                    helper.WriteConfig(getConfig());
                    onSaved?.Invoke();
                }),
                false
            });

            addSection?.Invoke(api, new object?[]
            {
                manifest,
                (Func<string>)(() => ModText.Pick("Gameplay & Story Mode", "Mode Permainan & Cerita")),
                null
            });

            addBool?.Invoke(api, new object?[]
            {
                manifest,
                (Func<bool>)(() => getConfig().QuestMode),
                (Action<bool>)(val => getConfig().QuestMode = val),
                (Func<string>)(() => ModText.Pick("Quest Mode (Story Progression)", "Quest Mode (Alur Cerita)")),
                (Func<string>)(() => ModText.Pick(
                    "When ON (true): Lily appears only after you rescue her on Mines Floor 120. When OFF (false): Lily is available right from Day 1.",
                    "Jika AKTIF (true): Lily baru muncul setelah diselamatkan di Mines Lantai 120. Jika NONAKTIF (false): Lily langsung hadir sejak Hari 1."
                )),
                "QuestMode"
            });

            addSection?.Invoke(api, new object?[]
            {
                manifest,
                (Func<string>)(() => ModText.Pick("Farm Helper & Chat Settings", "Pengaturan Asisten Kebun & Obrolan")),
                null
            });

            if (addInt != null)
            {
                addInt.Invoke(api, new object?[]
                {
                    manifest,
                    (Func<int>)(() => getConfig().FarmWorkDurationInGameMinutes),
                    (Action<int>)(val => getConfig().FarmWorkDurationInGameMinutes = val),
                    (Func<string>)(() => ModText.Pick("Farm Work Duration (In-Game Minutes)", "Durasi Kerja Kebun (Menit Game)")),
                    null,
                    20,
                    240,
                    10,
                    null,
                    "FarmWorkDuration"
                });

                addInt.Invoke(api, new object?[]
                {
                    manifest,
                    (Func<int>)(() => getConfig().ChatCooldownSeconds),
                    (Action<int>)(val => getConfig().ChatCooldownSeconds = val),
                    (Func<string>)(() => ModText.Pick("Ambient Chat Cooldown (Seconds)", "Cooldown Obrolan Ambient (Detik)")),
                    null,
                    10,
                    300,
                    5,
                    null,
                    "ChatCooldown"
                });

                addInt.Invoke(api, new object?[]
                {
                    manifest,
                    (Func<int>)(() => getConfig().DailyChatFriendshipPoints),
                    (Action<int>)(val => getConfig().DailyChatFriendshipPoints = val),
                    (Func<string>)(() => ModText.Pick("Daily Chat Friendship Points", "Poin Pertemanan Harian")),
                    null,
                    0,
                    100,
                    5,
                    null,
                    "DailyFriendship"
                });
            }
        }
        catch
        {
            // Ignore if GMCM version differs
        }
    }

    private static MethodInfo? FindIntNumberOption(Type apiType)
    {
        foreach (MethodInfo m in apiType.GetMethods())
        {
            if (m.Name != "AddNumberOption")
                continue;

            ParameterInfo[] p = m.GetParameters();
            if (p.Length >= 4 && p[1].ParameterType == typeof(Func<int>))
                return m;
        }
        return null;
    }
}
