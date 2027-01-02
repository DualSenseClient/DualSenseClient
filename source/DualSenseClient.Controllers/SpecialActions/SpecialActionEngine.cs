using DualSenseClient.Controllers.DualSense.Enum;
using DualSenseClient.Controllers.DualSense.Events;
using DualSenseClient.Controllers.DualSense.Input;
using DualSenseClient.Controllers.DualSense.Lightbar;
using DualSenseClient.Controllers.DualSense.Output;
using DualSenseClient.Controllers.Devices;
using DualSenseClient.Hid;
using DualSenseClient.Logging;
using DualSenseClient.Settings;
using DualSenseClient.Settings.Sections;

namespace DualSenseClient.Controllers.SpecialActions;

/// <summary>
/// Provides the action that was executed when a special action fires.
/// </summary>
public sealed class SpecialActionExecutedEventArgs : EventArgs
{
    /// <summary>
    /// The action that was executed.
    /// </summary>
    public SpecialAction Action { get; }

    /// <summary>
    /// Creates a new event args instance.
    /// </summary>
    /// <param name="action">The action that was executed.</param>
    public SpecialActionExecutedEventArgs(SpecialAction action)
    {
        Action = action;
    }
}

/// <summary>
/// Provides the battery notification raised when a show-battery-level effect with
/// notifications enabled fires.
/// </summary>
public sealed class SpecialActionBatteryNotificationShownEventArgs : EventArgs
{
    /// <summary>
    /// The id of the action that fired.
    /// </summary>
    public Guid ActionId { get; }

    /// <summary>
    /// The controller the action fired on.
    /// </summary>
    public DualSenseDevice Device { get; }

    /// <summary>
    /// The battery percentage to display.
    /// </summary>
    public int Percentage { get; }

    /// <summary>
    /// Whether the popup should stay open until
    /// <see cref="SpecialActionEngine.BatteryNotificationDismissed"/> fires: true while
    /// the action is held (apply-while-held), false otherwise (the popup auto-closes).
    /// </summary>
    public bool Sticky { get; }

    /// <summary>
    /// The action's show duration in milliseconds (<see cref="SpecialAction.DurationMs"/>):
    /// the popup stays visible for this long when not sticky, or <c>0</c> to use the
    /// application notification duration.
    /// </summary>
    public int DurationMs { get; }

    /// <summary>
    /// Creates a new event args instance.
    /// </summary>
    /// <param name="actionId">The id of the action that fired.</param>
    /// <param name="device">The controller the action fired on.</param>
    /// <param name="percentage">The battery percentage to display.</param>
    /// <param name="sticky">Whether the popup should stay open until dismissed.</param>
    /// <param name="durationMs">The action's show duration in milliseconds, or 0 for default.</param>
    public SpecialActionBatteryNotificationShownEventArgs(Guid actionId, DualSenseDevice device, int percentage, bool sticky, int durationMs)
    {
        ActionId = actionId;
        Device = device;
        Percentage = percentage;
        Sticky = sticky;
        DurationMs = durationMs;
    }
}

/// <summary>
/// Provides the dismissal of a sticky battery notification when its action ends
/// (trigger released, duration elapsed, configuration changed, or detached).
/// </summary>
public sealed class SpecialActionBatteryNotificationDismissedEventArgs : EventArgs
{
    /// <summary>
    /// The id of the action that ended.
    /// </summary>
    public Guid ActionId { get; }

    /// <summary>
    /// The controller the action fired on.
    /// </summary>
    public DualSenseDevice Device { get; }

    /// <summary>
    /// Creates a new event args instance.
    /// </summary>
    /// <param name="actionId">The id of the action that ended.</param>
    /// <param name="device">The controller the action fired on.</param>
    public SpecialActionBatteryNotificationDismissedEventArgs(Guid actionId, DualSenseDevice device)
    {
        ActionId = actionId;
        Device = device;
    }
}

/// <summary>
/// The controller output fields held by the active light actions of a
/// <see cref="SpecialActionEngine"/>. Each field is non-<c>null</c> while at least one
/// active action holds it, and carries the value of the most recently fired such action.
/// The emulation output forwarding path merges this over the game's output state, so the
/// game cannot overwrite an active action's output. Add a new nullable property here
/// (and fill it in the engine's effect execution) whenever a new effect type interacts
/// with the controller's output state.
/// </summary>
public readonly struct OutputStateOverride
{
    /// <summary>
    /// The lightbar color held by the most recently fired active light action, or
    /// <c>null</c> while no active action holds a color.
    /// </summary>
    public (byte Red, byte Green, byte Blue)? LightbarColor { get; init; }

    /// <summary>
    /// The player LED mask held by the most recently fired active light action, or
    /// <c>null</c> while no active action holds a mask.
    /// </summary>
    public byte? PlayerLeds { get; init; }
}

