using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Hakimi.Core;

namespace Hakimi.App;

/// <summary>
/// Pure cat-stage transparent window.
/// Both the StarryDark thought bubble (BubbleWindow) and right-click settings card (SettingsWindow)
/// live in independent lightweight HWNDs, so PetWindow NEVER resizes or shifts when opening/closing
/// bubbles or settings — guaranteeing 0.00px cat jump across every interaction!
/// </summary>
internal sealed class PetWindow : Window
{
    private readonly string _pluginRoot;
    private readonly string _dataDir;
    private readonly RollingLogger _logger;
    private readonly SettingsStore _settingsStore;
    private readonly PetStateMachine _stateMachine;
    private readonly DialogueEngine _dialogue;
    private readonly AudioPlayer _audio;
    private readonly TranscriptWatcher _transcriptWatcher;
    private readonly HostWindowTracker _hostTracker;

    private PetSettings _settings;
    private List<CharacterPackInfo> _packs = new();
    private List<SoundSetOption> _soundSets = new();
    private int _auditionStep;
    private CharacterPackInfo _activePack = CharacterPackLoader.BuiltInPlaceholder;

    // Pure cat visual tree (fixed WindowPadDip offset forever!)
    private readonly Canvas _rootCanvas;
    private readonly Grid _petStage;
    private readonly Viewbox _placeholderHost;
    private readonly PlaceholderCatVisual _placeholderCat;
    private readonly Image _spriteImage;
    private readonly ScaleTransform _facingScale;
    private readonly UIElement _fxThinking;
    private readonly UIElement _fxSparkle;
    private readonly UIElement _fxTear;
    private readonly UIElement _fxHeart;
    private readonly Border _altUnlockBadge;

    // Independent zero-jump popup windows
    private readonly BubbleWindow _bubbleWindow;
    private readonly SettingsWindow _settingsWindow;
    private readonly PetAnimator _animator;

    // Cached bitmaps for custom character pack (arbitrary named micro-expressions!)
    private readonly Dictionary<string, BitmapImage> _exprBitmaps = new(StringComparer.OrdinalIgnoreCase);
    private double _packAspectRatio = 200.0 / 220.0;
    private string? _speechExprOverride;
    private readonly DispatcherTimer _speechExprTimer;

    // Timers
    private readonly DispatcherTimer _bubbleHideTimer;
    private readonly DispatcherTimer _blinkTimer;
    private readonly DispatcherTimer _ambientTimer;
    private readonly Random _rng = new();

    // Runtime window & drag state
    private IntPtr _hwnd = IntPtr.Zero;
    private HostSnapshot _lastHost;
    private bool _hasHostSnapshot;
    private uint _currentDpi = 96;
    private bool _isVisibleNative;
    private bool _bubbleVisible;
    private bool _settingsOpen;
    private bool _isBlinking;
    private string _currentSpeechText = "";
    private string _currentTone = "normal";

    // Cached physical window rect to eliminate redundant Win32/WPF moves
    private int _lastWinLeftPx = int.MinValue;
    private int _lastWinTopPx = int.MinValue;
    private int _lastWinPhysW = int.MinValue;
    private int _lastWinPhysH = int.MinValue;

    // Hardware-cursor 1:1 drag state (zero WPF coordinate feedback loop!)
    private bool _pointerDown;
    private bool _isDragging;
    private bool _isScalingCat;
    private int _scaleAnchorCatLeftPx;
    private int _scaleAnchorCatRightPx;
    private int _scaleAnchorCatBottomPx;
    private bool _dragLoggedFirstMove;
    private Win32Native.POINT _dragStartCursorPx;
    private int _dragStartWinLeftPx;
    private int _dragStartWinTopPx;
    private int _dragOffsetPhysX;
    private int _dragOffsetPhysY;
    private int _dragCurrentCatLeftPx;
    private int _dragCurrentCatTopPx;
    private readonly Queue<long> _recentClickTicks = new();

    // Cat dimensions (DIP); _catOffsetX/_catOffsetY are ALWAYS WindowPadDip!
    private const double WindowPadDip = 12;
    private double _catWidthDip;
    private double _catHeightDip;
    private bool _bubbleBelow;
    private bool _alignRight;

