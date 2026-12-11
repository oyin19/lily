using System;
using System.Collections.Generic;
using System.Linq;
using LilyYourFarmmatePlus.Core;
using StardewValley;
using StardewValley.Quests;

namespace LilyYourFarmmatePlus.Features.CasualChat;

/// <summary>
/// Provides 100+ contextual, randomized Indonesian dialogues for Lily based on
/// time of day, season, date/day-of-week, weather, NPC birthdays, active journal quests,
/// story stage, and relationship state, plus work-offer prompts and warm closing lines.
/// </summary>
public static class RichDialoguePool
{
    private static readonly Random Rng = new();
    private static string _lastLine = string.Empty;

    private static readonly string[] MorningLines =
    {
        "Selamat pagi, Master! Udara pagi ini segar sekali, rasanya bersemangat memulai hari bersamamu~$2",
        "Pagi, Master~ Aku sudah bangun lebih awal dan merapikan diri biar siap membantumu!$2",
        "Matahari pagi baru saja naik... jangan lupa sarapan dulu ya, Master!$1",
        "Selamat pagi! Embun di rumput masih berkilau, indah sekali dilihat dari depan rumah.$0",
        "Pagi yang cerah, Master~ Semoga hasil kebun kita hari ini melimpah!$2",
        "Aroma kopi pagi memang paling enak... Master sudah minum sesuatu belum?$1",
        "Selamat pagi, Master! Aku tadi sempat mendengar burung-burung berkicau di dekat kebun.$0",
        "Hari baru, semangat baru! Kalau ada yang perlu dikerjakan pagi ini, bilang saja padaku ya~$2",
        "Pagi, Master~ Tidurmu semalam nyenyak? Kamu kelihatan jauh lebih segar hari ini!$1",
        "Udara sejuk begini enak sekali untuk mulai merawat tanaman di kebun.$0",
        "Selamat pagi! Aku sudah siap menemani Master dari pagi sampai sore nanti~$2",
        "Pagi, Master~ Jangan terburu-buru ya, kita kerjakan pelan-pelan bersama.$1"
    };

    private static readonly string[] NoonLines =
    {
        "Selamat siang, Master~ Matahari sedang terik, jangan lupa minum air ya!$0",
        "Sudah siang nih, Master! Jangan terlalu memaksakan diri di bawah panas matahari.$1",
        "Siang, Master~ Kalau kamu capek mencangkul atau menyiram, serahkan saja padaku!$2",
        "Perutku mulai bunyi sedikit... Master sudah makan siang belum?$1",
        "Suasana siang di lembah ini selalu terasa damai ya, Master.$0",
        "Selamat siang! Semangat kerjamu luar biasa, tapi istirahat sebentar juga penting lho~$1",
        "Langit siang ini biru sekali... enak rasanya melihat kebun yang hijau luas.$2",
        "Siang, Master~ Ada rencana pergi ke desa atau tetap di kebun hari ini?$0",
        "Kalau energimu mulai turun, makan camilan dulu ya Master, jangan sampai pingsan!$1",
        "Selamat siang! Aku senang bisa terus berada di sisimu di hari yang cerah ini~$2"
    };

    private static readonly string[] AfternoonLines =
    {
        "Sore, Master~ Langit sudah mulai berubah warna menjadi jingga hangat.$0",
        "Angin sore di kebun terasa sejuk sekali ya, Master... cocok untuk melepas penat.$1",
        "Sudah sore nih! Banyak sekali yang berhasil kita selesaikan hari ini~$2",
        "Selamat sore, Master~ Jangan lupa cek apakah semua hewan ternak sudah diberi makan.$0",
        "Cahaya matahari sore bikin seluruh kebun kelihatan keemasan, cantik sekali!$2",
        "Sore begini enaknya jalan santai sebentar sambil melihat tanaman tumbuh.$1",
        "Master, kamu kelihatan sedikit lelah... mau aku yang lanjutkan sisa pekerjaan sore ini?$1",
        "Sebentar lagi malam tiba, pastikan semua hasil panen sudah masuk ke kotak pengiriman ya!$0",
        "Sore yang tenang, Master~ Rasanya bersyukur bisa tinggal di tempat seindah ini.$1",
        "Halo sore, Master! Aku masih punya banyak tenaga kalau kamu butuh bantuan~$2"
    };