/// <summary>
/// Watches a controller's button and touchpad events and executes special actions when the
/// user holds an exact button combination or performs a single-finger touchpad swipe (see
/// <see cref="SpecialAction.TouchpadGesture"/>): a button action fires once the moment the
/// held set equals the combination (extra buttons held prevent it from firing), and a
/// gesture action fires once the finger has traveled far enough across the touchpad. Both
/// re-arm only after their trigger is released.
/// </summary>
/// <remarks>
/// <para>
/// An action can declare a hold duration (<see cref="SpecialAction.HoldTimeMs"/>): the exact
/// combination must then be held continuously, or the swipe finger stay down, for that long
/// before the action fires, and interrupting it (pressing an extra button, releasing a
/// combination button, or lifting the finger) resets the timer. Light actions can also be
/// marked <see cref="SpecialAction.ApplyWhileHeld"/>: they are applied while the trigger is
/// held and the controller reverts to its bound profile (see <see cref="ProfileProvider"/>)
/// once a combination button is released or the swipe finger is lifted. Alternatively they
/// can carry a duration (<see cref="SpecialAction.DurationMs"/>): they stay applied for that
/// long and the controller then reverts to its bound profile automatically, whether or not
/// the trigger is still held. While a light action is active, its output fields (lightbar
/// color, player LEDs) override the output state forwarded from a virtual controller (see
/// <see cref="OutputStateOverride"/>), so the game cannot overwrite the action's output.
/// Sound actions play an audio file through the controller speaker (see
/// <see cref="SoundPlayerFactory"/>); marked
/// <see cref="SpecialAction.ApplyWhileHeld"/>, the sound plays while the trigger is held
/// and stops on release.
/// </para>
/// <para>
/// Only actions enabled for the attached controller (see
/// <see cref="SpecialAction.EnabledControllers"/>) are evaluated. The configuration is
/// provided as a plain list via <see cref="UpdateActions"/> so the engine stays decoupled
/// from persistence; callers re-supply it whenever the settings change.
/// </para>
/// <para>
/// Button events fire on the controller's read-loop thread, while the hold-duration timer
/// runs on a thread-pool thread; all matching state is guarded by a lock.
/// </para>
/// </remarks>
public sealed class SpecialActionEngine : IDisposable
{
    /// <summary>
    /// How often the hold-duration timer checks for expired holds.
    /// </summary>
    private static readonly TimeSpan HoldCheckInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Upper bound for a hold duration.
    /// </summary>
    public const int MaxHoldTimeMs = 10000;

    /// <summary>
    /// Upper bound for how long a light effect stays applied before the profile is restored.
    /// </summary>
    public const int MaxDurationMs = 60000;

    /// <summary>
    /// Minimum horizontal or vertical distance (in touchpad pixels, out of 1920x1080) a
    /// finger must travel before the movement counts as a swipe.
    /// </summary>
    private const int MinSwipeDistance = 120;

    /// <summary>
    /// Logger instance.
    /// </summary>
    private static readonly DualSenseClientLogger _log = DualSenseClientLogger.For("SpecialActions");

    /// <summary>
    /// Guards all mutable matching state: button events come from the device's read-loop
    /// thread, while <see cref="_timer"/> ticks on a thread-pool thread.
    /// </summary>
    private readonly Lock _lock = new Lock();

    /// <summary>
    /// Checks pending holds on the thread pool; fires actions whose hold duration elapsed.
    /// </summary>
    private readonly Timer _timer;

    /// <summary>
    /// The controller currently being watched, or <c>null</c> when detached.
    /// </summary>
    private DualSenseDevice? _device;

    /// <summary>
    /// Identifier of the attached controller used to filter enabled actions.
    /// </summary>
    private string? _controllerId;

    /// <summary>
    /// The actions to evaluate.
    /// </summary>
    private IReadOnlyList<SpecialAction> _actions = [];

    /// <summary>
    /// The buttons currently held on the attached controller.
    /// </summary>
    private readonly HashSet<ButtonType> _held = new HashSet<ButtonType>();

    /// <summary>
    /// Start position of the current single-finger touch, used to measure the swipe distance
    /// and direction. Reset when the finger lifts or a second finger is detected.
    /// </summary>
    private (ushort X, ushort Y)? _touchStart;

    /// <summary>
    /// The gesture (see <see cref="TouchpadGestures"/>) committed by the current touch, or
    /// <c>null</c> while no finger is down or it has not crossed the swipe threshold yet.
    /// </summary>
    private string? _lastGesture;

    /// <summary>
    /// Whether touchpad-triggered actions (swipes and combinations containing
    /// <see cref="ButtonType.TouchPad"/>) are evaluated. Defaults to <c>true</c>; the
    /// touchpad mouse feature suspends them while it owns the controller's touchpad.
    /// </summary>
    private bool _touchpadActionsEnabled = true;

    /// <summary>
    /// Whether the TouchPad button was already held when touchpad actions were re-enabled.
    /// Such a press must not fire until it is released and pressed again, because it began
    /// while the touchpad belonged to the mouse feature.
    /// </summary>
    private bool _staleTouchpadPress;

    /// <summary>
    /// Actions that have already fired for the current hold, re-armed on release.
    /// </summary>
    private readonly HashSet<Guid> _fired = new HashSet<Guid>();

    /// <summary>
    /// Actions whose hold duration has not elapsed yet, keyed by action id and mapped to
    /// their fire deadline.
    /// </summary>
    private readonly Dictionary<Guid, DateTime> _pending = new Dictionary<Guid, DateTime>();

    /// <summary>
    /// While-held light actions that are currently applied (waiting for a release to revert).
    /// </summary>
    private readonly HashSet<Guid> _sustainedActive = new HashSet<Guid>();

    /// <summary>
    /// Sticky battery notifications currently shown, keyed by action id and mapped to
    /// the controller they fired on. Dismissed when the action ends.
    /// </summary>
    private readonly Dictionary<Guid, DualSenseDevice> _batteryNotifications = new Dictionary<Guid, DualSenseDevice>();

    /// <summary>
    /// Timed light actions that are currently applied, keyed by action id and mapped to
    /// their restore deadline (after which the bound profile is re-applied).
    /// </summary>
    private readonly Dictionary<Guid, DateTime> _timedActive = new Dictionary<Guid, DateTime>();

    /// <summary>
    /// Output fields held by active light actions, keyed by action id and mapped to the
    /// applied fields and the fire sequence (the most recently fired action wins per field).
    /// </summary>
    private readonly Dictionary<Guid, (OutputStateOverride Applied, long Sequence)> _outputOverrides =
        new Dictionary<Guid, (OutputStateOverride Applied, long Sequence)>();

    /// <summary>
    /// Monotonic counter ordering light action fires, so the most recent fire wins when
    /// several active light actions overlap.
    /// </summary>
    private long _overrideSequence;

    /// <summary>
    /// The lightbar color held by the most recently fired active light action, encoded
    /// as <c>0xRRGGBB</c>, or a negative value while no active action holds a color.
    /// Written under <see cref="_lock"/>; read lock-free by the emulation output path.
    /// </summary>
    private volatile int _lightbarOverrideCode = -1;

