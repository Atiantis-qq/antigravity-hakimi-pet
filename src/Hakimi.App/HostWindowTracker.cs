using System.Windows.Threading;
using Hakimi.Core;

namespace Hakimi.App;

internal readonly record struct HostSnapshot(
    bool ShouldShow,
    bool HostAvailable,
    bool HostOrSelfForeground,
    IntPtr HostHwnd,
    Win32Native.RECT HostClientRect,
    uint HostDpi,
    bool AltPressed);

/// <summary>
/// Event-driven Win32 window tracker that MUST be created and started on the WPF UI thread
/// (which owns the Win32 message pump required for WINEVENT_OUTOFCONTEXT callbacks).
/// </summary>
internal sealed class HostWindowTracker : IDisposable
{
    private readonly RollingLogger _logger;
    private readonly Dispatcher _dispatcher;
    private readonly List<IntPtr> _hooks = new();
    private readonly Win32Native.WinEventDelegate _callback;
    private readonly DispatcherTimer _fallbackTimer;

    private IntPtr _trackedHost = IntPtr.Zero;
    private VisibilityMode _visibilityMode = VisibilityMode.FollowForeground;
    private bool _userHidden;
    private bool _clickThroughLocked;
    private bool _lastAltPressed;
    private HostSnapshot _lastSnapshot;
    private bool _hasSnapshot;

    public event Action<HostSnapshot>? HostStateChanged;

    public HostWindowTracker(Dispatcher uiDispatcher, RollingLogger logger)
    {
        _dispatcher = uiDispatcher;
        _logger = logger;
        _callback = OnWinEvent;
        _fallbackTimer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(200)
        };
        _fallbackTimer.Tick += (_, _) => EvaluateState(forceEmit: false);
    }

    public void UpdatePolicy(VisibilityMode mode, bool userHidden, bool clickThroughLocked)
    {
        _visibilityMode = mode;
        _userHidden = userHidden;
        _clickThroughLocked = clickThroughLocked;
        EvaluateState(forceEmit: true);
    }

    public void Start()
    {
        // Must be called on WPF UI thread!
        RegisterHook(Win32Native.EVENT_SYSTEM_FOREGROUND, Win32Native.EVENT_SYSTEM_FOREGROUND);
        RegisterHook(Win32Native.EVENT_SYSTEM_MOVESIZESTART, Win32Native.EVENT_SYSTEM_MOVESIZEEND);
        RegisterHook(Win32Native.EVENT_SYSTEM_MINIMIZESTART, Win32Native.EVENT_SYSTEM_MINIMIZEEND);
        RegisterHook(Win32Native.EVENT_OBJECT_DESTROY, Win32Native.EVENT_OBJECT_DESTROY);
        RegisterHook(Win32Native.EVENT_OBJECT_REORDER, Win32Native.EVENT_OBJECT_REORDER);
        RegisterHook(Win32Native.EVENT_OBJECT_LOCATIONCHANGE, Win32Native.EVENT_OBJECT_LOCATIONCHANGE);
        RegisterHook(Win32Native.EVENT_OBJECT_CLOAKED, Win32Native.EVENT_OBJECT_UNCLOAKED);

        _logger.Info("WinEvent", $"Registered {_hooks.Count} out-of-context WinEventHooks on UI thread.");
        _fallbackTimer.Start();
        EvaluateState(forceEmit: true);
    }

    private void RegisterHook(uint evMin, uint evMax)
    {
        IntPtr h = Win32Native.SetWinEventHook(evMin, evMax, IntPtr.Zero, _callback, 0, 0, 0);
        if (h != IntPtr.Zero) _hooks.Add(h);
        else _logger.Warn("WinEvent", $"Failed to register WinEventHook 0x{evMin:X}-0x{evMax:X}");
    }

    private void OnWinEvent(IntPtr hHook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        // Ignore child object location spam; only react to top-level window events
        if (ev == Win32Native.EVENT_OBJECT_LOCATIONCHANGE && (idObject != 0 || hwnd != _trackedHost))
            return;
        if (ev == Win32Native.EVENT_OBJECT_DESTROY && hwnd != _trackedHost)
            return;

        EvaluateState(forceEmit: false);
    }

    public void EvaluateState(bool forceEmit)
    {
        IntPtr fg = Win32Native.GetForegroundWindow();
        IntPtr fgRoot = fg != IntPtr.Zero ? Win32Native.GetAncestor(fg, Win32Native.GA_ROOTOWNER) : IntPtr.Zero;
        if (fgRoot == IntPtr.Zero) fgRoot = fg;

        // Track whichever Antigravity window was most recently active
        if (fgRoot != IntPtr.Zero && fgRoot != _trackedHost && Win32Native.IsAntigravityMainWindow(fgRoot))
        {
            _trackedHost = fgRoot;
        }
        else if (!Win32Native.IsAntigravityMainWindow(_trackedHost))
        {
            _trackedHost = Win32Native.FindLargestAntigravityWindow();
        }

        bool hostAvailable = Win32Native.IsWindowAvailable(_trackedHost);
        Win32Native.RECT rect = default;
        if (hostAvailable)
        {
            hostAvailable = Win32Native.TryGetClientScreenRect(_trackedHost, out rect);
        }

        uint fgPid = 0;
        if (fg != IntPtr.Zero) Win32Native.GetWindowThreadProcessId(fg, out fgPid);
        bool isSelfFg = fgPid == (uint)Environment.ProcessId;
        bool isHostOrSelfFg = (_trackedHost != IntPtr.Zero && fgRoot == _trackedHost) || isSelfFg;

        uint dpi = _trackedHost != IntPtr.Zero ? Win32Native.GetDpiForWindow(_trackedHost) : 96;
        if (dpi == 0) dpi = 96;

        bool shouldShow = !_userHidden && _visibilityMode switch
        {
            VisibilityMode.FollowForeground => hostAvailable && isHostOrSelfFg,
            VisibilityMode.HideOnMinimizeOnly => hostAvailable,
            VisibilityMode.AlwaysVisible => true,
            _ => hostAvailable && isHostOrSelfFg
        };

        bool altPressed = _clickThroughLocked && Win32Native.IsAltKeyDown();

        var snap = new HostSnapshot(
            shouldShow,
            hostAvailable,
            isHostOrSelfFg,
            _trackedHost,
            rect,
            dpi,
            altPressed);

        bool changed = forceEmit || !_hasSnapshot
            || snap.ShouldShow != _lastSnapshot.ShouldShow
            || snap.HostAvailable != _lastSnapshot.HostAvailable
            || snap.HostOrSelfForeground != _lastSnapshot.HostOrSelfForeground
            || snap.HostHwnd != _lastSnapshot.HostHwnd
            || snap.HostDpi != _lastSnapshot.HostDpi
            || snap.AltPressed != _lastAltPressed
            || snap.HostClientRect.Left != _lastSnapshot.HostClientRect.Left
            || snap.HostClientRect.Top != _lastSnapshot.HostClientRect.Top
            || snap.HostClientRect.Right != _lastSnapshot.HostClientRect.Right
            || snap.HostClientRect.Bottom != _lastSnapshot.HostClientRect.Bottom;

        if (changed)
        {
            _lastSnapshot = snap;
            _lastAltPressed = altPressed;
            _hasSnapshot = true;
            HostStateChanged?.Invoke(snap);
        }
    }

    public void Dispose()
    {
        _fallbackTimer.Stop();
        foreach (IntPtr h in _hooks)
        {
            if (h != IntPtr.Zero) Win32Native.UnhookWinEvent(h);
        }
        _hooks.Clear();
        GC.KeepAlive(_callback);
    }
}
