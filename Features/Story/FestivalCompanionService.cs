using System;
using LilyYourFarmmatePlus.Core;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace LilyYourFarmmatePlus.Features.Story;

/// <summary>
/// Menambahkan Lily ke seluruh 8 festival utama Stardew Valley 1.6 (Data/Festivals/*)
/// lengkap dengan posisi berdiri yang aman serta dialog khusus tiap festival (Tahun 1, Tahun 2+, & Spouse).
/// </summary>
public sealed class FestivalCompanionService
{
    private sealed record FestivalSpot(
        string AssetName,
        int TileX,
        int TileY,
        int Facing,
        Func<string> DialogueYear1,
        Func<string> DialogueYear2,
        Func<string> DialogueSpouse
    );

    private static readonly FestivalSpot[] Festivals =
    {
        new(
            "Data/Festivals/spring13",
            29, 64, 2,
            () => ModText.Pick(
                "Look at all these colorful eggs hidden around the square, Master! I bet you'll find the most during the Egg Hunt—I'll be cheering for you from right here~$2",
                "Lihat telur-telur warna-warni yang disembunyikan di alun-alun ini, Master! Aku yakin Master bakal dapat paling banyak saat Egg Hunt nanti—aku dukung dari sini ya~$2"
            ),
            () => ModText.Pick(
                "Another Egg Festival together, Master~ Watching everyone race around the town square never gets old. Good luck out there!$1",
                "Egg Festival lagi bareng Master~ Melihat semua orang berlarian keliling alun-alun selalu seru. Semangat berburu telurnya ya, Master!$1"
            ),
            () => ModText.Pick(
                "Bring back a big basket of eggs for us, dear Master~ Seeing you have fun at the festival makes me so happy.$6",
                "Bawa pulang sekeranjang penuh telur buat kita ya, Master sayang~ Melihat Master senang di festival bikin aku bahagia sekali.$6"
            )
        ),
        new(
            "Data/Festivals/spring24",
            15, 29, 2,
            () => ModText.Pick(
                "The scent of spring blossoms out here in the forest is so soothing... Watching everyone prepare for the Flower Dance feels like a dream, Master~$7",
                "Aroma bunga musim semi di tengah hutan ini menenangkan sekali... Melihat semua orang bersiap untuk Flower Dance rasanya seperti mimpi, Master~$7"
            ),
            () => ModText.Pick(
                "I wove a tiny flower charm this morning for good luck! Enjoy the music and the fresh forest air today, Master~$1",
                "Tadi pagi aku merangkai hiasan bunga kecil pembawa keberuntungan! Nikmati musik dan udara segar hutan hari ini ya, Master~$1"
            ),
            () => ModText.Pick(
                "Being surrounded by flowers with you by my side is my favorite spring memory, Master~ Let's enjoy the dance together.$6",
                "Dikelilingi bunga-bunga dengan Master di sisiku adalah kenangan musim semi favoritku~ Ayo kita nikmati tariannya bareng.$6"
            )
        ),
        new(
            "Data/Festivals/summer11",
            33, 18, 1,
            () => ModText.Pick(
                "The aroma from that giant Luau soup pot is incredible! I wonder what ingredient you brought for the Governor's taste test, Master~$2",
                "Aroma dari panci sup raksasa Luau itu harum banget! Aku penasaran bahan apa yang Master bawa buat dicicipi Gubernur nanti~$2"
            ),
            () => ModText.Pick(
                "Nothing beats the summer ocean breeze at the Luau~ Let's hope the Governor loves this year's soup even more!$1",
                "Tidak ada yang mengalahkan angin pantai musim panas saat Luau~ Semoga Gubernur makin suka dengan sup tahun ini ya, Master!$1"
            ),
            () => ModText.Pick(
                "The beach looks so bright today, Master~ After the soup tasting, let's walk along the shoreline together for a bit.$6",
                "Pantainya cerah sekali hari ini, Master~ Setelah sesi cicip sup selesai, kita jalan santai di pinggir pantai sebentar yuk.$6"
            )
        ),
        new(
            "Data/Festivals/summer28",
            33, 24, 2,
            () => ModText.Pick(
                "The ocean glows so softly tonight... Watching the Moonlight Jellies drift past the pier with you feels truly magical, Master~$6",
                "Lautnya berkilau lembut sekali malam ini... Menyaksikan ubur-ubur Moonlight Jellies melintas di dermaga bareng Master rasanya penuh keajaiban~$6"
            ),
            () => ModText.Pick(
                "Summer goes by so fast, doesn't it? I'm glad we get to end the season watching the glowing jellies together again, Master~$7",
                "Musim panas berlalu cepat sekali ya? Aku senang kita bisa menutup musim ini sambil melihat ubur-ubur bercahaya lagi bareng Master~$7"
            ),
            () => ModText.Pick(
                "Stay close to me in the night breeze, Master~ Watching the emerald lights on the water with you is all I could ever wish for.$6",
                "Dekat-dekat denganku di angin malam ini ya, Master~ Melihat cahaya hijau di atas air bareng Master sudah lebih dari cukup buatku.$6"
            )
        ),
        new(
            "Data/Festivals/fall16",
            32, 63, 2,
            () => ModText.Pick(
                "Whoa, the Stardew Valley Fair is huge! There are games, food stalls, and grange displays everywhere—don't forget to show off our farm's best harvest, Master!$2",
                "Wah, Stardew Valley Fair meriah sekali! Ada banyak permainan, kedai makanan, dan pameran hasil kebun—jangan lupa pamerkan hasil panen terbaik kebun kita ya, Master!$2"
            ),
            () => ModText.Pick(
                "The autumn leaves and festival banners look amazing together~ Have you tried winning star tokens at the booths yet, Master?$1",
                "Daun-daun musim gugur dan spanduk festival terlihat serasi banget~ Master sudah coba mengumpulkan token bintang di stan permainan belum?$1"
            ),
            () => ModText.Pick(
                "Everyone in town is admiring how well our farm is doing, Master~ I'm so proud of everything we've built together.$6",
                "Semua warga kota memuji betapa majunya kebun kita, Master~ Aku bangga sekali dengan semua yang sudah kita bangun bersama.$6"
            )
        ),
        new(
            "Data/Festivals/fall27",
            30, 61, 0,
            () => ModText.Pick(
                "Eek—those glowing jack-o'-lanterns and skeletons look spooky! If you're going into the haunted maze, be careful and come back safely to me, Master~$1",
                "Hii—lentera labu dan tengkorak itu seram juga ya! Kalau Master mau masuk ke labirin berhantu, hati-hati dan cepat kembali ke sini ya~$1"
            ),
            () => ModText.Pick(
                "I'm brave enough to watch the Spirit's Eve decorations this year, as long as you're nearby, Master~ Enjoy the autumn treats!$7",
                "Tahun ini aku sudah lebih berani melihat dekorasi Spirit's Eve, asal Master ada di dekat sini~ Nikmati hidangan musim gugurnya ya, Master!$7"
            ),
            () => ModText.Pick(
                "Even on a spooky night like Spirit's Eve, I feel completely safe whenever you're around, Master~ Good luck in the maze!$6",
                "Bahkan di malam menyeramkan seperti Spirit's Eve, aku selalu merasa aman selama ada Master~ Semangat menaklukkan labirinnya ya!$6"
            )
        ),
        new(
            "Data/Festivals/winter8",
            64, 34, 1,
            () => ModText.Pick(
                "Brrr, the frozen lake is chilly, Master! Make sure your hands stay warm while ice fishing—I'll be cheering for every catch you reel in~$2",
                "Brrr, danau bekunya dingin sekali, Master! Jaga tanganmu tetap hangat saat memancing di es ya—aku bakal sorakin setiap ikan yang Master dapat~$2"
            ),
            () => ModText.Pick(
                "Look how sparkling the ice sculptures are in the winter sun~ Show everyone your fishing skills out on the ice today, Master!$1",
                "Lihat betapa berkilaunya patung-patung es di bawah matahari musim dingin~ Tunjukkan keahlian memancing Master di atas es hari ini!$1"
            ),
            () => ModText.Pick(
                "When the ice fishing competition wraps up, let's head home by the warm fireplace together, Master~$6",
                "Begitu lomba memancing di es selesai, kita pulang menghangatkan diri di depan perapian bareng ya, Master~$6"
            )
        ),
        new(
            "Data/Festivals/winter25",
            26, 61, 2,
            () => ModText.Pick(
                "The Feast of the Winter Star feels so warm and full of kindness... Thank you for giving me a home and letting me celebrate with everyone, Master~$6",
                "Feast of the Winter Star terasa hangat dan penuh kebaikan... Terima kasih sudah memberiku rumah dan mengajakku merayakannya bersama semua orang, Master~$6"
            ),
            () => ModText.Pick(
                "Look how tall and bright the Winter Star tree is! I hope your secret gift exchange brings a big smile to your face today, Master~$1",
                "Lihat betapa tinggi dan terangnya pohon Winter Star itu! Semoga tukar kado rahasianya bikin Master tersenyum lebar hari ini~$1"
            ),
            () => ModText.Pick(
                "Having you in my life is the greatest Winter Star gift I could ever ask for, Master~ Merry Winter Star!$6",
                "Memiliki Master dalam hidupku adalah hadiah Winter Star terindah yang pernah kumiliki~ Selamat Winter Star, Master!$6"
            )
        )
    };

