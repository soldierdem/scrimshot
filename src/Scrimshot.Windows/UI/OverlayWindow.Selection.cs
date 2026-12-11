using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using Scrimshot.Core;
using Scrimshot.Models;

namespace Scrimshot.UI;

/// <summary>Seçim alanı: oluşturma, taşıma, yeniden boyutlandırma, tutamaçlar ve etiketler.</summary>
public partial class OverlayWindow
{
    private enum DragMode
    {
        None,
        Creating,
        Moving,
        Resizing,
        Drawing,
    }

    private enum HitZone
    {
        None,
        Inside,
        TopLeft,
        Top,
        TopRight,
        Right,
        BottomRight,
        Bottom,
        BottomLeft,
        Left,
    }

    private static readonly HitZone[] HandleZones =
    [
        HitZone.TopLeft, HitZone.Top, HitZone.TopRight, HitZone.Right,
        HitZone.BottomRight, HitZone.Bottom, HitZone.BottomLeft, HitZone.Left,
    ];

    private readonly RectangleGeometry _dimOuter = new();
    private readonly RectangleGeometry _dimHole = new();
    private readonly Path[] _handles = new Path[8];

    private PixelRect? _selection;
    private DragMode _drag;
    private HitZone _activeZone;
    private Point _dragStart;
    private PixelRect _dragOrigin;
    private bool _dragMoved;
    private MonitorInfo? _hintMonitor;

    private void BuildHandles()
    {
        // Köşelerde "L" braketler, kenar ortalarında kısa çubuklar (uygulama ikonundaki motif).
        var accent = (Brush)FindResource("AccentBrush");
        for (var i = 0; i < _handles.Length; i++)
        {
            _handles[i] = new Path
            {
                Fill = accent,
                Visibility = Visibility.Collapsed,
                SnapsToDevicePixels = true,
            };
            HandleLayer.Children.Add(_handles[i]);
        }
    }

    private void OnPointerDown(Point p, int clickCount)
    {
        var zone = HitTest(p);
        _dragStart = p;
        _dragMoved = false;

        if (zone is not (HitZone.None or HitZone.Inside))
        {
            _drag = DragMode.Resizing;
            _activeZone = zone;
            _dragOrigin = _selection!.Value;
        }
        else if (zone == HitZone.Inside)
        {
            if (_tool == Annotations.AnnotationTool.Select)
            {
                if (clickCount == 2)
                {
                    CopyAndClose();
                    return;
                }

                _drag = DragMode.Moving;
                _dragOrigin = _selection!.Value;
            }
            else
            {
                BeginDrawing(p);
                return;
            }
        }
        else
        {
            // Seçim dışı: işaretleme yoksa yeni seçim başlat (çizimler yanlışlıkla kaybolmasın).
            if (_selection is not null && _history.Items.Count > 0)
            {
                return;
            }

            _drag = DragMode.Creating;
            _selection = null;
        }

        CaptureMouse();
        HintPanel.Visibility = Visibility.Collapsed;
        UpdateSelectionVisuals();
    }

    private void OnPointerMove(Point p, bool shift)
    {
        switch (_drag)
        {
            case DragMode.None:
                Cursor = CursorFor(HitTest(p));
                if (_selection is null)
                {
                    UpdateHint(p, force: false);
                }

                return;
            case DragMode.Creating:
                if (!_dragMoved && (p - _dragStart).Length < 3)
                {
                    return;
                }

                _dragMoved = true;
                var c = ClampPoint(p);
                var s = ClampPoint(_dragStart);
                _selection = PixelRect.FromEdges(Round(s.X), Round(s.Y), Round(c.X), Round(c.Y));
                break;
            case DragMode.Moving:
                _dragMoved = true;
                var dx = Round(p.X - _dragStart.X);
                var dy = Round(p.Y - _dragStart.Y);
                _selection = _dragOrigin.Offset(dx, dy).ClampInside(_capture!.LocalBounds);
                break;
            case DragMode.Resizing:
                _dragMoved = true;
                _selection = Resize(_dragOrigin, _activeZone, ClampPoint(p));
                break;
            case DragMode.Drawing:
                UpdateDrawing(p, shift);
                return;
        }

        UpdateSelectionVisuals();
    }

