using System;
using System.Collections.Generic;
using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using StardewValley;

namespace LilyYourFarmmatePlus.Features.CasualChat;

/// <summary>
/// Makes nearby villagers (both Vanilla and SVE) recognize, greet, and befriend Lily
/// with 2-way overhead text bubbles, emotes, and persistent friendship progression
/// (with special best-friend arcs for Abigail, Leah, and Gunther).
/// </summary>
public sealed class VillagerGreetingService
{
    private readonly HashSet<string> _greetedToday = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _masterCommentedToday = new(StringComparer.OrdinalIgnoreCase);
    private readonly Random _rng = new();
    private int _globalCooldownSeconds;
    private int _masterCommentCooldownSeconds;

    public void Reset()
    {
        _greetedToday.Clear();
        _masterCommentedToday.Clear();
        _globalCooldownSeconds = 0;
        _masterCommentCooldownSeconds = 0;
    }

    public void TryVillagerCommentToMaster(GameLocation? loc, RomanceSaveData saveData)
    {
        if (loc == null || Game1.player == null || saveData.StoryStage < 4)
            return;

        if (_masterCommentCooldownSeconds > 0)
        {
            _masterCommentCooldownSeconds--;
            return;
        }

        string lilyName = string.IsNullOrWhiteSpace(saveData.CustomName) ? "Lily" : saveData.CustomName;
        foreach (NPC other in loc.characters)
        {
            if (other == null || string.Equals(other.Name, LilyFinder.CompanionNpcId, StringComparison.OrdinalIgnoreCase))
                continue;

            bool isGunther = string.Equals(other.Name, "Gunther", StringComparison.OrdinalIgnoreCase);
            if (!other.IsVillager && !isGunther)
                continue;

            if (_masterCommentedToday.Contains(other.Name))
                continue;

            float maxDist = isGunther ? 4.5f : 3.2f;
            if (Vector2.Distance(Game1.player.Position, other.Position) / Game1.tileSize > maxDist)
                continue;

            _masterCommentedToday.Add(other.Name);
            _masterCommentCooldownSeconds = 20;

            int friendPts = saveData.NpcFriendships != null && saveData.NpcFriendships.TryGetValue(other.Name, out int pts) ? pts : 0;
            string line = BuildMasterComment(other.Name, lilyName, friendPts);
            if (!string.IsNullOrWhiteSpace(line))
            {
                if (!isGunther)
                    other.faceGeneralDirection(Game1.player.Position);
                other.showTextAboveHead(Game1.parseText(line, Game1.smallFont, 240));
            }
            break;
        }
    }

    private static string BuildMasterComment(string villagerName, string lilyName, int friendPts)
    {
        if (!ModText.IsIndonesian)
        {
            return villagerName switch
            {
                "Abigail" => friendPts >= 20
                    ? $"Hey {Game1.player.Name}! {lilyName} and I had such a fun chat earlier!"
                    : $"Your farmmate {lilyName} seems really cool, {Game1.player.Name}!",
                "Leah" => friendPts >= 20
                    ? $"{lilyName} has a wonderful eye for nature. Say hi to her for me!"
                    : $"I saw {lilyName} enjoying the woods earlier—she's so gentle.",
                "Gunther" => friendPts >= 20
                    ? $"{lilyName} is a brilliant reader! She's welcome at the Museum anytime."
                    : $"Your companion {lilyName} was asking about valley history earlier.",
                "Pierre" => $"Thanks for sending {lilyName} by! She picks great seeds for your farm.",
                "Robin" => $"Your farm looks livelier than ever with {lilyName} helping out!",
                "Lewis" => $"It's lovely seeing {lilyName} settling into Pelican Town so well.",
                "Gus" => $"Tell {lilyName} she's always welcome at the Saloon for a warm meal!",
                "Marnie" => $"Your animals seem extra happy whenever {lilyName} visits them!",
                "Marlon" => $"Keep {lilyName} safe in the mines—her magic is stronger than it looks.",
                _ => ""
            };
        }

        return villagerName switch
        {
            "Abigail" => friendPts >= 20
                ? $"Hei {Game1.player.Name}! Aku sama {lilyName} tadi ngobrol seru banget!"
                : $"Rekan kebunmu {lilyName} kelihatan keren banget, {Game1.player.Name}!",
            "Leah" => friendPts >= 20
                ? $"{lilyName} peka banget sama alam. Titip salam buat dia ya!"
                : $"Aku lihat {lilyName} jalan di hutan tadi—orangnya lembut sekali.",
            "Gunther" => friendPts >= 20
                ? $"{lilyName} pembaca yang cerdas! Dia boleh ke Museum kapan saja."
                : $"Rekanmu {lilyName} tadi sempat bertanya tentang sejarah lembah.",
            "Pierre" => $"Makasih sudah kirim {lilyName}! Dia jago memilih bibit untuk kebunmu.",
            "Robin" => $"Kebunmu kelihatan makin hidup sejak ada {lilyName} yang membantu!",
            "Lewis" => $"Senang sekali melihat {lilyName} cepat akrab dengan warga Pelican Town.",
            "Gus" => $"Bilang ke {lilyName}, dia selalu boleh mampir ke Saloon untuk makan hangat!",
            "Marnie" => $"Ternakmu kelihatan senang banget setiap {lilyName} datang mengurusnya!",
            "Marlon" => $"Jaga {lilyName} baik-baik di tambang—sihirnya lebih kuat dari kelihatannya.",
            _ => ""
        };
    }

