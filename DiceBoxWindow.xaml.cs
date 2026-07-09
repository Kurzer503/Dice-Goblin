using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using DiceWidget.Models;
using DiceWidget.Services;
using Shapes = System.Windows.Shapes;

namespace DiceWidget;

/// The spawner / menu anchor. Doesn't roll and doesn't hold a reference to any
/// particular die - right-click picks a type and spawns a brand-new DieWindow
/// every time, so you can have as many dice out on the desktop at once as you
/// want (e.g. three separate d6 for a damage roll). Draggable like the dice
/// are, but has no physics of its own. Visually it's a hexagonal wood tray
/// with a carved vine-and-leaf inlay border; dice bounce off its edges too
/// (see DieWindow.ResolveBoxCollision), even though the box itself has no
/// gravity or physics.
public partial class DiceBoxWindow : Window
{
    // Dice check against this to bounce off the box's edges like a static
    // obstacle - the box itself has no physics, it's just a rectangle other
    // things can collide with. Set once positioned (mirrors how a DieWindow
    // only joins DieWindow.ActiveDice after its own layout is settled), and
    // cleared on close so a stale reference can't outlive the window.
    public static DiceBoxWindow? Instance { get; private set; }

    // Canvas-space center and half-extents of the outer hex - shared by
    // every shape builder below so the outer hex, inner hex, border, and
    // leaves all agree on the same coordinate system. Ported straight from
    // a browser-validated HTML/SVG mockup (with the box re-centered in a
    // slightly larger window so the startup glow effect has room to blur
    // without getting clipped by the window edge).
    //
    // Exposed publicly (not just `private const`) so DieWindow's box
    // collision can use the hexagon's actual visible bounds instead of the
    // full window rectangle - the window is deliberately bigger than the
    // hex (for the glow's blur margin), so colliding against the raw
    // Width/Height would make dice bounce off empty space near the corners.
    public const double HexCenterX = 160;
    public const double HexCenterY = 150;
    public const double HexHalfWidth = 110;
    public const double HexHalfHeight = 120;

    private const double CenterX = HexCenterX;
    private const double CenterY = HexCenterY;

    // Must be bumped alongside DiceWidget.csproj's <Version> on every real
    // release - this is what gets compared against each GitHub release's
    // tag name to decide whether an update is available. If these two
    // drift apart, the update check just gets quietly wrong (either it
    // never offers an update it should, or keeps offering one that's
    // already installed) rather than crashing, so it's easy to forget.
    private const string AppVersion = "1.0.0";

    private Shapes.Polygon _vineBorder = null!;
    private Canvas _inlayGroup = null!;
    private DropShadowEffect _inlayGlow = null!;
    private TextBlock _nameText = null!;

    private bool _isDragging;
    private Point _dragGrabOffset;

    // Blocks dragging and re-spawning while an update is being downloaded
    // and swapped in - the box is about to get yanked out from under the
    // user (new exe, imminent restart), so letting them keep interacting
    // with it in the meantime would just be confusing.
    private bool _isUpdating;

    public DiceBoxWindow()
    {
        InitializeComponent();
        BuildBoxVisual();

        Loaded += DiceBoxWindow_Loaded;
        Closed += (_, _) => Instance = null;
    }

    private async void DiceBoxWindow_Loaded(object sender, RoutedEventArgs e)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var bounds = ScreenService.GetPrimaryWorkArea(dpi.DpiScaleX, dpi.DpiScaleY);

        double defaultLeft = bounds.Left + (bounds.Width - Width) / 2.0;
        double defaultTop = bounds.Top + (bounds.Height - Height) / 2.0;

        // Restore last session's position if we have one and it's still
        // plausible - falls back to centered if this is the first launch,
        // the settings file is missing/corrupt, or the saved spot would now
        // be off-screen (e.g. a monitor got unplugged since last time).
        var settings = SettingsService.Load();
        if (settings?.BoxLeft is double savedLeft && settings?.BoxTop is double savedTop && IsOnAnyScreen(savedLeft, savedTop))
        {
            Left = savedLeft;
            Top = savedTop;
        }
        else
        {
            Left = defaultLeft;
            Top = defaultTop;
        }

