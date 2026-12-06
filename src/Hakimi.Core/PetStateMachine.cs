namespace Hakimi.Core;

public enum PersistentState
{
    Idle,
    Sleepy,
    Thinking,
    Warning,
    Error,
    Offline
}

public enum TransientState
{
    None,
    Pressed,
    Dragged,
    Release,
    Petting,
    Success
}

public readonly record struct PetVisualState(PersistentState Persistent, TransientState Transient)
{
    public string EffectiveName => Transient != TransientState.None
        ? Transient.ToString().ToLowerInvariant()
        : Persistent.ToString().ToLowerInvariant();
}

/// <summary>
/// Deterministic dual-layer state machine ported 1:1 from Antigravity-Cat-Widget state-machine.cjs,
/// plus a 10-minute thinking fallback watchdog so background tasks never trap the pet forever.
/// </summary>
public sealed class PetStateMachine : IDisposable
{
    private readonly object _lock = new();
    private PersistentState _persistent = PersistentState.Idle;
    private TransientState _transient = TransientState.None;
    private Timer? _transientTimer;
    private Timer? _thinkingWatchdog;
    private Timer? _idleSleepTimer;
    private long _lastPettingTickMs;

    private const int PettingCooldownMs = 8_000;
    private static readonly TimeSpan ThinkingFallbackTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan IdleSleepTimeout = TimeSpan.FromMinutes(3);

    public PetStateMachine()
    {
        lock (_lock) ResetIdleSleepTimerLocked();
    }

    public event Action<PetVisualState>? StateChanged;

    public PetVisualState Current
    {
        get { lock (_lock) return new PetVisualState(_persistent, _transient); }
    }

    public void SetPersistent(PersistentState next)
    {
        PetVisualState? notify = null;
        lock (_lock)
        {
            if (_persistent == next)
            {
                if (next == PersistentState.Thinking) ResetThinkingWatchdogLocked();
                return;
            }
            _persistent = next;
            if (next == PersistentState.Thinking)
            {
                ResetThinkingWatchdogLocked();
                StopIdleSleepTimerLocked();
            }
            else
            {
                StopThinkingWatchdogLocked();
                if (next == PersistentState.Idle) ResetIdleSleepTimerLocked();
                else StopIdleSleepTimerLocked();
            }

            if (_transient == TransientState.None)
                notify = new PetVisualState(_persistent, _transient);
        }
        if (notify.HasValue) StateChanged?.Invoke(notify.Value);
    }

    public void TouchActivity()
    {
        PetVisualState? notify = null;
        lock (_lock)
        {
            if (_persistent == PersistentState.Sleepy)
            {
                _persistent = PersistentState.Idle;
                if (_transient == TransientState.None)
                    notify = new PetVisualState(_persistent, _transient);
            }
            if (_persistent == PersistentState.Idle)
                ResetIdleSleepTimerLocked();
        }
        if (notify.HasValue) StateChanged?.Invoke(notify.Value);
    }

    public void TriggerTransient(TransientState next, int durationMs = 0)
    {
        PetVisualState notify;
        lock (_lock)
        {
            _transientTimer?.Dispose();
            _transientTimer = null;
            _transient = next;
            notify = new PetVisualState(_persistent, _transient);

            if (durationMs > 0)
            {
                _transientTimer = new Timer(_ => ClearTransient(), null, durationMs, Timeout.Infinite);
            }
        }
        StateChanged?.Invoke(notify);
    }

    public void ClearTransient()
    {
        PetVisualState? notify = null;
        lock (_lock)
        {
            _transientTimer?.Dispose();
            _transientTimer = null;
            if (_transient != TransientState.None)
            {
                _transient = TransientState.None;
                notify = new PetVisualState(_persistent, _transient);
            }
        }
        if (notify.HasValue) StateChanged?.Invoke(notify.Value);
    }

    public void HandlePointerDown() { TouchActivity(); TriggerTransient(TransientState.Pressed); }
    public void HandleDragStart() { TouchActivity(); TriggerTransient(TransientState.Dragged); }
    public void HandlePointerUp() { TouchActivity(); TriggerTransient(TransientState.Release, 560); }

    public bool HandlePetting()
    {
        TouchActivity();
        long now = Environment.TickCount64;
        lock (_lock)
        {
            if (now - _lastPettingTickMs < PettingCooldownMs) return false;
            _lastPettingTickMs = now;
        }
        TriggerTransient(TransientState.Petting, 2400);
        return true;
    }

    public void HandleTurnSuccess()
    {
        lock (_lock)
        {
            if (_transient is TransientState.Pressed or TransientState.Dragged) return;
        }
        SetPersistent(PersistentState.Idle);
        TriggerTransient(TransientState.Success, 2200);
    }

    private void ResetThinkingWatchdogLocked()
    {
        _thinkingWatchdog?.Dispose();
        _thinkingWatchdog = new Timer(_ =>
        {
            SetPersistent(PersistentState.Idle);
        }, null, ThinkingFallbackTimeout, Timeout.InfiniteTimeSpan);
    }

    private void StopThinkingWatchdogLocked()
    {
        _thinkingWatchdog?.Dispose();
        _thinkingWatchdog = null;
    }

    private void ResetIdleSleepTimerLocked()
    {
        _idleSleepTimer?.Dispose();
        _idleSleepTimer = new Timer(_ =>
        {
            SetPersistent(PersistentState.Sleepy);
        }, null, IdleSleepTimeout, Timeout.InfiniteTimeSpan);
    }

    private void StopIdleSleepTimerLocked()
    {
        _idleSleepTimer?.Dispose();
        _idleSleepTimer = null;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _transientTimer?.Dispose();
            _transientTimer = null;
            _thinkingWatchdog?.Dispose();
            _thinkingWatchdog = null;
            _idleSleepTimer?.Dispose();
            _idleSleepTimer = null;
        }
    }
}
