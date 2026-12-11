using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using StardewValley;

namespace LilyYourFarmmatePlus.Core;

/// <summary>
/// Splits long NPC dialogue lines into vanilla #$b# pages so text never overflows
/// and closes the dialogue box prematurely.
/// </summary>
public static class DialoguePaginator
{
    private static readonly Regex TrailingEmotionRegex = new(@"(\$[a-z0-9]+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex MultiSpaceRegex = new(@"\s+", RegexOptions.Compiled);

    public static string Paginate(string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        try
        {
            int width = Math.Clamp(Math.Min(1200, Game1.uiViewport.Width - 64) - 460, 420, 680);
            string[] rawSegments = text.Split("#$b#", StringSplitOptions.None);
            var allPages = new List<string>();

            foreach (string rawSeg in rawSegments)
            {
                string seg = rawSeg;
                string emotionSuffix = string.Empty;

                Match m = TrailingEmotionRegex.Match(seg);
                if (m.Success)
                {
                    emotionSuffix = m.Groups[1].Value;
                    seg = seg.Substring(0, m.Index).TrimEnd();
                }

                // Normalize irregular whitespace/newlines into clean single spaces before wrapping
                seg = MultiSpaceRegex.Replace(seg, " ").Trim();

                string wrapped = Game1.parseText(seg, Game1.dialogueFont, width);
                string[] lines = wrapped.Split('\n', StringSplitOptions.RemoveEmptyEntries);

                if (lines.Length == 0)
                {
                    allPages.Add(string.IsNullOrEmpty(emotionSuffix) ? seg : $"{seg}{emotionSuffix}");
                    continue;
                }

                for (int i = 0; i < lines.Length; i += 3)
                {
                    int count = Math.Min(3, lines.Length - i);
                    var pageWords = new List<string>(count);
                    for (int j = 0; j < count; j++)
                    {
                        string trimmed = lines[i + j].Trim();
                        if (!string.IsNullOrEmpty(trimmed))
                            pageWords.Add(trimmed);
                    }

                    string page = MultiSpaceRegex.Replace(string.Join(" ", pageWords), " ").Trim();
                    bool isLastPageOfSegment = i + count >= lines.Length;
                    if (isLastPageOfSegment && !string.IsNullOrEmpty(emotionSuffix))
                        page = string.IsNullOrEmpty(page) ? emotionSuffix : $"{page}{emotionSuffix}";

                    allPages.Add(page);
                }
            }

            return string.Join("#$b#", allPages);
        }
        catch
        {
            return text;
        }
    }
}
