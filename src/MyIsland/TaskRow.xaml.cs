using System.Windows;

namespace MyIsland;

/// <summary>Mẫu hiển thị một việc, dùng chung cho tab Việc và tab Lịch.</summary>
public partial class TaskRow : ResourceDictionary
{
    private readonly TaskStore _store;

    public TaskRow(TaskStore store)
    {
        _store = store;
        InitializeComponent();
    }

    private void OnToggle(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskItem item) _store.SetDone(item, !item.Done);
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TaskItem item) _store.Remove(item);
    }
}
