using System.Collections.Generic;
using System.Linq;
using StardewModdingAPI;
using StardewValley;

namespace LilyYourFarmmatePlus.Core;

/// <summary>
/// Penjaga keamanan inventori pemain: otomatis mem-backup seluruh isi tas pemain
/// dan memulihkannya jika terjadi bug yang mengosongkan tas secara tidak sengaja.
/// </summary>
public sealed class InventoryGuardService
{
    private readonly IModHelper _helper;
    private readonly IMonitor _monitor;
    private List<Item?> _inMemoryBackup = new();

    public InventoryGuardService(IModHelper helper, IMonitor monitor)
    {
        _helper = helper;
        _monitor = monitor;
    }

    public void RegisterCommand(ICommandHelper commands)
    {
        commands.Add(
            "lily_restore_bag",
            "Memulihkan seluruh isi tas pemain dari backup otomatis terakhir jika terjadi kehilangan item.",
            (_, _) =>
            {
                if (!Context.IsWorldReady || Game1.player == null)
                {
                    _monitor.Log("Masuk ke save game terlebih dahulu.", LogLevel.Warn);
                    return;
                }

                if (RestoreFromBackup())
                    _monitor.Log("[InventoryGuard] Seluruh isi tas pemain berhasil dipulihkan dari backup!", LogLevel.Info);
                else
                    _monitor.Log("[InventoryGuard] Belum ada data backup yang tersimpan untuk save ini.", LogLevel.Warn);
            }
        );
    }

    public void CaptureSnapshot(string reason)
    {
        if (!Context.IsWorldReady || Game1.player == null)
            return;

        int nonNullCount = Game1.player.Items.Count(item => item != null);
        if (nonNullCount == 0)
            return;

        _inMemoryBackup = new List<Item?>(Game1.player.Items.Count);
        foreach (Item? item in Game1.player.Items)
        {
            _inMemoryBackup.Add(item?.getOne() is Item clone
                ? CopyItemState(item, clone)
                : null);
        }

        _monitor.Log($"[InventoryGuard] Backup {nonNullCount} item tas pemain tersimpan ({reason}).", LogLevel.Trace);
    }

    public void VerifyOrRecoverIfWiped()
    {
        if (!Context.IsWorldReady || Game1.player == null)
            return;

        int currentCount = Game1.player.Items.Count(item => item != null);
        int backupCount = _inMemoryBackup.Count(item => item != null);

        if (currentCount == 0 && backupCount > 0)
        {
            _monitor.Log($"[InventoryGuard] PERINGATAN: Terdeteksi tas pemain kosong padahal backup memiliki {backupCount} item! Memulihkan otomatis...", LogLevel.Warn);
            RestoreFromBackup();
            Game1.addHUDMessage(new HUDMessage("InventoryGuard: Isi tasmu yang hilang berhasil dipulihkan otomatis!", HUDMessage.newQuest_type));
        }
        else if (currentCount > 0)
        {
            CaptureSnapshot("AutoSync");
        }
    }

    public bool RestoreFromBackup()
    {
        if (Game1.player == null || _inMemoryBackup.Count == 0)
            return false;

        int restored = 0;
        for (int i = 0; i < Game1.player.Items.Count; i++)
        {
            if (i < _inMemoryBackup.Count && _inMemoryBackup[i] != null)
            {
                Item src = _inMemoryBackup[i]!;
                Item copy = CopyItemState(src, src.getOne());
                Game1.player.Items[i] = copy;
                restored++;
            }
        }

        return restored > 0;
    }

    private static Item CopyItemState(Item source, Item target)
    {
        target.Stack = source.Stack;
        target.Quality = source.Quality;
        if (source is Tool srcTool && target is Tool dstTool)
        {
            dstTool.UpgradeLevel = srcTool.UpgradeLevel;
        }
        return target;
    }
}