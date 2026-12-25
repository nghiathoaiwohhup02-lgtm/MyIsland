using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MyIsland;

public partial class TasksView : UserControl
{
    private TaskStore? _store;
    private bool _showDone;

    public TasksView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => Refresh();
    }

    public TaskStore? Store
    {
        get => _store;
        set
        {
            _store = value;
            if (_store is not null) _store.Changed += Refresh;
            Refresh();
        }
    }

    private void Refresh()
    {
        if (_store is null) return;
        var open = _store.Items.Where(t => !t.Done)
            .OrderBy(t => t.Day ?? DateOnly.MaxValue).ThenBy(t => t.Time ?? TimeOnly.MaxValue);
        var done = _store.Items.Where(t => t.Done).ToList();
        List<TaskItem> shown = [.. open, .. _showDone ? done : []];
        List.ItemsSource = shown;
        EmptyText.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DoneToggle.Visibility = done.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DoneToggle.Content = _showDone ? $"Ẩn {done.Count} việc đã xong" : $"Hiện {done.Count} việc đã xong";
    }

    private void OnNewTaskKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        _store?.Add(NewTask.Text);
        NewTask.Clear();
    }

    private void OnToggleDone(object sender, RoutedEventArgs e)
    {
        _showDone = !_showDone;
        Refresh();
    }
}
