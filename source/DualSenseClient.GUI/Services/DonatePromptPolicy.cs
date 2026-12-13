using System;

namespace DualSenseClient.GUI.Services;

/// <summary>
/// Decides whether the support (donate) dialog should be shown automatically.
/// Kept free of clock reads so the gating stays unit-testable.
/// </summary>
internal static class DonatePromptPolicy
{
    /// <summary>
    /// Days that must pass between automatic donate prompts.
    /// </summary>
    internal const int IntervalDays = 7;

    /// <summary>
    /// Whether the support dialog is due to be shown automatically today.
    /// A stamp in the future (clock skew) is never due.
    /// </summary>
    /// <param name="enabled">Whether the weekly automatic prompt is enabled.</param>
    /// <param name="lastShown">The calendar day the dialog was last shown automatically, or default when never shown.</param>
    /// <param name="today">Today's calendar day.</param>
    /// <returns><c>true</c> when enabled, shown before, and at least <see cref="IntervalDays"/> days have passed.</returns>
    internal static bool IsDue(bool enabled, DateOnly lastShown, DateOnly today) =>
        enabled
        && lastShown != default
        && today.DayNumber - lastShown.DayNumber >= IntervalDays;

    /// <summary>
    /// Decides what the startup check should do about the weekly support prompt.
    /// Ordering is pinned: a what's-new deferral or a disabled prompt defers
    /// without stamping; a never-shown prompt silent-stamps (starting the
    /// weekly clock) even while tray-hidden; a due prompt while tray-hidden
    /// defers unstamped so the week is not consumed by an unseen dialog.
    /// </summary>
    /// <param name="deferred">Whether another automatic popup already consumed this launch.</param>
    /// <param name="enabled">Whether the weekly automatic prompt is enabled.</param>
    /// <param name="lastShown">The calendar day the dialog was last shown automatically, or default when never shown.</param>
    /// <param name="today">Today's calendar day.</param>
    /// <param name="trayHidden">
    /// Whether the window will be (or already is) hidden in the tray. Callers
    /// must use the startup-tray setting prediction, not only current
    /// visibility: at startup the hide handler runs after this check.
    /// </param>
    /// <returns>The action the startup check should take.</returns>
    internal static DonatePromptAction Decide(bool deferred, bool enabled, DateOnly lastShown, DateOnly today, bool trayHidden)
    {
        if (deferred || !enabled)
        {
            return DonatePromptAction.Defer;
        }

        if (lastShown == default)
        {
            return DonatePromptAction.SilentStamp;
        }

        if (trayHidden)
        {
            return DonatePromptAction.Defer;
        }

        return IsDue(enabled, lastShown, today) ? DonatePromptAction.Show : DonatePromptAction.Defer;
    }
}

/// <summary>
/// What the startup check should do about the weekly support prompt.
/// </summary>
internal enum DonatePromptAction
{
    /// <summary>Do nothing this launch; the last-shown stamp stays unchanged.</summary>
    Defer,

    /// <summary>Record today's date silently (first run) without showing the dialog.</summary>
    SilentStamp,

    /// <summary>Record today's date, then show the dialog.</summary>
    Show
}