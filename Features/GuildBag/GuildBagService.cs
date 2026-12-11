using System.Collections.Generic;
using StardewModdingAPI;
using StardewValley;
using StardewValley.GameData.Crops;
using StardewValley.Inventories;
using StardewValley.Menus;
using StardewValley.Objects;

namespace LilyYourFarmmatePlus.Features.GuildBag;

public sealed class GuildBagService
{
    private const int TotalPages = 3; // 3 x 36 = 108 slots!
    private int _currentPage = 1;
    private bool _isBagOpen;

    public bool OnButtonPressed(SButton button)
    {
        if (!Context.IsWorldReady || Game1.player == null)
            return false;

        if (_isBagOpen && Game1.activeClickableMenu is ItemGrabMenu)
        {
            if (button == SButton.Tab || button == SButton.RightShoulder)
            {
                _currentPage = (_currentPage % TotalPages) + 1;
                OpenCurrentPage();
                return true;
            }
            if (button == SButton.LeftShoulder)
            {
                _currentPage = _currentPage == 1 ? TotalPages : _currentPage - 1;
                OpenCurrentPage();
                return true;
            }
            return false;
        }

        _isBagOpen = false;

        if (Game1.activeClickableMenu != null || Game1.eventUp || Game1.dialogueUp)
            return false;

        if (button == SButton.B)
        {
            OpenCurrentPage();
            return true;
        }

        return false;
    }

    public void OpenCurrentPage()
    {
        if (Game1.player == null)
            return;

        string invId = $"AsrorEllen.GuildBag.Page{_currentPage}";
        IInventory inv = Game1.player.team.GetOrCreateGlobalInventory(invId);
        while (inv.Count < 36)
            inv.Add(null);

        Chest virtualChest = new(playerChest: true)
        {
            GlobalInventoryId = invId
        };

        _isBagOpen = true;
        Game1.playSound("openChest");
        Game1.activeClickableMenu = new ItemGrabMenu(
            inventory: inv,
            reverseGrab: false,
            showReceivingMenu: true,
            highlightFunction: InventoryMenu.highlightAllItems,
            behaviorOnItemSelectFunction: virtualChest.grabItemFromInventory,
            message: $"Lily's Guild Bag (Halaman {_currentPage}/{TotalPages})",
            behaviorOnItemGrab: virtualChest.grabItemFromChest,
            canBeExitedWithKey: true,
            showOrganizeButton: true,
            source: ItemGrabMenu.source_chest,
            sourceItem: virtualChest,
            context: virtualChest
        );

        Game1.addHUDMessage(new HUDMessage($"Tas Lily — Halaman {_currentPage}/{TotalPages} (108 Slot | Tab untuk ganti halaman)", HUDMessage.newQuest_type));
    }

    public void OpenDeliveryApprovalMenu(string taskTitle, IList<Item> items)
    {
        OpenDeliveryApprovalMenuStatic(taskTitle, items);
    }

    public static void OpenDeliveryApprovalMenuStatic(string taskTitle, IList<Item> items)
    {
        if (Game1.player == null || items == null || items.Count == 0)
            return;

        var validItems = new List<Item>();
        foreach (Item item in items)
        {
            if (item != null && item.Stack > 0)
                validItems.Add(item);
        }

        if (validItems.Count == 0)
            return;

        if (Game1.activeClickableMenu != null)
        {
            StoreItemsInLilyBox(validItems);
            return;
        }

        Game1.playSound("bigSelect");
        Game1.activeClickableMenu = new TaskDeliveryMenu(
            taskTitle,
            validItems,
            DeliverFilteredItemsToPlayer,
            StoreItemsInLilyBox
        );
    }

    public static void StoreItemsInLilyBox(IList<Item> items)
    {
        if (items == null || items.Count == 0)
            return;

        int count = 0;
        foreach (Item item in items)
        {
            if (item != null && item.Stack > 0)
            {
                AddItemToLilyBox(item);
                count++;
            }
        }

        if (count > 0)
        {
            Core.CompanionHudRenderer.Notify(Core.ModText.Pick(
                $"Stored {count} task item stack(s) safely in Lily's Bag (Key B).",
                $"Menyimpan {count} jenis item hasil kegiatan di Tas Lily (Tombol B)."
            ));
        }
    }