    private static readonly string[] EveningLines =
    {
        "Malam sudah mulai turun, Master... Kamu sudah bekerja keras sepanjang hari ini.$1",
        "Selamat malam, Master~ Langit penuh bintang di atas kebun terlihat tenang sekali.$0",
        "Suara jangkrik malam di luar terasa menenangkan ya, Master.$1",
        "Jangan tidur terlalu larut ya, Master... nanti besok pagi bangunnya kesiangan lho!$1",
        "Malam, Master~ Aku senang bisa menutup hari yang panjang ini bersamamu.$2",
        "Udara malam mulai dingin, ayo masuk ke dalam rumah sebentar lagi ya.$1",
        "Sudah lewat jam makan malam, Master. Semoga kamu sudah makan sesuatu yang hangat~$1",
        "Malam yang damai... rasakan betapa tenangnya Pelican Town saat semua orang mulai beristirahat.$0",
        "Hati-hati kalau keluar malam-malam ya, Master, jalannya agak gelap.$1",
        "Sudah malam nih, Master~ Kalau masih ada urusan kecil, biar kubantu cepat-cepat!$2"
    };

    private static readonly string[] LateNightLines =
    {
        "Master! Sudah larut sekali... ayo segera tidur sebelum jam 2 pagi!$1",
        "Huaaah... mataku mulai berat, Master. Jangan sampai kamu ketiduran di luar rumah ya!$1",
        "Ini sudah lewat tengah malam, Master! Kesehatanmu lebih penting dari pekerjaan kebun.$1",
        "Ayo istirahat, Master~ Besok kita bisa lanjutkan semuanya dengan tenaga penuh!$1"
    };

    private static readonly string[] SpringLines =
    {
        "Musim semi selalu jadi favoritku! Kelopak bunga beterbangan di mana-mana~$2",
        "Di musim semi begini, bibit seperti Parsnip, Cauliflower, dan Strawberry tumbuh subur sekali!$0",
        "Aroma bunga musim semi bikin suasana hati langsung cerah ya, Master!$2",
        "Rumput hijau mulai tumbuh lagi di seluruh kebun, tandanya tahun baru pertanian dimulai~$1",
        "Musim semi itu hangat dan lembut... rasanya seperti awal kisah yang baru.$0",
        "Jangan lupa cek semak-semak di pertengahan musim semi untuk Salmonberry ya, Master!$1",
        "Angin musim semi membawa wangi tanah basah dan bunga liar yang segar.$2",
        "Senang sekali melihat kebun kita mulai penuh dengan tunas-tunas hijau di musim semi!$0"
    };

    private static readonly string[] SummerLines =
    {
        "Musim panas memang terik, tapi Blueberry dan Melon di musim ini menguntungkan sekali!$2",
        "Panas sekali hari ini, Master~ Enak ya kalau habis kerja kita minum yang dingin-dingin!$1",
        "Di musim panas begini, kunang-kunang di malam hari terlihat seperti bintang jatuh.$0",
        "Jangan lupa pasang banyak sprinkler atau panggil aku untuk menyiram di musim panas ya!$2",
        "Suara ombak di pantai saat musim panas pasti terdengar sangat menyegarkan~$1",
        "Starfruit dan Hops sangat bagus ditanam musim ini, Master!$0",
        "Langit musim panas selalu biru cerah, bikin semangat kerja ikut membara!$2",
        "Kalau kepanasan, berteduh dulu sebentar di teras rumah ya, Master.$1"
    };