        Instance = this;
        PlayIntroAnimation();

        // Fire-and-await, not fire-and-forget: if a newer release is out
        // there, this swaps the exe and shuts the app down partway through
        // the intro animation playing - which is fine, the animation is
        // just cosmetic and doesn't need to finish. Wrapped in its own
        // try/catch inside CheckForUpdateAsync/UpdateService so a flaky
        // network or a GitHub API hiccup can never crash startup.
        await CheckForUpdateAsync();
    }

    // ---- Auto-update ------------------------------------------------------

    /// Checks GitHub for a newer release; if one exists, downloads it and
    /// hands off to a helper script that swaps the exe once this process
    /// exits, then relaunches it. Every failure path (no update, network
    /// error, download failure) just quietly leaves the widget running as
    /// normal - a failed update check is never user-facing.
    private async Task CheckForUpdateAsync()
    {
        var info = await UpdateService.CheckForUpdateAsync(AppVersion);
        if (info == null) return;

        LogService.Log($"Update: v{info.Version} available, downloading...");
        BeginUpdatingUi();

        bool prepared = await UpdateService.DownloadAndPrepareUpdateAsync(info.DownloadUrl);
        if (!prepared)
        {
            // Download/prep failed after we'd already shown the overlay -
            // undo that so the widget goes back to being usable rather than
            // stuck looking like it's updating forever.
            EndUpdatingUi();
            return;
        }

        // The helper script is now waiting for this exact process to exit
        // before it can move the new exe into place - shutting down here is
        // what actually lets the swap happen.
        Application.Current.Shutdown();
    }

    /// Dims the box and blocks dragging/spawning while a download is in
    /// flight - see UpdateOverlay in the XAML for the visual itself.
    private void BeginUpdatingUi()
    {
        _isUpdating = true;
        SpawnMenu.IsEnabled = false;
        UpdateOverlay.Visibility = Visibility.Visible;
    }

    private void EndUpdatingUi()
    {
        _isUpdating = false;
        SpawnMenu.IsEnabled = true;
        UpdateOverlay.Visibility = Visibility.Collapsed;
    }

    private static bool IsOnAnyScreen(double left, double top)
    {
        double virtLeft = SystemParameters.VirtualScreenLeft;
        double virtTop = SystemParameters.VirtualScreenTop;
        double virtRight = virtLeft + SystemParameters.VirtualScreenWidth;
        double virtBottom = virtTop + SystemParameters.VirtualScreenHeight;

        // A little slack so it just needs to be roughly on-screen, not
        // perfectly inside the exact virtual bounds.
        const double slack = 50;
        return left >= virtLeft - slack && left <= virtRight - slack
            && top >= virtTop - slack && top <= virtBottom - slack;
    }

    private void SaveBoxPosition()
    {
        SettingsService.Save(new AppSettings { BoxLeft = Left, BoxTop = Top });
    }

    // ---- Visual construction -----------------------------------------

    private void BuildBoxVisual()
    {
        var outerHex = new Shapes.Polygon
        {
            Points = ToPointCollection(BoxShapeService.HexPoints(CenterX, CenterY, 110, 120)),
            Fill = WoodBrush(dark: true),
            Stroke = new SolidColorBrush(Color.FromRgb(0x1C, 0x0F, 0x08)),
            StrokeThickness = 2
        };

        var innerHex = new Shapes.Polygon
        {
            Points = ToPointCollection(BoxShapeService.HexPoints(CenterX, CenterY, 95, 104)),
            Fill = WoodBrush(dark: false),
            Stroke = new SolidColorBrush(Color.FromRgb(0x3A, 0x24, 0x15)),
            StrokeThickness = 1.5
        };

        BoxCanvas.Children.Add(outerHex);
        BoxCanvas.Children.Add(innerHex);
        BoxCanvas.Children.Add(BuildGrainLines());

        // The border + leaves live together in one Canvas (NOT a Grid - Grid
        // ignores Canvas.Left/Top on its children and would stack every leaf
        // on top of each other in the middle of its one implicit cell) so a
        // single DropShadowEffect on that Canvas gives both a shared glow -
        // same DropShadowEffect-as-a-glow trick used for a die's landing
        // glow (DieWindow.PlayLandingGlow).
        _inlayGroup = new Canvas { Width = 320, Height = 300 };
        _inlayGlow = new DropShadowEffect
        {
            Color = Color.FromRgb(0xFF, 0xD9, 0x7A),
            BlurRadius = 16,
            ShadowDepth = 0,
            Opacity = 0
        };
        _inlayGroup.Effect = _inlayGlow;

        _vineBorder = new Shapes.Polygon
        {
            Points = ToPointCollection(BoxShapeService.VineBorderPoints(CenterX, CenterY)),
            Fill = Brushes.Transparent,
            Stroke = new SolidColorBrush(Color.FromRgb(0xE4, 0xDD, 0xC4)),
            StrokeThickness = 1.8,
            StrokeLineJoin = PenLineJoin.Round
        };
        _inlayGroup.Children.Add(_vineBorder);

        foreach (var (center, angleDeg) in BoxShapeService.LeafClusters(CenterX, CenterY))
        {
            var leaf = new Shapes.Ellipse
            {
                Width = 20,
                Height = 8,
                Fill = Brushes.Transparent,
                Stroke = new SolidColorBrush(Color.FromRgb(0xE4, 0xDD, 0xC4)),
                StrokeThickness = 1.8,
                Opacity = 0, // starts hidden - blooms in during PlayIntroAnimation
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(angleDeg)
            };
            Canvas.SetLeft(leaf, center.X - leaf.Width / 2.0);
            Canvas.SetTop(leaf, center.Y - leaf.Height / 2.0);
            _inlayGroup.Children.Add(leaf);
        }

        // The center of the border was left deliberately open for this -
        // same cream tone as the vine border/leaves so it reads as carved
        // into the wood rather than pasted on top, and it lives in
        // _inlayGroup so it shares that group's single DropShadowEffect
        // (the gold glow pulse) and blooms in with the leaves on startup
        // instead of just popping in.
        _nameText = new TextBlock
        {
            // TextBlock has no CharacterSpacing property in WPF (that one's
            // a build error waiting to happen - it doesn't exist on this
            // type), so letter-spacing is faked the old-fashioned way: real
            // spaces between characters, tighter than the word gap so the
            // two words still read as separate. Single space per letter
            // (not double) and a slightly smaller font than the first pass -
            // that first pass had the D and N overlapping the vine border
            // itself, so this trades a little visual boldness for reliably
            // fitting inside the (now also widened) border with margin.
            Text = "D I C E    G O B L I N",
            FontFamily = new FontFamily("Segoe UI Semibold"),
            FontSize = 14,
            TextAlignment = TextAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(0xE4, 0xDD, 0xC4)),
            Width = 170,
            Opacity = 0 // starts hidden - blooms in during PlayIntroAnimation, same as the leaves
        };
        Canvas.SetLeft(_nameText, CenterX - _nameText.Width / 2.0);
        Canvas.SetTop(_nameText, CenterY - 10);
        _inlayGroup.Children.Add(_nameText);

        BoxCanvas.Children.Add(_inlayGroup);
    }

    private static LinearGradientBrush WoodBrush(bool dark)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        if (dark)
        {
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x4A, 0x2C, 0x17), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x2A, 0x16, 0x0C), 1));
        }
        else
        {
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x9C, 0x6B, 0x3E), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x7A, 0x4F, 0x2C), 0.5));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x5C, 0x3A, 0x1E), 1));
        }
        return brush;
    }

    /// A handful of faint wavy vertical strokes to suggest wood grain
    /// without needing an actual texture image.
    private UIElement BuildGrainLines()
    {
        var group = new Canvas { IsHitTestVisible = false };
        double[] offsets = { -70, -40, -10, 20, 50, 80 };
        for (int i = 0; i < offsets.Length; i++)
        {
            double x = CenterX + offsets[i];
            double wobble = (i % 2 == 0) ? 7 : -7;
            var path = new Shapes.Path
            {
                Data = Geometry.Parse($"M {x},{CenterY - 102} Q {x + wobble},{CenterY} {x},{CenterY + 102}"),
                Stroke = new SolidColorBrush(Color.FromRgb(0x2A, 0x16, 0x0C)),
                StrokeThickness = 1,
                Opacity = 0.14
            };
            group.Children.Add(path);
        }
        return group;
    }

    private static PointCollection ToPointCollection(Point[] points)
    {
        var pc = new PointCollection();
        foreach (var p in points) pc.Add(p);
        return pc;
    }

    // ---- Startup animation ---------------------------------------------

    /// The glowing vine border traces itself in, the leaf clusters bloom in
    /// partway through (while the glow is still active), then the glow
    /// fades back out - leaving the plain carved-looking inlay behind, same
    /// as it'll look every time after this point.
    private void PlayIntroAnimation()
    {
        double thickness = _vineBorder.StrokeThickness;
        double perimeter = BoxShapeService.PolygonPerimeter(BoxShapeService.VineBorderPoints(CenterX, CenterY));
        double dashLength = perimeter / thickness;

        // Standard "draw the line in" trick: one dash exactly as long as the
        // whole outline, one gap the same length, then animate the offset
        // from a full dash-length (nothing visible) down to zero (fully drawn).
        _vineBorder.StrokeDashArray = new DoubleCollection { dashLength, dashLength };
        _vineBorder.StrokeDashOffset = dashLength;

        var trace = new DoubleAnimation
        {
            From = dashLength,
            To = 0,
            Duration = TimeSpan.FromMilliseconds(1300),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        _vineBorder.BeginAnimation(Shapes.Shape.StrokeDashOffsetProperty, trace);

        var bloom = new DoubleAnimation
        {
            From = 0,
            To = 1,
            BeginTime = TimeSpan.FromMilliseconds(900),
            Duration = TimeSpan.FromMilliseconds(500),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        foreach (var child in _inlayGroup.Children)
        {
            // Everything except the vine border itself blooms via opacity -
            // the leaves AND the "DICE GOBLIN" name fade in together partway
            // through the border's trace-reveal.
            if (child is Shapes.Ellipse or TextBlock)
            {
                ((UIElement)child).BeginAnimation(UIElement.OpacityProperty, bloom);
            }
        }

        // The glow ramps up right as the trace starts (so the line looks
        // like it's glowing while it draws itself), holds through the leaf
        // bloom, peaks once everything is fully revealed, then fades back
        // to zero - "goes back to wood with a normal inlay."
        var glowPulse = new DoubleAnimationUsingKeyFrames();
        glowPulse.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        glowPulse.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150))));
        glowPulse.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1300))));
        glowPulse.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1700))));
        glowPulse.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2800))));
        _inlayGlow.BeginAnimation(DropShadowEffect.OpacityProperty, glowPulse);
    }

    // ---- Dragging -------------------------------------------------------

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_isUpdating) return;

        _isDragging = true;
        CaptureMouse();
        _dragGrabOffset = e.GetPosition(this);
        e.Handled = true;
    }

    private void Window_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;

        Point mouseScreen = PointToScreen(e.GetPosition(this));
        Left = mouseScreen.X - _dragGrabOffset.X;
        Top = mouseScreen.Y - _dragGrabOffset.Y;
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        ReleaseMouseCapture();
        SaveBoxPosition();
    }

    // ---- Context menu -----------------------------------------------------

    private void SpawnMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem clicked || clicked.Tag is not string tag) return;
        if (!Enum.TryParse<DieType>(tag, out var type)) return;

        var die = new DieWindow(type);
        die.Show();
    }

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
    {
        // Closes the box AND every currently-spawned die - this is the one
        // true "quit everything" action. Individual dice get "Remove"
        // instead, which only closes that one window.
        Application.Current.Shutdown();
    }
}
