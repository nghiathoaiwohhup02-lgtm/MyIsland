using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MyIsland;

public partial class SearchView : UserControl
{
    private readonly SearchService _search = new();
    private CancellationTokenSource _cancel = new();

    public SearchView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) return;
            _search.LoadApps();
            _ = RefreshAsync();
        };
    }

    /// <summary>Đã mở một kết quả, đảo nên đóng lại.</summary>
    public event Action? Opened;

    public void FocusQuery()
    {
        QueryBox.SelectAll();
        QueryBox.Focus();
    }

    private void OnQueryChanged(object sender, TextChangedEventArgs e) => _ = RefreshAsync();

    private async Task RefreshAsync()
    {
        _cancel.Cancel();
        _cancel = new CancellationTokenSource();
        CancellationToken cancel = _cancel.Token;
        try
        {
            await Task.Delay(120, cancel); // Chờ gõ xong rồi mới tìm.
            List<SearchResult> results = await _search.FindAsync(QueryBox.Text, cancel);
            if (cancel.IsCancellationRequested) return;
            Results.ItemsSource = results;
            Results.SelectedIndex = results.Count > 0 ? 0 : -1;
        }
        catch (OperationCanceledException)
        {
            // Đã có lần tìm mới hơn.
        }
    }

    private void OnQueryKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down or Key.Up when Results.Items.Count > 0:
                int step = e.Key == Key.Down ? 1 : Results.Items.Count - 1;
                Results.SelectedIndex = (Results.SelectedIndex + step) % Results.Items.Count;
                Results.ScrollIntoView(Results.SelectedItem);
                break;
            case Key.Enter:
                Open(containingFolder: Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void OnResultClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is SearchResult) Open(containingFolder: false);
    }

    private void Open(bool containingFolder)
    {
        if (Results.SelectedItem is not SearchResult result) return;
        try
        {
            _search.Open(result, containingFolder);
            QueryBox.Clear();
            Opened?.Invoke();
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException)
        {
            Storage.Log(ex);
            StatusText.Text = $"Không mở được {result.Name}: {ex.Message}";
        }
    }
}
