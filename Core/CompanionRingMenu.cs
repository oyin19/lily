using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Objects;
using StardewValley.Tools;

namespace LilyYourFarmmatePlus.Core;

/// <summary>
/// Menghitung seluruh stat tempur & efek aktif dari Senjata Utama + Cincin yang dipakai Lily,
/// sekaligus menyinkronkan MaxHP dan sumber cahaya Glow Ring secara real-time di dalam game.
/// </summary>
public static class CompanionEquipmentStats
{
    private const string LilyGlowLightId = "AsrorEllen.LilyCompanionGlow";

    public sealed record EquipmentSnapshot(
        int MinDamage,
        int MaxDamage,
        int Defense,
        float CritChance,
        float CritMultiplier,
        int AttackCooldownTicks,
        float KnockbackPower,
        float BonusMaxHp,
        float GlowRadius,
        float MagnetRadius,
        bool HasVampire,
        bool HasSoulSapper,
        bool HasNapalm,
        bool HasThorns,
        bool HasSlimeCharmer,
        bool HasPhoenix,
        bool HasYoba,
        bool HasProtection,
        bool HasBurglar,
        bool HasHotJava,
        bool HasWarrior,
        bool HasSavage,
        string WeaponDisplayName,
        string RingDisplayName,
        string RingEffectSummary
    );

    public static string ExtractRawId(string? qualifiedOrRawId)
    {
        if (string.IsNullOrWhiteSpace(qualifiedOrRawId))
            return "";
        int closeIdx = qualifiedOrRawId.IndexOf(')');
        return closeIdx >= 0 && closeIdx + 1 < qualifiedOrRawId.Length
            ? qualifiedOrRawId[(closeIdx + 1)..]
            : qualifiedOrRawId;
    }

