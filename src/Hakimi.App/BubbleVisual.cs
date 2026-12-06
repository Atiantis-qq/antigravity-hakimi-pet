using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Hakimi.Core;

namespace Hakimi.App;

/// <summary>
/// Locked StarryDark ("星夜暗玻") FluffyCloud ("柔云梦境") bubble shell fixed at 140% scale.
/// </summary>
internal sealed class BubbleShellVisual
{
    public const double FixedWidthDip = 368;  // 140% spacious fluffy cloud for 24px font
    public const double FixedHeightDip = 204; // Generous cloud height for crisp 24px typography

    private readonly Grid _container;
    private readonly System.Windows.Shapes.Path _cloudPath;
    private readonly Ellipse _dotLarge;
    private readonly Ellipse _dotSmall;

    public Grid Container => _container;
    public Ellipse DotLarge => _dotLarge;
    public Ellipse DotSmall => _dotSmall;

    public BubbleShellVisual(UIElement innerContent)
    {
        var bgBrush = new LinearGradientBrush(
            Color.FromArgb(0xEE, 0x22, 0x1E, 0x3D),
            Color.FromArgb(0xEE, 0x2F, 0x23, 0x4A),
            new Point(0, 0), new Point(1, 1));

        var borderBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x78, 0x83, 0xF5), 0.0));  // Starry blue
        borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x88, 0x6E, 0xE4), 0.52)); // Twilight violet
        borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xEC, 0x8C, 0xE5), 1.0));  // Sakura pink

        var glow = new DropShadowEffect
        {
            Color = Color.FromRgb(0x78, 0x83, 0xF5),
            Opacity = 0.36,
            BlurRadius = 18,
            ShadowDepth = 2
        };

        _container = new Grid
        {
            Width = FixedWidthDip,
            Height = FixedHeightDip
        };

        // Smooth symmetric 10-puff dream cloud stretched cleanly to container bounds
        _cloudPath = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(
                "M 56,118 " +
                "C 24,118 8,100 12,78 " +
                "C 4,58 18,34 44,32 " +
                "C 56,10 92,4 118,18 " +
                "C 142,2 186,6 202,28 " +
                "C 234,26 254,48 248,74 " +
                "C 256,98 236,120 206,118 " +
                "C 188,132 152,134 130,122 " +
                "C 106,134 72,132 56,118 Z"),
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Fill = bgBrush,
            Stroke = borderBrush,
            StrokeThickness = 3.4,
            StrokeLineJoin = PenLineJoin.Round,
            Effect = glow
        };

        var starTopLeft = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 10,0 L 12.6,7.1 L 20,10 L 12.6,12.9 L 10,20 L 7.4,12.9 L 0,10 L 7.4,7.1 Z"),
            Fill = new SolidColorBrush(Color.FromRgb(0xEF, 0xB8, 0x3F)),
            Stroke = new SolidColorBrush(Color.FromRgb(0x71, 0x61, 0xD8)),
            StrokeThickness = 1.2,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(30, 16, 0, 0),
            IsHitTestVisible = false
        };

        var starBottomRight = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 7,0 L 8.9,4.9 L 14,7 L 8.9,9.1 L 7,14 L 5.1,9.1 L 0,7 L 5.1,4.9 Z"),
            Fill = new SolidColorBrush(Color.FromRgb(0xEC, 0x8C, 0xE5)),
            Stroke = new SolidColorBrush(Color.FromRgb(0x78, 0x83, 0xF5)),
            StrokeThickness = 1.0,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 32, 20),
            IsHitTestVisible = false
        };

        var contentHost = new ContentPresenter
        {
            Content = innerContent,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(34, 22, 34, 20)
        };

        _dotLarge = new Ellipse
        {
            Width = 22,
            Height = 16,
            Fill = new SolidColorBrush(Color.FromArgb(0xEE, 0x27, 0x21, 0x45)),
            Stroke = borderBrush,
            StrokeThickness = 2.8,
            IsHitTestVisible = false
        };
        _dotSmall = new Ellipse
        {
            Width = 14,
            Height = 10,
            Fill = new SolidColorBrush(Color.FromArgb(0xEE, 0x2B, 0x23, 0x4A)),
            Stroke = borderBrush,
            StrokeThickness = 2.4,
            IsHitTestVisible = false
        };

        _container.Children.Add(_cloudPath);
        _container.Children.Add(contentHost);
        _container.Children.Add(starTopLeft);
        _container.Children.Add(starBottomRight);
    }
}

