using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Scrimshot.Core;
using Scrimshot.Models;

namespace Scrimshot.UI.Annotations;

/// <summary>İşaretlemeleri yakalama ekranında çizen hafif katman (fiziksel piksel uzayında).</summary>
public sealed class AnnotationLayer : FrameworkElement
{
    public AnnotationLayer()
    {
        IsHitTestVisible = false;
    }

    public IReadOnlyList<Annotation> Items { get; set; } = Array.Empty<Annotation>();

    /// <summary>Şu an çizilmekte olan (henüz geçmişe eklenmemiş) nesne.</summary>
    public Annotation? Active { get; set; }

    protected override void OnRender(DrawingContext dc)
    {
        foreach (var a in Items)
        {
            a.Render(dc);
        }

        Active?.Render(dc);
    }
}

/// <summary>Seçili alanı ve işaretlemeleri tam çözünürlükte tek bir görüntüye işler.</summary>
public static class AnnotationRenderer
{
    public static BitmapSource Render(BitmapSource screen, PixelRect selection, IReadOnlyList<Annotation> annotations)
    {
        var baseImage = BitmapHelper.Crop(screen, selection);
        if (annotations.Count == 0)
        {
            return baseImage;
        }

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetEdgeMode(visual, EdgeMode.Unspecified);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(baseImage, new Rect(0, 0, selection.Width, selection.Height));
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, selection.Width, selection.Height)));
            dc.PushTransform(new TranslateTransform(-selection.X, -selection.Y));
            foreach (var a in annotations)
            {
                a.Render(dc);
            }

            dc.Pop();
            dc.Pop();
        }

        var rtb = new RenderTargetBitmap(selection.Width, selection.Height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return BitmapHelper.ToBgr24(rtb);
    }
}
