using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework;
using StardewValley;

namespace LilyYourFarmmatePlus.Core;

/// <summary>
/// Builds and runs Stardew Valley's native Event engine (GameLocation.startEvent) dynamically
/// using runtime-resolved safe coordinates so cutscenes are 100% compatible with both
/// Vanilla and Stardew Valley Expanded (SVE), never overlap dialogue, pause game time,
/// lock player movement cleanly, and support the native Skip button.
/// </summary>
public static class NativeEventRunner
{
    public static bool RunDialogueEvent(
        GameLocation loc,
        string music,
        Point farmerTile,
        int farmerFacing,
        IEnumerable<(string ActorName, Point Tile, int Facing)> actors,
        IEnumerable<(string ActorName, string Text)> lines,
        Action? onFinished = null)
    {
        if (loc == null || Game1.player == null || Game1.eventUp)
            return false;

        // Verify all actors exist as valid villagers in SDV's Event actor table;
        // if any actor (e.g. Marlon on some setups) is missing, run safe sequential dialogue instead of crashing/stalling the Event.
        foreach (var (actorName, _, _) in actors)
        {
            if (Game1.getCharacterFromName(actorName) == null)
            {
                var lineList = new List<(string ActorName, string Text)>(lines);
                void RunNext(int idx)
                {
                    if (idx >= lineList.Count)
                    {
                        onFinished?.Invoke();
                        return;
                    }
                    string text = DialoguePaginator.Paginate(lineList[idx].Text);
                    Game1.drawObjectDialogue($"{lineList[idx].ActorName}: {text}");
                    Game1.afterDialogues = () => DelayedAction.functionAfterDelay(() => RunNext(idx + 1), 1);
                }
                RunNext(0);
                return true;
            }
        }

        Point safeFarmer = MapTileHelper.FindSafeTileNear(loc, farmerTile, 4);
        var actorHeader = new StringBuilder();
        actorHeader.Append($"farmer {safeFarmer.X} {safeFarmer.Y} {farmerFacing}");

        foreach (var (actorName, tile, facing) in actors)
        {
            Point safeActor = MapTileHelper.FindSafeTileNear(loc, tile, 4);
            if (safeActor == safeFarmer)
                safeActor = MapTileHelper.FindSafeTileNear(loc, new Point(safeFarmer.X + 1, safeFarmer.Y), 4);
            actorHeader.Append($" {actorName} {safeActor.X} {safeActor.Y} {facing}");
        }

        var script = new StringBuilder();
        script.Append($"{(string.IsNullOrWhiteSpace(music) ? "none" : music)}/");
        script.Append($"{safeFarmer.X} {safeFarmer.Y}/");
        script.Append($"{actorHeader}/");
        script.Append("skippable/pause 350/");

        foreach (var (actorName, rawText) in lines)
        {
            string paginated = DialoguePaginator.Paginate(rawText)
                .Replace("\"", "'")
                .Replace("/", " ");
            script.Append($"speak {actorName} \"{paginated}\"/pause 200/");
        }

        script.Append("end");

        Event ev = new(script.ToString());
        if (onFinished != null)
            ev.onEventFinished += onFinished;

        loc.startEvent(ev);
        return true;
    }
}
