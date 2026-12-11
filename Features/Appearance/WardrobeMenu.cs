using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace LilyYourFarmmatePlus.Features.Appearance;

public sealed class WardrobeMenu : IClickableMenu
{
    private readonly ModularAppearanceService _appearance;
    private readonly RomanceSaveData _saveData;
    private readonly Action _saveCallback;

    private int _previewFacing = 2;
    private Rectangle _rotateLeftBtn, _rotateRightBtn;
    private Rectangle _hairPrevBtn, _hairNextBtn;
    private Rectangle _outfitPrevBtn, _outfitNextBtn;
    private Rectangle _hairColorPrevBtn, _hairColorNextBtn;
    private Rectangle _eyeColorPrevBtn, _eyeColorNextBtn;
    private Rectangle _saveBtn;

    public WardrobeMenu(ModularAppearanceService appearance, RomanceSaveData saveData, Action saveCallback)
        : base(
            (Game1.uiViewport.Width - 680) / 2,
            (Game1.uiViewport.Height - 480) / 2,
            680,
            480,
            showUpperRightCloseButton: true)
    {
        _appearance = appearance;
        _saveData = saveData;
        _saveCallback = saveCallback;
        SetupButtons();
    }

    private void SetupButtons()
    {
        int leftX = xPositionOnScreen + 48;
        int rightX = xPositionOnScreen + 270;

        _rotateLeftBtn = new Rectangle(leftX + 16, yPositionOnScreen + 280, 48, 44);
        _rotateRightBtn = new Rectangle(leftX + 116, yPositionOnScreen + 280, 48, 44);

        _hairPrevBtn = new Rectangle(rightX, yPositionOnScreen + 100, 44, 44);
        _hairNextBtn = new Rectangle(rightX + 310, yPositionOnScreen + 100, 44, 44);

        _outfitPrevBtn = new Rectangle(rightX, yPositionOnScreen + 165, 44, 44);
        _outfitNextBtn = new Rectangle(rightX + 310, yPositionOnScreen + 165, 44, 44);

        _hairColorPrevBtn = new Rectangle(rightX, yPositionOnScreen + 230, 44, 44);
        _hairColorNextBtn = new Rectangle(rightX + 310, yPositionOnScreen + 230, 44, 44);

        _eyeColorPrevBtn = new Rectangle(rightX, yPositionOnScreen + 295, 44, 44);
        _eyeColorNextBtn = new Rectangle(rightX + 310, yPositionOnScreen + 295, 44, 44);

        _saveBtn = new Rectangle(xPositionOnScreen + width / 2 - 90, yPositionOnScreen + height - 86, 180, 52);
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        base.receiveLeftClick(x, y, playSound);

        if (_rotateLeftBtn.Contains(x, y))
        {
            _previewFacing = (_previewFacing + 3) % 4;
            Game1.playSound("shwip");
        }
        else if (_rotateRightBtn.Contains(x, y))
        {
            _previewFacing = (_previewFacing + 1) % 4;
            Game1.playSound("shwip");
        }
        else if (_hairPrevBtn.Contains(x, y))
        {
            _saveData.HairStyle = (_saveData.HairStyle + 73) % 74;
            ApplyAndPing();
        }
        else if (_hairNextBtn.Contains(x, y))
        {
            _saveData.HairStyle = (_saveData.HairStyle + 1) % 74;
            ApplyAndPing();
        }
        else if (_outfitPrevBtn.Contains(x, y))
        {
            _saveData.OutfitIndex = (_saveData.OutfitIndex + 2) % 3;
            ApplyAndPing();
        }
        else if (_outfitNextBtn.Contains(x, y))
        {
            _saveData.OutfitIndex = (_saveData.OutfitIndex + 1) % 3;
            ApplyAndPing();
        }
        else if (_hairColorPrevBtn.Contains(x, y))
        {
            int len = ModularAppearanceService.HairColors.Length;
            _saveData.HairColorIndex = (_saveData.HairColorIndex + len - 1) % len;
            ApplyAndPing();
        }
        else if (_hairColorNextBtn.Contains(x, y))
        {
            int len = ModularAppearanceService.HairColors.Length;
            _saveData.HairColorIndex = (_saveData.HairColorIndex + 1) % len;
            ApplyAndPing();
        }
        else if (_eyeColorPrevBtn.Contains(x, y))
        {
            int len = ModularAppearanceService.EyeColors.Length;
            _saveData.EyeColorIndex = (_saveData.EyeColorIndex + len - 1) % len;
            ApplyAndPing();
        }
        else if (_eyeColorNextBtn.Contains(x, y))
        {
            int len = ModularAppearanceService.EyeColors.Length;
            _saveData.EyeColorIndex = (_saveData.EyeColorIndex + 1) % len;
            ApplyAndPing();
        }
        else if (_saveBtn.Contains(x, y))
        {
            _saveCallback();
            Game1.playSound("reward");
            exitThisMenuNoSound();
        }
    }

