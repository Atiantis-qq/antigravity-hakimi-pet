using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Hakimi.App;

/// <summary>
/// 100% original hand-coded CC0/MIT vector placeholder cat rendered purely with WPF shapes.
/// Zero third-party artwork or restricted AI derivatives.
/// </summary>
internal sealed class PlaceholderCatVisual
{
    private readonly Canvas _canvas;
    private readonly UIElement _eyesIdle;
    private readonly UIElement _eyesBlink;
    private readonly UIElement _eyesProud;
    private readonly UIElement _eyesCrying;
    private readonly UIElement _mouthNormal;
    private readonly UIElement _mouthCrying;

    public FrameworkElement Root => _canvas;

    public PlaceholderCatVisual()
    {
        _canvas = new Canvas { Width = 220, Height = 200, Background = Brushes.Transparent };

        var ink = new SolidColorBrush(Color.FromRgb(0x27, 0x23, 0x44));
        var hoodFill = new LinearGradientBrush(
            Color.FromRgb(0x88, 0x94, 0xFA),
            Color.FromRgb(0x6D, 0x5E, 0xD8),
            90);
        var innerEar = new SolidColorBrush(Color.FromRgb(0xF5, 0xA8, 0xD8));
        var faceFill = new SolidColorBrush(Color.FromRgb(0xFF, 0xFA, 0xF5));
        var cheekFill = new SolidColorBrush(Color.FromArgb(0x99, 0xF3, 0x8F, 0xB8));
        var goldFill = new SolidColorBrush(Color.FromRgb(0xEF, 0xB8, 0x3F));
        var scarfFill = new SolidColorBrush(Color.FromRgb(0x3D, 0x4C, 0x99));

        // Left ear outer + inner
        _canvas.Children.Add(MakePoly([(48, 78), (34, 24), (88, 48)], hoodFill, ink, 4));
        _canvas.Children.Add(MakePoly([(52, 68), (44, 36), (76, 52)], innerEar, null, 0));

        // Right ear outer + inner
        _canvas.Children.Add(MakePoly([(172, 78), (186, 24), (132, 48)], hoodFill, ink, 4));
        _canvas.Children.Add(MakePoly([(168, 68), (176, 36), (144, 52)], innerEar, null, 0));

        // Shoulders / cute bust silhouette
        var body = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 42,196 C 46,154 74,142 110,142 C 146,142 174,154 178,196 Z"),
            Fill = hoodFill,
            Stroke = ink,
            StrokeThickness = 4,
            StrokeLineJoin = PenLineJoin.Round
        };
        _canvas.Children.Add(body);

