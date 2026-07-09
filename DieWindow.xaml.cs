using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using DiceWidget.Models;
using DiceWidget.Services;

namespace DiceWidget;

/// A single die instance. The Dice Box spawns one of these per menu click, so
/// there can be any number of them open on the desktop at once - each one is
/// fully independent (own physics, own state, own die type fixed at spawn).
public partial class DieWindow : Window
{
    private enum WidgetState
    {
        Falling,   // initial drop from screen-center at launch
        Idle,      // at rest, waiting to be picked up
        Dragging,  // being held by the mouse
        Rolling,   // in the air / bouncing after a flick
        Settling   // brief "thud" animation right after coming to rest
    }

    // ---- Tuning constants --------------------------------------------
    // All starting values - tweak by feel once this is actually running.
    private const double Gravity = 2600.0;          // DIU/sec^2
    private const double Restitution = 0.42;        // fraction of speed kept per bounce
    private const double MinBounceSpeed = 55.0;      // below this on an axis, stop bouncing on it
    private const double SettleSpeed = 40.0;         // overall speed under which we call it "at rest"
    private const double RollingFriction = 3.5;      // per-second damping of horizontal speed while skidding on the floor
    private const double DieCollisionRestitution = 0.55; // fraction of speed kept when two dice bounce off each other
    private const double BoxCollisionRestitution = 0.5;  // fraction of speed kept when a die bounces off the Dice Box
    private const double MinCollisionBounceSpeed = 30.0; // below this closing speed, a die/box collision only separates positions, no bounce - prevents resting contact from jittering forever
    private const double RotationFactor = 0.35;      // deg of in-plane spin per DIU/sec of X velocity, per second - this is what makes it spin the direction it's moving
    private const double FlipFactor = 0.015;         // radians of "flip phase" per DIU/sec of overall speed, per second - drives the foreshortening squash below
    private const double FlickSensitivity = 1.0;     // multiplier applied to the measured flick velocity
    private const double MinFlickSpeed = 90.0;       // below this, treat it as a plain click/gentle set-down (no reroll)
    private const int FaceCycleIntervalMs = 90;      // how often the shown number flickers while tumbling
    private const int DragSampleWindowMs = 120;      // how far back we look to measure flick speed

    private WidgetState _state = WidgetState.Falling;
    private readonly DieType _currentDieType; // fixed for the lifetime of this window - chosen back in the Dice Box
    private DieStyle _currentStyle = DieStyle.Galaxy; // changeable any time via this die's own "Style" submenu
    private int _pendingResult; // decided the instant the die is flicked; only *revealed* once it settles

    private Vector _velocity;
    private Rect _bounds; // current monitor's work area, in DIU - set at launch and again at each release
    private double _flipPhase; // radians; ScaleX = cos(_flipPhase) fakes a foreshortening "flip" without needing a real 3D/projection transform

    private Point _dragGrabOffset;
    private readonly List<(Point ScreenPos, double TimeMs)> _dragSamples = new();

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastFrameSeconds;
    private double _lastFaceCycleMs;
    private bool _renderingHooked;

    // Every DieWindow registers itself here so any die can check for collisions
    // against every other one currently on the desktop. Only ever touched from
    // the UI thread (WPF's render/dispatcher loop is single-threaded), so a
    // plain List needs no locking.
    private static readonly List<DieWindow> ActiveDice = new();

    public DieWindow(DieType dieType)
    {
        InitializeComponent();

        _currentDieType = dieType;
        _pendingResult = (int)dieType; // arbitrary sane default before the first roll ever happens
        ApplyDieShape();
        ApplyDieStyle();

        Loaded += DieWindow_Loaded;
        Closed += (_, _) =>
        {
            StopRenderLoop();
            ActiveDice.Remove(this); // defensive cleanup if this die is removed mid-roll
        };
    }

    // ---- Startup --------------------------------------------------------

    private void DieWindow_Loaded(object sender, RoutedEventArgs e)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        _bounds = ScreenService.GetPrimaryWorkArea(dpi.DpiScaleX, dpi.DpiScaleY);

        Left = _bounds.Left + (_bounds.Width - Width) / 2.0;
        Top = _bounds.Top + (_bounds.Height - Height) / 2.0;

        _velocity = new Vector(0, 0);
        _state = WidgetState.Falling;
        StartRenderLoop();

