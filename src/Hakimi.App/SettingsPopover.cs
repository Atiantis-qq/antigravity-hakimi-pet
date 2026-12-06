using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Hakimi.Core;

namespace Hakimi.App;

/// <summary>
/// Independent owned StarryDark ("星夜暗玻") settings popup window (360px wide, 18px font).
/// Being its own lightweight owned HWND means right-clicking the pet NEVER resizes or moves
/// PetWindow (0.00px cat jump!), and dragging the character scale slider never shifts the panel!
/// </summary>
internal sealed class SettingsWindow : Window
{
    public const double FixedWidthDip = 360;
    public const int FixedFontSize = 18;
    private const double ShadowPadDip = 18;

    private static readonly SolidColorBrush TextPrimary = new(Color.FromRgb(0xF3, 0xF1, 0xFF));
    private static readonly SolidColorBrush TextLabel = new(Color.FromRgb(0xC9, 0xC3, 0xEC));
    private static readonly SolidColorBrush TextMuted = new(Color.FromRgb(0x9C, 0x96, 0xC4));
    private static readonly SolidColorBrush TextGold = new(Color.FromRgb(0xEF, 0xB8, 0x3F));

    private static readonly ResourceDictionary DarkGlassResources = BuildThemeResources();

    private readonly Border _card;
    private readonly StackPanel _stack;
    private readonly TextBlock _headerTitle;
    private readonly TextBlock _footerVer;
    private readonly List<TextBlock> _rowLabels = new();
    private readonly List<TextBlock> _valLabels = new();
    private readonly List<ComboBox> _combos = new();
    private readonly List<CheckBox> _checks = new();
    private readonly List<Button> _buttons = new();

    private readonly Slider _scaleSlider;
    private readonly TextBlock _scaleVal;
    private readonly Slider _volumeSlider;
    private readonly TextBlock _volumeVal;
    private readonly ComboBox _packCombo;
    private readonly ComboBox _facingCombo;
    private readonly ComboBox _visibilityCombo;
    private readonly ComboBox _soundSetCombo;
    private readonly ComboBox _budgetCombo;
    private readonly CheckBox _chkSound;
    private readonly CheckBox _chkBubble;
    private readonly CheckBox _chkStepCost;
    private readonly CheckBox _chkSnap;
    private readonly CheckBox _chkReducedMotion;
    private readonly CheckBox _chkClickThrough;

    private IntPtr _hwnd = IntPtr.Zero;
    private bool _suppressEvents;
    private bool _isScaleThumbDragging;

    public double CardWidthDip => FixedWidthDip;

    public double CardHeightDip
    {
        get
        {
            _stack.Measure(new Size(FixedWidthDip - 4, 2400));
            return Math.Ceiling(_stack.DesiredSize.Height) + 12;
        }
    }

    public event Action<Action<PetSettings>>? SettingMutated;
    public event Action<bool>? ScaleDragStateChanged;
    public event Action<int>? ScaleLivePreview;
    public event Action<int>? ScaleDragCompleted;
    public event Action? ImportCharacterRequested;
    public event Action? OpenCharactersDirRequested;
    public event Action? OpenAudioDirRequested;
    public event Action? AuditionSoundRequested;
    public event Action? OpenLogsDirRequested;
    public event Action? ResetPositionRequested;
    public event Action? CloseRequested;