    public static EquipmentSnapshot Calculate(string? equippedWeaponId, string? equippedRingId)
    {
        int combatLevel = Game1.player?.CombatLevel ?? 0;

        // 1. Stat dasar tanpa senjata (Arcane Staff bawaan)
        int baseMin = 16 + (combatLevel * 3);
        int baseMax = 22 + (combatLevel * 4);
        int defense = 0;
        float critChance = 0.04f;
        float critMult = 2.0f;
        int speedStat = 0;
        float knockback = 1.0f;
        float bonusHp = 0f;
        string weaponName = ModText.Pick("Arcane Staff (Default)", "Tongkat Sihir (Bawaan)");

        if (!string.IsNullOrWhiteSpace(equippedWeaponId))
        {
            if (ItemRegistry.Create(equippedWeaponId) is MeleeWeapon w && !w.isScythe())
            {
                weaponName = w.DisplayName;
                baseMin = Math.Max(8, w.minDamage.Value) + (combatLevel * 2);
                baseMax = Math.Max(baseMin + 2, w.maxDamage.Value) + (combatLevel * 2);
                defense += Math.Max(0, w.addedDefense.Value);
                critChance = Math.Max(0.02f, w.critChance.Value);
                critMult = Math.Max(1.5f, w.critMultiplier.Value);
                speedStat += w.speed.Value;
                knockback = Math.Max(0.5f, w.knockback.Value);
                bonusHp += 20f;
            }
        }

        // 2. Stat & efek khusus dari Cincin
        string rawRing = ExtractRawId(equippedRingId);
        string ringName = ModText.Pick("(None)", "(Kosong)");
        List<string> effectTags = new();

        float atkMult = 1.0f;
        float glowRadius = 0f;
        float magnetRadius = 4.2f;
        bool hasVampire = false;
        bool hasSoulSapper = false;
        bool hasNapalm = false;
        bool hasThorns = false;
        bool hasSlimeCharmer = false;
        bool hasPhoenix = false;
        bool hasYoba = false;
        bool hasProtection = false;
        bool hasBurglar = false;
        bool hasHotJava = false;
        bool hasWarrior = false;
        bool hasSavage = false;

        if (!string.IsNullOrWhiteSpace(equippedRingId))
        {
            var data = ItemRegistry.GetDataOrErrorItem(equippedRingId);
            ringName = data.DisplayName;

            switch (rawRing)
            {
                case "516": // Small Glow Ring
                    glowRadius = 1.5f;
                    effectTags.Add("Glow");
                    break;
                case "517": // Glow Ring
                    glowRadius = 2.6f;
                    effectTags.Add("Glow+");
                    break;
                case "518": // Small Magnet Ring
                    magnetRadius = 5.6f;
                    effectTags.Add("Magnet");
                    break;
                case "519": // Magnet Ring
                    magnetRadius = 7.0f;
                    effectTags.Add("Magnet+");
                    break;
                case "520": // Slime Charmer Ring
                    hasSlimeCharmer = true;
                    effectTags.Add("Slime Immune");
                    break;
                case "521": // Warrior Ring
                    hasWarrior = true;
                    atkMult += 0.10f;
                    effectTags.Add("ATK +10% & Kill Buff");
                    break;
                case "522": // Vampire Ring
                    hasVampire = true;
                    effectTags.Add("Kill +8 HP");
                    break;
                case "523": // Savage Ring
                    hasSavage = true;
                    speedStat += 2;
                    effectTags.Add("Kill Speed Buff");
                    break;
                case "524": // Ring of Yoba
                    hasYoba = true;
                    effectTags.Add("Yoba Shield");
                    break;
                case "525": // Sturdy Ring
                    defense += 3;
                    effectTags.Add("DEF +3");
                    break;
                case "526": // Burglar's Ring
                    hasBurglar = true;
                    effectTags.Add("Bonus Loot");
                    break;
                case "527": // Iridium Band
                    glowRadius = 2.8f;
                    magnetRadius = 7.5f;
                    atkMult += 0.25f;
                    effectTags.Add("Glow + Magnet + ATK +25%");
                    break;
                case "529": // Amethyst Ring
                    knockback += 2.2f;
                    effectTags.Add("Knockback+");
                    break;
                case "530": // Topaz Ring
                    defense += 2;
                    effectTags.Add("DEF +2");
                    break;
                case "531": // Aquamarine Ring
                    critChance += 0.15f;
                    effectTags.Add("Crit +15%");
                    break;
                case "532": // Jade Ring
                    critMult += 1.0f;
                    effectTags.Add("Crit DMG +1.0x");
                    break;
                case "533": // Emerald Ring
                    speedStat += 5;
                    effectTags.Add("Attack Speed+");
                    break;
                case "534": // Ruby Ring
                    atkMult += 0.25f;
                    effectTags.Add("ATK +25%");
                    break;
                case "810": // Crabshell Ring
                    defense += 5;
                    bonusHp += 25f;
                    effectTags.Add("DEF +5, HP +25");
                    break;
                case "811": // Napalm Ring
                    hasNapalm = true;
                    effectTags.Add("Kill Explosion");
                    break;
                case "839": // Thorns Ring
                    hasThorns = true;
                    effectTags.Add("Reflect DMG");
                    break;
                case "859": // Lucky Ring
                    critChance += 0.08f;
                    hasBurglar = true;
                    effectTags.Add("Crit +8% & Luck Loot");
                    break;
                case "860": // Hot Java Ring
                    hasHotJava = true;
                    effectTags.Add("Coffee Drop");
                    break;
                case "861": // Protection Ring
                    hasProtection = true;
                    defense += 2;
                    effectTags.Add("DEF +2 & Long Invuln");
                    break;
                case "862": // Soul Sapper Ring
                    hasSoulSapper = true;
                    effectTags.Add("Kill +18 Stamina");
                    break;
                case "863": // Phoenix Ring
                    hasPhoenix = true;
                    effectTags.Add("Auto Revive 1x/day");
                    break;
                case "887": // Immunity Band
                    defense += 4;
                    effectTags.Add("DEF +4");
                    break;
                case "888": // Glowstone Ring
                    glowRadius = 2.6f;
                    magnetRadius = 7.0f;
                    effectTags.Add("Glow + Magnet");
                    break;
                default:
                    atkMult += 0.10f;
                    defense += 1;
                    effectTags.Add("ATK +10%, DEF +1");
                    break;
            }
        }

        int finalMin = Math.Max(1, (int)Math.Round(baseMin * atkMult));
        int finalMax = Math.Max(finalMin + 1, (int)Math.Round(baseMax * atkMult));
        int cooldown = Math.Clamp(52 - (speedStat * 3), 24, 72);
        bonusHp += defense * 8f;

        string summary = effectTags.Count > 0
            ? string.Join(", ", effectTags)
            : ModText.Pick("No ring effect", "Belum ada efek cincin");

        return new EquipmentSnapshot(
            MinDamage: finalMin,
            MaxDamage: finalMax,
            Defense: defense,
            CritChance: Math.Clamp(critChance, 0.01f, 0.85f),
            CritMultiplier: critMult,
            AttackCooldownTicks: cooldown,
            KnockbackPower: knockback,
            BonusMaxHp: bonusHp,
            GlowRadius: glowRadius,
            MagnetRadius: magnetRadius,
            HasVampire: hasVampire,
            HasSoulSapper: hasSoulSapper,
            HasNapalm: hasNapalm,
            HasThorns: hasThorns,
            HasSlimeCharmer: hasSlimeCharmer,
            HasPhoenix: hasPhoenix,
            HasYoba: hasYoba,
            HasProtection: hasProtection,
            HasBurglar: hasBurglar,
            HasHotJava: hasHotJava,
            HasWarrior: hasWarrior,
            HasSavage: hasSavage,
            WeaponDisplayName: weaponName,
            RingDisplayName: ringName,
            RingEffectSummary: summary
        );
    }