        // Only added to the registry once positioned, so no other die can ever
        // see this one at a garbage pre-layout location.
        ActiveDice.Add(this);
    }

    // ---- Die shape --------------------------------------------------------

    private void ApplyDieShape()
    {
        DieOutline.Points = DieShapeService.GetOutline(_currentDieType, DieBody.Width);
        FaceText.Text = "1";
    }

    // ---- Die style (skin) --------------------------------------------------

    /// Repaints the die body for the currently selected style. Shape (which
    /// polygon) and type-count (how many faces) never change here - only the
    /// fill, outline color, and text color. FaceGlowEffect's color is primed
    /// here too (it stays at Opacity 0 until PlayLandingGlow pulses it).
    private void ApplyDieStyle()
    {
        DieOutline.Fill = DieStyleService.GetFill(_currentStyle);
        DieOutline.Stroke = DieStyleService.GetOutlineStroke(_currentStyle, _currentDieType);
        FaceText.Foreground = DieStyleService.GetTextForeground(_currentStyle);

        DieBodyEffect.Color = Colors.Black;
        DieBodyEffect.BlurRadius = 18;
        DieBodyEffect.ShadowDepth = 5;
        DieBodyEffect.Opacity = 0.3;

        FaceGlowEffect.Color = DieStyleService.GetGlowColor(_currentStyle);
    }

    private void StyleMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem clicked || clicked.Tag is not string tag) return;
        if (!Enum.TryParse<DieStyle>(tag, out var style)) return;

        _currentStyle = style;
        ApplyDieStyle();

        // MenuItem has no built-in radio-group support, so keep the flat
        // list of style entries in the context menu acting like one by hand:
        // only the just-clicked entry stays checked. Filtering by "Tag
        // parses as a DieStyle" distinguishes style entries from Remove.
        foreach (var item in DieContextMenu.Items.OfType<MenuItem>())
        {
            if (item.Tag is string itemTag && Enum.TryParse<DieStyle>(itemTag, out _))
            {
                item.IsChecked = ReferenceEquals(item, clicked);
            }
        }
    }

    // ---- Render loop ------------------------------------------------------

    private void StartRenderLoop()
    {
        if (_renderingHooked) return;
        _lastFrameSeconds = _clock.Elapsed.TotalSeconds;
        CompositionTarget.Rendering += OnRendering;
        _renderingHooked = true;
    }

    private void StopRenderLoop()
    {
        if (!_renderingHooked) return;
        CompositionTarget.Rendering -= OnRendering;
        _renderingHooked = false;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        double nowSeconds = _clock.Elapsed.TotalSeconds;
        double dt = nowSeconds - _lastFrameSeconds;
        _lastFrameSeconds = nowSeconds;
        if (dt <= 0) return;
        if (dt > 0.05) dt = 0.05; // clamp big gaps (e.g. the machine briefly hiccups) so physics doesn't jump

        switch (_state)
        {
            case WidgetState.Falling:
                StepFalling(dt);
                break;
            case WidgetState.Rolling:
                StepRolling(dt);
                break;
        }
    }

    // ---- Falling: the initial drop from screen-center -------------------

    private void StepFalling(double dt)
    {
        _velocity.Y += Gravity * dt;
        double newTop = Top + _velocity.Y * dt;
        double floor = _bounds.Bottom - Height;
        bool settled = false;

        if (newTop >= floor)
        {
            newTop = floor;
            if (Math.Abs(_velocity.Y) > MinBounceSpeed)
            {
                _velocity.Y = -_velocity.Y * Restitution;
            }
            else
            {
                _velocity = new Vector(0, 0);
                settled = true;
            }
        }

        Top = newTop;
        ResolveDieCollisions(); // a freshly-dropping die can land on/bump one already on the desktop
        ResolveBoxCollision();  // ...or land on/bump the Dice Box itself

        if (settled)
        {
            EnterIdle();
        }
    }

    // ---- Rolling: bouncing around after a flick --------------------------

    private void StepRolling(double dt)
    {
        var v = _velocity;
        v.Y += Gravity * dt;

        double newLeft = Left + v.X * dt;
        double newTop = Top + v.Y * dt;

        double leftLimit = _bounds.Left;
        double rightLimit = _bounds.Right - Width;
        if (newLeft < leftLimit)
        {
            newLeft = leftLimit;
            v.X = -v.X * Restitution;
        }
        else if (newLeft > rightLimit)
        {
            newLeft = rightLimit;
            v.X = -v.X * Restitution;
        }

        // Top edge: a hard enough upward flick could otherwise send the die
        // sailing off the top of the monitor entirely. Bounce it back down
        // like any other wall - there's no "resting against the ceiling"
        // state, gravity always wins eventually, so a plain reflection is
        // enough (unlike the floor below, which needs the extra settle check).
        double topLimit = _bounds.Top;
        double floor = _bounds.Bottom - Height;
        bool onFloor = false;

        if (newTop < topLimit)
        {
            newTop = topLimit;
            v.Y = -v.Y * Restitution;
        }
        else if (newTop >= floor)
        {
            newTop = floor;
            onFloor = true;
            v.Y = Math.Abs(v.Y) > MinBounceSpeed ? -v.Y * Restitution : 0;

            double damping = Math.Max(0, 1 - RollingFriction * dt);
            v.X *= damping;
        }

        Left = newLeft;
        Top = newTop;
        _velocity = v;

        // Checked after the wall-bounce above but before reading speed/velocity
        // below, so a die-to-die or die-to-box hit this frame is fully
        // reflected in what the rest of this method (rotation, flip, settle
        // check) sees.
        ResolveDieCollisions();
        ResolveBoxCollision();

        double speed = Math.Sqrt(_velocity.X * _velocity.X + _velocity.Y * _velocity.Y);

        // In-plane spin tracks horizontal velocity directly, so it visibly
        // spins the direction it's moving (reverses when it bounces back).
        DieRotate.Angle = (DieRotate.Angle + _velocity.X * dt * RotationFactor) % 360.0;

        // WPF on .NET (Core) doesn't support UIElement.Projection (the old
        // PlaneProjection 2.5D trick isn't available here - confirmed by an
        // actual build error, not just a guess), so the "it's tumbling, not
        // just spinning flat" look is faked a different way: continuously
        // squash the width via cos() of an accumulating phase. As ScaleX
        // sweeps through zero the die appears to turn edge-on and flip back
        // out the other side, which reads as tumbling even though it's still
        // a flat 2D transform under the hood.
        _flipPhase += speed * dt * FlipFactor;
        DieScale.ScaleX = Math.Cos(_flipPhase);

        double nowMs = _clock.Elapsed.TotalMilliseconds;
        if (nowMs - _lastFaceCycleMs > FaceCycleIntervalMs)
        {
            _lastFaceCycleMs = nowMs;
            FaceText.Text = RandomFaceForCurrentDie().ToString();
        }

        if (onFloor && speed < SettleSpeed)
        {
            EnterSettling();
        }
    }

    private int RandomFaceForCurrentDie() => Random.Shared.Next(1, (int)_currentDieType + 1);

    // ---- Die-to-die collisions --------------------------------------------

    /// Checks this die against every other active die (treating each as a
    /// circle sized to its window) and resolves any overlap: pushes the pair
    /// apart, then - if they're actually closing in on each other rather than
    /// just resting in contact - swaps their velocity along the collision
    /// normal (a standard equal-mass elastic-collision shortcut), damped by
    /// DieCollisionRestitution. A die that gets hit while at rest wakes back
    /// up via ReceiveCollision below, rather than sitting there immovable.
    private void ResolveDieCollisions()
    {
        double radius = Width / 2.0;
        double cx1 = Left + radius;
        double cy1 = Top + radius;

        foreach (var other in ActiveDice)
        {
            if (ReferenceEquals(other, this)) continue;
            // Don't physics-fight a die the user is actively holding, and skip
            // the brief post-roll settle animation rather than interrupting it.
            if (other._state == WidgetState.Dragging || other._state == WidgetState.Settling) continue;

            double otherRadius = other.Width / 2.0;
            double cx2 = other.Left + otherRadius;
            double cy2 = other.Top + otherRadius;

            double dx = cx2 - cx1;
            double dy = cy2 - cy1;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            double minDistance = radius + otherRadius;

            if (distance <= 0.0001 || distance >= minDistance) continue; // not touching

            double nx = dx / distance;
            double ny = dy / distance;

            // Separate them so they no longer overlap, split evenly between the two.
            double overlap = minDistance - distance;
            Left -= nx * overlap / 2.0;
            Top -= ny * overlap / 2.0;
            other.Left += nx * overlap / 2.0;
            other.Top += ny * overlap / 2.0;
            cx1 = Left + radius;
            cy1 = Top + radius;

            // Only bounce if they're actually approaching along the collision
            // normal with enough speed to matter. This used to trigger on ANY
            // closing speed (>= 0), which meant two dice merely resting
            // against each other - closing speed hovering near zero from
            // frame to frame - kept getting a tiny elastic kick every single
            // frame, and that kick was often just enough to nudge them back
            // into contact and repeat forever: visible as constant jitter,
            // and since a jittering die's speed rarely settles under
            // SettleSpeed, it stays stuck in Rolling and never becomes Idle
            // (Idle is required before you can pick it up - see
            // Window_MouseLeftButtonDown - so this is also why jittering
            // dice were hard to grab). Below MinCollisionBounceSpeed, treat
            // it as resting contact: the positional separation above still
            // happens every frame (so they still push apart), but skip the
            // velocity bounce/wake-up entirely so nothing keeps re-injecting
            // motion.
            Vector otherVelocity = other._velocity;
            double relativeNormalSpeed = (otherVelocity.X - _velocity.X) * nx + (otherVelocity.Y - _velocity.Y) * ny;
            if (relativeNormalSpeed >= -MinCollisionBounceSpeed) continue;

            double v1n = _velocity.X * nx + _velocity.Y * ny;
            double v2n = otherVelocity.X * nx + otherVelocity.Y * ny;
            double v1nNew = v2n * DieCollisionRestitution;
            double v2nNew = v1n * DieCollisionRestitution;

            _velocity += new Vector(nx, ny) * (v1nNew - v1n);
            other.ReceiveCollision(otherVelocity + new Vector(nx, ny) * (v2nNew - v2n));
        }
    }

    private void ReceiveCollision(Vector newVelocity)
    {
        _velocity = newVelocity;

        if (_state == WidgetState.Idle)
        {
            // Getting hit while at rest wakes this die back up so it actually
            // reacts to the impact instead of just sitting there immovable.
            _state = WidgetState.Rolling;
            StartRenderLoop();
        }
    }

    // ---- Die-vs-box collision -----------------------------------------------

    /// The Dice Box has no gravity or physics of its own - it's a static
    /// rectangle that dice bounce off of, same idea as the screen edges but
    /// shaped like a box instead of the whole monitor. Standard circle-vs-AABB
    /// check: find the closest point on the box rectangle to this die's
    /// circle center, and if that point is closer than the die's radius,
    /// they're overlapping. Only this die moves in response - the box never
    /// gets pushed, since nothing here ever changes its Left/Top.
    private void ResolveBoxCollision()
    {
        var box = DiceBoxWindow.Instance;
        if (box is null) return;

        double radius = Width / 2.0;
        double cx = Left + radius;
        double cy = Top + radius;

        // The box window is deliberately bigger than the hexagon it draws
        // (extra margin for the startup glow's blur), so collide against
        // the hex's actual visible bounds, not the raw window rectangle -
        // otherwise dice would bounce off empty space near the corners.
        double boxLeft = box.Left + DiceBoxWindow.HexCenterX - DiceBoxWindow.HexHalfWidth;
        double boxTop = box.Top + DiceBoxWindow.HexCenterY - DiceBoxWindow.HexHalfHeight;
        double boxRight = box.Left + DiceBoxWindow.HexCenterX + DiceBoxWindow.HexHalfWidth;
        double boxBottom = box.Top + DiceBoxWindow.HexCenterY + DiceBoxWindow.HexHalfHeight;

        double closestX = Math.Clamp(cx, boxLeft, boxRight);
        double closestY = Math.Clamp(cy, boxTop, boxBottom);

        double dx = cx - closestX;
        double dy = cy - closestY;
        double distance = Math.Sqrt(dx * dx + dy * dy);

        if (distance >= radius) return; // not touching

        double nx, ny;
        if (distance > 0.0001)
        {
            nx = dx / distance;
            ny = dy / distance;
        }
        else
        {
            // Center is exactly on (or inside) the box edge/corner - pick some
            // direction rather than dividing by zero. Pushing straight up is a
            // reasonable default since that's the common "landed on top" case.
            nx = 0;
            ny = -1;
        }

        // Push the die out by the overlap amount. The box doesn't move.
        double overlap = radius - distance;
        Left += nx * overlap;
        Top += ny * overlap;

        // Only reflect velocity if the die is actually moving into the box
        // with enough speed to matter - same MinCollisionBounceSpeed
        // reasoning as the die-die collision above (a die resting against
        // the box shouldn't get a tiny elastic kick every single frame).
        double vDotN = _velocity.X * nx + _velocity.Y * ny;
        if (vDotN >= -MinCollisionBounceSpeed) return;

        _velocity -= new Vector(nx, ny) * ((1 + BoxCollisionRestitution) * vDotN);
    }

    // ---- State transitions ------------------------------------------------

    private void EnterIdle()
    {
        StopRenderLoop();
        _state = WidgetState.Idle;
    }

    private void EnterSettling()
    {
        StopRenderLoop();
        _state = WidgetState.Settling;
        _velocity = new Vector(0, 0);

        // Reveal the result that was actually decided back at the moment of the flick.
        FaceText.Text = _pendingResult.ToString();

        _flipPhase = 0;
        DieScale.ScaleX = 1; // clear the flip-squash before the settle pulse below takes over

        var straighten = new DoubleAnimation
        {
            To = 0,
            Duration = TimeSpan.FromMilliseconds(180),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        straighten.Completed += (_, _) => EnterIdle();
        DieRotate.BeginAnimation(RotateTransform.AngleProperty, straighten);

        var thud = new DoubleAnimationUsingKeyFrames();
        thud.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
        thud.KeyFrames.Add(new LinearDoubleKeyFrame(1.05, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(80))));
        thud.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160))));
        DieScale.BeginAnimation(ScaleTransform.ScaleXProperty, thud);
        DieScale.BeginAnimation(ScaleTransform.ScaleYProperty, thud);

        if (DieStyleService.HasLandingGlow(_currentStyle))
        {
            PlayLandingGlow();
        }
    }

    /// The revealed number glows briefly right as it lands, then fades back
    /// to normal - same "quick rise, brief hold, fade to normal" shape as the
    /// Dice Box's startup glow, just triggered per-roll instead of once at
    /// launch. Gated by DieStyleService.HasLandingGlow so future styles can
    /// opt out of it.
    ///
    /// Pulses TWO effects: a tight halo right on the numeral (FaceGlowEffect)
    /// plus a bigger, more obvious glow around the whole die body
    /// (DieBodyEffect, briefly recolored from its normal black elevation
    /// shadow to the style's glow color) - a glow on just a ~39pt numeral
    /// alone turned out too subtle to notice, so the whole-body pulse is
    /// what actually makes this readable as "the die is glowing."
    private void PlayLandingGlow()
    {
        var textGlow = new DoubleAnimationUsingKeyFrames();
        textGlow.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        textGlow.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180))));
        textGlow.KeyFrames.Add(new LinearDoubleKeyFrame(0.85, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(600))));
        textGlow.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1600))));
        FaceGlowEffect.BeginAnimation(DropShadowEffect.OpacityProperty, textGlow);

        Color glowColor = DieStyleService.GetGlowColor(_currentStyle);

        var bodyColor = new ColorAnimationUsingKeyFrames();
        bodyColor.KeyFrames.Add(new LinearColorKeyFrame(Colors.Black, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        bodyColor.KeyFrames.Add(new LinearColorKeyFrame(glowColor, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180))));
        bodyColor.KeyFrames.Add(new LinearColorKeyFrame(glowColor, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(600))));
        bodyColor.KeyFrames.Add(new LinearColorKeyFrame(Colors.Black, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1600))));
        DieBodyEffect.BeginAnimation(DropShadowEffect.ColorProperty, bodyColor);

        var bodyBlur = new DoubleAnimationUsingKeyFrames();
        bodyBlur.KeyFrames.Add(new LinearDoubleKeyFrame(18, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        bodyBlur.KeyFrames.Add(new LinearDoubleKeyFrame(30, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180))));
        bodyBlur.KeyFrames.Add(new LinearDoubleKeyFrame(30, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(600))));
        bodyBlur.KeyFrames.Add(new LinearDoubleKeyFrame(18, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1600))));
        DieBodyEffect.BeginAnimation(DropShadowEffect.BlurRadiusProperty, bodyBlur);

        var bodyOpacity = new DoubleAnimationUsingKeyFrames();
        bodyOpacity.KeyFrames.Add(new LinearDoubleKeyFrame(0.3, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        bodyOpacity.KeyFrames.Add(new LinearDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180))));
        bodyOpacity.KeyFrames.Add(new LinearDoubleKeyFrame(0.8, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(600))));
        bodyOpacity.KeyFrames.Add(new LinearDoubleKeyFrame(0.3, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1600))));
        DieBodyEffect.BeginAnimation(DropShadowEffect.OpacityProperty, bodyOpacity);
    }

    // ---- Mouse: drag + flick ----------------------------------------------

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_state != WidgetState.Idle) return; // ignore clicks mid-fall/mid-roll

        _state = WidgetState.Dragging;
        CaptureMouse();

        _dragGrabOffset = e.GetPosition(this);
        _dragSamples.Clear();
        RecordDragSample();

        e.Handled = true;
    }

    private void Window_MouseMove(object sender, MouseEventArgs e)
    {
        if (_state != WidgetState.Dragging) return;

        Point mouseScreen = PointToScreen(e.GetPosition(this));
        Left = mouseScreen.X - _dragGrabOffset.X;
        Top = mouseScreen.Y - _dragGrabOffset.Y;

        RecordDragSample();
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_state != WidgetState.Dragging) return;

        ReleaseMouseCapture();
        RecordDragSample();

        Vector flick = ComputeFlickVelocity();

        // Lock in which monitor's bounds apply based on where the die
        // actually was at the moment of release - needed either way: a real
        // flick bounces within these bounds, and a gentle release still
        // needs to know which floor to drop onto.
        var dpi = VisualTreeHelper.GetDpi(this);
        Point centerScreen = PointToScreen(new Point(Width / 2.0, Height / 2.0));
        _bounds = ScreenService.GetWorkAreaForPoint(centerScreen, dpi.DpiScaleX, dpi.DpiScaleY);

        if (flick.Length < MinFlickSpeed)
        {
            // Not a real flick - just a plain click, or a drag that got set
            // down gently. This should behave like picking up a physical die
            // and setting it down somewhere else: it doesn't change which
            // face is up. So no new result is decided and FaceText is left
            // completely alone - gravity still applies (it drops straight
            // down to the floor, or onto whatever's in the way, from
            // wherever it was released) via the same Falling state used for
            // the initial spawn-drop, but that path never touches the face,
            // unlike a real roll (EnterSettling, below).
            _velocity = new Vector(0, 0);
            _state = WidgetState.Falling;
            StartRenderLoop();
            return;
        }

        _velocity = flick * FlickSensitivity;

        // Clear any animations left over from a previous settle. Once BeginAnimation
        // has touched a property, WPF holds that animation's final value with
        // higher priority than a plain assignment forever after - so without this,
        // the per-frame spin/flip updates in StepRolling silently stop taking
        // effect after the very first roll. Passing null removes the animation and
        // hands control back to plain property assignment.
        DieRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        DieScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        DieRotate.Angle = 0;
        DieScale.ScaleX = 1;
        _flipPhase = 0;

        // Decide the result NOW, before the animation plays - the tumble is just
        // visual flair, never something that could land on the "wrong" number.
        _pendingResult = RandomFaceForCurrentDie();

        _state = WidgetState.Rolling;
        StartRenderLoop();
    }

    private void RecordDragSample()
    {
        Point screenPos = PointToScreen(Mouse.GetPosition(this));
        double nowMs = _clock.Elapsed.TotalMilliseconds;
        _dragSamples.Add((screenPos, nowMs));

        double cutoff = nowMs - DragSampleWindowMs;
        _dragSamples.RemoveAll(s => s.TimeMs < cutoff);
    }

    private Vector ComputeFlickVelocity()
    {
        if (_dragSamples.Count < 2) return new Vector(0, 0);

        var first = _dragSamples[0];
        var last = _dragSamples[^1];
        double dtSeconds = (last.TimeMs - first.TimeMs) / 1000.0;
        if (dtSeconds <= 0.001) return new Vector(0, 0);

        Vector delta = last.ScreenPos - first.ScreenPos;
        return delta / dtSeconds;
    }

    // ---- Context menu -------------------------------------------------

    private void RemoveMenuItem_Click(object sender, RoutedEventArgs e)
    {
        Close(); // only this die - the app and any other dice are unaffected
    }
}