    private void OnPointerUp(Point p, bool shift)
    {
        if (_drag == DragMode.None)
        {
            return;
        }

        if (_drag == DragMode.Drawing)
        {
            EndDrawing(p, shift);
        }
        else if (_drag == DragMode.Creating && (_selection is null || _selection.Value.Width < 2 || _selection.Value.Height < 2))
        {
            _selection = null;
        }

        _drag = DragMode.None;
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        Cursor = CursorFor(HitTest(p));
        if (_selection is null)
        {
            HintPanel.Visibility = Visibility.Visible;
            UpdateHint(p, force: true);
        }

        UpdateSelectionVisuals();
    }

    private void CancelDrag()
    {
        if (_drag == DragMode.Drawing)
        {
            _activeAnnotation = null;
            Layer.Active = null;
            Layer.InvalidateVisual();
        }
        else if (_drag is DragMode.Moving or DragMode.Resizing)
        {
            _selection = _dragOrigin;
        }
        else if (_drag == DragMode.Creating)
        {
            _selection = null;
        }

        _drag = DragMode.None;
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        UpdateSelectionVisuals();
    }

    private void ClearSelection()
    {
        _selection = null;
        HintPanel.Visibility = Visibility.Visible;
        UpdateHint(CursorInCanvas(), force: true);
        UpdateSelectionVisuals();
    }

    private void SelectMonitorUnderCursor()
    {
        if (_capture is null || _history.Items.Count > 0)
        {
            return;
        }

        _selection = _capture.MonitorAt(CursorInCanvas()).Bounds;
        HintPanel.Visibility = Visibility.Collapsed;
        UpdateSelectionVisuals();
    }

    private void NudgeSelection(Key key, int step, bool resize)
    {
        if (_selection is not PixelRect s || _capture is null)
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

        PixelRect result;
        if (resize)
        {
            result = new PixelRect(s.X, s.Y, Math.Max(1, s.Width + dx), Math.Max(1, s.Height + dy)).Intersect(_capture.LocalBounds);
        }
        else
        {
            result = s.Offset(dx, dy).ClampInside(_capture.LocalBounds);
        }

        if (!result.IsEmpty)
        {
            _selection = result;
            UpdateSelectionVisuals();
        }
    }

    private HitZone HitTest(Point p)
    {
        if (_selection is not PixelRect s || _capture is null)
        {
            return HitZone.None;
        }

        var t = 6 * _capture.MonitorFor(s).Scale;
        var nearL = Math.Abs(p.X - s.Left) <= t;
        var nearR = Math.Abs(p.X - s.Right) <= t;
        var nearT = Math.Abs(p.Y - s.Top) <= t;
        var nearB = Math.Abs(p.Y - s.Bottom) <= t;
        var withinX = p.X >= s.Left - t && p.X <= s.Right + t;
        var withinY = p.Y >= s.Top - t && p.Y <= s.Bottom + t;

        if (nearL && nearT)
        {
            return HitZone.TopLeft;
        }

        if (nearR && nearT)
        {
            return HitZone.TopRight;
        }

        if (nearR && nearB)
        {
            return HitZone.BottomRight;
        }

        if (nearL && nearB)
        {
            return HitZone.BottomLeft;
        }

        if (nearT && withinX)
        {
            return HitZone.Top;
        }

        if (nearB && withinX)
        {
            return HitZone.Bottom;
        }

        if (nearL && withinY)
        {
            return HitZone.Left;
        }

        if (nearR && withinY)
        {
            return HitZone.Right;
        }

        return s.Contains(p) ? HitZone.Inside : HitZone.None;
    }

    private Cursor CursorFor(HitZone zone) => zone switch
    {
        HitZone.TopLeft or HitZone.BottomRight => Cursors.SizeNWSE,
        HitZone.TopRight or HitZone.BottomLeft => Cursors.SizeNESW,
        HitZone.Top or HitZone.Bottom => Cursors.SizeNS,
        HitZone.Left or HitZone.Right => Cursors.SizeWE,
        HitZone.Inside => _tool switch
        {
            Annotations.AnnotationTool.Select => Cursors.SizeAll,
            Annotations.AnnotationTool.Text => Cursors.IBeam,
            _ => Cursors.Cross,
        },
        _ => Cursors.Cross,
    };

