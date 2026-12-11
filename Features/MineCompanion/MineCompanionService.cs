using System;
using System.Collections.Generic;
using System.Linq;
using LilyYourFarmmatePlus.Core;
using LilyYourFarmmatePlus.Features.GuildBag;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Monsters;

namespace LilyYourFarmmatePlus.Features.MineCompanion;

/// <summary>
/// Autonomous dungeon explorer & combat companion for Mines / Skull Cavern / VolcanoDungeon:
/// - Explores the entire floor independently instead of tailing the player
/// - Uses Master's chosen Main Weapon (real DMG, DEF, CRIT, Speed, Knockback & weapon visual!)
/// - Activates ALL Ring effects in-game (Glow, Magnet, Ruby/Iridium ATK, Aquamarine/Jade Crit,
///   Emerald Speed, Topaz/Crabshell DEF, Vampire HP, Soul Sapper Stamina, Napalm Explosion,
///   Thorns Reflect, Slime Charmer Immunity, Phoenix Revive, Yoba Shield, Protection, Burglar, Hot Java, Warrior, Savage)
/// - Support Heal for Master (HP < 40%) AND Self-Heal for Lily (HP < 45%)
/// - Ultimate skill (Arcane Nova, 200s CD) when Master or Lily is cornered
/// - 10-second respawn right beside Master + Floor-10 safe-point camp (Cookout Kit & Tent)
/// </summary>
public sealed class MineCompanionService
{
    private readonly IModHelper _helper;
    private int _attackCooldownTicks;
    private int _mineSwingCooldownTicks;
    private int _lootScanCooldownTicks;
    private int _healCooldownTicks;
    private int _selfHealCooldownTicks;
    private int _ultiCooldownTicks;
    private int _damageInvulnTicks;
    private int _yobaShieldTicks;
    private int _warriorBuffTicks;
    private int _savageBuffTicks;
    private int _phoenixUsedDay = -1;
    private int _respawnTimerTicks;
    private int _lastCampFloor = -1;
    private int _repathTicks;
    private int _stuckMoveTicks;
    private Vector2 _lastCheckedPos;
    private string _activeMiningTargetLabel = "";
    private string _floorKey = "";
    private bool _hasExploreGoal;
    private bool _isExploring;
    private bool _announcedLadderOnFloor;
    private Point _exploreGoal;
    private readonly HashSet<Point> _visitedTiles = new();
    private readonly HashSet<Vector2> _skippedOreTiles = new();

    public bool IsRespawning => _respawnTimerTicks > 0;

    public MineCompanionService(IModHelper helper)
    {
        _helper = helper;
    }

    public string GetStatusLabel(NPC? lily)
    {
        if (IsRespawning)
        {
            int sec = Math.Max(1, (int)Math.Ceiling(_respawnTimerTicks / 60.0));
            return ModText.Pick($"Respawning ({sec}s)", $"Bangkit ({sec}d)");
        }

        if (!string.IsNullOrEmpty(_activeMiningTargetLabel))
            return ModText.Pick($"Mining: {_activeMiningTargetLabel}", $"Menambang: {_activeMiningTargetLabel}");

        if (lily?.currentLocation is MineShaft shaft)
        {
            string area = shaft.mineLevel > 120
                ? ModText.Pick($"Skull Cavern F{shaft.mineLevel - 120}", $"Skull Cavern Lt.{shaft.mineLevel - 120}")
                : ModText.Pick($"Mines F{shaft.mineLevel}", $"Tambang Lt.{shaft.mineLevel}");
            string verb = _isExploring
                ? ModText.Pick("Exploring", "Menjelajah")
                : ModText.Pick("Combat", "Bertarung");
            return $"{verb} - {area}";
        }

        if (lily?.currentLocation is VolcanoDungeon volcano)
        {
            string area = ModText.Pick($"Volcano F{volcano.level.Value}", $"Volcano Lt.{volcano.level.Value}");
            string verb = _isExploring
                ? ModText.Pick("Exploring", "Menjelajah")
                : ModText.Pick("Combat", "Bertarung");
            return $"{verb} - {area}";
        }

        return "";
    }

