using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyIsland;

public sealed record LaunchItem(string Path, string Name, ImageSource? Icon);

public partial class LaunchView : UserControl
{
    private readonly ObservableCollection<LaunchItem> _items = [];

    public LaunchView()
    {
        InitializeComponent();
        ItemsList.ItemsSource = _items;
        try
        {
            foreach (string path in Storage.LoadShortcuts()) _items.Add(CreateItem(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Storage.Log(ex);
            StatusText.Text = "Không đọc được danh sách Mở nhanh";
        }
    }

    public static bool CanAccept(IDataObject data) =>
        data.GetDataPresent(DataFormats.FileDrop) || GetUrl(data) is not null;

    public void AddFrom(IDataObject data)
    {
        string[] paths = data.GetData(DataFormats.FileDrop) as string[]
            ?? (GetUrl(data) is { } url ? [url] : []);

        int added = 0;
        foreach (string path in paths)
        {
            if (_items.Any(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase))) continue;
            _items.Add(CreateItem(path));
            added++;
        }
        if (added == 0)
        {
            StatusText.Text = "Mục này đã có sẵn";
            return;
        }
        if (Save()) StatusText.Text = $"Đã thêm {added} mục";
    }

    private static string? GetUrl(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.UnicodeText)) return null;
        string? text = (data.GetData(DataFormats.UnicodeText) as string)?.Trim();
        return text is not null && IsUrl(text) ? text : null;
    }

    private static bool IsUrl(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out Uri? uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static LaunchItem CreateItem(string path)
    {
        bool isUrl = IsUrl(path);
        string name = isUrl ? new Uri(path).Host : Path.GetFileNameWithoutExtension(path.TrimEnd('\\'));
        return new LaunchItem(path, name.Length > 0 ? name : path, Native.GetShellIcon(path, isUrl));
    }

    private bool Save()
    {
        try
        {
            Storage.SaveShortcuts(_items.Select(i => i.Path));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Storage.Log(ex);
            StatusText.Text = "Không lưu được danh sách Mở nhanh";
            return false;
        }
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not LaunchItem item) return;
        try
        {
            Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException)
        {
            Storage.Log(ex);
            StatusText.Text = $"Không mở được {item.Name}: {ex.Message}";
        }
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not LaunchItem item) return;
        _items.Remove(item);
        if (Save()) StatusText.Text = $"Đã bỏ {item.Name}";
    }
}
