using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Hakimi.App;

/// <summary>
/// 1:1 WPF Storyboard port of the 91-line gemini-widget.css motion keyframes,
/// with DesiredFrameRate throttling on ambient loops and zero-CPU pause when hidden.
/// </summary>
internal sealed class PetAnimator
{
    private readonly FrameworkElement _target;
    private readonly ScaleTransform _scale;
    private readonly RotateTransform _rotate;
    private readonly TranslateTransform _translate;

    private Storyboard? _activeStoryboard;
    private string _currentState = "idle";
    private bool _reducedMotion;
    private bool _paused;

    public PetAnimator(FrameworkElement target)
    {
        _target = target;
        _scale = new ScaleTransform(1.0, 1.0);
        _rotate = new RotateTransform(0.0);
        _translate = new TranslateTransform(0.0, 0.0);

        var group = new TransformGroup();
        group.Children.Add(_scale);
        group.Children.Add(_rotate);
        group.Children.Add(_translate);

        _target.RenderTransformOrigin = new Point(0.5, 1.0);
        _target.RenderTransform = group;
    }

    public void SetReducedMotion(bool reduced)
    {
        if (_reducedMotion == reduced) return;
        _reducedMotion = reduced;
        ApplyState(_currentState);
    }

    public void SetPaused(bool paused)
    {
        if (_paused == paused) return;
        _paused = paused;
        if (_paused)
        {
            StopActive();
        }
        else
        {
            ApplyState(_currentState);
        }
    }

    public void ApplyState(string stateName)
    {
        _currentState = stateName;
        StopActive();

        if (_paused || _reducedMotion)
        {
            ResetTransforms();
            return;
        }

        switch (stateName)
        {
            case "idle":
                StartStoryboard(BuildBreath(), desiredFps: 15);
                break;
            case "sleepy":
                StartStoryboard(BuildBreath(), desiredFps: 10);
                break;
            case "thinking":
                StartStoryboard(BuildPonder(), desiredFps: 18);
                break;
            case "success":
                StartStoryboard(BuildDuang(), desiredFps: 45);
                break;
            case "warning":
            case "error":
                StartStoryboard(BuildWorry(), desiredFps: 15);
                break;
            case "pressed":
            case "dragged":
                _scale.ScaleX = 1.018;
                _scale.ScaleY = 0.975;
                _rotate.Angle = 0;
                _translate.Y = 0;
                break;
            case "release":
                StartStoryboard(BuildRebound(), desiredFps: 60);
                break;
            case "petting":
                StartStoryboard(BuildNuzzle(), desiredFps: 30);
                break;
            default:
                ResetTransforms();
                break;
        }
    }

    private void StartStoryboard(Storyboard sb, int desiredFps)
    {
        Timeline.SetDesiredFrameRate(sb, desiredFps);
        _activeStoryboard = sb;
        sb.Begin(_target, isControllable: true);
    }

    private void StopActive()
    {
        if (_activeStoryboard != null)
        {
            try { _activeStoryboard.Stop(_target); } catch { }
            _activeStoryboard = null;
        }
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _rotate.BeginAnimation(RotateTransform.AngleProperty, null);
        _translate.BeginAnimation(TranslateTransform.YProperty, null);
    }

    private void ResetTransforms()
    {
        _scale.ScaleX = 1.0;
        _scale.ScaleY = 1.0;
        _rotate.Angle = 0.0;
        _translate.X = 0.0;
        _translate.Y = 0.0;
    }

    private static readonly PropertyPath PathScaleX = new("(UIElement.RenderTransform).(TransformGroup.Children)[0].(ScaleTransform.ScaleX)");
    private static readonly PropertyPath PathScaleY = new("(UIElement.RenderTransform).(TransformGroup.Children)[0].(ScaleTransform.ScaleY)");
    private static readonly PropertyPath PathAngle = new("(UIElement.RenderTransform).(TransformGroup.Children)[1].(RotateTransform.Angle)");
    private static readonly PropertyPath PathTransY = new("(UIElement.RenderTransform).(TransformGroup.Children)[2].(TranslateTransform.Y)");

    private Storyboard BuildBreath()
    {
        var sb = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        AddKeyFrames(sb, PathTransY, [(0, 0), (2100, -1.5), (4200, 0)], ease);
        AddKeyFrames(sb, PathScaleX, [(0, 1.0), (2100, 1.004), (4200, 1.0)], ease);
        AddKeyFrames(sb, PathScaleY, [(0, 1.0), (2100, 1.008), (4200, 1.0)], ease);
        return sb;
    }

    private Storyboard BuildPonder()
    {
        var sb = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        AddKeyFrames(sb, PathAngle, [(0, -0.7), (1600, 0.7), (3200, -0.7)], ease);
        AddKeyFrames(sb, PathTransY, [(0, 0), (1600, -1.5), (3200, 0)], ease);
        return sb;
    }

    private Storyboard BuildDuang()
    {
        var sb = new Storyboard();
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        AddKeyFrames(sb, PathTransY, [(0, 0), (130, 0), (310, -7.5), (504, 0), (720, 0)], ease);
        AddKeyFrames(sb, PathScaleX, [(0, 1.0), (130, 1.022), (310, 0.99), (504, 1.012), (720, 1.0)], ease);
        AddKeyFrames(sb, PathScaleY, [(0, 1.0), (130, 0.98), (310, 1.022), (504, 0.988), (720, 1.0)], ease);
        return sb;
    }

    private Storyboard BuildWorry()
    {
        var sb = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        AddKeyFrames(sb, PathAngle, [(0, -0.4), (1800, 0.4), (3600, -0.4)], ease);
        AddKeyFrames(sb, PathTransY, [(0, 0), (1800, 1.2), (3600, 0)], ease);
        return sb;
    }

    private Storyboard BuildRebound()
    {
        var sb = new Storyboard();
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        AddKeyFrames(sb, PathScaleX, [(0, 1.018), (200, 0.985), (364, 1.009), (560, 1.0)], ease);
        AddKeyFrames(sb, PathScaleY, [(0, 0.975), (200, 1.02), (364, 0.993), (560, 1.0)], ease);
        return sb;
    }

    private Storyboard BuildNuzzle()
    {
        var sb = new Storyboard();
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        AddKeyFrames(sb, PathAngle, [(0, 0), (400, -1.2), (1120, 1.2), (1600, 0)], ease);
        return sb;
    }

    private void AddKeyFrames(Storyboard sb, PropertyPath path, (int ms, double val)[] frames, IEasingFunction ease)
    {
        var anim = new DoubleAnimationUsingKeyFrames();
        foreach (var (ms, val) in frames)
        {
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(val, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), ease));
        }
        Storyboard.SetTarget(anim, _target);
        Storyboard.SetTargetProperty(anim, path);
        sb.Children.Add(anim);
    }
}