    public void Reset()
    {
        _attackCooldownTicks = 0;
        _mineSwingCooldownTicks = 0;
        _lootScanCooldownTicks = 0;
        _healCooldownTicks = 0;
        _selfHealCooldownTicks = 0;
        _ultiCooldownTicks = 0;
        _damageInvulnTicks = 0;
        _yobaShieldTicks = 0;
        _warriorBuffTicks = 0;
        _savageBuffTicks = 0;
        _phoenixUsedDay = -1;
        _respawnTimerTicks = 0;
        _lastCampFloor = -1;
        _repathTicks = 0;
        _stuckMoveTicks = 0;
        _lastCheckedPos = Vector2.Zero;
        _activeMiningTargetLabel = "";
        _floorKey = "";
        _hasExploreGoal = false;
        _isExploring = false;
        _announcedLadderOnFloor = false;
        _exploreGoal = Point.Zero;
        _visitedTiles.Clear();
        _skippedOreTiles.Clear();
    }

    public void Update(NPC? lily, bool isFollowing, string equippedRingId = "", string equippedWeaponId = "")
    {
        if (!Context.IsWorldReady || Game1.player == null || Game1.eventUp || Game1.activeClickableMenu != null)
            return;

        if (_attackCooldownTicks > 0) _attackCooldownTicks--;
        if (_mineSwingCooldownTicks > 0) _mineSwingCooldownTicks--;
        if (_lootScanCooldownTicks > 0) _lootScanCooldownTicks--;
        if (_healCooldownTicks > 0) _healCooldownTicks--;
        if (_selfHealCooldownTicks > 0) _selfHealCooldownTicks--;
        if (_ultiCooldownTicks > 0) _ultiCooldownTicks--;
        if (_damageInvulnTicks > 0) _damageInvulnTicks--;
        if (_yobaShieldTicks > 0) _yobaShieldTicks--;
        if (_warriorBuffTicks > 0) _warriorBuffTicks--;
        if (_savageBuffTicks > 0) _savageBuffTicks--;
        if (_repathTicks > 0) _repathTicks--;

        if (_respawnTimerTicks > 0)
        {
            _activeMiningTargetLabel = "";
            _respawnTimerTicks--;
            if (_respawnTimerTicks == 0 && lily != null)
                RespawnBesideMaster(lily);
            return;
        }

        if (lily != null && lily.IsInvisible)
            lily.IsInvisible = false;

        if (lily == null || !isFollowing)
        {
            _activeMiningTargetLabel = "";
            _isExploring = false;
            return;
        }

        GameLocation? loc = Game1.player.currentLocation;
        if (loc is not MineShaft && loc is not VolcanoDungeon)
        {
            _activeMiningTargetLabel = "";
            _isExploring = false;
            return;
        }

        if (lily.currentLocation != loc)
        {
            _activeMiningTargetLabel = "";
            _isExploring = false;
            return;
        }

        CompanionEquipmentStats.EquipmentSnapshot equip = CompanionEquipmentStats.Calculate(equippedWeaponId, equippedRingId);

        lily.farmerPassesThrough = true;
        lily.willDestroyObjectsUnderfoot = false;
        RememberFloor(loc);
        MarkVisited(lily.TilePoint);

        // 0. Auto-loot ore, gems, geodes, stone & monster drops around Lily into Guild Bag (Magnet Ring expands radius!)
        if (_lootScanCooldownTicks <= 0)
        {
            _lootScanCooldownTicks = 12;
            MineOreScanner.CollectNearbyMineDrops(loc, lily.Position, Game1.player, radiusTiles: equip.MagnetRadius);
        }

        // Stuck detection (ignore while swinging pickaxe or casting magic)
        bool tryingToMove = _mineSwingCooldownTicks <= 0 && !CompanionMagicAnimator.IsCasting && (lily.controller != null || _hasExploreGoal);
        if (tryingToMove && Vector2.Distance(lily.Position, _lastCheckedPos) < 0.4f)
            _stuckMoveTicks++;
        else
            _stuckMoveTicks = 0;
        _lastCheckedPos = lily.Position;

        if (_stuckMoveTicks >= 80)
        {
            lily.controller = null;
            lily.Halt();
            _hasExploreGoal = false;
            _stuckMoveTicks = 0;
            Point beside = MapTileHelper.FindSafeTileNear(loc, lily.TilePoint, 3);
            if (beside != lily.TilePoint)
            {
                lily.setTileLocation(new Vector2(beside.X, beside.Y));
                lily.Position = new Vector2(beside.X * Game1.tileSize, beside.Y * Game1.tileSize);
            }
            return;
        }

        // Floor-10 Safe Point Camp (Cookout Kit + Tent)
        if (loc is MineShaft mine && mine.mineLevel > 0 && mine.mineLevel % 10 == 0 && mine.mineLevel != _lastCampFloor)
        {
            _activeMiningTargetLabel = "";
            _lastCampFloor = mine.mineLevel;
            TriggerSafePointCamp(lily, mine);
            return;
        }

        // Gather live monsters on current floor
        List<Monster> monsters = loc.characters.OfType<Monster>().Where(m => m.Health > 0).ToList();

        // Priority 0: If Lily is boxed in by rocks/crates (3+ sides blocked or stuck), smash open a path!
        Vector2 rockGoalBias = _hasExploreGoal
            ? new Vector2(_exploreGoal.X * Game1.tileSize, _exploreGoal.Y * Game1.tileSize)
            : lily.Position + new Vector2(Game1.tileSize * 2, 0);
        MineOreScanner.OreTarget? blockingRock = MineOreScanner.FindBlockingRockIfSurrounded(
            loc,
            lily,
            rockGoalBias,
            isMovementBlocked: _stuckMoveTicks >= 16
        );
        if (blockingRock != null && _mineSwingCooldownTicks <= 0)
        {
            lily.controller = null;
            lily.Halt();
            lily.faceGeneralDirection(blockingRock.Tile * Game1.tileSize);
            CompanionHeldToolRenderer.ShowTool("(T)Pickaxe", 22, swing: true);
            MineOreScanner.MineOrCollectTarget(loc, blockingRock, Game1.player);
            NotifyIfLadderAppeared(lily, loc);
            _mineSwingCooldownTicks = 22;
            _stuckMoveTicks = 0;
            return;
        }

        // 1. Check if monsters hit Lily (with Slime Charmer, Yoba Shield, Defense, Thorns, Protection, Phoenix Ring!)
        if (_damageInvulnTicks <= 0 && _yobaShieldTicks <= 0)
        {
            foreach (Monster m in monsters)
            {
                if (Vector2.Distance(m.Position, lily.Position) <= Game1.tileSize * 1.15f)
                {
                    // Slime Charmer Ring: kebal total dari serangan Slime
                    if (equip.HasSlimeCharmer && (m is GreenSlime || m is BigSlime))
                        continue;

                    _damageInvulnTicks = equip.HasProtection ? 90 : 45;
                    int rawDmg = Math.Max(4, m.DamageToFarmer / 2);
                    int dmg = Math.Max(1, rawDmg - equip.Defense);

                    // Ring of Yoba: 25% peluang memicu perisai kebal 5 detik
                    if (equip.HasYoba && Game1.random.NextDouble() < 0.25)
                    {
                        _yobaShieldTicks = 300;
                        Game1.playSound("yoba");
                        LilyFinder.ShowBubble(lily, ModText.Pick("Yoba's Blessing protects me!", "Berkah Yoba melindungiku!"));
                        break;
                    }

                    CompanionVitalsService.DamageHealth(dmg);
                    lily.doEmote(Character.exclamationEmote);
                    if (Game1.currentLocation == loc)
                        Game1.playSound("hitEnemy");

                    // Thorns Ring: pantulkan damage ke monster penyerang
                    if (equip.HasThorns && m.Health > 0)
                    {
                        int thornsDmg = Math.Max(15, dmg * 2);
                        m.takeDamage(thornsDmg, 0, 0, isBomb: false, 0.0, Game1.player);
                        if (m.Health <= 0)
                            HandleMonsterKilled(lily, loc, m, equip);
                    }

                    if (CompanionVitalsService.IsDowned)
                    {
                        // Phoenix Ring: langsung bangkit 1x/hari dengan 50% HP!
                        if (equip.HasPhoenix && _phoenixUsedDay != Game1.Date.TotalDays)
                        {
                            _phoenixUsedDay = Game1.Date.TotalDays;
                            CompanionVitalsService.CurrentHealth = CompanionVitalsService.MaxHealth * 0.5f;
                            _damageInvulnTicks = 120;
                            Game1.playSound("fireball");
                            LilyFinder.ShowBubble(lily, ModText.Pick("Phoenix Ring revived me!", "Cincin Phoenix membangkitkanku!"));
                            CompanionHudRenderer.Notify(ModText.Pick(
                                $"{lily.displayName} revived with her Phoenix Ring!",
                                $"{lily.displayName} bangkit seketika berkat Phoenix Ring!"
                            ));
                            return;
                        }

                        StartDownedRespawn(lily);
                        return;
                    }
                    break;
                }
            }
        }

        // 2. Ultimate Skill (Arcane Nova, 200s CD) when Master OR Lily is cornered!
        bool masterCornered = IsMasterCornered(monsters);
        bool lilyCornered = IsLilyCornered(lily, monsters);
        if (_ultiCooldownTicks <= 0 && monsters.Count >= 2 && (masterCornered || lilyCornered))
        {
            CastUltimateSkill(lily, loc, monsters, savedMaster: masterCornered, equip);
            return;
        }

        // 3a. Support Heal for Master if HP < 40%
        if (_healCooldownTicks <= 0
            && Game1.player.health < Game1.player.maxHealth * 0.40f
            && CompanionVitalsService.CurrentStamina >= 15f)
        {
            CompanionVitalsService.ConsumeStamina(15f);
            Game1.player.health = Math.Min(Game1.player.maxHealth, Game1.player.health + 25);
            _healCooldownTicks = 1800;
            Game1.playSound("healSound");
            LilyFinder.ShowBubble(lily, ModText.Pick("Hang in there, Master! Healing you~", "Bertahan, Master! Aku sembuhkan lukamu~"));
            CompanionHudRenderer.Notify(ModText.Pick(
                $"{lily.displayName} healed Master (+25 HP)!",
                $"{lily.displayName} menyembuhkan Master (+25 HP)!"
            ));
        }

        // 3b. Self-Heal for Lily while exploring solo if her HP < 45%
        if (_selfHealCooldownTicks <= 0
            && CompanionVitalsService.CurrentHealth < CompanionVitalsService.MaxHealth * 0.45f
            && CompanionVitalsService.CurrentStamina >= 15f)
        {
            CompanionVitalsService.ConsumeStamina(15f);
            CompanionVitalsService.RestoreAmount(0f, 35f);
            _selfHealCooldownTicks = 1200;
            Game1.playSound("healSound");
            lily.doEmote(Character.happyEmote);
            LilyFinder.ShowBubble(lily, ModText.Pick("Patching myself up~", "Sembuhkan diri dulu~"));
        }

        // 4. Auto-Combat (Main Weapon + Ring Stats, Crit, Knockback, Speed!)
        if (_attackCooldownTicks <= 0 && CompanionVitalsService.CurrentStamina >= 8f)
        {
            Monster? target = monsters
                .Where(m => Vector2.Distance(m.Position, lily.Position) <= Game1.tileSize * 6.0f)
                .OrderBy(m => Vector2.Distance(m.Position, lily.Position))
                .FirstOrDefault();

            if (target != null)
            {
                int rolled = Game1.random.Next(equip.MinDamage, equip.MaxDamage + 1);
                if (_warriorBuffTicks > 0)
                    rolled = (int)Math.Round(rolled * 1.30f);

                bool isCrit = Game1.random.NextDouble() < equip.CritChance;
                int finalDamage = isCrit ? (int)Math.Round(rolled * equip.CritMultiplier) : rolled;

                // Hitung arah knockback menjauhi Lily
                Vector2 push = target.Position - lily.Position;
                if (push.LengthSquared() > 0.01f)
                    push.Normalize();
                int xVel = (int)Math.Round(push.X * equip.KnockbackPower * 6f);
                int yVel = (int)Math.Round(push.Y * equip.KnockbackPower * 6f);

                target.takeDamage(finalDamage, xVel, yVel, isBomb: false, 0.0, Game1.player);
                CompanionVitalsService.ConsumeCombatStamina(1);

                int cd = equip.AttackCooldownTicks;
                if (_savageBuffTicks > 0)
                    cd = Math.Max(18, cd - 10);
                _attackCooldownTicks = cd;

                if (isCrit && Game1.currentLocation == loc)
                {
                    Game1.playSound("crit");
                    loc.temporarySprites.Add(new TemporaryAnimatedSprite(
                        "TileSheets\\animations",
                        new Rectangle(0, 320, 64, 64),
                        45f,
                        8,
                        1,
                        target.Position,
                        flicker: false,
                        flipped: false,
                        1f,
                        0f,
                        Color.Gold,
                        1.15f,
                        0f,
                        0f,
                        0f
                    ));
                }

                if (target.Health <= 0)
                    HandleMonsterKilled(lily, loc, target, equip);

                _isExploring = false;
                _activeMiningTargetLabel = "";
                lily.controller = null;
                lily.Halt();
                lily.faceGeneralDirection(target.Position);

                string heldWeaponVisual = !string.IsNullOrWhiteSpace(equippedWeaponId)
                    ? equippedWeaponId
                    : "(T)ReturnScepter";
                CompanionHeldToolRenderer.ShowTool(heldWeaponVisual, 28, swing: true);
                CompanionMagicAnimator.TriggerMagicCast(_helper, lily, loc, target.Tile);
                Game1.playSound(!string.IsNullOrWhiteSpace(equippedWeaponId) ? "swordswipe" : "wand");
                return;
            }
        }

        // 5. Emergency assist ONLY if Master is genuinely cornered
        float distToMasterTiles = Vector2.Distance(lily.Tile, Game1.player.Tile);
        if (masterCornered && distToMasterTiles > 4.0f)
        {
            _isExploring = false;
            _activeMiningTargetLabel = "";
            WalkToward(lily, loc, Game1.player.TilePoint, 1400);
            return;
        }

        // 6. Active Monster Hunting: roam toward monsters anywhere within 18 tiles to clear rooms independently!
        if (CompanionVitalsService.CurrentStamina >= 8f)
        {
            Monster? huntTarget = monsters
                .OrderBy(m => Vector2.Distance(m.Position, lily.Position))
                .FirstOrDefault(m => Vector2.Distance(m.Position, lily.Position) <= Game1.tileSize * 18f);

            if (huntTarget != null)
            {
                _isExploring = false;
                _activeMiningTargetLabel = "";
                WalkToward(lily, loc, huntTarget.TilePoint, 1200);
                return;
            }
        }

        // 7. Autonomous Floor Exploration: mine ore/gem veins, smash crates, collect crystals/mushrooms, and roam unvisited rooms
        ExploreCurrentFloor(lily, loc);
    }

