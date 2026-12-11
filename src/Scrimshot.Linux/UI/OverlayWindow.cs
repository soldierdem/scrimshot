using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Scrimshot.Imaging;
using Scrimshot.Linux.Platform;

namespace Scrimshot.Linux.UI;

/// <summary>
/// Bir monitörü kaplayan yakalama penceresi: dondurulmuş görüntü, karartma, seçim, işaretleme ve araç çubuğu.
/// Seçim ve işaretlemeler bu monitörün görüntü bölgesinin fiziksel piksel uzayında tutulur.
/// </summary>
public sealed partial class OverlayWindow : Window
{
    private static readonly double[] StrokeLevels = [2, 4, 8];
    private static readonly double[] FontLevels = [14, 20, 30];
    private static readonly double[] StepRadiusLevels = [10, 13, 18];
    private static readonly int[] BlurLevels = [5, 9, 15];
    private static readonly int[] PixelLevels = [7, 11, 18];

    private static readonly IBrush DimBrush = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0));
    private static readonly IPen SelectionPen = new Pen(new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly Cursor CrossCursor = new(StandardCursorType.Cross);
    private static readonly Cursor MoveCursor = new(StandardCursorType.SizeAll);

    private readonly CaptureSession _session;
    private readonly ScreenInfo _screen;
    private readonly PixelRect _region;
    private readonly OverlaySurface _surface;
    private readonly Canvas _ui = new();
    private readonly AnnotationHistory _history = new();

    private Rect? _selection;
    private DragMode _drag;
    private Handle _handle;
    private Point _dragStartPx;
    private Rect _dragStartSelection;
    private Annotation? _active;
    private AnnotationTool _tool = AnnotationTool.Select;
    private Color _color = Forge.Palette[0];
    private int _level = 1;
    private double _kx = 1;
    private double _ky = 1;
    private bool _busy;
    private bool _picking;
    private bool _pickerExits;

    private TextBox? _textBox;
    private Point _textOriginPx;
    private double _textFontPx;

    /// <summary>Testlerde false yapılır (başsız platformda tam ekran boyutu yok).</summary>
    public static bool UseFullScreen { get; set; } = true;

    public OverlayWindow(CaptureSession session, ScreenInfo screen, PixelRect region)
    {
        _session = session;
        _screen = screen;
        _region = region;

        Title = "Scrimshot";
        SystemDecorations = SystemDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = screen.Bounds.Position;
        Width = screen.Bounds.Width / screen.Scaling;
        Height = screen.Bounds.Height / screen.Scaling;
        if (UseFullScreen)
        {
            WindowState = WindowState.FullScreen;
        }

        _surface = new OverlaySurface(this) { Cursor = CrossCursor, Focusable = true };
        var root = new Grid();
        root.Children.Add(_surface);
        root.Children.Add(_ui);
        Content = root;

        _surface.PointerPressed += OnSurfacePointerPressed;
        _surface.PointerMoved += OnSurfacePointerMoved;
        _surface.PointerReleased += OnSurfacePointerReleased;
        _surface.PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty)
            {
                UpdateScale();
                LayoutChrome();
            }
        };
        _history.Changed += () =>
        {
            UpdateUndoButtons();
            _surface.InvalidateVisual();
        };

        BuildChrome();
        Opened += (_, _) =>
        {
            Activate();
            _surface.Focus();
        };
    }

    private enum DragMode
    {
        None,
        Creating,
        Moving,
        Resizing,
        Drawing,
    }

    private enum Handle
    {
        None,
        TopLeft,
        Top,
        TopRight,
        Right,
        BottomRight,
        Bottom,
        BottomLeft,
        Left,
        Move,
    }

    /// <summary>Geçerli seçim (bu monitörün görüntü bölgesine göre fiziksel piksel).</summary>
    public Rect? Selection => _selection;

    public PixelRect ImageRegion => _region;

    public IReadOnlyList<Annotation> Annotations => _history.Items;

    /// <summary>Seçimi programla ayarlar (testler ve Ctrl+A).</summary>
    public void SetSelection(Rect selection)
    {
        _session.OnSelectionStarted(this);
        _selection = ClampToRegion(Snap(selection));
        ShowToolbar();
        _surface.InvalidateVisual();
    }

    public void AddAnnotation(Annotation annotation) => _history.Add(annotation);

    public void ClearSelection()
    {
        CancelText();
        _selection = null;
        _drag = DragMode.None;
        _active = null;
        _history.Clear();
        HidePalette();
        ShowHint();
        _surface.InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _textBox is not null)
        {
            return;
        }

        var target = _session.ActiveWindow is { } active && active != this && active.Selection is not null ? active : this;
        e.Handled = target.HandleKey(e.Key, e.KeyModifiers);
    }

    internal bool HandleKey(Key key, KeyModifiers mods)
    {
        if (_busy)
        {
            return key == Key.Escape;
        }

        var ctrl = mods.HasFlag(KeyModifiers.Control);
        var shift = mods.HasFlag(KeyModifiers.Shift);
        switch (key)
        {
            case Key.Escape:
                if (_picking && !_pickerExits)
                {
                    SetPicking(false);
                }
                else if (IsPaletteOpen)
                {
                    HidePalette();
                }
                else if (_drag != DragMode.None)
                {
                    CancelDrag();
                }
                else
                {
                    _session.Close();
                }

                return true;
            case Key.Enter:
            case Key.C when ctrl:
                CopyAndClose();
                return true;
            case Key.S when ctrl:
                SaveSelection();
                return true;
            case Key.P when ctrl:
                PinSelection();
                return true;
            case Key.T when ctrl:
                RecognizeText();
                return true;
            case Key.G when ctrl && shift:
                SearchText();
                return true;
            case Key.G when ctrl:
                SearchImage();
                return true;
            case Key.Z when ctrl && shift:
            case Key.Y when ctrl:
                _history.Redo();
                return true;
            case Key.Z when ctrl:
                _history.Undo();
                return true;
            case Key.A when ctrl:
                SetSelection(new Rect(0, 0, _region.Width, _region.Height));
                return true;
            case Key.Left or Key.Right or Key.Up or Key.Down:
                Nudge(key, shift ? 10 : 1, resize: ctrl);
                return true;
        }

        if (mods != KeyModifiers.None && mods != KeyModifiers.Shift)
        {
            return false;
        }

        if (key == Key.I)
        {
            SetPicking(!_picking);
            return true;
        }

        AnnotationTool? tool = key switch
        {
            Key.V => AnnotationTool.Select,
            Key.R => AnnotationTool.Rectangle,
            Key.A => AnnotationTool.Arrow,
            Key.L => AnnotationTool.Line,
            Key.P => AnnotationTool.Pen,
            Key.H => AnnotationTool.Highlighter,
            Key.T => AnnotationTool.Text,
            Key.N => AnnotationTool.Step,
            Key.B => AnnotationTool.Blur,
            Key.X => AnnotationTool.Pixelate,
            _ => null,
        };
        if (tool is { } t && _selection is not null)
        {
            SetTool(t);
            return true;
        }

        return false;
    }

    // ---------------------------------------------------------------- çizim

    private void UpdateScale()
    {
        var b = _surface.Bounds;
        if (b.Width > 0 && b.Height > 0)
        {
            _kx = _region.Width / b.Width;
            _ky = _region.Height / b.Height;
        }
    }

    private Point ToPx(Point dip) => new(dip.X * _kx, dip.Y * _ky);

    private Rect ToDip(Rect px) => new(px.X / _kx, px.Y / _ky, px.Width / _kx, px.Height / _ky);

    private Point ToDip(Point px) => new(px.X / _kx, px.Y / _ky);

    internal void RenderSurface(DrawingContext ctx)
    {
        var size = _surface.Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        using (ctx.PushTransform(Matrix.CreateScale(1 / _kx, 1 / _ky)))
        {
            ctx.DrawImage(_session.Bitmap, new Rect(_region.X, _region.Y, _region.Width, _region.Height), new Rect(0, 0, _region.Width, _region.Height));
            if (_selection is { } s && s.Width > 0 && s.Height > 0)
            {
                using (ctx.PushClip(s))
                {
                    foreach (var a in _history.Items)
                    {
                        a.Render(ctx);
                    }

                    _active?.Render(ctx);
                }
            }
        }

        if (_selection is not { } sel)
        {
            ctx.DrawRectangle(DimBrush, null, new Rect(size));
            return;
        }

        var d = ToDip(sel);
        ctx.DrawRectangle(DimBrush, null, new Rect(0, 0, size.Width, Math.Max(0, d.Top)));
        ctx.DrawRectangle(DimBrush, null, new Rect(0, d.Bottom, size.Width, Math.Max(0, size.Height - d.Bottom)));
        ctx.DrawRectangle(DimBrush, null, new Rect(0, d.Top, Math.Max(0, d.Left), d.Height));
        ctx.DrawRectangle(DimBrush, null, new Rect(d.Right, d.Top, Math.Max(0, size.Width - d.Right), d.Height));
        ctx.DrawRectangle(null, SelectionPen, d.Deflate(0.5));

        if (!_busy && _drag is not DragMode.Creating and not DragMode.Drawing && _tool == AnnotationTool.Select && !_picking)
        {
            DrawHandles(ctx, d, size);
        }
    }

    /// <summary>Köşelerde köz turuncusu "L" braketler, kenar ortalarında kısa çubuklar (ekran kenarında içeri alınır).</summary>
    private static void DrawHandles(DrawingContext ctx, Rect d, Size size)
    {
        const double t = 3;
        const double len = 14;
        void Bar(double x, double y, double w, double h) =>
            ctx.DrawRectangle(Forge.AccentBrush, null, new Rect(Math.Clamp(x, 0, Math.Max(0, size.Width - w)), Math.Clamp(y, 0, Math.Max(0, size.Height - h)), w, h));

        Bar(d.Left - t, d.Top - t, len, t);
        Bar(d.Left - t, d.Top - t, t, len);
        Bar(d.Right - len + t, d.Top - t, len, t);
        Bar(d.Right, d.Top - t, t, len);
        Bar(d.Left - t, d.Bottom, len, t);
        Bar(d.Left - t, d.Bottom - len + t, t, len);
        Bar(d.Right - len + t, d.Bottom, len, t);
        Bar(d.Right, d.Bottom - len + t, t, len);

        if (d.Width > 60)
        {
            Bar(d.Center.X - 7, d.Top - t, 14, t);
            Bar(d.Center.X - 7, d.Bottom, 14, t);
        }

        if (d.Height > 60)
        {
            Bar(d.Left - t, d.Center.Y - 7, t, 14);
            Bar(d.Right, d.Center.Y - 7, t, 14);
        }
    }

    // ---------------------------------------------------------------- fare

    private void OnSurfacePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var point = e.GetCurrentPoint(_surface);
        var dip = point.Position;
        var px = ToPx(dip);

        if (point.Properties.IsRightButtonPressed)
        {
            if (_textBox is not null)
            {
                CancelText();
            }
            else if (_picking && !_pickerExits)
            {
                SetPicking(false);
            }
            else if (_selection is not null && _history.Items.Count == 0)
            {
                ClearSelection();
            }
            else
            {
                _session.Close();
            }

            e.Handled = true;
            return;
        }

        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        CommitText();
        HidePalette();
        e.Handled = true;

        if (_picking)
        {
            PickColor(px, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            return;
        }

        if (_selection is { } sel)
        {
            if (_tool != AnnotationTool.Select && sel.Contains(px))
            {
                BeginAnnotation(px, e.KeyModifiers);
                if (_drag == DragMode.Drawing)
                {
                    e.Pointer.Capture(_surface);
                }

                return;
            }

            if (_tool == AnnotationTool.Select && e.ClickCount == 2 && sel.Contains(px))
            {
                CopyAndClose();
                return;
            }

            var handle = _tool == AnnotationTool.Select ? HitHandle(dip) : Handle.None;
            if (handle != Handle.None)
            {
                _drag = handle == Handle.Move ? DragMode.Moving : DragMode.Resizing;
                _handle = handle;
                _dragStartPx = px;
                _dragStartSelection = sel;
                HideToolbar();
                e.Pointer.Capture(_surface);
                return;
            }

            if (_history.Items.Count > 0)
            {
                return; // İşaretlenmiş bir seçimi yanlışlıkla atmamak için dışarı tıklama yok sayılır.
            }
        }

        _session.OnSelectionStarted(this);
        _history.Clear();
        _drag = DragMode.Creating;
        _dragStartPx = ClampPoint(Snap(px));
        _selection = new Rect(_dragStartPx, new Size(0, 0));
        HideToolbar();
        HideHint();
        e.Pointer.Capture(_surface);
        _surface.InvalidateVisual();
    }

    private void OnSurfacePointerMoved(object? sender, PointerEventArgs e)
    {
        var dip = e.GetPosition(_surface);
        var px = ToPx(dip);

        if (_picking)
        {
            UpdateLoupe(dip, px);
            return;
        }

        switch (_drag)
        {
            case DragMode.Creating:
                _selection = RectFrom(_dragStartPx, ClampPoint(Snap(px)));
                UpdateSizeLabel();
                break;
            case DragMode.Moving:
                var delta = px - _dragStartPx;
                var moved = _dragStartSelection.Translate(new Vector(Math.Round(delta.X), Math.Round(delta.Y)));
                _selection = KeepInside(moved);
                UpdateSizeLabel();
                break;
            case DragMode.Resizing:
                _selection = Resize(_dragStartSelection, _handle, ClampPoint(Snap(px)));
                UpdateSizeLabel();
                break;
            case DragMode.Drawing:
                UpdateAnnotation(ClampToSelection(px), e.KeyModifiers);
                break;
            default:
                _surface.Cursor = CursorFor(dip);
                return;
        }

        _surface.InvalidateVisual();
    }

    private void OnSurfacePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left)
        {
            return;
        }

        var mode = _drag;
        _drag = DragMode.None;
        e.Pointer.Capture(null);

        switch (mode)
        {
            case DragMode.Creating when _selection is { } s && (s.Width < 3 || s.Height < 3):
                _selection = null;
                HideSizeLabel();
                ShowHint();
                break;
            case DragMode.Creating:
            case DragMode.Moving:
            case DragMode.Resizing:
                ShowToolbar();
                break;
            case DragMode.Drawing:
                FinishAnnotation();
                break;
        }

        _surface.InvalidateVisual();
    }

    private void CancelDrag()
    {
        if (_drag == DragMode.Creating)
        {
            _selection = null;
            HideSizeLabel();
            ShowHint();
        }
        else if (_drag is DragMode.Moving or DragMode.Resizing)
        {
            _selection = _dragStartSelection;
            ShowToolbar();
        }

        _active = null;
        _drag = DragMode.None;
        _surface.InvalidateVisual();
    }

    private Cursor CursorFor(Point dip)
    {
        if (_selection is null || _busy)
        {
            return CrossCursor;
        }

        if (_tool != AnnotationTool.Select)
        {
            return _tool == AnnotationTool.Text ? new Cursor(StandardCursorType.Ibeam) : CrossCursor;
        }

        return HitHandle(dip) switch
        {
            Handle.TopLeft => new Cursor(StandardCursorType.TopLeftCorner),
            Handle.TopRight => new Cursor(StandardCursorType.TopRightCorner),
            Handle.BottomLeft => new Cursor(StandardCursorType.BottomLeftCorner),
            Handle.BottomRight => new Cursor(StandardCursorType.BottomRightCorner),
            Handle.Top => new Cursor(StandardCursorType.TopSide),
            Handle.Bottom => new Cursor(StandardCursorType.BottomSide),
            Handle.Left => new Cursor(StandardCursorType.LeftSide),
            Handle.Right => new Cursor(StandardCursorType.RightSide),
            Handle.Move => MoveCursor,
            _ => CrossCursor,
        };
    }

    private Handle HitHandle(Point dip)
    {
        if (_selection is not { } sel)
        {
            return Handle.None;
        }

        const double tol = 9;
        var d = ToDip(sel);
        var nearLeft = Math.Abs(dip.X - d.Left) <= tol;
        var nearRight = Math.Abs(dip.X - d.Right) <= tol;
        var nearTop = Math.Abs(dip.Y - d.Top) <= tol;
        var nearBottom = Math.Abs(dip.Y - d.Bottom) <= tol;
        var withinX = dip.X >= d.Left - tol && dip.X <= d.Right + tol;
        var withinY = dip.Y >= d.Top - tol && dip.Y <= d.Bottom + tol;

        if (nearTop && nearLeft)
        {
            return Handle.TopLeft;
        }

        if (nearTop && nearRight)
        {
            return Handle.TopRight;
        }

        if (nearBottom && nearLeft)
        {
            return Handle.BottomLeft;
        }

        if (nearBottom && nearRight)
        {
            return Handle.BottomRight;
        }

        if (nearTop && withinX)
        {
            return Handle.Top;
        }

        if (nearBottom && withinX)
        {
            return Handle.Bottom;
        }

        if (nearLeft && withinY)
        {
            return Handle.Left;
        }

        if (nearRight && withinY)
        {
            return Handle.Right;
        }

        return d.Contains(dip) ? Handle.Move : Handle.None;
    }

    private static Rect Resize(Rect start, Handle handle, Point p)
    {
        double l = start.Left, t = start.Top, r = start.Right, b = start.Bottom;
        switch (handle)
        {
            case Handle.TopLeft: l = p.X; t = p.Y; break;
            case Handle.Top: t = p.Y; break;
            case Handle.TopRight: r = p.X; t = p.Y; break;
            case Handle.Right: r = p.X; break;
            case Handle.BottomRight: r = p.X; b = p.Y; break;
            case Handle.Bottom: b = p.Y; break;
            case Handle.BottomLeft: l = p.X; b = p.Y; break;
            case Handle.Left: l = p.X; break;
        }

        return RectFrom(new Point(l, t), new Point(r, b));
    }

    private void Nudge(Key key, int step, bool resize)
    {
        if (_selection is not { } s || _tool != AnnotationTool.Select)
        {
            return;
        }

        var (dx, dy) = key switch
        {
            Key.Left => (-step, 0),
            Key.Right => (step, 0),
            Key.Up => (0, -step),
            _ => (0, step),
        };
        _selection = resize
            ? ClampToRegion(new Rect(s.X, s.Y, Math.Max(1, s.Width + dx), Math.Max(1, s.Height + dy)))
            : KeepInside(s.Translate(new Vector(dx, dy)));
        ShowToolbar();
        _surface.InvalidateVisual();
    }

    // ---------------------------------------------------------------- işaretleme

    private void BeginAnnotation(Point px, KeyModifiers mods)
    {
        var scale = _kx;
        var stroke = StrokeLevels[_level] * scale;
        switch (_tool)
        {
            case AnnotationTool.Rectangle:
                _active = new RectangleAnnotation(_color, stroke, px);
                break;
            case AnnotationTool.Arrow:
            case AnnotationTool.Line:
                _active = new LineAnnotation(_color, stroke, px, _tool == AnnotationTool.Arrow);
                break;
            case AnnotationTool.Pen:
                _active = new StrokeAnnotation(_color, stroke, px, highlighter: false);
                break;
            case AnnotationTool.Highlighter:
                _active = new StrokeAnnotation(_color, stroke * 3.5, px, highlighter: true);
                break;
            case AnnotationTool.Blur:
                _active = new RegionEffectAnnotation(px, pixelate: false, BlurLevels[_level] * scale);
                break;
            case AnnotationTool.Pixelate:
                _active = new RegionEffectAnnotation(px, pixelate: true, PixelLevels[_level] * scale);
                break;
            case AnnotationTool.Step:
                _history.Add(new StepAnnotation(_color, StepRadiusLevels[_level] * scale, px, _history.NextStepNumber()));
                return;
            case AnnotationTool.Text:
                BeginText(px);
                return;
            default:
                return;
        }

        _drag = DragMode.Drawing;
        _surface.InvalidateVisual();
    }

    private void UpdateAnnotation(Point px, KeyModifiers mods)
    {
        var shift = mods.HasFlag(KeyModifiers.Shift);
        switch (_active)
        {
            case RectangleAnnotation r:
                r.Rect = shift ? SquareFrom(r.Start, px) : RectFrom(r.Start, px);
                break;
            case LineAnnotation l:
                l.End = shift ? SnapAngle(l.Start, px) : px;
                break;
            case StrokeAnnotation s:
                s.AddPoint(px);
                break;
            case RegionEffectAnnotation fx:
                fx.Region = RectFrom(fx.Start, px);
                break;
        }
    }

    private void FinishAnnotation()
    {
        var a = _active;
        _active = null;
        var keep = a switch
        {
            RectangleAnnotation r => r.Rect.Width >= 2 || r.Rect.Height >= 2,
            LineAnnotation l => l.Length >= 2,
            StrokeAnnotation => true,
            RegionEffectAnnotation fx => ApplyRegionEffect(fx),
            _ => false,
        };
        if (keep && a is not null)
        {
            _history.Add(a);
        }
        else
        {
            _surface.InvalidateVisual();
        }
    }

    /// <summary>Bulanıklaştırma/pikselleştirmeyi özgün piksellere uygular (ortak PixelOps).</summary>
    private bool ApplyRegionEffect(RegionEffectAnnotation fx)
    {
        var r = fx.Region;
        var x = (int)Math.Floor(r.X);
        var y = (int)Math.Floor(r.Y);
        var w = Math.Min((int)Math.Ceiling(r.Right) - x, _region.Width - x);
        var h = Math.Min((int)Math.Ceiling(r.Bottom) - y, _region.Height - y);
        if (w < 2 || h < 2)
        {
            return false;
        }

        var pixels = _session.Image.CopyRegion(_region.X + x, _region.Y + y, w, h);
        if (fx.IsPixelate)
        {
            PixelOps.Pixelate(pixels, w, h, (int)Math.Round(fx.Thickness));
        }
        else
        {
            PixelOps.Blur(pixels, w, h, (int)Math.Round(fx.Thickness));
        }

        fx.Region = new Rect(x, y, w, h);
        fx.Image = ScreenImage.ToBitmap(pixels, w, h);
        return true;
    }

    private void BeginText(Point px)
    {
        _textOriginPx = px;
        _textFontPx = FontLevels[_level] * _kx;
        var brush = new SolidColorBrush(_color);
        var box = new TextBox
        {
            Classes = { "annot" },
            FontFamily = Forge.UiFont,
            FontWeight = FontWeight.SemiBold,
            FontSize = _textFontPx / _kx,
            Foreground = brush,
            CaretBrush = brush,
            AcceptsReturn = true,
            MinWidth = 40,
            MinHeight = 0,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(1),
            BorderBrush = Forge.AccentBrush,
            Background = Brushes.Transparent,
        };
        var dip = ToDip(px);
        Canvas.SetLeft(box, dip.X - 1);
        Canvas.SetTop(box, dip.Y - 1);
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                CommitText();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CancelText();
                e.Handled = true;
            }
        };
        box.LostFocus += (_, _) => CommitText();
        _textBox = box;
        _ui.Children.Add(box);
        Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Input);
    }

    private void CommitText()
    {
        if (_textBox is not { } box)
        {
            return;
        }

        _textBox = null;
        _ui.Children.Remove(box);
        var text = box.Text?.TrimEnd();
        if (!string.IsNullOrWhiteSpace(text))
        {
            _history.Add(new TextAnnotation(_color, _textFontPx, _textOriginPx, text));
        }

        _surface.Focus();
    }

    private void CancelText()
    {
        if (_textBox is { } box)
        {
            _textBox = null;
            _ui.Children.Remove(box);
            _surface.Focus();
        }
    }

    // ---------------------------------------------------------------- dışa aktarım

    /// <summary>Seçili alanı işaretlemelerle birlikte birebir piksel boyutunda çizer.</summary>
    internal RenderTargetBitmap? ComposeBitmap()
    {
        if (_selection is not { } s || s.Width < 1 || s.Height < 1)
        {
            return null;
        }

        var w = (int)s.Width;
        var h = (int)s.Height;
        var rtb = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96, 96));
        using (var ctx = rtb.CreateDrawingContext())
        {
            ctx.DrawImage(_session.Bitmap, new Rect(_region.X + s.X, _region.Y + s.Y, w, h), new Rect(0, 0, w, h));
            using (ctx.PushTransform(Matrix.CreateTranslation(-s.X, -s.Y)))
            {
                foreach (var a in _history.Items)
                {
                    a.Render(ctx);
                }
            }
        }

        return rtb;
    }

    /// <summary>İşaretlemeli (composed) veya ham seçim görüntüsü.</summary>
    internal ScreenImage? ComposeImage(bool composed)
    {
        if (_selection is not { } s || s.Width < 1 || s.Height < 1)
        {
            return null;
        }

        if (!composed || _history.Items.Count == 0)
        {
            var w = (int)s.Width;
            var h = (int)s.Height;
            return new ScreenImage(w, h, _session.Image.CopyRegion(_region.X + (int)s.X, _region.Y + (int)s.Y, w, h));
        }

        using var bitmap = ComposeBitmap();
        if (bitmap is null)
        {
            return null;
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream);
        return ScreenImage.Decode(stream.ToArray());
    }

    /// <summary>Seçimin masaüstündeki fiziksel konumu (pin penceresi için).</summary>
    private PixelPoint SelectionScreenPosition(Rect s) => new(
        _screen.Bounds.X + (int)Math.Round(s.X * _screen.Bounds.Width / _region.Width),
        _screen.Bounds.Y + (int)Math.Round(s.Y * _screen.Bounds.Height / _region.Height));

    // ---------------------------------------------------------------- geometri yardımcıları

    private static Point Snap(Point p) => new(Math.Round(p.X), Math.Round(p.Y));

    private static Rect Snap(Rect r) => new(Math.Round(r.X), Math.Round(r.Y), Math.Round(r.Width), Math.Round(r.Height));

    private Point ClampPoint(Point p) => new(Math.Clamp(p.X, 0, _region.Width), Math.Clamp(p.Y, 0, _region.Height));

    private Point ClampToSelection(Point p) =>
        _selection is { } s ? new Point(Math.Clamp(p.X, s.Left, s.Right), Math.Clamp(p.Y, s.Top, s.Bottom)) : p;

    private Rect ClampToRegion(Rect r) => r.Intersect(new Rect(0, 0, _region.Width, _region.Height));

    private Rect KeepInside(Rect r) => new(
        Math.Clamp(r.X, 0, Math.Max(0, _region.Width - r.Width)),
        Math.Clamp(r.Y, 0, Math.Max(0, _region.Height - r.Height)),
        Math.Min(r.Width, _region.Width),
        Math.Min(r.Height, _region.Height));

    private static Rect RectFrom(Point a, Point b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));

    private static Rect SquareFrom(Point a, Point b)
    {
        var side = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
        return RectFrom(a, new Point(a.X + Math.Sign(b.X - a.X) * side, a.Y + Math.Sign(b.Y - a.Y) * side));
    }

    /// <summary>Çizgiyi 45° katlarına yaslar.</summary>
    private static Point SnapAngle(Point start, Point p)
    {
        Vector v = p - start;
        var angle = Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4)) * (Math.PI / 4);
        var len = v.Length;
        return new Point(start.X + Math.Cos(angle) * len, start.Y + Math.Sin(angle) * len);
    }

    /// <summary>Tüm çizimi pencereye devreden yüzey.</summary>
    private sealed class OverlaySurface : Control, Avalonia.Rendering.ICustomHitTest
    {
        public bool HitTest(Point point) => true;

        private readonly OverlayWindow _owner;

        public OverlaySurface(OverlayWindow owner)
        {
            _owner = owner;
            ClipToBounds = true;
        }

        public override void Render(DrawingContext context) => _owner.RenderSurface(context);
    }
}
