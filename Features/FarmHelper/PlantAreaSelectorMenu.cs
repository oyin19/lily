using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Menus;
using StardewValley.TerrainFeatures;

namespace LilyYourFarmmatePlus.Features.FarmHelper;

/// <summary>
/// Carpenter-style overhead map selector so Master can pick the exact planting area on the Farm!
/// </summary>
public sealed class PlantAreaSelectorMenu : IClickableMenu
{
    private readonly int _radius;
    private readonly Action<Vector2> _onAreaSelected;
    private readonly Action _onCancelled;
    private readonly ClickableTextureComponent _cancelButton;

    public PlantAreaSelectorMenu(int radius, Action<Vector2> onAreaSelected, Action onCancelled)
    {
        _radius = Math.Clamp(radius, 1, 5);
        _onAreaSelected = onAreaSelected;
        _onCancelled = onCancelled;

        Game1.displayHUD = false;
        Game1.viewportFreeze = true;

        _cancelButton = new ClickableTextureComponent(
            new Rectangle(Game1.uiViewport.Width - 112, Game1.uiViewport.Height - 112, 64, 64),
            Game1.mouseCursors,
            new Rectangle(337, 494, 12, 12),
            4f
        );
    }

    public override void receiveKeyPress(Keys key)
    {
        if (key == Keys.Escape)
        {
            CloseAndCancel();
            return;
        }

        int panSpeed = 16;
        if (Game1.options.doesInputListContain(Game1.options.moveUpButton, key))
            Game1.panScreen(0, -panSpeed);
        else if (Game1.options.doesInputListContain(Game1.options.moveDownButton, key))
            Game1.panScreen(0, panSpeed);
        else if (Game1.options.doesInputListContain(Game1.options.moveLeftButton, key))
            Game1.panScreen(-panSpeed, 0);
        else if (Game1.options.doesInputListContain(Game1.options.moveRightButton, key))
            Game1.panScreen(panSpeed, 0);
    }

    public override void update(GameTime time)
    {
        base.update(time);

        int mouseX = Game1.getOldMouseX(ui_scale: false) + Game1.viewport.X;
        int mouseY = Game1.getOldMouseY(ui_scale: false) + Game1.viewport.Y;

        if (mouseX - Game1.viewport.X < 64)
            Game1.panScreen(-8, 0);
        else if (mouseX - (Game1.viewport.X + Game1.viewport.Width) >= -64)
            Game1.panScreen(8, 0);

        if (mouseY - Game1.viewport.Y < 64)
            Game1.panScreen(0, -8);
        else if (mouseY - (Game1.viewport.Y + Game1.viewport.Height) >= -64)
            Game1.panScreen(0, 8);

        KeyboardState kb = Game1.GetKeyboardState();
        if (kb.IsKeyDown(Keys.W) || kb.IsKeyDown(Keys.Up)) Game1.panScreen(0, -10);
        if (kb.IsKeyDown(Keys.S) || kb.IsKeyDown(Keys.Down)) Game1.panScreen(0, 10);
        if (kb.IsKeyDown(Keys.A) || kb.IsKeyDown(Keys.Left)) Game1.panScreen(-10, 0);
        if (kb.IsKeyDown(Keys.D) || kb.IsKeyDown(Keys.Right)) Game1.panScreen(10, 0);
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (_cancelButton.containsPoint(x, y))
        {
            CloseAndCancel();
            return;
        }

        if (Game1.currentLocation is not Farm farm)
        {
            CloseAndCancel();
            return;
        }

        Vector2 centerTile = GetHoveredWorldTile();
        int validEmptySoil = 0;

        for (int dx = -_radius; dx <= _radius; dx++)
        {
            for (int dy = -_radius; dy <= _radius; dy++)
            {
                Vector2 t = new(centerTile.X + dx, centerTile.Y + dy);
                if (farm.terrainFeatures.TryGetValue(t, out TerrainFeature tf)
                    && tf is HoeDirt dirt && dirt.crop == null && !farm.Objects.ContainsKey(t))
                {
                    validEmptySoil++;
                }
            }
        }

        if (validEmptySoil <= 0)
        {
            Game1.playSound("cancel");
            Game1.addHUDMessage(new HUDMessage("Area ini tidak memiliki tanah cangkulan kosong! Pilih petak yang sudah dicangkul.", HUDMessage.error_type));
            return;
        }

        Game1.playSound("stoneStep");
        RestoreHudAndViewport();
        Game1.exitActiveMenu();
        _onAreaSelected(centerTile);
    }

    public override void receiveRightClick(int x, int y, bool playSound = true)
    {
        CloseAndCancel();
    }

    private void CloseAndCancel()
    {
        Game1.playSound("bigDeSelect");
        RestoreHudAndViewport();
        Game1.exitActiveMenu();
        _onCancelled();
    }

    private static void RestoreHudAndViewport()
    {
        Game1.displayHUD = true;
        Game1.viewportFreeze = false;
        Game1.panScreen(0, 0);
    }

    private static Vector2 GetHoveredWorldTile()
    {
        int worldX = Game1.getOldMouseX(ui_scale: false) + Game1.viewport.X;
        int worldY = Game1.getOldMouseY(ui_scale: false) + Game1.viewport.Y;
        return new Vector2(worldX / Game1.tileSize, worldY / Game1.tileSize);
    }

    public override void draw(SpriteBatch b)
    {
        if (Game1.currentLocation is Farm farm)
        {
            Vector2 center = GetHoveredWorldTile();
            for (int dx = -_radius; dx <= _radius; dx++)
            {
                for (int dy = -_radius; dy <= _radius; dy++)
                {
                    Vector2 t = new(center.X + dx, center.Y + dy);
                    bool isReadySoil = farm.terrainFeatures.TryGetValue(t, out TerrainFeature tf)
                        && tf is HoeDirt dirt && dirt.crop == null && !farm.Objects.ContainsKey(t);

                    Rectangle rect = new(
                        (int)t.X * Game1.tileSize - Game1.viewport.X,
                        (int)t.Y * Game1.tileSize - Game1.viewport.Y,
                        Game1.tileSize,
                        Game1.tileSize
                    );

                    b.Draw(Game1.staminaRect, rect, (isReadySoil ? Color.LimeGreen : Color.Red) * 0.42f);
                }
            }
        }

        string banner = "Pilih Area Tanam Bibit (Hijau = Siap Tanam) | Klik Kiri: Tanam di Sini | Klik Kanan / ESC: Batal";
        Vector2 textSize = Game1.dialogueFont.MeasureString(banner);
        int boxW = (int)textSize.X + 40;
        int boxH = (int)textSize.Y + 24;
        int boxX = (Game1.uiViewport.Width - boxW) / 2;
        int boxY = 24;

        IClickableMenu.drawTextureBox(b, boxX, boxY, boxW, boxH, Color.White);
        Utility.drawTextWithShadow(b, banner, Game1.dialogueFont, new Vector2(boxX + 20, boxY + 12), Game1.textColor);

        _cancelButton.draw(b);
        drawMouse(b);
    }
}