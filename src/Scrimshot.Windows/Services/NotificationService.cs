using Scrimshot.UI;

namespace Scrimshot.Services;

public enum NotificationKind
{
    Success,
    Info,
    Warning,
    Error,
}

/// <summary>
/// İmlecin bulunduğu monitörün sağ-alt köşesinde beliren, odak çalmayan sessiz bildirimler.
/// Başarı/bilgi bildirimleri ayarlardan kapatılabilir; uyarı ve hatalar her zaman gösterilir.
/// </summary>
public sealed class NotificationService
{
    private readonly SettingsService _settings;
    private ToastWindow? _current;

    public NotificationService(SettingsService settings) => _settings = settings;

    public void Show(string title, string? message = null, NotificationKind kind = NotificationKind.Success, int durationMs = 0)
    {
        if ((kind is NotificationKind.Success or NotificationKind.Info) && !_settings.Current.ShowNotifications)
        {
            return;
        }

        if (durationMs <= 0)
        {
            durationMs = kind switch
            {
                NotificationKind.Error => 6000,
                NotificationKind.Warning => 5000,
                _ => string.IsNullOrEmpty(message) ? 1800 : 2600,
            };
        }

        _current?.Dismiss(immediate: true);
        var toast = new ToastWindow(title, message, kind, durationMs);
        toast.Closed += (_, _) =>
        {
            if (ReferenceEquals(_current, toast))
            {
                _current = null;
            }
        };
        _current = toast;
        toast.ShowToast();
    }

    public void CloseAll() => _current?.Dismiss(immediate: true);
}
