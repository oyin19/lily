using System;
using System.Collections.Generic;
using System.Linq;
using LilyYourFarmmatePlus.Core;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace LilyYourFarmmatePlus.Features.Diagnostics;

/// <summary>
/// Per-second cutscene & NPC telemetry debugger.
/// Logs active scene, current speaker & dialogue text, coordinates, stuck status,
/// and whether multiple NPC dialogues overlapped (keselak).
/// Toggle via SMAPI console command: lily_debug_cs
/// </summary>
public sealed class CutsceneTelemetryDebugger
{
    private readonly IMonitor _monitor;
    private readonly Dictionary<string, (Vector2 LastPos, int StuckSeconds)> _npcTracker = new(StringComparer.OrdinalIgnoreCase);
    private string _lastSpeakerName = "";

    public bool Enabled { get; private set; } = true;

    public CutsceneTelemetryDebugger(IMonitor monitor)
    {
        _monitor = monitor;
    }

    public void RegisterCommand(ICommandHelper commands)
    {
        commands.Add(
            "lily_debug_cs",
            "Toggle debugger telemetri cutscene per detik (scene, dialog, koordinat, status nyangkut & keselak).",
            (_, _) =>
            {
                Enabled = !Enabled;
                _npcTracker.Clear();
                _monitor.Log($"[CSDebug] Cutscene Telemetry Debugger {(Enabled ? "AKTIF" : "NONAKTIF")}.", LogLevel.Info);
            }
        );
    }

    public void LogOneSecondSnapshot(RomanceSaveData saveData)
    {
        if (!Enabled || !Context.IsWorldReady || Game1.player?.currentLocation == null)
            return;

        bool inCutscene = StoryTimeline.IsCutsceneRunning
            || CutsceneSequencer.IsBusy
            || Game1.eventUp
            || Game1.dialogueUp
            || Game1.activeClickableMenu is DialogueBox;

        if (!inCutscene)
        {
            _lastSpeakerName = "";
            return;
        }

        GameLocation loc = Game1.player.currentLocation;
        string sceneName = string.IsNullOrWhiteSpace(StoryTimeline.ActiveCutsceneName)
            ? $"Step:{StoryTimeline.GetCurrent(saveData)}"
            : StoryTimeline.ActiveCutsceneName;

        // 1. Inspect active speaker & dialogue text
        string speakerName = "-";
        string dialogueSnippet = "-";
        if (Game1.activeClickableMenu is DialogueBox db)
        {
            speakerName = db.characterDialogue?.speaker?.displayName
                ?? db.characterDialogue?.speaker?.Name
                ?? "Narasi/Sistem";
            string raw = db.getCurrentString() ?? "";
            raw = raw.Replace("\r", " ").Replace("\n", " ").Trim();
            dialogueSnippet = raw.Length > 75 ? raw[..72] + "..." : raw;
        }

        // 2. Detect dialogue overlap (keselak antar NPC)
        var speakingNpcs = loc.characters
            .Where(n => n != null && n.CurrentDialogue != null && n.CurrentDialogue.Count > 0)
            .Select(n => n.displayName ?? n.Name)
            .ToList();

        bool overlapped = speakingNpcs.Count > 1
            || (!string.IsNullOrEmpty(_lastSpeakerName)
                && speakerName != "-"
                && speakerName != _lastSpeakerName
                && speakingNpcs.Contains(_lastSpeakerName));

        _lastSpeakerName = speakerName == "-" ? "" : speakerName;
        string overlapTag = overlapped
            ? $"KESELAK! ({string.Join(", ", speakingNpcs)})"
            : "AMAN (tidak keselak)";

        // 3. Coordinates & stuck status for Player + key NPCs in current location
        string playerInfo = $"Player({Game1.player.TilePoint.X},{Game1.player.TilePoint.Y})";
        var actorSummaries = new List<string> { playerInfo };

        foreach (NPC npc in loc.characters)
        {
            if (npc == null)
                continue;

            bool isKeyActor = npc.Name == LilyFinder.CompanionNpcId
                || npc.Name is "Krobus" or "Marlon" or "Wizard" or "Henchman"
                || npc.controller != null
                || (npc.CurrentDialogue != null && npc.CurrentDialogue.Count > 0);

            if (!isKeyActor)
                continue;

            string key = $"{loc.Name}:{npc.Name}";
            int stuckSec = 0;
            if (_npcTracker.TryGetValue(key, out var prev))
            {
                if (npc.controller != null && Vector2.Distance(npc.Position, prev.LastPos) < 2f)
                    stuckSec = prev.StuckSeconds + 1;
            }
            _npcTracker[key] = (npc.Position, stuckSec);

            string moveState = stuckSec >= 2
                ? $"NYANGKUT({stuckSec}d)!"
                : npc.controller != null ? "Jalan" : "Diam";

            actorSummaries.Add($"{npc.displayName}({npc.TilePoint.X},{npc.TilePoint.Y}:{moveState})");
        }

        _monitor.Log(
            $"[CSDebug] Scene={sceneName} | Map={loc.Name} | Bicara={speakerName}: \"{dialogueSnippet}\" | {overlapTag} | Posisi: {string.Join(" | ", actorSummaries)}",
            overlapped ? LogLevel.Warn : LogLevel.Info
        );
    }
}