    private static readonly string[] FallLines =
    {
        "Musim gugur tiba! Daun-daun oranye dan merah yang berguguran indah sekali ya, Master~$2",
        "Cranberry dan Pumpkin di musim gugur bisa bikin tabungan kita melonjak drastis!$0",
        "Udara musim gugur yang sejuk ini paling nyaman untuk bekerja di kebun seharian.$1",
        "Aku suka suara gemerisik daun kering saat kita berjalan di sekitar desa.$0",
        "Musim gugur selalu terasa hangat dan romantis, apalagi saat sore hari~$1",
        "Jangan lupa kumpulkan Blackberry dari semak-semak di awal musim gugur ya, Master!$1",
        "Aroma labu dan rempah musim gugur bikin aku ingin mencoba memasak sesuatu!$2",
        "Persiapkan juga jerami di Silo sebelum musim dingin datang nanti ya, Master.$0"
    };

    private static readonly string[] WinterLines =
    {
        "Brrr... musim dingin memang menggigilkan, tapi salju putih di kebun cantik sekali!$1",
        "Karena tanaman biasa tidak tumbuh di luar saat musim dingin, kita bisa fokus ke Mines atau ternak~$0",
        "Master, pakai baju yang hangat ya! Jangan sampai kamu masuk angin di tengah salju.$1",
        "Api perapian di dalam FarmHouse terasa paling nyaman di musim dingin seperti ini.$2",
        "Salju yang turun pelan-pelan bikin seluruh desa terlihat seperti negeri dongeng~$1",
        "Musim dingin adalah waktu yang pas untuk meng-upgrade alat di tempat Clint atau menata kebun!$0",
        "Tanganku agak dingin, tapi berada di dekat Master selalu terasa hangat~$1",
        "Jangan lupa tetap beri makan ternak di dalam Coop dan Barn saat musim dingin ya, Master.$1"
    };

    private static readonly string[] RainLines =
    {
        "Suara hujan di luar terasa menenangkan ya, Master... Semoga kamu tetap hangat hari ini.$1",
        "Hore, hujan! Tanaman di luar otomatis tersiram, jadi kita punya lebih banyak waktu luang~$2",
        "Hari hujan begini cocok sekali untuk turun ke Mines atau memancing ikan khusus hujan!$0",
        "Aroma tanah saat hujan turun selalu bikin pikiran jadi rileks, ya kan Master?$1",
        "Hati-hati jalanan licin saat hujan begini ya, Master.$1",
        "Kalau ada petir di luar, pastikan Lightning Rod kita sudah terpasang untuk mengumpulkan Battery Pack!$0"
    };

    private static readonly string[] DateAndDayLines =
    {
        "Awal bulan baru! Saatnya merencanakan bibit apa saja yang akan kita tanam bulan ini~$2",
        "Sudah masuk akhir bulan nih, Master! Pastikan tanaman yang ditanam masih sempat panen sebelum ganti musim ya.$1",
        "Akhir pekan tiba! Suasana desa biasanya lebih ramai di hari seperti ini~$2",
        "Hari ini hari Rabu—kalau Community Center belum selesai, toko Tuan Pierre biasanya tutup lho, Master.$0",
        "Pertengahan bulan sudah di depan mata, cepat sekali waktu berlalu bersamamu ya, Master~$1"
    };

    private static readonly string[] RomanceAndBondLines =
    {
        "Master, terima kasih sudah selalu baik dan sabar padaku... aku benar-benar bahagia di sini~$9",
        "Setiap kali melihatmu pulang ke kebun, hatiku selalu terasa hangat dan tenang.$1",
        "Aku tidak pernah menyangka hidup di kebun bersamamu bisa seindah ini, Master~$9",
        "Kalau suatu hari Master merasa lelah, bersandarlah padaku... aku selalu ada untukmu.$1",
        "Bekerja bahu-membahu denganmu setiap hari adalah hal favoritku di dunia ini!$2",
        "Master, kamu tahu tidak? Senyummu itu bikin semua rasa capekku langsung hilang~$9",
        "Aku akan terus menjaga kebun ini dan menjagamu sebaik mungkin, Master!$2",
        "Kadang aku masih merasa seperti bermimpi bisa tinggal bersama orang sebaik dirimu~$1"
    };

