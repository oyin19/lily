using LilyYourFarmmatePlus.Features.FarmHelper;
using StardewModdingAPI;
using StardewValley;

namespace LilyYourFarmmatePlus.Features.Diagnostics;

public sealed class FarmHelperDebugger
{
    private readonly IMonitor _monitor;
    private readonly FarmHelperService _farmHelper;

    public FarmHelperDebugger(IMonitor monitor, FarmHelperService farmHelper)
    {
        _monitor = monitor;
        _farmHelper = farmHelper;
    }

    public void Register(ICommandHelper commands)
    {
        commands.Add(
            "lily_debug_farm",
            "Mencetak status terkini pekerjaan kebun dan status internal FarmHelperService.",
            (_, _) =>
            {
                if (!Context.IsWorldReady)
                {
                    _monitor.Log("Masuk ke save game terlebih dahulu.", LogLevel.Warn);
                    return;
                }
                _monitor.Log($"[FarmHelper Status] {_farmHelper.GetDebugSummary()}", LogLevel.Info);
            }
        );

        commands.Add(
            "lily_reset_farm",
            "Mereset batas harian pekerjaan kebun Lily agar bisa diuji ulang hari ini.",
            (_, _) =>
            {
                if (!Context.IsWorldReady)
                {
                    _monitor.Log("Masuk ke save game terlebih dahulu.", LogLevel.Warn);
                    return;
                }
                _farmHelper.ResetAllDailyLimits();
                _monitor.Log("Batas harian pekerjaan kebun Lily telah direset.", LogLevel.Info);
            }
        );

        commands.Add(
            "lily_where",
            "Menampilkan lokasi map, koordinat tile, dan status aktivitas Lily saat ini.",
            (_, _) =>
            {
                if (!Context.IsWorldReady)
                {
                    _monitor.Log("Masuk ke save game terlebih dahulu.", LogLevel.Warn);
                    return;
                }

                NPC? lily = Core.LilyFinder.FindLily();
                if (lily == null)
                {
                    _monitor.Log("[LilyWhere] Lily belum ter-spawn di dunia saat ini.", LogLevel.Warn);
                    Game1.addHUDMessage(new HUDMessage("Lily belum ter-spawn saat ini.", HUDMessage.error_type));
                    return;
                }

                string locName = lily.currentLocation?.NameOrUniqueName ?? "Unknown";
                string moving = lily.controller != null ? "Berjalan" : "Diam";
                string info = $"Lily di {locName} ({lily.TilePoint.X}, {lily.TilePoint.Y}) | {moving} | {_farmHelper.GetDebugSummary()}";
                _monitor.Log($"[LilyWhere] {info}", LogLevel.Info);
                Game1.addHUDMessage(new HUDMessage($"Lily: {locName} ({lily.TilePoint.X},{lily.TilePoint.Y}) - {moving}", HUDMessage.newQuest_type));
            }
        );

        commands.Add(
            "lily_debug_cjb",
            "Menjalankan diagnosa refleksi CJB Item Spawner dan mencetak detail log ke terminal SMAPI.",
            (_, _) =>
            {
                if (!Context.IsWorldReady)
                {
                    _monitor.Log("Masuk ke save game terlebih dahulu sebelum menjalankan lily_debug_cjb.", LogLevel.Warn);
                    return;
                }
                _farmHelper.DebugOpenCjb();
            }
        );
    }
}