    private void HandleMonsterKilled(NPC lily, GameLocation loc, Monster slain, CompanionEquipmentStats.EquipmentSnapshot equip)
    {
        if (equip.HasVampire)
            CompanionVitalsService.RestoreAmount(0f, 8f);

        if (equip.HasSoulSapper)
            CompanionVitalsService.RestoreAmount(18f, 0f);

        if (equip.HasWarrior)
            _warriorBuffTicks = 300; // 5 detik ATK +30%

        if (equip.HasSavage)
            _savageBuffTicks = 240; // 4 detik attack speed lebih cepat

        // Napalm Ring: ledakan aman di lokasi monster mati (melukai monster lain & memecahkan batu sekitar)
        if (equip.HasNapalm)
            TriggerNapalmExplosion(loc, slain.Tile);

        // Burglar's Ring / Lucky Ring: bonus drop tambahan langsung ke Tas Lily
        if (equip.HasBurglar && Game1.random.NextDouble() < 0.45)
        {
            string[] bonusPool = { "(O)382", "(O)80", "(O)749", "(O)768", "(O)769" };
            Item bonus = ItemRegistry.Create(bonusPool[Game1.random.Next(bonusPool.Length)], 1);
            GuildBagService.AddItemToLilyBox(bonus);
        }

        // Hot Java Ring: peluang drop Coffee / Triple Shot Espresso ke Tas Lily
        if (equip.HasHotJava && Game1.random.NextDouble() < 0.25)
        {
            string coffeeId = Game1.random.NextDouble() < 0.20 ? "(O)253" : "(O)395";
            GuildBagService.AddItemToLilyBox(ItemRegistry.Create(coffeeId, 1));
        }

        if (loc is MineShaft clearShaft && clearShaft.mustKillAllMonstersToAdvance()
            && !clearShaft.ladderHasSpawned && !clearShaft.characters.OfType<Monster>().Any(m => m.Health > 0))
        {
            clearShaft.createLadderAt(slain.Tile);
            NotifyIfLadderAppeared(lily, loc);
        }
    }

