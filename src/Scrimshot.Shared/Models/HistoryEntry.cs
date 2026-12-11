namespace Scrimshot.Models;

/// <summary>Geçmiş arşivine eklenme nedeni.</summary>
public enum HistoryAction
{
    Copy,
    Save,
    Pin,
}

/// <summary>Geçmiş arşivindeki bir görüntünün indeks kaydı (history\index.json).</summary>
public sealed class HistoryEntry
{
    public string Id { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    /// <summary>Arşiv klasörüne göre görüntü dosyasının göreli yolu (PNG).</summary>
    public string ImageFile { get; set; } = string.Empty;

    /// <summary>Arşiv klasörüne göre küçük önizleme dosyasının göreli yolu (JPG).</summary>
    public string ThumbnailFile { get; set; } = string.Empty;

    public HistoryAction Action { get; set; }

    /// <summary>Kullanıcının kaydettiği dosyanın tam yolu (varsa).</summary>
    public string? SavedPath { get; set; }
}