    /// <summary>
    /// The player LED mask held by the most recently fired active light action, or a
    /// negative value while no active action holds a mask. Written under
    /// <see cref="_lock"/>; read lock-free by the emulation output path.
    /// </summary>
    private volatile int _playerLedOverrideCode = -1;

    /// <summary>
    /// The player used by <see cref="SpecialActionTypes.PlaySound"/> actions, created lazily
    /// from <see cref="SoundPlayerFactory"/> on the first sound trigger and released on
    /// detach.
    /// </summary>
    private ISpecialActionSoundPlayer? _soundPlayer;

    /// <summary>
    /// Raised after an action has been executed.
    /// </summary>
    public event EventHandler<SpecialActionExecutedEventArgs>? ActionExecuted;

    /// <summary>
    /// Raised when a show-battery-level effect with notifications enabled fires.
    /// </summary>
    public event EventHandler<SpecialActionBatteryNotificationShownEventArgs>? BatteryNotificationShown;

    /// <summary>
    /// Raised when a sticky battery notification's action ends.
    /// </summary>
    public event EventHandler<SpecialActionBatteryNotificationDismissedEventArgs>? BatteryNotificationDismissed;

    /// <summary>
    /// Resolves the profile to revert to when a while-held light action ends. When this is
    /// <c>null</c>, or returns <c>null</c>, the lights keep whatever the action set.
    /// </summary>
    public Func<DualSenseDevice, Profile?>? ProfileProvider { get; set; }

    /// <summary>
    /// Creates the player used by <see cref="SpecialActionTypes.PlaySound"/> actions for the
    /// attached controller. When <c>null</c>, sound actions log a warning and do nothing.
    /// </summary>
    public Func<DualSenseDevice, ISpecialActionSoundPlayer>? SoundPlayerFactory { get; set; }

    /// <summary>
    /// Gets or sets whether touchpad-triggered actions are evaluated: swipe gestures
    /// (see <see cref="SpecialAction.TouchpadGesture"/>) and button combinations containing
    /// <see cref="ButtonType.TouchPad"/>. Defaults to <c>true</c>. Setting it to <c>false</c>
    /// releases any touchpad-triggered sustained effect and cancels a pending swipe hold; a
    /// TouchPad press (or touch) already in progress when it is set back to <c>true</c> does
    /// not fire until it is released and started again.
    /// </summary>
    public bool TouchpadActionsEnabled
    {
        get
        {
            lock (_lock)
            {
                return _touchpadActionsEnabled;
            }
        }
        set
        {
            lock (_lock)
            {
                if (_touchpadActionsEnabled == value)
                {
                    return;
                }

                _touchpadActionsEnabled = value;
                if (!value)
                {
                    _touchStart = null;
                    _lastGesture = null;
                    _staleTouchpadPress = false;
                    foreach (SpecialAction action in _actions)
                    {
                        if (IsTouchpadOwned(action))
                        {
                            ReleaseOutputs(action);
                        }
                    }
                }
                else
                {
                    // A TouchPad press held through the suspension belongs to the mouse
                    // feature; latch it so it cannot fire until released and pressed again.
                    _staleTouchpadPress = _held.Contains(ButtonType.TouchPad);
                }
            }
        }
    }

    /// <summary>
    /// The controller output fields held by the active light actions
    /// (<see cref="SpecialActionTypes.SetLightbarColor"/>, <see cref="SpecialActionTypes.SetPlayerLeds"/>
    /// and <see cref="SpecialActionTypes.ShowBatteryLevel"/>; each field is <c>null</c>
    /// while no active action holds it). The emulation output forwarding path merges
    /// this over the game's output state, so the game cannot overwrite an active
    /// action's output for as long as the action stays active.
    /// </summary>
    public OutputStateOverride OutputOverride
    {
        get
        {
            int color = _lightbarOverrideCode;
            int leds = _playerLedOverrideCode;
            return new OutputStateOverride
            {
                LightbarColor = color < 0 ? null : ((byte)(color >> 16), (byte)(color >> 8), (byte)color),
                PlayerLeds = leds < 0 ? null : (byte)leds
            };
        }
    }

    /// <summary>
    /// Creates a new engine instance and starts its hold-duration timer.
    /// </summary>
    public SpecialActionEngine()
    {
        _timer = new Timer(_ => CheckPendingHolds(), null, HoldCheckInterval, HoldCheckInterval);
    }

    /// <summary>
    /// Attaches the engine to a controller: subscribes to its button events and evaluates
    /// the configured actions. Detaches any previously attached controller first.
    /// </summary>
    /// <param name="device">The controller to watch.</param>
    public void Attach(DualSenseDevice device)
    {
        lock (_lock)
        {
            DetachCore();

            _device = device;
            _controllerId = SpecialActionService.GetControllerId(device.Key);
            _held.Clear();
            _fired.Clear();
            _pending.Clear();
            _sustainedActive.Clear();
            _timedActive.Clear();
            _outputOverrides.Clear();
            _lightbarOverrideCode = -1;
            _playerLedOverrideCode = -1;
            _touchStart = null;
            _lastGesture = null;
            _staleTouchpadPress = false;

            device.ButtonPressed += OnButtonPressed;
            device.ButtonReleased += OnButtonReleased;
            device.TouchpadChanged += OnTouchpadChanged;
            _log.Debug($"Special actions attached to {device.Info.ProductName} (controller id: {_controllerId ?? "unknown"})");
        }
    }

