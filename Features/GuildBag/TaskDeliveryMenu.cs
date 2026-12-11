using System;
using System.Collections.Generic;
using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace LilyYourFarmmatePlus.Features.GuildBag;

/// <summary>
/// Pop-up approval window with a smooth open transition showing ONLY the items
/// produced by Lily's completed task (harvest, fishing, animal products, cooking, or debris).
/// Allows Master to Accept (move to player inventory) or Store in Lily's Bag.
/// </summary>
public sealed class TaskDeliveryMenu : IClickableMenu
{
    private readonly string _taskTitle;
    private readonly List<Item> _items;
    private readonly Action<IList<Item>> _onAccept;
    private readonly Action<IList<Item>> _onStoreInLilyBag;

    private readonly ClickableTextureComponent _acceptButton;
    private readonly ClickableTextureComponent _storeButton;
    private readonly List<ClickableComponent> _itemSlots = new();

    private float _openProgress;
    private bool _resolved;
    private Item? _hoveredItem;

    public TaskDeliveryMenu(
        string taskTitle,
        IList<Item> items,
        Action<IList<Item>> onAccept,
        Action<IList<Item>> onStoreInLilyBag)
        : base(
            x: (Game1.uiViewport.Width - 660) / 2,
            y: (Game1.uiViewport.Height - 400) / 2,
            width: 660,
            height: 400,
            showUpperRightCloseButton: true)
    {
        _taskTitle = string.IsNullOrWhiteSpace(taskTitle)
            ? ModText.Pick("Lily's Task Results", "Hasil Kegiatan Lily")
            : taskTitle;
        _items = new List<Item>(items);
        _onAccept = onAccept;
        _onStoreInLilyBag = onStoreInLilyBag;

        int rows = Math.Max(1, (int)Math.Ceiling(_items.Count / 6.0));
        height = Math.Clamp(290 + rows * 76, 330, 560);
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;

        if (upperRightCloseButton != null)
        {
            upperRightCloseButton.bounds = new Rectangle(
                xPositionOnScreen + width - 36,
                yPositionOnScreen - 8,
                48,
                48
            );
        }

        int btnWidth = 240;
        int btnHeight = 56;
        int btnY = yPositionOnScreen + height - btnHeight - 28;
        int gap = 36;
        int startBtnX = xPositionOnScreen + (width - (btnWidth * 2 + gap)) / 2;

        _acceptButton = new ClickableTextureComponent(
            new Rectangle(startBtnX, btnY, btnWidth, btnHeight),
            Game1.mouseCursors,
            new Rectangle(128, 256, 64, 64),
            1f
        );

        _storeButton = new ClickableTextureComponent(
            new Rectangle(startBtnX + btnWidth + gap, btnY, btnWidth, btnHeight),
            Game1.mouseCursors,
            new Rectangle(128, 256, 64, 64),
            1f
        );

        RebuildItemSlots();
    }

    private void RebuildItemSlots()
    {
        _itemSlots.Clear();
        int slotSize = 68;
        int spacing = 12;
        int gridStartY = yPositionOnScreen + 128;

        for (int i = 0; i < _items.Count; i++)
        {
            int col = i % 6;
            int row = i / 6;
            int rowCount = Math.Min(6, _items.Count - row * 6);
            int rowWidth = rowCount * slotSize + (rowCount - 1) * spacing;
            int rowStartX = xPositionOnScreen + (width - rowWidth) / 2;

            _itemSlots.Add(new ClickableComponent(
                new Rectangle(
                    rowStartX + col * (slotSize + spacing),
                    gridStartY + row * (slotSize + spacing),
                    slotSize,
                    slotSize
                ),
                i.ToString()
            ));
        }
    }

    public override void update(GameTime time)
    {
        base.update(time);
        if (_openProgress < 1f)
            _openProgress = Math.Min(1f, _openProgress + 0.14f);
    }

    public override void performHoverAction(int x, int y)
    {
        base.performHoverAction(x, y);
        _hoveredItem = null;

        for (int i = 0; i < _itemSlots.Count && i < _items.Count; i++)
        {
            if (_itemSlots[i].containsPoint(x, y))
            {
                _hoveredItem = _items[i];
                break;
            }
        }

        _acceptButton.scale = _acceptButton.containsPoint(x, y) ? 1.04f : 1.0f;
        _storeButton.scale = _storeButton.containsPoint(x, y) ? 1.04f : 1.0f;
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        base.receiveLeftClick(x, y, playSound);

        if (_acceptButton.containsPoint(x, y))
        {
            ResolveAccept();
            return;
        }

        if (_storeButton.containsPoint(x, y))
        {
            ResolveStoreInBag();
        }
    }

    public override void receiveKeyPress(Keys key)
    {
        if (key == Keys.Enter)
        {
            ResolveAccept();
            return;
        }

        if (key == Keys.Escape || Game1.options.doesInputListContain(Game1.options.menuButton, key))
        {
            ResolveStoreInBag();
            return;
        }

        base.receiveKeyPress(key);
    }

    protected override void cleanupBeforeExit()
    {
        if (!_resolved)
        {
            _resolved = true;
            _onStoreInLilyBag(_items);
        }
        base.cleanupBeforeExit();
    }