    private static readonly string[] GeneralLines =
    {
        "Ada banyak hal kecil di kebun yang selalu bikin aku tersenyum setiap hari.$2",
        "Kalau tas Master penuh, jangan lupa kamu bisa simpan barang di Tas Lily pakai tombol B ya!$0",
        "Aku suka sekali melihat kebun kita berkembang sedikit demi sedikit setiap minggu.$2",
        "Master, kalau butuh bibit tapi malas jalan ke desa, suruh saja aku belanja ke toko Tuan Pierre~$1",
        "Kira-kira warga desa sedang sibuk apa ya hari ini? Mereka semua ramah sekali padaku!$2",
        "Jangan lupa cek kotak surat di depan rumah ya, siapa tahu ada resep atau hadiah baru!$0",
        "Melihat tanaman yang kita rawat akhirnya siap panen itu rasanya puas sekali~$2",
        "Master, kamu hebat sekali mengatur seluruh kebun ini! Aku banyak belajar darimu.$1",
        "Kalau ingin jalan-jalan ke desa atau ke Mines bareng, ajak saja aku ikut ya!$2",
        "Semoga hari ini kita menemukan sesuatu yang berharga atau kejutan menyenangkan~$0"
    };

    private static readonly string[] WorkOfferPrompts =
    {
        "{0}: \"Ngomong-ngomong, apakah ada pekerjaan kebun atau hal lain yang bisa kubantu sekarang, Master?\"",
        "{0}: \"Kalau Master sedang sibuk, mau aku bantu mengurus kebun, ternak, atau belanja ke desa?\"",
        "{0}: \"Ada tugas khusus yang ingin kukerjakan untukmu hari ini, Master?\"",
        "{0}: \"Aku siap membantu kapan saja! Mau buka menu bantuan kerjaku sekarang, Master?\"",
        "{0}: \"Biar beban Master lebih ringan, apakah ada pekerjaan yang bisa kuserahkan padaku?\""
    };

    private static readonly string[] ClosingLines =
    {
        "Baik, Master~ Kalau nanti butuh bantuan apa pun, panggil aku lagi kapan saja ya!$2",
        "Oke, Master! Aku akan santai sebentar di sekitar sini. Semangat ya~$1",
        "Siap, Master! Jangan lupa istirahat kalau sudah lelah~ Aku selalu siap kalau dipanggil.$2",
        "Mengerti, Master~ Nikmati waktumu hari ini ya!$0",
        "Baiklah~ Aku akan berkeliling pelan-pelan dulu. Hati-hati di jalan, Master!$1",
        "Oke deh, Master! Kalau tiba-tiba butuh tenaga tambahan, aku cuma sejengkal darimu~$2",
        "Siap, Master~ Semoga sisa harimu menyenangkan dan penuh keberuntungan!$2",
        "Baik, Master! Aku senang bisa mengobrol sebentar denganmu tadi~$1"
    };