    /// <summary>
    /// Detaches the engine from the current controller and resets its matching state.
    /// </summary>
    public void Detach()
    {
        lock (_lock)
        {
            DetachCore();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _timer.Dispose();
        Detach();
    }

    /// <summary>
    /// Replaces the action configuration. Called on startup and whenever the settings change.
    /// </summary>
    /// <param name="actions">The actions to evaluate for the attached controller.</param>
    public void UpdateActions(IReadOnlyList<SpecialAction> actions)
    {
        lock (_lock)
        {
            // A config change is a deliberate user action: re-evaluate holds from scratch.
            // The sustained set is checked against the previous configuration, since the
            // new list is what will be evaluated next.
            bool hadSustainedSound = _sustainedActive.Count > 0
                                     && _actions.Any(a => _sustainedActive.Contains(a.Id)
                                                          && a.Effects.Any(e => e.Enabled
                                                                                && e.Type == SpecialActionTypes.PlaySound));
            // Snapshot the list: the caller passes the live settings collection, which the
            // UI thread keeps mutating (create/delete/import). Evaluating a stale snapshot
            // is safe and prevents a modified-during-enumeration exception on the read-loop
            // thread (which would kill the controller's input loop).
            _actions = (actions ?? []).ToList();
            _pending.Clear();
            _fired.Clear();
            _touchStart = null;
            _lastGesture = null;
            _outputOverrides.Clear();
            RecomputeOutputOverride();
            if (_sustainedActive.Count > 0)
            {
                foreach (Guid id in _sustainedActive.ToList())
                {
                    EndBatteryNotification(id);
                }

                _sustainedActive.Clear();
                RestoreBaseState();
                if (hadSustainedSound)
                {
                    StopSound();
                }
            }

            if (_timedActive.Count > 0)
            {
                foreach (Guid id in _timedActive.Keys.ToList())
                {
                    EndBatteryNotification(id);
                }

                _timedActive.Clear();
                RestoreBaseState();
            }
        }
    }

    /// <summary>
    /// Tracks a newly pressed button and evaluates the combinations.
    /// </summary>
    private void OnButtonPressed(object? sender, ButtonEventArgs e)
    {
        lock (_lock)
        {
            _held.Add(e.Button);
            EvaluateCombos();
        }
    }

    /// <summary>
    /// Tracks a released button and evaluates the combinations (a release can complete an
    /// exact combination that was previously overfull, and re-arms broken combinations).
    /// </summary>
    private void OnButtonReleased(object? sender, ButtonEventArgs e)
    {
        lock (_lock)
        {
            _held.Remove(e.Button);
            if (e.Button == ButtonType.TouchPad)
            {
                // The stale press that began during suspension is over: the next press is
                // a fresh trigger.
                _staleTouchpadPress = false;
            }

            EvaluateCombos();
        }
    }

    /// <summary>
    /// Tracks the touchpad's first touch point and detects single-finger swipes: the touch
    /// start is recorded on finger-down, and the swipe is committed once the finger has
    /// traveled at least <see cref="MinSwipeDistance"/> pixels in one direction. A second
    /// finger cancels tracking (not a single-finger swipe), and lifting the finger releases
    /// the gesture, which re-arms gesture actions and reverts while-held effects.
    /// </summary>
    private void OnTouchpadChanged(object? sender, TouchpadEventArgs e)
    {
        lock (_lock)
        {
            if (!_touchpadActionsEnabled)
            {
                // The touchpad belongs to the mouse feature: drop any gesture tracking so
                // a finger already down cannot complete a swipe once suspension lifts.
                _touchStart = null;
                _lastGesture = null;
                return;
            }

            TouchPoint touch = e.CurrentState.Touch1;
            bool isActive = touch.IsActive;

            if (!isActive)
            {
                // The finger lifted: the gesture (if any) is over.
                _touchStart = null;
                _lastGesture = null;
                EvaluateCombos();
                return;
            }

            // A second finger is down: not a single-finger swipe, cancel tracking.
            if (e.CurrentState.Touch2.IsActive)
            {
                _touchStart = null;
                _lastGesture = null;
                return;
            }

            if (!e.PreviousState.Touch1.IsActive)
            {
                // Fresh touch: a swipe is measured from this position.
                _touchStart = (touch.X, touch.Y);
                _lastGesture = null;
                return;
            }

            if (_lastGesture is not null || _touchStart is null)
            {
                // Already committed, or tracking was cancelled mid-touch.
                return;
            }

            // Movement: commit the swipe once the finger travels far enough, using the
            // dominant axis for the direction.
            int dx = touch.X - _touchStart.Value.X;
            int dy = touch.Y - _touchStart.Value.Y;
            if (Math.Abs(dx) < MinSwipeDistance && Math.Abs(dy) < MinSwipeDistance)
            {
                return;
            }

            _lastGesture = Math.Abs(dx) > Math.Abs(dy)
                ? dx < 0 ? TouchpadGestures.SwipeLeft : TouchpadGestures.SwipeRight
                : dy < 0
                    ? TouchpadGestures.SwipeUp
                    : TouchpadGestures.SwipeDown;
            EvaluateCombos();
        }
    }

    /// <summary>
    /// Evaluates every action against the current held set and touchpad gesture:
    /// schedules or fires it when its trigger is active (the held set exactly equals the
    /// combination, or the committed swipe matches), and re-arms it when the trigger is
    /// released (a combination button released, or the finger lifted; extra held buttons
    /// neither re-arm nor fire). Any deviation from the exact trigger cancels a pending
    /// hold, so a fresh exact trigger restarts the hold duration.
    /// </summary>
    private void EvaluateCombos()
    {
        if (_device is null)
        {
            return;
        }

        // Read the private field: every caller already holds the lock. Touchpad-owned
        // actions are skipped while suspended (and while a TouchPad press that began
        // during suspension is still held); other combinations keep working.
        bool touchpadActionsAllowed = _touchpadActionsEnabled && !_staleTouchpadPress;

        foreach (SpecialAction action in _actions)
        {
            if (!SpecialActionService.IsEnabledFor(action, _controllerId))
            {
                continue;
            }

            if (!touchpadActionsAllowed && IsTouchpadOwned(action))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(action.TouchpadGesture))
            {
                EvaluateGestureAction(action);
                continue;
            }

            HashSet<ButtonType>? combo = TryParseCombo(action);
            if (combo is null)
            {
                continue;
            }

            if (_held.SetEquals(combo))
            {
                if (_fired.Contains(action.Id) || _sustainedActive.Contains(action.Id))
                {
                    continue;
                }

                int holdMs = Math.Clamp(action.HoldTimeMs, 0, MaxHoldTimeMs);
                if (holdMs > 0)
                {
                    // (Re)start the hold timer; repeated events keep the existing deadline.
                    _pending[action.Id] = DateTime.UtcNow.AddMilliseconds(holdMs);
                }
                else
                {
                    Fire(action);
                }
            }
            else
            {
                // Not the exact combination: the hold is interrupted, if any.
                _pending.Remove(action.Id);

                if (!_held.IsSupersetOf(combo))
                {
                    // A combination button was released: re-arm the action and release
                    // its while-held outputs.
                    ReleaseOutputs(action);
                }
            }
        }
    }