    private static PixelRect Resize(PixelRect o, HitZone zone, Point p)
    {
        int px = Round(p.X), py = Round(p.Y);
        int l = o.Left, t = o.Top, r = o.Right, b = o.Bottom;
        switch (zone)
        {
            case HitZone.TopLeft: l = px; t = py; break;
            case HitZone.Top: t = py; break;
            case HitZone.TopRight: r = px; t = py; break;
            case HitZone.Right: r = px; break;
            case HitZone.BottomRight: r = px; b = py; break;
            case HitZone.Bottom: b = py; break;
            case HitZone.BottomLeft: l = px; b = py; break;
            case HitZone.Left: l = px; break;
        }

        var rect = PixelRect.FromEdges(l, t, r, b);
        return rect with { Width = Math.Max(1, rect.Width), Height = Math.Max(1, rect.Height) };
    }

    private Point ClampPoint(Point p)
    {
        var b = _capture!.LocalBounds;
        return new Point(Math.Clamp(p.X, 0, b.Width), Math.Clamp(p.Y, 0, b.Height));
    }

    private static int Round(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);

    // ------------------------------------------------------------------ Görseller

    private void UpdateSelectionVisuals()
    {
        if (_capture is null)
        {
            return;
        }

        if (_selection is not PixelRect s || s.IsEmpty)
        {
            _dimHole.Rect = Rect.Empty;
            SelectionBorder.Visibility = Visibility.Collapsed;
            SelectionShade.Visibility = Visibility.Collapsed;
            SizeLabel.Visibility = Visibility.Collapsed;
            Toolbar.Visibility = Visibility.Collapsed;
            PalettePanel.Visibility = Visibility.Collapsed;
            foreach (var h in _handles)
            {
                h.Visibility = Visibility.Collapsed;
            }

            Layer.Clip = null;
            return;
        }

        _dimHole.Rect = s.ToRect();
        Layer.Clip = new RectangleGeometry(s.ToRect());

        Canvas.SetLeft(SelectionBorder, s.X - 1);
        Canvas.SetTop(SelectionBorder, s.Y - 1);
        SelectionBorder.Width = s.Width + 2;
        SelectionBorder.Height = s.Height + 2;
        SelectionBorder.Visibility = Visibility.Visible;

        Canvas.SetLeft(SelectionShade, s.X - 2);
        Canvas.SetTop(SelectionShade, s.Y - 2);
        SelectionShade.Width = s.Width + 4;
        SelectionShade.Height = s.Height + 4;
        SelectionShade.Visibility = Visibility.Visible;

        var monitor = _capture.MonitorFor(s);
        UpdateHandles(s, monitor.Scale);

        SizeText.Text = $"{s.Width} × {s.Height}";
        SizeLabel.Visibility = Visibility.Visible;
        var labelMonitor = _capture.MonitorAt(new Point(s.Left, s.Top));
        PlaceChrome(SizeLabel, s, labelMonitor, PlacementSlot.AboveStart, PlacementSlot.InsideTopStart);

        var showToolbar = _drag is DragMode.None or DragMode.Drawing && !_pickerExitsOverlay;
        Toolbar.Visibility = showToolbar ? Visibility.Visible : Visibility.Collapsed;
        if (showToolbar)
        {
            var toolbarMonitor = _capture.MonitorAt(new Point(s.Right - 1, s.Bottom - 1));
            PlaceChrome(Toolbar, s, toolbarMonitor,
                PlacementSlot.BelowEnd, PlacementSlot.BelowStart, PlacementSlot.AboveEnd, PlacementSlot.InsideBottomEnd);
            if (PalettePanel.Visibility == Visibility.Visible)
            {
                PlacePalette();
            }
        }
    }