    public static string BuildContextualGreeting(RomanceSaveData saveData)
    {
        if (Game1.player?.currentLocation is StardewValley.Locations.MineShaft or StardewValley.Locations.VolcanoDungeon)
            return BuildDungeonGreeting(saveData);

        if (!ModText.IsIndonesian)
            return BuildEnglishContextualGreeting(saveData);

        var candidates = new List<string>();

        // 1. Time of day
        int time = Game1.timeOfDay;
        if (time < 1100) candidates.AddRange(MorningLines);
        else if (time < 1500) candidates.AddRange(NoonLines);
        else if (time < 1800) candidates.AddRange(AfternoonLines);
        else if (time < 2300) candidates.AddRange(EveningLines);
        else candidates.AddRange(LateNightLines);

        // 2. Season
        AddFriendStoryCandidates(candidates, saveData, isIndonesian: true);

        switch (Game1.season)
        {
            case Season.Spring: candidates.AddRange(SpringLines); break;
            case Season.Summer: candidates.AddRange(SummerLines); break;
            case Season.Fall: candidates.AddRange(FallLines); break;
            case Season.Winter: candidates.AddRange(WinterLines); break;
        }

        // 3. Weather
        if (Game1.isRaining || Game1.isLightning)
            candidates.AddRange(RainLines);

        // 4. Date / Day of week
        if (Game1.dayOfMonth <= 3) candidates.Add(DateAndDayLines[0]);
        else if (Game1.dayOfMonth >= 25) candidates.Add(DateAndDayLines[1]);
        else if (Game1.dayOfMonth is >= 13 and <= 16) candidates.Add(DateAndDayLines[4]);

        if (Game1.dayOfMonth % 7 is 6 or 0) candidates.Add(DateAndDayLines[2]);
        if (Game1.dayOfMonth % 7 == 3 && !Game1.MasterPlayer.mailReceived.Contains("ccIsComplete"))
            candidates.Add(DateAndDayLines[3]);

        // 5. NPC Birthday today (Vanilla & SVE compatible!) — always shown FIRST at the top!
        NPC? birthdayNpc = Utility.getTodaysBirthdayNPC();
        string? birthdayPrefix = null;
        if (birthdayNpc != null)
        {
            string bName = birthdayNpc.displayName;
            string[] bdayLines =
            {
                $"Master, hari ini ulang tahun {bName} lho! Jangan lupa kasih hadiah kesukaannya ya~$2",
                $"Katanya hari ini {bName} berulang tahun! Pasti dia senang sekali kalau Master mampir mengucapkan selamat!$2",
                $"HBD untuk {bName} hari ini~ Master sudah menyiapkan kado untuknya belum?$1"
            };
            birthdayPrefix = bdayLines[Rng.Next(bdayLines.Length)];
        }

        // 6. Active Journal Quests
        Quest? activeQuest = Game1.player?.questLog?.FirstOrDefault(q => q != null && !q.completed.Value);
        if (activeQuest != null && !string.IsNullOrWhiteSpace(activeQuest.questTitle))
        {
            string qTitle = activeQuest.questTitle;
            candidates.Add($"Master, di jurnalmu masih ada misi \"{qTitle}\" yang aktif. Kalau butuh bantuanku, bilang saja ya!$1");
            candidates.Add($"Jangan lupa dengan misi \"{qTitle}\" di jurnalmu ya, Master~ Kita selesaikan pelan-pelan!$2");
        }

        // 7. Story / Relationship bond
        if (saveData.IsDating || saveData.StoryStage >= 7)
            candidates.AddRange(RomanceAndBondLines);

        // 8. General pool
        candidates.AddRange(GeneralLines);

        // Avoid repeating the exact same line twice in a row
        if (candidates.Count > 1 && !string.IsNullOrEmpty(_lastLine))
            candidates.RemoveAll(c => c == _lastLine);

        string picked = candidates[Rng.Next(candidates.Count)];
        _lastLine = picked;

        if (!string.IsNullOrEmpty(birthdayPrefix))
            return $"{birthdayPrefix}#$b#{picked}";

        return picked;
    }