    /// <summary>
    /// Evaluates a gesture action against the touchpad state: fires (or schedules) it once
    /// its swipe is committed, and re-arms it when the finger lifts. Releasing the touch
    /// behaves like releasing a combination button: a pending hold is cancelled and a
    /// while-held effect reverts to the bound profile.
    /// </summary>
    private void EvaluateGestureAction(SpecialAction action)
    {
        if (IsGestureActive(action))
        {
            if (_fired.Contains(action.Id) || _sustainedActive.Contains(action.Id))
            {
                return;
            }

            int holdMs = Math.Clamp(action.HoldTimeMs, 0, MaxHoldTimeMs);
            if (holdMs > 0)
            {
                // The finger is still down; the gesture stays committed until release.
                _pending[action.Id] = DateTime.UtcNow.AddMilliseconds(holdMs);
            }
            else
            {
                Fire(action);
            }
        }
        else
        {
            // No committed gesture: a pending hold is moot and the action is re-armed
            // (the swipe's release already happened), reverting while-held effects.
            ReleaseOutputs(action);
        }
    }

    /// <summary>
    /// Whether the action is triggered through the touchpad: a swipe gesture or a button
    /// combination containing <see cref="ButtonType.TouchPad"/>. Such actions are suspended
    /// while the touchpad mouse owns the controller's touchpad.
    /// </summary>
    private static bool IsTouchpadOwned(SpecialAction action) =>
        !string.IsNullOrEmpty(action.TouchpadGesture)
        || (action.Buttons?.Any(name => string.Equals(name, nameof(ButtonType.TouchPad), StringComparison.OrdinalIgnoreCase)) ?? false);

    /// <summary>
    /// Releases an action's trigger state as if its trigger had been released: cancels a
    /// pending hold, re-arms it, and ends a while-held effect (output override, battery
    /// notification, sound, and the restored base light state). Callers must hold
    /// <see cref="_lock"/>.
    /// </summary>
    /// <param name="action">The action to release.</param>
    private void ReleaseOutputs(SpecialAction action)
    {
        _pending.Remove(action.Id);
        _fired.Remove(action.Id);
        if (_sustainedActive.Remove(action.Id))
        {
            EndOutputOverride(action.Id);
            EndBatteryNotification(action.Id);
            if (action.Effects.Any(e => e.Enabled && e.Type == SpecialActionTypes.PlaySound))
            {
                StopSound();
            }

            if (action.Effects.Any(e => e.Enabled
                                        && e.Type is SpecialActionTypes.SetLightbarColor
                                            or SpecialActionTypes.SetPlayerLeds
                                            or SpecialActionTypes.ShowBatteryLevel))
            {
                RestoreBaseState();
            }
        }
    }

    /// <summary>
    /// Whether the action's gesture is currently committed on the touchpad (a single finger
    /// is down and has crossed the swipe threshold in the matching direction).
    /// </summary>
    private bool IsGestureActive(SpecialAction action) =>
        _lastGesture is not null
        && string.Equals(_lastGesture, action.TouchpadGesture, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Fires actions whose hold deadline has passed while the exact combination is still
    /// held, and restores the bound profile for timed light actions whose duration elapsed.
    /// Called by the timer on the thread pool.
    /// </summary>
    private void CheckPendingHolds()
    {
        lock (_lock)
        {
            if (_device is null || (_pending.Count == 0 && _timedActive.Count == 0))
            {
                return;
            }

            DateTime now = DateTime.UtcNow;
            foreach (Guid id in _pending.Keys.ToList())
            {
                if (now < _pending[id])
                {
                    continue;
                }

                _pending.Remove(id);

                SpecialAction? action = _actions.FirstOrDefault(a => a.Id == id);
                if (action is null)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(action.TouchpadGesture))
                {
                    if (!IsGestureActive(action))
                    {
                        // The finger lifted before the deadline.
                        continue;
                    }
                }
                else
                {
                    HashSet<ButtonType>? combo = TryParseCombo(action);
                    if (combo is null || !_held.SetEquals(combo))
                    {
                        // The combination was broken before the deadline.
                        continue;
                    }
                }

                Fire(action);
            }

            // Timed light actions: restore the bound profile once their duration elapsed.
            foreach (Guid id in _timedActive.Keys.ToList())
            {
                if (now >= _timedActive[id])
                {
                    _timedActive.Remove(id);
                    EndOutputOverride(id);
                    EndBatteryNotification(id);
                    RestoreBaseState();
                }
            }
        }
    }

    /// <summary>
    /// Parses an action's button names into a set, or <c>null</c> when the combination is
    /// empty or contains an unknown button name (skipped like a disabled action).
    /// </summary>
    private static HashSet<ButtonType>? TryParseCombo(SpecialAction action)
    {
        if (action.Buttons is null || action.Buttons.Count == 0)
        {
            return null;
        }

        HashSet<ButtonType> combo = new HashSet<ButtonType>();
        foreach (string name in action.Buttons)
        {
            if (!Enum.TryParse(name, true, out ButtonType button))
            {
                return null;
            }

            combo.Add(button);
        }

        return combo;
    }