/// <summary>
/// Independent transparent thought-bubble window (StarryDark FluffyCloud, 140% / 24px).
/// Keeping the bubble in its own lightweight HWND ensures PetWindow NEVER resizes or moves
/// when bubbles open, switch tabs, or auto-close — guaranteeing 0.00px cat jump!
/// </summary>
internal sealed class BubbleWindow : Window
{
    private const double PadDip = 20;
    private const double DotZoneDip = 26;
    private const double WinWidthDip = BubbleShellVisual.FixedWidthDip + PadDip * 2;
    private const double WinHeightDip = BubbleShellVisual.FixedHeightDip + DotZoneDip + PadDip * 2;

    private static readonly SolidColorBrush ActiveFg = new(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush ActiveBg = new(Color.FromArgb(0x55, 0x78, 0x83, 0xF5));
    private static readonly SolidColorBrush NormalFg = new(Color.FromRgb(0xA8, 0xA2, 0xCE));
    private static readonly SolidColorBrush TitleBrush = new(Color.FromRgb(0xC5, 0xBE, 0xFF));
    private static readonly SolidColorBrush BodyBrush = new(Color.FromRgb(0xF3, 0xF1, 0xFF));
    private static readonly SolidColorBrush MetaBrush = new(Color.FromRgb(0x9C, 0x96, 0xC4));
    private static readonly SolidColorBrush WarnBrush = new(Color.FromRgb(0xF6, 0xC4, 0x62));
    private static readonly SolidColorBrush ErrBrush = new(Color.FromRgb(0xF4, 0x92, 0xC4));
    private static readonly SolidColorBrush InColor = new(Color.FromRgb(0x9C, 0xA8, 0xFF));
    private static readonly SolidColorBrush OutColor = new(Color.FromRgb(0xF2, 0xA4, 0xEC));
    private static readonly SolidColorBrush CacheColor = new(Color.FromRgb(0xC7, 0xB8, 0xFF));

    private readonly Canvas _canvas;
    private readonly BubbleShellVisual _shell;
    private readonly StackPanel _tabs;
    private readonly TextBlock _title;
    private readonly TextBlock _body;
    private readonly Border _budgetTrack;
    private readonly Border _budgetFill;
    private readonly TextBlock _meta;

    private IntPtr _hwnd = IntPtr.Zero;
    private bool _isShownNative;
    private int _lastWinLeftPx = int.MinValue;
    private int _lastWinTopPx = int.MinValue;
    private int _lastWinW = int.MinValue;
    private int _lastWinH = int.MinValue;

    public bool IsBubbleMouseOver => _isShownNative && _shell.Container.IsMouseOver;

    public event Action<string>? TabSelected;
    public event Action? BodyClicked;
    public event Action? CloseRequested;

    public BubbleWindow()
    {
        Title = "Hakimi Pet Bubble";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        Left = -32000;
        Top = -32000;
        Width = WinWidthDip;
        Height = WinHeightDip;
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI, sans-serif");

        // Two-row layout: Row 0 pins the tab bar at a fixed Y so switching tabs never shifts buttons
        // and body text can never push the tab bar out of the cloud!
        var innerGrid = new Grid();
        innerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        innerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        _tabs = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 2)
        };
        AddTab("台词", "talk");
        AddTab("步骤", "step");
        AddTab("今日", "today");
        AddTab("近5h", "fiveh");