    private static string BuildDungeonGreeting(RomanceSaveData saveData)
    {
        bool isSkull = Game1.player?.currentLocation is StardewValley.Locations.MineShaft ms && ms.mineLevel > 120;
        bool isVolcano = Game1.player?.currentLocation is StardewValley.Locations.VolcanoDungeon;
        bool lowHp = CompanionVitalsService.CurrentHealth <= CompanionVitalsService.MaxHealth * 0.45f;

        if (lowHp)
        {
            return ModText.Pick(
                "Huff... I took a few hits, Master, but I won't back down! Let's watch each other's backs!$1",
                "Huff... aku kena beberapa serangan, Master, tapi aku nggak akan mundur! Ayo saling jaga ya!$1"
            );
        }

        string[] lines = ModText.IsIndonesian
            ? (isSkull
                ? new[]
                {
                    "Aura di Skull Cavern ini terasa jauh lebih berat... tetap di dekatku ya, Master!$1",
                    "Monster di sini cepat sekali! Staff sihirku sudah siap melindungi Master~$2",
                    "Jangan lupa makan kalau HP mulai turun, Master! Aku akan terus mengawasi sekeliling.$0"
                }
                : isVolcano
                    ? new[]
                    {
                        "Hawa di Volcano Dungeon panas sekali... tapi aku siap menembusnya bersama Master!$2",
                        "Hati-hati dengan lahar dan monster api di sini, Master! Aku di belakangmu~$1",
                        "Ayo kita cari jalan menuju puncak kaldera bersama, Master!$2"
                    }
                    : new[]
                    {
                        "Gelap dan dingin di dalam tambang ini... untung ada Master di sampingku~$2",
                        "Biar aku yang hancurkan batu dan hadapi monster di dekat kita, Master!$2",
                        "Kalau ada bijih langka di sekitar sini, akan langsung kupungutkan untuk Master~$0"
                    })
            : (isSkull
                ? new[]
                {
                    "The aura in Skull Cavern feels so much heavier... stay close to me, Master!$1",
                    "The monsters here are fast! My magic staff is ready to protect you, Master~$2",
                    "Remember to eat if your HP drops, Master! I'll keep watching our flanks.$0"
                }
                : isVolcano
                    ? new[]
                    {
                        "It's scorching hot in the Volcano Dungeon... but I'm ready to push through with you, Master!$2",
                        "Watch out for magma and fiery monsters here, Master! I've got your back~$1",
                        "Let's fight our way to the caldera together, Master!$2"
                    }
                    : new[]
                    {
                        "It's dark and chilly down in the mines... I'm glad you're right here with me, Master~$2",
                        "Leave the rocks and nearby monsters to me, Master!$2",
                        "If any rare ores drop nearby, I'll scoop them right up for you, Master~$0"
                    });

        return lines[Rng.Next(lines.Length)];
    }

    public static string BuildWorkOfferPrompt(string companionName, bool isFollowing)
    {
        if (!ModText.IsIndonesian)
        {
            if (isFollowing)
                return $"{companionName}: \"I'm right here with you, Master~ Is there a specific task you'd like me to do now?\"";

            string[] enPrompts =
            {
                "{0}: \"By the way, is there any farm work or anything else I can help you with right now, Master?\"",
                "{0}: \"If you're busy, Master, would you like me to help with crops, animals, or shopping in town?\"",
                "{0}: \"Is there any special task you'd like me to handle today, Master?\"",
                "{0}: \"I'm ready to help anytime! Would you like to open my helper menu now, Master?\""
            };
            return string.Format(enPrompts[Rng.Next(enPrompts.Length)], companionName);
        }

        if (isFollowing)
            return $"{companionName}: \"Aku sedang menemanimu berkeliling, Master~ Apakah ada tugas khusus yang ingin kukerjakan sekarang?\"";

        string template = WorkOfferPrompts[Rng.Next(WorkOfferPrompts.Length)];
        return string.Format(template, companionName);
    }

    public static string BuildClosingDialogue(string companionName)
    {
        if (!ModText.IsIndonesian)
        {
            string[] enClosing =
            {
                "Alright, Master~ Just call me anytime if you need help!$2",
                "Okay, Master! I'll relax around here for a bit. Good luck~$1",
                "Got it, Master! Don't forget to rest if you get tired~$2",
                "Understood, Master~ Enjoy the rest of your day!$0",
                "Okay~ I'll take a quiet stroll around. Be safe out there, Master!$1",
                "Glad we got to chat for a bit, Master~ Call me whenever you need me!$2"
            };
            return enClosing[Rng.Next(enClosing.Length)];
        }

        return ClosingLines[Rng.Next(ClosingLines.Length)];
    }