    public void TryGreetNearbyVillagers(NPC lily, RomanceSaveData saveData)
    {
        if (lily?.currentLocation == null)
            return;

        if (_globalCooldownSeconds > 0)
        {
            _globalCooldownSeconds--;
            return;
        }

        string lilyName = string.IsNullOrWhiteSpace(saveData.CustomName) ? "Lily" : saveData.CustomName;
        GameLocation loc = lily.currentLocation;

        foreach (NPC other in loc.characters)
        {
            if (other == null || ReferenceEquals(other, lily))
                continue;

            bool isGunther = string.Equals(other.Name, "Gunther", StringComparison.OrdinalIgnoreCase);
            if (!other.IsVillager && !isGunther)
                continue;

            if (_greetedToday.Contains(other.Name))
                continue;

            float maxDist = isGunther ? 4.8f : 3.5f;
            float distTiles = Vector2.Distance(lily.Position, other.Position) / Game1.tileSize;
            if (distTiles > maxDist)
                continue;

            _greetedToday.Add(other.Name);
            _globalCooldownSeconds = 12;

            saveData.NpcFriendships ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int prevPts = saveData.NpcFriendships.TryGetValue(other.Name, out int pts) ? pts : 0;
            int newPts = prevPts + 10;
            saveData.NpcFriendships[other.Name] = newPts;

            int tier = newPts >= 50 ? 2 : newPts >= 20 ? 1 : 0;

            if (prevPts < 20 && newPts >= 20)
            {
                CompanionHudRenderer.Notify(ModText.Pick(
                    $"{lilyName} & {other.displayName} became Friends!",
                    $"{lilyName} & {other.displayName} kini berteman akrab!"
                ));
            }
            else if (prevPts < 50 && newPts >= 50)
            {
                CompanionHudRenderer.Notify(ModText.Pick(
                    $"{lilyName} & {other.displayName} became Best Friends!",
                    $"{lilyName} & {other.displayName} kini jadi Sahabat Dekat!"
                ));
            }

            if (!isGunther)
                other.faceGeneralDirection(lily.Position);
            lily.faceGeneralDirection(other.Position);
            other.doEmote(tier >= 2 ? Character.heartEmote : Character.happyEmote);

            string villagerLine = BuildVillagerGreeting(other.Name, lilyName, tier);
            string lilyReply = BuildLilyReply(other.Name, other.displayName, tier);

            other.showTextAboveHead(Game1.parseText(villagerLine, Game1.smallFont, 220));
            DelayedAction.functionAfterDelay(() =>
            {
                if (lily.currentLocation == loc)
                {
                    lily.doEmote(tier >= 2 ? Character.heartEmote : Character.happyEmote);
                    LilyFinder.ShowBubble(lily, lilyReply);
                }
            }, 950);

            break;
        }
    }

