using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Menus;

namespace LilyYourFarmmatePlus.Core;

public static class LilyFinder
{
    public const string CompanionNpcId = "SealedMagicianCompanion";

    public static NPC? FindLily()
    {
        if (Game1.currentLocation != null)
        {
            foreach (NPC npc in Game1.currentLocation.characters)
            {
                if (IsLily(npc))
                    return npc;
            }
        }

        NPC? byId = Game1.getCharacterFromName(CompanionNpcId);
        if (byId != null)
            return byId;

        foreach (GameLocation location in Game1.locations)
        {
            foreach (NPC npc in location.characters)
            {
                if (IsLily(npc))
                    return npc;
            }
        }

        return null;
    }

    public static bool IsLily(NPC? npc)
    {
        if (npc == null || string.IsNullOrWhiteSpace(npc.Name))
            return false;

        return npc.Name.Equals(CompanionNpcId, StringComparison.OrdinalIgnoreCase);
    }

    public static int GetHearts(NPC lily)
    {
        if (Game1.player == null)
            return 0;

        if (Game1.player.friendshipData.TryGetValue(lily.Name, out Friendship? friendship))
            return friendship.Points / 250;

        return 0;
    }

    public static void AddFriendshipPoints(NPC lily, int points)
    {
        if (Game1.player == null || points <= 0)
            return;

        if (!Game1.player.friendshipData.ContainsKey(lily.Name))
            Game1.player.friendshipData.Add(lily.Name, new Friendship(0));

        Game1.player.changeFriendship(points, lily);
    }

    public static float DistanceTilesToPlayer(NPC lily)
    {
        if (Game1.player == null || lily.currentLocation != Game1.player.currentLocation)
            return float.MaxValue;

        return Vector2.Distance(lily.Position, Game1.player.Position) / Game1.tileSize;
    }

    public static void Say(NPC lily, string text)
    {
        lily.CurrentDialogue.Push(new Dialogue(lily, null, DialoguePaginator.Paginate(text)));
        CutsceneSequencer.TrackSpeaker(lily);
        Game1.drawDialogue(lily);
        if (Game1.activeClickableMenu != null)
            CutsceneSequencer.TrackMenu(Game1.activeClickableMenu);
    }

    public static void ShowBubble(NPC lily, string text)
    {
        string wrapped = Game1.parseText(text, Game1.smallFont, 220);
        lily.showTextAboveHead(wrapped);
    }
}
