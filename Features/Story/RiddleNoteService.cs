using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.GameData.Objects;
using StardewValley.Menus;

namespace LilyYourFarmmatePlus.Features.Story;

public sealed class RiddleNoteService
{
    public const string CrimsonScrollId = "AsrorEllen.CrimsonScroll";
    private const int MinTriggerTotalDays = 5; // Spring 6 (avoids Spring 5 Marnie pet cutscene)
    private readonly IModHelper _helper;
    private readonly ITranslationHelper _i18n;
    private Vector2? _groundScrollTile;
    private int _deferredOnDay = -1;

    public RiddleNoteService(IModHelper helper)
    {
        _helper = helper;
        _i18n = helper.Translation;
    }

    public void OnPlayerWarped(GameLocation newLocation, RomanceSaveData saveData, Action saveCallback)
    {
        if (Game1.eventUp || Game1.CurrentEvent != null)
            return;

        if (newLocation is not Farm farm || saveData.ScrollDeliveredByBird || Game1.Date.TotalDays < MinTriggerTotalDays)
            return;

        if (_groundScrollTile.HasValue)
            return;

        // Drop the scroll ~4 tiles down the path outside the house with a perched Crow!
        Vector2 dropTile = Game1.player.Tile + new Vector2(0, 4);
        _groundScrollTile = dropTile;

        farm.addCritter(new Crow((int)dropTile.X, (int)dropTile.Y));
        Game1.playSound("crow");
    }

    public void OnUpdateTicked(RomanceSaveData saveData, Action saveCallback)
    {
        if (Game1.currentLocation is Farm && (Game1.eventUp || Game1.CurrentEvent != null) && !saveData.ScrollDeliveredByBird && Game1.Date.TotalDays >= MinTriggerTotalDays)
        {
            _deferredOnDay = Game1.Date.TotalDays;
            return;
        }

        if (Game1.eventUp || Game1.CurrentEvent != null || Game1.activeClickableMenu != null)
            return;

        if (Game1.currentLocation is not Farm farm)
            return;

        // If a vanilla/SVE cutscene played on the Farm today, defer the crow until tomorrow!
        if (_deferredOnDay == Game1.Date.TotalDays)
            return;

        // Auto-spawn crow & scroll as soon as player is free on Farm (starting Day 6 / TotalDays >= 5)
        if (!_groundScrollTile.HasValue && !saveData.ScrollDeliveredByBird && Game1.Date.TotalDays >= MinTriggerTotalDays)
        {
            Vector2 dropTile = Game1.player.Tile + new Vector2(0, 4);
            _groundScrollTile = dropTile;
            farm.addCritter(new Crow((int)dropTile.X, (int)dropTile.Y));
            Game1.playSound("crow");
            return;
        }

        if (!_groundScrollTile.HasValue)
            return;

        float dist = Vector2.Distance(Game1.player.Tile, _groundScrollTile.Value);
        if (dist <= 1.35f)
        {
            _groundScrollTile = null;
            saveData.ScrollDeliveredByBird = true;
            StoryTimeline.EndCutscene(saveData, StoryStep.BusStopKrobus, saveCallback);
            GiveScrollToPlayer();
            MinesProgressionService.AddOrReplaceJournalQuest(
                MinesProgressionService.MainStoryQuestId,
                _i18n.Get("journal.scroll.title"),
                _i18n.Get("journal.scroll.desc")
            );
            OpenCrimsonNote();
        }
    }

    public void OnRenderedWorld(SpriteBatch b)
    {
        if (!_groundScrollTile.HasValue || Game1.currentLocation is not Farm)
            return;

        // Draw authentic Stardew Dwarf Scroll I (index 96) bobbing gently on the path!
        Rectangle srcRect = Game1.getSourceRectForStandardTileSheet(Game1.objectSpriteSheet, 96, 16, 16);
        float bob = (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalSeconds * 3.5) * 4f;
        Vector2 worldPos = _groundScrollTile.Value * Game1.tileSize + new Vector2(8, 8 + bob);
        Vector2 screenPos = Game1.GlobalToLocal(Game1.viewport, worldPos);
        float depth = (_groundScrollTile.Value.Y * Game1.tileSize) / 10000f;
        b.Draw(Game1.objectSpriteSheet, screenPos, srcRect, Color.White, 0f, Vector2.Zero, 3f, SpriteEffects.None, depth);
    }

    public bool TryOpenHeldScroll()
    {
        if (Game1.player?.ActiveObject?.QualifiedItemId == $"(O){CrimsonScrollId}")
        {
            OpenCrimsonNote();
            return true;
        }
        return false;
    }

    public void OnAssetRequested(AssetRequestedEventArgs e)
    {
        if (e.NameWithoutLocale.IsEquivalentTo("Data/Objects"))
        {
            e.Edit(asset =>
            {
                var data = asset.AsDictionary<string, ObjectData>().Data;
                data[CrimsonScrollId] = new ObjectData
                {
                    Name = CrimsonScrollId,
                    DisplayName = _i18n.Get("scroll.name"),
                    Description = _i18n.Get("scroll.desc"),
                    Type = "Quest",
                    Category = -999,
                    Price = 0,
                    Texture = "Maps\\springobjects",
                    SpriteIndex = 96
                };
            });
        }
    }

    public void GiveScrollToPlayer()
    {
        if (Game1.player == null)
            return;

        if (Game1.player.Items.CountId($"(O){CrimsonScrollId}") == 0)
        {
            Item scroll = ItemRegistry.Create($"(O){CrimsonScrollId}");
            Game1.player.addItemByMenuIfNecessary(scroll);
        }
    }

    public void OpenCrimsonNote()
    {
        Game1.playSound("shwip");
        string fullText = _i18n.Get("scroll.riddle.pages");
        LetterViewerMenu menu = new(fullText, _i18n.Get("scroll.name"), fromCollection: false)
        {
            whichBG = 1 // Classic Stardew lined notebook paper with next-page arrow!
        };
        Game1.activeClickableMenu = menu;
    }
}