    public SettingsWindow()
    {
        Title = "Hakimi Pet Settings";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI, sans-serif");

        var bgBrush = new LinearGradientBrush(
            Color.FromArgb(0xF2, 0x20, 0x1C, 0x3A),
            Color.FromArgb(0xF2, 0x2E, 0x22, 0x4A),
            new Point(0, 0), new Point(1, 1));

        var borderBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x78, 0x83, 0xF5), 0.0));
        borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x88, 0x6E, 0xE4), 0.52));
        borderBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xEC, 0x8C, 0xE5), 1.0));

        _stack = new StackPanel { Margin = new Thickness(14, 10, 14, 8) };

        // Header
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var closeBtn = MakeCompactBtn("×", () => CloseRequested?.Invoke(), minW: 26);
        DockPanel.SetDock(closeBtn, Dock.Right);
        header.Children.Add(closeBtn);
        var titleWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleWrap.Children.Add(new TextBlock { Text = "✦ ", Foreground = TextGold, FontWeight = FontWeights.Bold, FontSize = FixedFontSize + 1, VerticalAlignment = VerticalAlignment.Center });
        _headerTitle = new TextBlock
        {
            Text = "哈基米设置",
            FontWeight = FontWeights.Bold,
            Foreground = TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        };
        titleWrap.Children.Add(_headerTitle);
        header.Children.Add(titleWrap);
        _stack.Children.Add(header);

        // Character size slider (settings window stays 100% stationary while PetWindow scales!)
        (_scaleSlider, _scaleVal) = AddSliderRow(_stack, "人物大小", 120, 340, 10, v =>
        {
            int sv = (int)Math.Round(v);
            if (_scaleVal != null) _scaleVal.Text = $"{sv}px";
            if (_isScaleThumbDragging)
                ScaleLivePreview?.Invoke(sv);
            else
                SettingMutated?.Invoke(s => s.Scale = sv);
        });
        _scaleSlider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) =>
        {
            _isScaleThumbDragging = true;
            ScaleDragStateChanged?.Invoke(true);
        }));
        _scaleSlider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) =>
        {
            _isScaleThumbDragging = false;
            int sv = (int)Math.Round(_scaleSlider.Value);
            ScaleDragStateChanged?.Invoke(false);
            ScaleDragCompleted?.Invoke(sv);
        }));

        _facingCombo = AddComboRow(_stack, "角色朝向", [
            ("自动朝向内侧", FacingMode.AutoInward),
            ("固定朝右", FacingMode.AlwaysRight),
            ("固定朝左", FacingMode.AlwaysLeft)
        ], val => SettingMutated?.Invoke(s => s.FacingMode = (FacingMode)val));

        _visibilityCombo = AddComboRow(_stack, "隐藏策略", [
            ("失焦/最小化隐藏", VisibilityMode.FollowForeground),
            ("仅最小化隐藏", VisibilityMode.HideOnMinimizeOnly),
            ("桌面常驻", VisibilityMode.AlwaysVisible)
        ], val => SettingMutated?.Invoke(s => s.VisibilityMode = (VisibilityMode)val));

        _budgetCombo = AddComboRow(_stack, "5h 提醒", [
            ("1M Token", 1_000_000L),
            ("2M Token", 2_000_000L),
            ("5M Token", 5_000_000L),
            ("10M Token", 10_000_000L),
            ("20M Token", 20_000_000L)
        ], val => SettingMutated?.Invoke(s => s.FiveHourTokenBudget = (long)val));

        _stack.Children.Add(MakeSep());

        // Character pack
        var packRow = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var packLbl = MakeRowLabel("角色包");
        DockPanel.SetDock(packLbl, Dock.Left);
        var openBtn = MakeCompactBtn("目录", () => OpenCharactersDirRequested?.Invoke());
        var importBtn = MakeCompactBtn("导入", () => ImportCharacterRequested?.Invoke());
        importBtn.Margin = new Thickness(4, 0, 4, 0);
        DockPanel.SetDock(openBtn, Dock.Right);
        DockPanel.SetDock(importBtn, Dock.Right);
        _packCombo = MakeStyledCombo();
        _packCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            if (_packCombo.SelectedItem is ComboBoxItem item && item.Tag is string id)
                SettingMutated?.Invoke(s => s.CharacterPack = id);
        };
        packRow.Children.Add(packLbl);
        packRow.Children.Add(openBtn);
        packRow.Children.Add(importBtn);
        packRow.Children.Add(_packCombo);
        _stack.Children.Add(packRow);

        // Sound + Audition + Custom Audio Folder + Volume
        var soundRow = new DockPanel { Margin = new Thickness(0, 3, 0, 2) };
        _chkSound = MakeCompactCheck("音效", v => SettingMutated?.Invoke(s => s.SoundEnabled = v));
        _chkSound.Margin = new Thickness(0, 0, 6, 0);
        DockPanel.SetDock(_chkSound, Dock.Left);
        var audioDirBtn = MakeCompactBtn("目录", () => OpenAudioDirRequested?.Invoke());
        var auditionBtn = MakeCompactBtn("试听", () => AuditionSoundRequested?.Invoke());
        auditionBtn.Margin = new Thickness(4, 0, 4, 0);
        DockPanel.SetDock(audioDirBtn, Dock.Right);
        DockPanel.SetDock(auditionBtn, Dock.Right);
        _soundSetCombo = MakeStyledCombo();
        _soundSetCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            if (_soundSetCombo.SelectedItem is ComboBoxItem ci && ci.Tag is string ss)
                SettingMutated?.Invoke(s => s.SoundSet = ss);
        };
        soundRow.Children.Add(_chkSound);
        soundRow.Children.Add(audioDirBtn);
        soundRow.Children.Add(auditionBtn);
        soundRow.Children.Add(_soundSetCombo);
        _stack.Children.Add(soundRow);

        (_volumeSlider, _volumeVal) = AddSliderRow(_stack, "音量", 0, 100, 5,
            v => SettingMutated?.Invoke(s => s.Volume = Math.Round(v / 100.0, 2)));

        _stack.Children.Add(MakeSep());

        // Checkboxes grid (2 columns)
        var checksGrid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        checksGrid.ColumnDefinitions.Add(new ColumnDefinition());
        checksGrid.ColumnDefinitions.Add(new ColumnDefinition());
        checksGrid.RowDefinitions.Add(new RowDefinition());
        checksGrid.RowDefinitions.Add(new RowDefinition());
        checksGrid.RowDefinitions.Add(new RowDefinition());

        _chkBubble = MakeCompactCheck("显示气泡", v => SettingMutated?.Invoke(s => s.BubbleOn = v));
        _chkStepCost = MakeCompactCheck("步骤弹用量", v => SettingMutated?.Invoke(s => s.ShowStepCostOnComplete = v));
        _chkSnap = MakeCompactCheck("边缘磁吸", v => SettingMutated?.Invoke(s => s.SnapEnabled = v));
        _chkReducedMotion = MakeCompactCheck("减少动画", v => SettingMutated?.Invoke(s => s.ReducedMotion = v));
        _chkClickThrough = MakeCompactCheck("穿透锁(Alt)", v => SettingMutated?.Invoke(s => s.ClickThroughLocked = v));

        Grid.SetRow(_chkBubble, 0); Grid.SetColumn(_chkBubble, 0);
        Grid.SetRow(_chkStepCost, 0); Grid.SetColumn(_chkStepCost, 1);
        Grid.SetRow(_chkSnap, 1); Grid.SetColumn(_chkSnap, 0);
        Grid.SetRow(_chkReducedMotion, 1); Grid.SetColumn(_chkReducedMotion, 1);
        Grid.SetRow(_chkClickThrough, 2); Grid.SetColumn(_chkClickThrough, 0);
        checksGrid.Children.Add(_chkBubble);
        checksGrid.Children.Add(_chkStepCost);
        checksGrid.Children.Add(_chkSnap);
        checksGrid.Children.Add(_chkReducedMotion);
        checksGrid.Children.Add(_chkClickThrough);
        _stack.Children.Add(checksGrid);

        // Footer action buttons
        var btnRow = new Grid { Margin = new Thickness(0, 8, 0, 2) };
        btnRow.ColumnDefinitions.Add(new ColumnDefinition());
        btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        btnRow.ColumnDefinitions.Add(new ColumnDefinition());
        var resetBtn = MakeCompactBtn("重置左下角", () => ResetPositionRequested?.Invoke());
        var logBtn = MakeCompactBtn("打开日志", () => OpenLogsDirRequested?.Invoke());
        Grid.SetColumn(resetBtn, 0);
        Grid.SetColumn(logBtn, 2);
        btnRow.Children.Add(resetBtn);
        btnRow.Children.Add(logBtn);
        _stack.Children.Add(btnRow);

        _footerVer = new TextBlock
        {
            Text = "antigravity-hakimi-pet · v1.0.0",
            FontSize = 12,
            Foreground = TextMuted,
            Opacity = 0.72,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 2)
        };
        _stack.Children.Add(_footerVer);

        _card = new Border
        {
            Width = FixedWidthDip,
            Margin = new Thickness(ShadowPadDip),
            Background = bgBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1.8),
            CornerRadius = new CornerRadius(14),
            Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(0x78, 0x83, 0xF5),
                Opacity = 0.34,
                BlurRadius = 18,
                ShadowDepth = 3
            },
            Resources = DarkGlassResources,
            Child = _stack
        };

        Content = _card;
        ApplyTypography(FixedFontSize);

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Win32Native.ApplyPetExtendedStyle(_hwnd, clickThrough: false, allowActivate: true);
        };
    }

    public void ShowAtPhysicalPosition(int cardLeftPx, int cardTopPx, double dpiScale)
    {
        int padPx = (int)Math.Round(ShadowPadDip * dpiScale);
        int winLeftPx = cardLeftPx - padPx;
        int winTopPx = cardTopPx - padPx;

        Left = winLeftPx / dpiScale;
        Top = winTopPx / dpiScale;

        if (!IsVisible)
        {
            Show();
        }
        if (_hwnd == IntPtr.Zero) _hwnd = new WindowInteropHelper(this).Handle;
        Win32Native.ApplyPetExtendedStyle(_hwnd, clickThrough: false, allowActivate: true);
        Win32Native.SetWindowPos(
            _hwnd,
            Win32Native.HWND_TOPMOST,
            winLeftPx, winTopPx, 0, 0,
            Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER);
    }

    public void HidePanel()
    {
        if (IsVisible) Hide();
    }

    public void EnsureAbovePet()
    {
        if (!IsVisible || _hwnd == IntPtr.Zero) return;
        Win32Native.SetWindowPos(
            _hwnd,
            Win32Native.HWND_TOPMOST,
            0, 0, 0, 0,
            Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER);
    }

    public void PlaceAboveHostWithoutTopmost(IntPtr hostHwnd)
    {
        if (!IsVisible || _hwnd == IntPtr.Zero || hostHwnd == IntPtr.Zero) return;
        Win32Native.PlaceAboveHostWithoutTopmost(_hwnd, hostHwnd);
    }

    public void Sync(PetSettings settings, IReadOnlyList<CharacterPackInfo> packs, IReadOnlyList<SoundSetOption> soundSets)
    {
        _suppressEvents = true;
        try
        {
            _scaleSlider.Value = settings.Scale;
            _scaleVal.Text = $"{settings.Scale}px";

            int vPct = (int)Math.Round(settings.Volume * 100);
            _volumeSlider.Value = vPct;
            _volumeVal.Text = $"{vPct}%";

            SelectTag(_facingCombo, settings.FacingMode);
            SelectTag(_visibilityCombo, settings.VisibilityMode);
            SelectTag(_budgetCombo, settings.FiveHourTokenBudget);

            _packCombo.Items.Clear();
            ComboBoxItem? selPack = null;
            foreach (var p in packs)
            {
                var item = new ComboBoxItem { Content = p.Name, Tag = p.Id };
                _packCombo.Items.Add(item);
                if (string.Equals(p.Id, settings.CharacterPack, StringComparison.OrdinalIgnoreCase))
                    selPack = item;
            }
            _packCombo.SelectedItem = selPack ?? (_packCombo.Items.Count > 0 ? _packCombo.Items[0] : null);

            _chkSound.IsChecked = settings.SoundEnabled;
            _soundSetCombo.Items.Clear();
            ComboBoxItem? selSound = null;
            foreach (var so in soundSets)
            {
                var item = new ComboBoxItem { Content = so.Label, Tag = so.Id };
                _soundSetCombo.Items.Add(item);
                if (string.Equals(so.Id, settings.SoundSet, StringComparison.OrdinalIgnoreCase))
                    selSound = item;
            }
            _soundSetCombo.SelectedItem = selSound ?? (_soundSetCombo.Items.Count > 0 ? _soundSetCombo.Items[0] : null);

            _chkBubble.IsChecked = settings.BubbleOn;
            _chkStepCost.IsChecked = settings.ShowStepCostOnComplete;
            _chkSnap.IsChecked = settings.SnapEnabled;
            _chkReducedMotion.IsChecked = settings.ReducedMotion;
            _chkClickThrough.IsChecked = settings.ClickThroughLocked;
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void ApplyTypography(int fontSize)
    {
        _headerTitle.FontSize = fontSize + 1.5;
        double labelW = Math.Round(fontSize * 4.5 + 6);
        double valW = Math.Round(fontSize * 3.2 + 4);
        double comboH = fontSize + 13.0;

        foreach (var l in _rowLabels) { l.FontSize = fontSize; l.Width = labelW; }
        foreach (var v in _valLabels) { v.FontSize = fontSize - 1; v.Width = valW; }
        foreach (var cb in _combos) { cb.FontSize = fontSize - 1; cb.Height = comboH; }
        foreach (var ck in _checks) { ck.FontSize = fontSize - 0.5; }
        foreach (var btn in _buttons) { btn.FontSize = fontSize - 1; }
    }

    private (Slider, TextBlock) AddSliderRow(Panel parent, string label, double min, double max, double step, Action<double> onChanged)
    {
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var lbl = MakeRowLabel(label);
        DockPanel.SetDock(lbl, Dock.Left);
        var valTxt = new TextBlock { Foreground = TextPrimary, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        _valLabels.Add(valTxt);
        DockPanel.SetDock(valTxt, Dock.Right);

        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            SmallChange = step,
            LargeChange = step * 2,
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0)
        };
        slider.ValueChanged += (_, _) => { if (!_suppressEvents) onChanged(slider.Value); };

        row.Children.Add(lbl);
        row.Children.Add(valTxt);
        row.Children.Add(slider);
        parent.Children.Add(row);
        return (slider, valTxt);
    }

    private ComboBox AddComboRow(Panel parent, string label, (string text, object tag)[] items, Action<object> onSelected)
    {
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var lbl = MakeRowLabel(label);
        DockPanel.SetDock(lbl, Dock.Left);
        var cb = MakeStyledCombo();
        foreach (var (text, tag) in items) cb.Items.Add(new ComboBoxItem { Content = text, Tag = tag });
        cb.SelectionChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            if (cb.SelectedItem is ComboBoxItem ci && ci.Tag != null) onSelected(ci.Tag);
        };
        row.Children.Add(lbl);
        row.Children.Add(cb);
        parent.Children.Add(row);
        return cb;
    }

    private ComboBox MakeStyledCombo()
    {
        var cb = new ComboBox { Padding = new Thickness(7, 2, 7, 2) };
        _combos.Add(cb);
        return cb;
    }

    private static void SelectTag(ComboBox cb, object value)
    {
        foreach (ComboBoxItem item in cb.Items)
        {
            if (Equals(item.Tag, value)) { cb.SelectedItem = item; return; }
        }
    }

    private TextBlock MakeRowLabel(string text)
    {
        var tb = new TextBlock { Text = text, Foreground = TextLabel, VerticalAlignment = VerticalAlignment.Center };
        _rowLabels.Add(tb);
        return tb;
    }

    private CheckBox MakeCompactCheck(string text, Action<bool> onChanged)
    {
        var chk = new CheckBox { Content = text, Foreground = TextPrimary, Margin = new Thickness(0, 3, 0, 3), VerticalContentAlignment = VerticalAlignment.Center };
        chk.Checked += (_, _) => { if (!_suppressEvents) onChanged(true); };
        chk.Unchecked += (_, _) => { if (!_suppressEvents) onChanged(false); };
        _checks.Add(chk);
        return chk;
    }

    private Button MakeCompactBtn(string text, Action onClick, double minW = 0)
    {
        var btn = new Button
        {
            Content = text,
            MinWidth = minW,
            Padding = new Thickness(8, 3, 8, 3),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        btn.Click += (_, _) => onClick();
        _buttons.Add(btn);
        return btn;
    }

    private static Border MakeSep()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0x55, 0x78, 0x83, 0xF5), 0.0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0x55, 0xEC, 0x8C, 0xE5), 1.0));
        return new Border { Height = 1, Background = g, Margin = new Thickness(0, 5, 0, 5) };
    }

    private static ResourceDictionary BuildThemeResources()
    {
        const string xaml = """
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <Style TargetType="Button">
    <Setter Property="Foreground" Value="#F3F1FF"/>
    <Setter Property="Background" Value="#387883F5"/>
    <Setter Property="BorderBrush" Value="#77886EE4"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                  BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="7" Padding="{TemplateBinding Padding}">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#66886EE4"/>
              <Setter TargetName="bd" Property="BorderBrush" Value="#CCEC8CE5"/>
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#887883F5"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="CheckBox">
    <Setter Property="Foreground" Value="#F3F1FF"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="CheckBox">
          <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
            <Border x:Name="box" Width="18" Height="18" CornerRadius="5" Background="#2D264E"
                    BorderBrush="#99886EE4" BorderThickness="1.4" Margin="0,0,7,0" VerticalAlignment="Center">
              <Path x:Name="chk" Data="M 3.5,9 L 7.5,13 L 14.5,5" Stroke="#FFFFFF" StrokeThickness="2.2"
                    StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round" Visibility="Collapsed"/>
            </Border>
            <ContentPresenter VerticalAlignment="Center"/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="box" Property="Background" Value="#7883F5"/>
              <Setter TargetName="box" Property="BorderBrush" Value="#EC8CE5"/>
              <Setter TargetName="chk" Property="Visibility" Value="Visible"/>
            </Trigger>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="box" Property="BorderBrush" Value="#EC8CE5"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ComboBoxItem">
    <Setter Property="Foreground" Value="#F3F1FF"/>
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="Padding" Value="8,5"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ComboBoxItem">
          <Border x:Name="bd" Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}" CornerRadius="5" Margin="2,1">
            <ContentPresenter/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsHighlighted" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#667883F5"/>
            </Trigger>
            <Trigger Property="IsSelected" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#55EC8CE5"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ComboBox">
    <Setter Property="Foreground" Value="#F3F1FF"/>
    <Setter Property="Background" Value="#CC2D264E"/>
    <Setter Property="BorderBrush" Value="#88886EE4"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ComboBox">
          <Grid>
            <ToggleButton x:Name="ToggleButton" Focusable="False" ClickMode="Press"
                          IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}">
              <ToggleButton.Template>
                <ControlTemplate TargetType="ToggleButton">
                  <Border x:Name="bd" Background="#CC2D264E" BorderBrush="#88886EE4" BorderThickness="1" CornerRadius="6">
                    <Grid>
                      <Grid.ColumnDefinitions>
                        <ColumnDefinition/>
                        <ColumnDefinition Width="22"/>
                      </Grid.ColumnDefinitions>
                      <Path Grid.Column="1" Data="M 0,0 L 4.5,4.5 L 9,0" Stroke="#C9C3EC" StrokeThickness="1.6"
                            HorizontalAlignment="Center" VerticalAlignment="Center" StrokeStartLineCap="Round" StrokeEndLineCap="Round"/>
                    </Grid>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                      <Setter TargetName="bd" Property="BorderBrush" Value="#CCEC8CE5"/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible="False" Content="{TemplateBinding SelectionBoxItem}"
                              ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"
                              Margin="8,0,24,0" VerticalAlignment="Center" HorizontalAlignment="Left"/>
            <Popup x:Name="Popup" Placement="Bottom" IsOpen="{TemplateBinding IsDropDownOpen}"
                   AllowsTransparency="True" Focusable="False" PopupAnimation="Fade">
              <Border MinWidth="{TemplateBinding ActualWidth}" MaxHeight="220" Margin="0,3,0,0"
                      Background="#F5241E42" BorderBrush="#AA886EE4" BorderThickness="1.2" CornerRadius="8" Padding="2">
                <ScrollViewer VerticalScrollBarVisibility="Auto">
                  <ItemsPresenter/>
                </ScrollViewer>
              </Border>
            </Popup>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="Slider">
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Slider">
          <Grid VerticalAlignment="Center" Height="20">
            <Border Height="6" CornerRadius="3" Background="#4D7883F5" VerticalAlignment="Center"/>
            <Track x:Name="PART_Track">
              <Track.DecreaseRepeatButton>
                <RepeatButton Command="Slider.DecreaseLarge">
                  <RepeatButton.Template>
                    <ControlTemplate TargetType="RepeatButton">
                      <Border Height="6" CornerRadius="3" VerticalAlignment="Center">
                        <Border.Background>
                          <LinearGradientBrush StartPoint="0,0.5" EndPoint="1,0.5">
                            <GradientStop Color="#7883F5" Offset="0"/>
                            <GradientStop Color="#EC8CE5" Offset="1"/>
                          </LinearGradientBrush>
                        </Border.Background>
                      </Border>
                    </ControlTemplate>
                  </RepeatButton.Template>
                </RepeatButton>
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command="Slider.IncreaseLarge" Opacity="0"/>
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb Width="15" Height="15" Cursor="Hand">
                  <Thumb.Template>
                    <ControlTemplate TargetType="Thumb">
                      <Ellipse Fill="#FFFFFF" Stroke="#EC8CE5" StrokeThickness="2.2"/>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>
""";
        return (ResourceDictionary)XamlReader.Parse(xaml);
    }
}
