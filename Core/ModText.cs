using System;
using StardewValley;

namespace LilyYourFarmmatePlus.Core;

/// <summary>
/// Lightweight language helper that automatically matches Stardew Valley's active language
/// (English by default, Indonesian when an Indonesian locale is active).
/// </summary>
public static class ModText
{
    public static bool IsIndonesian
    {
        get
        {
            string code = LocalizedContentManager.CurrentLanguageCode.ToString();
            string custom = LocalizedContentManager.CurrentModLanguage?.LanguageCode ?? "";
            return code.StartsWith("id", StringComparison.OrdinalIgnoreCase)
                || custom.StartsWith("id", StringComparison.OrdinalIgnoreCase);
        }
    }

    public static string Pick(string en, string id) => IsIndonesian ? id : en;
}