    public static void DeliverFilteredItemsToPlayer(IList<Item> items)
    {
        if (Game1.player == null || items == null || items.Count == 0)
            return;

        int moved = 0;
        int storedInBag = 0;

        foreach (Item item in items)
        {
            if (item == null || item.Stack <= 0)
                continue;

            int originalStack = item.Stack;
            Item preview = item.getOne();
            Item? leftover = Game1.player.addItemToInventory(item);

            if (leftover == null)
            {
                moved++;
                Game1.addHUDMessage(HUDMessage.ForItemGained(preview, originalStack));
            }
            else
            {
                int gained = originalStack - leftover.Stack;
                if (gained > 0)
                {
                    moved++;
                    Game1.addHUDMessage(HUDMessage.ForItemGained(preview, gained));
                }

                AddItemToLilyBox(leftover);
                storedInBag++;
            }
        }

        if (moved > 0 && storedInBag > 0)
        {
            Core.CompanionHudRenderer.Notify(Core.ModText.Pick(
                $"Accepted {moved} item stack(s)! {storedInBag} leftover kept safely in Lily's Bag.",
                $"Menerima {moved} item ke tasmu! Sisa {storedInBag} item diamankan di Tas Lily."
            ));
        }
        else if (moved > 0)
        {
            Core.CompanionHudRenderer.Notify(Core.ModText.Pick(
                $"Accepted {moved} item stack(s) into your backpack!",
                $"Menerima {moved} item hasil kegiatan ke tasmu!"
            ));
        }
        else if (storedInBag > 0)
        {
            Core.CompanionHudRenderer.Notify(Core.ModText.Pick(
                $"Backpack full! {storedInBag} item stack(s) kept safely in Lily's Bag.",
                $"Tasmu penuh! {storedInBag} item disimpan aman di Tas Lily."
            ));
        }
    }

    public static void AddItemToLilyBox(Item? item)
    {
        if (item == null || Game1.player == null)
            return;

        for (int page = 1; page <= TotalPages; page++)
        {
            IInventory box = Game1.player.team.GetOrCreateGlobalInventory($"AsrorEllen.GuildBag.Page{page}");
            foreach (Item? existing in box)
            {
                if (existing != null && existing.canStackWith(item))
                {
                    int leftover = existing.addToStack(item);
                    if (leftover <= 0)
                        return;
                    item.Stack = leftover;
                }
            }
        }

        for (int page = 1; page <= TotalPages; page++)
        {
            IInventory box = Game1.player.team.GetOrCreateGlobalInventory($"AsrorEllen.GuildBag.Page{page}");
            while (box.Count < 36)
                box.Add(null);
            for (int i = 0; i < box.Count; i++)
            {
                if (box[i] == null)
                {
                    box[i] = item;
                    return;
                }
            }
            if (box.Count < 36)
            {
                box.Add(item);
                return;
            }
        }

        Game1.player.addItemByMenuIfNecessary(item);
    }

    public static (int MovedStacks, int RemainingStacks) TransferAllToPlayerInventory()
    {
        if (Game1.player == null)
            return (0, 0);

        int moved = 0;
        int remaining = 0;

        for (int page = 1; page <= TotalPages; page++)
        {
            IInventory box = Game1.player.team.GetOrCreateGlobalInventory($"AsrorEllen.GuildBag.Page{page}");
            while (box.Count < 36)
                box.Add(null);

            for (int i = 0; i < box.Count; i++)
            {
                Item? slot = box[i];
                if (slot == null)
                    continue;

                if (slot.Stack <= 0)
                {
                    box[i] = null;
                    continue;
                }

                // Lepas dari GlobalInventory dulu agar NetFields.Parent SDV 1.6 tetap bersih
                box[i] = null;

                int originalStack = slot.Stack;
                Item preview = slot.getOne();
                Item? leftover = Game1.player.addItemToInventory(slot);

                if (leftover == null)
                {
                    moved++;
                    Game1.addHUDMessage(HUDMessage.ForItemGained(preview, originalStack));
                }
                else
                {
                    box[i] = leftover;
                    int gained = originalStack - leftover.Stack;
                    if (gained > 0)
                    {
                        moved++;
                        Game1.addHUDMessage(HUDMessage.ForItemGained(preview, gained));
                    }
                    remaining++;
                }
            }
        }

        return (moved, remaining);
    }