    /// <summary>
    /// Executes the action on the attached controller.
    /// </summary>
    private void Fire(SpecialAction action)
    {
        if (_device is null)
        {
            return;
        }

        _log.Info($"Executing special action '{action.Name}' ({action.Effects.Count} effect(s))");

        try
        {
            // Snapshot the effects: the UI thread keeps mutating the action's list (effect
            // toggles), so evaluating a copy prevents a modified-during-enumeration
            // exception while the combination is held.
            SpecialActionEffect[] effects = action.Effects.ToArray();

            // Skip actions with no usable effects: nothing to execute and no point
            // marking them, so a later edit can fire the next hold immediately.
            if (!effects.Any(e => e.Enabled && IsKnownEffectType(e.Type)))
            {
                _log.Warning($"Special action '{action.Name}' has no usable effects");
                return;
            }

            // The hold state is per action, not per effect: the whole set of effects is
            // one-shot, applied while held, or applied for a duration together.
            if (action.ApplyWhileHeld && effects.Any(e => e.Enabled && IsSustainedEffect(e.Type)))
            {
                _sustainedActive.Add(action.Id);
            }
            else
            {
                _fired.Add(action.Id);

                int durationMs = Math.Clamp(action.DurationMs, 0, MaxDurationMs);
                if (durationMs > 0 && effects.Any(e => e.Enabled && IsTimedEffect(e.Type)))
                {
                    // A repeated fire (re-hold) restarts the duration.
                    _timedActive[action.Id] = DateTime.UtcNow.AddMilliseconds(durationMs);
                }
            }

            OutputStateOverride applied = default;
            bool lightbarTaken = effects.Any(e => e.Enabled && e.Type == SpecialActionTypes.SetLightbarColor);
            bool playerLedsTaken = effects.Any(e => e.Enabled && e.Type == SpecialActionTypes.SetPlayerLeds);
            foreach (SpecialActionEffect effect in effects)
            {
                if (effect.Enabled)
                {
                    applied = Combine(applied, ExecuteEffect(action.Id, effect, lightbarTaken, playerLedsTaken));
                }
            }

            if (applied.LightbarColor is not null || applied.PlayerLeds is not null)
            {
                if (_sustainedActive.Contains(action.Id) || _timedActive.ContainsKey(action.Id))
                {
                    // While the action stays active, its output fields override the
                    // forwarded output (the most recent fire wins per field).
                    _outputOverrides[action.Id] = (applied, ++_overrideSequence);
                    RecomputeOutputOverride();
                }
                else if (_device is not null)
                {
                    // A one-shot light action is visible immediately but does not hold
                    // the channel, so the next game or effect frame can take it back.
                    _device.Lighting.Submit(LightingOwner.SpecialAction, new LightingSnapshot(
                        applied.LightbarColor,
                        applied.PlayerLeds is { } leds ? (PlayerLedMask)leds : null));

                    try
                    {
                        _device.Lighting.Commit();
                    }
                    catch (HidException ex)
                    {
                        _log.Error($"Failed to apply lighting for special action '{action.Name}'", ex);
                    }

                    _device.Lighting.Clear(LightingOwner.SpecialAction);
                }
            }

            ActionExecuted?.Invoke(this, new SpecialActionExecutedEventArgs(action));
        }
        catch (Exception ex)
        {
            _log.Error($"Special action '{action.Name}' failed", ex);
        }
    }

    /// <summary>
    /// Whether an effect type can be executed at all.
    /// </summary>
    private static bool IsKnownEffectType(string type) =>
        type is SpecialActionTypes.Disconnect
            or SpecialActionTypes.SetLightbarColor
            or SpecialActionTypes.SetPlayerLeds
            or SpecialActionTypes.PlaySound
            or SpecialActionTypes.ShowBatteryLevel;

    /// <summary>
    /// Whether an effect type supports apply-while-held behavior (light or sound effects;
    /// disconnect happens once either way).
    /// </summary>
    private static bool IsSustainedEffect(string type) =>
        type is SpecialActionTypes.SetLightbarColor
            or SpecialActionTypes.SetPlayerLeds
            or SpecialActionTypes.PlaySound
            or SpecialActionTypes.ShowBatteryLevel;

    /// <summary>
    /// Whether an effect type supports the timed duration behavior (<see cref="SpecialAction.DurationMs"/>):
    /// the light effects, which can be reverted by re-applying the bound profile.
    /// </summary>
    private static bool IsTimedEffect(string type) =>
        type is SpecialActionTypes.SetLightbarColor
            or SpecialActionTypes.SetPlayerLeds
            or SpecialActionTypes.ShowBatteryLevel;

    /// <summary>
    /// Executes a single effect on the attached controller and returns the output fields
    /// it applied (empty when the effect does not interact with the controller's output).
    /// </summary>
    /// <param name="actionId">The id of the firing action, for battery notification tracking.</param>
    /// <param name="effect">The effect to execute.</param>
    /// <param name="lightbarTaken">Whether an enabled set-lightbar-color effect in the same
    /// action wins the lightbar, suppressing the battery effect's lightbar output (its
    /// notification still fires).</param>
    /// <param name="playerLedsTaken">Whether an enabled set-player-LEDs effect in the same
    /// action wins the player LEDs, suppressing the battery effect's player LED output.</param>
    private OutputStateOverride ExecuteEffect(Guid actionId, SpecialActionEffect effect, bool lightbarTaken, bool playerLedsTaken)
    {
        switch (effect.Type)
        {
            case SpecialActionTypes.Disconnect:
                _device!.DisconnectController();
                return default;
            case SpecialActionTypes.SetLightbarColor:
                return new OutputStateOverride
                {
                    LightbarColor = SendLightbarColor(effect.Lightbar.Red, effect.Lightbar.Green, effect.Lightbar.Blue)
                };
            case SpecialActionTypes.SetPlayerLeds:
                return new OutputStateOverride
                {
                    PlayerLeds = SendPlayerLeds(effect.PlayerLeds.Mask)
                };
            case SpecialActionTypes.PlaySound:
                PlaySound(effect, actionId);
                return default;
            case SpecialActionTypes.ShowBatteryLevel:
                (byte Red, byte Green, byte Blue)? color;
                byte? playerLeds;
                (color, playerLeds, _) = ShowBatteryLevel(actionId, effect, lightbarTaken, playerLedsTaken);
                return new OutputStateOverride
                {
                    LightbarColor = color,
                    PlayerLeds = playerLeds
                };
            default:
                _log.Warning($"Unknown special action effect type '{effect.Type}' in action '{DescribeAction(actionId)}'");
                return default;
        }
    }