    /// <summary>
    /// Menyinkronkan bonus MaxHP dari senjata/cincin dan sumber cahaya Glow Ring/Iridium Band di sekitar Lily.
    /// </summary>
    public static void SyncVitalsAndGlow(NPC? lily, string? equippedWeaponId, string? equippedRingId)
    {
        EquipmentSnapshot stats = Calculate(equippedWeaponId, equippedRingId);

        float targetMaxHp = 100f + stats.BonusMaxHp;
        if (Math.Abs(CompanionVitalsService.MaxHealth - targetMaxHp) > 0.1f)
        {
            float diff = targetMaxHp - CompanionVitalsService.MaxHealth;
            CompanionVitalsService.MaxHealth = targetMaxHp;
            if (diff > 0f)
                CompanionVitalsService.CurrentHealth = Math.Min(targetMaxHp, CompanionVitalsService.CurrentHealth + diff);
            else
                CompanionVitalsService.CurrentHealth = Math.Min(targetMaxHp, CompanionVitalsService.CurrentHealth);
        }

        if (lily == null || lily.IsInvisible || lily.currentLocation != Game1.currentLocation || stats.GlowRadius <= 0f)
        {
            Game1.currentLightSources.Remove(LilyGlowLightId);
            return;
        }

        Vector2 lightPos = new(lily.Position.X + 32f, lily.Position.Y + 24f);
        if (Game1.currentLightSources.TryGetValue(LilyGlowLightId, out LightSource? existing))
        {
            existing.position.Value = lightPos;
            existing.radius.Value = stats.GlowRadius;
        }
        else
        {
            Game1.currentLightSources[LilyGlowLightId] = new LightSource(
                LilyGlowLightId,
                LightSource.lantern,
                lightPos,
                stats.GlowRadius,
                new Color(0, 30, 150),
                LightSource.LightContext.None,
                0L
            );
        }
    }

    public static void ClearGlowLight()
    {
        Game1.currentLightSources.Remove(LilyGlowLightId);
    }
}

/// <summary>
/// Menu Equipment Lily (Senjata Utama + Cincin) bergaya ShopMenu Stardew Valley:
/// - Kiri: Potret Lily + ringkasan stat aktif (ATK, DEF, CRIT, SPD, HP, Efek Cincin)
/// - Kanan atas: Slot Senjata Utama & Slot Cincin (klik untuk melepas ke tas)
/// - Kanan bawah: Tab Senjata / Tab Cincin yang membaca tas Master & Tas Lily (3 halaman)
/// </summary>
public sealed class CompanionRingMenu : IClickableMenu
{
    private readonly NPC _lily;
    private readonly RomanceSaveData _saveData;
    private readonly Action _saveCallback;
    private readonly List<(Item Item, bool FromGuildBag, int GuildPage, int SlotIndex)> _bagEntries = new();
    private readonly List<ClickableComponent> _rowButtons = new();
    private readonly ClickableComponent _equippedWeaponButton;
    private readonly ClickableComponent _equippedRingButton;
    private readonly ClickableComponent _tabWeaponsButton;
    private readonly ClickableComponent _tabRingsButton;
    private bool _showingWeapons = true;
    private int _scrollOffset;
    private string _hoverText = "";