    private static void TriggerNapalmExplosion(GameLocation loc, Vector2 centerTile)
    {
        if (Game1.currentLocation == loc)
            Game1.playSound("explosion");

        loc.temporarySprites.Add(new TemporaryAnimatedSprite(
            "TileSheets\\animations",
            new Rectangle(0, 640, 64, 64),
            50f,
            8,
            1,
            centerTile * Game1.tileSize,
            flicker: false,
            flipped: false,
            1f,
            0f,
            Color.OrangeRed,
            1.4f,
            0f,
            0f,
            0f
        ));

        // Pecahkan batu radius 2 tile di sekitar monster mati
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                Vector2 t = new(centerTile.X + dx, centerTile.Y + dy);
                if (loc.Objects.TryGetValue(t, out StardewValley.Object? obj) && obj != null && MineOreScanner.IsBreakableMineRock(obj))
                {
                    var target = new MineOreScanner.OreTarget(t, obj, obj.DisplayName ?? "Rock", IsFloorForage: false, Priority: 10);
                    MineOreScanner.MineOrCollectTarget(loc, target, Game1.player);
                }
            }
        }

        // Lukai monster lain dalam radius 2.5 tile
        Vector2 centerPx = centerTile * Game1.tileSize;
        foreach (Monster other in loc.characters.OfType<Monster>().Where(m => m.Health > 0).ToList())
        {
            if (Vector2.Distance(other.Position, centerPx) <= Game1.tileSize * 2.5f)
                other.takeDamage(25, 0, 0, isBomb: true, 0.0, Game1.player);
        }
    }

    private void RememberFloor(GameLocation loc)
    {
        string key = loc is MineShaft shaft
            ? $"mine:{shaft.mineLevel}:{loc.NameOrUniqueName}"
            : loc is VolcanoDungeon volcano
                ? $"volcano:{volcano.level.Value}:{loc.NameOrUniqueName}"
                : loc.NameOrUniqueName;

        if (key == _floorKey)
            return;

        _floorKey = key;
        _visitedTiles.Clear();
        _skippedOreTiles.Clear();
        _hasExploreGoal = false;
        _announcedLadderOnFloor = loc is MineShaft ms && ms.ladderHasSpawned;
        _activeMiningTargetLabel = "";
        _stuckMoveTicks = 0;
    }

    private void MarkVisited(Point tile)
    {
        for (int dx = -3; dx <= 3; dx++)
        {
            for (int dy = -3; dy <= 3; dy++)
                _visitedTiles.Add(new Point(tile.X + dx, tile.Y + dy));
        }
    }

    private void NotifyIfLadderAppeared(NPC lily, GameLocation loc)
    {
        if (_announcedLadderOnFloor || loc is not MineShaft shaft || !shaft.ladderHasSpawned)
            return;

        _announcedLadderOnFloor = true;
        lily.doEmote(Character.exclamationEmote);
        LilyFinder.ShowBubble(lily, ModText.Pick("Found the ladder down, Master~!", "Ketemu tangga turunnya, Master~!"));
    }

    private bool TryPickExploreGoal(GameLocation loc, Point from, Point masterTile, out Point goal)
    {
        goal = from;
        var layer = loc.Map?.GetLayer("Back");
        if (layer == null)
            return false;

        float bestScore = float.MinValue;
        bool found = false;

        for (int y = 2; y < layer.LayerHeight - 2; y += 2)
        {
            for (int x = 2; x < layer.LayerWidth - 2; x += 2)
            {
                Point candidate = new(x, y);
                if (_visitedTiles.Contains(candidate))
                    continue;
                if (!MapTileHelper.IsTileWalkable(loc, candidate))
                    continue;

                int distFromLily = Math.Abs(x - from.X) + Math.Abs(y - from.Y);
                if (distFromLily < 5 || distFromLily > 24)
                    continue;

                int distFromMaster = Math.Abs(x - masterTile.X) + Math.Abs(y - masterTile.Y);
                float score = (distFromMaster * 0.65f) - Math.Abs(distFromLily - 11) * 1.1f;
                if (score > bestScore)
                {
                    bestScore = score;
                    goal = candidate;
                    found = true;
                }
            }
        }

        if (!found)
        {
            int bestDist = int.MaxValue;
            for (int y = 2; y < layer.LayerHeight - 2; y += 2)
            {
                for (int x = 2; x < layer.LayerWidth - 2; x += 2)
                {
                    Point candidate = new(x, y);
                    if (_visitedTiles.Contains(candidate) || !MapTileHelper.IsTileWalkable(loc, candidate))
                        continue;

                    int d = Math.Abs(x - from.X) + Math.Abs(y - from.Y);
                    if (d >= 4 && d < bestDist)
                    {
                        bestDist = d;
                        goal = candidate;
                        found = true;
                    }
                }
            }
        }

        return found;
    }

    private void WalkToward(NPC lily, GameLocation loc, Point goal, int maxNodes)
    {
        if (lily.controller != null)
            return;

        if (_repathTicks > 0)
            return;

        _repathTicks = 20;
        if (!MapTileHelper.TryStartStrictPath(lily, loc, goal, 2, maxNodes))
            MovementHelper.TryStepToward(lily, new Vector2(goal.X, goal.Y) * Game1.tileSize, 3.5f);
    }

    private void ExploreCurrentFloor(NPC lily, GameLocation loc)
    {
        _isExploring = true;

        bool canMine = CompanionVitalsService.CurrentStamina >= 4f;
        MineOreScanner.OreTarget? ore = canMine
            ? MineOreScanner.ScanBestTarget(loc, lily.Position, lily.Position, maxRadiusTiles: 80f, ignoredTiles: _skippedOreTiles)
            : null;

        Point goalTile;
        if (ore != null)
        {
            _activeMiningTargetLabel = ore.DisplayLabel;
            _hasExploreGoal = false;

            if (Vector2.Distance(lily.Tile, ore.Tile) <= 1.65f)
            {
                lily.controller = null;
                lily.Halt();
                if (_mineSwingCooldownTicks <= 0)
                {
                    lily.faceGeneralDirection(ore.Tile * Game1.tileSize);
                    CompanionHeldToolRenderer.ShowTool("(T)Pickaxe", 24, swing: true);
                    MineOreScanner.MineOrCollectTarget(loc, ore, Game1.player);
                    NotifyIfLadderAppeared(lily, loc);
                    CompanionVitalsService.ConsumeStamina(2f);
                    _mineSwingCooldownTicks = 24;
                }
                return;
            }

            Point orePt = new((int)ore.Tile.X, (int)ore.Tile.Y);
            if (!MineOreScanner.TryFindAdjacentStandTile(loc, orePt, lily.TilePoint, out goalTile))
                goalTile = orePt;
        }
        else
        {
            _activeMiningTargetLabel = "";
            if (!_hasExploreGoal || _visitedTiles.Contains(_exploreGoal) || Vector2.Distance(lily.Tile, new Vector2(_exploreGoal.X, _exploreGoal.Y)) <= 2.2f)
            {
                Point masterTile = Game1.player?.TilePoint ?? lily.TilePoint;
                if (!TryPickExploreGoal(loc, lily.TilePoint, masterTile, out _exploreGoal))
                {
                    _visitedTiles.Clear();
                    _skippedOreTiles.Clear();
                    MarkVisited(lily.TilePoint);
                    if (!TryPickExploreGoal(loc, lily.TilePoint, masterTile, out _exploreGoal))
                    {
                        lily.controller = null;
                        return;
                    }
                }

                _hasExploreGoal = true;
                lily.controller = null;
            }

            goalTile = _exploreGoal;
        }

        if (lily.controller != null)
            return;

        if (_repathTicks > 0)
            return;

        _repathTicks = 22;
        if (MapTileHelper.TryStartStrictPath(lily, loc, goalTile, 2, 1800))
            return;

        if (canMine && _mineSwingCooldownTicks <= 0)
        {
            MineOreScanner.OreTarget? rock = MineOreScanner.FindRockToward(loc, lily.TilePoint, goalTile);
            if (rock != null && Game1.player != null)
            {
                lily.faceGeneralDirection(rock.Tile * Game1.tileSize);
                CompanionHeldToolRenderer.ShowTool("(T)Pickaxe", 22, swing: true);
                MineOreScanner.MineOrCollectTarget(loc, rock, Game1.player);
                NotifyIfLadderAppeared(lily, loc);
                CompanionVitalsService.ConsumeStamina(1.5f);
                _mineSwingCooldownTicks = 22;
                _stuckMoveTicks = 0;
                return;
            }
        }

        if (ore != null)
            _skippedOreTiles.Add(ore.Tile);

        _hasExploreGoal = false;
    }

    private static bool IsMasterCornered(List<Monster> monsters)
    {
        bool lowHp = Game1.player.health <= Game1.player.maxHealth * 0.30f;
        int closeMonsters = monsters.Count(m => Vector2.Distance(m.Position, Game1.player.Position) <= Game1.tileSize * 3.2f);
        return lowHp || closeMonsters >= 3;
    }

    private static bool IsLilyCornered(NPC lily, List<Monster> monsters)
    {
        bool lowHp = CompanionVitalsService.CurrentHealth <= CompanionVitalsService.MaxHealth * 0.30f;
        int closeMonsters = monsters.Count(m => Vector2.Distance(m.Position, lily.Position) <= Game1.tileSize * 3.2f);
        return (lowHp && closeMonsters >= 2) || closeMonsters >= 3;
    }

    private void CastUltimateSkill(NPC lily, GameLocation loc, List<Monster> monsters, bool savedMaster, CompanionEquipmentStats.EquipmentSnapshot equip)
    {
        _ultiCooldownTicks = 12000; // 200 seconds
        CompanionHeldToolRenderer.ShowTool("(T)ReturnScepter", 45, swing: false);
        Game1.playSound("thunder");
        Game1.playSound("explosion");
        Game1.flashAlpha = 0.85f;

        Vector2 lastKilledTile = lily.Tile;
        foreach (Monster m in monsters)
        {
            if (m.Health > 0)
            {
                lastKilledTile = m.Tile;
                loc.temporarySprites.Add(new TemporaryAnimatedSprite(
                    "TileSheets\\animations",
                    new Rectangle(0, 1024, 64, 64),
                    50f,
                    8,
                    1,
                    m.Position,
                    flicker: false,
                    flipped: false,
                    1f,
                    0f,
                    Color.MediumPurple,
                    1.3f,
                    0f,
                    0f,
                    0f
                ));
                m.takeDamage(99999, 0, 0, isBomb: true, 0.0, Game1.player);
                if (m.Health <= 0)
                    HandleMonsterKilled(lily, loc, m, equip);
            }
        }

        if (loc is MineShaft clearShaft && clearShaft.mustKillAllMonstersToAdvance()
            && !clearShaft.ladderHasSpawned && !clearShaft.characters.OfType<Monster>().Any(m => m.Health > 0))
        {
            clearShaft.createLadderAt(lastKilledTile);
            NotifyIfLadderAppeared(lily, loc);
        }

        LilyFinder.ShowBubble(lily, ModText.Pick("Stay back! Arcane Nova!!", "Menjauh! Arcane Nova!!"));
        CompanionHudRenderer.Notify(savedMaster
            ? ModText.Pick($"{lily.displayName} unleashed her Ultimate to save Master!", $"{lily.displayName} mengeluarkan Skill Ulti menyelamatkan Master!")
            : ModText.Pick($"{lily.displayName} cleared the room with Arcane Nova!", $"{lily.displayName} menyapu bersih ruangan dengan Arcane Nova!"));
    }

    private void StartDownedRespawn(NPC lily)
    {
        _respawnTimerTicks = 600; // 10 seconds
        lily.IsInvisible = true;
        lily.controller = null;
        lily.Halt();
        CompanionHudRenderer.Notify(ModText.Pick(
            $"{lily.displayName} fell in battle! Returning in 10s...",
            $"{lily.displayName} tumbang! Kembali dalam 10 detik..."
        ));
    }

    private static void RespawnBesideMaster(NPC lily)
    {
        CompanionVitalsService.RespawnAtHalf();
        lily.IsInvisible = false;
        if (Game1.player?.currentLocation != null)
        {
            Point safe = MapTileHelper.FindSafeTileNear(Game1.player.currentLocation, Game1.player.TilePoint, 2);
            Game1.warpCharacter(lily, Game1.player.currentLocation, new Vector2(safe.X, safe.Y));
            lily.Position = new Vector2(safe.X * Game1.tileSize, safe.Y * Game1.tileSize);
        }

        lily.doEmote(Character.heartEmote);
        Game1.playSound("wand");
        LilyFinder.ShowBubble(lily, ModText.Pick("I'm back for you, Master!", "Aku kembali untuk Master!"));
        CompanionHudRenderer.Notify(ModText.Pick(
            $"{lily.displayName} recovered and rejoined Master!",
            $"{lily.displayName} bangkit kembali di sisi Master!"
        ));
    }

    private static void TriggerSafePointCamp(NPC lily, MineShaft mine)
    {
        Game1.playSound("fireball");
        CompanionVitalsService.RestoreAmount(180f, 35f);
        LilyFinder.ShowBubble(lily, ModText.Pick(
            $"Floor {mine.mineLevel} safe point! Let's rest and eat~",
            $"Titik aman Lantai {mine.mineLevel}! Ayo istirahat & makan~"
        ));

        Response[] choices =
        {
            new("rest", ModText.Pick("Rest in Tent (Restore HP & Stamina)", "Istirahat di Tenda (Pulihkan HP & Stamina)")),
            new("continue", ModText.Pick("Keep exploring", "Lanjut menjelajah"))
        };

        mine.createQuestionDialogue(
            ModText.Pick(
                $"{lily.displayName} set up a Cookout Kit & Tent on Floor {mine.mineLevel}. Rest for a moment?",
                $"{lily.displayName} memasang Cookout Kit & Tenda di Lantai {mine.mineLevel}. Istirahat sebentar?"
            ),
            choices,
            (_, ans) =>
            {
                if (ans == "rest" && Game1.player != null)
                {
                    Game1.player.health = Game1.player.maxHealth;
                    Game1.player.Stamina = Game1.player.MaxStamina;
                    CompanionVitalsService.RestoreAmount(500f, 100f);
                    Game1.playSound("healSound");
                    CompanionHudRenderer.Notify(ModText.Pick(
                        "Fully rested at Lily's camp!",
                        "Pulih penuh di perkemahan Lily!"
                    ));
                }
            }
        );
    }
}
