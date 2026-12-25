using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MyIsland;

public sealed record ClipItem(string Text, bool Pinned)
{
    public string Preview { get; } = string.Join(' ', Text[..Math.Min(Text.Length, 300)]
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

public partial class ClipboardView : UserControl
{
    private const int MaxItems = 100;
    private const int MaxLength = 200_000;
    // Trình quản lý mật khẩu đặt các dấu hiệu này để yêu cầu không lưu lại.
    private static readonly string[] PrivateFormats =
        ["ExcludeClipboardContentFromMonitorProcessing", "Clipboard Viewer Ignore"];

    private readonly List<ClipItem> _items = [];

    public ClipboardView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => Refresh();
    }

    /// <summary>Gọi khi Windows báo nội dung vừa chép thay đổi.</summary>
    public async Task ReadClipboardAsync()
    {
        // App khác có thể đang giữ clipboard, nên thử lại vài lần.
        for (int attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                IDataObject? data = Clipboard.GetDataObject();
                if (data is null || IsPrivate(data) || !data.GetDataPresent(DataFormats.UnicodeText)) return;
                if (data.GetData(DataFormats.UnicodeText) is string { Length: > 0 and <= MaxLength } text
                    && !string.IsNullOrWhiteSpace(text)) Add(text);
                return;
            }
            catch (COMException)
            {
                await Task.Delay(60);
            }
        }
    }

    private static bool IsPrivate(IDataObject data)
    {
        if (PrivateFormats.Any(data.GetDataPresent)) return true;
        return data.GetDataPresent("CanIncludeInClipboardHistory")
            && data.GetData("CanIncludeInClipboardHistory") is System.IO.MemoryStream stream
            && stream.ReadByte() == 0;
    }

    private void Add(string text)
    {
        bool pinned = _items.Any(i => i.Text == text && i.Pinned);
        _items.RemoveAll(i => i.Text == text);
        _items.Insert(0, new ClipItem(text, pinned));
        while (_items.Count > MaxItems && _items.FindLastIndex(i => !i.Pinned) is >= 0 and var last) _items.RemoveAt(last);
        Refresh();
    }

    private void Refresh()
    {
        if (!IsVisible) return;
        string filter = Filter.Text.Trim();
        List.ItemsSource = _items
            .Where(i => filter.Length == 0 || i.Text.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .OrderByDescending(i => i.Pinned).ToList();
    }

    private void OnFilterChanged(object sender, TextChangedEventArgs e) => Refresh();

    private void OnItemClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is not ClipItem item) return;
        try
        {
            Clipboard.SetText(item.Text);
            StatusText.Text = "Đã chép, nhấn Ctrl+V để dán";
        }
        catch (COMException ex)
        {
            Storage.Log(ex);
            StatusText.Text = "App khác đang giữ clipboard, hãy thử lại";
        }
    }

    private void OnPin(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ClipItem item) return;
        int index = _items.IndexOf(item);
        if (index >= 0) _items[index] = item with { Pinned = !item.Pinned };
        Refresh();
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        _items.RemoveAll(i => !i.Pinned);
        Refresh();
    }
}