        // Scarf / collar accent
        var scarf = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 74,146 Q 110,166 146,146 L 140,162 Q 110,176 80,162 Z"),
            Fill = scarfFill,
            Stroke = ink,
            StrokeThickness = 3
        };
        _canvas.Children.Add(scarf);

        // Head dome
        var head = new Ellipse
        {
            Width = 144,
            Height = 122,
            Fill = hoodFill,
            Stroke = ink,
            StrokeThickness = 4
        };
        Canvas.SetLeft(head, 38);
        Canvas.SetTop(head, 36);
        _canvas.Children.Add(head);

        // Inner face oval
        var face = new Ellipse
        {
            Width = 114,
            Height = 92,
            Fill = faceFill,
            Stroke = ink,
            StrokeThickness = 3
        };
        Canvas.SetLeft(face, 53);
        Canvas.SetTop(face, 56);
        _canvas.Children.Add(face);

        // Bangs tuft
        _canvas.Children.Add(MakePoly([(76, 56), (92, 76), (108, 56), (122, 78), (142, 56), (136, 46), (82, 46)], hoodFill, ink, 3));

        // 4-point star hairpin (original vector)
        var starPin = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 150,52 L 154,60 L 162,64 L 154,68 L 150,76 L 146,68 L 138,64 L 146,60 Z"),
            Fill = goldFill,
            Stroke = ink,
            StrokeThickness = 2
        };
        _canvas.Children.Add(starPin);

        // Blush cheeks
        AddEllipse(64, 110, 18, 10, cheekFill);
        AddEllipse(138, 110, 18, 10, cheekFill);

        // Cute whisker marks
        AddLine(56, 104, 42, 101, ink, 2.5);
        AddLine(56, 114, 42, 116, ink, 2.5);
        AddLine(164, 104, 178, 101, ink, 2.5);
        AddLine(164, 114, 178, 116, ink, 2.5);

        // --- Expression Layer 1: Idle eyes ---
        var idleGroup = new Canvas();
        AddEye(idleGroup, 78, 92, ink);
        AddEye(idleGroup, 126, 92, ink);
        _eyesIdle = idleGroup;
        _canvas.Children.Add(_eyesIdle);

        // --- Expression Layer 2: Blink eyes ---
        var blinkGroup = new Canvas { Visibility = Visibility.Collapsed };
        blinkGroup.Children.Add(MakeStrokePath("M 74,102 Q 86,110 98,102", ink, 3.5));
        blinkGroup.Children.Add(MakeStrokePath("M 122,102 Q 134,110 146,102", ink, 3.5));
        _eyesBlink = blinkGroup;
        _canvas.Children.Add(_eyesBlink);

        // --- Expression Layer 3: Proud eyes (^ ^) ---
        var proudGroup = new Canvas { Visibility = Visibility.Collapsed };
        proudGroup.Children.Add(MakeStrokePath("M 74,104 Q 86,88 98,104", ink, 4));
        proudGroup.Children.Add(MakeStrokePath("M 122,104 Q 134,88 146,104", ink, 4));
        _eyesProud = proudGroup;
        _canvas.Children.Add(_eyesProud);

        // --- Expression Layer 4: Crying / Worry eyes (> <) ---
        var cryGroup = new Canvas { Visibility = Visibility.Collapsed };
        cryGroup.Children.Add(MakeStrokePath("M 75,93 L 94,101 L 75,109", ink, 3.8));
        cryGroup.Children.Add(MakeStrokePath("M 145,93 L 126,101 L 145,109", ink, 3.8));
        var tearLeft = new Ellipse { Width = 9, Height = 13, Fill = new SolidColorBrush(Color.FromRgb(0x6D, 0xC6, 0xFF)) };
        Canvas.SetLeft(tearLeft, 72); Canvas.SetTop(tearLeft, 111);
        cryGroup.Children.Add(tearLeft);
        _eyesCrying = cryGroup;
        _canvas.Children.Add(_eyesCrying);

        // Mouths
        _mouthNormal = MakeStrokePath("M 100,118 Q 105,124 110,118 Q 115,124 120,118", ink, 3);
        _mouthCrying = MakeStrokePath("M 101,124 Q 110,116 119,124", ink, 3);
        _mouthCrying.Visibility = Visibility.Collapsed;
        _canvas.Children.Add(_mouthNormal);
        _canvas.Children.Add(_mouthCrying);
    }

    public void SetExpression(string expression)
    {
        _eyesIdle.Visibility = expression == "idle" ? Visibility.Visible : Visibility.Collapsed;
        _eyesBlink.Visibility = expression == "blink" ? Visibility.Visible : Visibility.Collapsed;
        _eyesProud.Visibility = expression == "proud" ? Visibility.Visible : Visibility.Collapsed;
        _eyesCrying.Visibility = expression == "crying" ? Visibility.Visible : Visibility.Collapsed;

        bool sad = expression == "crying";
        _mouthNormal.Visibility = sad ? Visibility.Collapsed : Visibility.Visible;
        _mouthCrying.Visibility = sad ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddEllipse(double left, double top, double w, double h, Brush fill)
    {
        var e = new Ellipse { Width = w, Height = h, Fill = fill };
        Canvas.SetLeft(e, left); Canvas.SetTop(e, top);
        _canvas.Children.Add(e);
    }

    private void AddLine(double x1, double y1, double x2, double y2, Brush stroke, double thickness)
    {
        _canvas.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = stroke, StrokeThickness = thickness, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
    }

    private static void AddEye(Canvas parent, double left, double top, Brush ink)
    {
        var outer = new Ellipse { Width = 18, Height = 20, Fill = ink };
        Canvas.SetLeft(outer, left); Canvas.SetTop(outer, top);
        parent.Children.Add(outer);

        var shine = new Ellipse { Width = 6, Height = 6, Fill = Brushes.White };
        Canvas.SetLeft(shine, left + 4); Canvas.SetTop(shine, top + 3);
        parent.Children.Add(shine);

        var mini = new Ellipse { Width = 3, Height = 3, Fill = new SolidColorBrush(Color.FromRgb(0xC2, 0xCC, 0xFF)) };
        Canvas.SetLeft(mini, left + 11); Canvas.SetTop(mini, top + 12);
        parent.Children.Add(mini);
    }

    private static Polygon MakePoly((double X, double Y)[] pts, Brush fill, Brush? stroke, double thickness)
    {
        var col = new PointCollection();
        foreach (var (x, y) in pts) col.Add(new Point(x, y));
        return new Polygon
        {
            Points = col,
            Fill = fill,
            Stroke = stroke,
            StrokeThickness = thickness,
            StrokeLineJoin = PenLineJoin.Round
        };
    }

    private static System.Windows.Shapes.Path MakeStrokePath(string data, Brush stroke, double thickness)
    {
        return new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(data),
            Stroke = stroke,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round
        };
    }

    public static UIElement BuildThinkingDotsEffect()
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var brush = new SolidColorBrush(Color.FromRgb(0x78, 0x83, 0xF5));
        var border = new SolidColorBrush(Color.FromRgb(0x25, 0x3A, 0x7B));
        for (int i = 0; i < 3; i++)
        {
            sp.Children.Add(new Ellipse
            {
                Width = 9, Height = 9, Fill = brush, Stroke = border, StrokeThickness = 1.5,
                Margin = new Thickness(2, 0, 2, 0)
            });
        }
        return sp;
    }

    public static UIElement BuildSparkleEffect()
        => new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 14,0 L 18,10 L 28,14 L 18,18 L 14,28 L 10,18 L 0,14 L 10,10 Z"),
            Fill = new SolidColorBrush(Color.FromRgb(0xEF, 0xB8, 0x3F)),
            Stroke = new SolidColorBrush(Color.FromRgb(0x25, 0x3A, 0x7B)),
            StrokeThickness = 1.8
        };

    public static UIElement BuildTeardropEffect()
        => new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 9,0 C 9,0 18,11 18,16 A 9,9 0 1 1 0,16 C 0,11 9,0 9,0 Z"),
            Fill = new SolidColorBrush(Color.FromRgb(0x72, 0xC8, 0xFF)),
            Stroke = new SolidColorBrush(Color.FromRgb(0x25, 0x3A, 0x7B)),
            StrokeThickness = 1.6
        };

    public static UIElement BuildHeartEffect()
        => new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 12,21 C 12,21 2,14 2,7 A 5,5 0 0 1 12,5 A 5,5 0 0 1 22,7 C 22,14 12,21 12,21 Z"),
            Fill = new SolidColorBrush(Color.FromRgb(0xEC, 0x8C, 0xE5)),
            Stroke = new SolidColorBrush(Color.FromRgb(0x25, 0x3A, 0x7B)),
            StrokeThickness = 1.6
        };
}
