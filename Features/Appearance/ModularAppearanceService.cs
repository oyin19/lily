using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;

namespace LilyYourFarmmatePlus.Features.Appearance;

public sealed class ModularAppearanceService
{
    private readonly AppearanceProfile _profile = new();
    private Farmer? _visualFarmer;
    private Vector2 _lastNpcPos;
    private int _walkAnimTick;

    public AppearanceProfile Profile => _profile;
    public Farmer VisualFarmer { get { EnsureVisualFarmer(); return _visualFarmer!; } }

    public static readonly (string Name, Color Color)[] HairColors =
    {
        ("Blonde", new Color(242, 201, 125)),
        ("Chestnut", new Color(110, 64, 37)),
        ("Midnight", new Color(36, 36, 48)),
        ("Sakura", new Color(242, 165, 195)),
        ("Silver", new Color(230, 234, 242)),
        ("Sky Blue", new Color(110, 178, 235))
    };

    public static readonly (string Name, Color Color)[] EyeColors =
    {
        ("Blue", new Color(59, 111, 212)),
        ("Emerald", new Color(58, 168, 110)),
        ("Amber", new Color(176, 110, 52)),
        ("Violet", new Color(138, 86, 196)),
        ("Crimson", new Color(196, 56, 72))
    };

    public void LoadFromSaveData(RomanceSaveData data)
    {
        _profile.HairStyle = Math.Clamp(data.HairStyle, 0, 73);
        _profile.HairColor = HairColors[Math.Clamp(data.HairColorIndex, 0, HairColors.Length - 1)].Color;
        _profile.EyeColor = EyeColors[Math.Clamp(data.EyeColorIndex, 0, EyeColors.Length - 1)].Color;
        _profile.CurrentOutfit = (CompanionOutfit)Math.Clamp(data.OutfitIndex, 0, 2);

        EnsureVisualFarmer();
        _visualFarmer!.changeHairStyle(_profile.HairStyle);
        _visualFarmer.changeHairColor(_profile.HairColor);
        _visualFarmer.changeEyeColor(_profile.EyeColor);
        ApplyOutfit(_profile.CurrentOutfit);
    }

    public void EnsureVisualFarmer()
    {
        if (_visualFarmer != null)
            return;

        _visualFarmer = new Farmer(
            new FarmerSprite("Characters\\Farmer\\farmer_girl_base"),
            Vector2.Zero,
            2,
            "CompanionVisual",
            new List<Item>(),
            isMale: false
        );

        _visualFarmer.changeGender(false);
        _visualFarmer.changeSkinColor(_profile.SkinIndex, force: true);
        _visualFarmer.changeHairStyle(_profile.HairStyle);
        _visualFarmer.changeHairColor(_profile.HairColor);
        _visualFarmer.changeEyeColor(_profile.EyeColor);

        ApplyOutfit(_profile.CurrentOutfit);
    }

    public void SetHairStyle(int hairStyleId)
    {
        _profile.HairStyle = Math.Max(0, hairStyleId);
        EnsureVisualFarmer();
        _visualFarmer!.changeHairStyle(_profile.HairStyle);
    }

    public void ApplyOutfit(CompanionOutfit outfit)
    {
        _profile.CurrentOutfit = outfit;
        EnsureVisualFarmer();

        Clothing shirt;
        Clothing pants;

        switch (outfit)
        {
            case CompanionOutfit.Maid:
                shirt = new Clothing("1001"); // Classic white shirt
                shirt.clothesColor.Value = new Color(245, 245, 250);
                pants = new Clothing("15");   // Pleated Skirt
                pants.clothesColor.Value = new Color(36, 36, 46); // Crisp black maid skirt
                break;

            case CompanionOutfit.Magician:
                shirt = new Clothing("1001");
                shirt.clothesColor.Value = new Color(46, 68, 128); // Royal navy mage tunic
                pants = new Clothing("15");   // Pleated Skirt
                pants.clothesColor.Value = new Color(230, 215, 185); // Cream-gold mage trim
                break;

            default: // Resting
                shirt = new Clothing("1001");
                shirt.clothesColor.Value = new Color(250, 242, 224); // Cozy cream nightshirt
                pants = new Clothing("15");   // Skirt
                pants.clothesColor.Value = new Color(216, 194, 165); // Soft warm beige
                break;
        }

        _visualFarmer!.shirtItem.Value = shirt;
        _visualFarmer.pantsItem.Value = pants;
        _visualFarmer.FarmerRenderer.MarkSpriteDirty();
    }

    public void SyncOutfitFromStoryStage(int storyStage, bool inMines)
    {
        CompanionOutfit desired = inMines
            ? CompanionOutfit.Magician
            : storyStage >= 4
                ? CompanionOutfit.Maid
                : CompanionOutfit.Resting;

        if (_profile.CurrentOutfit != desired)
            ApplyOutfit(desired);
    }

    public void OnRenderedWorld(SpriteBatch spriteBatch, RomanceSaveData saveData)
    {
        if (!Context.IsWorldReady || Game1.currentLocation == null)
            return;

        NPC? npc = LilyFinder.FindLily();
        if (npc == null || npc.currentLocation != Game1.currentLocation)
            return;

        // Hide the underlying PNG sprite so only our razor-sharp FarmerRenderer draws
        npc.IsInvisible = true;

        EnsureVisualFarmer();
        Farmer f = _visualFarmer!;

        bool isMoving = Vector2.DistanceSquared(npc.Position, _lastNpcPos) > 0.25f;
        _lastNpcPos = npc.Position;

        f.Position = npc.Position;
        f.FacingDirection = npc.FacingDirection;

        int baseFrame = npc.FacingDirection switch
        {
            0 => 12, // Up
            1 => 6,  // Right
            2 => 0,  // Down
            3 => 6,  // Left (flipped)
            _ => 0
        };

        int frameOffset = 0;
        if (isMoving)
        {
            _walkAnimTick++;
            int step = (_walkAnimTick / 8) % 4;
            frameOffset = step switch
            {
                1 => 1,
                3 => 2,
                _ => 0
            };
        }
        else
        {
            _walkAnimTick = 0;
        }

        int frame = baseFrame + frameOffset;
        bool flip = npc.FacingDirection == 3;
        Rectangle sourceRect = new(frame % 6 * 16, frame / 6 * 32, 16, 32);

        Vector2 screenPos = Game1.GlobalToLocal(Game1.viewport, npc.Position + new Vector2(0, -64));
        float layerDepth = Math.Max(0f, (npc.StandingPixel.Y + 2) / 10000f);

        f.FarmerRenderer.draw(
            spriteBatch,
            new FarmerSprite.AnimationFrame(frame, 0, false, flip),
            frame,
            sourceRect,
            screenPos,
            Vector2.Zero,
            layerDepth,
            npc.FacingDirection,
            Color.White,
            0f,
            1f,
            f
        );
    }
}