    public void DeliverBoxToMaster()
    {
        (int moved, int remaining) = TransferAllToPlayerInventory();

        if (moved > 0)
        {
            Game1.playSound("dwop");
            if (remaining > 0)
            {
                Core.CompanionHudRenderer.Notify(Core.ModText.Pick(
                    $"Lily moved {moved} item stack(s) to your inventory! {remaining} left safely in Lily's Bag.",
                    $"Lily memindahkan {moved} item ke inventory-mu! Sisa {remaining} item aman di Tas Lily."
                ));
                OpenCurrentPage();
            }
            else
            {
                Core.CompanionHudRenderer.Notify(Core.ModText.Pick(
                    $"Lily moved {moved} item stack(s) to your inventory!",
                    $"Lily memindahkan {moved} item ke inventory-mu!"
                ));
            }
        }
        else if (remaining > 0)
        {
            Core.CompanionHudRenderer.Notify(Core.ModText.Pick(
                $"Inventory full! {remaining} item stack(s) kept safely in Lily's Bag.",
                $"Inventory penuh! {remaining} item tetap disimpan di Tas Lily."
            ));
            OpenCurrentPage();
        }
    }

    public void DeliverItemsToMaster(IList<Item> items)
    {
        DeliverFilteredItemsToPlayer(items);
        if (items != null && items.Count > 0)
            Game1.playSound("dwop");
    }

    public static bool TryConsumeItem(string qualifiedItemId, int count = 1)
    {
        if (Game1.player == null || count <= 0)
            return false;

        for (int page = 1; page <= TotalPages; page++)
        {
            IInventory box = Game1.player.team.GetOrCreateGlobalInventory($"AsrorEllen.GuildBag.Page{page}");
            while (box.Count < 36)
                box.Add(null);
            for (int i = 0; i < box.Count; i++)
            {
                Item? slot = box[i];
                if (slot != null && slot.QualifiedItemId == qualifiedItemId && slot.Stack >= count)
                {
                    slot.Stack -= count;
                    if (slot.Stack <= 0)
                        box[i] = null;
                    return true;
                }
            }
        }

        return false;
    }

    public static bool HasSeedForSeason(Season currentSeason)
    {
        if (Game1.player == null)
            return false;

        Dictionary<string, CropData> cropDict = DataLoader.Crops(Game1.content);

        for (int page = 1; page <= TotalPages; page++)
        {
            IInventory box = Game1.player.team.GetOrCreateGlobalInventory($"AsrorEllen.GuildBag.Page{page}");
            foreach (Item? slot in box)
            {
                if (IsMatchingSeasonalSeed(slot, currentSeason, cropDict))
                    return true;
            }
        }

        foreach (Item? slot in Game1.player.Items)
        {
            if (IsMatchingSeasonalSeed(slot, currentSeason, cropDict))
                return true;
        }

        return false;
    }

    public static string? TryConsumeSeedForSeason(Season currentSeason)
    {
        if (Game1.player == null)
            return null;

        Dictionary<string, CropData> cropDict = DataLoader.Crops(Game1.content);

        for (int page = 1; page <= TotalPages; page++)
        {
            IInventory box = Game1.player.team.GetOrCreateGlobalInventory($"AsrorEllen.GuildBag.Page{page}");
            while (box.Count < 36)
                box.Add(null);
            for (int i = 0; i < box.Count; i++)
            {
                Item? slot = box[i];
                if (IsMatchingSeasonalSeed(slot, currentSeason, cropDict))
                {
                    string seedId = slot!.ItemId;
                    slot.Stack -= 1;
                    if (slot.Stack <= 0)
                        box[i] = null;
                    return seedId;
                }
            }
        }

        for (int i = 0; i < Game1.player.Items.Count; i++)
        {
            Item? slot = Game1.player.Items[i];
            if (IsMatchingSeasonalSeed(slot, currentSeason, cropDict))
            {
                string seedId = slot!.ItemId;
                slot.Stack -= 1;
                if (slot.Stack <= 0)
                    Game1.player.Items[i] = null;
                return seedId;
            }
        }

        return null;
    }

    private static bool IsMatchingSeasonalSeed(Item? slot, Season currentSeason, Dictionary<string, CropData> cropDict)
    {
        if (slot == null || slot.Stack <= 0 || slot.Category != StardewValley.Object.SeedsCategory)
            return false;

        return cropDict.TryGetValue(slot.ItemId, out CropData? cropData)
            && cropData.Seasons != null
            && cropData.Seasons.Contains(currentSeason);
    }
}