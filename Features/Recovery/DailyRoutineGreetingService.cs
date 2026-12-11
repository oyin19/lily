using System;
using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;

namespace LilyYourFarmmatePlus.Features.Recovery;

/// <summary>
/// Handles daily morning greetings directly from the bed upon waking up (06:00 AM)
/// and the 10:00 PM (2200) bedtime prompt inside FarmHouse:
/// - Accepting triggers native fade-to-black + overnight save (Game1.NewDay(0f)).
/// - Declining tucks Lily straight into bed in her Resting outfit with eyes closed & zZz emotes;
///   poking her shows sleepy "Hmm..." bubbles and after a few clicks she asks Master to sleep.
/// </summary>
public sealed class DailyRoutineGreetingService
{
    private readonly Random _random = new();
    private bool _morningGreetingDoneToday;
    private bool _bedtimePromptShownTonight;
    private bool _isWakingUpInBed;
    private bool _isSleepingInBed;
    private int _morningDelayTicks;
    private int _sleepPokeCount;
    private DateTime _nextSleepEmoteUtc = DateTime.MinValue;

    public bool IsSleepingInBed => _isSleepingInBed;

    /// <summary>
    /// Bernilai true hanya saat Lily berada di dalam FarmHouse pada momen bangun pagi
    /// atau waktu tidur malam (>= 22:00 / sudah tidur di kasur).
    /// </summary>
    public bool ShouldWearRestingOutfit(NPC? lily)
    {
        if (lily?.currentLocation is not FarmHouse)
            return false;

        return _isWakingUpInBed || _isSleepingInBed || Game1.timeOfDay >= 2200;
    }

    public void ResetForNewDay(int storyStage)
    {
        _morningGreetingDoneToday = false;
        _bedtimePromptShownTonight = false;
        _isWakingUpInBed = storyStage >= 4;
        _isSleepingInBed = false;
        _morningDelayTicks = storyStage >= 4 ? 45 : 0;
        _sleepPokeCount = 0;
        _nextSleepEmoteUtc = DateTime.MinValue;

        if (storyStage >= 4 && Game1.getLocationFromName("FarmHouse") is FarmHouse farmHouse)
        {
            NPC? lily = LilyFinder.FindLily();
            if (lily != null)
            {
                Point bedSpot = farmHouse.GetPlayerBedSpot();
                if (lily.currentLocation != farmHouse)
                    Game1.warpCharacter(lily, farmHouse, new Vector2(bedSpot.X, bedSpot.Y));

                lily.Position = new Vector2(bedSpot.X * Game1.tileSize, (bedSpot.Y - 0.35f) * Game1.tileSize);
                lily.farmerPassesThrough = true;
                lily.forceOneTileWide.Value = true;
                lily.controller = null;
                lily.Halt();
                lily.FacingDirection = 2;
            }
        }
    }

    public void UpdateTicked(RomanceSaveData saveData, bool isBusyWorkingOrFollowing, bool isCutsceneLocked)
    {
        if (!Context.IsWorldReady || saveData.StoryStage < 4 || isCutsceneLocked)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily == null)
            return;

        // Jika sudah lewat jam 07:30 atau Lily sudah keluar rumah, akhiri fase bangun tidur agar ganti ke baju Maid
        if (_isWakingUpInBed && (lily.currentLocation is not FarmHouse || Game1.timeOfDay >= 730))
        {
            _isWakingUpInBed = false;
        }

        // 1. Morning Greeting from bed (waits until mail-reading dialogue & menus are closed)
        if (!_morningGreetingDoneToday && Game1.timeOfDay <= 700)
        {
            if (Game1.dialogueUp || Game1.activeClickableMenu != null || !Context.IsPlayerFree)
            {
                _morningDelayTicks = Math.Max(_morningDelayTicks, 20);
                return;
            }

            if (_morningDelayTicks > 0)
            {
                _morningDelayTicks--;
                return;
            }

            if (Game1.currentLocation is FarmHouse fh)
            {
                _morningGreetingDoneToday = true;
                TriggerMorningGreetingFromBed(lily, fh);
            }
            return;
        }

        // 2. Keep Lily tucked in bed sleeping with zZz emote once she goes to bed
        if (_isSleepingInBed)
        {
            if (Game1.getLocationFromName("FarmHouse") is FarmHouse sleepHouse)
                TuckLilyIntoBed(lily, sleepHouse);

            if (Game1.currentLocation is FarmHouse && DateTime.UtcNow >= _nextSleepEmoteUtc)
            {
                _nextSleepEmoteUtc = DateTime.UtcNow.AddSeconds(4);
                lily.doEmote(Character.sleepEmote);
            }
            return;
        }