    public PetWindow(
        string pluginRoot,
        string dataDir,
        RollingLogger logger,
        SettingsStore settingsStore,
        PetStateMachine stateMachine,
        DialogueEngine dialogue,
        TranscriptWatcher transcriptWatcher)
    {
        _pluginRoot = pluginRoot;
        _dataDir = dataDir;
        _logger = logger;
        _settingsStore = settingsStore;
        _stateMachine = stateMachine;
        _dialogue = dialogue;
        _transcriptWatcher = transcriptWatcher;
        _audio = new AudioPlayer(pluginRoot, dataDir, logger);
        _settings = _settingsStore.GetSnapshot();

        Title = "Antigravity Hakimi Pet";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Left = -32000;
        Top = -32000;
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI, sans-serif");

        _rootCanvas = new Canvas { Background = Brushes.Transparent };
        Content = _rootCanvas;

        // --- Pet Stage ---
        _petStage = new Grid { Cursor = Cursors.Hand, Background = Brushes.Transparent };
        _facingScale = new ScaleTransform(1, 1);

        _placeholderCat = new PlaceholderCatVisual();
        _placeholderHost = new Viewbox
        {
            Child = _placeholderCat.Root,
            Stretch = Stretch.Uniform,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _facingScale,
            CacheMode = new BitmapCache { RenderAtScale = 2.0, SnapsToDevicePixels = false }
        };

        _spriteImage = new Image
        {
            Stretch = Stretch.Uniform,
            Visibility = Visibility.Collapsed,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _facingScale,
            CacheMode = new BitmapCache { RenderAtScale = 1.5, SnapsToDevicePixels = false }
        };
        RenderOptions.SetBitmapScalingMode(_spriteImage, BitmapScalingMode.HighQuality);

        // Status effects
        _fxThinking = PlaceholderCatVisual.BuildThinkingDotsEffect();
        _fxThinking.Visibility = Visibility.Collapsed;
        _fxSparkle = PlaceholderCatVisual.BuildSparkleEffect();
        _fxSparkle.Visibility = Visibility.Collapsed;
        _fxTear = PlaceholderCatVisual.BuildTeardropEffect();
        _fxTear.Visibility = Visibility.Collapsed;
        _fxHeart = PlaceholderCatVisual.BuildHeartEffect();
        _fxHeart.Visibility = Visibility.Collapsed;

        var fxGrid = new Grid { IsHitTestVisible = false };
        ((FrameworkElement)_fxThinking).HorizontalAlignment = HorizontalAlignment.Left;
        ((FrameworkElement)_fxThinking).VerticalAlignment = VerticalAlignment.Top;
        ((FrameworkElement)_fxThinking).Margin = new Thickness(4, 30, 0, 0);
        ((FrameworkElement)_fxSparkle).HorizontalAlignment = HorizontalAlignment.Right;
        ((FrameworkElement)_fxSparkle).VerticalAlignment = VerticalAlignment.Top;
        ((FrameworkElement)_fxSparkle).Margin = new Thickness(0, 36, 4, 0);
        ((FrameworkElement)_fxTear).HorizontalAlignment = HorizontalAlignment.Right;
        ((FrameworkElement)_fxTear).VerticalAlignment = VerticalAlignment.Center;
        ((FrameworkElement)_fxTear).Margin = new Thickness(0, 12, 24, 0);
        ((FrameworkElement)_fxHeart).HorizontalAlignment = HorizontalAlignment.Right;
        ((FrameworkElement)_fxHeart).VerticalAlignment = VerticalAlignment.Top;
        ((FrameworkElement)_fxHeart).Margin = new Thickness(0, 26, 6, 0);
        fxGrid.Children.Add(_fxThinking);
        fxGrid.Children.Add(_fxSparkle);
        fxGrid.Children.Add(_fxTear);
        fxGrid.Children.Add(_fxHeart);

        _altUnlockBadge = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0xB8, 0x3F)),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(0x28, 0xEF, 0xB8, 0x3F)),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };

        _petStage.Children.Add(_altUnlockBadge);
        _petStage.Children.Add(_placeholderHost);
        _petStage.Children.Add(_spriteImage);
        _petStage.Children.Add(fxGrid);
        Canvas.SetLeft(_petStage, WindowPadDip);
        Canvas.SetTop(_petStage, WindowPadDip);
        _rootCanvas.Children.Add(_petStage);

        _animator = new PetAnimator(_petStage);

        // --- Timers (initialized before popup window callbacks) ---
        _bubbleHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(5000) };
        _speechExprTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(4500) };
        _blinkTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
        _ambientTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(75) };

        // --- Independent Zero-Jump Thought Bubble Window ---
        _bubbleWindow = new BubbleWindow();
        _bubbleWindow.TabSelected += pageKey =>
        {
            _settings = _settingsStore.Update(s => s.BubblePage = pageKey);
            _bubbleVisible = true;
            if (pageKey == "talk" && string.IsNullOrWhiteSpace(_currentSpeechText))
                _currentSpeechText = _dialogue.Pick("idle");
            RenderAndPositionBubble();
            if (pageKey != "talk") _bubbleHideTimer.Stop();
        };
        _bubbleWindow.BodyClicked += () =>
        {
            if (_settings.BubblePage == "talk")
                ShowSpeechEntry(_dialogue.PickEntry("idle"), "normal");
            else
                RenderAndPositionBubble();
        };
        _bubbleWindow.CloseRequested += HideBubble;

        // --- Independent Zero-Jump Settings Window ---
        _settingsWindow = new SettingsWindow();
        _settingsWindow.SettingMutated += ApplySettingMutation;
        _settingsWindow.ScaleDragStateChanged += OnScaleDragStateChanged;
        _settingsWindow.ScaleLivePreview += OnScaleLivePreview;
        _settingsWindow.ScaleDragCompleted += OnScaleDragCompleted;
        _settingsWindow.ImportCharacterRequested += OpenCharacterImporter;
        _settingsWindow.OpenCharactersDirRequested += () => OpenDirectoryInExplorer(System.IO.Path.Combine(_dataDir, "characters"));
        _settingsWindow.OpenAudioDirRequested += () => OpenDirectoryInExplorer(_audio.UserAudioDirectory);
        _settingsWindow.AuditionSoundRequested += OnAuditionSound;
        _settingsWindow.OpenLogsDirRequested += () => OpenDirectoryInExplorer(_logger.LogDirectory);
        _settingsWindow.ResetPositionRequested += () =>
        {
            ApplySettingMutation(s => { s.RatioX = 0.03; s.RatioY = 0.97; });
            if (_settingsOpen) SetSettingsOpen(true);
        };
        _settingsWindow.CloseRequested += () => SetSettingsOpen(false);

        // --- Pointer Events on Cat ---
        _petStage.MouseLeftButtonDown += OnPetMouseLeftDown;
        _petStage.MouseMove += OnPetMouseMove;
        _petStage.MouseLeftButtonUp += OnPetMouseLeftUp;
        _petStage.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            SetSettingsOpen(!_settingsOpen);
        };

        // --- Timer Handlers ---
        _bubbleHideTimer.Tick += (_, _) =>
        {
            _bubbleHideTimer.Stop();
            if (!_bubbleWindow.IsBubbleMouseOver) HideBubble();
        };
        _speechExprTimer.Tick += (_, _) =>
        {
            _speechExprTimer.Stop();
            ClearSpeechExprOverride();
        };
        _blinkTimer.Tick += OnBlinkTick;
        _ambientTimer.Tick += (_, _) =>
        {
            if (!_isVisibleNative || !_settings.BubbleOn || _bubbleVisible || _settingsOpen || _isDragging) return;
            if (_stateMachine.Current.Persistent != PersistentState.Idle) return;
            var entry = _dialogue.TryPickAmbientEntry();
            if (entry.HasValue) ShowSpeechEntry(entry.Value, "normal");
        };

        // --- Subscriptions ---
        _stateMachine.StateChanged += state => Dispatcher.BeginInvoke(() => OnVisualStateChanged(state));
        _transcriptWatcher.StatsUpdated += _ => Dispatcher.BeginInvoke(() =>
        {
            if (_bubbleVisible && _settings.BubblePage != "talk") RenderAndPositionBubble();
        });
        _transcriptWatcher.LiveModelStepCompleted += step => Dispatcher.BeginInvoke(() => OnLiveModelStepCompleted(step));
        _transcriptWatcher.ToolActivityObserved += (tool, hadError) => Dispatcher.BeginInvoke(() => OnToolActivity(tool, hadError));

        // --- Win32 Host Tracker (UI thread) ---
        _hostTracker = new HostWindowTracker(Dispatcher, _logger);
        _hostTracker.HostStateChanged += OnHostStateChanged;

        SourceInitialized += OnSourceInitialized;
        Closed += OnWindowClosed;

        ReloadCharacterPacks();
        ApplyVisualScale();
        _animator.SetReducedMotion(_settings.ReducedMotion);
        _blinkTimer.Start();
        _ambientTimer.Start();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var helper = new WindowInteropHelper(this);
        _hwnd = helper.Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);

        Win32Native.ApplyPetExtendedStyle(_hwnd, EffectiveClickThrough(), allowActivate: false);
        Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
        _isVisibleNative = false;
        _animator.SetPaused(true);

        _hostTracker.UpdatePolicy(_settings.VisibilityMode, _settings.Hidden, _settings.ClickThroughLocked);
        _hostTracker.Start();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Native.WM_DPICHANGED)
        {
            uint newDpi = (uint)(wParam.ToInt64() & 0xFFFF);
            if (newDpi >= 96)
            {
                _currentDpi = newDpi;
                _logger.Info("DPI", $"WM_DPICHANGED received: newDpi={newDpi}");
                if (!_isDragging && !_isScalingCat)
                {
                    InvalidateCachedRect();
                    ApplyWindowPhysicalPosition();
                    if (_bubbleVisible) RenderAndPositionBubble();
                }
            }
        }
        return IntPtr.Zero;
    }

    private bool EffectiveClickThrough()
    {
        if (!_settings.ClickThroughLocked) return false;
        if (_settingsOpen) return false;
        if (_hasHostSnapshot && _lastHost.AltPressed) return false;
        return true;
    }

    private void InvalidateCachedRect()
    {
        _lastWinLeftPx = int.MinValue;
        _lastWinTopPx = int.MinValue;
        _lastWinPhysW = int.MinValue;
        _lastWinPhysH = int.MinValue;
    }

    private void OnHostStateChanged(HostSnapshot snap)
    {
        _lastHost = snap;
        _hasHostSnapshot = true;
        if (snap.HostDpi >= 96) _currentDpi = snap.HostDpi;

        _altUnlockBadge.Visibility = (_settings.ClickThroughLocked && snap.AltPressed)
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (!snap.ShouldShow)
        {
            if (_isVisibleNative)
            {
                _settingsOpen = false;
                _settingsWindow.HidePanel();
                _bubbleWindow.HideBubble();
                Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
                _isVisibleNative = false;
                _animator.SetPaused(true);
            }
            return;
        }

        if (!_pointerDown && !_isDragging && !_isScalingCat)
        {
            UpdateQuadrantAndFacing();
            ApplyWindowPhysicalPosition();
        }

        if (!_isVisibleNative)
        {
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWNOACTIVATE);
            _isVisibleNative = true;
            _animator.SetPaused(false);
        }

        bool clickThrough = EffectiveClickThrough();
        Win32Native.ApplyPetExtendedStyle(_hwnd, clickThrough, allowActivate: false);
        _bubbleWindow.SetClickThrough(clickThrough);

        if (_bubbleVisible && _settings.BubbleOn && !_isDragging && !_isScalingCat)
        {
            RenderAndPositionBubble();
        }

        if (_settings.VisibilityMode == VisibilityMode.HideOnMinimizeOnly && !snap.HostOrSelfForeground && snap.HostHwnd != IntPtr.Zero)
        {
            Win32Native.PlaceAboveHostWithoutTopmost(_hwnd, snap.HostHwnd);
            if (_bubbleVisible) _bubbleWindow.PlaceAboveHostWithoutTopmost(snap.HostHwnd);
            if (_settingsOpen) _settingsWindow.PlaceAboveHostWithoutTopmost(snap.HostHwnd);
        }
        else
        {
            Win32Native.SetWindowPos(
                _hwnd,
                Win32Native.HWND_TOPMOST,
                0, 0, 0, 0,
                Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER);
            if (_bubbleVisible) _bubbleWindow.EnsureTopmost();
            if (_settingsOpen) _settingsWindow.EnsureAbovePet();
        }
    }

    private double DpiScale
    {
        get
        {
            try
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                if (dpi.DpiScaleX > 0.5) return dpi.DpiScaleX;
            }
            catch { }
            return _currentDpi / 96.0;
        }
    }

    private void UpdateQuadrantAndFacing()
    {
        _bubbleBelow = _settings.RatioY < 0.35;
        _alignRight = _settings.RatioX > 0.60;

        bool wantFaceRight = _settings.FacingMode switch
        {
            FacingMode.AlwaysRight => true,
            FacingMode.AlwaysLeft => false,
            _ => _settings.RatioX <= 0.5
        };

        if (_activePack.IsBuiltInPlaceholder)
            _facingScale.ScaleX = wantFaceRight ? 1 : -1;
        else if (_activePack.MirrorArtwork)
            _facingScale.ScaleX = wantFaceRight ? -1 : 1;
        else
            _facingScale.ScaleX = wantFaceRight ? 1 : -1;
    }

    private void ApplyVisualScale()
    {
        _catWidthDip = _settings.Scale;
        _catHeightDip = Math.Round(_settings.Scale * _packAspectRatio);
        _petStage.Width = _catWidthDip;
        _petStage.Height = _catHeightDip;

        double winW = _catWidthDip + WindowPadDip * 2;
        double winH = _catHeightDip + WindowPadDip * 2;
        Width = winW;
        Height = winH;
        _rootCanvas.Width = winW;
        _rootCanvas.Height = winH;

        UpdateQuadrantAndFacing();
        ApplyWindowPhysicalPosition();
    }

    private void ApplyWindowPhysicalPosition()
    {
        if (_hwnd == IntPtr.Zero || !_hasHostSnapshot || _pointerDown || _isDragging || _isScalingCat) return;
        double scale = DpiScale;

        int petPhysW = (int)Math.Round(_catWidthDip * scale);
        int petPhysH = (int)Math.Round(_catHeightDip * scale);
        int padPhys = (int)Math.Round(WindowPadDip * scale);
        int winPhysW = (int)Math.Round((_catWidthDip + WindowPadDip * 2) * scale);
        int winPhysH = (int)Math.Round((_catHeightDip + WindowPadDip * 2) * scale);

        int catLeftPx, catTopPx;
        if (_lastHost.HostAvailable)
        {
            var r = _lastHost.HostClientRect;
            int availW = Math.Max(0, (r.Right - r.Left) - petPhysW);
            int availH = Math.Max(0, (r.Bottom - r.Top) - petPhysH);
            catLeftPx = r.Left + (int)Math.Round(_settings.RatioX * availW);
            catTopPx = r.Top + (int)Math.Round(_settings.RatioY * availH);
        }
        else
        {
            var wa = SystemParameters.WorkArea;
            int availW = Math.Max(0, (int)Math.Round(wa.Width * scale) - petPhysW);
            int availH = Math.Max(0, (int)Math.Round(wa.Height * scale) - petPhysH);
            catLeftPx = (int)Math.Round(wa.Left * scale) + (int)Math.Round(_settings.RatioX * availW);
            catTopPx = (int)Math.Round(wa.Top * scale) + (int)Math.Round(_settings.RatioY * availH);
        }

        int winLeftPx = catLeftPx - padPhys;
        int winTopPx = catTopPx - padPhys;

        // Zero-op if nothing physically changed -> 0 jitter!
        if (winLeftPx == _lastWinLeftPx && winTopPx == _lastWinTopPx &&
            winPhysW == _lastWinPhysW && winPhysH == _lastWinPhysH)
        {
            return;
        }

        bool sizeChanged = (winPhysW != _lastWinPhysW || winPhysH != _lastWinPhysH);
        _lastWinLeftPx = winLeftPx;
        _lastWinTopPx = winTopPx;
        _lastWinPhysW = winPhysW;
        _lastWinPhysH = winPhysH;

        uint flags = Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER;
        if (!sizeChanged) flags |= Win32Native.SWP_NOSIZE;

        // Single atomic Win32 move/resize (no Left=/Top= double-move!)
        Win32Native.SetWindowPos(_hwnd, IntPtr.Zero, winLeftPx, winTopPx, winPhysW, winPhysH, flags);
    }

    private (int catL, int catT, int catW, int catH) GetLiveCatPhysicalRect(double scale)
    {
        int padPx = (int)Math.Round(WindowPadDip * scale);
        int catW = (int)Math.Round(_catWidthDip * scale);
        int catH = (int)Math.Round(_catHeightDip * scale);

        if (_hwnd != IntPtr.Zero && Win32Native.GetWindowRect(_hwnd, out var wr))
            return (wr.Left + padPx, wr.Top + padPx, catW, catH);

        return (_lastWinLeftPx + padPx, _lastWinTopPx + padPx, catW, catH);
    }

    // ==================== SILKY 1:1 WIN32 DRAGGING (ZERO JUMP) ====================

    private void OnPetMouseLeftDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;

        if (_settingsOpen)
        {
            _settingsOpen = false;
            _settingsWindow.HidePanel();
        }

        // Snapshot exact physical cursor & exact current HWND rect BEFORE CaptureMouse()!
        Win32Native.GetCursorPos(out _dragStartCursorPx);
        double scale = DpiScale;
        _dragOffsetPhysX = (int)Math.Round(WindowPadDip * scale);
        _dragOffsetPhysY = (int)Math.Round(WindowPadDip * scale);

        if (_hwnd != IntPtr.Zero && Win32Native.GetWindowRect(_hwnd, out var winRect))
        {
            _dragStartWinLeftPx = winRect.Left;
            _dragStartWinTopPx = winRect.Top;
        }
        else
        {
            _dragStartWinLeftPx = _lastWinLeftPx;
            _dragStartWinTopPx = _lastWinTopPx;
        }

        _dragCurrentCatLeftPx = _dragStartWinLeftPx + _dragOffsetPhysX;
        _dragCurrentCatTopPx = _dragStartWinTopPx + _dragOffsetPhysY;
        _isDragging = false;
        _dragLoggedFirstMove = false;

        _petStage.CaptureMouse();
        _pointerDown = true;

        _stateMachine.HandlePointerDown();
        _audio.Play(_settings.SoundSet, "press", _settings.SoundEnabled, _settings.Volume);
    }

    private void OnPetMouseMove(object sender, MouseEventArgs e)
    {
        if (!_pointerDown || e.LeftButton != MouseButtonState.Pressed) return;

        Win32Native.GetCursorPos(out var curPx);
        int dx = curPx.X - _dragStartCursorPx.X;
        int dy = curPx.Y - _dragStartCursorPx.Y;

        if (!_isDragging && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4))
        {
            _isDragging = true;
            _stateMachine.HandleDragStart();
            // Hide independent bubble window cleanly — PetWindow never resizes or shifts!
            _bubbleHideTimer.Stop();
            _bubbleVisible = false;
            _bubbleWindow.HideBubble();
        }

        if (!_isDragging) return;

        double scale = DpiScale;
        int petPhysW = (int)Math.Round(_catWidthDip * scale);
        int petPhysH = (int)Math.Round(_catHeightDip * scale);

        int rawWinLeft = _dragStartWinLeftPx + dx;
        int rawWinTop = _dragStartWinTopPx + dy;
        int nextCatLeft = rawWinLeft + _dragOffsetPhysX;
        int nextCatTop = rawWinTop + _dragOffsetPhysY;

        if (_lastHost.HostAvailable)
        {
            var r = _lastHost.HostClientRect;
            int minCatLeft = Math.Min(_dragStartWinLeftPx + _dragOffsetPhysX, r.Left);
            int minCatTop = Math.Min(_dragStartWinTopPx + _dragOffsetPhysY, r.Top);
            int maxCatLeft = Math.Max(minCatLeft, r.Right - petPhysW);
            int maxCatTop = Math.Max(minCatTop, r.Bottom - petPhysH);
            nextCatLeft = Math.Clamp(nextCatLeft, minCatLeft, maxCatLeft);
            nextCatTop = Math.Clamp(nextCatTop, minCatTop, maxCatTop);
        }

        _dragCurrentCatLeftPx = nextCatLeft;
        _dragCurrentCatTopPx = nextCatTop;

        int targetWinLeft = nextCatLeft - _dragOffsetPhysX;
        int targetWinTop = nextCatTop - _dragOffsetPhysY;

        if (!_dragLoggedFirstMove)
        {
            _dragLoggedFirstMove = true;
            _logger.Info("Drag", $"FirstMove cur=({curPx.X},{curPx.Y}) d=({dx},{dy}) targetWin=({targetWinLeft},{targetWinTop}) cat=({nextCatLeft},{nextCatTop})");
        }

        _lastWinLeftPx = targetWinLeft;
        _lastWinTopPx = targetWinTop;

        Win32Native.SetWindowPos(
            _hwnd,
            IntPtr.Zero,
            targetWinLeft,
            targetWinTop,
            0, 0,
            Win32Native.SWP_NOSIZE | Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER);
    }

    private void OnPetMouseLeftUp(object sender, MouseButtonEventArgs e)
    {
        if (!_pointerDown) return;
        e.Handled = true;
        _pointerDown = false;
        _petStage.ReleaseMouseCapture();

        _audio.Play(_settings.SoundSet, "release", _settings.SoundEnabled, _settings.Volume);
        _stateMachine.HandlePointerUp();

        if (_isDragging)
        {
            _isDragging = false;
            CommitDragPositionAndSnap();
            return;
        }

        long now = Environment.TickCount64;
        _recentClickTicks.Enqueue(now);
        while (_recentClickTicks.Count > 0 && now - _recentClickTicks.Peek() > 1200)
            _recentClickTicks.Dequeue();

        if (_recentClickTicks.Count >= 3 && _stateMachine.HandlePetting())
        {
            _recentClickTicks.Clear();
            _audio.Play(_settings.SoundSet, "petting", _settings.SoundEnabled, _settings.Volume);
            ShowSpeechEntry(_dialogue.PickEntry("petting"), "normal");
        }
        else if (_settings.BubbleOn)
        {
            // First left-click when bubble is hidden -> Today stats; subsequent clicks -> Dialogue + micro-expression!
            if (!_bubbleVisible)
                ShowTodayBubble();
            else
                ShowSpeechEntry(_dialogue.PickEntry("idle"), "normal");
        }
    }

    private void CommitDragPositionAndSnap()
    {
        double scale = DpiScale;
        int petPhysW = (int)Math.Round(_catWidthDip * scale);
        int petPhysH = (int)Math.Round(_catHeightDip * scale);

        if (_lastHost.HostAvailable)
        {
            var r = _lastHost.HostClientRect;
            int availW = Math.Max(1, (r.Right - r.Left) - petPhysW);
            int availH = Math.Max(1, (r.Bottom - r.Top) - petPhysH);
            double xPx = Math.Clamp(_dragCurrentCatLeftPx - r.Left, 0, availW);
            double yPx = Math.Clamp(_dragCurrentCatTopPx - r.Top, 0, availH);

            if (_settings.SnapEnabled)
            {
                double snapPx = _settings.SnapMarginPx * scale;
                if (xPx < snapPx) xPx = 0;
                else if (availW - xPx < snapPx) xPx = availW;

                if (yPx < snapPx) yPx = 0;
                else if (availH - yPx < snapPx) yPx = availH;
            }

            double rx = Math.Clamp(xPx / availW, 0.0, 1.0);
            double ry = Math.Clamp(yPx / availH, 0.0, 1.0);
            _settings = _settingsStore.Update(s => { s.RatioX = rx; s.RatioY = ry; });
        }

        UpdateQuadrantAndFacing();
        ApplyWindowPhysicalPosition();
    }

    // ==================== HOOK & STATE MACHINE HANDLERS ====================

    public void HandleHookEvent(HookEventPacket pkt)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => HandleHookEvent(pkt));
            return;
        }

        _logger.Info("Hook", $"Event={pkt.EventName} reason={pkt.TerminationReason} fullyIdle={pkt.FullyIdle} cont={pkt.ContinuationActive}");

        if (!string.IsNullOrWhiteSpace(pkt.TranscriptPath))
            _transcriptWatcher.SetTranscriptPath(pkt.TranscriptPath, pkt.ModelName);

        switch (pkt.EventName)
        {
            case "SessionStart":
                _stateMachine.SetPersistent(PersistentState.Idle);
                if (_settings.BubbleOn && !_isDragging) ShowSpeechEntry(_dialogue.PickEntry("idle"), "normal");
                break;

            case "PreInvocation":
            case "PostInvocation":
                _stateMachine.SetPersistent(PersistentState.Thinking);
                if (pkt.EventName == "PreInvocation" && _settings.BubbleOn && !_isDragging)
                    ShowSpeechEntry(_dialogue.PickEntry("thinking"), "normal", ttlMs: 4000);
                break;

            case "Stop":
                bool stillRunning = pkt.FullyIdle == false || pkt.ContinuationActive == true;
                if (stillRunning)
                {
                    _stateMachine.SetPersistent(PersistentState.Thinking);
                    return;
                }

                string reason = (pkt.TerminationReason ?? "NO_TOOL_CALL").ToUpperInvariant();
                if (reason is "ERROR" or "MAX_TOKEN_BUDGET_EXCEEDED" or "MAX_INVOCATIONS" || !string.IsNullOrWhiteSpace(pkt.Error))
                {
                    _stateMachine.SetPersistent(PersistentState.Error);
                    _audio.Play(_settings.SoundSet, "error", _settings.SoundEnabled, _settings.Volume);
                    if (_settings.BubbleOn && !_isDragging) ShowSpeechEntry(_dialogue.PickEntry("error"), "error", ttlMs: 6500);
                }
                else if (reason is "USER_CANCELED" or "TERMINAL_CUSTOM_HOOK")
                {
                    _stateMachine.SetPersistent(PersistentState.Idle);
                    if (_settings.BubbleOn && !_isDragging) ShowSpeechEntry(_dialogue.PickEntry("canceled"), "normal");
                }
                else
                {
                    _transcriptWatcher.RecordTurnCompleted();
                    _stateMachine.HandleTurnSuccess();
                    _audio.Play(_settings.SoundSet, "success", _settings.SoundEnabled, _settings.Volume);
                    if (_settings.BubbleOn && !_isDragging) ShowSpeechEntry(_dialogue.PickEntry("success"), "normal");
                }
                break;
        }
    }

    private void OnToolActivity(string toolName, bool hadError)
    {
        if (hadError)
        {
            _stateMachine.SetPersistent(PersistentState.Warning);
            _audio.Play(_settings.SoundSet, "error", _settings.SoundEnabled, _settings.Volume);
            var warn = _dialogue.TryPickWarningEntry();
            if (warn.HasValue && _settings.BubbleOn && !_isDragging)
                ShowSpeech($"刚刚 {toolName} 好像报错啦～{warn.Value.Text}", "warning", ttlMs: 5500, exprOverride: warn.Value.Expr ?? "crying");
        }
    }

    private void OnVisualStateChanged(PetVisualState state)
    {
        string eff = state.EffectiveName;
        _animator.ApplyState(eff);

        // Keep custom character artwork 100% clean (no vector dots/tears/sparkles overlapping custom illustrations);
        // never show the top-left 3 thinking dots overlay.
        bool showVecFx = _activePack.IsBuiltInPlaceholder;
        _fxThinking.Visibility = Visibility.Collapsed;
        _fxSparkle.Visibility = (showVecFx && eff == "success") ? Visibility.Visible : Visibility.Collapsed;
        _fxTear.Visibility = (showVecFx && eff is "warning" or "error") ? Visibility.Visible : Visibility.Collapsed;
        _fxHeart.Visibility = (showVecFx && eff == "petting") ? Visibility.Visible : Visibility.Collapsed;

        UpdateArtworkFrame(eff);
    }

    private void OnBlinkTick(object? sender, EventArgs e)
    {
        _blinkTimer.Interval = TimeSpan.FromMilliseconds(_rng.Next(3600, 6800));
        if (!_isVisibleNative || _settings.ReducedMotion) return;
        if (!string.IsNullOrEmpty(_speechExprOverride)) return;
        if (_stateMachine.Current.EffectiveName != "idle") return;
        if (!_activePack.IsBuiltInPlaceholder && (!_activePack.BlinkEnabledByDefault || !_exprBitmaps.ContainsKey("blink"))) return;

        _isBlinking = true;
        UpdateArtworkFrame("idle");
        var unblink = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        unblink.Tick += (_, _) =>
        {
            unblink.Stop();
            _isBlinking = false;
            UpdateArtworkFrame(_stateMachine.Current.EffectiveName);
        };
        unblink.Start();
    }

    private void ClearSpeechExprOverride()
    {
        if (_speechExprOverride == null) return;
        _speechExprOverride = null;
        UpdateArtworkFrame(_stateMachine.Current.EffectiveName);
    }

    private BitmapImage? ResolveExprBitmap(string expr)
    {
        if (_exprBitmaps.TryGetValue(expr, out var exact)) return exact;
        return expr.ToLowerInvariant() switch
        {
            "laugh" or "wink" or "squint" => _exprBitmaps.GetValueOrDefault("proud") ?? _exprBitmaps.GetValueOrDefault("idle"),
            "sleepy" => _exprBitmaps.GetValueOrDefault("blink") ?? _exprBitmaps.GetValueOrDefault("idle"),
            _ => _exprBitmaps.GetValueOrDefault("idle")
        };
    }

    private void UpdateArtworkFrame(string stateName)
    {
        string expr;
        if (!string.IsNullOrEmpty(_speechExprOverride))
        {
            expr = _speechExprOverride;
        }
        else
        {
            expr = stateName switch
            {
                "success" => "laugh",
                "petting" => "squint",
                "sleepy" => "sleepy",
                "error" or "warning" => "crying",
                _ => _isBlinking ? "blink" : "idle"
            };
        }

        if (_activePack.IsBuiltInPlaceholder)
        {
            _placeholderHost.Visibility = Visibility.Visible;
            _spriteImage.Visibility = Visibility.Collapsed;
            string vecExpr = expr switch
            {
                "laugh" or "wink" or "squint" or "proud" => "proud",
                "crying" => "crying",
                "blink" or "sleepy" => "blink",
                _ => "idle"
            };
            _placeholderCat.SetExpression(vecExpr);
            return;
        }

        _placeholderHost.Visibility = Visibility.Collapsed;
        _spriteImage.Visibility = Visibility.Visible;
        _spriteImage.Source = ResolveExprBitmap(expr);
    }

    // ==================== ZERO-JUMP INDEPENDENT BUBBLE ====================

    private void RenderAndPositionBubble()
    {
        if (!_isVisibleNative || !_settings.BubbleOn)
        {
            _bubbleWindow.HideBubble();
            return;
        }

        double scale = DpiScale;
        var (catL, catT, catW, catH) = GetLiveCatPhysicalRect(scale);
        string speech = string.IsNullOrWhiteSpace(_currentSpeechText) ? _dialogue.Pick("idle") : _currentSpeechText;

        _bubbleWindow.RenderContent(
            _settings.BubblePage,
            speech,
            _currentTone,
            _transcriptWatcher.GetSnapshot(),
            _settings.FiveHourTokenBudget);

        _bubbleWindow.ShowAnchoredToCat(
            catL, catT, catW, catH,
            _lastHost.HostAvailable ? _lastHost.HostClientRect : null,
            _alignRight,
            _bubbleBelow,
            scale,
            EffectiveClickThrough());
    }

    private void ShowTodayBubble(int ttlMs = 6000)
    {
        if (!_settings.BubbleOn || _isDragging) return;
        _settings.BubblePage = "today";
        _bubbleVisible = true;
        RenderAndPositionBubble();

        if (ttlMs > 0)
        {
            _bubbleHideTimer.Stop();
            _bubbleHideTimer.Interval = TimeSpan.FromMilliseconds(ttlMs);
            _bubbleHideTimer.Start();
        }
    }

    private void ShowSpeechEntry(DialogueEntry entry, string tone, int? ttlMs = null)
        => ShowSpeech(entry.Text, tone, ttlMs, entry.Expr);

    private void ShowSpeech(string text, string tone, int? ttlMs = null, string? exprOverride = null)
    {
        if (!_settings.BubbleOn || _isDragging) return;
        _settings.BubblePage = "talk";
        _currentSpeechText = text;
        _currentTone = tone;
        _bubbleVisible = true;
        RenderAndPositionBubble();

        int dur = ttlMs ?? _dialogue.DefaultTtlMs;
        if (!string.IsNullOrWhiteSpace(exprOverride))
        {
            _speechExprOverride = exprOverride;
            UpdateArtworkFrame(_stateMachine.Current.EffectiveName);
            _speechExprTimer.Stop();
            _speechExprTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(2200, dur));
            _speechExprTimer.Start();
        }
        else
        {
            _speechExprTimer.Stop();
            ClearSpeechExprOverride();
        }

        if (dur > 0)
        {
            _bubbleHideTimer.Stop();
            _bubbleHideTimer.Interval = TimeSpan.FromMilliseconds(dur);
            _bubbleHideTimer.Start();
        }
    }

    private void HideBubble()
    {
        _bubbleHideTimer.Stop();
        _speechExprTimer.Stop();
        ClearSpeechExprOverride();
        _bubbleVisible = false;
        // PetWindow is NEVER resized or moved -> 0.00px cat jump!
        _bubbleWindow.HideBubble();
    }

    private void OnLiveModelStepCompleted(ModelStepUsage step)
    {
        if (!_settings.BubbleOn || !_settings.ShowStepCostOnComplete || _isDragging || _pointerDown) return;
        _settings.BubblePage = "step";
        _bubbleVisible = true;
        RenderAndPositionBubble();

        _bubbleHideTimer.Stop();
        _bubbleHideTimer.Interval = TimeSpan.FromMilliseconds(_settings.StepCostDurationMs);
        _bubbleHideTimer.Start();
    }

    // ==================== ZERO-JUMP SCALING & INDEPENDENT SETTINGS ====================

    private void OnScaleDragStateChanged(bool dragging)
    {
        if (dragging)
        {
            double scale = DpiScale;
            var (catL, catT, catW, catH) = GetLiveCatPhysicalRect(scale);
            _scaleAnchorCatLeftPx = catL;
            _scaleAnchorCatRightPx = catL + catW;
            _scaleAnchorCatBottomPx = catT + catH;

            _isScalingCat = true;
            _bubbleHideTimer.Stop();
            _bubbleVisible = false;
            _bubbleWindow.HideBubble();
        }
        else
        {
            _isScalingCat = false;
        }
    }

    private void OnScaleLivePreview(int scalePx)
    {
        if (!_isScalingCat || _hwnd == IntPtr.Zero) return;
        double scale = DpiScale;
        _catWidthDip = Math.Clamp(scalePx, 120, 340);
        _catHeightDip = Math.Round(_catWidthDip * _packAspectRatio);
        _petStage.Width = _catWidthDip;
        _petStage.Height = _catHeightDip;

        double winW = _catWidthDip + WindowPadDip * 2;
        double winH = _catHeightDip + WindowPadDip * 2;
        Width = winW;
        Height = winH;
        _rootCanvas.Width = winW;
        _rootCanvas.Height = winH;

        int petPhysW = (int)Math.Round(_catWidthDip * scale);
        int petPhysH = (int)Math.Round(_catHeightDip * scale);
        int padPhys = (int)Math.Round(WindowPadDip * scale);
        int winPhysW = (int)Math.Round(winW * scale);
        int winPhysH = (int)Math.Round(winH * scale);

        // Left half: lock LEFT edge -> grows LEFT->RIGHT & BOTTOM->TOP!
        // Right half: lock RIGHT edge -> grows RIGHT->LEFT & BOTTOM->TOP!
        int newCatLeftPx = _alignRight ? (_scaleAnchorCatRightPx - petPhysW) : _scaleAnchorCatLeftPx;
        int newCatTopPx = _scaleAnchorCatBottomPx - petPhysH;

        int winLeftPx = newCatLeftPx - padPhys;
        int winTopPx = newCatTopPx - padPhys;
        _lastWinLeftPx = winLeftPx;
        _lastWinTopPx = winTopPx;
        _lastWinPhysW = winPhysW;
        _lastWinPhysH = winPhysH;

        Win32Native.SetWindowPos(
            _hwnd,
            IntPtr.Zero,
            winLeftPx, winTopPx, winPhysW, winPhysH,
            Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER);
        if (_settingsOpen) _settingsWindow.EnsureAbovePet();
    }

    private void OnScaleDragCompleted(int scalePx)
    {
        int clamped = Math.Clamp(scalePx, 120, 340);
        double scale = DpiScale;
        int petPhysW = (int)Math.Round(clamped * scale);
        int petPhysH = (int)Math.Round(Math.Round(clamped * _packAspectRatio) * scale);

        int newCatLeftPx = _alignRight ? (_scaleAnchorCatRightPx - petPhysW) : _scaleAnchorCatLeftPx;
        int newCatTopPx = _scaleAnchorCatBottomPx - petPhysH;

        if (_lastHost.HostAvailable)
        {
            var r = _lastHost.HostClientRect;
            int availW = Math.Max(1, (r.Right - r.Left) - petPhysW);
            int availH = Math.Max(1, (r.Bottom - r.Top) - petPhysH);
            double rx = Math.Clamp((double)(newCatLeftPx - r.Left) / availW, 0.0, 1.0);
            double ry = Math.Clamp((double)(newCatTopPx - r.Top) / availH, 0.0, 1.0);
            ApplySettingMutation(s =>
            {
                s.Scale = clamped;
                s.RatioX = rx;
                s.RatioY = ry;
            });
        }
        else
        {
            ApplySettingMutation(s => s.Scale = clamped);
        }
    }

    private void SetSettingsOpen(bool open)
    {
        _settingsOpen = open;
        if (!open)
        {
            _settingsWindow.HidePanel();
            return;
        }

        // PetWindow does NOT resize or move at all -> 0.00px cat jump guaranteed!
        _packs = CharacterPackLoader.DiscoverPacks(_pluginRoot, _dataDir, _logger);
        _soundSets = _audio.DiscoverSoundSets();
        _settingsWindow.Sync(_settings, _packs, _soundSets);

        double scale = DpiScale;
        var (catL, catT, catW, catH) = GetLiveCatPhysicalRect(scale);
        int catR = catL + catW;
        int catB = catT + catH;

        int cardW = (int)Math.Round(_settingsWindow.CardWidthDip * scale);
        int cardH = (int)Math.Round(_settingsWindow.CardHeightDip * scale);
        int gapPx = (int)Math.Round(12 * scale);

        int cardLeftPx = _alignRight ? (catL - cardW - gapPx) : (catR + gapPx);
        int cardTopPx = _bubbleBelow ? catT : (catB - cardH);

        if (_lastHost.HostAvailable)
        {
            var r = _lastHost.HostClientRect;
            int maxLeft = Math.Max(r.Left, r.Right - cardW - gapPx);
            int maxTop = Math.Max(r.Top, r.Bottom - cardH - gapPx);
            cardLeftPx = Math.Clamp(cardLeftPx, r.Left + gapPx, maxLeft);
            cardTopPx = Math.Clamp(cardTopPx, r.Top + gapPx, maxTop);
        }

        _settingsWindow.ShowAtPhysicalPosition(cardLeftPx, cardTopPx, scale);
    }

    private void OnAuditionSound()
    {
        string[] actions = ["press", "success", "petting", "error"];
        string act = actions[_auditionStep % actions.Length];
        _auditionStep++;
        double vol = _settings.Volume > 0.05 ? _settings.Volume : 0.45;
        _audio.Play(_settings.SoundSet, act, enabled: true, vol);
    }

    private void ApplySettingMutation(Action<PetSettings> mutator)
    {
        string prevPack = _settings.CharacterPack;
        string prevSoundSet = _settings.SoundSet;
        long prevBudget = _settings.FiveHourTokenBudget;
        int prevScale = _settings.Scale;
        double prevRx = _settings.RatioX;
        double prevRy = _settings.RatioY;
        bool prevBubbleOn = _settings.BubbleOn;

        _settings = _settingsStore.Update(mutator);

        if (!string.Equals(prevPack, _settings.CharacterPack, StringComparison.OrdinalIgnoreCase))
            SelectCharacterPack(_settings.CharacterPack);

        if (!string.Equals(prevSoundSet, _settings.SoundSet, StringComparison.OrdinalIgnoreCase))
        {
            _auditionStep = 1;
            double vol = _settings.Volume > 0.05 ? _settings.Volume : 0.45;
            _audio.Play(_settings.SoundSet, "press", enabled: true, vol);
        }

        if (prevBudget != _settings.FiveHourTokenBudget && _settings.BubbleOn)
        {
            _settings.BubblePage = "fiveh";
            _bubbleVisible = true;
            _bubbleHideTimer.Stop();
        }
        else if (prevBubbleOn && !_settings.BubbleOn)
        {
            HideBubble();
        }

        _animator.SetReducedMotion(_settings.ReducedMotion);
        _hostTracker.UpdatePolicy(_settings.VisibilityMode, _settings.Hidden, _settings.ClickThroughLocked);
        bool clickThrough = EffectiveClickThrough();
        Win32Native.ApplyPetExtendedStyle(_hwnd, clickThrough, allowActivate: false);
        _bubbleWindow.SetClickThrough(clickThrough);

        if (_settingsOpen) _settingsWindow.Sync(_settings, _packs, _soundSets);

        if (prevScale != _settings.Scale || !string.Equals(prevPack, _settings.CharacterPack, StringComparison.OrdinalIgnoreCase))
        {
            ApplyVisualScale();
        }
        else
        {
            UpdateQuadrantAndFacing();
            if (Math.Abs(prevRx - _settings.RatioX) > 1e-6 || Math.Abs(prevRy - _settings.RatioY) > 1e-6)
                ApplyWindowPhysicalPosition();
        }

        if (_bubbleVisible) RenderAndPositionBubble();
    }

    // ==================== CHARACTER PACKS ====================

    private void ReloadCharacterPacks()
    {
        _packs = CharacterPackLoader.DiscoverPacks(_pluginRoot, _dataDir, _logger);
        _soundSets = _audio.DiscoverSoundSets();
        SelectCharacterPack(_settings.CharacterPack);
        if (_settingsOpen) _settingsWindow.Sync(_settings, _packs, _soundSets);
        _logger.Info("PackLoader", $"Discovered {_packs.Count} character pack(s), {_soundSets.Count} sound set(s); active='{_activePack.Id}'.");
    }

    private void OpenCharacterImporter()
    {
        SetSettingsOpen(false);
        var dlg = new CharacterImportWindow(_dataDir, _logger, newPackId =>
        {
            ReloadCharacterPacks();
            ApplySettingMutation(s => s.CharacterPack = newPackId);
        });
        dlg.Show();
    }

    private void SelectCharacterPack(string packId)
    {
        _activePack = _packs.FirstOrDefault(p => string.Equals(p.Id, packId, StringComparison.OrdinalIgnoreCase))
            ?? _packs.FirstOrDefault()
            ?? CharacterPackLoader.BuiltInPlaceholder;

        _exprBitmaps.Clear();
        foreach (var kv in _activePack.ExtraFrames)
        {
            var bmp = LoadBitmapSafe(kv.Value);
            if (bmp != null) _exprBitmaps[kv.Key] = bmp;
        }
        if (!_exprBitmaps.ContainsKey("idle") && _activePack.IdleFramePath != null)
        {
            var b = LoadBitmapSafe(_activePack.IdleFramePath);
            if (b != null) _exprBitmaps["idle"] = b;
        }
        if (!_exprBitmaps.ContainsKey("blink") && _activePack.BlinkFramePath != null)
        {
            var b = LoadBitmapSafe(_activePack.BlinkFramePath);
            if (b != null) _exprBitmaps["blink"] = b;
        }
        if (!_exprBitmaps.ContainsKey("proud") && _activePack.ProudFramePath != null)
        {
            var b = LoadBitmapSafe(_activePack.ProudFramePath);
            if (b != null) _exprBitmaps["proud"] = b;
        }
        if (!_exprBitmaps.ContainsKey("crying") && _activePack.CryingFramePath != null)
        {
            var b = LoadBitmapSafe(_activePack.CryingFramePath);
            if (b != null) _exprBitmaps["crying"] = b;
        }

        if (_activePack.IsBuiltInPlaceholder || !_exprBitmaps.TryGetValue("idle", out var idleBmp) || idleBmp.PixelWidth <= 0)
            _packAspectRatio = 200.0 / 220.0;
        else
            _packAspectRatio = Math.Clamp((double)idleBmp.PixelHeight / idleBmp.PixelWidth, 0.5, 1.5);

        string defaultDialogue = System.IO.Path.Combine(_pluginRoot, "assets", "dialogue", "zh-CN.json");
        _dialogue.LoadFromFile(_activePack.DialoguePath ?? defaultDialogue, _logger);
        _speechExprOverride = null;
        UpdateArtworkFrame(_stateMachine.Current.EffectiveName);
        UpdateQuadrantAndFacing();
    }

    private BitmapImage? LoadBitmapSafe(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch (Exception ex)
        {
            _logger.Warn("PackLoader", $"Failed to decode image '{path}': {ex.Message}");
            return null;
        }
    }

    private void OpenDirectoryInExplorer(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.Warn("UI", $"Failed to open folder '{dir}': {ex.Message}");
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _blinkTimer.Stop();
        _ambientTimer.Stop();
        _bubbleHideTimer.Stop();
        _speechExprTimer.Stop();
        try { _bubbleWindow.Close(); } catch { }
        try { _settingsWindow.Close(); } catch { }
        _hostTracker.Dispose();
        _audio.Dispose();
    }
}
