using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace LilyYourFarmmatePlus.Core;

/// <summary>
/// Renders Lily's Stamina & Health bars in a clean bottom-left HUD panel
/// and draws status & toast notifications below the Date/Time/Money box (top-right).
/// </summary>
public static class CompanionHudRenderer
{
    private sealed class ToastEntry
    {
        public string Text { get; }
        public int RemainingTicks { get; set; }
        public int TotalTicks { get; }

        public ToastEntry(string text, int durationTicks)
        {
            Text = text;
            RemainingTicks = durationTicks;
            TotalTicks = durationTicks;
        }
    }

    private static readonly List<ToastEntry> Toasts = new();
    private static ITranslationHelper? _i18n;

    public static Rectangle BagButtonBounds { get; private set; } = Rectangle.Empty;

    public static string CurrentWorkStatus { get; set; } = "";

    public static void Initialize(ITranslationHelper i18n)
    {
        _i18n = i18n;
    }

    public static void Notify(string message, int durationTicks = 240)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        if (Toasts.Count >= 3)
            Toasts.RemoveAt(0);

        Toasts.Add(new ToastEntry(message, Math.Max(60, durationTicks)));
    }

    public static void Clear()
    {
        Toasts.Clear();
    }

    public static void Update()
    {
        for (int i = Toasts.Count - 1; i >= 0; i--)
        {
            Toasts[i].RemainingTicks--;
            if (Toasts[i].RemainingTicks <= 0)
                Toasts.RemoveAt(i);
        }
    }

    public static void Draw(SpriteBatch b, RomanceSaveData saveData)
    {
        if (!Game1.displayHUD || Game1.eventUp || Game1.activeClickableMenu != null)
            return;

        NPC? lily = LilyFinder.FindLily();
        if (lily != null && !lily.IsInvisible)
        {
            DrawBottomLeftVitalsPanel(b, saveData);
            DrawTopRightWorkStatus(b, saveData);
        }

        if (Toasts.Count > 0)
            DrawTopRightToasts(b);
    }

    private static void DrawBottomLeftVitalsPanel(SpriteBatch b, RomanceSaveData saveData)
    {
        string name = string.IsNullOrWhiteSpace(saveData.CustomName) ? "Lily" : saveData.CustomName;
        int curHp = (int)Math.Ceiling(CompanionVitalsService.CurrentHealth);
        int maxHp = (int)CompanionVitalsService.MaxHealth;
        int curSt = (int)Math.Ceiling(CompanionVitalsService.CurrentStamina);
        int maxSt = (int)CompanionVitalsService.MaxStamina;

        string hpText = $"{name} HP: {curHp}/{maxHp}";
        string stText = $"Stamina: {curSt}/{maxSt}";

        Vector2 hpSize = Game1.smallFont.MeasureString(hpText);
        Vector2 stSize = Game1.smallFont.MeasureString(stText);

        int barW = Math.Max(150, (int)Math.Max(hpSize.X, stSize.X));
        int barH = 10;
        int boxW = barW + 28;
        int boxH = (int)(hpSize.Y + stSize.Y) + (barH * 2) + 34;

        int boxX = Math.Max(16, Game1.uiViewport.Width - boxW - 110);
        int boxY = Game1.uiViewport.Height - boxH - 16;

        // Draw clickable Bag icon button right to the left of the Vitals panel
        int bagSize = 48;
        int bagX = Math.Max(16, boxX - bagSize - 8);
        int bagY = boxY + (boxH - bagSize) / 2;
        BagButtonBounds = new Rectangle(bagX, bagY, bagSize, bagSize);
        bool hoverBag = BagButtonBounds.Contains(Game1.getMouseX(), Game1.getMouseY());
        IClickableMenu.drawTextureBox(
            b,
            Game1.menuTexture,
            new Rectangle(0, 256, 60, 60),
            bagX,
            bagY,
            bagSize,
            bagSize,
            hoverBag ? Color.Wheat : Color.White,
            1f,
            drawShadow: false
        );
        b.Draw(
            Game1.mouseCursors,
            new Rectangle(bagX + 8, bagY + 8, 32, 32),
            new Rectangle(256, 72, 16, 16),
            Color.White
        );

        IClickableMenu.drawTextureBox(
            b,
            Game1.menuTexture,
            new Rectangle(0, 256, 60, 60),
            boxX,
            boxY,
            boxW,
            boxH,
            Color.White,
            1f,
            drawShadow: false
        );

        int contentX = boxX + 14;
        int curY = boxY + 11;

        // 1. Health (HP) Label + Bar
        float hpRatio = Math.Clamp(CompanionVitalsService.CurrentHealth / Math.Max(1f, CompanionVitalsService.MaxHealth), 0f, 1f);
        Color hpColor = hpRatio > 0.5f ? new Color(215, 52, 52) : hpRatio > 0.25f ? new Color(230, 120, 32) : new Color(175, 24, 24);
        Utility.drawTextWithShadow(b, hpText, Game1.smallFont, new Vector2(contentX, curY), new Color(165, 30, 30));
        curY += (int)hpSize.Y + 2;
        DrawProgressBar(b, contentX, curY, barW, barH, hpRatio, hpColor);
        curY += barH + 8;

        // 2. Stamina (E) Label + Bar
        float stRatio = Math.Clamp(CompanionVitalsService.CurrentStamina / Math.Max(1f, CompanionVitalsService.MaxStamina), 0f, 1f);
        Color stColor = stRatio > 0.5f ? new Color(56, 190, 72) : stRatio > 0.25f ? new Color(220, 170, 28) : new Color(210, 48, 40);
        Utility.drawTextWithShadow(b, stText, Game1.smallFont, new Vector2(contentX, curY), Game1.textColor);
        curY += (int)stSize.Y + 2;
        DrawProgressBar(b, contentX, curY, barW, barH, stRatio, stColor);
    }

    private static void DrawProgressBar(SpriteBatch b, int x, int y, int width, int height, float ratio, Color fillColor)
    {
        b.Draw(Game1.staminaRect, new Rectangle(x - 1, y - 1, width + 2, height + 2), new Color(25, 25, 25));
        b.Draw(Game1.staminaRect, new Rectangle(x, y, width, height), new Color(50, 50, 50));

        int fillW = (int)Math.Round(width * ratio);
        if (fillW > 0)
            b.Draw(Game1.staminaRect, new Rectangle(x, y, fillW, height), fillColor);
    }

    private static int GetTopRightStartY()
    {
        if (Game1.dayTimeMoneyBox != null)
        {
            int bottom = Game1.dayTimeMoneyBox.questButton != null
                ? Game1.dayTimeMoneyBox.questButton.bounds.Bottom
                : (int)Game1.dayTimeMoneyBox.position.Y + 244;
            return Math.Max(316, bottom + 10);
        }
        return 316;
    }

    private static void DrawTopRightWorkStatus(SpriteBatch b, RomanceSaveData saveData)
    {
        string name = string.IsNullOrWhiteSpace(saveData.CustomName) ? "Lily" : saveData.CustomName;
        string fallbackIdle = _i18n != null ? _i18n.Get("hud.status.idle").ToString() : ModText.Pick("Relaxing", "Santai");
        string status = string.IsNullOrWhiteSpace(CurrentWorkStatus) ? fallbackIdle : CurrentWorkStatus;
        string statusText = $"{name}: {status}";

        Vector2 size = Game1.smallFont.MeasureString(statusText);
        int boxW = (int)size.X + 26;
        int boxH = (int)size.Y + 16;
        int boxX = Game1.uiViewport.Width - boxW - 16;
        int boxY = GetTopRightStartY();

        IClickableMenu.drawTextureBox(
            b,
            Game1.menuTexture,
            new Rectangle(0, 256, 60, 60),
            boxX,
            boxY,
            boxW,
            boxH,
            Color.White,
            1f,
            drawShadow: false
        );

        Utility.drawTextWithShadow(b, statusText, Game1.smallFont, new Vector2(boxX + 13, boxY + 9), Game1.textColor);
    }

    private static void DrawTopRightToasts(SpriteBatch b)
    {
        int currentY = GetTopRightStartY() + 60;
        int rightEdge = Game1.uiViewport.Width - 16;

        for (int i = 0; i < Toasts.Count; i++)
        {
            ToastEntry toast = Toasts[i];
            float alpha = toast.RemainingTicks < 30 ? toast.RemainingTicks / 30f : 1f;
            string wrapped = Game1.parseText(toast.Text, Game1.smallFont, 320);
            Vector2 textSize = Game1.smallFont.MeasureString(wrapped);

            int boxW = (int)textSize.X + 28;
            int boxH = (int)textSize.Y + 18;
            int boxX = rightEdge - boxW;

            IClickableMenu.drawTextureBox(
                b,
                Game1.menuTexture,
                new Rectangle(0, 256, 60, 60),
                boxX,
                currentY,
                boxW,
                boxH,
                Color.White * alpha,
                1f,
                drawShadow: false
            );

            Utility.drawTextWithShadow(
                b,
                wrapped,
                Game1.smallFont,
                new Vector2(boxX + 14, currentY + 10),
                Game1.textColor * alpha
            );

            currentY += boxH + 6;
        }
    }
}