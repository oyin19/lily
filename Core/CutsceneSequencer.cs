using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace LilyYourFarmmatePlus.Core;

/// <summary>
/// Strict Speaker + Menu Locked Cutscene Sequencer:
/// Locks immediately on speaker.CurrentDialogue.Count > 0 (same frame, zero race condition!),
/// plus Game1.dialogueUp, active menus, vanilla events, and black fades.
/// </summary>
public static class CutsceneSequencer
{
    private static readonly Queue<(int DelayTicks, Action Step)> Steps = new();
    private static NPC? _trackedSpeaker;
    private static IClickableMenu? _trackedMenu;
    private static int _waitTicks;

    public static bool IsBusy => Steps.Count > 0 || _trackedMenu != null || (_trackedSpeaker != null && _trackedSpeaker.CurrentDialogue.Count > 0);

    public static void Clear()
    {
        Steps.Clear();
        _trackedSpeaker = null;
        _trackedMenu = null;
        _waitTicks = 0;
    }

    public static void TrackSpeaker(NPC speaker)
    {
        _trackedSpeaker = speaker;
        _waitTicks = 0;
    }

    public static void TrackMenu(IClickableMenu menu)
    {
        _trackedMenu = menu;
        _waitTicks = 0;
    }

    public static void Enqueue(Action nextStep, int delayTicks = 30)
    {
        Steps.Enqueue((Math.Max(6, delayTicks), nextStep));
        _waitTicks = 0;
    }

    public static void OnUpdateTicked()
    {
        if (!Context.IsWorldReady)
            return;

        if (_trackedMenu != null && Game1.activeClickableMenu != _trackedMenu)
            _trackedMenu = null;

        if (_trackedSpeaker != null && !Game1.dialogueUp && Game1.activeClickableMenu == null)
        {
            _trackedSpeaker.CurrentDialogue?.Clear();
            _trackedSpeaker = null;
        }

        if (Steps.Count == 0)
        {
            if (StoryTimeline.IsCutsceneRunning && !Game1.eventUp && !Game1.dialogueUp && Game1.activeClickableMenu == null && !Game1.fadeToBlack)
                Game1.freezeControls = false;
            return;
        }

        // Hard lock while tracked speaker still has unread dialogue OR any dialogue/menu/event/fade is open!
        if ((_trackedSpeaker != null && _trackedSpeaker.CurrentDialogue.Count > 0)
            || _trackedMenu != null
            || Game1.eventUp
            || Game1.CurrentEvent != null
            || Game1.dialogueUp
            || Game1.activeClickableMenu != null
            || Game1.fadeToBlack
            || Game1.fadeToBlackAlpha > 0.05f)
        {
            _waitTicks = 0;
            return;
        }

        _waitTicks++;
        (int requiredDelay, _) = Steps.Peek();
        if (_waitTicks < requiredDelay)
            return;

        (_, Action run) = Steps.Dequeue();
        _waitTicks = 0;
        run();
    }
}