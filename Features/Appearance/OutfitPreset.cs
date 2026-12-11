using Microsoft.Xna.Framework;

namespace LilyYourFarmmatePlus.Features.Appearance;

public enum CompanionOutfit
{
    Resting,
    Maid,
    Magician
}

public sealed class AppearanceProfile
{
    public int HairStyle { get; set; } = 18; // Cute bob hairstyle in Stardew Valley
    public Color HairColor { get; set; } = new(242, 201, 125); // Warm blonde
    public Color EyeColor { get; set; } = new(59, 111, 212);   // Clear blue
    public int SkinIndex { get; set; } = 0;                    // Fair skin
    public CompanionOutfit CurrentOutfit { get; set; } = CompanionOutfit.Resting;
}
