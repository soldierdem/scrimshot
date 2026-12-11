using System.Windows.Media.Imaging;
using Scrimshot.Models;
using Scrimshot.UI;

namespace Scrimshot.Services;

/// <summary>Açık pin pencerelerini yönetir.</summary>
public sealed class PinService
{
    private readonly List<PinWindow> _pins = new();
    private readonly IImageActions _actions;

    public PinService(IImageActions actions) => _actions = actions;

    public int Count => _pins.Count;

    public event EventHandler? Changed;

    public void Pin(BitmapSource image, PixelRect screenRect)
    {
        var pin = new PinWindow(image, _actions);
        pin.Closed += (_, _) =>
        {
            _pins.Remove(pin);
            Changed?.Invoke(this, EventArgs.Empty);
        };
        _pins.Add(pin);
        pin.ShowAt(screenRect);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void CloseAll()
    {
        foreach (var pin in _pins.ToArray())
        {
            pin.Close();
        }
    }
}