    private static void AddFriendStoryCandidates(List<string> candidates, RomanceSaveData saveData, bool isIndonesian)
    {
        if (saveData.NpcFriendships == null || saveData.NpcFriendships.Count == 0)
            return;

        if (saveData.NpcFriendships.TryGetValue("Abigail", out int abiPts) && abiPts >= 10)
        {
            candidates.Add(isIndonesian
                ? (abiPts >= 50
                    ? "Master, aku sama Abigail makin akrab banget! Tadi dia cerita soal petualangannya di tambang sambil ketawa-ketawa~$2"
                    : "Aku sempat ngobrol bareng Abigail di kota tadi! Dia keren banget dan ramah, Master~$2")
                : (abiPts >= 50
                    ? "Master, Abigail and I have become such close friends! She was telling me all about her mine adventures today~$2"
                    : "I chatted with Abigail in town earlier! She's so cool and friendly, Master~$2"));
        }

        if (saveData.NpcFriendships.TryGetValue("Leah", out int leahPts) && leahPts >= 10)
        {
            candidates.Add(isIndonesian
                ? (leahPts >= 50
                    ? "Leah tadi menunjukkan ukiran kayu barunya di hutan! Rasanya tenang banget setiap ngobrol bareng dia, Master~$2"
                    : "Aku bertemu Leah di hutan tadi, Master~ Dia mengajariku mengenali tanaman liar di sekitar sini!$1")
                : (leahPts >= 50
                    ? "Leah showed me her newest wood sculpture in the forest today! It always feels so peaceful talking with her, Master~$2"
                    : "I ran into Leah in the forest earlier, Master~ She taught me about local wild plants!$1"));
        }

        if (saveData.NpcFriendships.TryGetValue("Gunther", out int guntherPts) && guntherPts >= 10)
        {
            candidates.Add(isIndonesian
                ? (guntherPts >= 50
                    ? "Gunther di Museum baik sekali, Master! Tadi dia meminjamiku buku sejarah kuno tentang lembah dan bangsa Elf~$2"
                    : "Aku mampir ke Museum dan mengobrol dengan Gunther! Koleksi artefak di sana menarik sekali, Master~$0")
                : (guntherPts >= 50
                    ? "Gunther at the Museum is so kind, Master! He let me read an ancient tome about the valley and the Forest Elves~$2"
                    : "I stopped by the Museum and chatted with Gunther! His artifact collection is fascinating, Master~$0"));
        }
    }

