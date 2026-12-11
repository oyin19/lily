using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace LilyYourFarmmatePlus.Features.FarmHelper;

public sealed class CjbSeedCatalogService
{
    private readonly IModHelper _helper;
    private readonly IMonitor _monitor;

    public CjbSeedCatalogService(IModHelper helper, IMonitor monitor)
    {
        _helper = helper;
        _monitor = monitor;
    }

    public void OpenDelayedWithSeedFilter(string seasonName)
    {
        string filterKeyword = $"{seasonName} Seeds";
        Game1.addHUDMessage(new HUDMessage($"Lily menyiapkan katalog bibit ({filterKeyword} | 30 detik)", HUDMessage.newQuest_type));

        _helper.Events.GameLoop.UpdateTicked += OnDelayedOpenTick;
    }

    private void OnDelayedOpenTick(object? sender, StardewModdingAPI.Events.UpdateTickedEventArgs e)
    {
        if (Game1.activeClickableMenu != null)
            return;

        _helper.Events.GameLoop.UpdateTicked -= OnDelayedOpenTick;

        if (!TryOpenCjbSpawnerMenu())
            OpenFallbackSeasonalSeedGrabMenu(Game1.season, FarmTileScanner.GetSeasonLabel(Game1.season));
    }

    public void DebugOpenCjb()
    {
        _monitor.Log("[CJB-Debug] === Memulai Diagnosa CJB Item Spawner ===", LogLevel.Alert);
        bool success = TryOpenCjbSpawnerMenu();
        _monitor.Log($"[CJB-Debug] Hasil akhir TryOpenCjbSpawnerMenu: {(success ? "BERHASIL TERBUKA" : "GAGAL (Fallback ke ItemGrabMenu)")}", success ? LogLevel.Info : LogLevel.Warn);

        if (!success && Context.IsWorldReady)
            OpenFallbackSeasonalSeedGrabMenu(Game1.season, FarmTileScanner.GetSeasonLabel(Game1.season));
    }

    public bool TryOpenCjbSpawnerMenu()
    {
        if (!_helper.ModRegistry.IsLoaded("CJBok.ItemSpawner"))
            return false;

        try
        {
            object? cjbModInstance = FindCjbModInstance();
            if (cjbModInstance == null)
            {
                _monitor.Log("[CJB-Debug] Instance CJBItemSpawner.ModEntry tetap tidak ditemukan di SMAPI Registry.", LogLevel.Warn);
                return false;
            }

            Type modEntryType = cjbModInstance.GetType();
            _monitor.Log($"[CJB-Debug] ModEntry ditemukan: {modEntryType.FullName}", LogLevel.Info);

            MethodInfo? buildMenu = modEntryType
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => m.Name == "BuildMenu" || typeof(IClickableMenu).IsAssignableFrom(m.ReturnType));

            if (buildMenu == null)
            {
                var names = modEntryType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Select(m => $"{m.ReturnType.Name} {m.Name}({m.GetParameters().Length})");
                _monitor.Log($"[CJB-Debug] BuildMenu tidak ditemukan. Method tersedia: [{string.Join(", ", names)}]", LogLevel.Warn);
                return false;
            }

            ParameterInfo[] parameters = buildMenu.GetParameters();
            object?[] args = new object?[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].HasDefaultValue)
                    args[i] = parameters[i].DefaultValue;
                else if (parameters[i].ParameterType == typeof(string))
                    args[i] = "Seeds";
            }

            if (buildMenu.Invoke(cjbModInstance, args) is IClickableMenu spawnedMenu)
            {
                Game1.activeClickableMenu = spawnedMenu;
                ApplySeedsFilterToItemMenu(spawnedMenu);
                _monitor.Log("[CJB-Debug] CJB Item Spawner asli berhasil terbuka dengan filter 'Seeds'!", LogLevel.Info);
                return true;
            }
        }
        catch (Exception ex)
        {
            _monitor.Log($"[CJB-Debug] EXCEPTION: {ex.GetType().Name} -> {ex.Message}", LogLevel.Error);
            if (ex.InnerException != null)
                _monitor.Log($"[CJB-Debug] INNER EXCEPTION: {ex.InnerException.GetType().Name} -> {ex.InnerException.Message}", LogLevel.Error);
        }

        return false;
    }

    private object? FindCjbModInstance()
    {
        // 1. Ambil objek Registry internal di dalam ModRegistryHelper (SMAPI 4.x)
        object helperRegistry = _helper.ModRegistry;
        object? internalRegistry = helperRegistry.GetType()
            .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Select(f => f.GetValue(helperRegistry))
            .FirstOrDefault(v => v != null && v.GetType().Name.Contains("ModRegistry", StringComparison.OrdinalIgnoreCase));

        object[] containers = internalRegistry != null
            ? new[] { internalRegistry, helperRegistry }
            : new[] { helperRegistry };

        foreach (object container in containers)
        {
            foreach (FieldInfo field in container.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.GetValue(container) is not IEnumerable collection || collection is string)
                    continue;

                foreach (object? entry in collection)
                {
                    if (entry == null)
                        continue;

                    object target = entry.GetType().GetProperty("Value")?.GetValue(entry) ?? entry;
                    PropertyInfo? modProp = target.GetType().GetProperty("Mod", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (modProp?.GetValue(target) is Mod modInstance
                        && string.Equals(modInstance.GetType().Assembly.GetName().Name, "CJBItemSpawner", StringComparison.OrdinalIgnoreCase))
                    {
                        return modInstance;
                    }
                }
            }
        }

        return null;
    }

    private static void ApplySeedsFilterToItemMenu(IClickableMenu menu)
    {
        Type menuType = menu.GetType();

        foreach (FieldInfo field in menuType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (field.GetValue(menu) is TextBox searchBox)
            {
                searchBox.Text = "Seeds";
                searchBox.Selected = true;
            }
        }

        MethodInfo? filterMethod = menuType
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(m => m.Name is "FilterItems" or "ResetItemView" or "RefreshItems" && m.GetParameters().Length == 0);

        filterMethod?.Invoke(menu, null);
    }

    public static void OpenFallbackSeasonalSeedGrabMenu(Season currentSeason, string seasonName)
    {
        var cropDict = DataLoader.Crops(Game1.content);
        var seedList = new List<Item>();

        foreach (var pair in cropDict)
        {
            if (pair.Value.Seasons != null && pair.Value.Seasons.Contains(currentSeason))
            {
                Item seed = ItemRegistry.Create($"(O){pair.Key}", 99);
                if (seed.Category == StardewValley.Object.SeedsCategory)
                    seedList.Add(seed);
            }
        }

        if (seedList.Count == 0)
            return;

        Game1.playSound("openChest");
        Game1.activeClickableMenu = new ItemGrabMenu(
            inventory: seedList,
            reverseGrab: false,
            showReceivingMenu: true,
            highlightFunction: InventoryMenu.highlightAllItems,
            behaviorOnItemSelectFunction: (_, _) => { },
            message: $"Katalog Bibit {seasonName} (Ambil ke Tas)",
            behaviorOnItemGrab: (item, who) =>
            {
                who.addItemToInventoryBool(item.getOne());
                Game1.playSound("coin");
            },
            canBeExitedWithKey: true,
            showOrganizeButton: false
        );
    }
}