    private string BuildVillagerGreeting(string villagerName, string lilyName, int tier)
    {
        if (!ModText.IsIndonesian)
        {
            return villagerName switch
            {
                "Abigail" => tier switch
                {
                    >= 2 => $"Bestie {lilyName}! Ready for a mine adventure later?",
                    1 => $"Hey {lilyName}! Want to play Prairie King sometime?",
                    _ => $"Hey {lilyName}! Out exploring the valley too?"
                },
                "Leah" => tier switch
                {
                    >= 2 => $"Hey {lilyName}! I carved a little leaf charm for you~",
                    1 => $"Hi {lilyName}! The forest feels so peaceful when you visit.",
                    _ => $"Hello {lilyName}! Do you enjoy foraging in the woods too?"
                },
                "Gunther" => tier switch
                {
                    >= 2 => $"Ah, my favorite scholar {lilyName}! Ready for ancient lore?",
                    1 => $"Welcome back, {lilyName}! I set aside an old book for you.",
                    _ => $"Welcome to the Museum, {lilyName}! Fascinated by history?"
                },
                "Pierre" => $"Welcome, {lilyName}! Looking for seeds?",
                "Clint" => $"Oh, hey {lilyName}. Need anything forged?",
                "Gus" => $"Hello {lilyName}! Care for a warm drink?",
                "Wizard" => $"Hmm... your aura grows calmer, {lilyName}.",
                "Krobus" => $"Psst... glad to see you well, {lilyName}.",
                "Marlon" => $"Stay sharp out there, {lilyName}.",
                "Lewis" => $"Good day, {lilyName}! Nice seeing you in town.",
                "Robin" => $"Hi {lilyName}! Your farm is looking great!",
                "Marnie" => $"Hello {lilyName}, how are the animals doing?",
                "Emily" => $"Hi {lilyName}! That outfit looks lovely today!",
                _ => _rng.Next(4) switch
                {
                    0 => $"Hello {lilyName}! Nice running into you!",
                    1 => $"Hi {lilyName}, how's the farm today?",
                    2 => $"Oh, {lilyName}! Hope you have a great day!",
                    _ => $"Hey {lilyName}~ Take care out there!"
                }
            };
        }

        return villagerName switch
        {
            "Abigail" => tier switch
            {
                >= 2 => $"Bestie {lilyName}! Kapan-kapan kita berpetualang bareng yuk?",
                1 => $"Hei {lilyName}! Nanti main Prairie King bareng yuk!",
                _ => $"Hei {lilyName}! Lagi jalan-jalan keliling lembah juga?"
            },
            "Leah" => tier switch
            {
                >= 2 => $"Hai {lilyName}! Aku mengukir jimat daun kecil buatmu~",
                1 => $"Halo {lilyName}! Hutan terasa makin tenang kalau kamu mampir.",
                _ => $"Halo {lilyName}! Kamu suka jalan-jalan di hutan juga ya?"
            },
            "Gunther" => tier switch
            {
                >= 2 => $"Ah, peneliti favoritku {lilyName}! Siap baca kisah kuno lagi?",
                1 => $"Selamat datang lagi, {lilyName}! Ada buku tua menarik buatmu.",
                _ => $"Selamat datang di Museum, {lilyName}! Tertarik dengan sejarah?"
            },
            "Pierre" => $"Selamat datang, {lilyName}! Cari bibit lagi?",
            "Clint" => $"Oh, halo {lilyName}. Butuh tempaan baru?",
            "Gus" => $"Halo {lilyName}! Mau mampir minum hangat?",
            "Wizard" => $"Hmm... auramu makin tenang, {lilyName}.",
            "Krobus" => $"Psst... senang melihatmu sehat, {lilyName}.",
            "Marlon" => $"Tetap waspada di luar sana, {lilyName}.",
            "Lewis" => $"Selamat pagi, {lilyName}! Senang melihatmu di desa.",
            "Robin" => $"Hai {lilyName}! Kebun kalian makin rapi saja!",
            "Marnie" => $"Halo {lilyName}, ternak di kebun sehat semua?",
            "Emily" => $"Hai {lilyName}! Bajumu cocok sekali hari ini!",
            _ => _rng.Next(4) switch
            {
                0 => $"Halo {lilyName}! Senang bertemu di sini!",
                1 => $"Hai {lilyName}, bagaimana kabar kebun hari ini?",
                2 => $"Oh, {lilyName}! Semoga harimu menyenangkan!",
                _ => $"Halo {lilyName}~ Hati-hati di jalan ya!"
            }
        };
    }

    private string BuildLilyReply(string villagerName, string otherDisplayName, int tier)
    {
        if (!ModText.IsIndonesian)
        {
            return villagerName switch
            {
                "Abigail" => tier >= 1 ? "Haha, count me in Abigail~!" : "Hi Abigail! You're always so cool~",
                "Leah" => tier >= 1 ? "Aww thank you Leah! I love your art~" : "Hi Leah! The woods here feel like home~",
                "Gunther" => tier >= 1 ? "Thank you Gunther! I love these old stories~" : "Hello Gunther! This museum is amazing~",
                _ => _rng.Next(3) switch
                {
                    0 => $"Hi {otherDisplayName}! Nice seeing you~",
                    1 => $"Hello {otherDisplayName}! Hope you're well~",
                    _ => $"Hehe, thanks {otherDisplayName}!"
                }
            };
        }

        return villagerName switch
        {
            "Abigail" => tier >= 1 ? "Haha, ayo banget Abigail~!" : "Hai Abigail! Kamu selalu kelihatan keren~",
            "Leah" => tier >= 1 ? "Makasih banyak Leah! Karyamu indah banget~" : "Hai Leah! Hutan di sini rasanya hangat banget~",
            "Gunther" => tier >= 1 ? "Terima kasih Gunther! Aku suka buku-buku kuno ini~" : "Halo Gunther! Museum ini keren sekali~",
            _ => _rng.Next(3) switch
            {
                0 => $"Hai {otherDisplayName}! Senang bertemu~",
                1 => $"Halo {otherDisplayName}! Sehat selalu ya~",
                _ => $"Hehe, terima kasih {otherDisplayName}!"
            }
        };
    }
}