    public bool OnAssetRequested(AssetRequestedEventArgs e, RomanceSaveData saveData, ModConfig config)
    {
        if (config.QuestMode && saveData.StoryStage < 4)
            return false;

        foreach (FestivalSpot spot in Festivals)
        {
            if (!e.NameWithoutLocale.IsEquivalentTo(spot.AssetName))
                continue;

            e.Edit(asset =>
            {
                var dict = asset.AsDictionary<string, string>().Data;
                string npcId = LilyFinder.CompanionNpcId;

                if (dict.TryGetValue("set-up", out string? setupScript) && !string.IsNullOrWhiteSpace(setupScript))
                {
                    string warpCmd = $"warp {npcId} {spot.TileX} {spot.TileY}/faceDirection {npcId} {spot.Facing}";
                    if (!setupScript.Contains($"warp {npcId} ", StringComparison.Ordinal))
                    {
                        int playerCtrlIdx = setupScript.IndexOf("/playerControl ", StringComparison.Ordinal);
                        dict["set-up"] = playerCtrlIdx >= 0
                            ? setupScript.Insert(playerCtrlIdx, $"/{warpCmd}")
                            : $"{setupScript.TrimEnd('/')}/{warpCmd}";
                    }
                }

                dict[npcId] = spot.DialogueYear1();
                dict[$"{npcId}_y2"] = spot.DialogueYear2();
                dict[$"{npcId}_spouse"] = spot.DialogueSpouse();
            });

            return true;
        }

        return false;
    }

    public static void InvalidateAll(IModHelper helper)
    {
        foreach (FestivalSpot spot in Festivals)
            helper.GameContent.InvalidateCache(spot.AssetName);
    }
}