    /// <summary>
    /// Merges two applied-field snapshots: fields set by <paramref name="newer"/> win,
    /// fields it leaves unset keep the <paramref name="older"/> values.
    /// </summary>
    private static OutputStateOverride Combine(OutputStateOverride older, OutputStateOverride newer) =>
        new OutputStateOverride
        {
            LightbarColor = newer.LightbarColor ?? older.LightbarColor,
            PlayerLeds = newer.PlayerLeds ?? older.PlayerLeds
        };

    /// <summary>
    /// Reverts a while-held or timed light action by re-applying the profile resolved via
    /// <see cref="ProfileProvider"/> (the protocol cannot read the current light state back,
    /// so the bound profile is the source of truth). No-op when no provider is set or it
    /// resolves to <c>null</c>.
    /// </summary>
    private void RestoreBaseState()
    {
        if (_device is null)
        {
            return;
        }

        Profile? profile = ProfileProvider?.Invoke(_device);
        if (profile is null)
        {
            return;
        }

        _log.Debug("Restoring bound profile after special action");
        try
        {
            _device.ApplyProfile(profile);
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to restore profile '{profile.Name}' after a special action", ex);
        }
    }

    /// <summary>
    /// Returns the lightbar color applied by the effect. The authority resolves and
    /// sends it after every active action has been combined.
    /// </summary>
    private static (byte Red, byte Green, byte Blue) SendLightbarColor(byte red, byte green, byte blue) => (red, green, blue);

    /// <summary>
    /// Returns the player LED layout applied by the effect (bit 0 = LED 1, ... bit 4 = LED 5).
    /// The authority resolves and sends it after every active action has been combined.
    /// </summary>
    private static byte SendPlayerLeds(byte mask) => mask;

    /// <summary>
    /// Shows the controller's current battery charge: on the lightbar (unless disabled via
    /// <see cref="SpecialActionEffect.ShowBatteryLightbar"/> or taken over by an enabled
    /// set-lightbar-color effect in the same action), on the player LEDs as five gates
    /// (unless disabled via <see cref="SpecialActionEffect.ShowBatteryPlayerLeds"/> or
    /// taken over by an enabled set-player-LEDs effect), and optionally in a battery
    /// notification popup. The level is derived from the latest reported battery
    /// percentage (10 levels for the lightbar, level 0 = lowest charge; five gates for
    /// the player LEDs); the lightbar is set to that level's color (custom colors, or
    /// the effect defaults).
    /// An unknown battery level is logged and skipped, so the lights are never corrupted.
    /// Returns the applied color (or <c>null</c> when suppressed or unknown), the applied
    /// player LED mask (or <c>null</c> when suppressed or unknown), and the percentage
    /// (or <c>-1</c> when unknown).
    /// </summary>
    private ((byte Red, byte Green, byte Blue)? Color, byte? PlayerLeds, int Percentage) ShowBatteryLevel(Guid actionId, SpecialActionEffect effect,
        bool lightbarTaken, bool playerLedsTaken)
    {
        if (_device!.InputReport is not { } report)
        {
            _log.Debug($"No input report received yet; battery action '{DescribeAction(actionId)}' skipped");
            return (null, null, -1);
        }

        int percentage = report.Battery.DisplayPercentage;
        if (percentage < 0)
        {
            _log.Debug($"Battery level unknown; battery action '{DescribeAction(actionId)}' skipped");
            return (null, null, -1);
        }

        (byte Red, byte Green, byte Blue)? color = null;
        if (!lightbarTaken && effect.ShowBatteryLightbar)
        {
            int level = Math.Min(percentage / 10, 9);
            BatteryLevelColor batteryColor = effect.GetBatteryColor(level);
            _log.Debug($"Showing battery level {level} ({percentage}%) with color {batteryColor.Red},{batteryColor.Green},{batteryColor.Blue}");
            color = SendLightbarColor(batteryColor.Red, batteryColor.Green, batteryColor.Blue);
        }

        byte? playerLeds = null;
        if (!playerLedsTaken && effect.ShowBatteryPlayerLeds)
        {
            byte mask = BatteryPercentageToPlayerLedMask(percentage);
            _log.Debug($"Showing battery level ({percentage}%) on player LEDs with mask 0x{mask:X2}");
            playerLeds = SendPlayerLeds(mask);
        }

        if (effect.ShowBatteryNotification)
        {
            TrackBatteryNotification(actionId, _device, percentage);
        }

        return (color, playerLeds, percentage);
    }

    /// <summary>
    /// Maps a battery percentage to a player LED mask used by the show-battery-level
    /// effect: five cumulative gates (0-20% one LED up to 80-100% all five).
    /// </summary>
    /// <param name="percentage">The battery percentage (0-100).</param>
    public static byte BatteryPercentageToPlayerLedMask(int percentage) =>
        percentage >= 80 ? (byte)0x1F
        : percentage >= 60 ? (byte)0x0F
        : percentage >= 40 ? (byte)0x07
        : percentage >= 20 ? (byte)0x03
        : (byte)0x01;

    /// <summary>
    /// Raises a battery notification for a fired action: sticky while the action is held
    /// (apply-while-held), otherwise transient with the action's show duration (or the
    /// application default when unset). Callers must hold <see cref="_lock"/>.
    /// </summary>
    private void TrackBatteryNotification(Guid actionId, DualSenseDevice device, int percentage)
    {
        bool sticky = _sustainedActive.Contains(actionId);
        int durationMs = _actions.FirstOrDefault(a => a.Id == actionId)?.DurationMs ?? 0;
        if (sticky)
        {
            _batteryNotifications[actionId] = device;
        }

        BatteryNotificationShown?.Invoke(this, new SpecialActionBatteryNotificationShownEventArgs(actionId, device, percentage, sticky, durationMs));
    }