    private void ResolveAccept()
    {
        if (_resolved)
            return;

        _resolved = true;
        Game1.playSound("coin");
        _onAccept(_items);
        exitThisMenu(playSound: false);
    }

    private void ResolveStoreInBag()
    {
        if (_resolved)
            return;

        _resolved = true;
        Game1.playSound("dwop");
        _onStoreInLilyBag(_items);
        exitThisMenu(playSound: false);
    }

    public override void draw(SpriteBatch b)
    {
        float ease = 1f - (1f - _openProgress) * (1f - _openProgress);
        int slideOffsetY = (int)((1f - ease) * 26f);

        b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * (0.52f * ease));

        int boxX = xPositionOnScreen;
        int boxY = yPositionOnScreen + slideOffsetY;

        IClickableMenu.drawTextureBox(
            b,
            Game1.menuTexture,
            new Rectangle(0, 256, 60, 60),
            boxX,
            boxY,
            width,
            height,
            Color.White * ease,
            1f,
            drawShadow: true
        );

        // Header title
        Vector2 titleSize = Game1.dialogueFont.MeasureString(_taskTitle);
        Vector2 titlePos = new(boxX + (width - titleSize.X) / 2f, boxY + 26f);
        Utility.drawTextWithShadow(b, _taskTitle, Game1.dialogueFont, titlePos, Game1.textColor * ease);

        // Subtitle
        string subtitle = ModText.Pick(
            "Accept these items into your backpack, or store them in Lily's Bag?",
            "Terima item hasil kegiatan ini ke tasmu, atau simpan di Tas Lily?"
        );
        Vector2 subSize = Game1.smallFont.MeasureString(subtitle);
        Vector2 subPos = new(boxX + (width - subSize.X) / 2f, boxY + 76f);
        b.DrawString(Game1.smallFont, subtitle, subPos, Color.SaddleBrown * ease);

        // Item slots & icons
        for (int i = 0; i < _itemSlots.Count && i < _items.Count; i++)
        {
            Rectangle r = _itemSlots[i].bounds;
            r.Y += slideOffsetY;

            IClickableMenu.drawTextureBox(
                b,
                Game1.menuTexture,
                new Rectangle(0, 256, 60, 60),
                r.X,
                r.Y,
                r.Width,
                r.Height,
                (_hoveredItem == _items[i] ? Color.Wheat : Color.White) * ease,
                0.75f,
                drawShadow: false
            );

            _items[i].drawInMenu(
                b,
                new Vector2(r.X + 2, r.Y + 2),
                1f,
                ease,
                0.9f,
                StackDrawType.Draw,
                Color.White,
                drawShadow: true
            );
        }

        // Accept Button
        Rectangle accRect = _acceptButton.bounds;
        accRect.Y += slideOffsetY;
        IClickableMenu.drawTextureBox(
            b,
            Game1.mouseCursors,
            new Rectangle(432, 439, 9, 9),
            accRect.X,
            accRect.Y,
            accRect.Width,
            accRect.Height,
            (_acceptButton.scale > 1f ? Color.LightGreen : Color.PaleGreen) * ease,
            4f,
            drawShadow: true
        );
        string accLabel = ModText.Pick("Accept", "Terima");
        Vector2 accSize = Game1.dialogueFont.MeasureString(accLabel);
        Utility.drawTextWithShadow(
            b,
            accLabel,
            Game1.dialogueFont,
            new Vector2(accRect.X + (accRect.Width - accSize.X) / 2f, accRect.Y + (accRect.Height - accSize.Y) / 2f + 2f),
            Color.DarkGreen * ease
        );

        // Store in Lily's Bag Button
        Rectangle stoRect = _storeButton.bounds;
        stoRect.Y += slideOffsetY;
        IClickableMenu.drawTextureBox(
            b,
            Game1.mouseCursors,
            new Rectangle(432, 439, 9, 9),
            stoRect.X,
            stoRect.Y,
            stoRect.Width,
            stoRect.Height,
            (_storeButton.scale > 1f ? Color.Moccasin : Color.Wheat) * ease,
            4f,
            drawShadow: true
        );
        string stoLabel = ModText.Pick("Store in Lily's Bag", "Simpan di Tas Lily");
        Vector2 stoSize = Game1.smallFont.MeasureString(stoLabel);
        Utility.drawTextWithShadow(
            b,
            stoLabel,
            Game1.smallFont,
            new Vector2(stoRect.X + (stoRect.Width - stoSize.X) / 2f, stoRect.Y + (stoRect.Height - stoSize.Y) / 2f + 2f),
            Game1.textColor * ease
        );

        if (upperRightCloseButton != null)
        {
            upperRightCloseButton.bounds.Y = yPositionOnScreen - 8 + slideOffsetY;
            upperRightCloseButton.draw(b);
        }

        if (_hoveredItem != null)
        {
            IClickableMenu.drawToolTip(
                b,
                _hoveredItem.getDescription(),
                _hoveredItem.DisplayName,
                _hoveredItem
            );
        }

        drawMouse(b);
    }
}