    public CompanionRingMenu(NPC lily, RomanceSaveData saveData, Action saveCallback)
        : base(
            (Game1.uiViewport.Width - 860) / 2,
            (Game1.uiViewport.Height - 540) / 2,
            860,
            540,
            showUpperRightCloseButton: true)
    {
        _lily = lily;
        _saveData = saveData;
        _saveCallback = saveCallback;

        int rightX = xPositionOnScreen + 252;
        int rightW = width - 274;
        int halfW = (rightW - 10) / 2;

        _equippedWeaponButton = new ClickableComponent(
            new Rectangle(rightX, yPositionOnScreen + 24, halfW, 74),
            "equipped_weapon"
        );
        _equippedRingButton = new ClickableComponent(
            new Rectangle(rightX + halfW + 10, yPositionOnScreen + 24, halfW, 74),
            "equipped_ring"
        );

        _tabWeaponsButton = new ClickableComponent(
            new Rectangle(rightX, yPositionOnScreen + 106, halfW, 40),
            "tab_weapons"
        );
        _tabRingsButton = new ClickableComponent(
            new Rectangle(rightX + halfW + 10, yPositionOnScreen + 106, halfW, 40),
            "tab_rings"
        );

        RebuildList();
    }

    private void RebuildList()
    {
        _bagEntries.Clear();
        _rowButtons.Clear();

        if (Game1.player == null)
            return;

        for (int i = 0; i < Game1.player.Items.Count; i++)
        {
            if (MatchesCurrentTab(Game1.player.Items[i]))
                _bagEntries.Add((Game1.player.Items[i]!, false, 0, i));
        }

        for (int page = 1; page <= 3; page++)
        {
            var box = Game1.player.team.GetOrCreateGlobalInventory($"AsrorEllen.GuildBag.Page{page}");
            for (int i = 0; i < box.Count; i++)
            {
                if (MatchesCurrentTab(box[i]))
                    _bagEntries.Add((box[i]!, true, page, i));
            }
        }

        int maxScroll = Math.Max(0, _bagEntries.Count - 5);
        _scrollOffset = Math.Clamp(_scrollOffset, 0, maxScroll);

        int listX = xPositionOnScreen + 252;
        int listY = yPositionOnScreen + 156;
        int rowW = width - 274;
        int rowH = 66;

        for (int i = 0; i < 5 && (_scrollOffset + i) < _bagEntries.Count; i++)
        {
            _rowButtons.Add(new ClickableComponent(
                new Rectangle(listX, listY + i * (rowH + 6), rowW, rowH),
                (_scrollOffset + i).ToString()
            ));
        }
    }

    private bool MatchesCurrentTab(Item? item)
    {
        if (item == null)
            return false;

        return _showingWeapons
            ? item is MeleeWeapon w && !w.isScythe()
            : item is Ring;
    }

