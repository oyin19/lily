using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;

namespace LilyYourFarmmatePlus.Features.Diagnostics;

/// <summary>
/// Lightweight toggleable HUD (Press F9) that displays the current map name,
/// player tile coordinates, and facing direction to make cutscene/map positioning easy.
/// </summary>
public sealed class MapCoordinateHud
{
    public bool IsEnabled { get; private set; }

    public bool OnButtonPressed(SButton button)
    {
        if (button != SButton.F9 || !Context.IsWorldReady)
            return false;

        IsEnabled = !IsEnabled;
        Game1.playSound(IsEnabled ? "bigSelect" : "bigDeSelect");
        return true;
    }

    public void OnRenderedHud(SpriteBatch b)
    {
        if (!IsEnabled || !Context.IsWorldReady || Game1.currentLocation == null || Game1.player == null)
            return;

        string locName = Game1.currentLocation.NameOrUniqueName;
        if (Game1.currentLocation is MineShaft mine)
            locName = $"{locName} (Floor {mine.mineLevel})";

        Point tile = Game1.player.TilePoint;
        string facing = Game1.player.FacingDirection switch
        {
            0 => "Up (0)",
            1 => "Right (1)",
            2 => "Down (2)",
            3 => "Left (3)",
            _ => Game1.player.FacingDirection.ToString()
        };

        string text = $"Map: {locName} | Tile: ({tile.X}, {tile.Y}) | Facing: {facing}  [F9 Hide]";
        Vector2 size = Game1.smallFont.MeasureString(text);
        Rectangle box = new(16, 16, (int)size.X + 24, (int)size.Y + 16);

        b.Draw(Game1.staminaRect, box, Color.Black * 0.72f);
        Utility.drawTextWithShadow(b, text, Game1.smallFont, new Vector2(box.X + 12, box.Y + 8), Color.Gold);
    }
}