    private static string BuildEnglishContextualGreeting(RomanceSaveData saveData)
    {
        var candidates = new List<string>();

        int time = Game1.timeOfDay;
        if (time < 1100)
            candidates.AddRange(new[]
            {
                "Good morning, Master! The morning air feels so fresh today~$2",
                "Morning, Master~ I woke up early so I'm ready to help you!$2",
                "The morning sun is up... don't forget to eat breakfast, Master!$1",
                "A brand new day! Let me know if there's anything you need help with~$2",
                "Good morning! The birds are singing cheerfully around the farm today.$0"
            });
        else if (time < 1500)
            candidates.AddRange(new[]
            {
                "Good afternoon, Master~ The sun is bright, remember to stay hydrated!$0",
                "If you're tired from hoeing or watering, just leave it to me, Master!$2",
                "Pelican Town always feels so peaceful around midday.$0",
                "Don't push yourself too hard under the sun, Master~ Take a short break if needed!$1"
            });
        else if (time < 1800)
            candidates.AddRange(new[]
            {
                "Good afternoon, Master~ The sky is starting to turn warm orange.$0",
                "The evening breeze on the farm feels so refreshing!$1",
                "We've gotten so much done today, Master~ Remember to check the animals too.$2",
                "I still have plenty of energy if you need help with late chores~$2"
            });
        else if (time < 2300)
            candidates.AddRange(new[]
            {
                "Night is falling, Master... You worked really hard all day.$1",
                "Good evening, Master~ The starry sky over the farm looks so calm.$0",
                "Don't stay up too late, Master~ You'll need your rest for tomorrow!$1",
                "It's getting chilly outside, let's head indoors soon, Master.$1"
            });
        else
            candidates.AddRange(new[]
            {
                "Master! It's getting really late... please get some sleep before 2:00 AM!$1",
                "Yaaawn... I'm getting sleepy, Master. Don't pass out outside!$1"
            });

        AddFriendStoryCandidates(candidates, saveData, isIndonesian: false);

        switch (Game1.season)
        {
            case Season.Spring:
                candidates.Add("Spring is my favorite! Flower petals drifting everywhere look so pretty~$2");
                candidates.Add("Parsnips, Cauliflowers, and Strawberries thrive in spring, Master!$0");
                break;
            case Season.Summer:
                candidates.Add("Summer is hot, but Blueberries and Melons are super profitable!$2");
                candidates.Add("Don't forget to cool off if the summer sun gets too intense, Master~$1");
                break;
            case Season.Fall:
                candidates.Add("Autumn is here! The orange and red leaves falling look gorgeous~$2");
                candidates.Add("Cranberries and Pumpkins in Fall can really boost our savings!$0");
                break;
            case Season.Winter:
                candidates.Add("Brrr... Winter is chilly, but the snow across the farm looks magical!$1");
                candidates.Add("Winter is a great time to visit the Mines or upgrade tools at Clint's!$0");
                break;
        }

        if (Game1.isRaining || Game1.isLightning)
        {
            candidates.Add("The sound of rain outside is so soothing, Master... stay warm today.$1");
            candidates.Add("Yay, rain! The crops are watered automatically, so we have more free time~$2");
        }

        if (Game1.dayOfMonth <= 3)
            candidates.Add("Start of a new season! Let's plan which seeds to plant this month~$2");
        else if (Game1.dayOfMonth >= 25)
            candidates.Add("It's almost the end of the month, Master! Make sure crops have time to finish growing.$1");

        if (Game1.dayOfMonth % 7 == 3 && !Game1.MasterPlayer.mailReceived.Contains("ccIsComplete"))
            candidates.Add("It's Wednesday today—Pierre's shop is usually closed unless the Community Center is finished.$0");

        NPC? birthdayNpc = Utility.getTodaysBirthdayNPC();
        string? birthdayPrefix = null;
        if (birthdayNpc != null)
        {
            string bName = birthdayNpc.displayName;
            birthdayPrefix = $"Master, today is {bName}'s birthday! Don't forget to bring them a nice gift~$2";
        }

        Quest? activeQuest = Game1.player?.questLog?.FirstOrDefault(q => q != null && !q.completed.Value);
        if (activeQuest != null && !string.IsNullOrWhiteSpace(activeQuest.questTitle))
            candidates.Add($"Master, you still have \"{activeQuest.questTitle}\" active in your Journal. Let me know if I can help!$1");

        if (saveData.IsDating || saveData.StoryStage >= 7)
        {
            candidates.Add("Thank you for always being so kind and patient with me, Master... I'm truly happy here~$9");
            candidates.Add("Working side by side with you every day is my favorite thing in the world!$2");
        }

        candidates.Add("Remember you can store extra items in Lily's Bag anytime by pressing B, Master!$0");
        candidates.Add("If you need seeds without walking to town, just send me to Pierre's shop~$1");

        if (candidates.Count > 1 && !string.IsNullOrEmpty(_lastLine))
            candidates.RemoveAll(c => c == _lastLine);

        string picked = candidates[Rng.Next(candidates.Count)];
        _lastLine = picked;

        if (!string.IsNullOrEmpty(birthdayPrefix))
            return $"{birthdayPrefix}#$b#{picked}";

        return picked;
    }
}