        // 3. Bedtime Invitation at 10:00 PM (2200+) when player is inside FarmHouse
        if (Game1.timeOfDay >= 2200 && !isBusyWorkingOrFollowing && Context.IsPlayerFree)
        {
            HandleBedtimeRoutine(lily);
        }
    }

    /// <summary>
    /// Menangani klik kanan saat Lily sudah tidur di kasur:
    /// Klik 1..3 memunculkan bubble mengantuk ("Hmm..."), klik ke-4 dst meminta Master ikut tidur.
    /// </summary>
    public bool TryHandleSleepingInteraction(NPC lily)
    {
        if (!_isSleepingInBed || lily.currentLocation is not FarmHouse)
            return false;

        _sleepPokeCount++;
        lily.doEmote(Character.sleepEmote);
        _nextSleepEmoteUtc = DateTime.UtcNow.AddSeconds(4);

        if (_sleepPokeCount <= 3)
        {
            string bubble = _sleepPokeCount switch
            {
                1 => ModText.Pick("Hmm... zZz...", "Hmm... zZz..."),
                2 => ModText.Pick("Hmm... hmm...~", "Hmm... hmm...~"),
                _ => ModText.Pick("Hmm... nyam... zZz...", "Hmm... nyam... zZz...")
            };
            LilyFinder.ShowBubble(lily, bubble);
            return true;
        }

        _sleepPokeCount = 1;
        LilyFinder.Say(lily, ModText.Pick(
            "Master, let's go to sleep, I'm already exhausted.$3",
            "Master ayo tidur, aku sudah capek.$3"
        ));
        return true;
    }

    private void TriggerMorningGreetingFromBed(NPC lily, FarmHouse farmHouse)
    {
        _isWakingUpInBed = true;
        Point bedSpot = farmHouse.GetPlayerBedSpot();
        if (lily.currentLocation != farmHouse)
            Game1.warpCharacter(lily, farmHouse, new Vector2(bedSpot.X, bedSpot.Y));

        lily.Position = new Vector2(bedSpot.X * Game1.tileSize, (bedSpot.Y - 0.35f) * Game1.tileSize);
        lily.farmerPassesThrough = true;
        lily.forceOneTileWide.Value = true;
        lily.controller = null;
        lily.Halt();
        lily.faceGeneralDirection(Game1.player.Position);
        lily.doEmote(Character.heartEmote);

        string weatherLineEn = Game1.isRaining || Game1.isLightning
            ? "It's raining outside—let's stay cozy and warm if we head out!"
            : Game1.isSnowing
                ? "Look at the snow outside! Bundle up warm today, Master~"
                : "The morning sunlight through the window feels so warm today!";

        string weatherLineId = Game1.isRaining || Game1.isLightning
            ? "Di luar sedang hujan—jangan lupa pakai baju hangat kalau kita keluar nanti ya!"
            : Game1.isSnowing
                ? "Lihat salju di luar! Pakai baju yang tebal dan hangat hari ini ya, Master~"
                : "Sinar matahari pagi dari jendela terasa hangat sekali hari ini!";

        int pick = _random.Next(3);
        string greeting = pick switch
        {
            0 => ModText.Pick(
                $"*Stretch*... Good morning, Master! Did you sleep well? {weatherLineEn} Give me a second to hop out of bed and I'll be ready to help you~$6",
                $"*Hoaaam*... Selamat pagi, Master! Tidurnya nyenyak? {weatherLineId} Tunggu sebentar ya, aku turun dari kasur dulu biar siap bantuin Master~$6"
            ),
            1 => ModText.Pick(
                "Morning, Master~ You're already awake? It felt so peaceful sleeping here. What's our plan for the farm today?$7",
                "Pagi, Master~ Master sudah bangun duluan? Tidur di sini rasanya nyaman dan tenang sekali. Apa rencana kita di kebun hari ini?$7"
            ),
            _ => ModText.Pick(
                $"Good morning, Master! {weatherLineEn} Let's get up and do our best together today~$1",
                $"Selamat pagi, Master! {weatherLineId} Ayo kita bangun dan semangat beraktivitas bareng hari ini~$1"
            )
        };

        LilyFinder.Say(lily, greeting);

        Game1.afterDialogues = () =>
        {
            _isWakingUpInBed = false;
            if (lily.currentLocation == farmHouse)
            {
                Point besideBed = GetBesideBedTile(farmHouse);
                lily.controller = null;
                lily.Halt();
                lily.farmerPassesThrough = true;
                lily.Position = new Vector2(besideBed.X * Game1.tileSize, besideBed.Y * Game1.tileSize);
                lily.FacingDirection = 2;
            }
        };
    }

    private void HandleBedtimeRoutine(NPC lily)
    {
        if (Game1.getLocationFromName("FarmHouse") is not FarmHouse farmHouse)
            return;

        Point bedSide = GetBesideBedTile(farmHouse);

        if (lily.currentLocation != farmHouse)
        {
            lily.controller = null;
            lily.Halt();
            Game1.warpCharacter(lily, farmHouse, new Vector2(bedSide.X, bedSide.Y));
            lily.Position = new Vector2(bedSide.X * Game1.tileSize, bedSide.Y * Game1.tileSize);
        }

        // Hanya munculkan tawaran tidur ketika Master berada di dalam FarmHouse
        if (!_bedtimePromptShownTonight && Game1.currentLocation == farmHouse)
        {
            _bedtimePromptShownTonight = true;
            lily.controller = null;
            lily.Halt();
            lily.faceGeneralDirection(Game1.player.Position);
            lily.doEmote(Character.sleepEmote);

            string prompt = ModText.Pick(
                "It's 10:00 PM already, Master~ You've worked hard today. Shall we go to sleep together now?",
                "Sudah jam 10 malam nih, Master~ Master sudah bekerja keras seharian. Kita tidur bareng sekarang yuk?"
            );

            Response[] choices =
            {
                new("sleep_now", ModText.Pick("Yes, let's go to sleep together~", "Iya, ayo tidur bareng~")),
                new("stay_up", ModText.Pick("Not yet, I still have things to do", "Tidak dulu, aku masih ada urusan"))
            };

            Game1.currentLocation.createQuestionDialogue(prompt, choices, (_, answer) =>
            {
                if (answer == "sleep_now")
                {
                    _isSleepingInBed = true;
                    _sleepPokeCount = 0;
                    TuckLilyIntoBed(lily, farmHouse);
                    lily.doEmote(Character.heartEmote);

                    if (Game1.player != null)
                    {
                        Point bedSpot = farmHouse.GetPlayerBedSpot();
                        Game1.player.Halt();
                        Game1.player.Position = new Vector2(bedSpot.X * Game1.tileSize, bedSpot.Y * Game1.tileSize);
                        Game1.player.FacingDirection = 2;
                        Game1.player.doEmote(Character.sleepEmote);
                    }

                    LilyFinder.Say(lily, ModText.Pick(
                        "Good night, Master~ Sweet dreams...$3",
                        "Selamat malam, Master~ Semoga mimpi indah...$3"
                    ));

                    Game1.afterDialogues = () =>
                    {
                        DelayedAction.functionAfterDelay(() =>
                        {
                            Game1.changeMusicTrack("none");
                            Game1.playSound("yoba");
                            Game1.globalFadeToBlack(() => Game1.NewDay(0f));
                        }, 10);
                    };
                }
                else
                {
                    _isSleepingInBed = true;
                    _sleepPokeCount = 0;
                    _nextSleepEmoteUtc = DateTime.UtcNow.AddSeconds(3);
                    TuckLilyIntoBed(lily, farmHouse);
                    lily.doEmote(Character.sleepEmote);
                    LilyFinder.ShowBubble(lily, ModText.Pick(
                        "Okay Master, I'll go to sleep first... zZz~",
                        "Baik Master, aku tidur duluan ya... zZz~"
                    ));
                }
            });
        }
    }

    private static void TuckLilyIntoBed(NPC lily, FarmHouse farmHouse)
    {
        Point bedSpot = farmHouse.GetPlayerBedSpot();
        if (bedSpot == Point.Zero)
            bedSpot = LocationAnchorResolver.GetFarmHouseInsideEntry();

        if (lily.currentLocation != farmHouse)
        {
            lily.currentLocation?.characters.Remove(lily);
            lily.currentLocation = farmHouse;
            if (!farmHouse.characters.Contains(lily))
                farmHouse.addCharacter(lily);
        }

        lily.controller = null;
        lily.Halt();
        lily.farmerPassesThrough = true;
        lily.forceOneTileWide.Value = true;
        lily.Position = new Vector2(bedSpot.X * Game1.tileSize, (bedSpot.Y - 0.35f) * Game1.tileSize);
        lily.FacingDirection = 2;
        if (lily.Sprite != null)
        {
            lily.Sprite.currentFrame = 16;
            lily.Sprite.UpdateSourceRect();
        }
    }

    private static Point GetBesideBedTile(FarmHouse farmHouse)
    {
        Point bedSpot = farmHouse.GetPlayerBedSpot();
        Point candidate = new(Math.Max(1, bedSpot.X - 2), bedSpot.Y);
        return MapTileHelper.FindSafeTileNear(farmHouse, candidate, 3);
    }
}