    public override void receiveScrollWheelAction(int direction)
    {
        base.receiveScrollWheelAction(direction);
        int maxScroll = Math.Max(0, _bagEntries.Count - 5);
        if (maxScroll <= 0)
            return;

        _scrollOffset = Math.Clamp(_scrollOffset + (direction > 0 ? -1 : 1), 0, maxScroll);
        RebuildList();
        Game1.playSound("shiny4");
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        base.receiveLeftClick(x, y, playSound);

        if (_tabWeaponsButton.containsPoint(x, y))
        {
            if (!_showingWeapons)
            {
                _showingWeapons = true;
                _scrollOffset = 0;
                Game1.playSound("smallSelect");
                RebuildList();
            }
            return;
        }

        if (_tabRingsButton.containsPoint(x, y))
        {
            if (_showingWeapons)
            {
                _showingWeapons = false;
                _scrollOffset = 0;
                Game1.playSound("smallSelect");
                RebuildList();
            }
            return;
        }

        // Klik slot senjata terpasang -> lepas kembali ke tas
        if (_equippedWeaponButton.containsPoint(x, y))
        {
            if (!string.IsNullOrWhiteSpace(_saveData.EquippedWeaponId))
            {
                Item oldWeapon = ItemRegistry.Create(_saveData.EquippedWeaponId);
                Game1.player?.addItemByMenuIfNecessary(oldWeapon);
                _saveData.EquippedWeaponId = "";
                _saveCallback();
                CompanionEquipmentStats.SyncVitalsAndGlow(_lily, _saveData.EquippedWeaponId, _saveData.EquippedRingId);
                Game1.playSound("dwop");
                RebuildList();
            }
            else if (!_showingWeapons)
            {
                _showingWeapons = true;
                _scrollOffset = 0;
                RebuildList();
            }
            return;
        }

        // Klik slot cincin terpasang -> lepas kembali ke tas
        if (_equippedRingButton.containsPoint(x, y))
        {
            if (!string.IsNullOrWhiteSpace(_saveData.EquippedRingId))
            {
                Item oldRing = ItemRegistry.Create(_saveData.EquippedRingId);
                Game1.player?.addItemByMenuIfNecessary(oldRing);
                _saveData.EquippedRingId = "";
                _saveCallback();
                CompanionEquipmentStats.SyncVitalsAndGlow(_lily, _saveData.EquippedWeaponId, _saveData.EquippedRingId);
                Game1.playSound("dwop");
                RebuildList();
            }
            else if (_showingWeapons)
            {
                _showingWeapons = false;
                _scrollOffset = 0;
                RebuildList();
            }
            return;
        }

        // Klik item pada daftar -> pasang sebagai senjata utama atau cincin
        for (int i = 0; i < _rowButtons.Count; i++)
        {
            int idx = _scrollOffset + i;
            if (_rowButtons[i].containsPoint(x, y) && idx < _bagEntries.Count && Game1.player != null)
            {
                var entry = _bagEntries[idx];
                string prevId = _showingWeapons ? _saveData.EquippedWeaponId : _saveData.EquippedRingId;

                if (_showingWeapons)
                    _saveData.EquippedWeaponId = entry.Item.QualifiedItemId;
                else
                    _saveData.EquippedRingId = entry.Item.QualifiedItemId;

                if (entry.FromGuildBag)
                {
                    var box = Game1.player.team.GetOrCreateGlobalInventory($"AsrorEllen.GuildBag.Page{entry.GuildPage}");
                    if (entry.SlotIndex >= 0 && entry.SlotIndex < box.Count)
                        box[entry.SlotIndex] = null;
                }
                else if (entry.SlotIndex >= 0 && entry.SlotIndex < Game1.player.Items.Count)
                {
                    Game1.player.Items[entry.SlotIndex] = null;
                }

                if (!string.IsNullOrWhiteSpace(prevId))
                {
                    Item oldItem = ItemRegistry.Create(prevId);
                    Game1.player.addItemByMenuIfNecessary(oldItem);
                }

                _saveCallback();
                CompanionEquipmentStats.SyncVitalsAndGlow(_lily, _saveData.EquippedWeaponId, _saveData.EquippedRingId);
                Game1.playSound("dwop");
                _lily.doEmote(Character.heartEmote);
                RebuildList();
                return;
            }
        }
    }

    public override void performHoverAction(int x, int y)
    {
        base.performHoverAction(x, y);
        _hoverText = "";

        if (_equippedWeaponButton.containsPoint(x, y) && !string.IsNullOrWhiteSpace(_saveData.EquippedWeaponId))
        {
            var data = ItemRegistry.GetDataOrErrorItem(_saveData.EquippedWeaponId);
            _hoverText = ModText.Pick(
                $"{data.DisplayName}\nClick to unequip and return to bag.",
                $"{data.DisplayName}\nKlik untuk melepas dan mengembalikan ke tas."
            );
            return;
        }

        if (_equippedRingButton.containsPoint(x, y) && !string.IsNullOrWhiteSpace(_saveData.EquippedRingId))
        {
            var data = ItemRegistry.GetDataOrErrorItem(_saveData.EquippedRingId);
            _hoverText = ModText.Pick(
                $"{data.DisplayName}\nClick to unequip and return to bag.",
                $"{data.DisplayName}\nKlik untuk melepas dan mengembalikan ke tas."
            );
            return;
        }

        for (int i = 0; i < _rowButtons.Count; i++)
        {
            int idx = _scrollOffset + i;
            if (_rowButtons[i].containsPoint(x, y) && idx < _bagEntries.Count)
            {
                var entry = _bagEntries[idx];
                string sourceTag = entry.FromGuildBag ? ModText.Pick(" [Lily's Bag]", " [Tas Lily]") : "";
                if (entry.Item is MeleeWeapon w)
                {
                    _hoverText = $"{w.DisplayName}{sourceTag}\nDMG: {w.minDamage.Value}-{w.maxDamage.Value} | DEF: +{w.addedDefense.Value} | SPD: {w.speed.Value}\n{w.getDescription()}";
                }
                else
                {
                    _hoverText = $"{entry.Item.DisplayName}{sourceTag}\n{entry.Item.getDescription()}";
                }
                return;
            }
        }
    }