    public override void receiveKeyPress(Keys key)
    {
        if (key == Keys.Escape)
        {
            _saveCallback();
            exitThisMenu();
        }
    }

    private void ApplyAndPing()
    {
        _appearance.LoadFromSaveData(_saveData);
        Game1.playSound("smallSelect");
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.fadeToBlackRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.65f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);

        string title = "Companion Wardrobe";
        Vector2 titleSize = Game1.dialogueFont.MeasureString(title);
        Utility.drawTextWithShadow(
            b,
            title,
            Game1.dialogueFont,
            new Vector2(xPositionOnScreen + (width - titleSize.X) / 2f, yPositionOnScreen + 26),
            Game1.textColor
        );

        // Preview Box
        Rectangle previewBox = new(xPositionOnScreen + 48, yPositionOnScreen + 96, 180, 174);
        drawTextureBox(b, previewBox.X, previewBox.Y, previewBox.Width, previewBox.Height, Color.Beige);

        Farmer f = _appearance.VisualFarmer;
        int frame = _previewFacing switch { 0 => 12, 1 => 6, 2 => 0, 3 => 6, _ => 0 };
        bool flip = _previewFacing == 3;
        Rectangle src = new(frame % 6 * 16, frame / 6 * 32, 16, 32);
        Vector2 charPos = new(previewBox.X + 58, previewBox.Y + 26);

        f.FarmerRenderer.draw(
            b,
            new FarmerSprite.AnimationFrame(frame, 0, false, flip),
            frame,
            src,
            charPos,
            Vector2.Zero,
            0.8f,
            _previewFacing,
            Color.White,
            0f,
            1f,
            f
        );

        DrawSmallButton(b, _rotateLeftBtn, "<");
        DrawSmallButton(b, _rotateRightBtn, ">");

        string outfitName = ((CompanionOutfit)_saveData.OutfitIndex).ToString();
        string hairColorName = ModularAppearanceService.HairColors[_saveData.HairColorIndex].Name;
        string eyeColorName = ModularAppearanceService.EyeColors[_saveData.EyeColorIndex].Name;

        DrawSelectorRow(b, _hairPrevBtn, _hairNextBtn, $"Hair: #{_saveData.HairStyle}");
        DrawSelectorRow(b, _outfitPrevBtn, _outfitNextBtn, $"Outfit: {outfitName}");
        DrawSelectorRow(b, _hairColorPrevBtn, _hairColorNextBtn, $"Hair Color: {hairColorName}");
        DrawSelectorRow(b, _eyeColorPrevBtn, _eyeColorNextBtn, $"Eyes: {eyeColorName}");

        DrawSmallButton(b, _saveBtn, "Simpan");

        base.draw(b);
        drawMouse(b);
    }

    private static void DrawSelectorRow(SpriteBatch b, Rectangle prev, Rectangle next, string label)
    {
        DrawSmallButton(b, prev, "<");
        DrawSmallButton(b, next, ">");

        Vector2 size = Game1.smallFont.MeasureString(label);
        float centerX = (prev.Right + next.Left) / 2f;
        Utility.drawTextWithShadow(
            b,
            label,
            Game1.smallFont,
            new Vector2(centerX - size.X / 2f, prev.Y + 10),
            Game1.textColor
        );
    }

    private static void DrawSmallButton(SpriteBatch b, Rectangle rect, string text)
    {
        drawTextureBox(b, rect.X, rect.Y, rect.Width, rect.Height, Color.White);
        Vector2 size = Game1.smallFont.MeasureString(text);
        Utility.drawTextWithShadow(
            b,
            text,
            Game1.smallFont,
            new Vector2(rect.X + (rect.Width - size.X) / 2f, rect.Y + (rect.Height - size.Y) / 2f + 2),
            Game1.textColor
        );
    }
}