    /// <summary>
    /// Dismisses a tracked sticky battery notification when its action ends. No-op when
    /// nothing is tracked for the action. Callers must hold <see cref="_lock"/>.
    /// </summary>
    private void EndBatteryNotification(Guid actionId)
    {
        if (_batteryNotifications.Remove(actionId, out DualSenseDevice? device) && device is not null)
        {
            BatteryNotificationDismissed?.Invoke(this, new SpecialActionBatteryNotificationDismissedEventArgs(actionId, device));
        }
    }

    /// <summary>
    /// Returns the display name of an action by id, for log context on paths that only
    /// carry the id.
    /// </summary>
    private string DescribeAction(Guid actionId) =>
        _actions.FirstOrDefault(action => action.Id == actionId)?.Name ?? actionId.ToString();

    /// <summary>
    /// Starts playing the sound effect's file through the controller speaker, creating the
    /// player from <see cref="SoundPlayerFactory"/> on first use. Missing files and a
    /// missing factory are logged and ignored, so a broken sound effect never disturbs
    /// matching.
    /// </summary>
    private void PlaySound(SpecialActionEffect effect, Guid actionId)
    {
        if (string.IsNullOrEmpty(effect.Sound.Path))
        {
            _log.Warning($"Sound action '{DescribeAction(actionId)}' has no sound file selected");
            return;
        }

        if (_soundPlayer is null)
        {
            if (_device is null || SoundPlayerFactory is null)
            {
                _log.Warning($"Sound player unavailable; action '{DescribeAction(actionId)}' skipped");
                return;
            }

            _soundPlayer = SoundPlayerFactory(_device);
        }

        _soundPlayer.Play(
            effect.Sound.Path,
            string.Equals(effect.Sound.Output, SoundOutputDevices.Headset, StringComparison.OrdinalIgnoreCase)
                ? SoundOutputTarget.Headset
                : SoundOutputTarget.Speaker,
            effect.Sound.Volume,
            effect.Haptics.Feedback,
            effect.Haptics.Strength);
    }

    /// <summary>
    /// Stops the sound playing for a while-held sound action.
    /// </summary>
    private void StopSound()
    {
        _log.Debug("Stopping sound after while-held special action");
        try
        {
            _soundPlayer?.Stop();
        }
        catch (Exception ex)
        {
            _log.Error("Failed to stop the special action sound", ex);
        }
    }

    /// <summary>
    /// Drops a light action's held output fields when the action ends (released, timed
    /// out, or the configuration changed), keeping the most recently fired remaining
    /// action per field.
    /// </summary>
    private void EndOutputOverride(Guid actionId)
    {
        if (_outputOverrides.Remove(actionId))
        {
            RecomputeOutputOverride();
        }
    }

    /// <summary>
    /// Recomputes the lock-free override codes from the active light actions: the most
    /// recently fired action wins per field. Caller must hold <see cref="_lock"/>.
    /// </summary>
    private void RecomputeOutputOverride()
    {
        long bestColor = -1;
        (byte Red, byte Green, byte Blue) bestColorEntry = default;
        long bestLeds = -1;
        byte bestLedsEntry = 0;

        foreach ((OutputStateOverride Applied, long Sequence) entry in _outputOverrides.Values)
        {
            if (entry.Applied.LightbarColor is { } color && entry.Sequence > bestColor)
            {
                bestColor = entry.Sequence;
                bestColorEntry = color;
            }

            if (entry.Applied.PlayerLeds is { } leds && entry.Sequence > bestLeds)
            {
                bestLeds = entry.Sequence;
                bestLedsEntry = leds;
            }
        }

        _lightbarOverrideCode = bestColor < 0 ? -1 : (bestColorEntry.Red << 16) | (bestColorEntry.Green << 8) | bestColorEntry.Blue;
        _playerLedOverrideCode = bestLeds < 0 ? -1 : bestLedsEntry;

        if (_device is not null)
        {
            if (bestColor < 0 && bestLeds < 0)
            {
                // Clearing does not send: the caller either restores the profile or lets
                // the next game/effect frame reveal the lower-precedence owner. Mark the
                // dropped channels for an explicit fallback so a lower frame without
                // that channel's flag cannot leave the action's lighting stuck.
                _device.Lighting.ClearAndRestore(LightingOwner.SpecialAction);
            }
            else
            {
                _device.Lighting.Submit(LightingOwner.SpecialAction, new LightingSnapshot(
                    bestColor < 0 ? null : bestColorEntry,
                    bestLeds < 0 ? null : (PlayerLedMask)bestLedsEntry));

                try
                {
                    _device.Lighting.Commit();
                }
                catch (HidException ex)
                {
                    _log.Error($"Failed to apply combined special-action lighting for {_outputOverrides.Count} active action(s)", ex);
                }
            }

            // An active light action owns the lightbar and player LEDs: freeze the profile
            // effect so it cannot fight the action's output.
            _device.LightbarEffectSuspended = bestColor >= 0 || bestLeds >= 0;
        }
    }

    /// <summary>
    /// Unsubscribes from the attached controller and resets all matching state. Callers
    /// must hold <see cref="_lock"/>.
    /// </summary>
    private void DetachCore()
    {
        foreach (Guid id in _batteryNotifications.Keys.ToList())
        {
            EndBatteryNotification(id);
        }

        if (_device is not null)
        {
            _device.ButtonPressed -= OnButtonPressed;
            _device.ButtonReleased -= OnButtonReleased;
            _device.TouchpadChanged -= OnTouchpadChanged;
            _device.LightbarEffectSuspended = false;
        }

        _device = null;
        _controllerId = null;
        _held.Clear();
        _fired.Clear();
        _pending.Clear();
        _sustainedActive.Clear();
        _timedActive.Clear();
        _outputOverrides.Clear();
        _lightbarOverrideCode = -1;
        _playerLedOverrideCode = -1;
        _touchStart = null;
        _lastGesture = null;
        _staleTouchpadPress = false;

        _soundPlayer?.Dispose();
        _soundPlayer = null;
    }
}