    public override void draw(SpriteBatch b)
    {
        if (!Game1.options.showClearBackgrounds)
            b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.65f);

        CompanionEquipmentStats.EquipmentSnapshot stats = CompanionEquipmentStats.Calculate(_saveData.EquippedWeaponId, _saveData.EquippedRingId);

        // Panel kiri: Potret Lily + Ringkasan Stat Aktif
        int portraitBoxX = xPositionOnScreen + 16;
        int portraitBoxY = yPositionOnScreen + 24;
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), portraitBoxX, portraitBoxY, 212, 196, Color.White, 1f, drawShadow: false);

        if (_lily.Portrait != null)
        {
            b.Draw(
                _lily.Portrait,
                new Rectangle(portraitBoxX + 24, portraitBoxY + 16, 164, 164),
                new Rectangle(0, 0, 64, 64),
                Color.White
            );
        }

        int statBoxY = portraitBoxY + 204;
        int statBoxH = height - 244;
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), portraitBoxX, statBoxY, 212, statBoxH, Color.White, 1f, drawShadow: false);

        string statLines =
            $"HP: {(int)CompanionVitalsService.MaxHealth}\n" +
            $"ATK: {stats.MinDamage}-{stats.MaxDamage}\n" +
            $"DEF: {stats.Defense}\n" +
            $"CRIT: {(int)Math.Round(stats.CritChance * 100f)}% (x{stats.CritMultiplier:0.0})\n" +
            $"CD: {stats.AttackCooldownTicks / 60f:0.00}s\n" +
            Game1.parseText(stats.RingEffectSummary, Game1.smallFont, 184);

        Utility.drawTextWithShadow(b, statLines, Game1.smallFont, new Vector2(portraitBoxX + 14, statBoxY + 14), Game1.textColor);

        // Panel kanan utama
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), xPositionOnScreen + 238, yPositionOnScreen + 10, width - 250, height - 20, Color.White, 1f, drawShadow: false);

        // Slot Senjata Terpasang
        DrawEquippedSlot(
            b,
            _equippedWeaponButton,
            _saveData.EquippedWeaponId,
            ModText.Pick("Main Weapon", "Senjata Utama"),
            ModText.Pick("(Default Staff)", "(Tongkat Bawaan)")
        );

        // Slot Cincin Terpasang
        DrawEquippedSlot(
            b,
            _equippedRingButton,
            _saveData.EquippedRingId,
            ModText.Pick("Ring", "Cincin"),
            ModText.Pick("(None)", "(Kosong)")
        );

        // Tab Senjata & Tab Cincin
        DrawTabButton(b, _tabWeaponsButton, ModText.Pick("Main Weapons", "Senjata Utama"), _showingWeapons);
        DrawTabButton(b, _tabRingsButton, ModText.Pick("Rings", "Cincin"), !_showingWeapons);

        // Daftar item di tas Master & Tas Lily
        if (_bagEntries.Count == 0)
        {
            string emptyMsg = _showingWeapons
                ? ModText.Pick("No weapons in your bag or Lily's Bag.", "Tidak ada senjata di tas Master atau Tas Lily.")
                : ModText.Pick("No rings in your bag or Lily's Bag.", "Tidak ada cincin di tas Master atau Tas Lily.");
            Utility.drawTextWithShadow(
                b,
                emptyMsg,
                Game1.smallFont,
                new Vector2(xPositionOnScreen + 266, yPositionOnScreen + 178),
                Game1.textColor
            );
        }
        else
        {
            for (int i = 0; i < _rowButtons.Count; i++)
            {
                int idx = _scrollOffset + i;
                if (idx >= _bagEntries.Count)
                    break;

                ClickableComponent btn = _rowButtons[i];
                var entry = _bagEntries[idx];
                Item item = entry.Item;
                bool hovered = btn.containsPoint(Game1.getMouseX(), Game1.getMouseY());

                drawTextureBox(
                    b,
                    Game1.menuTexture,
                    new Rectangle(0, 256, 60, 60),
                    btn.bounds.X,
                    btn.bounds.Y,
                    btn.bounds.Width,
                    btn.bounds.Height,
                    hovered ? Color.Wheat : Color.White,
                    1f,
                    drawShadow: false
                );

                var data = ItemRegistry.GetDataOrErrorItem(item.QualifiedItemId);
                b.Draw(
                    data.GetTexture(),
                    new Rectangle(btn.bounds.X + 14, btn.bounds.Y + 9, 48, 48),
                    data.GetSourceRect(),
                    Color.White
                );

                string bagTag = entry.FromGuildBag ? ModText.Pick(" [Bag]", " [Tas]") : "";
                string extraStat = item is MeleeWeapon w
                    ? $" ({w.minDamage.Value}-{w.maxDamage.Value} DMG)"
                    : "";
                string label = $"{item.DisplayName}{extraStat}{bagTag}";

                Utility.drawTextWithShadow(
                    b,
                    label,
                    Game1.smallFont,
                    new Vector2(btn.bounds.X + 72, btn.bounds.Y + 20),
                    Game1.textColor
                );
            }
        }

        base.draw(b);

        if (!string.IsNullOrEmpty(_hoverText))
            drawHoverText(b, _hoverText, Game1.smallFont);

        drawMouse(b);
    }

    private static void DrawEquippedSlot(SpriteBatch b, ClickableComponent btn, string qualifiedId, string header, string emptyLabel)
    {
        bool hovered = btn.containsPoint(Game1.getMouseX(), Game1.getMouseY());
        drawTextureBox(
            b,
            Game1.menuTexture,
            new Rectangle(0, 256, 60, 60),
            btn.bounds.X,
            btn.bounds.Y,
            btn.bounds.Width,
            btn.bounds.Height,
            hovered ? Color.Wheat : Color.LightGoldenrodYellow,
            1f,
            drawShadow: false
        );

        if (!string.IsNullOrWhiteSpace(qualifiedId))
        {
            var data = ItemRegistry.GetDataOrErrorItem(qualifiedId);
            b.Draw(
                data.GetTexture(),
                new Rectangle(btn.bounds.X + 10, btn.bounds.Y + 13, 46, 46),
                data.GetSourceRect(),
                Color.White
            );
            Utility.drawTextWithShadow(b, header, Game1.smallFont, new Vector2(btn.bounds.X + 62, btn.bounds.Y + 10), Color.SaddleBrown);
            Utility.drawTextWithShadow(b, data.DisplayName, Game1.smallFont, new Vector2(btn.bounds.X + 62, btn.bounds.Y + 36), Game1.textColor);
        }
        else
        {
            Utility.drawTextWithShadow(b, header, Game1.smallFont, new Vector2(btn.bounds.X + 14, btn.bounds.Y + 10), Color.SaddleBrown);
            Utility.drawTextWithShadow(b, emptyLabel, Game1.smallFont, new Vector2(btn.bounds.X + 14, btn.bounds.Y + 36), Color.Gray);
        }
    }

    private static void DrawTabButton(SpriteBatch b, ClickableComponent btn, string label, bool active)
    {
        bool hovered = btn.containsPoint(Game1.getMouseX(), Game1.getMouseY());
        Color tint = active ? Color.Wheat : (hovered ? Color.LemonChiffon : Color.LightGray);
        drawTextureBox(
            b,
            Game1.menuTexture,
            new Rectangle(0, 256, 60, 60),
            btn.bounds.X,
            btn.bounds.Y,
            btn.bounds.Width,
            btn.bounds.Height,
            tint,
            1f,
            drawShadow: false
        );

        Vector2 size = Game1.smallFont.MeasureString(label);
        Utility.drawTextWithShadow(
            b,
            label,
            Game1.smallFont,
            new Vector2(btn.bounds.X + (btn.bounds.Width - size.X) / 2f, btn.bounds.Y + (btn.bounds.Height - size.Y) / 2f),
            Game1.textColor
        );
    }
}
