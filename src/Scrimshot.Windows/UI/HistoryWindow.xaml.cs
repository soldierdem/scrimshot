using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Scrimshot.Core;
using Scrimshot.Models;
using Scrimshot.Services;

namespace Scrimshot.UI;

/// <summary>Geçmiş galerisindeki bir öğe.</summary>
public sealed class HistoryItem : INotifyPropertyChanged
{
    private BitmapSource? _thumbnail;

    public HistoryItem(HistoryEntry entry)
    {
        Entry = entry;
        DateText = entry.CreatedAt.ToString("dd.MM.yy  HH:mm");
        SizeText = $"{entry.Width} × {entry.Height} px";
        (ActionText, ActionBrush) = entry.Action switch
        {
            HistoryAction.Save => ("kaydedildi", (System.Windows.Media.Brush)Application.Current.Resources["SuccessBrush"]),
            HistoryAction.Pin => ("pinlendi", (System.Windows.Media.Brush)Application.Current.Resources["WarningBrush"]),
            _ => ("kopyalandı", (System.Windows.Media.Brush)Application.Current.Resources["AccentBrush"]),
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public HistoryEntry Entry { get; }

    public string DateText { get; }

    public string SizeText { get; }

    public string ActionText { get; }

    public System.Windows.Media.Brush ActionBrush { get; }

    public BitmapSource? Thumbnail
    {
        get => _thumbnail;
        set
        {
            _thumbnail = value;
            OnPropertyChanged();
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Geçmiş ekran görüntüleri galerisi.</summary>
public partial class HistoryWindow : Window
{
    private readonly HistoryService _history;
    private readonly IImageActions _actions;
    private readonly ObservableCollection<HistoryItem> _items = new();
    private CancellationTokenSource? _searchCts;
    private bool _closed;
    private int _loadGeneration;

    public HistoryWindow(HistoryService history, IImageActions actions)
    {
        _history = history;
        _actions = actions;
        InitializeComponent();
        Icon = IconLoader.CreateWindowIcon();
        Gallery.ItemsSource = _items;
        BuildContextMenu();

        SourceInitialized += (_, _) => WindowHelper.ApplyDarkTitleBar(this);
        Loaded += (_, _) => Refresh();
        _history.Changed += OnHistoryChanged;
        Closed += (_, _) =>
        {
            _closed = true;
            _searchCts?.Cancel();
            _searchCts?.Dispose();
            _searchCts = null;
            _history.Changed -= OnHistoryChanged;
            _loadGeneration++;
            _items.Clear();
            MemoryHelper.ScheduleTrim(Dispatcher);
        };

        PreviewKeyDown += OnWindowKeyDown;
    }

    private IReadOnlyList<HistoryItem> SelectedItems => Gallery.SelectedItems.Cast<HistoryItem>().ToList();

    private void OnHistoryChanged(object? sender, EventArgs e) => Refresh();

    private void OnFilterChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        var all = _history.GetEntries();
        var now = DateTime.Now;
        DateTime? since = FilterToday.IsChecked == true ? now.Date
            : FilterWeek.IsChecked == true ? now.AddDays(-7)
            : FilterMonth.IsChecked == true ? now.AddDays(-30)
            : null;
        var filtered = since is null ? all : all.Where(e => e.CreatedAt >= since.Value).ToList();

        var selectedIds = SelectedItems.Select(i => i.Entry.Id).ToHashSet();
        var existing = _items.ToDictionary(i => i.Entry.Id);
        _items.Clear();
        foreach (var entry in filtered)
        {
            _items.Add(existing.TryGetValue(entry.Id, out var item) ? item : new HistoryItem(entry));
        }

        foreach (var item in _items.Where(i => selectedIds.Contains(i.Entry.Id)))
        {
            Gallery.SelectedItems.Add(item);
        }

        CountText.Text = all.Count == 0
            ? string.Empty
            : filtered.Count == all.Count ? $"{all.Count} görüntü" : $"{filtered.Count} / {all.Count} görüntü";
        CountText.ToolTip = AppPaths.HistoryDirectory;
        EmptyState.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearButton.IsEnabled = all.Count > 0;
        UpdateSelectionUi();
        LoadThumbnails();
    }

    /// <summary>Önizlemeleri arayüzü dondurmadan arka plan iş parçacığında çözüp tek tek bağlar.</summary>
    private void LoadThumbnails()
    {
        var generation = ++_loadGeneration;
        var pending = _items.Where(i => i.Thumbnail is null).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            foreach (var item in pending)
            {
                if (generation != _loadGeneration || _closed)
                {
                    return;
                }

                var thumb = _history.LoadThumbnail(item.Entry, 320);
                if (thumb is null || generation != _loadGeneration || _closed)
                {
                    continue;
                }

                Dispatcher.BeginInvoke(() =>
                {
                    if (generation == _loadGeneration && !_closed && item.Thumbnail is null)
                    {
                        item.Thumbnail = thumb;
                    }
                }, DispatcherPriority.Background);
            }
        });
    }

    private void UpdateSelectionUi()
    {
        var count = Gallery.SelectedItems.Count;
        SelectionText.Text = count switch
        {
            0 => "Seçim yok — Ctrl veya Shift ile birden fazla seçebilirsiniz",
            1 => "1 görüntü seçili",
            _ => $"{count} görüntü seçili",
        };
        CopyButton.IsEnabled = count == 1;
        PinButton.IsEnabled = count >= 1;
        SearchButton.IsEnabled = count == 1;
        OpenButton.IsEnabled = count == 1;
        DeleteButton.IsEnabled = count >= 1;
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSelectionUi();

    private void OnGalleryDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(Gallery, d) is ListBoxItem)
        {
            CopySelected();
        }
    }

    private void OnGalleryKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Delete:
                DeleteSelected();
                e.Handled = true;
                break;
            case Key.Enter:
                CopySelected();
                e.Handled = true;
                break;
        }
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }

            return;
        }

        switch (e.Key)
        {
            case Key.C:
                CopySelected();
                e.Handled = true;
                break;
            case Key.P:
                PinSelected();
                e.Handled = true;
                break;
            case Key.G:
                SearchSelected();
                e.Handled = true;
                break;
            case Key.A:
                Gallery.SelectAll();
                e.Handled = true;
                break;
        }
    }

    private void OnCopy(object sender, RoutedEventArgs e) => CopySelected();

    private void OnPin(object sender, RoutedEventArgs e) => PinSelected();

    private void OnShowInFolder(object sender, RoutedEventArgs e) => ShowSelectedInFolder();

    private void OnSearch(object sender, RoutedEventArgs e) => SearchSelected();

    private void OnDelete(object sender, RoutedEventArgs e) => DeleteSelected();

    private void OnOpenArchive(object sender, RoutedEventArgs e)
    {
        AppPaths.EnsureDirectory(AppPaths.HistoryDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.HistoryDirectory}\"") { UseShellExecute = true });
    }

    private void OnClearAll(object sender, RoutedEventArgs e)
    {
        var count = _history.GetEntries().Count;
        if (count == 0)
        {
            return;
        }

        var answer = MessageBox.Show(this,
            $"Geçmişteki {count} görüntünün tamamı kalıcı olarak silinecek. Kendi kaydettiğiniz dosyalar etkilenmez.\n\nDevam edilsin mi?",
            "Geçmişi temizle", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
        {
            _history.Clear();
        }
    }

    private void CopySelected()
    {
        var item = SelectedItems.FirstOrDefault();
        if (item is null)
        {
            return;
        }

        var image = _history.LoadImage(item.Entry);
        if (image is null)
        {
            MessageBox.Show(this, "Görüntü dosyası bulunamadı.", "Scrimshot", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _actions.CopyImage(image, addToHistory: false);
    }

    private void PinSelected()
    {
        foreach (var item in SelectedItems.Take(10))
        {
            var image = _history.LoadImage(item.Entry);
            if (image is not null)
            {
                _actions.PinImage(image, null, addToHistory: false);
            }
        }
    }

    private async void SearchSelected()
    {
        if (_searchCts is not null)
        {
            return;
        }

        var item = SelectedItems.FirstOrDefault();
        var image = item is null ? null : _history.LoadImage(item.Entry);
        if (image is null)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _searchCts = cts;
        SearchButton.IsEnabled = false;
        try
        {
            await _actions.SearchImageOnWebAsync(image, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Pencere kapatıldıysa iptal sessizce yutulur.
        }
        finally
        {
            if (ReferenceEquals(_searchCts, cts))
            {
                _searchCts = null;
            }

            cts.Dispose();
            if (!_closed)
            {
                UpdateSelectionUi();
            }
        }
    }

    private void ShowSelectedInFolder()
    {
        var item = SelectedItems.FirstOrDefault();
        if (item is null)
        {
            return;
        }

        var path = !string.IsNullOrEmpty(item.Entry.SavedPath) && File.Exists(item.Entry.SavedPath)
            ? item.Entry.SavedPath
            : _history.GetImagePath(item.Entry);
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    private void DeleteSelected()
    {
        var selected = SelectedItems;
        if (selected.Count == 0)
        {
            return;
        }

        if (selected.Count > 1)
        {
            var answer = MessageBox.Show(this, $"{selected.Count} görüntü geçmişten kalıcı olarak silinecek. Devam edilsin mi?",
                "Sil", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        _history.Delete(selected.Select(i => i.Entry));
    }

    private void BuildContextMenu()
    {
        GalleryMenu.Items.Add(MenuItem("Kopyala", Icons.Copy, "Ctrl+C", CopySelected));
        GalleryMenu.Items.Add(MenuItem("Ekrana sabitle", Icons.Pin, "Ctrl+P", PinSelected));
        GalleryMenu.Items.Add(MenuItem("Görseli ara · Google Lens", Icons.ImageSearch, "Ctrl+G", SearchSelected));
        GalleryMenu.Items.Add(MenuItem("Klasörde göster", Icons.Folder, null, ShowSelectedInFolder));
        GalleryMenu.Items.Add(new Separator());
        GalleryMenu.Items.Add(MenuItem("Sil", Icons.Delete, "Delete", DeleteSelected));
        GalleryMenu.Opened += (_, _) =>
        {
            var hasSelection = Gallery.SelectedItems.Count > 0;
            foreach (var item in GalleryMenu.Items.OfType<MenuItem>())
            {
                item.IsEnabled = hasSelection;
            }
        };
    }

    private static MenuItem MenuItem(string header, string icon, string? gesture, Action action)
    {
        var item = new MenuItem { Header = header, Icon = Icons.Create(icon, 16), InputGestureText = gesture ?? string.Empty };
        item.Click += (_, _) => action();
        return item;
    }
}