        var closeBtn = new Button
        {
            Content = "×",
            FontSize = 13,
            Width = 20,
            Height = 20,
            Padding = new Thickness(0),
            Margin = new Thickness(4, 0, 0, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xB2, 0xDC)),
            Cursor = Cursors.Hand
        };
        closeBtn.Click += (_, e) => { e.Handled = true; CloseRequested?.Invoke(); };
        _tabs.Children.Add(closeBtn);
        Grid.SetRow(_tabs, 0);
        innerGrid.Children.Add(_tabs);

        var stack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        _title = new TextBlock
        {
            FontSize = 13.5,
            FontWeight = FontWeights.Bold,
            Foreground = TitleBrush,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 2),
            Visibility = Visibility.Collapsed
        };
        stack.Children.Add(_title);

        _body = new TextBlock
        {
            FontSize = 24,
            FontWeight = FontWeights.SemiBold,
            Foreground = BodyBrush,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = BubbleShellVisual.FixedWidthDip - 68,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        stack.Children.Add(_body);

        _budgetFill = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Height = 8,
            Width = 0,
            CornerRadius = new CornerRadius(4)
        };
        _budgetTrack = new Border
        {
            Height = 8,
            Width = 224,
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(0, 6, 0, 2),
            Background = new SolidColorBrush(Color.FromArgb(0x55, 0x78, 0x83, 0xF5)),
            Child = _budgetFill,
            Visibility = Visibility.Collapsed
        };
        stack.Children.Add(_budgetTrack);

        _meta = new TextBlock
        {
            FontSize = 11.5,
            Foreground = MetaBrush,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 3, 0, 0),
            Visibility = Visibility.Collapsed
        };
        stack.Children.Add(_meta);

        Grid.SetRow(stack, 1);
        innerGrid.Children.Add(stack);

        _shell = new BubbleShellVisual(innerGrid);
        _shell.Container.Cursor = Cursors.Hand;
        _shell.Container.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            BodyClicked?.Invoke();
        };

        _canvas = new Canvas { Width = WinWidthDip, Height = WinHeightDip, Background = Brushes.Transparent };
        _canvas.Children.Add(_shell.DotLarge);
        _canvas.Children.Add(_shell.DotSmall);
        _canvas.Children.Add(_shell.Container);
        Content = _canvas;

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Win32Native.ApplyPetExtendedStyle(_hwnd, clickThrough: false, allowActivate: false);
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
            _isShownNative = false;
        };
    }

    private void AddTab(string label, string pageKey)
    {
        var btn = new Button
        {
            Content = label,
            Tag = pageKey,
            FontSize = 13,
            Padding = new Thickness(5, 1, 5, 1),
            Margin = new Thickness(1, 0, 1, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = NormalFg,
            Cursor = Cursors.Hand
        };
        btn.Click += (_, e) =>
        {
            e.Handled = true;
            TabSelected?.Invoke(pageKey);
        };
        _tabs.Children.Add(btn);
    }

    public void RenderContent(string activePage, string speechText, string tone, TranscriptStats stats, long fiveHourBudget)
    {
        foreach (UIElement child in _tabs.Children)
        {
            if (child is Button b && b.Tag is string key)
            {
                bool active = key == activePage;
                b.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
                b.Foreground = active ? ActiveFg : NormalFg;
                b.Background = active ? ActiveBg : Brushes.Transparent;
            }
        }

        _title.Visibility = Visibility.Collapsed;
        _budgetTrack.Visibility = Visibility.Collapsed;
        _meta.Visibility = Visibility.Collapsed;
        _body.Inlines.Clear();

        switch (activePage)
        {
            case "step":
                _body.FontSize = 16.5;
                var st = stats.LatestStep;
                _title.Text = st != null ? $"✦ 步骤 #{st.StepIndex} · {ShortModel(st.Model)}" : "✦ 模型步骤用量";
                _title.Visibility = Visibility.Visible;
                _body.Foreground = BodyBrush;
                if (st != null)
                {
                    _body.Inlines.Add(new Run("输入 ") { Foreground = MetaBrush });
                    _body.Inlines.Add(new Run(FormatTok(st.InputTokens)) { Foreground = InColor, FontWeight = FontWeights.Bold });
                    _body.Inlines.Add(new Run(" · 输出 ") { Foreground = MetaBrush });
                    _body.Inlines.Add(new Run(FormatTok(st.OutputTokens)) { Foreground = OutColor, FontWeight = FontWeights.Bold });
                    _body.Inlines.Add(new LineBreak());
                    _body.Inlines.Add(new Run("缓存 ") { Foreground = MetaBrush });
                    _body.Inlines.Add(new Run(FormatTok(st.CacheReadTokens)) { Foreground = CacheColor, FontWeight = FontWeights.SemiBold });
                    if (st.DurationSeconds.HasValue)
                        _body.Inlines.Add(new Run($" · {st.DurationSeconds.Value:F1}s") { Foreground = MetaBrush });
                    _meta.Text = $"本机真实日志 · {st.CreatedAt.ToLocalTime():HH:mm:ss}";
                }
                else
                {
                    _body.Text = "等待模型步骤记录…";
                    _meta.Text = "自动读取本地 transcript.jsonl";
                }
                _meta.Visibility = Visibility.Visible;
                break;

            case "today":
                _body.FontSize = 16;
                _title.Text = $"✦ 今日总计（{stats.Today.Steps} 步）";
                _title.Visibility = Visibility.Visible;
                _body.Foreground = BodyBrush;
                _body.Inlines.Add(new Run("输入 ") { Foreground = MetaBrush });
                _body.Inlines.Add(new Run(FormatTok(stats.Today.InputTokens)) { Foreground = InColor, FontWeight = FontWeights.Bold });
                _body.Inlines.Add(new Run(" · 输出 ") { Foreground = MetaBrush });
                _body.Inlines.Add(new Run(FormatTok(stats.Today.OutputTokens)) { Foreground = OutColor, FontWeight = FontWeights.Bold });
                _body.Inlines.Add(new LineBreak());
                _body.Inlines.Add(new Run("缓存 ") { Foreground = MetaBrush });
                _body.Inlines.Add(new Run(FormatTok(stats.Today.CacheReadTokens)) { Foreground = CacheColor, FontWeight = FontWeights.SemiBold });
                _body.Inlines.Add(new Run($" · 本会话 {FormatTok(stats.Session.TotalTokens)}") { Foreground = MetaBrush });
                _meta.Text = $"已汇总最近 {stats.ScannedSessions} 份本机会话";
                _meta.Visibility = Visibility.Visible;
                break;

            case "fiveh":
            case "quota":
                _body.FontSize = 17;
                long used = stats.Last5Hours.TotalTokens;
                long budget = Math.Max(1, fiveHourBudget);
                double pct = Math.Clamp((double)used / budget * 100.0, 0, 100);
                bool high = pct >= 85;
                _title.Text = $"✦ 近 5 小时真实用量（{stats.Last5Hours.Steps} 步）";
                _title.Visibility = Visibility.Visible;
                _body.Foreground = high ? WarnBrush : BodyBrush;
                _body.Inlines.Add(new Run("输入 ") { Foreground = MetaBrush });
                _body.Inlines.Add(new Run(FormatTok(stats.Last5Hours.InputTokens)) { Foreground = InColor, FontWeight = FontWeights.Bold });
                _body.Inlines.Add(new Run(" · 输出 ") { Foreground = MetaBrush });
                _body.Inlines.Add(new Run(FormatTok(stats.Last5Hours.OutputTokens)) { Foreground = OutColor, FontWeight = FontWeights.Bold });
                _budgetFill.Width = Math.Round(_budgetTrack.Width * pct / 100.0);
                _budgetFill.Background = MakeProgressGradient(high);
                _budgetTrack.Visibility = Visibility.Visible;
                _meta.Text = $"5h 提醒线 {FormatTok(used)} / {FormatTok(budget)} ({pct:F0}%)";
                _meta.Visibility = Visibility.Visible;
                break;

            default:
                _body.FontSize = 24;
                _body.Foreground = tone switch
                {
                    "warning" => WarnBrush,
                    "error" => ErrBrush,
                    _ => BodyBrush
                };
                _body.Text = speechText;
                break;
        }
    }

    public void ShowAnchoredToCat(
        int catLeftPx,
        int catTopPx,
        int catWidthPx,
        int catHeightPx,
        Win32Native.RECT? hostRect,
        bool alignRight,
        bool bubbleBelow,
        double dpiScale,
        bool clickThrough)
    {
        int padPx = (int)Math.Round(PadDip * dpiScale);
        int cloudWPx = (int)Math.Round(BubbleShellVisual.FixedWidthDip * dpiScale);
        int winWPx = (int)Math.Round(WinWidthDip * dpiScale);
        int winHPx = (int)Math.Round(WinHeightDip * dpiScale);

        int cloudLeftPx = alignRight ? (catLeftPx + catWidthPx - cloudWPx) : catLeftPx;
        if (hostRect.HasValue)
        {
            var r = hostRect.Value;
            int marginPx = (int)Math.Round(8 * dpiScale);
            int maxLeft = Math.Max(r.Left + marginPx, r.Right - cloudWPx - marginPx);
            cloudLeftPx = Math.Clamp(cloudLeftPx, r.Left + marginPx, maxLeft);
        }

        int winLeftPx = cloudLeftPx - padPx;
        int winTopPx = bubbleBelow
            ? (catTopPx + catHeightPx - padPx)
            : (catTopPx - (int)Math.Round((PadDip + BubbleShellVisual.FixedHeightDip + DotZoneDip) * dpiScale));

        if (!IsLoaded)
        {
            Left = winLeftPx / dpiScale;
            Top = winTopPx / dpiScale;
            Show();
            if (_hwnd == IntPtr.Zero) _hwnd = new WindowInteropHelper(this).Handle;
        }

        // Position cloud + thought dots inside our fixed canvas
        double cloudY = bubbleBelow ? (PadDip + DotZoneDip) : PadDip;
        Canvas.SetLeft(_shell.Container, PadDip);
        Canvas.SetTop(_shell.Container, cloudY);

        double catCenterDip = (catLeftPx + catWidthPx * (alignRight ? 0.45 : 0.55) - winLeftPx) / dpiScale;
        double anchorX = Math.Clamp(catCenterDip, PadDip + 52, PadDip + BubbleShellVisual.FixedWidthDip - 52);

        if (bubbleBelow)
        {
            Canvas.SetLeft(_shell.DotSmall, anchorX - _shell.DotSmall.Width / 2);
            Canvas.SetTop(_shell.DotSmall, PadDip + 2);
            Canvas.SetLeft(_shell.DotLarge, anchorX - _shell.DotLarge.Width / 2 + 4);
            Canvas.SetTop(_shell.DotLarge, PadDip + 11);
        }
        else
        {
            Canvas.SetLeft(_shell.DotLarge, anchorX - _shell.DotLarge.Width / 2);
            Canvas.SetTop(_shell.DotLarge, cloudY + BubbleShellVisual.FixedHeightDip - 2);
            Canvas.SetLeft(_shell.DotSmall, anchorX - _shell.DotSmall.Width / 2 - 5);
            Canvas.SetTop(_shell.DotSmall, cloudY + BubbleShellVisual.FixedHeightDip + _shell.DotLarge.Height);
        }

        if (_hwnd == IntPtr.Zero) _hwnd = new WindowInteropHelper(this).Handle;
        Win32Native.ApplyPetExtendedStyle(_hwnd, clickThrough, allowActivate: false);

        if (winLeftPx != _lastWinLeftPx || winTopPx != _lastWinTopPx || winWPx != _lastWinW || winHPx != _lastWinH)
        {
            _lastWinLeftPx = winLeftPx;
            _lastWinTopPx = winTopPx;
            _lastWinW = winWPx;
            _lastWinH = winHPx;

            Win32Native.SetWindowPos(
                _hwnd,
                Win32Native.HWND_TOPMOST,
                winLeftPx, winTopPx, winWPx, winHPx,
                Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER);
        }

        if (!_isShownNative)
        {
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWNOACTIVATE);
            _isShownNative = true;
            EnsureTopmost();
        }
    }

    public void HideBubble()
    {
        if (_hwnd != IntPtr.Zero && _isShownNative)
        {
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
            _isShownNative = false;
        }
    }

    public void SetClickThrough(bool clickThrough)
    {
        if (_hwnd != IntPtr.Zero)
            Win32Native.ApplyPetExtendedStyle(_hwnd, clickThrough, allowActivate: false);
    }

    public void EnsureTopmost()
    {
        if (_hwnd == IntPtr.Zero || !_isShownNative) return;
        Win32Native.SetWindowPos(
            _hwnd,
            Win32Native.HWND_TOPMOST,
            0, 0, 0, 0,
            Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER);
    }

    public void PlaceAboveHostWithoutTopmost(IntPtr hostHwnd)
    {
        if (_hwnd == IntPtr.Zero || !_isShownNative || hostHwnd == IntPtr.Zero) return;
        Win32Native.PlaceAboveHostWithoutTopmost(_hwnd, hostHwnd);
    }

    private static LinearGradientBrush MakeProgressGradient(bool warn)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        if (warn)
        {
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0xEF, 0xB8, 0x3F), 0.0));
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0xE0, 0x7A, 0x3A), 1.0));
        }
        else
        {
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0x78, 0x83, 0xF5), 0.0));
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0x96, 0x73, 0xE8), 0.55));
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0xEC, 0x8C, 0xE5), 1.0));
        }
        return g;
    }

    private static string FormatTok(long n)
    {
        if (n >= 1_000_000) return $"{n / 1_000_000.0:F2}M";
        if (n >= 1_000) return $"{n / 1_000.0:F1}k";
        return n.ToString();
    }

    private static string ShortModel(string model)
    {
        if (string.IsNullOrWhiteSpace(model)) return "model";
        return model.Length > 20 ? model[..20] : model;
    }
}