    private void UpdateHandles(PixelRect s, double scale)
    {
        var resizable = _drag != DragMode.Drawing;
        var t = Math.Max(2, (int)Math.Round(3 * scale));             // çizgi kalınlığı
        var arm = (int)Math.Round(14 * scale);                        // braket kolu
        arm = Math.Min(arm, Math.Max(t * 2, Math.Min(s.Width, s.Height) / 2));
        var edge = (int)Math.Round(16 * scale);                       // kenar çubuğu
        var showEdges = s.Width > arm * 2 + edge * 2 && s.Height > arm * 2 + edge * 2;

        // Braketler seçimin dışına çizilir; ekran kenarına dayanan tarafta içeri alınır (tam ekran seçimde de görünür).
        var bounds = _capture!.LocalBounds;
        var leftX = s.Left - 1 - t < 0 ? s.Left : s.Left - 1 - t;
        var topY = s.Top - 1 - t < 0 ? s.Top : s.Top - 1 - t;
        var rightX = s.Right + 1 + t > bounds.Width ? s.Right - t : s.Right + 1;
        var bottomY = s.Bottom + 1 + t > bounds.Height ? s.Bottom - t : s.Bottom + 1;
        var cx = s.Left + s.Width / 2;
        var cy = s.Top + s.Height / 2;

        for (var i = 0; i < _handles.Length; i++)
        {
            var zone = HandleZones[i];
            var isEdge = zone is HitZone.Top or HitZone.Bottom or HitZone.Left or HitZone.Right;
            var handle = _handles[i];
            if (!resizable || (isEdge && !showEdges))
            {
                handle.Visibility = Visibility.Collapsed;
                continue;
            }

            handle.Data = zone switch
            {
                HitZone.TopLeft => Bracket(new Rect(leftX, topY, arm + t, t), new Rect(leftX, topY, t, arm + t)),
                HitZone.TopRight => Bracket(new Rect(rightX - arm, topY, arm + t, t), new Rect(rightX, topY, t, arm + t)),
                HitZone.BottomRight => Bracket(new Rect(rightX - arm, bottomY, arm + t, t), new Rect(rightX, bottomY - arm, t, arm + t)),
                HitZone.BottomLeft => Bracket(new Rect(leftX, bottomY, arm + t, t), new Rect(leftX, bottomY - arm, t, arm + t)),
                HitZone.Top => new RectangleGeometry(new Rect(cx - edge / 2, topY, edge, t)),
                HitZone.Bottom => new RectangleGeometry(new Rect(cx - edge / 2, bottomY, edge, t)),
                HitZone.Left => new RectangleGeometry(new Rect(leftX, cy - edge / 2, t, edge)),
                _ => new RectangleGeometry(new Rect(rightX, cy - edge / 2, t, edge)),
            };
            handle.Visibility = Visibility.Visible;
        }

        static Geometry Bracket(Rect horizontal, Rect vertical) => new GeometryGroup
        {
            FillRule = FillRule.Nonzero,
            Children = { new RectangleGeometry(horizontal), new RectangleGeometry(vertical) },
        };
    }

    /// <summary>Yüzen öğeyi seçimin yanına, monitörden taşmayacak biçimde yerleştirir.</summary>
    private void PlaceChrome(FrameworkElement element, PixelRect anchor, MonitorInfo monitor, params PlacementSlot[] slots)
    {
        ApplyChromeScale(element, monitor.Scale);
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var pos = PlacementHelper.Place(anchor.ToRect(), element.DesiredSize, monitor.Bounds.ToRect(), 6 * monitor.Scale, slots);
        Canvas.SetLeft(element, Math.Round(pos.X));
        Canvas.SetTop(element, Math.Round(pos.Y));
    }

    /// <summary>Seçim yokken imlecin bulunduğu monitörün üst ortasında ipucu gösterir.</summary>
    private void UpdateHint(Point cursor, bool force)
    {
        if (_capture is null || _selection is not null || HintPanel.Visibility != Visibility.Visible)
        {
            return;
        }

        var monitor = _capture.MonitorAt(cursor);
        if (!force && ReferenceEquals(monitor, _hintMonitor))
        {
            return;
        }

        _hintMonitor = monitor;
        if (_pickerActive)
        {
            SetHint(("Tık", "HEX kopyala"), ("Shift + tık", "RGB kopyala"), ("Esc", "çık"));
        }
        else
        {
            SetHint(("Sürükle", "alan seç"), ("Ctrl A", "tüm ekran"), ("I", "renk seçici"), ("Esc", "çık"));
        }

        ApplyChromeScale(HintPanel, monitor.Scale);
        HintPanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = HintPanel.DesiredSize;
        var b = monitor.Bounds;
        Canvas.SetLeft(HintPanel, Math.Round(b.X + (b.Width - size.Width) / 2));
        Canvas.SetTop(HintPanel, Math.Round(b.Y + 28 * monitor.Scale));
    }
}
