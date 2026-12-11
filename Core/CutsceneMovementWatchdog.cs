using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StardewValley;

namespace LilyYourFarmmatePlus.Core;

/// <summary>
/// Watches cutscene NPC PathFindController walks so blocked or stuck NPCs
/// snap to a safe target tile and fire their arrival callback instead of hanging the scene.
/// </summary>
public static class CutsceneMovementWatchdog
{
    private sealed class Entry
    {
        public NPC Npc { get; }
        public GameLocation Loc { get; }
        public Point Target { get; }
        public Action OnArrive { get; }
        public int TimeoutTicks { get; }
        public int Elapsed { get; set; }
        public int StuckTicks { get; set; }
        public Vector2 LastPos { get; set; }
        public bool Done { get; set; }

        public Entry(NPC npc, GameLocation loc, Point target, Action onArrive, int timeoutTicks)
        {
            Npc = npc;
            Loc = loc;
            Target = target;
            OnArrive = onArrive;
            TimeoutTicks = Math.Max(60, timeoutTicks);
            LastPos = npc.Position;
        }
    }

    private static readonly List<Entry> Entries = new();

    public static Action Register(NPC npc, GameLocation loc, Point target, Action onArrive, int timeoutTicks = 600)
    {
        Entries.RemoveAll(e => ReferenceEquals(e.Npc, npc));
        var entry = new Entry(npc, loc, target, onArrive, timeoutTicks);
        Entries.Add(entry);

        return () =>
        {
            if (entry.Done)
                return;

            entry.Done = true;
            entry.OnArrive();
        };
    }

    public static void Clear()
    {
        Entries.Clear();
    }

    public static void Tick()
    {
        if (Entries.Count == 0)
            return;

        for (int i = 0; i < Entries.Count; i++)
        {
            Entry entry = Entries[i];
            if (entry.Done)
                continue;

            try
            {
                entry.Elapsed++;

                if (Vector2.Distance(entry.Npc.Position, entry.LastPos) < 0.5f)
                {
                    entry.StuckTicks++;
                }
                else
                {
                    entry.StuckTicks = 0;
                    entry.LastPos = entry.Npc.Position;
                }

                bool wrongLocation = entry.Npc.currentLocation != entry.Loc;
                bool timedOut = entry.StuckTicks > 90 || entry.Elapsed > entry.TimeoutTicks || (entry.Npc.controller == null && entry.Elapsed > 10);

                if (wrongLocation || timedOut)
                {
                    entry.Npc.controller = null;
                    if (!wrongLocation)
                    {
                        Point safe = MapTileHelper.FindSafeTileNear(entry.Loc, entry.Target);
                        entry.Npc.Position = new Vector2(safe.X * Game1.tileSize, safe.Y * Game1.tileSize);
                    }

                    entry.Done = true;
                    entry.OnArrive();
                }
            }
            catch
            {
                entry.Done = true;
            }
        }

        Entries.RemoveAll(e => e.Done);
    }
}
